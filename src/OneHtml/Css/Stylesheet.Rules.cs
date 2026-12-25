using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

// CSSOM's "insert a CSS rule" and "remove a CSS rule". A sheet made by them holds its rules as stretches of earlier parses, so that a
// mutation parses only the new rule; the whole tree is put together from those stretches, without tokenizing, when it is first read.
public sealed partial class Stylesheet
{
    private CssTree? _tree;
    private SheetRules? _rules;

    // True for a sheet made by one of the mutations below, which holds its rules before it has a tree.
    private readonly bool _mutated;

    private Stylesheet(SheetRules rules, string? location)
    {
        _rules = rules;
        _mutated = true;
        Location = location;
    }

    /// <summary>The parse.</summary>
    /// <remarks>
    /// A sheet made by <see cref="InsertRule"/>, <see cref="DeleteRule"/> or <see cref="ReplaceRule"/> puts its tree together on first use,
    /// which takes time linear in the size of the sheet, without tokenizing the unchanged rules.
    /// </remarks>
    public CssTree Tree => Volatile.Read(ref _tree) ?? Build();

    /// <summary>
    /// The sheet with one more rule (CSSOM "insert a CSS rule"). Only <paramref name="rule"/> is parsed. This sheet does not change.
    /// </summary>
    /// <param name="rule">The text of exactly one rule. A block, string or comment left open is closed, and a missing final <c>;</c> added.</param>
    /// <param name="index">
    /// Where the rule goes: it gets this index among the rules of the list. Rules are the qualified rules and at-rules, <c>@charset</c>
    /// excepted. The number of rules appends.
    /// </param>
    /// <param name="groups">
    /// Empty for the sheet's own list. Otherwise the list inside a grouping rule: the index of an <c>@media</c>, <c>@supports</c>,
    /// <c>@layer</c> or <c>@container</c> block rule, then of one inside it, and so on.
    /// </param>
    /// <param name="options">Limits, for the sheet as it becomes; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the parse.</param>
    /// <returns>The new sheet, with the same <see cref="Location"/>. Its <see cref="Text"/> is this text with the rule and a line feed put in.</returns>
    /// <exception cref="DomException">
    /// <c>IndexSizeError</c>: <paramref name="index"/> is out of range. <c>SyntaxError</c>: the text is not one valid rule.
    /// <c>HierarchyRequestError</c>: CSS does not allow the rule at that place. <c>InvalidStateError</c>: an <c>@namespace</c> rule in a list
    /// that has rules other than <c>@import</c> and <c>@namespace</c>.
    /// </exception>
    /// <exception cref="ArgumentException"><paramref name="groups"/> does not name a grouping rule.</exception>
    /// <exception cref="CssLimitExceededException">The sheet would exceed a limit, or already nests past the nesting limit.</exception>
    public Stylesheet InsertRule(string rule, int index, ReadOnlySpan<int> groups = default, CssParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Mutate(rule, index, groups, Change.Insert, false, options, cancellationToken);
    }

    /// <summary>
    /// The sheet without one rule (CSSOM "remove a CSS rule"). Nothing is parsed. The rule's text and the white space after it are taken
    /// out; comments around it stay.
    /// </summary>
    /// <param name="index">The rule's index, counted as for <see cref="InsertRule"/>.</param>
    /// <param name="groups">The grouping rules that lead to the list, as for <see cref="InsertRule"/>.</param>
    /// <param name="options">Limits; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The new sheet.</returns>
    /// <exception cref="DomException">
    /// <c>IndexSizeError</c>: there is no such rule. <c>InvalidStateError</c>: the rule is <c>@namespace</c> and the list has rules other
    /// than <c>@import</c> and <c>@namespace</c>.
    /// </exception>
    public Stylesheet DeleteRule(int index, ReadOnlySpan<int> groups = default, CssParseOptions? options = null, CancellationToken cancellationToken = default)
        => Mutate(null, index, groups, Change.Delete, false, options, cancellationToken);

    /// <summary>
    /// The sheet with one rule exchanged for another, as <see cref="DeleteRule"/> and then <see cref="InsertRule"/> at the same index, except
    /// that the text around the old rule stays as it is. Only <paramref name="rule"/> is parsed.
    /// </summary>
    /// <param name="rule">The text of the new rule.</param>
    /// <param name="index">The index of the rule to replace.</param>
    /// <param name="groups">The grouping rules that lead to the list, as for <see cref="InsertRule"/>.</param>
    /// <param name="options">Limits; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the parse.</param>
    /// <returns>The new sheet.</returns>
    /// <exception cref="DomException">As for <see cref="DeleteRule"/> and <see cref="InsertRule"/>.</exception>
    public Stylesheet ReplaceRule(string rule, int index, ReadOnlySpan<int> groups = default, CssParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Mutate(rule, index, groups, Change.Replace, false, options, cancellationToken);
    }

