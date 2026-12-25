using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// Selectors Level 4 parser over CSS component values. Nesting of functional pseudo-classes is bounded by
/// <see cref="SelectorLimits.MaxNesting"/> (checked before descending). A caller can raise that, so deep nesting also looks at the stack.
/// </summary>
internal static class SelectorParser
{
    internal enum Mode
    {
        List,
        Single,
    }

    private enum ListKind
    {
        /// <summary>Unforgiving complex selectors (top level, :not(), the "of S" of :nth-child()).</summary>
        Normal,

        /// <summary>Forgiving (:is(), :where()): invalid items are dropped (Selectors 4 §3.8).</summary>
        Forgiving,

        /// <summary>Relative selectors (:has()).</summary>
        Relative,
    }

    /// <summary>What the items of the logical pseudo-classes being parsed may contain, after ::part() or ::slotted().</summary>
    private enum Restriction : byte
    {
        None,

        /// <summary>After ::part(): items are single compounds of the pseudo-classes allowed there (CSS Shadow Parts 1 §4).</summary>
        AfterPart,

        /// <summary>After ::slotted(): no pseudo-class may follow, so no item is valid (CSS Scoping 1 §3.3).</summary>
        AfterSlotted,

        /// <summary>After a scrollbar pseudo-element: items are compounds of the scrollbar pseudo-classes.</summary>
        AfterScrollbar,
    }

    private sealed class State
    {
        /// <summary>The restriction on the items of the :is()/:where()/:not() being parsed; reset inside every other functional pseudo-class.</summary>
        public Restriction Restrict;

        /// <summary>True for the user-agent sheet, whose <c>:fullscreen</c> means the element's own flag and not a shadow host above it.</summary>
        public bool UserAgent;

        /// <summary>True while parsing the argument of :host(), :host-context() or ::slotted(): every complex selector must be one compound (the argument is a &lt;compound-selector&gt;).</summary>
        public bool CompoundOnly;

        public SelectorLimits Limits = SelectorLimits.Default;
        public IReadOnlyDictionary<string, string>? Namespaces;
        public int Complex;
        public int SimpleCount;
        public int NextId;
        public CssTree? Tree;

        /// <summary>Items a forgiving list kept only as text because they did not parse.</summary>
        public int Dropped;

        /// <summary>
        /// Set on the state of a validity probe (see <c>IsStableRaw</c>): only whether the item parses matters, so forgiving
        /// lists inside it skip building their own raw text, which keeps the probe linear in the item.
        /// </summary>
        public bool Probe;

        public Gathered Gathered = null!;
    }

    // The parts of the selectors being parsed, gathered in lists the thread keeps: a parser call takes what it added from the
    // end again, so calls nest, and only the arrays of a parsed selector are allocated.
    private sealed class Gathered
    {
        public readonly List<Simple> Parts = [];
        public readonly List<Compound> Compounds = [];
        public readonly List<Combinator> Combs = [];
        public readonly List<ComplexSelector> Items = [];

        // One array of each short length for the values of a prelude, which are only read while it is parsed: every rule of a
        // sheet comes through here. Taken out while in use, and emptied before it is put back so that it holds no sheet.
        private readonly ComponentValue[]?[] _values = new ComponentValue[]?[65];

        public ComponentValue[] RentValues(ComponentValueList list)
        {
            int n = 0;
            foreach (ComponentValue _ in list)
            {
                n++;
            }

            ComponentValue[]? spare = n < _values.Length ? _values[n] : null;
            if (spare is null)
            {
                spare = new ComponentValue[n];
            }
            else
            {
                _values[n] = null;
            }

            n = 0;
            foreach (ComponentValue cv in list)
            {
                spare[n++] = cv;
            }

            return spare;
        }

        public void ReturnValues(ComponentValue[] values)
        {
            if (values.Length < _values.Length)
            {
                Array.Clear(values);
                _values[values.Length] = values;
            }
        }

        public (int, int, int, int) Mark => (Parts.Count, Compounds.Count, Combs.Count, Items.Count);

        public void Back((int Parts, int Compounds, int Combs, int Items) mark)
        {
            Cut(Parts, mark.Parts);
            Cut(Compounds, mark.Compounds);
            Cut(Combs, mark.Combs);
            Cut(Items, mark.Items);
        }

        // A list that a huge selector grew is let go of.
        private static void Cut<T>(List<T> list, int count)
        {
            list.RemoveRange(count, list.Count - count);
            if (count == 0 && list.Capacity > 1024)
            {
                list.Capacity = 0;
            }
        }

        public static T[] Take<T>(List<T> list, int from)
        {
            var taken = new T[list.Count - from];
            list.CopyTo(from, taken, 0, taken.Length);
            list.RemoveRange(from, taken.Length);
            return taken;
        }
    }

    [ThreadStatic]
    private static Gathered? t_gathered;

    public static SelectorList ParseText(string text, SelectorParseOptions? options, Mode mode)
    {
        SelectorLimits limits = options?.Limits ?? SelectorLimits.Default;
        if (text.Length > limits.MaxLength)
        {
            throw new SelectorLimitExceededException(nameof(SelectorLimits.MaxLength));
        }

        CssTree tree;
        try
        {
            tree = CssTree.ParseComponentValueList(text);
        }
        catch (CssLimitExceededException)
        {
            throw new SelectorLimitExceededException(nameof(SelectorLimits.MaxNesting));
        }

        return ParseValues(tree.Values, options, mode);
    }

    public static bool TryParseText(string text, SelectorParseOptions? options, Mode mode, out SelectorList? list)
    {
        try
        {
            list = ParseText(text, options, mode);
            return true;
        }
        catch (SelectorSyntaxException)
        {
            list = null;
            return false;
        }
    }

    public static bool TryParseValues(ComponentValueList values, SelectorParseOptions? options, Mode mode, out SelectorList? list)
    {
        try
        {
            list = ParseValues(values, options, mode);
            return true;
        }
        catch (SelectorSyntaxException)
        {
            list = null;
            return false;
        }
    }

    public static SelectorList ParseValues(ComponentValueList values, SelectorParseOptions? options, Mode mode)
    {
        Gathered gathered = t_gathered ??= new();
        var mark = gathered.Mark;
        ComponentValue[] arr = gathered.RentValues(values);
        try
        {
            return ParseGathering(values, arr, options, mode, gathered);
        }
        finally
        {
            gathered.ReturnValues(arr);
            gathered.Back(mark);
        }
    }

    private static SelectorList ParseGathering(ComponentValueList values, ComponentValue[] arr, SelectorParseOptions? options, Mode mode, Gathered gathered)
    {
        var st = new State { Limits = options?.Limits ?? SelectorLimits.Default, Namespaces = options?.Namespaces, UserAgent = options?.UserAgent ?? false, Gathered = gathered };
        values.TryGetBounds(out st.Tree, out _, out _);
        if (arr.Length > st.Limits.MaxLength)
        {
            throw new SelectorLimitExceededException(nameof(SelectorLimits.MaxLength));
        }

        if (mode == Mode.Single)
        {
            if (HasTopLevelComma(arr, 0, arr.Length))
            {
                throw new SelectorSyntaxException("Not a valid complex selector.");
            }

            ComplexSelector? c = ParseComplex(st, arr, 0, arr.Length, false, 0, false, true);
            if (c is null)
            {
                throw new SelectorSyntaxException("Not a valid complex selector.");
            }

            if (st.Dropped > 0)
            {
                throw new SelectorSyntaxException("Contains an invalid forgiven item.");
            }

            return new SelectorList([c], false);
        }

        SelectorList? l = ParseList(st, arr, 0, arr.Length, ListKind.Normal, 0, false, true);
        if (l is null || l.Count == 0)
        {
            throw new SelectorSyntaxException("Not a valid selector list.");
        }

        return l;
    }

    // ---- lists and complex selectors ----

    // The default MaxNesting: the levels parsed before the stack is looked at. No more, since a level takes several frames of the parser and
    // 32 of them do not fit a 128 KB stack in code built without optimisation.
    private const int UncheckedNesting = 16;

