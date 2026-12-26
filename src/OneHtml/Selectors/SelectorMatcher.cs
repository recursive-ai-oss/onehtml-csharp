using System;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>Matching state for one query or one <c>Matches</c> call. A ref struct so a single match allocates nothing.</summary>
internal ref struct MatchCtx
{
    public Document Doc;
    public Arena A;

    /// <summary>Arena index of the element <c>:scope</c> matches, or -1 for none.</summary>
    public int Scope;

    public InteractionState? State;

    /// <summary>Answers <c>:defined</c> and <c>:state()</c> for a live tree; null reads the attributes only (every element is defined, no state matches).</summary>
    public ICustomElementProbe? Custom;

    public bool Quirks;

    /// <summary>See <see cref="SelectorMatchOptions.TreeMap"/>.</summary>
    public Css.ScopeMap? TreeMap;

    /// <summary>True for a query over many elements, which makes per-query caches worthwhile.</summary>
    public bool Bulk;

    /// <summary>The node the query started from; <see cref="TreeRoot"/> walks up from it.</summary>
    public int Origin;

    private int _treeRootPlusOne;

    /// <summary>
    /// Root of the tree being queried (for the <c>:has()</c> marks). Found on first use: the walk up is as long as the
    /// document is deep, and most matches (a cascade over a deeply nested page) never need it.
    /// </summary>
    public int TreeRoot
    {
        get
        {
            if (_treeRootPlusOne == 0)
            {
                _treeRootPlusOne = Node.RootIndex(A, Origin) + 1;
            }

            return _treeRootPlusOne - 1;
        }
    }

    public Dictionary<ComplexSelector, ulong[]>? HasMarks;
    public HashSet<ComplexSelector>? StaleHasMarks;

    /// <summary>The words of each element's own names, when a cascade matches over a snapshot.</summary>
    public AncestorFilter? OwnNames;

    /// <summary>The cache that keeps <see cref="HasMarks"/> and the names they are built from.</summary>
    public SelectorBulkCache? Cache;

    /// <summary>The steps building each selector's marks took.</summary>
    public Dictionary<ComplexSelector, long>? HasSteps;

    /// <summary>See <see cref="SelectorBulkCache.HasWalked"/>.</summary>
    public Dictionary<ComplexSelector, int>? HasWalked;

    /// <summary>See <see cref="SelectorBulkCache.Walked"/>.</summary>
    public Dictionary<ComplexSelector, int>? Walked;

    /// <summary>Tables the caller keeps between matches so that <c>:has()</c> and nested <c>:is()</c> evaluation allocate nothing; null makes each match allocate its own.</summary>
    public MatchScratch? Scratch;
    public Dictionary<Simple, NthOfCache>? NthCaches;
    public LogicalMemo? LogicalMemo;

    /// <summary>How many :is()/:where()/:not() evaluations enclose the current one, and how many nested evaluations ran: the one-off query paths start a memo only once nesting shows up.</summary>
    public int LogicalDepth;

    /// <summary>The number of compounds the current match is nested in, through combinators and through nested selector lists.</summary>
    public int Depth;

    public int LogicalNested;

    /// <summary>Match the originating element of a selector that ends in a pseudo-element: the trailing pseudo-element itself is ignored (Selectors 4 section 3.6).</summary>
    public bool IgnoreTrailingPseudo;

    /// <summary>For the style of a scroll button, its <c>PseudoElementKind</c> plus one (zero for any other match): the originating element's <c>:enabled</c> and <c>:disabled</c> after <c>::scroll-button()</c> read the host's disabled set.</summary>
    public int ButtonKindPlusOne;

    /// <summary>The state of the scrollbar box being styled, which the scrollbar pseudo-classes read.</summary>
    public Css.ScrollbarState Scrollbar;

    /// <summary>True while the pseudo-classes written after <c>::scroll-button()</c> are being matched.</summary>
    public bool OnButton;

    /// <summary>
    /// The shadow root whose style sheet the selector under test came from, or -1 for a selector of the document tree (or a query). While it is
    /// set, an ancestor step from the top of that root's tree reaches the root's host (CSS Scoping 1 §3.2: the host is the root's contextual parent).
    /// </summary>
    public int ScopeRoot;

    /// <summary>The host of <see cref="ScopeRoot"/>, or -1. The host is featureless: only the host forms of a selector match it.</summary>
    public int HostEl;

    /// <summary>For a <c>::slotted()</c> rule, the slotted element the argument is tested against; -1 otherwise.</summary>
    public int SlottedEl;

    /// <summary>For a <c>::part()</c> rule, the part element (the compound's element is its host), and the part names it has in the rule's scope.</summary>
    public int PartEl;

    public string[]? PartNames;

    /// <summary>The tree the element under test is in, found on first use: its shadow root's index or -1.</summary>
    public int ElScope;

    public bool ElScopeKnown;

    /// <summary>The steps of work so far: rules tried, and the further elements and nodes their selectors looked at.</summary>
    public long Steps;

    /// <summary>The cascade's counter, when the work is limited; null for queries and for the comparisons of a restyle.</summary>
    public MatchMeter? Meter;
}

/// <summary>The <c>:is()</c>/<c>:not()</c> memo and the <c>:has()</c> lists of matches made one after another, reused instead of allocated per match.</summary>
internal sealed class MatchScratch
{
    private ThreadLocal<Storage>? _storage;

    // One per thread: reads of a live view match on several threads with the same options, and all of this is written while it is used.
    public Storage Own => LazyInitializer.EnsureInitialized(ref _storage, static () => new ThreadLocal<Storage>(static () => new()))!.Value!;

    public LogicalMemo TakeLogical(bool counting = false)
    {
        LogicalMemo memo = Own.Logical;
        memo.Clear();
        memo.Counting = counting;
        return memo;
    }

    /// <summary>What one thread works in.</summary>
    internal sealed class Storage
    {
        private readonly ulong[]?[] _marks = new ulong[]?[2];

        public LogicalMemo Logical { get; } = new();

        public ulong[] Marks(int which, int words) => _marks[which] is { } kept && kept.Length == words ? kept : _marks[which] = new ulong[words];

        /// <summary>The frontier lists and visited set of the general <c>:has()</c> walk, and whether a walk is using them.</summary>
        public List<int> FrontierA { get; } = [];

        public List<int> FrontierB { get; } = [];

        public HashSet<int> Seen { get; } = [];

        public bool HasBusy { get; set; }
    }
}

/// <summary>
/// Remembered answers of <c>:is()</c>, <c>:where()</c> and <c>:not()</c>: two bits (known, matches) per selector and element, 32 elements to
/// an entry, so neighbouring elements asked the same question share one. It stops growing at a fixed number of entries.
/// </summary>
internal sealed class LogicalMemo
{
    private const int MaxEntries = 1 << 20;

    private readonly Dictionary<(Simple Simple, int Block), ulong> _blocks = [];

    // Per selector, combinator, scope and parent: the position of the first child that matches left of the combinator.
    private readonly Dictionary<(int, int, int, int), (int Position, long Steps)> _first = [];

    // While work is limited: the steps each kept answer took, charged again to whoever reads it, as if it had not been kept.
    private Dictionary<(Simple Simple, int El), long>? _steps;

    public bool Counting;

    public bool TryGetFirst((int, int, int, int) key, out (int Position, long Steps) found) => _first.TryGetValue(key, out found);

    public void SetFirst((int, int, int, int) key, int position, long steps)
    {
        if (_first.Count < MaxEntries)
        {
            _first[key] = (position, steps);
        }
    }

    public long StepsOf(Simple s, int el) => _steps is not null && _steps.TryGetValue((s, el), out long steps) ? steps : 0;

    public void Clear()
    {
        if (_first.Count > 0)
        {
            _first.Clear();
        }

        if (_blocks.Count > 0)
        {
            _blocks.Clear();
        }

        _steps?.Clear();
    }

    public bool TryGet(Simple s, int el, out bool matches)
    {
        _blocks.TryGetValue((s, el >> 5), out ulong bits);
        bits >>= (el & 31) * 2;
        matches = (bits & 2) != 0;
        return (bits & 1) != 0;
    }

    public void Set(Simple s, int el, bool matches, long steps)
    {
        if (Counting && steps > 0 && (_steps?.Count ?? 0) < MaxEntries)
        {
            (_steps ??= [])[(s, el)] = steps;
        }

        (Simple, int) key = (s, el >> 5);

        // Read again: evaluating the selector may have filled in neighbours of this element.
        if (!_blocks.TryGetValue(key, out ulong bits) && _blocks.Count >= MaxEntries)
        {
            return;
        }

        _blocks[key] = bits | ((matches ? 3UL : 1UL) << ((el & 31) * 2));
    }
}

internal sealed class NthOfCache
{
    public NthOfCache(int count)
    {
        FromStart = new int[count];
        FromEnd = new int[count];
        Done = new bool[count];
    }

    /// <summary>Forgets every numbering, as if new.</summary>
    public void Reset()
    {
        Array.Clear(FromStart);
        Array.Clear(FromEnd);
        Array.Clear(Done);
        Steps.Clear();
    }

    /// <summary>Per parent: the steps numbering its children took.</summary>
    public Dictionary<int, long> Steps { get; } = [];

    public int[] FromStart { get; }

    public int[] FromEnd { get; }

    /// <summary>Per parent: whether its children have been numbered.</summary>
    public bool[] Done { get; }
}

/// <summary>Right-to-left matching of compiled selectors (Selectors 4 §18) and the query entry points built on it.</summary>
internal static class SelectorMatcher
{
    // ---- entry points ----

    public static bool Matches(Node element, SelectorList list, SelectorMatchOptions? options)
    {
        MatchCtx c = Create(element, options, false);
        return MatchList(ref c, list, element.Index);
    }

    /// <summary>
    /// Tests candidate complex selectors (rule, index) against one element and appends the ones that match. One match
    /// context serves all candidates, so the per-element setup is paid once. The cascade needs the individual selector
    /// that matched for its specificity.
    /// </summary>
    internal static void FilterMatching(Node element, List<Css.RuleSel> candidates, SelectorMatchOptions? options, List<Css.RuleSel> matched, MatchMeter? meter = null)
    {
        MatchCtx c = CreateForFilter(element, options);
        c.Meter = meter;
        Filter(ref c, element.Index, candidates, matched, false);
        AddSteps(ref c);
    }

    /// <summary>As the flat overload, over the rule index's buckets as they are, so no candidate is copied.</summary>
    // skipDynamic leaves out the rules that read an interaction state.
    internal static void FilterMatching(Node element, List<List<Css.RuleSel>> buckets, SelectorMatchOptions? options, List<Css.RuleSel> matched, bool skipDynamic = false, MatchMeter? meter = null)
    {
        MatchCtx c = CreateForFilter(element, options);
        c.Meter = meter;
        foreach (List<Css.RuleSel> bucket in buckets)
        {
            List<Css.RuleSel> narrowed = Narrowed(ref c, element.Index, bucket);
            Filter(ref c, element.Index, narrowed, matched, skipDynamic);
            Release(narrowed, bucket);
        }

        AddSteps(ref c);

    }

