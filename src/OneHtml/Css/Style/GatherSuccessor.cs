using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// A segment flattened from a sheet that stands where another stood in the earlier gather: most often the same sheet with a rule or two
/// inserted, removed or edited. Its rules that say what an earlier rule said take that rule's place in the indexes, so that only the
/// added rules are filed and only the removed ones taken out.
/// </summary>
/// <param name="Earlier">The earlier segment.</param>
/// <param name="Removed">The rules of the earlier segment that are gone.</param>
/// <param name="Added">The rules that are new.</param>
/// <param name="Kept">Each earlier rule that stayed as a new object, with the rule that now stands for it.</param>
internal sealed record Successor(GatherSegment Earlier, List<StyleRule> Removed, StyleRule[] Added, Dictionary<StyleRule, StyleRule> Kept)
{
    /// <summary>True when the rules that stayed are the earlier objects themselves; <see cref="Kept"/> is then empty.</summary>
    public bool Shared { get; init; }
}

/// <summary>
/// The parsed selectors of an earlier sheet by their text, for a sheet that replaces it. What a prelude means depends on its text, on
/// the selector of the style rule around it and on the sheet's namespaces.
/// </summary>
internal sealed class EarlierPreludes
{
    private readonly Dictionary<string, Dictionary<string, ParsedPrelude>> _byParent = new(StringComparer.Ordinal);
    private readonly HashSet<string> _namespaces = new(StringComparer.Ordinal);

    public EarlierPreludes(GatherSegment segment)
    {
        var earlier = new EarlierRules([segment]);
        var work = new Stack<(CssNodeList.Enumerator Nodes, string Parent)>();
        foreach ((Stylesheet sheet, _, _) in segment.Sheets)
        {
            _namespaces.Add(sheet.NamespaceKey);
            work.Push((sheet.Rules.GetEnumerator(), string.Empty));
            while (work.Count > 0)
            {
                (CssNodeList.Enumerator nodes, string parent) = work.Pop();
                if (!nodes.MoveNext())
                {
                    continue;
                }

                CssNode node = nodes.Current;
                work.Push((nodes, parent));
                if (node.Kind == CssNodeKind.Declaration)
                {
                    continue;
                }

                string inner = parent;
                if (earlier.TryGetPrelude(node, out ParsedPrelude parsed))
                {
                    if (!_byParent.TryGetValue(parent, out Dictionary<string, ParsedPrelude>? preludes))
                    {
                        _byParent[parent] = preludes = new(StringComparer.Ordinal);
                    }

                    preludes.TryAdd(node.Prelude.Trimmed().Raw.ToString(), parsed);
                    // Only a rule with rules inside needs its text: what they are filed under.
                    if (parsed.List is { } list && HasRules(node))
                    {
                        inner = list.ToString();
                    }
                }

                work.Push((node.Children.GetEnumerator(), inner));
            }
        }

        // Sheets that declare different namespaces give the same text different meanings.
        if (_namespaces.Count > 1)
        {
            _byParent.Clear();
        }
    }

    private static bool HasRules(CssNode rule)
    {
        foreach (CssNode child in rule.Children)
        {
            if (child.Kind != CssNodeKind.Declaration)
            {
                return true;
            }
        }

        return false;
    }

    public bool TryGet(Stylesheet sheet, string? parent, CssNode rule, out ParsedPrelude parsed)
    {
        parsed = default;
        return _byParent.TryGetValue(parent ?? string.Empty, out Dictionary<string, ParsedPrelude>? preludes)
            && _namespaces.Contains(sheet.NamespaceKey)
            && preludes.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(rule.Prelude.Trimmed().Raw, out parsed);
    }
}