    private static SelectorList? ParseList(State st, ComponentValue[] v, int s, int e, ListKind kind, int depth, bool insideHas, bool allowPseudoElement)
    {
        // A raised MaxNesting can allow more levels than the thread's stack holds; that ends as the same limit.
        if (depth > st.Limits.MaxNesting || (depth > UncheckedNesting && !RuntimeHelpers.TryEnsureSufficientExecutionStack()))
        {
            throw new SelectorLimitExceededException(nameof(SelectorLimits.MaxNesting));
        }

        List<ComplexSelector> items = st.Gathered.Items;
        int first = items.Count;
        int segStart = s;
        for (int i = s; i <= e; i++)
        {
            if (i < e && !IsComma(v[i]))
            {
                continue;
            }

            int a = segStart;
            int b = i;
            bool firstSegment = segStart == s;
            segStart = i + 1;
            Trim(v, ref a, ref b);
            if (a >= b)
            {
                if (kind == ListKind.Forgiving)
                {
                    // Selectors 4 §3.8: an empty item is forgiven. A lone empty argument leaves the list empty; with commas each empty
                    // item is kept as written (nothing), so ":is(,,,)" serializes as ":is(, , , )".
                    if (!firstSegment || i < e)
                    {
                        st.Dropped++;
                        items.Add(new ComplexSelector { Invalid = true, Raw = string.Empty, Id = st.NextId++ });
                    }

                    continue;
                }

                items.RemoveRange(first, items.Count - first);
                return null;
            }

            ComplexSelector? c = ParseComplex(st, v, a, b, kind == ListKind.Relative, depth, insideHas || kind == ListKind.Relative, allowPseudoElement);
            if (c is null)
            {
                if (kind == ListKind.Forgiving)
                {
                    // <any-value> (CSS Syntax 3, the "declaration value" production) has no unmatched closing token, so an item with
                    // one makes the whole selector invalid rather than forgiven. (A bad string stays forgiven: such an item is dropped.)
                    if (st.Tree is not null && HasBadToken(st.Tree, v[a].Token.Index, v[b - 1].Next))
                    {
                        items.RemoveRange(first, items.Count - first);
                        return null;
                    }

                    // Selectors 4 §3.8: the item is dropped from matching, but kept as written so the list serializes unchanged.
                    st.Dropped++;
                    // Serialized (not copied) so that an unclosed bracket in the item is closed and the text parses back the same.
                    string raw = st.Probe || st.Tree is null ? string.Empty : CssSerializer.Serialize(new ComponentValueList(st.Tree, v[a].Token.Index, v[b - 1].Next), keepQuotes: true);
                    if (!st.Probe && IsStableRaw(st, raw, depth, insideHas, allowPseudoElement))
                    {
                        items.Add(new ComplexSelector { Invalid = true, Raw = raw, Id = st.NextId++ });
                    }

                    continue;
                }

                items.RemoveRange(first, items.Count - first);
                return null;
            }

            items.Add(c);
        }

        return new SelectorList(Gathered.Take(items, first), kind == ListKind.Relative);
    }

    /// <summary>
    /// True when the text, written between the parentheses of a functional pseudo-class, reads back as exactly that one
    /// argument and serializes to the same text. Items for which it does not hold (a bad string, say) are dropped from the
    /// serialization rather than written in a form that would parse differently.
    /// </summary>
    private static bool IsStableRaw(State st, string raw, int depth, bool insideHas, bool allowPseudoElement)
    {
        if (raw.Length == 0)
        {
            return false;
        }

        try
        {
            CssTree t = CssTree.ParseComponentValueList(":is(" + raw + ")");
            int n = 0;
            ComponentValue only = default;
            foreach (ComponentValue cv in t.Values)
            {
                n++;
                only = cv;
            }

            if (n != 2 || only.Kind != ComponentValueKind.Function || !only.IsClosed)
            {
                return false;
            }

            // A bad-string token ends at a newline; once the newline is written as a space the text is a good string (or runs
            // into the next quote), so it never reads back as the same tokens.
            for (int i = 0; i < t.TokenCount; i++)
            {
                if (t.GetToken(i).Kind == CssTokenKind.BadString)
                {
                    return false;
                }
            }

            // The text must still be one list item: a comma at the top level would split it on the next parse.
            foreach (ComponentValue child in only.Children)
            {
                if (IsComma(child))
                {
                    return false;
                }
            }

            if (CssSerializer.Serialize(only.Children.Trimmed(), keepQuotes: true) != raw)
            {
                return false;
            }

            // Writing the item can repair it (an unclosed bracket gets its close, an unterminated string its quote), and a
            // repaired item may be a valid selector, which would then match on the next parse. Keep it only if it is still invalid.
            var probe = new State { Limits = st.Limits, Namespaces = st.Namespaces, Tree = t, Probe = true, Restrict = st.Restrict, CompoundOnly = st.CompoundOnly, Gathered = new() };
            ComponentValue[] arr = ToArray(only.Children);
            try
            {
                return ParseComplex(probe, arr, 0, arr.Length, false, depth, insideHas, allowPseudoElement) is null;
            }
            catch (SelectorLimitExceededException)
            {
                return false;
            }
        }
        catch (CssLimitExceededException)
        {
            return false;
        }
    }

    /// <summary>True when the tokens in [<paramref name="from"/>, <paramref name="to"/>) hold a closing parenthesis, bracket or brace that closes nothing.</summary>
    private static bool HasBadToken(CssTree tree, int from, int to)
    {
        var closers = new List<CssTokenKind>();
        for (int k = from; k < to && k < tree.TokenCount; k++)
        {
            switch (tree.GetToken(k).Kind)
            {
                case CssTokenKind.Function:
                case CssTokenKind.LeftParen:
                    closers.Add(CssTokenKind.RightParen);
                    break;
                case CssTokenKind.LeftBracket:
                    closers.Add(CssTokenKind.RightBracket);
                    break;
                case CssTokenKind.LeftBrace:
                    closers.Add(CssTokenKind.RightBrace);
                    break;
                case CssTokenKind.RightParen:
                case CssTokenKind.RightBracket:
                case CssTokenKind.RightBrace:
                {
                    CssTokenKind kind = tree.GetToken(k).Kind;
                    if (closers.Count == 0 || closers[^1] != kind)
                    {
                        return true;
                    }

                    closers.RemoveAt(closers.Count - 1);
                    break;
                }
            }
        }

        return false;
    }

    private static bool HasTopLevelComma(ComponentValue[] v, int s, int e)
    {
        for (int i = s; i < e; i++)
        {
            if (IsComma(v[i]))
            {
                return true;
            }
        }

        return false;
    }

    private static ComplexSelector? ParseComplex(State st, ComponentValue[] v, int s, int e, bool relative, int depth, bool insideHas, bool allowPe)
    {
        Gathered g = st.Gathered;
        int compounds = g.Compounds.Count, combs = g.Combs.Count;
        ComplexSelector? parsed = ParseComplexParts(st, v, s, e, relative, depth, insideHas, allowPe);
        g.Compounds.RemoveRange(compounds, g.Compounds.Count - compounds);
        g.Combs.RemoveRange(combs, g.Combs.Count - combs);
        return parsed;
    }

    private static ComplexSelector? ParseComplexParts(State st, ComponentValue[] v, int s, int e, bool relative, int depth, bool insideHas, bool allowPe)
    {
        Trim(v, ref s, ref e);
        if (s >= e)
        {
            return null;
        }

        if (++st.Complex > st.Limits.MaxComplexSelectors)
        {
            throw new SelectorLimitExceededException(nameof(SelectorLimits.MaxComplexSelectors));
        }

        int firstCompound = st.Gathered.Compounds.Count, firstComb = st.Gathered.Combs.Count;
        Combinator leading = Combinator.Descendant;
        int i = s;
        if (TryCombinator(v, i, e, out Combinator lead, out int used))
        {
            if (!relative)
            {
                return null;
            }

            leading = lead;
            i += used;
            while (i < e && v[i].IsWhitespace)
            {
                i++;
            }
        }

        while (true)
        {
            if (st.Gathered.Compounds.Count - firstCompound >= st.Limits.MaxCompounds)
            {
                throw new SelectorLimitExceededException(nameof(SelectorLimits.MaxCompounds));
            }

            Compound? k = ParseCompound(st, v, ref i, e, depth, insideHas, allowPe);
            if (k is null)
            {
                return null;
            }

            st.Gathered.Compounds.Add(k);
            int j = i;
            while (j < e && v[j].IsWhitespace)
            {
                j++;
            }

            if (j >= e)
            {
                break;
            }

            bool sawSpace = j > i;
            Combinator comb;
            if (TryCombinator(v, j, e, out comb, out int n))
            {
                j += n;
                while (j < e && v[j].IsWhitespace)
                {
                    j++;
                }

                if (j >= e)
                {
                    return null;
                }
            }
            else if (sawSpace)
            {
                comb = Combinator.Descendant;
            }
            else
            {
                return null;
            }

            st.Gathered.Combs.Add(comb);
            i = j;
        }

        Compound[] compounds = Gathered.Take(st.Gathered.Compounds, firstCompound);

        // The argument of :host() and ::slotted() is one compound, and what may follow ::part() or ::slotted() is limited; a forgiving
        // list drops an item that breaks either rule, and a strict one is invalid.
        if (st.CompoundOnly && compounds.Length != 1)
        {
            return null;
        }

        if (st.Restrict == Restriction.AfterScrollbar && (relative || !IsAllowedAfterScrollbar(compounds)))
        {
            return null;
        }

        if (st.Restrict == Restriction.AfterSlotted || (st.Restrict == Restriction.AfterPart && !IsAllowedAfterPart(compounds, relative)))
        {
            return null;
        }

        // A pseudo-element must end the selector.
        for (int c = 0; c < compounds.Length - 1; c++)
        {
            if (compounds[c].HasPseudoElement)
            {
                return null;
            }
        }

        var cs = new ComplexSelector
        {
            Compounds = compounds,
            Combs = Gathered.Take(st.Gathered.Combs, firstComb),
            Leading = leading,
            IsRelative = relative,
            HasPseudoElement = compounds[^1].HasPseudoElement,
            HasHostForm = Array.Exists(compounds, k => k.HasHostForm),
            Id = st.NextId++,
        };
        Finish(cs);
        return cs;
    }