    /// <summary>The number of rules in a list, counted as for <see cref="InsertRule"/>. Does not build <see cref="Tree"/>.</summary>
    /// <param name="groups">The grouping rules that lead to the list, as for <see cref="InsertRule"/>.</param>
    public int CountRules(ReadOnlySpan<int> groups = default)
    {
        RuleList list = Rules_().Root;
        foreach (int g in groups)
        {
            list = Open(list, g).Inner!;
        }

        return list.Parts.Count;
    }

    // The size of the text and the number of tokens, without building the tree.
    internal (long Length, long Tokens) Measure()
    {
        CssTree? tree = Volatile.Read(ref _tree);
        return tree is null ? (_rules!.Length, _rules.Tokens) : (tree.Text.Length, tree.TokenTotal);
    }

    private enum Change
    {
        Insert,
        Delete,
        Replace,
    }

    // A stretch of the source of an earlier parse, whole tokens.
    private readonly record struct Piece(CssTree Source, int From, int To);

    private sealed class Part
    {
        // The rule's row in Source.
        public required CssTree Source { get; init; }

        public required int Item { get; init; }

        // Set once a mutation has gone into a grouping rule: its rules apart, between its head ("@media x {") and its "}".
        public RuleList? Inner { get; init; }

        // What follows the rule up to the next one.
        public required Piece[] After { get; init; }

        public CssNode Node => new(Source, Item);
    }

    private sealed class RuleList
    {
        public required Piece[] Before { get; init; }

        public required ImmutableList<Part> Parts { get; init; }
    }

    private sealed class SheetRules
    {
        public required RuleList Root { get; init; }

        public required long Length { get; init; }

        public required long Tokens { get; init; }

        // The source nests past the limit: what follows the overflow is unreadable, so the sheet takes no mutation.
        public bool TooDeep { get; init; }
    }

    // ---- mutation ----

    private Stylesheet Mutate(string? rule, int index, ReadOnlySpan<int> groups, Change change, bool constructed, CssParseOptions? options,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CssParseOptions o = options ?? CssParseOptions.Default;
        SheetRules state = Rules_();
        if (state.TooDeep)
        {
            throw new CssLimitExceededException(CssLimit.NestingDepth, o.MaxNestingDepth);
        }

        // Down to the list, remembering the way back.
        var path = new List<(RuleList List, int Index, Part Part)>(groups.Length);
        RuleList list = state.Root;
        long length = state.Length, tokens = state.Tokens;
        foreach (int g in groups)
        {
            Part part = Open(list, g);

            // Listing a group's rules the first time may end or drop what its text left open at the end.
            if (list.Parts[g] is { Inner: null } whole)
            {
                Count(whole, -1, ref length, ref tokens);
                Count(part, 1, ref length, ref tokens);
            }

            path.Add((list, g, part));
            list = part.Inner!;
        }

        int count = list.Parts.Count;
        if ((uint)index > (uint)count || (change != Change.Insert && index == count))
        {
            throw new DomException(DomExceptionKind.IndexSizeError, "The rule index is out of range.");
        }

        Part? added = rule is null ? null : NewPart(rule, groups.Length, constructed, state.Root, o, cancellationToken);
        if (change != Change.Insert)
        {
            Part old = list.Parts[index];
            if (IsNamespace(old.Node) && HasOtherThanImportAndNamespace(list))
            {
                throw new DomException(DomExceptionKind.InvalidStateError, "An @namespace rule cannot be removed from a sheet with other rules.");
            }
        }

        if (added is not null)
        {
            CheckPlace(added.Node, list, index, change == Change.Replace ? index + 1 : index, groups.Length > 0);
        }

        ImmutableList<Part> parts = list.Parts;
        Piece[] before = list.Before;
        if (change == Change.Insert)
        {
            parts = parts.Insert(index, added!);
            Count(added!, 1, ref length, ref tokens);
        }
        else
        {
            Part old = parts[index];
            Count(old, -1, ref length, ref tokens);
            if (change == Change.Replace)
            {
                var part = new Part { Source = added!.Source, Item = added.Item, After = old.After };
                parts = parts.SetItem(index, part);

                // The new part takes over the old one's trailing text; its own line feed is not used.
                CountPiece(Body(added.Node), 1, ref length, ref tokens);
                Count(old.After, 1, ref length, ref tokens);
            }
            else
            {
                Piece[] rest = WithoutLeadingSpace(old.After);
                Count(rest, 1, ref length, ref tokens);
                parts = parts.RemoveAt(index);
                if (index == 0)
                {
                    before = Join(before, rest);
                }
                else
                {
                    Part prev = parts[index - 1];
                    parts = parts.SetItem(index - 1, new Part { Source = prev.Source, Item = prev.Item, Inner = prev.Inner, After = Join(prev.After, rest) });
                }
            }
        }

        if (length > o.MaxInputLength)
        {
            throw new CssLimitExceededException(CssLimit.InputLength, o.MaxInputLength);
        }

        if (tokens > o.MaxTokens)
        {
            throw new CssLimitExceededException(CssLimit.TokenCount, o.MaxTokens);
        }

        var changed = new RuleList { Before = before, Parts = parts };
        for (int i = path.Count - 1; i >= 0; i--)
        {
            (RuleList parent, int at, Part part) = path[i];
            changed = new RuleList
            {
                Before = parent.Before,
                Parts = parent.Parts.SetItem(at, new Part { Source = part.Source, Item = part.Item, Inner = changed, After = part.After }),
            };
        }

        return new Stylesheet(new SheetRules { Root = changed, Length = length, Tokens = tokens }, Location);
    }

