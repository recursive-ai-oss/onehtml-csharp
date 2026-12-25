using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

// What a sheet made by InsertRule and its kin shares with the one before it, so that the cascade can keep what it made of the rules that
// are in both.
public sealed partial class Stylesheet
{
    // More changed rules than this and the sheet is read as a new one. How far a rule is looked for on the other side is the same.
    private const int MaxRuleChanges = 64;

    /// <summary>
    /// One changed style rule of the sheet's own list. <paramref name="At"/> is a position in the earlier sheet's list: of the rule that
    /// went, when there is one, else of the rule the new one stands before.
    /// </summary>
    internal readonly record struct RuleChange(int At, CssNode? Removed, CssNode? Added);

    /// <summary>True for a sheet made by <see cref="InsertRule"/>, <see cref="DeleteRule"/> or <see cref="ReplaceRule"/>.</summary>
    internal bool IsMutation => _mutated;

    /// <summary>
    /// True when both sheets have their trees and those were parsed from the same text for the same location: every node of one says what
    /// the node at its place in the other says.
    /// </summary>
    internal bool ReadsAs(Stylesheet other)
    {
        if (Volatile.Read(ref _tree) is not { } mine || Volatile.Read(ref other._tree) is not { } theirs
            || mine.NestingOverflowAt != theirs.NestingOverflowAt || !string.Equals(Location, other.Location, StringComparison.Ordinal)
            || !string.Equals(mine.Text, theirs.Text, StringComparison.Ordinal))
        {
            return false;
        }

        _namespaceKey ??= other.NamespaceKey;
        return true;
    }

    /// <summary>
    /// The style rules of the sheet's own list that differ from an earlier sheet, when both are kept as lists of rules and the two differ
    /// in nothing but a few plain style rules (no nested rules, no at-rules); else null.
    /// </summary>
    internal List<RuleChange>? StyleRuleChangesSince(Stylesheet earlier)
    {
        if (Volatile.Read(ref _rules) is not { TooDeep: false } now || Volatile.Read(ref earlier._rules) is not { TooDeep: false } before)
        {
            return null;
        }

        ImmutableList<Part> a = before.Root.Parts, b = now.Root.Parts;
        var changes = new List<RuleChange>();
        ImmutableList<Part>.Enumerator olds = a.GetEnumerator(), news = b.GetEnumerator();
        int i = 0, j = 0;
        Part? old = olds.MoveNext() ? olds.Current : null;
        Part? made = news.MoveNext() ? news.Current : null;
        while (old is not null || made is not null)
        {
            if (old is not null && made is not null && SameRule(old, made))
            {
                old = olds.MoveNext() ? olds.Current : null;
                made = news.MoveNext() ? news.Current : null;
                i++;
                j++;
                continue;
            }

            // How many new rules stand before the old one turns up, or old ones before the new one does.
            int added = old is null ? 1 : Find(b, j, old), removed = made is null ? 1 : Find(a, i, made);
            bool insert = made is not null && (old is null || (added > 0 && (removed < 0 || added <= removed)));
            bool delete = old is not null && (made is null || (!insert && removed > 0));
            if (changes.Count >= MaxRuleChanges)
            {
                return null;
            }

            if (insert)
            {
                if (!IsPlainStyleRule(made!))
                {
                    return null;
                }

                changes.Add(new RuleChange(i, null, made!.Node));
                made = news.MoveNext() ? news.Current : null;
                j++;
            }
            else if (delete)
            {
                if (!IsPlainStyleRule(old!))
                {
                    return null;
                }

                changes.Add(new RuleChange(i, old!.Node, null));
                old = olds.MoveNext() ? olds.Current : null;
                i++;
            }
            else
            {
                if (!IsPlainStyleRule(old!) || !IsPlainStyleRule(made!))
                {
                    return null;
                }

                changes.Add(new RuleChange(i, old!.Node, made!.Node));
                old = olds.MoveNext() ? olds.Current : null;
                made = news.MoveNext() ? news.Current : null;
                i++;
                j++;
            }
        }

        // Only style rules changed, so the sheet declares the namespaces it did.
        _namespaceKey ??= earlier.NamespaceKey;
        return changes;

        static bool SameRule(Part x, Part y) => ReferenceEquals(x, y) || (x.Item == y.Item && ReferenceEquals(x.Source, y.Source) && ReferenceEquals(x.Inner, y.Inner));

        // How far after "from" the list holds the part, or -1.
        static int Find(ImmutableList<Part> list, int from, Part part)
        {
            for (int k = 1; k <= MaxRuleChanges && from + k < list.Count; k++)
            {
                if (SameRule(list[from + k], part))
                {
                    return k;
                }
            }

            return -1;
        }

        static bool IsPlainStyleRule(Part part)
        {
            CssNode node = part.Node;
            if (part.Inner is not null || node.Kind != CssNodeKind.QualifiedRule)
            {
                return false;
            }

            foreach (CssNode child in node.Children)
            {
                if (child.Kind != CssNodeKind.Declaration)
                {
                    return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// The node of each rule of the sheet's own list as the list holds it: stretches of earlier parses, which the sheets before and after
    /// this one hold too. Null for a sheet that is not kept as a list.
    /// </summary>
    internal CssNode[]? ListedRules()
    {
        if (Volatile.Read(ref _rules) is not { } rules)
        {
            return null;
        }

        var nodes = new CssNode[rules.Root.Parts.Count];
        int i = 0;
        foreach (Part part in rules.Root.Parts)
        {
            nodes[i++] = part.Node;
        }

        return nodes;
    }

    /// <summary>
    /// A rule of the sheet's own list, and one of its declarations, as <see cref="Tree"/> holds them, for the nodes the list holds them
    /// by. Both as given when the list does not hold the rule.
    /// </summary>
    internal (CssNode Rule, CssNode Declaration) InTree(CssNode listed, CssNode declaration)
    {
        if (Volatile.Read(ref _rules) is not { } rules)
        {
            return (listed, declaration);
        }

        int at = 0;
        foreach (Part part in rules.Root.Parts)
        {
            if (part.Node.Equals(listed))
            {
                break;
            }

            at++;
        }

        if (at == rules.Root.Parts.Count)
        {
            return (listed, declaration);
        }

        foreach (CssNode rule in Rules)
        {
            if (IsListed(rule) && at-- == 0)
            {
                CssNodeList.Enumerator there = rule.Children.GetEnumerator();
                foreach (CssNode child in listed.Children)
                {
                    if (!there.MoveNext())
                    {
                        break;
                    }

                    if (child.Equals(declaration))
                    {
                        return (rule, there.Current);
                    }
                }

                break;
            }
        }

        return (listed, declaration);
    }

    /// <summary>Whether a node of the sheet's own list is one of the rules the list counts.</summary>
    internal static bool IsListed(CssNode node) =>
        node.Kind == CssNodeKind.QualifiedRule || (node.Kind == CssNodeKind.AtRule && node.AtRuleKind != AtRuleKind.Charset);
}