    private static bool TryCombinator(ComponentValue[] v, int i, int e, out Combinator comb, out int used)
    {
        comb = Combinator.Descendant;
        used = 0;
        if (i >= e)
        {
            return false;
        }

        if (IsDelim(v[i], '>'))
        {
            comb = Combinator.Child;
            used = 1;
        }
        else if (IsDelim(v[i], '+'))
        {
            comb = Combinator.NextSibling;
            used = 1;
        }
        else if (IsDelim(v[i], '~'))
        {
            comb = Combinator.SubsequentSibling;
            used = 1;
        }
        else if (IsDelim(v[i], '|') && i + 1 < e && IsDelim(v[i + 1], '|'))
        {
            comb = Combinator.Column;
            used = 2;
        }

        return used > 0;
    }

    private static void Finish(ComplexSelector cs)
    {
        Specificity spec = default;
        SelectorDependencies deps = SelectorDependencies.None;
        foreach (Compound k in cs.Compounds)
        {
            foreach (Simple p in k.Parts)
            {
                spec += p.Specificity;
                deps |= p.Deps;
            }
        }

        foreach (Combinator c in cs.Combs)
        {
            if (c is Combinator.NextSibling or Combinator.SubsequentSibling)
            {
                deps |= SelectorDependencies.SiblingCombinator;
            }
            else if (c == Combinator.Column)
            {
                deps |= SelectorDependencies.NeverMatches;
            }
        }

        if (cs.IsRelative && cs.Leading is Combinator.NextSibling or Combinator.SubsequentSibling)
        {
            deps |= SelectorDependencies.SiblingCombinator;
        }

        if (cs.HasPseudoElement)
        {
            deps |= SelectorDependencies.NeverMatches;
        }

        cs.Specificity = spec;
        cs.Deps = deps;
        cs.SubjectMentionsHost = Array.Exists(cs.Compounds[^1].Parts, x => x.MentionsHost);

        // The bucket key of the rightmost compound: id, else class, else type.
        Compound last = cs.Compounds[^1];
        SelectorKey key = default;
        foreach (Simple p in last.Parts)
        {
            if (p.Kind == SimpleKind.Id)
            {
                key = new SelectorKey(SelectorKeyKind.Id, p.Name);
                break;
            }

            if (p.Kind == SimpleKind.Class && key.Kind != SelectorKeyKind.Class)
            {
                key = new SelectorKey(SelectorKeyKind.Class, p.Name);
            }
            else if (p.Kind == SimpleKind.Type && !p.IsUniversal && key.Kind == SelectorKeyKind.None)
            {
                key = new SelectorKey(SelectorKeyKind.Tag, p.LowerName);
            }
        }

        cs.Key = key;
    }

    // ---- compound selectors ----

    private static Compound? ParseCompound(State st, ComponentValue[] v, ref int i, int e, int depth, bool insideHas, bool allowPe)
    {
        List<Simple> gathered = st.Gathered.Parts;
        int first = gathered.Count;
        Compound? compound = ParseCompoundParts(st, v, ref i, e, depth, insideHas, allowPe);
        gathered.RemoveRange(first, gathered.Count - first);
        return compound;
    }

    private static Compound? ParseCompoundParts(State st, ComponentValue[] v, ref int i, int e, int depth, bool insideHas, bool allowPe)
    {
        List<Simple> parts = st.Gathered.Parts;
        int first = parts.Count;
        string? lastPe = null;
        int pos = i;

        // Type selector with optional namespace.
        if (pos < e)
        {
            if (TryParseType(st, v, ref pos, e, out Simple? type, out bool typeBad))
            {
                parts.Add(type!);
            }
            else if (typeBad)
            {
                return null;
            }
        }

        while (pos < e)
        {
            ComponentValue c = v[pos];
            Simple? s;
            if (c.Kind == ComponentValueKind.Token)
            {
                CssToken t = c.Token;
                if (lastPe is not null && (t.Kind == CssTokenKind.Hash || IsDelim(c, '.')))
                {
                    // Selectors 4 §3.6: only pseudo-classes may follow a pseudo-element in a compound.
                    return null;
                }

                if (t.Kind == CssTokenKind.Hash)
                {
                    if (!t.IsHashId)
                    {
                        return null;
                    }

                    string id = t.Value;
                    s = new Simple { Kind = SimpleKind.Id, Name = id, LowerName = AsciiLower(id), Specificity = new Specificity(1, 0, 0) };
                    pos++;
                }
                else if (IsDelim(c, '.'))
                {
                    if (pos + 1 >= e || v[pos + 1].Kind != ComponentValueKind.Token || v[pos + 1].Token.Kind != CssTokenKind.Ident)
                    {
                        return null;
                    }

                    string name = v[pos + 1].Token.Value;
                    s = new Simple { Kind = SimpleKind.Class, Name = name, LowerName = AsciiLower(name), Specificity = new Specificity(0, 1, 0) };
                    pos += 2;
                }
                else if (t.Kind == CssTokenKind.Colon)
                {
                    s = ParseColon(st, v, ref pos, e, depth, insideHas, allowPe, lastPe);
                    if (s is null)
                    {
                        return null;
                    }

                    if (s.Kind == SimpleKind.PseudoElement)
                    {
                        lastPe = s.Name;
                    }
                }
                else
                {
                    break;
                }
            }
            else if (c.Kind == ComponentValueKind.SimpleBlock && c.Token.Kind == CssTokenKind.LeftBracket)
            {
                if (lastPe is not null)
                {
                    return null;
                }

                s = ParseAttribute(st, c);
                if (s is null)
                {
                    return null;
                }

                pos++;
            }
            else
            {
                break;
            }

            parts.Add(s);
        }

        if (parts.Count == first)
        {
            return null;
        }

        st.SimpleCount += parts.Count - first;
        if (st.SimpleCount > st.Limits.MaxSimpleSelectors)
        {
            throw new SelectorLimitExceededException(nameof(SelectorLimits.MaxSimpleSelectors));
        }

        i = pos;
        var compound = new Compound { Parts = Gathered.Take(parts, first), HasPseudoElement = lastPe is not null };
        bool allHost = true;
        foreach (Simple p in compound.Parts)
        {
            if (p.Scope is ScopeKind.Host or ScopeKind.HostFunction or ScopeKind.HostContext)
            {
                compound.HasHostForm = true;
            }
            else
            {
                allHost = false;
                if (p.Scope == ScopeKind.Slotted)
                {
                    compound.Slotted = p;
                }
                else if (p.Scope == ScopeKind.Part)
                {
                    compound.Part = p;
                }
            }
        }

        compound.IsFeaturelessHost = compound.HasHostForm && allHost;
        return compound;
    }

    private static bool TryParseType(State st, ComponentValue[] v, ref int pos, int e, out Simple? type, out bool bad)
    {
        type = null;
        bad = false;
        ComponentValue c = v[pos];
        if (c.Kind != ComponentValueKind.Token)
        {
            return false;
        }

        CssTokenKind k = c.Token.Kind;
        string? prefix = null;
        NsKind ns = NsKind.Unspecified;
        int p = pos;
        string? name;
        bool universal;

        if (k == CssTokenKind.Ident || IsDelim(c, '*'))
        {
            bool nsFollows = p + 1 < e && IsDelim(v[p + 1], '|') && !(p + 2 < e && IsDelim(v[p + 2], '='));
            if (nsFollows)
            {
                if (k == CssTokenKind.Ident)
                {
                    prefix = c.Token.Value;
                    ns = NsKind.Specific;
                }
                else
                {
                    ns = NsKind.Any;
                }

                p += 2;
                if (p >= e || !ReadLocalName(v[p], out name, out universal))
                {
                    bad = true;
                    return false;
                }

                p++;
            }
            else
            {
                ReadLocalName(c, out name, out universal);
                p++;
            }
        }
        else if (IsDelim(c, '|') && !(pos + 1 < e && IsDelim(v[pos + 1], '|')))
        {
            ns = NsKind.None;
            p++;
            if (p >= e || !ReadLocalName(v[p], out name, out universal))
            {
                bad = true;
                return false;
            }

            p++;
        }
        else
        {
            return false;
        }

        string? uri = null;
        if (ns == NsKind.Specific)
        {
            if (st.Namespaces is null || !st.Namespaces.TryGetValue(prefix!, out uri))
            {
                bad = true;
                return false;
            }
        }
        else if (ns == NsKind.Unspecified && st.Namespaces is not null && st.Namespaces.TryGetValue(string.Empty, out string? def) && def.Length > 0)
        {
            ns = NsKind.Specific;
            uri = def;
            prefix = null;
        }

        type = new Simple
        {
            Kind = SimpleKind.Type,
            Name = name!,
            LowerName = AsciiLower(name!),
            IsUniversal = universal,
            Ns = ns,
            NsUri = uri,
            NsPrefix = ns == NsKind.Specific ? prefix : null,
            Specificity = universal ? default : new Specificity(0, 0, 1),
        };
        pos = p;
        return true;
    }