    internal Stylesheet MutateConstructed(string? rule, int index, ReadOnlySpan<int> groups, bool replace, CssParseOptions? options, CancellationToken cancellationToken)
        => Mutate(rule, index, groups, rule is null ? Change.Delete : replace ? Change.Replace : Change.Insert, true, options, cancellationToken);

    private static Part Open(RuleList list, int index)
    {
        if ((uint)index >= (uint)list.Parts.Count)
        {
            throw new ArgumentOutOfRangeException(nameof(index), "No rule has that index.");
        }

        Part part = list.Parts[index];
        CssNode node = part.Node;
        if (node.AtRuleKind is not (AtRuleKind.Media or AtRuleKind.Supports or AtRuleKind.Layer or AtRuleKind.Container) || !node.HasBlock)
        {
            throw new ArgumentException("The rule is not an @media, @supports, @layer or @container block.", nameof(index));
        }

        if (part.Inner is not null)
        {
            return part;
        }

        ref readonly Item item = ref part.Source.Items[part.Item];
        int from = part.Source.Tokens[item.Open].End;
        int to = item.Close >= 0 ? part.Source.Tokens[item.Close].Start : part.Source.Text.Length;
        return new Part { Source = part.Source, Item = part.Item, Inner = Split(part.Source, part.Item, from, to, true, default), After = part.After };
    }

    // ---- the first mutation of a parsed sheet ----

    private SheetRules Rules_()
    {
        if (Volatile.Read(ref _rules) is { } rules)
        {
            return rules;
        }

        CssTree tree = _tree!;
        if (tree.NestingLimitReached)
        {
            rules = new SheetRules
            {
                Root = Split(tree, 0, 0, tree.Text.Length, false, default),
                Length = tree.Text.Length,
                Tokens = tree.TokenTotal,
                TooDeep = true,
            };
        }
        else
        {
            RuleList root = Split(tree, 0, 0, tree.Text.Length, false, default);
            root = CloseTail(tree, root);
            long length = 0, tokens = 0;
            Count(root.Before, 1, ref length, ref tokens);
            foreach (Part p in root.Parts)
            {
                Count(p, 1, ref length, ref tokens);
            }

            rules = new SheetRules { Root = root, Length = length, Tokens = tokens };
        }

        return Interlocked.CompareExchange(ref _rules, rules, null) ?? rules;
    }

    private static bool IsRule(in Item item, CssTree tree, int index) =>
        item.Kind == CssNodeKind.QualifiedRule || (item.Kind == CssNodeKind.AtRule && new CssNode(tree, index).AtRuleKind != AtRuleKind.Charset);

    // The list in [from, to) of a container. In a group, a last construct that nothing ends would run into a rule put after it, so it is
    // ended (a statement or a declaration) or left out (discarded source).
    private static RuleList Split(CssTree tree, int container, int from, int to, bool inGroup, CancellationToken cancellationToken)
    {
        var rules = new List<int>();
        int last = -1;
        for (int i = tree.Items[container].FirstChild; i >= 0; i = tree.Items[i].NextSibling)
        {
            last = i;
            if (IsRule(tree.Items[i], tree, i))
            {
                rules.Add(i);
            }
        }

        // The gaps are cut from the text itself, except where the tail needs another stretch.
        var gaps = new List<(Piece Replaced, Piece[] With)>(0);
        if (inGroup && last >= 0)
        {
            Item item = tree.Items[last];
            if (item.Kind == CssNodeKind.Invalid)
            {
                gaps.Add((new Piece(tree, item.Start, item.End), []));
            }
            else if (item.Semi < 0 && (item.Flags & Item.HasBlock) == 0 && item.Kind != CssNodeKind.QualifiedRule)
            {
                CssTree closed = CssTree.ParseBlockContents(tree.Text[item.Start..item.End] + ";", Unlimited, cancellationToken);
                if (rules.Count > 0 && rules[^1] == last)
                {
                    rules.RemoveAt(rules.Count - 1);
                    List<Part> head = Parts(tree, rules, item.Start, gaps);
                    head.Add(new Part { Source = closed, Item = 1, After = Cut(tree, item.End, to) });
                    return new RuleList { Before = Cut(tree, from, rules.Count == 0 ? item.Start : tree.Items[rules[0]].Start), Parts = ImmutableList.CreateRange(head) };
                }

                gaps.Add((new Piece(tree, item.Start, item.End), [new Piece(closed, 0, closed.Text.Length)]));
            }
        }

        List<Part> parts = Parts(tree, rules, to, gaps);
        Piece[] before = Gap(tree, from, rules.Count == 0 ? to : tree.Items[rules[0]].Start, gaps);
        return new RuleList { Before = before, Parts = ImmutableList.CreateRange(parts) };
    }