    // Of a large bucket of a rule index, only what the names on the element's ancestors allow. Only for the index's own buckets:
    // what is made of one is kept with the list, and the flat lists callers gather candidates into are filled again and again.
    private static List<Css.RuleSel> Narrowed(ref MatchCtx c, int el, List<Css.RuleSel> bucket)
    {
        if (bucket.Count < AncestorSplit.Worthwhile)
        {
            return bucket;
        }

        List<Css.RuleSel> narrowed = AncestorSplit.Narrow(c.Doc, el, bucket, c.Quirks, c.Meter is not null, out int work);

        // Looking the names up counts as work, never more than the tries it saves.
        c.Steps += work;
        return narrowed;
    }

    // A list made for one element is emptied after it: it would keep the rules of a document that is gone otherwise.
    private static void Release(List<Css.RuleSel> narrowed, List<Css.RuleSel> bucket)
    {
        if (!ReferenceEquals(narrowed, bucket))
        {
            narrowed.Clear();
        }
    }

    private static void AddSteps(ref MatchCtx c)
    {
        if (c.Meter is { } meter)
        {
            meter.Steps += c.Steps;
        }
    }

    // Looked at every few rules: an element that alone would pass the limit does not try the rest.
    private static bool GiveUp(ref MatchCtx c, MatchMeter meter)
    {
        if (c.Steps > meter.Allowance - meter.Steps)
        {
            meter.Over = true;
        }

        return meter.Over;
    }

    private static MatchCtx CreateForFilter(Node element, SelectorMatchOptions? options)
    {
        MatchCtx c = Create(element, options, options?.BulkCache is not null);

        // A live view changes under the table, as it does under the ancestors' names.
        c.OwnNames = c.Doc.IsLive ? null : c.Doc.Index.Ancestors;
        if (options?.BulkCache is { } cache)
        {
            c.Cache = cache;
            c.HasMarks = cache.HasMarks;
            c.HasWalked = cache.HasWalked;
            c.Walked = cache.Walked;
            c.StaleHasMarks = cache.StaleHasMarks;
            c.HasSteps = cache.HasSteps;
            c.NthCaches = cache.Nth;
            c.LogicalMemo = cache.Logical;
        }

        return c;
    }

    private static void Filter(ref MatchCtx c, int el, List<Css.RuleSel> candidates, List<Css.RuleSel> matched, bool skipDynamic)
    {
        bool roots = c.Doc.Shadow.HasRoots;

        // A live tree changes under the names, so it is matched in full.
        bool live = c.Doc.IsLive;
        ReadOnlySpan<ulong> above = default;

        for (int i = 0; i < candidates.Count; i++)
        {
            if ((i & 63) == 0)
            {
                CallerStop.Token.ThrowIfCancellationRequested();
                if (c.Meter is { } meter && GiveUp(ref c, meter))
                {
                    return;
                }
            }

            Css.RuleSel rs = candidates[i];
            if (skipDynamic && rs.Rule.Dynamic || c.Meter is { UserAgentOnly: true } && rs.Rule.Origin != Css.StyleOrigin.UserAgent)
            {
                continue;
            }

            c.Steps++;

            ComplexSelector sel = rs.Rule.Selectors!.Items[rs.Sel];
            // As LacksAncestor, with the element's words looked up once for all the selectors.
            uint[] required = sel.AncestorNames;
            if (required.Length != 0 && !live)
            {
                if (above.IsEmpty)
                {
                    above = c.Doc.Index.Ancestors.Above(el);
                }

                if (!AncestorFilter.MayHold(above, required))
                {
                    continue;
                }
            }

            if (roots && !EnterScope(ref c, rs.Rule, sel, el))
            {
                continue;
            }

            if (MatchComplex(ref c, sel, el))
            {
                matched.Add(rs);
            }
        }
    }

    // True when the selector needs a name on an ancestor that no ancestor of the subject has. A live tree changes under the
    // names, so it is matched in full.
    private static bool LacksAncestor(ref MatchCtx c, ComplexSelector sel, int el, ref AncestorFilter? ancestors)
    {
        uint[] required = sel.AncestorNames;
        if (required.Length == 0 || c.Doc.IsLive)
        {
            return false;
        }

        ancestors ??= c.Doc.Index.Ancestors;
        return !ancestors.MayMatch(el, required);
    }

    /// <summary>
    /// Tests the selectors of a shadow tree's sheet that end in <c>::slotted()</c> for one slotted element: everything before the pseudo-element is
    /// matched against the <paramref name="slot"/> inside the sheet's tree, and the pseudo-element's argument against the element (CSS Scoping 1 §3.3).
    /// </summary>
    internal static void FilterSlotted(Node slotted, int slot, List<Css.RuleSel> candidates, SelectorMatchOptions? options, List<Css.RuleSel> matched, MatchMeter? meter = null)
    {
        MatchCtx c = Create(slotted, options, false);
        c.Meter = meter;
        c.IgnoreTrailingPseudo = true;
        c.SlottedEl = slotted.Index;

        // The candidates are those of the slot's tree.
        int root = Node.RootIndex(c.A, slot);
        c.ScopeRoot = c.A.Kind[root] == (byte)NodeKind.ShadowRoot ? root : -1;
        c.HostEl = c.ScopeRoot >= 0 ? c.A.Aux[c.ScopeRoot] : -1;
        foreach (Css.RuleSel rs in candidates)
        {
            ComplexSelector sel = rs.Rule.Selectors!.Items[rs.Sel];
            c.Steps++;
            if (MatchFrom(ref c, sel, sel.Compounds.Length - 1, slot) == Outcome.Matched)
            {
                matched.Add(rs);
            }
        }

        AddSteps(ref c);
    }

    /// <summary>
    /// Tests the selectors that end in <c>::part()</c> for one element: everything before the pseudo-element is matched against the part's
    /// <paramref name="host"/> in the sheet's tree, the part names against <paramref name="names"/> (the names the part has as seen from that tree), and
    /// the pseudo-classes after it against the part element (CSS Shadow Parts 1 §4).
    /// </summary>
    internal static void FilterPart(Node part, int host, int treeRoot, string[] names, List<Css.RuleSel> candidates, SelectorMatchOptions? options, List<Css.RuleSel> matched, MatchMeter? meter = null)
    {
        MatchCtx c = Create(part, options, false);
        c.Meter = meter;
        c.IgnoreTrailingPseudo = true;
        c.PartEl = part.Index;
        c.PartNames = names;

        // The candidates are those of the tree rooted at treeRoot (-1 for the document): they are matched against the host where it is in that
        // tree, or, for :host rules, where it is that tree's host.
        int hostRoot = Node.RootIndex(c.A, host);
        c.ElScope = c.A.Kind[hostRoot] == (byte)NodeKind.ShadowRoot ? hostRoot : -1;
        c.ElScopeKnown = true;
        c.ScopeRoot = treeRoot;
        c.HostEl = treeRoot >= 0 ? c.A.Aux[treeRoot] : -1;
        foreach (Css.RuleSel rs in candidates)
        {
            ComplexSelector sel = rs.Rule.Selectors!.Items[rs.Sel];
            if (treeRoot != c.ElScope && !(c.HostEl == host && sel.SubjectMentionsHost))
            {
                continue;
            }

            c.Steps++;
            if (MatchFrom(ref c, sel, sel.Compounds.Length - 1, host) == Outcome.Matched)
            {
                matched.Add(rs);
            }
        }

        AddSteps(ref c);
    }

    /// <summary>
    /// Decides whether a rule of a style sheet applies to this element's tree at all and sets the context for it. A rule of the document or of a shadow
    /// root matches the elements of that tree (CSS Scoping 1 §3: selectors do not cross a shadow boundary); a rule whose subject mentions <c>:host</c>
    /// also matches the host of its root, from inside the root. User-agent and user rules apply in every tree.
    /// </summary>
    private static bool EnterScope(ref MatchCtx c, Css.StyleRule rule, ComplexSelector sel, int el) => EnterScope(ref c, rule.ScopeRoot, sel, el);

    private static bool EnterScope(ref MatchCtx c, int scope, ComplexSelector sel, int el)
    {
        if (scope == Css.StyleRule.EveryTree)
        {
            c.ScopeRoot = -1;
            c.HostEl = -1;
            return true;
        }

        if (!c.ElScopeKnown)
        {
            int r = Node.RootIndex(c.A, el);
            c.ElScope = c.A.Kind[r] == (byte)NodeKind.ShadowRoot ? r : -1;
            c.ElScopeKnown = true;
        }

        if (scope >= 0 && c.TreeMap is { } map)
        {
            // Several trees can read the rule. It is read from the element's own shadow tree when it names the host, else from the tree it is in.
            int own = c.A.Aux[el];
            if (sel.SubjectMentionsHost && own >= 0 && c.A.Kind[own] == (byte)NodeKind.ShadowRoot && map.Of(own) == scope)
            {
                (c.ScopeRoot, c.HostEl) = (own, el);
                return true;
            }

            if (c.ElScope < 0 || map.Of(c.ElScope) != scope)
            {
                return false;
            }

            (c.ScopeRoot, c.HostEl) = (c.ElScope, c.A.Aux[c.ElScope]);
            return true;
        }

        c.ScopeRoot = scope;
        c.HostEl = scope >= 0 ? c.A.Aux[scope] : -1;
        if (scope == c.ElScope)
        {
            return true;
        }

        return scope >= 0 && c.HostEl == el && sel.SubjectMentionsHost;
    }

    /// <summary>
    /// Tests candidate selectors that end in a pseudo-element against the element the pseudo-element hangs from, ignoring
    /// the pseudo-element itself, and appends the ones that match.
    /// </summary>
    internal static void FilterMatchingPseudo(Node element, List<Css.RuleSel> candidates, SelectorMatchOptions? options, List<Css.RuleSel> matched, int buttonKind = -1, MatchMeter? meter = null)
    {
        MatchCtx c = CreateForPseudo(element, options, buttonKind);
        c.Meter = meter;
        AncestorFilter? ancestors = null;
        FilterPseudo(ref c, element.Index, candidates, matched, ref ancestors);
        AddSteps(ref c);
    }

    /// <summary>As the flat overload, over the rule index's buckets as they are, so no candidate is copied.</summary>
    // pseudoOnly is for buckets that also hold selectors with no pseudo-element, which are not asked here.
    internal static void FilterMatchingPseudo(Node element, List<List<Css.RuleSel>> buckets, SelectorMatchOptions? options, List<Css.RuleSel> matched, int buttonKind = -1, MatchMeter? meter = null, bool pseudoOnly = false)
    {
        MatchCtx c = CreateForPseudo(element, options, buttonKind);
        c.Meter = meter;
        AncestorFilter? ancestors = null;
        foreach (List<Css.RuleSel> bucket in buckets)
        {
            List<Css.RuleSel> narrowed = Narrowed(ref c, element.Index, bucket);
            FilterPseudo(ref c, element.Index, narrowed, matched, ref ancestors, pseudoOnly);
            Release(narrowed, bucket);
        }

        AddSteps(ref c);

    }

    private static MatchCtx CreateForPseudo(Node element, SelectorMatchOptions? options, int buttonKind)
    {
        MatchCtx c = Create(element, options, false);
        c.IgnoreTrailingPseudo = true;
        c.ButtonKindPlusOne = buttonKind + 1;
        return c;
    }

