using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Says whether rules that came or went leave an element's style as it was, so it need not be cascaded again. A style is a function of its
/// key (the parent's style and the winning declared values), and the rules are only a way to find that key. Every test here is of the
/// sufficient kind: a false answer only costs a cascade.
/// </summary>
internal sealed class NeutralRules
{
    // Rules that can stand between a removed rule and its twin and hold another value; more are not worth testing element by element.
    private const int MaxBlockers = 16;

    // The rules looked at, over one restyle, to find those blockers. It keeps removing many sheets of repeated rules linear.
    private const int ScanBudget = 20_000;

    private static readonly int AnimationNameId = PropertyIds.Get("animation-name");
    private static readonly int PositionId = PropertyIds.Get("position");
    private static readonly int DisplayId = PropertyIds.Get("display");

    private readonly RuleDatabase _old;
    private readonly bool _scopedKeyframes;
    private readonly List<StyleRule> _removed;
    private readonly bool _removals;

    private Dictionary<string, List<StyleRule>>? _twins;
    private HashSet<StyleRule>? _gone;
    private Dictionary<Specificity, List<StyleRule>>? _bySpecificity;
    private Dictionary<StyleRule, Cover?>? _covers;
    private List<Css.RuleSel>? _blockerSels;
    private List<Css.RuleSel>? _blockerHits;
    private int _budget = ScanBudget;

    /// <param name="old">The rules the old styles were built from.</param>
    /// <param name="now">The rules the new styles are built from.</param>
    /// <param name="removed">The rules of <paramref name="old"/> that are gone or have moved.</param>
    /// <param name="shadowRoots">Whether a document involved has shadow trees, where removed rules are always taken to matter.</param>
    public NeutralRules(RuleDatabase old, RuleDatabase now, List<StyleRule> removed, bool shadowRoots)
    {
        _old = old;
        _removed = removed;
        _removals = !shadowRoots;
        _scopedKeyframes = old.HasScopedKeyframes || now.HasScopedKeyframes;
    }