    private static List<Part> Parts(CssTree tree, List<int> rules, int to, List<(Piece Replaced, Piece[] With)> gaps)
    {
        var parts = new List<Part>(rules.Count + 1);
        for (int r = 0; r < rules.Count; r++)
        {
            int next = r + 1 < rules.Count ? tree.Items[rules[r + 1]].Start : to;
            parts.Add(new Part { Source = tree, Item = rules[r], After = Gap(tree, tree.Items[rules[r]].End, next, gaps) });
        }

        return parts;
    }

    private static Piece[] Cut(CssTree tree, int from, int to) => to > from ? [new Piece(tree, from, to)] : [];

    private static Piece[] Gap(CssTree tree, int from, int to, List<(Piece Replaced, Piece[] With)> replaced)
    {
        foreach ((Piece r, Piece[] with) in replaced)
        {
            if (r.From >= from && r.To <= to)
            {
                return [.. Cut(tree, from, r.From), .. with, .. Cut(tree, r.To, to)];
            }
        }

        return Cut(tree, from, to);
    }

    // Parsing what is already part of a sheet again must not meet a lower limit than the one the sheet was parsed with.
    private static CssParseOptions Unlimited { get; } = new() { MaxInputLength = int.MaxValue, MaxTokens = int.MaxValue, MaxNestingDepth = int.MaxValue };

    // At the end of the text, CSS Syntax closes whatever is open. Text that is going to be followed by another rule has to say so.
    private static RuleList CloseTail(CssTree tree, RuleList root)
    {
        string text = tree.Text;
        int end = text.Length;

        // An unterminated comment would swallow what comes after it.
        if (tree.CommentCount > 0 && tree.CommentOffsets[tree.CommentInts - 1] == end)
        {
            int start = tree.CommentOffsets[tree.CommentInts - 2];
            if (end - start < 4 || !text.EndsWith("*/", StringComparison.Ordinal))
            {
                end = start;
            }
        }

        int last = -1;
        for (int i = tree.Items[0].FirstChild; i >= 0; i = tree.Items[i].NextSibling)
        {
            last = i;
        }

        // Discarded source that reaches the end would take the next rule's text into its own, and so would an unended @charset, which is no rule
        // that could be ended.
        bool cut = last >= 0 && (tree.Items[last].Kind == CssNodeKind.Invalid
            || (!IsRule(tree.Items[last], tree, last) && !IsTerminated(tree.Items[last])));
        if (cut)
        {
            end = Math.Min(end, tree.Items[last].Start);
        }

        if (last >= 0 && !cut && IsRule(tree.Items[last], tree, last) && !IsTerminated(tree.Items[last]))
        {
            Item item = tree.Items[last];
            string closedText = Close(text[item.Start..Math.Max(item.Start, Math.Min(item.End, end))], item.Kind == CssNodeKind.AtRule, default);
            CssTree closed = CssTree.ParseStylesheet(closedText, Unlimited);
            var part = new Part { Source = closed, Item = 1, After = Trim(root.Parts[^1].After, end) };
            return new RuleList { Before = root.Before, Parts = root.Parts.SetItem(root.Parts.Count - 1, part) };
        }

        if (end == text.Length)
        {
            return root;
        }

        return root.Parts.Count == 0
            ? new RuleList { Before = Trim(root.Before, end), Parts = root.Parts }
            : new RuleList
            {
                Before = root.Before,
                Parts = root.Parts.SetItem(root.Parts.Count - 1, new Part
                {
                    Source = root.Parts[^1].Source,
                    Item = root.Parts[^1].Item,
                    After = Trim(root.Parts[^1].After, end),
                }),
            };

        static Piece[] Trim(Piece[] pieces, int end) =>
            [.. pieces.Where(p => p.From < end).Select(p => p with { To = Math.Min(p.To, end) })];
    }

    private static bool IsTerminated(in Item item) =>
        (item.Flags & Item.HasBlock) != 0 ? (item.Flags & Item.BlockClosed) != 0 : item.Semi >= 0;