    private static void FilterPseudo(ref MatchCtx c, int el, List<Css.RuleSel> candidates, List<Css.RuleSel> matched, ref AncestorFilter? ancestors, bool pseudoOnly = false)
    {
        bool roots = c.Doc.Shadow.HasRoots;
        foreach (Css.RuleSel rs in candidates)
        {
            if (c.Meter is { } meter && (meter.UserAgentOnly && rs.Rule.Origin != Css.StyleOrigin.UserAgent || (c.Steps & 63) == 0 && GiveUp(ref c, meter)))
            {
                continue;
            }

            c.Steps++;
            ComplexSelector sel = rs.Rule.Selectors!.Items[rs.Sel];
            if (pseudoOnly && !sel.HasPseudoElement)
            {
                continue;
            }

            if (LacksAncestor(ref c, sel, el, ref ancestors))
            {
                continue;
            }

            if (roots && !EnterScope(ref c, rs.Rule, sel, el))
            {
                continue;
            }

            if (!sel.Invalid && MatchFrom(ref c, sel, sel.Compounds.Length - 1, el) == Outcome.Matched)
            {
                matched.Add(rs);
            }
        }
    }

    // Selector ids are only unique within the list they were parsed in, and candidates come from many lists (one per rule),
    // so a failure memo must never outlive the candidate that recorded it. The step budget is per candidate as well.
    public static Node QueryFirst(Node context, SelectorList list, SelectorMatchOptions? options)
    {
        Document doc = context.Document!;
        MatchCtx c = Create(context, options, doc.IsLive);
        Arena a = c.A;
        int idCandidate = IdFastPath(ref c, context, list);
        if (idCandidate != -2)
        {
            for (int e = idCandidate; e >= 0; e = doc.IsLive ? -1 : doc.Index.NextWithSameId(e))
            {
                if (e != context.Index && context.Contains(new Node(doc, e)) && MatchList(ref c, list, e))
                {
                    return new Node(doc, e);
                }
            }

            return default;
        }

        for (int i = Node.NextPreorder(a, context.Index, context.Index); i >= 0; i = Node.NextPreorder(a, i, context.Index))
        {
            if (a.Kind[i] == (byte)NodeKind.Element && MatchList(ref c, list, i))
            {
                return new Node(doc, i);
            }
        }

        return default;
    }

    public static void QueryAll(Node context, SelectorList list, List<Node> results, SelectorMatchOptions? options)
    {
        Document doc = context.Document!;
        MatchCtx c = Create(context, options, true);
        Arena a = c.A;
        int idCandidate = IdFastPath(ref c, context, list);
        if (idCandidate != -2)
        {
            for (int e = idCandidate; e >= 0; e = doc.IsLive ? -1 : doc.Index.NextWithSameId(e))
            {
                if (e != context.Index && context.Contains(new Node(doc, e)) && MatchList(ref c, list, e))
                {
                    results.Add(new Node(doc, e));
                }
            }

            return;
        }

        for (int i = Node.NextPreorder(a, context.Index, context.Index); i >= 0; i = Node.NextPreorder(a, i, context.Index))
        {
            if (a.Kind[i] == (byte)NodeKind.Element && MatchList(ref c, list, i))
            {
                results.Add(new Node(doc, i));
            }
        }
    }

    /// <summary>
    /// For a one-selector list whose rightmost compound has an id, the first element with that id (or -1 for none), when the
    /// id table can answer; -2 when the query must scan.
    /// </summary>
    private static int IdFastPath(ref MatchCtx c, Node context, SelectorList list)
    {
        if (list.Count != 1 || c.Quirks || list.Items[0].Key.Kind != SelectorKeyKind.Id)
        {
            return -2;
        }

        if (c.Doc.LiveOwner is { } live)
        {
            // The live tree keeps an id table per tree scope; an id held by several elements is answered by scanning, so the walk down the
            // duplicates (each step ordering them by tree position) cannot become quadratic.
            return live.LiveIdCandidate(c.TreeRoot, list.Items[0].Key.Name);
        }

        if (c.TreeRoot != 0)
        {
            return -2;
        }

        return c.Doc.Index.FirstWithId(list.Items[0].Key.Name);
    }

    private static MatchCtx Create(Node context, SelectorMatchOptions? options, bool bulk)
    {
        Document doc = context.Document!;
        Arena a = doc.Arena;
        Node scopeNode = options is not null && !options.ScopeOverride.IsNull ? options.ScopeOverride : options is not null && !options.Scope.IsNull ? options.Scope : context;
        int scope = -1;
        if (ReferenceEquals(scopeNode.Document, doc))
        {
            switch ((NodeKind)a.Kind[scopeNode.Index])
            {
                case NodeKind.Element:
                    scope = scopeNode.Index;
                    break;
                case NodeKind.Document:
                    scope = doc.DocumentElementIndex;
                    break;
            }
        }

        MatchCtx created = new()
        {
            Doc = doc,
            A = a,
            Scope = scope,
            State = options?.State,
            Scrollbar = options?.Scrollbar ?? Css.ScrollbarState.None,
            TreeMap = options?.TreeMap,
            Custom = options?.Custom,
            Scratch = options?.Scratch,
            Quirks = doc.Mode == QuirksMode.Quirks,
            Bulk = bulk,
            Origin = context.Index,
            ScopeRoot = -1,
            HostEl = -1,
            SlottedEl = -1,
            PartEl = -1,
        };

        if (doc.LiveOwner is { HasShadowRoots: true })
        {
            // A query made from inside a shadow tree runs in that tree's scope: the root's host is the contextual parent of the tree's top level
            // elements, so ":host > div" and ":host-context(...) p" can match (CSS Scoping 1 §3.2). The host itself is never a result.
            int r = Node.RootIndex(a, context.Index);
            if (a.Kind[r] == (byte)NodeKind.ShadowRoot)
            {
                created.ScopeRoot = r;
                created.HostEl = a.Aux[r];
                created.ElScope = r;
                created.ElScopeKnown = true;
            }
        }

        return created;
    }

    // ---- lists and complex selectors ----

    public static bool MatchList(ref MatchCtx c, SelectorList list, int el)
    {
        // Whether any item matches is all that is asked: what :is() adds to specificity is its most specific argument, matched or not.
        Deeper(ref c);
        bool matched = list.Items.Length > SubjectIndex.Above ? AnyIndexed(ref c, list, el, subjectOnly: false) : AnyOf(ref c, list.Items, el);
        c.Depth--;
        return matched;
    }

    private static bool AnyOf(ref MatchCtx c, ComplexSelector[] items, int el)
    {
        for (int i = 0; i < items.Length; i++)
        {
            if ((i & 63) == 63)
            {
                CallerStop.Token.ThrowIfCancellationRequested();
            }

            ComplexSelector s = items[i];
            c.Steps++;
            if (MatchComplex(ref c, s, el))
            {
                return true;
            }
        }

        return false;
    }

    // MatchList, or with subjectOnly CouldMatchAny, over the items of a long list that the element's id, classes and name do not rule out.
    private static bool AnyIndexed(ref MatchCtx c, SelectorList list, int el, bool subjectOnly)
    {
        SubjectIndex index = list.Subjects;
        var element = new Node(c.Doc, el);
        if (Any(ref c, index.Unkeyed, el, subjectOnly)
            || (index.Tags.Count > 0 && index.Tags.TryGetValue(element.LocalName, out ComplexSelector[]? tagged) && Any(ref c, tagged, el, subjectOnly))
            || (index.Ids.Count > 0 && element.TryGetAttributeValue("id", out ReadOnlySpan<char> id)
                && index.Ids.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(id, out ComplexSelector[]? named) && Any(ref c, named, el, subjectOnly)))
        {
            return true;
        }

        if (index.Classes.Count == 0 || !element.TryGetAttributeValue("class", out ReadOnlySpan<char> classes))
        {
            return false;
        }

        Dictionary<string, ComplexSelector[]>.AlternateLookup<ReadOnlySpan<char>> byClass = index.Classes.GetAlternateLookup<ReadOnlySpan<char>>();
        int tried = 0;
        foreach (ReadOnlySpan<char> name in new ClassList(classes))
        {
            if (!byClass.TryGetValue(name, out ComplexSelector[]? bucket))
            {
                continue;
            }

            // A class written over and over would try its items as often: past the length of the list, scan it once instead.
            tried += bucket.Length;
            if (tried > list.Items.Length)
            {
                return Any(ref c, list.Items, el, subjectOnly);
            }

            if (Any(ref c, bucket, el, subjectOnly))
            {
                return true;
            }
        }

        return false;

        static bool Any(ref MatchCtx c, ComplexSelector[] items, int el, bool subjectOnly) =>
            subjectOnly ? AnySubject(ref c, items, el) : AnyOf(ref c, items, el);
    }

    private static bool MatchComplex(ref MatchCtx c, ComplexSelector s, int el)
    {
        if (s.Invalid || s.HasPseudoElement || (s.Deps & SelectorDependencies.NeverMatches) != 0 && HasColumn(s))
        {
            return false;
        }

        return MatchFrom(ref c, s, s.Compounds.Length - 1, el) == Outcome.Matched;
    }

    private static bool HasColumn(ComplexSelector s)
    {
        foreach (Combinator k in s.Combs)
        {
            if (k == Combinator.Column)
            {
                return true;
            }
        }

        return false;
    }

    // A failure says how far it reaches, so that no retry is made that cannot succeed. Without this a chain of descendant or
    // sibling combinators that fails takes a number of steps exponential in its length.
    private enum Outcome : byte
    {
        Matched,

        /// <summary>Not at this element; another one further left or higher up may match.</summary>
        Failed,

        /// <summary>Nor at any earlier sibling of this element; an element higher up may match.</summary>
        FailedAmongSiblings,

        /// <summary>Nor at any element further left or higher up: what is left of the selector needs more ancestors than there are.</summary>
        FailedEverywhere,
    }

    // Matching recurses once for each compound to the left and once for each selector list nested in another. Nested style rules and
    // limits raised by the caller can make that thousands deep, so past what selectors are ever written with, make sure the stack has
    // room left before going on. A match that succeeds or fails on its first compound costs nothing for this.
    private const int UncheckedDepth = 64;

    private static void Deeper(ref MatchCtx c)
    {
        if (++c.Depth % UncheckedDepth == 0)
        {
            RuntimeHelpers.EnsureSufficientExecutionStack();
        }
    }

    private static Outcome MatchFrom(ref MatchCtx c, ComplexSelector s, int i, int el)
    {
        // The subject is counted with the rule it is tried for.
        if (i != s.Compounds.Length - 1)
        {
            c.Steps++;
        }

        if (!MatchCompound(ref c, s.Compounds[i], el))
        {
            return Outcome.Failed;
        }

        if (i == 0)
        {
            return Outcome.Matched;
        }

        Deeper(ref c);
        Outcome outcome = MatchLeft(ref c, s, i, el);
        c.Depth--;
        return outcome;
    }