    private static bool ReadLocalName(ComponentValue c, out string? name, out bool universal)
    {
        name = null;
        universal = false;
        if (c.Kind != ComponentValueKind.Token)
        {
            return false;
        }

        if (c.Token.Kind == CssTokenKind.Ident)
        {
            name = c.Token.Value;
            return true;
        }

        if (IsDelim(c, '*'))
        {
            name = "*";
            universal = true;
            return true;
        }

        return false;
    }

    // ---- attribute selectors ----

    private static Simple? ParseAttribute(State st, ComponentValue block)
    {
        // A block still open at the end of the input is closed there (CSS Syntax 5.4.8), so [a=b and ::slotted(foo are valid.
        ComponentValue[] v = ToArray(block.Children);
        int e = v.Length;
        int i = 0;
        while (i < e && v[i].IsWhitespace)
        {
            i++;
        }

        if (i >= e)
        {
            return null;
        }

        NsKind ns = NsKind.Unspecified;
        string? prefix = null;
        string name;
        ComponentValue c = v[i];
        if (IsDelim(c, '*'))
        {
            if (i + 2 < e && IsDelim(v[i + 1], '|') && IsIdent(v[i + 2]))
            {
                ns = NsKind.Any;
                name = v[i + 2].Token.Value;
                i += 3;
            }
            else
            {
                return null;
            }
        }
        else if (IsDelim(c, '|'))
        {
            if (i + 1 < e && IsIdent(v[i + 1]))
            {
                ns = NsKind.None;
                name = v[i + 1].Token.Value;
                i += 2;
            }
            else
            {
                return null;
            }
        }
        else if (IsIdent(c))
        {
            if (i + 2 < e && IsDelim(v[i + 1], '|') && !IsDelim(v[i + 2], '='))
            {
                if (!IsIdent(v[i + 2]))
                {
                    return null;
                }

                ns = NsKind.Specific;
                prefix = c.Token.Value;
                name = v[i + 2].Token.Value;
                i += 3;
            }
            else
            {
                name = c.Token.Value;
                i++;
            }
        }
        else
        {
            return null;
        }

        string? uri = null;
        if (ns == NsKind.Specific && (st.Namespaces is null || !st.Namespaces.TryGetValue(prefix!, out uri)))
        {
            return null;
        }

        var s = new Simple
        {
            Kind = SimpleKind.Attribute,
            Name = name,
            LowerName = AsciiLower(name),
            Ns = ns,
            NsPrefix = prefix,
            NsUri = uri,
            Op = AttrOp.Exists,
            Specificity = new Specificity(0, 1, 0),
        };

        while (i < e && v[i].IsWhitespace)
        {
            i++;
        }

        if (i >= e)
        {
            return s;
        }

        if (IsDelim(v[i], '='))
        {
            s.Op = AttrOp.Equals;
            i++;
        }
        else
        {
            AttrOp op;
            if (IsDelim(v[i], '~'))
            {
                op = AttrOp.Includes;
            }
            else if (IsDelim(v[i], '|'))
            {
                op = AttrOp.DashMatch;
            }
            else if (IsDelim(v[i], '^'))
            {
                op = AttrOp.Prefix;
            }
            else if (IsDelim(v[i], '$'))
            {
                op = AttrOp.Suffix;
            }
            else if (IsDelim(v[i], '*'))
            {
                op = AttrOp.Substring;
            }
            else
            {
                return null;
            }

            if (i + 1 >= e || !IsDelim(v[i + 1], '='))
            {
                return null;
            }

            s.Op = op;
            i += 2;
        }

        while (i < e && v[i].IsWhitespace)
        {
            i++;
        }

        if (i >= e || v[i].Kind != ComponentValueKind.Token)
        {
            return null;
        }

        CssToken vt = v[i].Token;
        if (vt.Kind == CssTokenKind.Ident || (vt.Kind == CssTokenKind.QuotedString && vt.IsTerminated))
        {
            s.Value = vt.Value;
        }
        else
        {
            return null;
        }

        i++;
        while (i < e && v[i].IsWhitespace)
        {
            i++;
        }

        if (i < e)
        {
            if (IsIdent(v[i]))
            {
                string f = v[i].Token.Value;
                if (f.Length == 1 && f[0] is 'i' or 'I')
                {
                    s.Flag = 1;
                }
                else if (f.Length == 1 && f[0] is 's' or 'S')
                {
                    s.Flag = 2;
                }
                else
                {
                    return null;
                }

                i++;
                while (i < e && v[i].IsWhitespace)
                {
                    i++;
                }
            }

            if (i < e)
            {
                return null;
            }
        }

        return s;
    }

    // ---- pseudo-classes and pseudo-elements ----

    /// <summary>The names of the argument-less pseudo-classes the parser accepts; the DOM selector APIs are tested against this table so the two cannot drift.</summary>
    internal static IEnumerable<string> SimplePseudoClassNames => s_simplePseudo.Keys;

    private static readonly Dictionary<string, PseudoKind> s_simplePseudo = new(StringComparer.Ordinal)
    {
        ["root"] = PseudoKind.Root,
        ["empty"] = PseudoKind.Empty,
        ["first-child"] = PseudoKind.FirstChild,
        ["last-child"] = PseudoKind.LastChild,
        ["only-child"] = PseudoKind.OnlyChild,
        ["first-of-type"] = PseudoKind.FirstOfType,
        ["last-of-type"] = PseudoKind.LastOfType,
        ["only-of-type"] = PseudoKind.OnlyOfType,
        ["scope"] = PseudoKind.Scope,
        ["defined"] = PseudoKind.Defined,
        ["link"] = PseudoKind.Link,
        ["any-link"] = PseudoKind.AnyLink,
        ["visited"] = PseudoKind.Visited,
        ["hover"] = PseudoKind.Hover,
        ["active"] = PseudoKind.Active,
        ["focus"] = PseudoKind.Focus,
        ["focus-visible"] = PseudoKind.FocusVisible,
        ["focus-within"] = PseudoKind.FocusWithin,
        ["target"] = PseudoKind.Target,
        ["target-within"] = PseudoKind.TargetWithin,
        ["checked"] = PseudoKind.Checked,
        ["disabled"] = PseudoKind.Disabled,
        ["enabled"] = PseudoKind.Enabled,
        ["required"] = PseudoKind.Required,
        ["optional"] = PseudoKind.Optional,
        ["read-only"] = PseudoKind.ReadOnly,
        ["read-write"] = PseudoKind.ReadWrite,
        ["placeholder-shown"] = PseudoKind.PlaceholderShown,
        ["default"] = PseudoKind.Default,
        ["indeterminate"] = PseudoKind.Indeterminate,
        ["valid"] = PseudoKind.Valid,
        ["invalid"] = PseudoKind.Invalid,
        ["user-valid"] = PseudoKind.UserValid,
        ["user-invalid"] = PseudoKind.UserInvalid,
        ["popover-open"] = PseudoKind.PopoverOpen,
        ["modal"] = PseudoKind.Modal,
        ["fullscreen"] = PseudoKind.Fullscreen,
        ["-webkit-full-screen"] = PseudoKind.Fullscreen,
        ["in-range"] = PseudoKind.InRange,
        ["out-of-range"] = PseudoKind.OutOfRange,
        ["open"] = PseudoKind.Open,
        ["optimum"] = PseudoKind.MeterOptimum,
        ["suboptimum"] = PseudoKind.MeterSuboptimum,
        ["even-less-good"] = PseudoKind.MeterEvenLessGood,
        ["heading"] = PseudoKind.HeadingAny,

        // Valid selectors that match nothing here: they need script, user interaction, a shadow tree,
        // a document URL or a top layer.
        ["local-link"] = PseudoKind.Never,
        ["autofill"] = PseudoKind.Never,
        ["picture-in-picture"] = PseudoKind.Never,
        ["playing"] = PseudoKind.Playing,
        ["paused"] = PseudoKind.Paused,
        ["seeking"] = PseudoKind.Seeking,
        ["buffering"] = PseudoKind.Buffering,
        ["stalled"] = PseudoKind.Stalled,
        ["muted"] = PseudoKind.Muted,
        ["volume-locked"] = PseudoKind.VolumeLocked,
        ["current"] = PseudoKind.Never,
        ["past"] = PseudoKind.Never,
        ["future"] = PseudoKind.Never,
        ["target-current"] = PseudoKind.TargetCurrent,

        // :target-before and :target-after (CSS Overflow 5 section 3.3.1) need the order of the scroll markers, which the host keeps; no state feeds them.
        ["target-before"] = PseudoKind.Never,
        ["target-after"] = PseudoKind.Never,
        ["host"] = PseudoKind.Never,
        ["has-slotted"] = PseudoKind.HasSlotted,
        ["active-view-transition"] = PseudoKind.Never,
        ["xr-overlay"] = PseudoKind.Never,
        // Chrome accepts the scrollbar pseudo-classes anywhere; away from a scrollbar pseudo-element they match nothing.
        ["horizontal"] = PseudoKind.Never,
        ["vertical"] = PseudoKind.Never,
        ["decrement"] = PseudoKind.Never,
        ["increment"] = PseudoKind.Never,
        ["start"] = PseudoKind.Never,
        ["end"] = PseudoKind.Never,
        ["double-button"] = PseudoKind.Never,
        ["single-button"] = PseudoKind.Never,
        ["no-button"] = PseudoKind.Never,
        ["corner-present"] = PseudoKind.Never,
        ["window-inactive"] = PseudoKind.Never,
    };