    // The rule's text with what the end of input would have closed.
    private static string Close(string rule, bool atRule, CancellationToken cancellationToken)
    {
        var tokenizer = new CssTokenizer(rule, 0, rule.Length, int.MaxValue, false, true, null, 0, cancellationToken);
        tokenizer.Run();
        var open = new Stack<char>();
        for (int i = 0; i < tokenizer.Count; i++)
        {
            CssTokenKind kind = tokenizer.Tokens[i].Kind;
            char closer = kind switch
            {
                CssTokenKind.LeftBrace => '}',
                CssTokenKind.LeftBracket => ']',
                CssTokenKind.LeftParen or CssTokenKind.Function => ')',
                _ => '\0',
            };
            if (closer != '\0')
            {
                open.Push(closer);
            }
            else if (open.Count > 0 && kind == open.Peek() switch { '}' => CssTokenKind.RightBrace, ']' => CssTokenKind.RightBracket, _ => CssTokenKind.RightParen })
            {
                open.Pop();
            }
        }

        var sb = new StringBuilder(rule);
        bool openComment = tokenizer.CommentCount > 0 && tokenizer.Comments[tokenizer.CommentCount - 1] == rule.Length
            && (rule.Length - tokenizer.Comments[tokenizer.CommentCount - 2] < 4 || !rule.EndsWith("*/", StringComparison.Ordinal));
        if (openComment)
        {
            sb.Append("*/");
        }
        else if (tokenizer.Count > 0)
        {
            Token last = tokenizer.Tokens[tokenizer.Count - 1];
            bool isString = last.Kind == CssTokenKind.QuotedString && (last.Flags & Token.Terminated) == 0;
            bool isUrl = last.Kind is CssTokenKind.Url or CssTokenKind.BadUrl && (last.Flags & Token.Terminated) == 0;

            int backslashes = 0;
            while (backslashes < rule.Length && rule[rule.Length - 1 - backslashes] == '\\')
            {
                backslashes++;
            }

            if (isString)
            {
                // A backslash at the end of input is dropped from a string; before a newline it is dropped too.
                sb.Append((backslashes & 1) != 0 ? "\n" : string.Empty).Append(rule[last.Start]);
            }
            else if ((backslashes & 1) != 0)
            {
                // Elsewhere it stands for U+FFFD.
                sb.Append('\uFFFD');
            }

            if (isUrl)
            {
                sb.Append(')');
            }
        }

        while (open.Count > 0)
        {
            sb.Append(open.Pop());
        }

        // A block that was just closed ends the rule; a statement needs its ";".
        if (atRule)
        {
            CssTree probe = CssTree.ParseStylesheet(sb.ToString(), Unlimited, cancellationToken);
            if (probe.ItemCount > 1 && !IsTerminated(probe.Items[1]))
            {
                sb.Append(';');
            }
        }

        return sb.ToString();
    }

    // ---- the new rule ----

    private static readonly string[] BlockAtRules =
    [
        "media", "supports", "layer", "container", "scope", "font-face", "keyframes", "-webkit-keyframes", "page", "property",
        "counter-style", "font-feature-values", "font-palette-values", "starting-style", "position-try", "view-transition",
    ];

    private static Part NewPart(string rule, int depth, bool constructed, RuleList root, CssParseOptions o, CancellationToken cancellationToken)
    {
        CssTree one = CssTree.ParseRule(rule, o, cancellationToken);
        if (one.NestingLimitReached)
        {
            throw new CssLimitExceededException(CssLimit.NestingDepth, o.MaxNestingDepth);
        }

        if (one.Error != CssParseError.None)
        {
            throw Syntax("The text is not exactly one rule.");
        }

        CssNode parsed = one.Nodes.First();
        bool atRule = parsed.Kind == CssNodeKind.AtRule;
        string text = parsed.Raw.ToString();
        if (!IsTerminated(one.Items[parsed.Index]))
        {
            text = Close(text, atRule, cancellationToken);
        }

        text += "\n";
        CssTree tree = depth == 0 ? CssTree.ParseStylesheet(text, o, cancellationToken) : CssTree.ParseBlockContents(text, o, cancellationToken);
        if (tree.NestingLimitReached || depth + MaxDepth(tree) > o.MaxNestingDepth)
        {
            throw new CssLimitExceededException(CssLimit.NestingDepth, o.MaxNestingDepth);
        }

        // Inside a block, "}" and ";" end things early.
        CssNodeList.Enumerator nodes = tree.Nodes.GetEnumerator();
        if (!nodes.MoveNext() || nodes.Current.Kind != parsed.Kind || nodes.Current.Range.Start != 0 || nodes.Current.Range.End != text.Length - 1)
        {
            throw Syntax("The text is not exactly one rule.");
        }

        CssNode node = nodes.Current;
        if (node.Kind == CssNodeKind.QualifiedRule)
        {
            CheckSelector(node, root);
        }
        else
        {
            CheckAtRule(node, constructed, depth > 0);
        }

        return new Part { Source = tree, Item = node.Index, After = [new Piece(tree, text.Length - 1, text.Length)] };
    }

    private static DomException Syntax(string message) => new(DomExceptionKind.SyntaxError, message);

    private static int MaxDepth(CssTree tree)
    {
        int depth = 0, max = 0;
        for (int i = 0; i < tree.MainCount; i++)
        {
            int match = tree.Match[i];
            if (match > i)
            {
                max = Math.Max(max, ++depth);
            }
            else if (match >= 0)
            {
                depth--;
            }
        }

        return max;
    }

    private static void CheckSelector(CssNode rule, RuleList root)
    {
        // @namespace rules come first, after @layer statements and @import rules.
        Dictionary<string, string>? namespaces = null;
        foreach (Part part in root.Parts)
        {
            CssNode n = part.Node;
            if (n.AsNamespace() is { } ns && ns.Uri is not null)
            {
                (namespaces ??= new(StringComparer.Ordinal))[ns.Prefix ?? string.Empty] = ns.Uri;
            }
            else if (n.AtRuleKind != AtRuleKind.Import && !IsLayerStatement(n))
            {
                break;
            }
        }

        SelectorParseOptions? options = namespaces is null ? null : new SelectorParseOptions { Namespaces = namespaces };
        ComponentValueList prelude = rule.Prelude.Trimmed();
        ReadOnlySpan<char> raw = prelude.Raw;
        bool valid = raw.Contains('&')
            ? SelectorList.TryParse(raw.ToString().Replace("&", ":scope", StringComparison.Ordinal), out _, options)
            : SelectorList.TryParse(prelude, out _, options);
        if (!valid)
        {
            throw Syntax("The rule's selector is invalid.");
        }
    }