    // What is left of compound i, which matched el.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Outcome MatchLeft(ref MatchCtx c, ComplexSelector s, int i, int el)
    {
        Arena a = c.A;

        // The host is featureless and sits outside the tree its selector belongs to, so nothing is left of it to relate to.
        if (c.HostEl >= 0 && el == c.HostEl)
        {
            return Outcome.Failed;
        }

        switch (s.Combs[i - 1])
        {
            case Combinator.Child:
            {
                int p = AncestorOf(ref c, el);
                if (p < 0)
                {
                    return Outcome.FailedEverywhere;
                }

                // The siblings of this element have the same parent.
                Outcome r = MatchFrom(ref c, s, i - 1, p);
                return r == Outcome.Failed || r == Outcome.FailedAmongSiblings ? Outcome.FailedAmongSiblings : r;
            }

            case Combinator.Descendant:
            {
                // The nearest ancestor that matches what is left, up to the next descendant combinator, leaves the most
                // ancestors to the rest, so a failure further left is final: higher ancestors are not tried then.
                for (int p = AncestorOf(ref c, el); p >= 0; p = c.HostEl >= 0 && p == c.HostEl ? -1 : AncestorOf(ref c, p))
                {
                    Outcome r = MatchFrom(ref c, s, i - 1, p);
                    if (r is Outcome.Matched or Outcome.FailedEverywhere)
                    {
                        return r;
                    }
                }

                return Outcome.FailedEverywhere;
            }

            case Combinator.NextSibling:
            {
                int q = PrevElement(a, el, ref c.Steps);
                return q >= 0 ? MatchFrom(ref c, s, i - 1, q) : Outcome.FailedAmongSiblings;
            }

            case Combinator.SubsequentSibling:
            {
                int tried = 0;
                for (int q = PrevElement(a, el, ref c.Steps); q >= 0; q = PrevElement(a, q, ref c.Steps))
                {
                    Outcome r = MatchFrom(ref c, s, i - 1, q);
                    if (r != Outcome.Failed)
                    {
                        return r;
                    }

                    // Every element of a long list would walk all of those before it.
                    if (++tried == ManySiblings && c.Bulk)
                    {
                        return AfterFirstMatch(ref c, s, i, el);
                    }
                }

                return Outcome.FailedAmongSiblings;
            }

            default:
                return Outcome.Failed;
        }
    }

    // The earlier siblings a match over many elements tries one by one before it looks up the first sibling that matches.
    private const int ManySiblings = 32;

    // Some earlier sibling matches what is left of the combinator exactly when the first sibling that does stands before the
    // element, so that one position answers for all the children of a parent.
    private static Outcome AfterFirstMatch(ref MatchCtx c, ComplexSelector s, int i, int el)
    {
        Arena a = c.A;
        int parent = a.Parent[el];
        LogicalMemo memo = c.LogicalMemo ??= c.Scratch?.TakeLogical(c.Meter is not null) ?? new();
        (int, int, int, int) key = (s.Id, i, c.ScopeRoot, parent);
        if (!memo.TryGetFirst(key, out (int Position, long Steps) found))
        {
            long before = c.Steps;
            int first = int.MaxValue;
            for (int q = a.First[parent]; q >= 0; q = a.Next[q])
            {
                if (a.Kind[q] == (byte)NodeKind.Element && MatchFrom(ref c, s, i - 1, q) == Outcome.Matched)
                {
                    SiblingPosition(ref c, q, false, out first, out _);
                    break;
                }
            }

            found = (first, c.Steps - before);
            c.Steps = before;
            memo.SetFirst(key, found.Position, found.Steps);
        }

        c.Meter?.Share((s, i, c.ScopeRoot), parent, found.Steps);
        SiblingPosition(ref c, el, false, out int position, out _);
        return found.Position < position ? Outcome.Matched : Outcome.FailedAmongSiblings;
    }

    /// <summary>The parent element, or, from a top-level node of the scope's shadow root, that root's host.</summary>
    private static int AncestorOf(ref MatchCtx c, int el)
    {
        int p = c.A.Parent[el];
        if (p < 0)
        {
            return -1;
        }

        byte k = c.A.Kind[p];
        if (k == (byte)NodeKind.Element)
        {
            return p;
        }

        return k == (byte)NodeKind.ShadowRoot && p == c.ScopeRoot ? c.HostEl : -1;
    }

    /// <summary>
    /// False when <paramref name="s"/> cannot match <paramref name="element"/> in any state and wherever the element is put: its last compound
    /// requires a type, id, class, attribute or shadow host that the element itself does not have (inside <c>:is()</c> and <c>:where()</c>
    /// too: the last compound of one argument must be able to match). True says nothing. What the selector requires of other elements is not
    /// looked at, since an ancestor or sibling can gain it without any match changing until a state does. Recursion follows the selector's
    /// nesting, which its limits bound.
    /// </summary>
    internal static bool SubjectCouldMatch(Node element, ComplexSelector s, SelectorMatchOptions? options)
    {
        MatchCtx c = Create(element, options, false);
        return HasRequiredParts(ref c, s.Compounds[^1], element.Index);
    }

    private static bool HasRequiredParts(ref MatchCtx c, Compound k, int el)
    {
        // :host and :host-context() match a shadow host and nothing else, in every state.
        if (k.HasHostForm && !new Node(c.Doc, el).IsShadowHost)
        {
            return false;
        }

        foreach (Simple part in k.Parts)
        {
            if (part.Kind is SimpleKind.Type or SimpleKind.Id or SimpleKind.Class or SimpleKind.Attribute && !MatchSimple(ref c, part, el))
            {
                return false;
            }

            if (part is { Kind: SimpleKind.Logical, Logical: LogicalKind.Is or LogicalKind.Where, Sub: { } alternatives } && !CouldMatchAny(ref c, alternatives, el))
            {
                return false;
            }
        }

        return true;
    }

    private static bool CouldMatchAny(ref MatchCtx c, SelectorList list, int el) =>
        list.Items.Length > SubjectIndex.Above ? AnyIndexed(ref c, list, el, subjectOnly: true) : AnySubject(ref c, list.Items, el);

    private static bool AnySubject(ref MatchCtx c, ComplexSelector[] items, int el)
    {
        foreach (ComplexSelector s in items)
        {
            // An item kept only as text has no compounds and matches nothing.
            if (!s.Invalid && HasRequiredParts(ref c, s.Compounds[^1], el))
            {
                return true;
            }
        }

        return false;
    }

    internal static int PrevElement(Arena a, int el)
    {
        for (int q = a.Prev[el]; q >= 0; q = a.Prev[q])
        {
            if (a.Kind[q] == (byte)NodeKind.Element)
            {
                return q;
            }
        }

        return -1;
    }

    // PrevElement, counting the text and comment nodes passed over.
    private static int PrevElement(Arena a, int el, ref long steps)
    {
        for (int q = a.Prev[el]; q >= 0; q = a.Prev[q])
        {
            if (a.Kind[q] == (byte)NodeKind.Element)
            {
                return q;
            }

            steps++;
        }

        return -1;
    }

    internal static int NextElement(Arena a, int el)
    {
        for (int q = a.Next[el]; q >= 0; q = a.Next[q])
        {
            if (a.Kind[q] == (byte)NodeKind.Element)
            {
                return q;
            }
        }

        return -1;
    }

    // ---- compounds and simple selectors ----

    /// <summary>Tests one complex selector against an element.</summary>
    internal static bool MatchesComplex(Node element, ComplexSelector selector, SelectorMatchOptions? options)
    {
        MatchCtx c = Create(element, options, false);
        return MatchComplex(ref c, selector, element.Index);
    }

    /// <summary>As <see cref="MatchesComplex(Node, ComplexSelector, SelectorMatchOptions?)"/> for a selector of the style sheet of the shadow root <paramref name="scopeRoot"/> (-1 for the document tree or a user-agent or user sheet).</summary>
    internal static bool MatchesComplex(Node element, ComplexSelector selector, SelectorMatchOptions? options, int scopeRoot)
    {
        MatchCtx c = Create(element, options, false);
        if (scopeRoot >= 0 && !EnterScope(ref c, scopeRoot, selector, element.Index))
        {
            return false;
        }

        return MatchComplex(ref c, selector, element.Index);
    }

    /// <summary>
    /// Appends the anchors whose compound matches the element differently under the two options. With <paramref name="onlyWithin"/> only
    /// the <c>:focus-within</c> and <c>:has()</c> compounds are tried (the element is an ancestor of the focused one, which a plain <c>:focus</c> cannot see).
    /// With <paramref name="onlySideways"/> only the compounds whose <c>:has()</c> uses a sibling combinator are tried (the element is an earlier sibling of such an ancestor).
    /// One match context per option serves all anchors.
    /// </summary>
    internal static void ChangedFocusAnchors(Node element, List<Css.FocusAnchor> anchors, SelectorMatchOptions? from, SelectorMatchOptions? to, bool onlyWithin, List<Css.FocusAnchor> changed, bool onlySideways = false)
    {
        MatchCtx a = Create(element, from, false);
        MatchCtx b = Create(element, to, false);
        // A shadow host matches a plain :focus while something in its shadow tree is focused, so it is an anchor for the focus too.
        bool isHost = element.Document!.Shadow.HasRoots && a.A.Aux[element.Index] is int r && r >= 0 && a.A.Kind[r] == (byte)NodeKind.ShadowRoot;
        foreach (Css.FocusAnchor anchor in anchors)
        {
            if ((onlySideways && !anchor.HasSideways) || (onlyWithin && !anchor.Within && !anchor.ViaHas && !isHost))
            {
                continue;
            }

            // A compound of a shadow tree's sheet is read in that tree's context: the host is featureless, and the rest of the selector reaches the host from inside.
            int treeRoot = -1, ownRoot = -1;
            if (anchor.ScopeRoot >= 0 && a.TreeMap is { } map)
            {
                int r0 = Node.RootIndex(a.A, element.Index);
                treeRoot = a.A.Kind[r0] == (byte)NodeKind.ShadowRoot && map.Of(r0) == anchor.ScopeRoot ? r0 : -1;
                ownRoot = isHost && map.Of(a.A.Aux[element.Index]) == anchor.ScopeRoot ? a.A.Aux[element.Index] : -1;
                if (treeRoot < 0)
                {
                    (treeRoot, ownRoot) = (ownRoot, -1);
                }
            }

            a.ScopeRoot = b.ScopeRoot = treeRoot;
            a.HostEl = b.HostEl = treeRoot >= 0 ? a.A.Aux[treeRoot] : -1;
            bool same = MatchCompound(ref a, anchor.Compound, element.Index) == MatchCompound(ref b, anchor.Compound, element.Index);
            if (same && ownRoot >= 0)
            {
                a.ScopeRoot = b.ScopeRoot = ownRoot;
                a.HostEl = b.HostEl = element.Index;
                same = MatchCompound(ref a, anchor.Compound, element.Index) == MatchCompound(ref b, anchor.Compound, element.Index);
            }

            if (same)
            {
                continue;
            }

            changed.Add(anchor);
        }
    }