    /// <summary>The pseudo-classes that may follow a scrollbar pseudo-element, and what each asks of the box's state.</summary>
    private static readonly Dictionary<string, Css.ScrollbarState> s_afterScrollbar = new(StringComparer.Ordinal)
    {
        ["horizontal"] = Css.ScrollbarState.Horizontal,
        ["vertical"] = Css.ScrollbarState.Vertical,
        ["decrement"] = Css.ScrollbarState.Decrement,
        ["increment"] = Css.ScrollbarState.Increment,
        ["start"] = Css.ScrollbarState.Start,
        ["end"] = Css.ScrollbarState.End,
        ["double-button"] = Css.ScrollbarState.DoubleButton,
        ["single-button"] = Css.ScrollbarState.SingleButton,
        ["no-button"] = Css.ScrollbarState.NoButton,
        ["corner-present"] = Css.ScrollbarState.CornerPresent,
        ["window-inactive"] = Css.ScrollbarState.WindowInactive,
        ["hover"] = Css.ScrollbarState.Hover,
        ["active"] = Css.ScrollbarState.Active,
        ["disabled"] = Css.ScrollbarState.Disabled,
        // Asks that the disabled state is absent.
        ["enabled"] = Css.ScrollbarState.None,
    };

    private static readonly HashSet<string> s_legacyPseudoElements = new(StringComparer.Ordinal) { "before", "after", "first-line", "first-letter" };

    private static readonly HashSet<string> s_pseudoElements = new(StringComparer.Ordinal)
    {
        "before", "after", "first-line", "first-letter", "marker", "placeholder", "selection", "backdrop", "file-selector-button",
        "cue", "cue-region", "slotted", "part", "highlight", "spelling-error", "grammar-error", "target-text", "details-content",
        "view-transition", "view-transition-group", "view-transition-image-pair", "view-transition-old", "view-transition-new",
        "picker-icon", "checkmark", "scroll-marker", "scroll-marker-group", "scroll-button", "picker", "column", "text-fragment",
        "search-text", "slider-thumb", "slider-track", "slider-fill",
    };

    private static Simple? ParseScrollbarPseudoClass(string lower) => !s_afterScrollbar.TryGetValue(lower, out Css.ScrollbarState flag)
        ? null
        : new Simple
        {
            Kind = SimpleKind.PseudoClass,
            Pseudo = flag == Css.ScrollbarState.None ? PseudoKind.ScrollbarEnabled : PseudoKind.ScrollbarState,
            ScrollbarFlag = flag,
            Name = lower,
            Specificity = new Specificity(0, 1, 0),
        };

    private static readonly HashSet<string> s_afterPseudoElement = new(StringComparer.Ordinal)
    {
        "hover", "active", "focus", "focus-visible", "focus-within", "target", "target-within",
    };

    private static readonly HashSet<string> s_afterPart = new(StringComparer.Ordinal)
    {
        "hover", "active", "focus", "focus-visible", "focus-within", "target", "target-within", "disabled", "enabled", "checked",
        "indeterminate", "default", "required", "optional", "read-only", "read-write", "placeholder-shown", "valid", "invalid",
        "in-range", "out-of-range", "open", "lang", "dir", "state", "is", "where", "not", "any-link", "link", "defined",
        "visited", "autofill", "popover-open", "modal", "fullscreen", "-webkit-full-screen", "picture-in-picture", "user-valid", "user-invalid", "playing",
        "paused", "seeking", "buffering", "stalled", "muted", "volume-locked", "past", "future", "active-view-transition",
        "active-view-transition-type", "xr-overlay",
    };

    /// <summary>The pseudo-elements that may follow ::slotted(): the tree-abiding ones (CSS Scoping 1 §3.3).</summary>
    private static readonly HashSet<string> s_afterSlotted = new(StringComparer.Ordinal)
    {
        "before", "after", "marker", "placeholder", "file-selector-button", "details-content", "picker", "picker-icon", "checkmark",
        "scroll-marker", "scroll-marker-group", "scroll-button",
    };