    private static void CheckAtRule(CssNode rule, bool constructed, bool nested)
    {
        string name = rule.Name;
        if (rule.AtRuleKind == AtRuleKind.Import)
        {
            if (rule.HasBlock || rule.AsImport() is not { Url: not null })
            {
                throw Syntax("The @import rule is invalid.");
            }

            if (constructed)
            {
                throw Syntax("A constructed sheet takes no @import rule.");
            }
        }
        else if (rule.AtRuleKind == AtRuleKind.Namespace)
        {
            if (rule.HasBlock || rule.AsNamespace() is not { Uri: not null })
            {
                throw Syntax("The @namespace rule is invalid.");
            }
        }
        else
        {
            bool known = false;
            foreach (string at in BlockAtRules)
            {
                known |= string.Equals(at, name, StringComparison.OrdinalIgnoreCase);
            }

            // @layer also has a statement form.
            if (!known || (!rule.HasBlock && rule.AtRuleKind != AtRuleKind.Layer))
            {
                throw Syntax("The at-rule is unknown or misses its block.");
            }
        }

        if (nested && rule.AtRuleKind is AtRuleKind.Import or AtRuleKind.Namespace)
        {
            throw new DomException(DomExceptionKind.HierarchyRequest, "@import and @namespace cannot be inside a rule.");
        }
    }

    // ---- where CSS allows which rule ----

    private static bool IsLayerStatement(CssNode n) => n.AtRuleKind == AtRuleKind.Layer && !n.HasBlock;

    private static bool IsNamespace(CssNode n) => n.AtRuleKind == AtRuleKind.Namespace;

    private static bool HasOtherThanImportAndNamespace(RuleList list)
    {
        foreach (Part part in list.Parts)
        {
            if (part.Node.AtRuleKind is not (AtRuleKind.Import or AtRuleKind.Namespace))
            {
                return true;
            }
        }

        return false;
    }

    // The rule goes between the rules before "index" and those from "next" on. @import comes first, then @namespace; only @layer
    // statements may stand among them.
    private static void CheckPlace(CssNode rule, RuleList list, int index, int next, bool nested)
    {
        if (nested || IsLayerStatement(rule))
        {
            return;
        }

        AtRuleKind kind = rule.AtRuleKind;
        if (kind is AtRuleKind.Import or AtRuleKind.Namespace)
        {
            for (int i = 0; i < index; i++)
            {
                CssNode n = list.Parts[i].Node;
                if (!IsLayerStatement(n) && n.AtRuleKind != AtRuleKind.Import && !(kind == AtRuleKind.Namespace && IsNamespace(n)))
                {
                    throw Hierarchy();
                }
            }

            if (kind == AtRuleKind.Namespace)
            {
                CheckFollowing(list, next, importOnly: true);
                for (int i = 0; i < list.Parts.Count; i++)
                {
                    if ((i < index || i >= next) && list.Parts[i].Node.AtRuleKind is not (AtRuleKind.Import or AtRuleKind.Namespace))
                    {
                        throw new DomException(DomExceptionKind.InvalidStateError, "An @namespace rule cannot be added to a sheet with other rules.");
                    }
                }
            }
        }
        else
        {
            CheckFollowing(list, next, importOnly: false);
        }

        static void CheckFollowing(RuleList list, int next, bool importOnly)
        {
            for (int i = next; i < list.Parts.Count; i++)
            {
                CssNode n = list.Parts[i].Node;
                if (n.AtRuleKind == AtRuleKind.Import || (!importOnly && IsNamespace(n)))
                {
                    throw Hierarchy();
                }

                if (!IsLayerStatement(n) && !IsNamespace(n))
                {
                    return;
                }
            }
        }

        static DomException Hierarchy() => new(DomExceptionKind.HierarchyRequest, "CSS does not allow the rule at that place.");
    }

    // ---- sizes ----

    private static Piece Body(CssNode node) => new(node.Tree, node.Range.Start, node.Range.End);

    private static void CountPiece(Piece p, int sign, ref long length, ref long tokens)
    {
        length += sign * (long)(p.To - p.From);
        tokens += sign * (long)(LowerBound(p.Source, 0, p.Source.MainCount, p.To) - LowerBound(p.Source, 0, p.Source.MainCount, p.From)
            + LowerBound(p.Source, p.Source.MainCount, p.Source.TokenTotal, p.To) - LowerBound(p.Source, p.Source.MainCount, p.Source.TokenTotal, p.From));
    }