    private static bool MatchCompound(ref MatchCtx c, Compound k, int el)
    {
        if (k.HasPseudoElement && !c.IgnoreTrailingPseudo)
        {
            return false;
        }

        bool featureless = c.HostEl >= 0 && el == c.HostEl;
        bool mentionsHost = false;
        bool afterPart = false;
        bool afterButton = false;
        foreach (Simple s in k.Parts)
        {
            if (s.Kind == SimpleKind.PseudoElement)
            {
                afterButton |= s.Name == "scroll-button";
                // ::-webkit-meter-*-value is the meter's fill in one region only, and the ::-webkit-meter-* names style only a meter.
                if (s.Name.StartsWith("-webkit-meter-", StringComparison.Ordinal))
                {
                    var meter = new Node(c.Doc, el);
                    if (!ElementState.IsMeter(meter) || s.Pseudo != PseudoKind.Never && ElementState.MeterRegion(meter) != (int)(s.Pseudo - PseudoKind.MeterOptimum) + 1)
                    {
                        return false;
                    }
                }

                // CSS Scoping 1 §3.3: ::slotted() takes a compound that the slotted element must match; CSS Shadow Parts 1 §4: ::part() names
                // the parts of the originating element's shadow tree. Both are tested only when the caller supplied the element.
                if (s.Scope == ScopeKind.Slotted)
                {
                    if (c.SlottedEl < 0 || !PlainMatchList(ref c, s.Sub!, c.SlottedEl))
                    {
                        return false;
                    }
                }
                else if (s.Scope == ScopeKind.Part)
                {
                    if (c.PartEl < 0 || c.PartNames is null || !HasAllNames(c.PartNames, s.Strings!))
                    {
                        return false;
                    }

                    afterPart = true;
                }

                continue;
            }

            if (afterPart)
            {
                // What follows ::part() describes the part element, which is in another tree than the selector's.
                if (!PlainMatchSimple(ref c, s, c.PartEl))
                {
                    return false;
                }

                continue;
            }

            if (afterButton && c.ButtonKindPlusOne != 0)
            {
                // CSS Overflow 5 section 3.4: :enabled and :disabled written after ::scroll-button() describe the button, not its originating element.
                c.OnButton = true;
                bool matched = MatchSimple(ref c, s, el);
                c.OnButton = false;
                if (!matched)
                {
                    return false;
                }

                continue;
            }

            if (featureless)
            {
                if (!MatchHostSimple(ref c, s, el))
                {
                    return false;
                }

                mentionsHost |= s.MentionsHost;
            }
            else if (!MatchSimple(ref c, s, el))
            {
                return false;
            }
        }

        return !featureless || mentionsHost;
    }

    private static bool HasAllNames(string[] have, string[] wanted)
    {
        foreach (string w in wanted)
        {
            if (Array.IndexOf(have, w) < 0)
            {
                return false;
            }
        }

        return true;
    }

    // Evaluates against an element in another tree than the selector's: no host step, no featureless host.
    private static bool PlainMatchList(ref MatchCtx c, SelectorList list, int el)
    {
        (int scope, int host, int slotted, int part, bool bulk) = (c.ScopeRoot, c.HostEl, c.SlottedEl, c.PartEl, c.Bulk);
        c.ScopeRoot = c.HostEl = c.SlottedEl = c.PartEl = -1;

        // The page-wide :has() marks are built over the tree of the element the match started from; this element is in another tree.
        c.Bulk = false;
        bool r = MatchList(ref c, list, el);
        (c.ScopeRoot, c.HostEl, c.SlottedEl, c.PartEl, c.Bulk) = (scope, host, slotted, part, bulk);
        return r;
    }

    private static bool PlainMatchSimple(ref MatchCtx c, Simple s, int el)
    {
        (int scope, int host, int slotted, int part, bool bulk) = (c.ScopeRoot, c.HostEl, c.SlottedEl, c.PartEl, c.Bulk);
        c.ScopeRoot = c.HostEl = c.SlottedEl = c.PartEl = -1;
        c.Bulk = false;
        bool r = MatchSimple(ref c, s, el);
        (c.ScopeRoot, c.HostEl, c.SlottedEl, c.PartEl, c.Bulk) = (scope, host, slotted, part, bulk);
        return r;
    }

    /// <summary>
    /// One simple selector of a compound tested against the shadow host from inside its shadow tree (CSS Scoping 1 §3.2.2: the host is
    /// featureless). The host forms match; <c>:is()</c>, <c>:where()</c> and <c>:not()</c> are evaluated when a host form occurs somewhere in
    /// their arguments; <c>:has()</c> reads the shadow tree; everything else (type, class, id, attribute, other pseudo-classes) does not match.
    /// </summary>
    private static bool MatchHostSimple(ref MatchCtx c, Simple s, int el)
    {
        switch (s.Scope)
        {
            case ScopeKind.Host:
                return true;
            case ScopeKind.HostFunction:
                return PlainMatchList(ref c, s.Sub!, el);
            case ScopeKind.HostContext:
            {
                // The host or one of its shadow-including ancestors matches the argument.
                Arena a = c.A;
                for (int x = el; x >= 0;)
                {
                    if (PlainMatchList(ref c, s.Sub!, x))
                    {
                        return true;
                    }

                    int p = a.Parent[x];
                    x = p < 0 ? -1 : a.Kind[p] == (byte)NodeKind.Element ? p : a.Kind[p] == (byte)NodeKind.ShadowRoot ? a.Aux[p] : -1;
                }

                return false;
            }
        }

        if (s.Kind == SimpleKind.Logical && s.Logical != LogicalKind.Has)
        {
            return s.MentionsHost && MatchIsOrNot(ref c, s, el);
        }

        if (s.Kind == SimpleKind.Logical && c.ScopeRoot >= 0)
        {
            // The host's :has() looks into its shadow tree (the root stands in as the anchor); the marks of a bulk match belong to another tree.
            bool bulk = c.Bulk;
            c.Bulk = false;
            bool found = false;
            foreach (ComplexSelector rel in s.Sub!.Items)
            {
                if (!rel.Invalid && !rel.HasPseudoElement && HasRelative(ref c, rel, c.ScopeRoot))
                {
                    found = true;
                    break;
                }
            }

            c.Bulk = bulk;
            return found;
        }

        return false;
    }

    private static bool MatchSimple(ref MatchCtx c, Simple s, int el)
    {
        Arena a = c.A;
        switch (s.Kind)
        {
            case SimpleKind.Type:
                return MatchType(ref c, s, el);

            case SimpleKind.Id:
            {
                if (LacksOwnName(ref c, s, el))
                {
                    return false;
                }

                var n = new Node(c.Doc, el);
                int at = n.FindAttr(N.Id);
                if (at < 0)
                {
                    return false;
                }

                ReadOnlySpan<char> v = n.AttrValue(at);
                return c.Quirks ? ClassList.IsAsciiEqual(v, s.Name) : v.SequenceEqual(s.Name);
            }

            case SimpleKind.Class:
            {
                if (LacksOwnName(ref c, s, el))
                {
                    return false;
                }

                var n = new Node(c.Doc, el);
                int at = n.FindAttr(N.Class);
                if (at < 0)
                {
                    return false;
                }

                return new ClassList(n.AttrValue(at)).Contains(s.Name, c.Quirks);
            }

            case SimpleKind.Attribute:
                return !LacksOwnName(ref c, s, el) && MatchAttribute(ref c, s, el);

            case SimpleKind.PseudoClass:
                return MatchPseudo(ref c, s, el);

            case SimpleKind.Logical:
                switch (s.Logical)
                {
                    case LogicalKind.Has:
                        return MatchHas(ref c, s, el);
                    default:
                        return MatchIsOrNot(ref c, s, el);
                }

            case SimpleKind.Nth:
                return MatchNth(ref c, s, el);

            case SimpleKind.Lang:
            {
                if (!ElementState.TryGetLanguage(new Node(c.Doc, el), out ReadOnlySpan<char> lang, ref c.Steps))
                {
                    return false;
                }

                foreach (string range in s.Strings!)
                {
                    if (ElementState.LangMatches(range, lang))
                    {
                        return true;
                    }
                }

                return false;
            }

            case SimpleKind.Dir:
                return ElementState.IsRtl(new Node(c.Doc, el), ref c.Steps) == (s.Value == "rtl");

            case SimpleKind.Heading:
            {
                int level = ElementState.HeadingLevel(new Node(c.Doc, el));
                if (level == 0)
                {
                    return false;
                }

                for (int i = 0; i < s.Pairs!.Length; i += 2)
                {
                    if (AnB(s.Pairs[i], s.Pairs[i + 1], level))
                    {
                        return true;
                    }
                }

                return false;
            }

            default:
                _ = a;
                return false;
        }
    }

    // Most id, class and attribute selectors a cascade tries name something the element does not have, and one bit tells. Only a
    // match over a snapshot has the table.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool LacksOwnName(ref MatchCtx c, Simple s, int el) => c.OwnNames is { } names && (names.OwnNames(el) & s.OwnBit) == 0;

    private static bool MatchType(ref MatchCtx c, Simple s, int el)
    {
        Arena a = c.A;
        switch (s.Ns)
        {
            case NsKind.None:
                return false;
            case NsKind.Specific:
                if (new Node(c.Doc, el).NamespaceURI != s.NsUri)
                {
                    return false;
                }

                break;
        }

        if (s.IsUniversal)
        {
            return true;
        }

        string local = c.Doc.Names.NameOf(a.Name[el]);
        // HTML 4.16: only an HTML element of an HTML document matches a type selector's name by ASCII case folding.
        return a.Ns[el] == (byte)ElementNamespace.Html && !c.Doc.IsXmlContent
            ? string.Equals(local, s.LowerName, StringComparison.Ordinal)
            : string.Equals(local, s.Name, StringComparison.Ordinal);
    }

    // HTML 4.16 "Case-sensitivity of selectors": values of these attributes compare ASCII case-insensitively on HTML elements.
    private static readonly HashSet<string> s_caseInsensitiveValues = new(StringComparer.Ordinal)
    {
        "accept", "accept-charset", "align", "alink", "axis", "bgcolor", "charset", "checked", "clear", "codetype", "color", "compact",
        "declare", "defer", "dir", "direction", "disabled", "enctype", "face", "frame", "hreflang", "http-equiv", "lang", "language",
        "link", "media", "method", "multiple", "nohref", "noresize", "noshade", "nowrap", "readonly", "rel", "rev", "rules", "scope",
        "scrolling", "selected", "shape", "target", "text", "type", "valign", "valuetype", "vlink",
    };

    private static bool MatchAttribute(ref MatchCtx c, Simple s, int el)
    {
        Arena a = c.A;
        bool htmlEl = a.Ns[el] == (byte)ElementNamespace.Html && !c.Doc.IsXmlContent;
        string wanted = htmlEl ? s.LowerName : s.Name;
        int start = a.AttrStart[el];
        int end = start + a.AttrCount[el];
        NameTable names = c.Doc.Names;
        for (int i = start; i < end; i++)
        {
            var ans = (a.AFlags[i] & AF.Ext) != 0 ? AttributeNamespace.Other : (AttributeNamespace)((a.AFlags[i] & AF.NsMask) >> AF.NsShift);
            switch (s.Ns)
            {
                case NsKind.Unspecified:
                    if (ans != AttributeNamespace.None)
                    {
                        continue;
                    }

                    break;
                case NsKind.None:
                    if (ans != AttributeNamespace.None)
                    {
                        continue;
                    }

                    break;
                case NsKind.Specific:
                    if ((ans == AttributeNamespace.Other ? a.Uris![a.AttrUri![i]] : AttributeNamespaceUri(ans)) != s.NsUri)
                    {
                        continue;
                    }

                    break;
            }

            if (!string.Equals(names.NameOf(a.AName[i]), wanted, StringComparison.Ordinal))
            {
                continue;
            }

            if (s.Op == AttrOp.Exists)
            {
                return true;
            }

            ReadOnlySpan<char> value = (a.AFlags[i] & AF.ValueSide) != 0
                ? a.Side.AsSpan(a.AValOff[i], a.AValLen[i])
                : c.Doc.Source.Text.AsSpan(a.AValOff[i], a.AValLen[i]);
            bool ci = s.Flag == 1 || (s.Flag == 0 && htmlEl && ans == AttributeNamespace.None && s_caseInsensitiveValues.Contains(s.LowerName));
            if (CompareValue(s.Op, value, s.Value, ci))
            {
                return true;
            }
        }

        return false;
    }