    /// <summary>
    /// True when one complex selector, written as an item of :is(), :where() or :not() after ::part(), holds only what may follow ::part()
    /// (CSS Shadow Parts 1 §4): one compound of state pseudo-classes, with no type, class, id, attribute, structural pseudo-class or pseudo-element.
    /// </summary>
    private static bool IsAllowedAfterPart(Compound[] compounds, bool relative)
    {
        if (relative || compounds.Length != 1 || compounds[0].HasPseudoElement)
        {
            return false;
        }

        foreach (Simple p in compounds[0].Parts)
        {
            bool ok = (p.Kind == SimpleKind.PseudoClass && s_afterPart.Contains(p.Name)) || p.Kind is SimpleKind.Lang or SimpleKind.Dir
                || (p.Kind == SimpleKind.Logical && p.Logical != LogicalKind.Has);
            if (!ok)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>True for one compound of scrollbar pseudo-classes and of :is(), :where() and :not() over such.</summary>
    private static bool IsAllowedAfterScrollbar(Compound[] compounds) => compounds.Length == 1 && !compounds[0].HasPseudoElement
        && Array.TrueForAll(compounds[0].Parts, p => (p.Kind == SimpleKind.PseudoClass && p.Pseudo is PseudoKind.ScrollbarState or PseudoKind.ScrollbarEnabled)
            || (p.Kind == SimpleKind.Logical && p.Logical != LogicalKind.Has));

    private static Simple? ParseColon(State st, ComponentValue[] v, ref int pos, int e, int depth, bool insideHas, bool allowPe, string? lastPe)
    {
        int p = pos + 1;
        bool doubleColon = false;
        if (p < e && v[p].Kind == ComponentValueKind.Token && v[p].Token.Kind == CssTokenKind.Colon)
        {
            doubleColon = true;
            p++;
        }

        if (p >= e)
        {
            return null;
        }

        ComponentValue c = v[p];
        string name;
        bool isFn;
        if (c.Kind == ComponentValueKind.Function)
        {
            isFn = true;
            name = c.Token.Value;
        }
        else if (IsIdent(c))
        {
            isFn = false;
            name = c.Token.Value;
        }
        else
        {
            return null;
        }

        string lower = AsciiLower(name);
        Simple? result;
        if (doubleColon || (!isFn && s_legacyPseudoElements.Contains(lower)))
        {
            // Selectors 4 §3.6: a pseudo-element may follow another only when that one is a tree-abiding or shadow-part
            // pseudo-element (::part(), ::slotted()).
            // After ::part() any pseudo-element but another ::part() or a ::slotted() may follow; after ::slotted() only the tree-abiding ones
            // (CSS Shadow Parts 1 §4, CSS Scoping 1 §3.3).
            // CSS Pseudo-Elements 4 §4.2: ::before::marker and ::after::marker are valid, the marker of a generated list item; no other pseudo-element chains.
            bool markerOfGenerated = lastPe is "before" or "after" && doubleColon && !isFn && lower == "marker";
            // CSS Multicol 2: ::column::scroll-marker and ::column::scroll-marker-group are the markers and marker group of a column.
            // WPT css-multicol/parsing/column-pseudo-valid.html also takes ::column after the generated boxes ::before and ::after.
            bool ofColumn = (lastPe == "column" && doubleColon && !isFn && lower is "scroll-marker" or "scroll-marker-group")
                || (lastPe is "before" or "after" && doubleColon && !isFn && lower == "column");
            // Chrome also takes a scrollbar pseudo-element after ::details-content.
            bool ofContent = lastPe == "details-content" && doubleColon && !isFn && Css.PseudoNames.IsScrollbarName(lower);
            if (!allowPe || lastPe == "slotted" && !s_afterSlotted.Contains(lower) || lastPe == "part" && lower is "part" or "slotted"
                || lastPe is not null and not ("part" or "slotted") && !markerOfGenerated && !ofColumn && !ofContent)
            {
                return null;
            }

            result = ParsePseudoElement(st, c, lower, isFn, depth, insideHas);
        }
        else
        {
            bool afterScrollbar = Css.PseudoNames.IsScrollbarName(lastPe);
            bool onScrollbar = afterScrollbar || st.Restrict == Restriction.AfterScrollbar;
            if (onScrollbar && !(s_afterScrollbar.ContainsKey(lower) ? !isFn : isFn && lower is "is" or "where" or "not"))
            {
                return null;
            }

            if (lastPe is not null && !afterScrollbar)
            {
                // After a pseudo-element only the pseudo-classes that do not depend on tree position may follow: user-action
                // ones, and after ::part() also the element-state ones. After ::slotted() only :is() and :where() parse, and every
                // item of theirs is invalid (see below).
                // ::highlight() takes no pseudo-class after it (WPT css-highlight-api/highlight-pseudo-parsing.html).
                bool ok = lastPe != "highlight" && (lastPe == "part" ? s_afterPart.Contains(lower) : lastPe == "slotted" ? lower is "is" or "where" : s_afterPseudoElement.Contains(lower) || (lastPe == "scroll-marker" && lower is "target-current" or "target-before" or "target-after" or "is" or "where" or "not")
                    // CSS Overflow 5 section 3.4: a scroll button is a button-like box that matches :enabled or :disabled by whether its container can scroll that way.
                    || (lastPe == "scroll-button" && lower is "enabled" or "disabled")
                    || (lastPe == "selection" && lower == "window-inactive"));

                // Chrome takes no :target after the parts of a form control.
                ok &= !(lower is "target" or "target-within" && lastPe is "-webkit-color-swatch-wrapper" or "-webkit-color-swatch"
                    or "-webkit-inner-spin-button" or "-webkit-search-cancel-button");
                if (!ok)
                {
                    return null;
                }
            }

            Restriction saved = st.Restrict;
            if (afterScrollbar)
            {
                st.Restrict = Restriction.AfterScrollbar;
            }
            else if (lastPe == "part" && lower is "is" or "where" or "not")
            {
                st.Restrict = Restriction.AfterPart;
            }
            else if (lastPe == "slotted")
            {
                st.Restrict = Restriction.AfterSlotted;
            }

            result = isFn ? ParseFunctionalPseudoClass(st, c, lower, depth, insideHas) : onScrollbar ? ParseScrollbarPseudoClass(lower) : ParseSimplePseudoClass(lower);
            if (st.UserAgent && result is { Pseudo: PseudoKind.Fullscreen })
            {
                result.Pseudo = PseudoKind.FullscreenElement;
            }

            st.Restrict = saved;
            if (result is not null && lastPe == "slotted")
            {
                // Every argument item was dropped; the selector reads as written in a stylesheet but not as a complex selector.
                st.Dropped++;
            }
        }

        if (result is null)
        {
            return null;
        }

        pos = p + 1;
        return result;
    }

    private static Simple? ParseSimplePseudoClass(string lower)
    {
        if (!s_simplePseudo.TryGetValue(lower, out PseudoKind kind))
        {
            return null;
        }

        var s = new Simple { Kind = SimpleKind.PseudoClass, Pseudo = kind, Name = lower, Specificity = new Specificity(0, 1, 0), Scope = lower == "host" ? ScopeKind.Host : ScopeKind.None, MentionsHost = lower == "host" };
        s.Deps = kind switch
        {
            PseudoKind.Root or PseudoKind.Link or PseudoKind.AnyLink or PseudoKind.Visited or PseudoKind.HeadingAny or PseudoKind.HasSlotted => SelectorDependencies.None,
            PseudoKind.Empty => SelectorDependencies.Empty,
            PseudoKind.FirstChild or PseudoKind.LastChild or PseudoKind.OnlyChild or PseudoKind.FirstOfType or PseudoKind.LastOfType or PseudoKind.OnlyOfType => SelectorDependencies.Structural,
            PseudoKind.Scope => SelectorDependencies.Scope,
            PseudoKind.Hover => SelectorDependencies.Hover,
            PseudoKind.Active => SelectorDependencies.Active,
            PseudoKind.Focus or PseudoKind.FocusVisible => SelectorDependencies.Focus,
            PseudoKind.FocusWithin => SelectorDependencies.FocusWithin,
            PseudoKind.Target or PseudoKind.TargetWithin or PseudoKind.TargetCurrent => SelectorDependencies.Target,
            PseudoKind.Defined or PseudoKind.State => SelectorDependencies.CustomState,
            PseudoKind.Never => SelectorDependencies.NeverMatches,
            PseudoKind.Playing or PseudoKind.Paused or PseudoKind.Seeking or PseudoKind.Buffering or PseudoKind.Stalled or PseudoKind.Muted or PseudoKind.VolumeLocked => SelectorDependencies.HostState,
            PseudoKind.Open => SelectorDependencies.FormState | SelectorDependencies.HostState,
            PseudoKind.Checked or PseudoKind.Disabled or PseudoKind.Enabled or PseudoKind.Indeterminate or PseudoKind.ReadOnly or PseudoKind.ReadWrite
                or PseudoKind.PlaceholderShown or PseudoKind.InRange or PseudoKind.OutOfRange
                or PseudoKind.Valid or PseudoKind.Invalid or PseudoKind.UserValid or PseudoKind.UserInvalid or PseudoKind.PopoverOpen or PseudoKind.Modal or PseudoKind.Fullscreen
                => SelectorDependencies.FormState | SelectorDependencies.ScriptFormState,
            _ => SelectorDependencies.FormState,
        };
        return s;
    }

    private static Simple? ParseFunctionalPseudoClass(State st, ComponentValue fn, string lower, int depth, bool insideHas)
    {
        // Only the logical pseudo-classes pass the restrictions on to their items; any other argument is its own selector context.
        Restriction restrict = st.Restrict;
        bool compoundOnly = st.CompoundOnly;
        if (lower is not ("is" or "where" or "not"))
        {
            st.Restrict = Restriction.None;
            st.CompoundOnly = false;
        }

        Simple? result = ParseFunctionalCore(st, fn, lower, depth, insideHas);
        st.Restrict = restrict;
        st.CompoundOnly = compoundOnly;
        return result;
    }

    private static Simple? ParseFunctionalCore(State st, ComponentValue fn, string lower, int depth, bool insideHas)
    {
        ComponentValue[] args = ToArray(fn.Children);
        switch (lower)
        {
            case "not":
            case "is":
            case "where":
            case "has":
            {
                bool isHas = lower == "has";
                if (isHas && insideHas)
                {
                    return null;
                }

                ListKind kind = isHas ? ListKind.Relative : lower == "not" ? ListKind.Normal : ListKind.Forgiving;
                SelectorList? sub = ParseList(st, args, 0, args.Length, kind, depth + 1, insideHas, false);
                if (sub is null || (kind != ListKind.Forgiving && sub.Count == 0))
                {
                    return null;
                }

                // On a scrollbar pseudo-element Chrome forgives nothing: every item must be valid there.
                if (st.Restrict == Restriction.AfterScrollbar && (sub.Count == 0 || Array.Exists(sub.Items, x => x.Invalid)))
                {
                    return null;
                }

                bool mentionsHost = false;
                if (!isHas)
                {
                    foreach (ComplexSelector item in sub.Items)
                    {
                        mentionsHost |= !item.Invalid && Array.Exists(item.Compounds[^1].Parts, x => x.MentionsHost);
                    }
                }

                return new Simple
                {
                    MentionsHost = mentionsHost,
                    Kind = SimpleKind.Logical,
                    Name = lower,
                    Logical = lower switch { "not" => LogicalKind.Not, "is" => LogicalKind.Is, "where" => LogicalKind.Where, _ => LogicalKind.Has },
                    Sub = sub,
                    Specificity = lower == "where" ? default : sub.MaxSpecificity,
                    Deps = sub.Dependencies | (isHas ? SelectorDependencies.Has : SelectorDependencies.None),
                };
            }

            case "nth-child":
            case "nth-last-child":
            case "nth-of-type":
            case "nth-last-of-type":
                return ParseNthFunction(st, args, lower, depth, insideHas);

            case "lang":
                return ParseLang(args);

            case "dir":
            {
                int a = 0;
                int b = args.Length;
                Trim(args, ref a, ref b);
                if (b - a != 1 || !IsIdent(args[a]))
                {
                    return null;
                }

                string d = AsciiLower(args[a].Token.Value);
                if (d is not ("ltr" or "rtl"))
                {
                    return null;
                }

                return new Simple { Kind = SimpleKind.Dir, Name = "dir", Value = d, Specificity = new Specificity(0, 1, 0), Deps = SelectorDependencies.LangOrDir };
            }

            case "state":
            {
                int a = 0;
                int b = args.Length;
                Trim(args, ref a, ref b);
                if (b - a != 1 || !IsIdent(args[a]))
                {
                    return null;
                }

                return new Simple
                {
                    Kind = SimpleKind.PseudoClass,
                    Pseudo = PseudoKind.State,
                    Name = "state",
                    Value = args[a].Token.Value,
                    ArgText = CssText.Ident(args[a].Token.Value),
                    Specificity = new Specificity(0, 1, 0),
                    Deps = SelectorDependencies.CustomState,
                };
            }

            case "heading":
                return ParseHeading(args);

            case "host":
            case "host-context":
            case "current":
            {
                // CSS Scoping 1 §3.2: the argument of :host() and :host-context() is a single <compound-selector>; the pseudo-class adds
                // its argument's specificity to its own (§3.2.1).
                bool scoped = lower != "current";
                st.CompoundOnly = scoped;
                SelectorList? sub = ParseList(st, args, 0, args.Length, ListKind.Normal, depth + 1, insideHas, false);
                st.CompoundOnly = false;
                if (sub is null || sub.Count == 0 || (scoped && sub.Count != 1))
                {
                    return null;
                }

                return new Simple
                {
                    Kind = SimpleKind.PseudoClass,
                    Pseudo = PseudoKind.Never,
                    Name = lower,
                    Sub = sub,
                    Specificity = new Specificity(0, 1, 0) + sub.MaxSpecificity,
                    Deps = SelectorDependencies.NeverMatches | sub.Dependencies,
                    Scope = lower == "host" ? ScopeKind.HostFunction : lower == "host-context" ? ScopeKind.HostContext : ScopeKind.None,
                    MentionsHost = scoped,
                };
            }

            case "has-slotted":
            {
                // CSS Scoping 1 section 3.4: :has-slotted(<compound-selector>) matches a slot that has a flattened assigned element matching the
                // argument. As for :host(), the pseudo-class adds its argument's specificity to its own. The web-platform tests also take sibling
                // combinators (`div + div`, matched among the light-tree siblings) and refuse every other combinator, so the argument here is a compound
                // selector optionally chained with + and ~.
                SelectorList? sub = ParseList(st, args, 0, args.Length, ListKind.Normal, depth + 1, insideHas, false);
                if (sub is null || sub.Count != 1 || sub.Items[0].Invalid || Array.Exists(sub.Items[0].Combs, c => c is not (Combinator.NextSibling or Combinator.SubsequentSibling)))
                {
                    return null;
                }

                return new Simple
                {
                    Kind = SimpleKind.PseudoClass,
                    Pseudo = PseudoKind.HasSlotted,
                    Name = lower,
                    Sub = sub,
                    Specificity = new Specificity(0, 1, 0) + sub.MaxSpecificity,
                    Deps = sub.Dependencies,
                };
            }

            case "active-view-transition-type":
            {
                var types = new List<string>();
                int segStart = 0;
                for (int i = 0; i <= args.Length; i++)
                {
                    if (i < args.Length && !IsComma(args[i]))
                    {
                        continue;
                    }

                    int a = segStart;
                    int b = i;
                    segStart = i + 1;
                    Trim(args, ref a, ref b);
                    if (b - a != 1 || !IsIdent(args[a]))
                    {
                        return null;
                    }

                    types.Add(CssText.Ident(args[a].Token.Value));
                }

                return new Simple
                {
                    Kind = SimpleKind.PseudoClass,
                    Pseudo = PseudoKind.Never,
                    Name = lower,
                    ArgText = string.Join(", ", types),
                    Specificity = new Specificity(0, 1, 0),
                    Deps = SelectorDependencies.NeverMatches,
                };
            }

            default:
                return null;
        }
    }

    private static Simple? ParseLang(ComponentValue[] args)
    {
        var ranges = new List<string>();
        int segStart = 0;
        for (int i = 0; i <= args.Length; i++)
        {
            if (i < args.Length && !IsComma(args[i]))
            {
                continue;
            }

            int a = segStart;
            int b = i;
            segStart = i + 1;
            Trim(args, ref a, ref b);
            if (b - a != 1 || args[a].Kind != ComponentValueKind.Token)
            {
                return null;
            }

            CssToken t = args[a].Token;
            if (t.Kind == CssTokenKind.Ident || (t.Kind == CssTokenKind.QuotedString && t.IsTerminated))
            {
                ranges.Add(t.Value);
            }
            else
            {
                return null;
            }
        }

        return new Simple { Kind = SimpleKind.Lang, Name = "lang", Strings = [.. ranges], Specificity = new Specificity(0, 1, 0), Deps = SelectorDependencies.LangOrDir };
    }

    private static Simple? ParseHeading(ComponentValue[] args)
    {
        // :heading(<integer>#): h1-h6 whose level is one of the integers.
        var levels = new List<int>();
        int segStart = 0;
        for (int i = 0; i <= args.Length; i++)
        {
            if (i < args.Length && !IsComma(args[i]))
            {
                continue;
            }

            int a = segStart;
            int b = i;
            segStart = i + 1;
            Trim(args, ref a, ref b);
            if (b - a != 1 || args[a].Kind != ComponentValueKind.Token || args[a].Token.Kind != CssTokenKind.Number || !args[a].Token.IsInteger
                || !TryInt(args[a].Token.NumberValue, out int level))
            {
                return null;
            }

            levels.Add(0);
            levels.Add(level);
        }

        return new Simple { Kind = SimpleKind.Heading, Name = "heading", Pairs = [.. levels], Specificity = new Specificity(0, 1, 0) };
    }

    private static Simple? ParseNthFunction(State st, ComponentValue[] args, string lower, int depth, bool insideHas)
    {
        bool allowOf = lower is "nth-child" or "nth-last-child";
        int ofAt = -1;
        for (int i = 1; i < args.Length; i++)
        {
            if (IsIdent(args[i]) && args[i].Token.Value.Equals("of", StringComparison.OrdinalIgnoreCase) && args[i - 1].IsWhitespace)
            {
                ofAt = i;
                break;
            }
        }

        int a = 0;
        int b = ofAt >= 0 ? ofAt : args.Length;
        Trim(args, ref a, ref b);
        if (!TryParseAnPlusB(args, a, b, out int an, out int bn))
        {
            return null;
        }

        SelectorList? sub = null;
        if (ofAt >= 0)
        {
            if (!allowOf)
            {
                return null;
            }

            sub = ParseList(st, args, ofAt + 1, args.Length, ListKind.Normal, depth + 1, insideHas, false);
            if (sub is null || sub.Count == 0)
            {
                return null;
            }
        }

        return new Simple
        {
            Kind = SimpleKind.Nth,
            Name = lower,
            Nth = lower switch { "nth-child" => NthKind.Child, "nth-last-child" => NthKind.LastChild, "nth-of-type" => NthKind.OfType, _ => NthKind.LastOfType },
            A = an,
            B = bn,
            Sub = sub,
            Specificity = new Specificity(0, 1, 0) + (sub?.MaxSpecificity ?? default),
            Deps = SelectorDependencies.Structural | (sub?.Dependencies ?? SelectorDependencies.None),
        };
    }

    /// <summary>The &lt;an+b&gt; microsyntax of CSS Syntax §6 over v[a..b), with whitespace only where the grammar allows it.</summary>
    internal static bool TryParseAnPlusB(ComponentValue[] v, int a, int b, out int an, out int bn)
    {
        an = 0;
        bn = 0;
        var toks = new List<(CssToken T, bool Space)>();
        bool space = false;
        for (int i = a; i < b; i++)
        {
            if (v[i].IsWhitespace)
            {
                space = true;
                continue;
            }

            if (v[i].Kind != ComponentValueKind.Token)
            {
                return false;
            }

            toks.Add((v[i].Token, space));
            space = false;
        }

        int n = toks.Count;
        if (n == 0)
        {
            return false;
        }

        CssToken t0 = toks[0].T;
        if (n == 1 && t0.Kind == CssTokenKind.Ident)
        {
            string id = AsciiLower(t0.Value);
            if (id == "even")
            {
                an = 2;
                return true;
            }

            if (id == "odd")
            {
                an = 2;
                bn = 1;
                return true;
            }
        }

        if (n == 1 && t0.Kind == CssTokenKind.Number)
        {
            return t0.IsInteger && TryInt(t0.NumberValue, out bn);
        }

        string unit;
        int k;
        if (IsDelimTok(t0, '+'))
        {
            if (n < 2 || toks[1].Space || toks[1].T.Kind != CssTokenKind.Ident)
            {
                return false;
            }

            unit = AsciiLower(toks[1].T.Value);
            if (unit.Length == 0 || unit[0] != 'n')
            {
                return false;
            }

            an = 1;
            k = 2;
        }
        else if (t0.Kind == CssTokenKind.Ident)
        {
            string id = AsciiLower(t0.Value);
            if (id.StartsWith("-n", StringComparison.Ordinal))
            {
                an = -1;
                unit = id[1..];
            }
            else if (id.StartsWith('n'))
            {
                an = 1;
                unit = id;
            }
            else
            {
                return false;
            }

            k = 1;
        }
        else if (t0.Kind == CssTokenKind.Dimension)
        {
            if (!t0.IsInteger || !TryInt(t0.NumberValue, out an))
            {
                return false;
            }

            unit = AsciiLower(t0.Value);
            if (unit.Length == 0 || unit[0] != 'n')
            {
                return false;
            }

            k = 1;
        }
        else
        {
            return false;
        }

        if (unit == "n")
        {
            if (k == n)
            {
                return true;
            }

            CssToken t = toks[k].T;
            if (t.Kind == CssTokenKind.Delim && (IsDelimTok(t, '+') || IsDelimTok(t, '-')))
            {
                if (k + 2 != n)
                {
                    return false;
                }

                CssToken num = toks[k + 1].T;
                if (num.Kind != CssTokenKind.Number || !num.IsInteger || num.Sign != '\0' || !TryInt(num.NumberValue, out int m))
                {
                    return false;
                }

                bn = IsDelimTok(t, '-') ? -m : m;
                return true;
            }

            return k + 1 == n && t.Kind == CssTokenKind.Number && t.IsInteger && t.Sign != '\0' && TryInt(t.NumberValue, out bn);
        }

        if (unit == "n-")
        {
            if (k + 1 != n)
            {
                return false;
            }

            CssToken num = toks[k].T;
            if (num.Kind != CssTokenKind.Number || !num.IsInteger || num.Sign != '\0' || !TryInt(num.NumberValue, out int m))
            {
                return false;
            }

            bn = -m;
            return true;
        }

        if (unit.StartsWith("n-", StringComparison.Ordinal) && k == n)
        {
            ReadOnlySpan<char> digits = unit.AsSpan(2);
            foreach (char ch in digits)
            {
                if (ch is not (>= '0' and <= '9'))
                {
                    return false;
                }
            }

            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int m))
            {
                m = int.MaxValue / 2;
            }

            bn = -m;
            return true;
        }

        return false;
    }