    private static void Count(Piece[] pieces, int sign, ref long length, ref long tokens)
    {
        foreach (Piece p in pieces)
        {
            CountPiece(p, sign, ref length, ref tokens);
        }
    }

    private static void Count(Part part, int sign, ref long length, ref long tokens)
    {
        var work = new Stack<Part>();
        work.Push(part);
        while (work.TryPop(out Part? p))
        {
            Count(p.After, sign, ref length, ref tokens);
            if (p.Inner is not { } inner)
            {
                CountPiece(Body(p.Node), sign, ref length, ref tokens);
                continue;
            }

            (Piece head, Piece foot) = Ends(p);
            CountPiece(head, sign, ref length, ref tokens);
            CountPiece(foot, sign, ref length, ref tokens);
            Count(inner.Before, sign, ref length, ref tokens);
            foreach (Part child in inner.Parts)
            {
                work.Push(child);
            }
        }
    }

    private static (Piece Head, Piece Foot) Ends(Part part)
    {
        ref readonly Item item = ref part.Source.Items[part.Item];
        Token open = part.Source.Tokens[item.Open], close = part.Source.Tokens[item.Close];
        return (new Piece(part.Source, item.Start, open.End), new Piece(part.Source, close.Start, close.End));
    }

    private static Piece[] Join(Piece[] a, Piece[] b) => a.Length == 0 ? b : b.Length == 0 ? a : [.. a, .. b];

    // A removed rule takes the white space after it along: what stood before it now meets what stood after that white space.
    private static Piece[] WithoutLeadingSpace(Piece[] after)
    {
        if (after.Length == 0)
        {
            return after;
        }

        Piece first = after[0];
        int t = LowerBound(first.Source, 0, first.Source.MainCount, first.From);
        if (t >= first.Source.MainCount || first.Source.Tokens[t].Start != first.From || first.Source.Tokens[t].Kind != CssTokenKind.Whitespace)
        {
            return after;
        }

        int from = first.Source.Tokens[t].End;
        return from >= first.To ? after[1..] : [first with { From = from }, .. after[1..]];
    }

    // The first token in [lo, hi) that starts at or after "offset".
    private static int LowerBound(CssTree tree, int lo, int hi, int offset)
    {
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (tree.Tokens[mid].Start < offset)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    // ---- putting the tree together ----

    private enum Role : byte
    {
        Plain,
        GroupHead,
        GroupFoot,
    }

    private CssTree Build()
    {
        SheetRules state = _rules!;

        // The pieces in text order, neighbours from one source joined.
        var pieces = new List<(Piece Piece, Role Role)>();
        var work = new Stack<(object Entry, Role Role)>();

        void PushPieces(Piece[] list)
        {
            for (int i = list.Length - 1; i >= 0; i--)
            {
                work.Push((list[i], Role.Plain));
            }
        }

        void PushList(RuleList list)
        {
            Part[] parts = [.. list.Parts];
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                work.Push((parts[i], Role.Plain));
            }

            PushPieces(list.Before);
        }

        PushList(state.Root);
        while (work.TryPop(out (object Entry, Role Role) entry))
        {
            if (entry.Entry is Piece piece)
            {
                if (entry.Role == Role.Plain && pieces.Count > 0 && pieces[^1].Role == Role.Plain
                    && ReferenceEquals(pieces[^1].Piece.Source, piece.Source) && pieces[^1].Piece.To == piece.From)
                {
                    pieces[^1] = (pieces[^1].Piece with { To = piece.To }, Role.Plain);
                }
                else
                {
                    pieces.Add((piece, entry.Role));
                }

                continue;
            }

            var p = (Part)entry.Entry;
            PushPieces(p.After);
            if (p.Inner is { } inner)
            {
                (Piece head, Piece foot) = Ends(p);
                work.Push((foot, Role.GroupFoot));
                PushList(inner);
                work.Push((head, Role.GroupHead));
            }
            else
            {
                work.Push((Body(p.Node), Role.Plain));
            }
        }

        CssTree tree = Concatenate(pieces, checked((int)state.Length));
        return Interlocked.CompareExchange(ref _tree, tree, null) ?? tree;
    }