    private static string? AttributeNamespaceUri(AttributeNamespace ns) => ns switch
    {
        AttributeNamespace.XLink => "http://www.w3.org/1999/xlink",
        AttributeNamespace.Xml => "http://www.w3.org/XML/1998/namespace",
        AttributeNamespace.Xmlns => "http://www.w3.org/2000/xmlns/",
        _ => null,
    };

    private static bool CompareValue(AttrOp op, ReadOnlySpan<char> value, string wanted, bool ci)
    {
        StringComparison cmp = StringComparison.Ordinal;
        switch (op)
        {
            case AttrOp.Equals:
                return ci ? ClassList.IsAsciiEqual(value, wanted) : value.SequenceEqual(wanted);

            case AttrOp.Includes:
            {
                if (wanted.Length == 0 || ContainsWhitespace(wanted))
                {
                    return false;
                }

                foreach (ReadOnlySpan<char> t in new ClassList(value))
                {
                    if (ci ? ClassList.IsAsciiEqual(t, wanted) : t.SequenceEqual(wanted))
                    {
                        return true;
                    }
                }

                return false;
            }

            case AttrOp.DashMatch:
                if (ci ? ClassList.IsAsciiEqual(value, wanted) : value.SequenceEqual(wanted))
                {
                    return true;
                }

                return value.Length > wanted.Length && value[wanted.Length] == '-'
                       && (ci ? ClassList.IsAsciiEqual(value[..wanted.Length], wanted) : value[..wanted.Length].SequenceEqual(wanted));

            case AttrOp.Prefix:
                return wanted.Length > 0 && value.Length >= wanted.Length
                       && (ci ? ClassList.IsAsciiEqual(value[..wanted.Length], wanted) : value[..wanted.Length].SequenceEqual(wanted));

            case AttrOp.Suffix:
                return wanted.Length > 0 && value.Length >= wanted.Length
                       && (ci ? ClassList.IsAsciiEqual(value[^wanted.Length..], wanted) : value[^wanted.Length..].SequenceEqual(wanted));

            case AttrOp.Substring:
                if (wanted.Length == 0)
                {
                    return false;
                }

                if (!ci)
                {
                    return value.IndexOf(wanted.AsSpan(), cmp) >= 0;
                }

                for (int i = 0; i + wanted.Length <= value.Length; i++)
                {
                    if (ClassList.IsAsciiEqual(value.Slice(i, wanted.Length), wanted))
                    {
                        return true;
                    }
                }

                return false;

            default:
                return false;
        }
    }

    private static bool ContainsWhitespace(string s)
    {
        foreach (char ch in s)
        {
            if (ch is ' ' or '\t' or '\n' or '\f' or '\r')
            {
                return true;
            }
        }

        return false;
    }

    // ---- pseudo-classes ----

    private static bool MatchPseudo(ref MatchCtx c, Simple s, int el)
    {
        Arena a = c.A;
        var n = new Node(c.Doc, el);
        switch (s.Pseudo)
        {
            case PseudoKind.Root:
            {
                int p = a.Parent[el];
                return p >= 0 && a.Kind[p] == (byte)NodeKind.Document;
            }

            case PseudoKind.Empty:
                for (int ch = a.First[el]; ch >= 0; ch = a.Next[ch])
                {
                    byte k = a.Kind[ch];
                    if (k == (byte)NodeKind.Element || (k == (byte)NodeKind.Text && new Node(c.Doc, ch).Data.Length > 0))
                    {
                        return false;
                    }
                }

                return true;

            case PseudoKind.FirstChild:
            {
                SiblingPosition(ref c, el, false, out int pos, out _);
                return pos <= 1;
            }

            case PseudoKind.LastChild:
            {
                SiblingPosition(ref c, el, false, out int pos, out int total);
                return pos >= total;
            }

            case PseudoKind.OnlyChild:
            {
                SiblingPosition(ref c, el, false, out _, out int total);
                return total <= 1;
            }

            case PseudoKind.FirstOfType:
            {
                SiblingPosition(ref c, el, true, out int pos, out _);
                return pos <= 1;
            }

            case PseudoKind.LastOfType:
            {
                SiblingPosition(ref c, el, true, out int pos, out int total);
                return pos >= total;
            }

            case PseudoKind.OnlyOfType:
            {
                SiblingPosition(ref c, el, true, out _, out int total);
                return total <= 1;
            }

            case PseudoKind.HasSlotted:
                // CSS Scoping 1 §3.4: a slot that has flattened assigned nodes, a nested slot's own assigned (or fallback) nodes included.
                if (s.Sub is null)
                {
                    return n.IsSlot && n.AssignedNodes(flatten: true).Count > 0;
                }

                // The functional form: some flattened assigned element matches the argument, tested in its own tree (text never matches).
                if (!n.IsSlot)
                {
                    return false;
                }

                foreach (Node assigned in n.AssignedNodes(flatten: true))
                {
                    if (assigned.IsElement && PlainMatchList(ref c, s.Sub, assigned.Index))
                    {
                        return true;
                    }
                }

                return false;
            case PseudoKind.Scope:
                return c.Scope >= 0 && c.Scope == el;
            case PseudoKind.Defined:
                return c.Custom is { } probe ? probe.IsDefined(n) : ElementState.IsDefined(n);
            case PseudoKind.State:
                if (c.Custom is { } stateProbe)
                    return stateProbe.HasCustomState(n, s.Value!);
                return n.Document!.CustomFacts is { } facts && facts.HasState(n.Index, s.Value);
            case PseudoKind.AnyLink:
                return ElementState.IsLink(n);
            case PseudoKind.Link:
                // Without a visited pass every link is unvisited; in the pass a link the host calls visited is not :link (Selectors 4 section 8.3).
                return ElementState.IsLink(n) && !(c.State is { VisitedPass: true } lp && lp.IsVisited(n));
            case PseudoKind.Visited:
                return c.State is { VisitedPass: true } vp && ElementState.IsLink(n) && vp.IsVisited(n);

            case PseudoKind.Hover:
            {
                InteractionState? st = c.State;
                return st is not null && (InChain(ref c, st.Hover, el, false, true) || InChain(ref c, st.HoverControl, el, false, true));
            }

            case PseudoKind.Active:
            {
                InteractionState? st = c.State;
                return st is not null && (InChain(ref c, st.Active, el, false, true) || InChain(ref c, st.ActiveControl, el, false, true));
            }

            case PseudoKind.Focus:
                return c.State is not null && (InChain(ref c, c.State.Focus, el, true) || DelegatedFocus(ref c, c.State!.Focus, el));
            case PseudoKind.FocusVisible:
                // Only the focused element itself. Selectors 4 leaves the choice to the user agent, and browsers do not give a shadow host the
                // state its tree's focused element has here, though it matches :focus: the host would get a second focus ring.
                return c.State is { FocusVisible: true } && InChain(ref c, c.State.Focus, el, true);
            case PseudoKind.FocusWithin:
                return c.State is not null && InChain(ref c, c.State.Focus, el, false);
            case PseudoKind.Target:
                return c.State is not null && InChain(ref c, c.State.Target, el, true);
            case PseudoKind.TargetWithin:
                return c.State is not null && InChain(ref c, c.State.Target, el, false);
            case PseudoKind.TargetCurrent:
                // CSS Overflow 5 section 3.3.1: only the scroll target itself (and its scroll marker), no ancestors.
                return c.State is { } tc && (InChain(ref c, tc.TargetCurrent, el, true) || tc.InTargetCurrentSets(el));

            case PseudoKind.ScrollbarState:
                return (c.Scrollbar & s.ScrollbarFlag) != 0;
            case PseudoKind.ScrollbarEnabled:
                return (c.Scrollbar & Css.ScrollbarState.Disabled) == 0;

            case PseudoKind.Checked:
                return ElementState.IsChecked(n, c.State?.FormState);
            case PseudoKind.Disabled:
                if (c.OnButton)
                {
                    return c.State is not null && c.State.IsScrollButtonDisabled(Css.PseudoNames.Key(el, (Css.PseudoElementKind)(c.ButtonKindPlusOne - 1)));
                }

                return ElementState.CanBeDisabled(n) && ElementState.IsDisabled(n, c.State?.FormState);
            case PseudoKind.Enabled:
                if (c.OnButton)
                {
                    return c.State is null || !c.State.IsScrollButtonDisabled(Css.PseudoNames.Key(el, (Css.PseudoElementKind)(c.ButtonKindPlusOne - 1)));
                }

                return ElementState.CanBeDisabled(n) && !ElementState.IsDisabled(n, c.State?.FormState);
            case PseudoKind.Required:
                return ElementState.RequiredOrOptionalApplies(n) && ElementState.Has(n, "required");
            case PseudoKind.Optional:
                return ElementState.RequiredOrOptionalApplies(n) && !ElementState.Has(n, "required");
            case PseudoKind.ReadOnly:
                return a.Ns[el] == (byte)ElementNamespace.Html && !ElementState.IsReadWrite(n, c.State?.FormState);
            case PseudoKind.ReadWrite:
                return ElementState.IsReadWrite(n, c.State?.FormState);
            case PseudoKind.PlaceholderShown:
                return ElementState.IsPlaceholderShown(n, c.State?.FormState);
            case PseudoKind.Default:
                return ElementState.IsDefault(n);
            case PseudoKind.Indeterminate:
                return ElementState.IsIndeterminate(n, c.State?.FormState);
            case PseudoKind.Valid:
                return ElementState.IsValidMatch(n, true, c.State?.FormState);
            case PseudoKind.Invalid:
                return ElementState.IsValidMatch(n, false, c.State?.FormState);
            case PseudoKind.UserValid:
                return ElementState.IsUserValidMatch(n, true, c.State?.FormState);
            case PseudoKind.UserInvalid:
                return ElementState.IsUserValidMatch(n, false, c.State?.FormState);
            case PseudoKind.PopoverOpen:
                return c.State?.FormState is { } po && FormStateOverrides.PopoverOpenOf(po.Get(n.Index)) is true;
            case PseudoKind.Modal:
                // HTML: a modal dialog, or an element whose fullscreen flag is set.
                return c.State?.FormState is { } mo && (FormStateOverrides.ModalOf(mo.Get(n.Index)) is true || FormStateOverrides.FullscreenOf(mo.Get(n.Index)));
            case PseudoKind.Fullscreen:
                return c.State?.FormState is { } full && full.MatchesFullscreen(n);
            case PseudoKind.FullscreenElement:
                return c.State?.FormState is { } flag && FormStateOverrides.FullscreenOf(flag.Get(n.Index));
            case PseudoKind.InRange:
                return ElementState.IsInOutOfRange(n, false, c.State?.FormState);
            case PseudoKind.OutOfRange:
                return ElementState.IsInOutOfRange(n, true, c.State?.FormState);
            case PseudoKind.MeterOptimum:
                return ElementState.MeterRegion(n) == 1;
            case PseudoKind.MeterSuboptimum:
                return ElementState.MeterRegion(n) == 2;
            case PseudoKind.MeterEvenLessGood:
                return ElementState.MeterRegion(n) == 3;
            case PseudoKind.Playing:
            case PseudoKind.Paused:
            case PseudoKind.Seeking:
            case PseudoKind.Buffering:
            case PseudoKind.Stalled:
            case PseudoKind.Muted:
            case PseudoKind.VolumeLocked:
                return c.State?.FormState is { } hs && FormStateOverrides.StateOf(hs.Get(n.Index), MediaKind(s.Pseudo)) is true;
            case PseudoKind.Open:
                return c.State?.FormState is { } os && FormStateOverrides.OpenOf(os.Get(n.Index)) is { } ov ? ov : ElementState.IsOpen(n);
            case PseudoKind.HeadingAny:
                return ElementState.HeadingLevel(n) > 0;
            default:
                return false;
        }
    }