    private static bool TryInt(double d, out int r)
    {
        if (double.IsNaN(d))
        {
            r = 0;
            return false;
        }

        // Beyond 32 bits the value is clamped: such a position is never reached in a document of fewer than 2^31 nodes.
        r = d >= int.MaxValue / 2 ? int.MaxValue / 2 : d <= int.MinValue / 2 ? int.MinValue / 2 : (int)d;
        return true;
    }

    private static Simple? ParsePseudoElement(State st, ComponentValue c, string lower, bool isFn, int depth, bool insideHas)
    {
        bool vendor = lower.StartsWith("-webkit-", StringComparison.Ordinal) || lower.StartsWith("-moz-", StringComparison.Ordinal);
        if (!vendor && !s_pseudoElements.Contains(lower))
        {
            return null;
        }

        var s = new Simple { Kind = SimpleKind.PseudoElement, Name = lower, Specificity = new Specificity(0, 0, 1), Deps = SelectorDependencies.NeverMatches };
        if (lower.StartsWith("-webkit-meter-", StringComparison.Ordinal))
        {
            // Chrome's names for the parts of a meter. The bar is the track; each value pseudo-element is the fill in one region, so it also
            // carries that region's state, and its specificity is that of a pseudo-element plus a pseudo-class. The inner element has no
            // counterpart here and stays an unknown vendor pseudo-element.
            PseudoKind region = lower switch
            {
                "-webkit-meter-optimum-value" => PseudoKind.MeterOptimum,
                "-webkit-meter-suboptimum-value" => PseudoKind.MeterSuboptimum,
                "-webkit-meter-even-less-good-value" => PseudoKind.MeterEvenLessGood,
                _ => PseudoKind.Never,
            };
            if (region != PseudoKind.Never)
            {
                s.Pseudo = region;
                s.Specificity = new Specificity(0, 1, 1);
            }

            return isFn ? null : s;
        }

        bool functionalOnly = lower is "slotted" or "part" or "highlight" or "picker" or "scroll-button";
        bool plainOnly = lower is "before" or "after" or "first-line" or "first-letter" or "marker" or "placeholder" or "selection" or "backdrop"
            or "file-selector-button" or "spelling-error" or "grammar-error" or "target-text" or "details-content"
            or "scroll-marker" or "scroll-marker-group" or "column" or "slider-thumb" or "slider-track" or "slider-fill" or "-webkit-slider-thumb" or "-webkit-slider-runnable-track"
            or "-moz-range-thumb" or "-moz-range-track" or "-moz-range-progress"
            or "-webkit-color-swatch-wrapper" or "-webkit-color-swatch" or "-webkit-inner-spin-button" or "-webkit-search-cancel-button" or "-webkit-file-upload-button";
        if (!isFn)
        {
            return functionalOnly ? null : s;
        }

        if (Css.PseudoNames.IsScrollbarName(lower))
        {
            return null;
        }

        if (plainOnly)
        {
            return null;
        }

        ComponentValue[] args = ToArray(c.Children);
        int a = 0;
        int b = args.Length;
        Trim(args, ref a, ref b);
        switch (lower)
        {
            case "slotted":
            {
                // CSS Scoping 1 §3.3: the argument is one <compound-selector>; its specificity is added to the pseudo-element's.
                Restriction restrict = st.Restrict;
                st.Restrict = Restriction.None;
                st.CompoundOnly = true;
                SelectorList? sub = ParseList(st, args, 0, args.Length, ListKind.Normal, depth + 1, insideHas, false);
                st.CompoundOnly = false;
                st.Restrict = restrict;
                if (sub is null || sub.Count != 1)
                {
                    return null;
                }

                s.Sub = sub;
                s.Deps |= sub.Dependencies;
                s.Scope = ScopeKind.Slotted;
                s.Specificity = new Specificity(0, 0, 1) + sub.MaxSpecificity;
                return s;
            }

            case "part":
            {
                var names = new List<string>();
                for (int i = a; i < b; i++)
                {
                    if (args[i].IsWhitespace)
                    {
                        continue;
                    }

                    if (!IsIdent(args[i]))
                    {
                        return null;
                    }

                    names.Add(args[i].Token.Value);
                }

                if (names.Count == 0)
                {
                    return null;
                }

                s.Strings = [.. names];
                s.Scope = ScopeKind.Part;
                return s;
            }

            case "highlight":
                if (b - a != 1 || !IsIdent(args[a]))
                {
                    return null;
                }

                s.Strings = [args[a].Token.Value];
                return s;

            case "scroll-button":
            {
                // CSS Overflow 5: ::scroll-button( <direction> | * ), the direction keywords ASCII case-insensitively.
                if (b - a != 1)
                {
                    return null;
                }

                if (IsDelim(args[a], '*'))
                {
                    s.ArgText = "*";
                    return s;
                }

                if (!IsIdent(args[a]) || AsciiLower(args[a].Token.Value) is not ("up" or "down" or "left" or "right" or "block-start" or "block-end" or "inline-start" or "inline-end" or "prev" or "next"))
                {
                    return null;
                }

                s.ArgText = AsciiLower(args[a].Token.Value);
                return s;
            }

            default:
                if (a >= b && !vendor)
                {
                    return null;
                }

                s.ArgText = CssSerializer.Serialize(c.Children.Trimmed());
                return s;
        }
    }