    // The tree a parse of the pieces' text would give, copied from the parses the pieces come from.
    private static CssTree Concatenate(List<(Piece Piece, Role Role)> pieces, int length)
    {
        var ranges = new (int Main, int MainEnd, int Extra, int ExtraEnd)[pieces.Count];
        int mainCount = 0, extraCount = 0, commentInts = 0, itemCount = 1;
        for (int k = 0; k < pieces.Count; k++)
        {
            Piece p = pieces[k].Piece;
            CssTree s = p.Source;
            ranges[k] = (LowerBound(s, 0, s.MainCount, p.From), LowerBound(s, 0, s.MainCount, p.To),
                LowerBound(s, s.MainCount, s.TokenTotal, p.From), LowerBound(s, s.MainCount, s.TokenTotal, p.To));
            mainCount += ranges[k].MainEnd - ranges[k].Main;
            extraCount += ranges[k].ExtraEnd - ranges[k].Extra;
            commentInts += 2 * (FirstComment(s, p.To) - FirstComment(s, p.From));
            itemCount += FirstItem(s, p.To) - FirstItem(s, p.From);
        }

        var tokens = new Token[mainCount + extraCount];
        var match = new int[tokens.Length];
        var comments = new int[commentInts];
        var items = new Item[itemCount];
        items[0] = new Item { Kind = CssNodeKind.Root, Parent = -1, Start = 0, End = length, Name = -1, Colon = -1, Open = -1, Close = -1, Semi = -1 };
        var text = string.Create(length, pieces, static (span, list) =>
        {
            foreach ((Piece p, _) in list)
            {
                p.Source.Text.AsSpan(p.From, p.To - p.From).CopyTo(span);
                span = span[(p.To - p.From)..];
            }
        });

        var groups = new Stack<int>();
        int at = 0, main = 0, extra = mainCount, comment = 0, item = 1;
        for (int k = 0; k < pieces.Count; k++)
        {
            (Piece p, Role role) = pieces[k];
            CssTree s = p.Source;
            (int mainFrom, int mainTo, int extraFrom, int extraTo) = ranges[k];
            int shift = at - p.From;
            int mainShift = main - mainFrom;
            int extraShift = extra - extraFrom;
            CopyTokens(s, mainFrom, mainTo, shift, mainShift, tokens, match);
            CopyTokens(s, extraFrom, extraTo, shift, extraShift, tokens, match);

            for (int c = FirstComment(s, p.From), to = FirstComment(s, p.To); c < to; c++)
            {
                comments[comment++] = s.CommentOffsets[2 * c] + shift;
                comments[comment++] = s.CommentOffsets[(2 * c) + 1] + shift;
            }

            int first = FirstItem(s, p.From), end = FirstItem(s, p.To);
            int enclosing = groups.Count == 0 ? 0 : groups.Peek();
            for (int i = first; i < end; i++)
            {
                Item row = s.Items[i];
                bool extraValue = row.V0 >= s.MainCount && row.V1 > row.V0;
                row.Parent = row.Parent >= first ? item + (row.Parent - first) : enclosing;
                row.Start += shift;
                row.End += shift;
                row.V0 += extraValue ? extraShift : mainShift;
                row.V1 += extraValue ? extraShift : mainShift;
                row.Name = row.Name < 0 ? -1 : row.Name + mainShift;
                row.Colon = row.Colon < 0 ? -1 : row.Colon + mainShift;
                row.Open = row.Open < 0 ? -1 : row.Open + mainShift;
                row.Close = row.Close < 0 ? -1 : row.Close + mainShift;
                row.Semi = row.Semi < 0 ? -1 : row.Semi + mainShift;
                items[item + (i - first)] = row;
            }

            if (role == Role.GroupHead)
            {
                groups.Push(item);
            }
            else if (role == Role.GroupFoot)
            {
                int group = groups.Pop();
                int open = items[group].Open;
                items[group].Close = main;
                items[group].End = at + (p.To - p.From);
                match[open] = main;
                match[main] = open;
            }

            item += end - first;
            main += mainTo - mainFrom;
            extra += extraTo - extraFrom;
            at += p.To - p.From;
        }

        // Rows are in source order, parents before children, so each list is linked in one pass.
        var lastChild = new int[itemCount];
        for (int i = 0; i < itemCount; i++)
        {
            items[i].FirstChild = -1;
            items[i].NextSibling = -1;
        }

        for (int i = 1; i < itemCount; i++)
        {
            int parent = items[i].Parent;
            if (lastChild[parent] == 0)
            {
                items[parent].FirstChild = i;
            }
            else
            {
                items[lastChild[parent]].NextSibling = i;
            }

            lastChild[parent] = i;
        }

        return new CssTree(text, tokens, mainCount, match, comments, commentInts, items, itemCount, CssParseError.None, 0, 0, null)
        {
            TokenTotal = tokens.Length,
        };
    }

    // A group's head and foot hold one brace of a pair each; the caller joins them.
    private static void CopyTokens(CssTree source, int from, int to, int shift, int tokenShift, Token[] tokens, int[] match)
    {
        for (int i = from; i < to; i++)
        {
            Token t = source.Tokens[i];
            t.Start += shift;
            t.End += shift;
            if (t.Aux > 0)
            {
                t.Aux += shift;
            }

            tokens[i + tokenShift] = t;
            int m = source.Match[i];
            match[i + tokenShift] = m >= from && m < to ? m + tokenShift : -1;
        }
    }

    private static int FirstComment(CssTree tree, int offset)
    {
        int lo = 0, hi = tree.CommentCount;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (tree.CommentOffsets[2 * mid] < offset)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }

    // The first row after the root that starts at or after "offset".
    private static int FirstItem(CssTree tree, int offset)
    {
        int lo = 1, hi = tree.ItemCount;
        while (lo < hi)
        {
            int mid = (int)((uint)(lo + hi) >> 1);
            if (tree.Items[mid].Start < offset)
            {
                lo = mid + 1;
            }
            else
            {
                hi = mid;
            }
        }

        return lo;
    }
}