    /// <summary>
    /// True when every declaration the added rules give the element is already the winning declared value in its old style's key, from the
    /// same origin and at the same importance. The winner is then either the old one or one of these, which says the same, so the key is as
    /// it was. A property the key does not hold is new, even with the value the element shows: an inherited value would no longer follow the parent.
    /// </summary>
    public bool Added(List<RuleSel> matched, ComputedStyle old, Node element, bool topLayer)
    {
        old.GetKey(out int[] ids, out StyleValue[] vals, out string[] names, out StyleValue[] custom);
        bool svg = element.Namespace == ElementNamespace.Svg;
        foreach (RuleSel m in matched)
        {
            foreach (ParsedDeclaration d in m.Rule.Parsed)
            {
                foreach (StyleValue v in d.Values)
                {
                    if (v.CustomName is { } name)
                    {
                        int c = Array.BinarySearch(names, name, StringComparer.Ordinal);
                        if (c < 0 || !Repeats(v, d, custom[c]))
                        {
                            return false;
                        }

                        continue;
                    }

                    int id = LogicalMap.Physical(v.PropertyId, old.Mode) is var physical && physical >= 0 ? physical : v.PropertyId;

                    // These values of the key can be rewritten after the cascade (SVG boxes, the top layer), and animation names of
                    // shadow trees are read in the tree of the winning rule.
                    if (((svg && (id == PositionId || id == DisplayId)) || (topLayer && id == DisplayId) || (_scopedKeyframes && id == AnimationNameId)))
                    {
                        return false;
                    }

                    int at = Array.BinarySearch(ids, id);
                    if (at < 0 || !Repeats(v, d, vals[at]))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    // Whether a declaration says what the value in the key says: the same property, text, origin and importance, neither side rolled back.
    private static bool Repeats(StyleValue value, ParsedDeclaration declaration, StyleValue held) =>
        held.Declaration is { } won && held.RolledBackFrom is null && held.PropertyId == value.PropertyId
        && won.Rule.Origin == declaration.Rule.Origin && won.Important == declaration.Important && SameValue(held, value);

    /// <summary>
    /// True when each removed rule the element matched leaves an identical rule behind that gives it the same values: a later one, so the
    /// removed rule never won, or an earlier one with no rule between them that matches the element with the same specificity and another value.
    /// </summary>
    public bool Removed(List<RuleSel> matched, Node element, SelectorMatchOptions? options)
    {
        if (!_removals)
        {
            return false;
        }

        for (int i = 0; i < matched.Count; i++)
        {
            StyleRule rule = matched[i].Rule;
            if (CoverOf(rule) is not { } cover)
            {
                return false;
            }

            if (cover.Blockers.Count == 0)
            {
                continue;
            }

            Specificity own = matched[i].Spec;
            foreach (RuleSel other in matched)
            {
                if (ReferenceEquals(other.Rule, rule) && other.Spec > own)
                {
                    own = other.Spec;
                }
            }

            foreach (StyleRule blocker in cover.Blockers)
            {
                if (MatchesAt(element, blocker, own, options))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool MatchesAt(Node element, StyleRule rule, Specificity specificity, SelectorMatchOptions? options)
    {
        List<RuleSel> sels = _blockerSels ??= [];
        List<RuleSel> hits = _blockerHits ??= [];
        sels.Clear();
        hits.Clear();
        SelectorList list = rule.Selectors!;
        for (int s = 0; s < list.Count; s++)
        {
            if (!list.HasPseudoElement(s))
            {
                sels.Add(new RuleSel(rule, s, list.GetSpecificity(s)));
            }
        }

        if (options?.BulkCache is { } bulk)
        {
            lock (bulk)
            {
                SelectorMatcher.FilterMatching(element, sels, options, hits);
            }
        }
        else
        {
            SelectorMatcher.FilterMatching(element, sels, options, hits);
        }

        // The rule counts with the highest specificity of its matching selectors.
        bool equal = false;
        foreach (RuleSel hit in hits)
        {
            if (hit.Spec > specificity)
            {
                return false;
            }

            equal |= hit.Spec == specificity;
        }

        return equal;
    }

    private sealed record Cover(List<StyleRule> Blockers);

    private static readonly Cover Unblocked = new([]);

    private Cover? CoverOf(StyleRule rule)
    {
        _covers ??= new(ReferenceEqualityComparer.Instance);
        if (!_covers.TryGetValue(rule, out Cover? cover))
        {
            _covers[rule] = cover = FindCover(rule);
        }

        return cover;
    }

    private Cover? FindCover(StyleRule rule)
    {
        if (rule.Kind != DeclarationKind.Sheet || rule.Origin == StyleOrigin.UserAgent || !CanBeRepeated(rule))
        {
            return null;
        }

        BuildTwins();
        if (!_twins!.TryGetValue(Written(rule).ToString(), out List<StyleRule>? candidates))
        {
            return null;
        }

        long order = _old.OrderOf(rule), earlier = long.MinValue;
        foreach (StyleRule twin in candidates)
        {
            if (--_budget < 0)
            {
                return null;
            }

            // The layer itself, not only its path: two anonymous layers can be written alike.
            if (twin.Layer != rule.Layer || twin.ScopeRoot != rule.ScopeRoot || twin.Quirks != rule.Quirks || !StyleRule.SaysTheSame(twin, rule))
            {
                continue;
            }

            long at = _old.OrderOf(twin);
            if (at > order)
            {
                return Unblocked;
            }

            earlier = Math.Max(earlier, at);
        }

        if (earlier == long.MinValue)
        {
            return null;
        }

        // Listed only when there is something that could stand between the two: it takes every rule of the page to list them.
        BuildSpecificityLists();
        var blockers = new List<StyleRule>();
        SelectorList list = rule.Selectors!;
        for (int s = 0; s < list.Count; s++)
        {
            if (list.HasPseudoElement(s) || !_bySpecificity!.TryGetValue(list.GetSpecificity(s), out List<StyleRule>? rules))
            {
                continue;
            }

            // The first rule after the twin; the list is in cascade order.
            int lo = 0, hi = rules.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (_old.OrderOf(rules[mid]) <= earlier)
                {
                    lo = mid + 1;
                }
                else
                {
                    hi = mid;
                }
            }

            for (int i = lo; i < rules.Count && _old.OrderOf(rules[i]) < order; i++)
            {
                if (--_budget < 0)
                {
                    return null;
                }

                StyleRule other = rules[i];
                if (other.Origin == rule.Origin && Math.Max(other.ScopeRoot, -1) == Math.Max(rule.ScopeRoot, -1) && other.Layer == rule.Layer
                    && Conflicts(other, rule) && !blockers.Contains(other))
                {
                    if (blockers.Count == MaxBlockers)
                    {
                        return null;
                    }

                    blockers.Add(other);
                }
            }
        }

        return new Cover(blockers);
    }

    // Declarations whose meaning is in their text alone: no logical property (its partner depends on the element), no rollback, no URL or
    // attribute read, and no animation name a shadow tree would resolve.
    private bool CanBeRepeated(StyleRule rule)
    {
        foreach (ParsedDeclaration d in rule.Parsed)
        {
            foreach (StyleValue v in d.Values)
            {
                if (!SameValue(v, v) || (v.CustomName is null && (LogicalMap.IsLogical(v.PropertyId) || (_scopedKeyframes && v.PropertyId == AnimationNameId))))
                {
                    return false;
                }
            }
        }

        return true;
    }

    // A rule's selector as its sheet has it. Twins are looked for by it, so that no rule's selector has to be written out to be found;
    // StyleRule.SaysTheSame then tells whether two written alike say the same.
    private static ReadOnlySpan<char> Written(StyleRule rule) => rule.RuleNode.Prelude.Trimmed().Raw;

    // The kept rules that share a selector text with a removed one.
    private void BuildTwins()
    {
        if (_twins is not null)
        {
            return;
        }

        _gone = new HashSet<StyleRule>(_removed, ReferenceEqualityComparer.Instance);
        _twins = new(StringComparer.Ordinal);
        var texts = new HashSet<string>(StringComparer.Ordinal);
        foreach (StyleRule r in _removed)
        {
            texts.Add(Written(r).ToString());
        }

        HashSet<string>.AlternateLookup<ReadOnlySpan<char>> written = texts.GetAlternateLookup<ReadOnlySpan<char>>();
        foreach (StyleRule r in _old.Rules)
        {
            if (!_gone.Contains(r) && written.TryGetValue(Written(r), out string? text))
            {
                Append(_twins, text, r);
            }
        }
    }

    // The kept rules with a specificity a removed one has, in cascade order.
    private void BuildSpecificityLists()
    {
        if (_bySpecificity is not null)
        {
            return;
        }

        _bySpecificity = [];
        var specificities = new HashSet<Specificity>();
        foreach (StyleRule r in _removed)
        {
            for (int s = 0; s < r.Selectors!.Count; s++)
            {
                specificities.Add(r.Selectors.GetSpecificity(s));
            }
        }

        foreach (StyleRule r in _old.Rules)
        {
            if (_gone!.Contains(r))
            {
                continue;
            }

            SelectorList list = r.Selectors!;
            for (int s = 0; s < list.Count; s++)
            {
                if (!list.HasPseudoElement(s) && specificities.Contains(list.GetSpecificity(s)))
                {
                    Append(_bySpecificity, list.GetSpecificity(s), r);
                }
            }
        }

        foreach (List<StyleRule> rules in _bySpecificity.Values)
        {
            rules.Sort((a, b) => _old.OrderOf(a).CompareTo(_old.OrderOf(b)));
        }
    }

    private static void Append<TKey>(Dictionary<TKey, List<StyleRule>> map, TKey key, StyleRule rule)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out List<StyleRule>? list))
        {
            map[key] = list = [];
        }

        list.Add(rule);
    }

    // Whether the other rule declares a property of the rule, at the same importance, with another value.
    private static bool Conflicts(StyleRule other, StyleRule rule)
    {
        foreach (ParsedDeclaration theirs in other.Parsed)
        {
            foreach (StyleValue their in theirs.Values)
            {
                foreach (ParsedDeclaration ours in rule.Parsed)
                {
                    if (ours.Important != theirs.Important)
                    {
                        continue;
                    }

                    foreach (StyleValue our in ours.Values)
                    {
                        if (SameProperty(their, our) && (their.PropertyId != our.PropertyId || !SameValue(their, our)))
                        {
                            return true;
                        }
                    }
                }
            }
        }

        return false;
    }

    private static bool SameProperty(StyleValue a, StyleValue physical)
    {
        if (a.CustomName is not null || physical.CustomName is not null)
        {
            return string.Equals(a.CustomName, physical.CustomName, StringComparison.Ordinal);
        }

        if (a.PropertyId == physical.PropertyId)
        {
            return true;
        }

        for (int mode = 0; mode < LogicalMap.ModeCount; mode++)
        {
            if (LogicalMap.Physical(a.PropertyId, mode) == physical.PropertyId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether two declared values are sure to compute alike for one element, whichever rule holds them.</summary>
    private static bool SameValue(StyleValue a, StyleValue b)
    {
        if (a.Keyword != b.Keyword || a.Keyword is CssWideKeyword.Revert or CssWideKeyword.RevertLayer or CssWideKeyword.RevertRule || a.Pending != b.Pending
            || a.NeedsAttrs || b.NeedsAttrs)
        {
            return false;
        }

        // A value left for var() holds the text of its whole shorthand, which each shorthand divides its own way.
        if (!ComputedStyle.SameWritten(a, b))
        {
            return false;
        }

        return a.Pending && a.Declaration is { ShorthandName: { } shorthand } d
            ? ReadsNoSheetAddress(shorthand) && ReadsNoSheetAddress(d.FullValue.Raw)
            : ReadsNoSheetAddress(a.Text);
    }

    // A relative URL is read against the sheet that declared it. A backslash could spell the function's name another way.
    // var(), env() and custom functions can bring a URL in from elsewhere, and it is read against the sheet of the declaration
    // that uses them; the first and last are written with a custom name, which starts "--".
    internal static bool ReadsNoSheetAddress(ReadOnlySpan<char> text) =>
        !text.Contains('\\') && !text.Contains("--", StringComparison.Ordinal) && !text.Contains("env(", StringComparison.OrdinalIgnoreCase) && !text.Contains("url", StringComparison.OrdinalIgnoreCase) && !text.Contains("src(", StringComparison.OrdinalIgnoreCase)
            && !text.Contains("image", StringComparison.OrdinalIgnoreCase) && !text.Contains("cross-fade", StringComparison.OrdinalIgnoreCase);
}