    // ---- helpers ----

    private static void Trim(ComponentValue[] v, ref int a, ref int b)
    {
        while (a < b && v[a].IsWhitespace)
        {
            a++;
        }

        while (b > a && v[b - 1].IsWhitespace)
        {
            b--;
        }
    }

    private static ComponentValue[] ToArray(ComponentValueList list)
    {
        // Counted first: every rule's prelude comes through here.
        int n = 0;
        foreach (ComponentValue _ in list)
        {
            n++;
        }

        var values = new ComponentValue[n];
        n = 0;
        foreach (ComponentValue cv in list)
        {
            values[n++] = cv;
        }

        return values;
    }

    private static bool IsComma(ComponentValue c) => c.Kind == ComponentValueKind.Token && c.Token.Kind == CssTokenKind.Comma;

    private static bool IsIdent(ComponentValue c) => c.Kind == ComponentValueKind.Token && c.Token.Kind == CssTokenKind.Ident;

    private static bool IsDelim(ComponentValue c, char ch) => c.Kind == ComponentValueKind.Token && IsDelimTok(c.Token, ch);

    private static bool IsDelimTok(CssToken t, char ch)
    {
        if (t.Kind != CssTokenKind.Delim)
        {
            return false;
        }

        ReadOnlySpan<char> raw = t.Raw;
        return raw.Length == 1 && raw[0] == ch;
    }

    internal static string AsciiLower(string s)
    {
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] is >= 'A' and <= 'Z')
            {
                return string.Create(s.Length, s, static (span, src) =>
                {
                    for (int k = 0; k < span.Length; k++)
                    {
                        char ch = src[k];
                        span[k] = ch is >= 'A' and <= 'Z' ? (char)(ch + 0x20) : ch;
                    }
                });
            }
        }

        return s;
    }
}