    private static FormStateKind MediaKind(PseudoKind k) => k switch
    {
        PseudoKind.Playing => FormStateKind.Playing,
        PseudoKind.Paused => FormStateKind.Paused,
        PseudoKind.Seeking => FormStateKind.Seeking,
        PseudoKind.Buffering => FormStateKind.Buffering,
        PseudoKind.Stalled => FormStateKind.Stalled,
        PseudoKind.Muted => FormStateKind.Muted,
        _ => FormStateKind.VolumeLocked,
    };

    /// <summary>
    /// True when <paramref name="target"/> is this element (<paramref name="selfOnly"/>) or this element or one of its descendants. With
    /// <paramref name="topLayerStops"/> (<c>:hover</c> and <c>:active</c>) the chain ends at the first element in the top layer, that element
    /// included: a top-layer box is laid out against the viewport rather than inside its DOM parent, and a browser's chain does not continue
    /// to the parent or the page behind a dialog or popover.
    /// </summary>
    private static bool InChain(ref MatchCtx c, Node target, int el, bool selfOnly, bool topLayerStops = false)
    {
        if (target.IsNull || !ReferenceEquals(target.Document, c.Doc))
        {
            return false;
        }

        if (selfOnly)
        {
            return target.Index == el;
        }

        Arena a = c.A;
        if (c.Doc.Shadow.HasRoots)
        {
            // Hover, active and focus-within follow the flat tree (CSS Scoping 1 §2.2): a slot is hovered when what is assigned to it is, and a host
            // when anything in its shadow tree is.
            for (int i = target.Index, guard = 0; i >= 0 && guard < 1 << 20; i = c.Doc.Shadow.FlatParent(a, i), guard++)
            {
                if (i == el)
                {
                    return true;
                }

                if (topLayerStops && IsTopLayer(ref c, i))
                {
                    return false;
                }
            }

            return false;
        }

        for (int i = target.Index; i >= 0; i = a.Parent[i])
        {
            if (i == el)
            {
                return true;
            }

            if (topLayerStops && IsTopLayer(ref c, i))
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>Whether the element is in the top layer: a popover that is showing, a modal dialog or a fullscreen element (CSS Positioned Layout 4 section 5.2).</summary>
    private static bool IsTopLayer(ref MatchCtx c, int index) =>
        c.State?.FormState is { } f && c.A.Kind[index] == (byte)NodeKind.Element && FormStateOverrides.InTopLayer(f.Get(index));

    /// <summary>
    /// A shadow host matches <c>:focus</c> while an element of its shadow tree, at any depth of nested shadow trees, holds focus (Selectors 4 on
    /// the focused area; HTML "focus chain", where the host is the focused element as seen from outside). That holds whether or not the root
    /// delegates focus. The host is reached only by crossing a shadow root: an element assigned to a slot is a DOM child of the host, and focusing
    /// it does not focus the host.
    /// </summary>
    private static bool DelegatedFocus(ref MatchCtx c, Node target, int el)
    {
        Arena a = c.A;
        int root = a.Aux[el];
        if (target.IsNull || !ReferenceEquals(target.Document, c.Doc) || root < 0 || a.Kind[root] != (byte)NodeKind.ShadowRoot)
        {
            return false;
        }

        for (int i = target.Index, guard = 0; i >= 0 && guard < 1 << 20; guard++)
        {
            int p = a.Parent[i];
            if (p >= 0 && a.Kind[p] == (byte)NodeKind.ShadowRoot)
            {
                i = a.Aux[p];
                if (i == el)
                {
                    return true;
                }
            }
            else
            {
                i = p;
            }
        }

        return false;
    }

    // ---- :nth-* ----

    internal static bool AnB(int a, int b, int pos)
    {
        long d = (long)pos - b;
        if (a == 0)
        {
            return d == 0;
        }

        return d % a == 0 && d / a >= 0;
    }

    // :is(), :where() and :not() are pure in the element for a fixed document and interaction state, and a descendant combinator
    // inside them asks the same question of the same ancestors again from every element below. Nested forms (what CSS nesting
    // desugars to) would otherwise cost depth^nesting. In a bulk query the answers are kept per (selector, element), except
    // for arguments that cost less to evaluate again than to remember (see IsCheap).

    // A one-off query (Matches, QuerySelector(All), Closest) has no memo to begin with, so a flat :is(a, b) pays nothing. Once
    // evaluations nest (an :is() asked from inside another one's argument, where the same ancestor is asked again from every
    // element below), the ctx starts the same per-(selector, element) memo after a few such calls, so the cost is
    // (nested selectors x elements) rather than depth to the nesting.
    private const int NestedBeforeMemo = 32;

    // Arguments that are one compound each of type, id, class and attribute selectors, a few in all, such as :not([hidden]) or
    // :where(.a, .b): evaluating them looks at the element only and takes a bounded time, so no table entry is spent on them.
    private const int CheapSimpleLimit = 16;

    private static bool IsCheap(SelectorList list)
    {
        int simples = 0;
        foreach (ComplexSelector s in list.Items)
        {
            if (s.Compounds.Length != 1 || (simples += s.Compounds[0].Parts.Length) > CheapSimpleLimit)
            {
                return false;
            }

            foreach (Simple part in s.Compounds[0].Parts)
            {
                if (part.Kind is not (SimpleKind.Type or SimpleKind.Id or SimpleKind.Class or SimpleKind.Attribute))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool MatchIsOrNot(ref MatchCtx c, Simple s, int el)
    {
        // Cheap arguments still count as nested evaluations: they show that the enclosing answers are worth keeping.
        LogicalMemo? memo = c.LogicalMemo;
        if (memo is null && c.LogicalDepth > 0 && ++c.LogicalNested > NestedBeforeMemo)
        {
            c.LogicalMemo = memo = c.Scratch?.TakeLogical(c.Meter is not null) ?? new();
        }

        if (s.CheapArguments == 0)
        {
            s.CheapArguments = IsCheap(s.Sub!) ? (byte)1 : (byte)2;
        }

        if (s.CheapArguments == 1)
        {
            return MatchList(ref c, s.Sub!, el) != (s.Logical == LogicalKind.Not);
        }

        if (memo is not null && memo.TryGet(s, el, out bool known))
        {
            c.Steps += memo.StepsOf(s, el);
            return known;
        }

        long before = c.Steps;
        c.LogicalDepth++;
        bool r = MatchList(ref c, s.Sub!, el);
        c.LogicalDepth--;
        if (s.Logical == LogicalKind.Not)
        {
            r = !r;
        }

        memo?.Set(s, el, r, c.Steps - before);

        return r;
    }

    /// <summary>
    /// The 1-based position of an element among its element siblings (or those of its type) and how many there are; 0 for a non-element.
    /// A snapshot reads a table built once. A live tree changes between calls, so there each parent is numbered when first asked about and
    /// kept until the next change.
    /// An element with no parent is its own only sibling (Selectors 4 §14.1).
    /// </summary>
    private static void SiblingPosition(ref MatchCtx c, int el, bool byType, out int pos, out int total)
    {
        Arena a = c.A;
        if (!c.Doc.IsLive)
        {
            DocumentIndex.SiblingTable t = byType ? c.Doc.Index.Types : c.Doc.Index.Siblings;
            pos = t.Position[el];
            total = t.Total[el];
            return;
        }

        if (a.Kind[el] != (byte)NodeKind.Element)
        {
            pos = 0;
            total = 0;
            return;
        }

        int parent = a.Parent[el];
        if (parent < 0)
        {
            pos = 1;
            total = 1;
            return;
        }

        c.Doc.LiveSiblings.Of(a, parent, el, byType, out pos, out total);
    }

    private static bool MatchNth(ref MatchCtx c, Simple s, int el)
    {
        Arena a = c.A;
        bool fromEnd = s.Nth is NthKind.LastChild or NthKind.LastOfType;
        if (s.Sub is null)
        {
            SiblingPosition(ref c, el, s.Nth is not (NthKind.Child or NthKind.LastChild), out int pos, out int total);
            if (pos == 0)
            {
                return false;
            }

            return AnB(s.A, s.B, fromEnd ? total - pos + 1 : pos);
        }

        // "of S": the element must match S and is counted among the siblings that do.
        if (!MatchList(ref c, s.Sub, el))
        {
            return false;
        }

        int parent = a.Parent[el];
        if (parent < 0)
        {
            return AnB(s.A, s.B, 1);
        }

        if (c.Bulk)
        {
            c.NthCaches ??= [];
            if (!c.NthCaches.TryGetValue(s, out NthOfCache? cache))
            {
                cache = new NthOfCache(a.Count);
                c.NthCaches[s] = cache;
            }

            if (!cache.Done[parent])
            {
                long before = c.Steps;
                int k = 0;
                for (int x = a.First[parent]; x >= 0; x = a.Next[x])
                {
                    if ((x & 255) == 0)
                    {
                        CallerStop.Token.ThrowIfCancellationRequested();
                    }

                    c.Steps++;
                    if (a.Kind[x] == (byte)NodeKind.Element && MatchList(ref c, s.Sub, x))
                    {
                        cache.FromStart[x] = ++k;
                    }
                }

                for (int x = a.First[parent]; x >= 0; x = a.Next[x])
                {
                    if (cache.FromStart[x] > 0)
                    {
                        cache.FromEnd[x] = k - cache.FromStart[x] + 1;
                    }
                }

                cache.Steps[parent] = c.Steps - before;
                c.Steps = before;

                // Only now: a walk that was cancelled is made again.
                cache.Done[parent] = true;
            }

            c.Meter?.Share(s, parent, cache.Steps.GetValueOrDefault(parent));

            return AnB(s.A, s.B, fromEnd ? cache.FromEnd[el] : cache.FromStart[el]);
        }

        int index = 0;
        if (fromEnd)
        {
            for (int x = el; x >= 0; x = a.Next[x])
            {
                c.Steps++;
                if (a.Kind[x] == (byte)NodeKind.Element && MatchList(ref c, s.Sub, x))
                {
                    index++;
                }
            }
        }
        else
        {
            for (int x = el; x >= 0; x = a.Prev[x])
            {
                c.Steps++;
                if (a.Kind[x] == (byte)NodeKind.Element && MatchList(ref c, s.Sub, x))
                {
                    index++;
                }
            }
        }

        return AnB(s.A, s.B, index);
    }

    // ---- :has() ----

    private static bool MatchHas(ref MatchCtx c, Simple s, int el)
    {
        foreach (ComplexSelector rel in s.Sub!.Items)
        {
            if (!rel.Invalid && !rel.HasPseudoElement && HasRelative(ref c, rel, el))
            {
                return true;
            }
        }

        return false;
    }

    // Whether an element that a one-compound relative selector reaches from the anchor matches it; counts the elements tried.
    private static bool WalkRelative(ref MatchCtx c, Combinator leading, Compound k, int anchor, ref int visited)
    {
        Arena a = c.A;
        switch (leading)
        {
            case Combinator.Child:
                for (int ch = a.First[anchor]; ch >= 0; ch = a.Next[ch])
                {
                    if (a.Kind[ch] == (byte)NodeKind.Element && Count(ref visited) && MatchCompound(ref c, k, ch))
                    {
                        return true;
                    }
                }

                return false;
            case Combinator.NextSibling:
            {
                int q = NextElement(a, anchor);
                return q >= 0 && Count(ref visited) && MatchCompound(ref c, k, q);
            }

            case Combinator.SubsequentSibling:
                for (int q = NextElement(a, anchor); q >= 0; q = NextElement(a, q))
                {
                    if (Count(ref visited) && MatchCompound(ref c, k, q))
                    {
                        return true;
                    }
                }

                return false;
            default:
                for (int d = Node.NextPreorder(a, anchor, anchor); d >= 0; d = Node.NextPreorder(a, d, anchor))
                {
                    if (a.Kind[d] == (byte)NodeKind.Element && Count(ref visited) && MatchCompound(ref c, k, d))
                    {
                        return true;
                    }
                }

                return false;
        }
    }

    private static bool Count(ref int visited)
    {
        visited++;
        return true;
    }

    private static bool HasRelative(ref MatchCtx c, ComplexSelector rel, int anchor)
    {
        if (HasColumn(rel) || rel.Leading == Combinator.Column)
        {
            return false;
        }

        Arena a = c.A;
        int visited = 0;
        if (c.Bulk)
        {
            // One pass over the tree per compound marks every element that has a match; each :has() test is then a bit
            // lookup, so a deep or wide tree costs linear time rather than a walk per element.
            Dictionary<ComplexSelector, ulong[]> all = c.HasMarks ??= [];
            bool have = all.TryGetValue(rel, out ulong[]? marks);

            // Marks cleared after an interaction-state change are filled into the same arrays again.
            bool stale = have && c.StaleHasMarks is { } cleared && cleared.Contains(rel);
            if (!have || stale)
            {
                // An argument of several compounds walks from the anchors first and marks only once that has cost what
                // marking does: a restyle after a state change asks about a few anchors.
                bool many = rel.Compounds.Length > 1;
                // Under a limit always mark: what walks cost depends on which elements were asked before.
                Dictionary<ComplexSelector, int>? walked = c.Meter is not null ? null : c.HasWalked ?? (many ? c.Walked ??= [] : null);
                if (walked is not null && (many || !stale) && walked.GetValueOrDefault(rel) is int before && before < a.Count)
                {
                    bool found = WalkForward(ref c, rel, anchor, ref visited);
                    walked[rel] = before + visited + 1;
                    return found;
                }

                long unbuilt = c.Steps;
                marks = BuildHasMarks(ref c, rel, marks);
                all[rel] = marks;
                (c.HasSteps ??= [])[rel] = c.Steps - unbuilt;
                c.Steps = unbuilt;
                c.StaleHasMarks?.Remove(rel);
            }

            c.Meter?.Share(rel, 0, c.HasSteps?.GetValueOrDefault(rel) ?? 0);
            return (marks![anchor >> 6] & (1UL << (anchor & 63))) != 0;
        }

        return WalkForward(ref c, rel, anchor, ref visited);
    }

    // Whether the argument of a :has() matches from one anchor, visiting what it can reach from there.
    private static bool WalkForward(ref MatchCtx c, ComplexSelector rel, int anchor, ref int visited)
    {
        Arena a = c.A;
        if (rel.Compounds.Length == 1)
        {
            int seenBefore = visited;
            bool one = WalkRelative(ref c, rel.Leading, rel.Compounds[0], anchor, ref visited);
            c.Steps += visited - seenBefore;
            return one;
        }

        int before = visited;

        // General case: walk forward from the anchor one compound at a time, keeping the set of elements reached.
        // The lists and the set come from the owner's scratch when it has one (a :has() cannot nest in a :has(), but a busy flag keeps
        // a re-entrant call safe), so the walk allocates nothing after the first use.
        MatchScratch.Storage? sc = c.Scratch?.Own is { HasBusy: false } owner ? owner : null;
        List<int> frontier = sc?.FrontierA ?? [];
        List<int> next = sc?.FrontierB ?? [];
        HashSet<int> seen = sc?.Seen ?? [];
        if (sc is not null)
        {
            sc.HasBusy = true;
        }

        frontier.Clear();
        frontier.Add(anchor);
        for (int step = 0; step < rel.Compounds.Length; step++)
        {
            Combinator comb = step == 0 ? rel.Leading : rel.Combs[step - 1];
            Compound k = rel.Compounds[step];
            next.Clear();
            seen.Clear();
            foreach (int f in frontier)
            {
                switch (comb)
                {
                    case Combinator.Child:
                        for (int ch = a.First[f]; ch >= 0; ch = a.Next[ch])
                        {
                            if (++visited > 0 && a.Kind[ch] == (byte)NodeKind.Element && seen.Add(ch) && MatchCompound(ref c, k, ch))
                            {
                                next.Add(ch);
                            }
                        }

                        break;
                    case Combinator.NextSibling:
                    {
                        int q = NextElement(a, f);
                        visited++;
                        if (q >= 0 && seen.Add(q) && MatchCompound(ref c, k, q))
                        {
                            next.Add(q);
                        }

                        break;
                    }

                    case Combinator.SubsequentSibling:
                        for (int q = NextElement(a, f); q >= 0; q = NextElement(a, q))
                        {
                            visited++;
                            if (!seen.Add(q))
                            {
                                break; // Everything after q was reached from an earlier frontier element.
                            }

                            if (MatchCompound(ref c, k, q))
                            {
                                next.Add(q);
                            }
                        }

                        break;
                    default:
                    {
                        int d = Node.NextPreorder(a, f, f);
                        while (d >= 0)
                        {
                            visited++;
                            if (a.Kind[d] == (byte)NodeKind.Element)
                            {
                                if (!seen.Add(d))
                                {
                                    d = NextSkippingChildren(a, d, f);
                                    continue;
                                }

                                if (MatchCompound(ref c, k, d))
                                {
                                    next.Add(d);
                                }
                            }

                            d = Node.NextPreorder(a, d, f);
                        }

                        break;
                    }
                }
            }

            if (next.Count == 0)
            {
                if (sc is not null)
                {
                    sc.HasBusy = false;
                }

                c.Steps += visited - before;
                return false;
            }

            (frontier, next) = (next, frontier);
        }

        if (sc is not null)
        {
            sc.HasBusy = false;
        }

        c.Steps += visited - before;
        return true;
    }

    private static int NextSkippingChildren(Arena a, int i, int scope)
    {
        while (i >= 0 && i != scope)
        {
            if (a.Next[i] >= 0)
            {
                return a.Next[i];
            }

            i = a.Parent[i];
        }

        return -1;
    }

    private static ulong[] BuildHasMarks(ref MatchCtx c, ComplexSelector rel, ulong[]? reuse)
    {
        Arena a = c.A;
        int words = (a.Count >> 6) + 1;
        ulong[] marks = reuse ?? new ulong[words];

        // The sets between the first and the last compound are kept by an owner that has somewhere to keep them.
        ulong[]? one = null;
        ulong[]? other = null;
        if (rel.Compounds.Length > 1)
        {
            one = c.Scratch?.Own.Marks(0, words) ?? new ulong[words];
            other = rel.Compounds.Length > 2 ? c.Scratch?.Own.Marks(1, words) ?? new ulong[words] : null;
        }

        // Matching from inside a shadow tree, its host is featureless. The other trees' marks are read by rules to which it is an element like
        // any other (a document rule with the same selector), so they are made with the host as one.
        int host = c.HostEl;

        // "reached" holds the elements that the compound at hand and all to its right match from; null stands for all.
        ulong[]? reached = null;
        for (int step = rel.Compounds.Length - 1; step >= 0; step--)
        {
            ulong[] into = step == 0 ? marks : (rel.Compounds.Length - 1 - step) % 2 == 0 ? one! : other!;
            Array.Clear(into);
            Combinator comb = step == 0 ? rel.Leading : rel.Combs[step - 1];
            c.HostEl = c.TreeRoot == c.ScopeRoot ? host : -1;
            MarkTree(ref c, rel.Compounds[step], comb, c.TreeRoot, reached, into);

            // The marks are kept for the selector, which may serve every tree of the document: a sheet used by the document and by
            // shadow trees, or a :host() or ::part() rule, whose anchor is in another tree than the element the match started from.
            if (c.Doc.Shadow.HasRoots)
            {
                for (int root = 0; root < a.Count; root++)
                {
                    if (root != c.TreeRoot && (root == 0 || (a.Kind[root] == (byte)NodeKind.ShadowRoot && a.Aux[root] >= 0)))
                    {
                        c.HostEl = root == c.ScopeRoot ? host : -1;
                        MarkTree(ref c, rel.Compounds[step], comb, root, reached, into);
                    }
                }
            }

            reached = into;
        }

        c.HostEl = host;
        return marks;
    }

    private static void MarkTree(ref MatchCtx c, Compound k, Combinator comb, int tree, ulong[]? among, ulong[] marks)
    {
        Arena a = c.A;
        if (c.Cache?.NamesOf(c.Doc, k, tree) is { } names)
        {
            List<int> found = names.For(k);

            // Counted as the walk counts, so that what a limit allows does not depend on which was taken.
            c.Steps += names.Nodes;
            Css.RestyleWork.MarkTried += found.Count;
            for (int i = 0; i < found.Count; i++)
            {
                if ((i & 1023) == 0)
                {
                    CallerStop.Token.ThrowIfCancellationRequested();
                }

                int x = found[i];
                if ((among is null || (among[x >> 6] & (1UL << (x & 63))) != 0) && MatchCompound(ref c, k, x))
                {
                    MarkFrom(a, comb, x, marks);
                }
            }

            return;
        }

        for (int x = Node.NextPreorder(a, tree, tree); x >= 0; x = Node.NextPreorder(a, x, tree))
        {
            if ((x & 1023) == 0)
            {
                CallerStop.Token.ThrowIfCancellationRequested();
            }

            c.Steps++;
            if (a.Kind[x] != (byte)NodeKind.Element)
            {
                continue;
            }

            Css.RestyleWork.MarkTried++;
            if ((among is null || (among[x >> 6] & (1UL << (x & 63))) != 0) && MatchCompound(ref c, k, x))
            {
                MarkFrom(a, comb, x, marks);
            }
        }
    }

    // Marks the elements that reach x by the combinator.
    private static void MarkFrom(Arena a, Combinator comb, int x, ulong[] marks)
    {
        switch (comb)
        {
            case Combinator.Child:
            {
                int p = a.Parent[x];
                if (p >= 0)
                {
                    marks[p >> 6] |= 1UL << (p & 63);
                }

                break;
            }

            case Combinator.NextSibling:
            {
                int q = PrevElement(a, x);
                if (q >= 0)
                {
                    marks[q >> 6] |= 1UL << (q & 63);
                }

                break;
            }

            case Combinator.SubsequentSibling:
                for (int q = PrevElement(a, x); q >= 0 && (marks[q >> 6] & (1UL << (q & 63))) == 0; q = PrevElement(a, q))
                {
                    marks[q >> 6] |= 1UL << (q & 63);
                }

                break;
            default:
                for (int p = a.Parent[x]; p >= 0 && (marks[p >> 6] & (1UL << (p & 63))) == 0; p = a.Parent[p])
                {
                    marks[p >> 6] |= 1UL << (p & 63);
                }

                break;
        }
    }
}
