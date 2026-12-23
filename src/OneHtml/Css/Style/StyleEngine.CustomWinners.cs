using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The custom properties the cascade gives an element whose declarations of them come from these rules, at these specificities: names in
/// ordinal order and the winning values. A utility framework declares about a hundred on <c>*, ::before, ::after</c>, and every element
/// matching only that gets the same answer, so it is kept rather than worked out again. Immutable.
/// </summary>
internal sealed class CustomWinners(StyleRule[] rules, long[] specs, int context, string[] names, StyleValue[] values, int valuesHash)
{
    public string[] Names { get; } = names;

    public StyleValue[] Values { get; } = values;

    public int ValuesHash { get; } = valuesHash;

    /// <summary>Whether the sources that declare custom properties are the ones this was found for, in the same order.</summary>
    public bool IsFor(List<(StyleRule Rule, long Spec)> sources, int elementContext)
    {
        if (elementContext != context)
        {
            return false;
        }

        int at = 0;
        foreach ((StyleRule rule, long spec) in sources)
        {
            if ((rule.Contents & RuleContents.Custom) == 0)
            {
                continue;
            }

            if (at == rules.Length || !ReferenceEquals(rules[at], rule) || specs[at] != spec)
            {
                return false;
            }

            at++;
        }

        return at == rules.Length;
    }
}

internal sealed partial class StyleEngine
{
    // Counted over the rules that hold custom declarations. Below this, cascading them again costs no more than remembering them.
    private const int MinRememberedDeclarations = 8;

    // Keyed by a hash of the sources; a colliding entry replaces the one before.
    private readonly BoundedCache<int, CustomWinners> _winners;

    // Sets the scratch's Winners when the custom properties of its sources are known, or notes that they are to be remembered. Not for values
    // that read attributes, which differ by element, or when the caller adds declarations of its own.
    private void FindWinners(CascadeScratch s, bool allowed)
    {
        s.Winners = null;
        s.RememberWinners = false;
        if (!allowed || _winners.Capacity == 0)
        {
            return;
        }

        int declarations = 0;
        var hash = new HashCode();
        foreach ((StyleRule rule, long spec) in s.Sources)
        {
            RuleContents contents = rule.Contents;
            if ((contents & RuleContents.Custom) == 0)
            {
                continue;
            }

            if ((contents & RuleContents.CustomAttr) != 0)
            {
                return;
            }

            declarations += rule.Parsed.Length;
            hash.Add(RuntimeHelpers.GetHashCode(rule));
            hash.Add(spec);
        }

        if (declarations < MinRememberedDeclarations)
        {
            return;
        }

        hash.Add(s.ElCtx);
        s.WinnersHash = hash.ToHashCode();
        if (_winners.TryGet(s.WinnersHash, out CustomWinners known) && known.IsFor(s.Sources, s.ElCtx))
        {
            s.Winners = known;
        }
        else
        {
            s.RememberWinners = true;
        }
    }

    // Sorts the custom properties cascaded into the scratch's key buffers. Returns them as a remembered set when they are to be kept.
    private CustomWinners? SortWinners(Node el, CascadeScratch s)
    {
        int count = s.Custom.Count;
        if (count > 0)
        {
            if (s.KeyCNames.Length < count)
            {
                s.KeyCNames = new string[count * 2];
                s.KeyCVals = new StyleValue[count * 2];
            }

            s.SortCustomNames();
            for (int i = 0; i < count; i++)
            {
                (StyleValue value, StyleRule? rule) = s.SortedCustom(i);
                s.KeyCVals[i] = value.NeedsAttrs && value.AttrElement.IsNull ? BindAttrs(AttrOwner(el, s, rule), value) : value;
            }
        }

        if (!s.RememberWinners)
        {
            return null;
        }

        var rules = new List<StyleRule>();
        var specs = new List<long>();
        foreach ((StyleRule rule, long spec) in s.Sources)
        {
            if ((rule.Contents & RuleContents.Custom) != 0)
            {
                rules.Add(rule);
                specs.Add(spec);
            }
        }

        var winners = new CustomWinners([.. rules], [.. specs], s.ElCtx, s.KeyCNames.AsSpan(0, count).ToArray(), s.KeyCVals.AsSpan(0, count).ToArray(), HashOfCustom(s.KeyCVals.AsSpan(0, count)));
        _winners.Set(s.WinnersHash, winners);
        return winners;
    }
}
