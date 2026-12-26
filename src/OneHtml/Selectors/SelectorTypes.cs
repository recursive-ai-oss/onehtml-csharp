using System;
using System.Threading;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>A selector combinator (Selectors 4 §16).</summary>
public enum Combinator : byte
{
    /// <summary>Whitespace: a descendant.</summary>
    Descendant = 0,

    /// <summary><c>&gt;</c>: a child.</summary>
    Child = 1,

    /// <summary><c>+</c>: the next sibling.</summary>
    NextSibling = 2,

    /// <summary><c>~</c>: a later sibling.</summary>
    SubsequentSibling = 3,

    /// <summary><c>||</c>: the column combinator. It parses, but nothing in an HTML document is in a grid column, so it never matches.</summary>
    Column = 4,
}

/// <summary>The specificity of a selector (Selectors 4 §17): ID, class-like and type-like counts.</summary>
/// <param name="A">The number of ID selectors.</param>
/// <param name="B">The number of class, attribute and pseudo-class selectors.</param>
/// <param name="C">The number of type selectors and pseudo-elements.</param>
public readonly record struct Specificity(int A, int B, int C) : IComparable<Specificity>
{
    /// <summary>Compares lexicographically by A, then B, then C.</summary>
    /// <param name="other">The other specificity.</param>
    public int CompareTo(Specificity other)
    {
        int c = A.CompareTo(other.A);
        if (c != 0)
        {
            return c;
        }

        c = B.CompareTo(other.B);
        return c != 0 ? c : C.CompareTo(other.C);
    }

    /// <summary>The component-wise sum.</summary>
    /// <param name="x">A specificity.</param>
    /// <param name="y">Another.</param>
    public static Specificity operator +(Specificity x, Specificity y) => new(x.A + y.A, x.B + y.B, x.C + y.C);

    /// <summary>True when <paramref name="x"/> is more specific.</summary>
    /// <param name="x">A specificity.</param>
    /// <param name="y">Another.</param>
    public static bool operator >(Specificity x, Specificity y) => x.CompareTo(y) > 0;

    /// <summary>True when <paramref name="x"/> is less specific.</summary>
    /// <param name="x">A specificity.</param>
    /// <param name="y">Another.</param>
    public static bool operator <(Specificity x, Specificity y) => x.CompareTo(y) < 0;

    /// <summary>True when <paramref name="x"/> is at least as specific.</summary>
    /// <param name="x">A specificity.</param>
    /// <param name="y">Another.</param>
    public static bool operator >=(Specificity x, Specificity y) => x.CompareTo(y) >= 0;

    /// <summary>True when <paramref name="x"/> is at most as specific.</summary>
    /// <param name="x">A specificity.</param>
    /// <param name="y">Another.</param>
    public static bool operator <=(Specificity x, Specificity y) => x.CompareTo(y) <= 0;
}

/// <summary>What a rightmost compound selector can be looked up by, for bucketing rules.</summary>
public enum SelectorKeyKind : byte
{
    /// <summary>No usable key: the compound needs a full scan.</summary>
    None = 0,

    /// <summary>An ID selector; <see cref="SelectorKey.Name"/> is the id.</summary>
    Id = 1,

    /// <summary>A class selector; <see cref="SelectorKey.Name"/> is the class.</summary>
    Class = 2,

    /// <summary>A type selector; <see cref="SelectorKey.Name"/> is the name, ASCII lower-cased (look elements up by their lower-cased local name).</summary>
    Tag = 3,
}

/// <summary>The bucket key of one complex selector's rightmost compound.</summary>
/// <param name="Kind">What the key is.</param>
/// <param name="Name">The id, class or lower-cased tag name; empty for <see cref="SelectorKeyKind.None"/>.</param>
public readonly record struct SelectorKey(SelectorKeyKind Kind, string Name)
{
    // The bucket key of a rightmost compound: id, else class, else type.
    internal static SelectorKey Of(Compound last)
    {
        SelectorKey key = default;
        foreach (Simple p in last.Parts)
        {
            if (p.Kind == SimpleKind.Id)
            {
                return new SelectorKey(SelectorKeyKind.Id, p.Name);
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

        return key;
    }
}

/// <summary>
/// What a selector's result depends on besides the element's own name, id, classes and attributes. A restyle or
/// re-check engine uses these to decide what a DOM or state change can affect.
/// </summary>
[Flags]
public enum SelectorDependencies
{
    /// <summary>Nothing beyond the element itself and its ancestors.</summary>
    None = 0,

    /// <summary>A <c>:has()</c>: a change below or beside an element can change whether it matches.</summary>
    Has = 1,

    /// <summary>A <c>+</c> or <c>~</c> combinator: a change to an earlier sibling can change the result.</summary>
    SiblingCombinator = 2,

    /// <summary>A positional pseudo-class (<c>:nth-*</c>, <c>:first-child</c>, <c>:only-of-type</c>, …): inserting or removing a sibling changes positions.</summary>
    Structural = 4,

    /// <summary><c>:empty</c>: a change to the element's children changes the result.</summary>
    Empty = 8,

    /// <summary><c>:hover</c>.</summary>
    Hover = 16,

    /// <summary><c>:active</c>.</summary>
    Active = 32,

    /// <summary><c>:focus</c>, <c>:focus-visible</c>.</summary>
    Focus = 64,

    /// <summary><c>:focus-within</c>.</summary>
    FocusWithin = 128,

    /// <summary><c>:target</c> or <c>:target-within</c>.</summary>
    Target = 256,

    /// <summary><c>:lang()</c> or <c>:dir()</c>: the result is inherited from ancestors' attributes.</summary>
    LangOrDir = 512,

    /// <summary>A form or element-state pseudo-class (<c>:checked</c>, <c>:disabled</c>, <c>:valid</c>, <c>:default</c>, …) that reads attributes of the element and of related elements.</summary>
    FormState = 1024,

    /// <summary><c>:scope</c>: the result depends on the scoping element.</summary>
    Scope = 2048,

    /// <summary>A pseudo-class that reads form state a user or script can change (<c>:checked</c>, <c>:disabled</c>, <c>:enabled</c>, <c>:indeterminate</c>, <c>:read-only</c>, <c>:read-write</c>), so its result can change with <see cref="FormStateOverrides"/>.</summary>
    ScriptFormState = 8192,

    /// <summary><c>:defined</c> or <c>:state()</c>: the result follows an element's custom element state, which a restyle is told about through the commit's list of custom element changes rather than through attributes.</summary>
    CustomState = 16384,

    /// <summary>
    /// A pseudo-class that reads state the host supplies about an element through <see cref="FormStateOverrides" /> (<c>:playing</c>, <c>:paused</c>, <c>:seeking</c>, <c>:buffering</c>, <c>:stalled</c>,
    /// <c>:muted</c>, <c>:volume-locked</c>, and <c>:open</c> for a picker): its result can change with a <see cref="FormStateChange"/>.
    /// </summary>
    HostState = 32768,

    /// <summary>A selector that can never match an element in this library (pseudo-elements, <c>:visited</c>, <c>:autofill</c>, …).</summary>
    NeverMatches = 4096,
}

/// <summary>Limits on selector parsing, checked while parsing and before work they guard.</summary>
public sealed class SelectorLimits
{
    /// <summary>The defaults: 65,536 characters, nesting 16, 128 compounds per complex selector, 4,096 complex selectors and 16,384 simple selectors in total.</summary>
    public static SelectorLimits Default { get; } = new();

    /// <summary>The longest selector text. Default 65,536.</summary>
    public int MaxLength { get; init; } = 1 << 16;

    /// <summary>
    /// How deeply <c>:is()</c>, <c>:not()</c>, <c>:has()</c> and the like nest. Default 16. Raised past what the thread's stack holds,
    /// parsing still ends in <see cref="SelectorLimitExceededException"/>.
    /// </summary>
    public int MaxNesting { get; init; } = 16;

    /// <summary>
    /// Compound selectors in one complex selector. Default 128. Matching a selector that is thousands of compounds deep, its nested
    /// arguments included, on a thread with little stack throws <see cref="System.InsufficientExecutionStackException"/>.
    /// </summary>
    public int MaxCompounds { get; init; } = 128;

    /// <summary>Complex selectors in the whole parse, nested ones included. Default 4,096.</summary>
    public int MaxComplexSelectors { get; init; } = 4096;

    /// <summary>Simple selectors in the whole parse. Default 16,384.</summary>
    public int MaxSimpleSelectors { get; init; } = 1 << 14;
}

/// <summary>Options for parsing selectors.</summary>
public sealed class SelectorParseOptions
{
    /// <summary>
    /// The namespace prefixes in scope (<c>@namespace</c> rules): prefix to namespace URI. The empty prefix names the default
    /// namespace. <see langword="null"/> (the default) declares none: <c>ns|a</c> is then a syntax error and type selectors
    /// match elements of any namespace.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Namespaces { get; init; }

    /// <summary>The limits; <see cref="SelectorLimits.Default"/> when null.</summary>
    public SelectorLimits? Limits { get; init; }

    internal bool UserAgent { get; init; }
}

/// <summary>The selector text is not a valid selector list (DOM <c>SyntaxError</c>), or is beyond a limit.</summary>
public class SelectorSyntaxException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What was wrong.</param>
    public SelectorSyntaxException(string message)
        : base(message)
    {
    }

    /// <summary>Creates the exception.</summary>
    public SelectorSyntaxException()
        : base("The selector is not valid.")
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="message">What was wrong.</param>
    /// <param name="innerException">The cause.</param>
    public SelectorSyntaxException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>A selector limit from <see cref="SelectorLimits"/> was exceeded.</summary>
public sealed class SelectorLimitExceededException : SelectorSyntaxException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="limit">The name of the limit.</param>
    public SelectorLimitExceededException(string limit)
        : base("The selector exceeds the limit " + limit + ".")
    {
        Limit = limit;
    }

    /// <summary>Creates the exception.</summary>
    public SelectorLimitExceededException()
        : this("selector")
    {
    }

    /// <summary>Creates the exception.</summary>
    /// <param name="limit">The name of the limit.</param>
    /// <param name="innerException">The cause.</param>
    public SelectorLimitExceededException(string limit, Exception innerException)
        : base("The selector exceeds the limit " + limit + ".", innerException)
    {
        Limit = limit;
    }

    /// <summary>The name of the limit that was hit.</summary>
    public string Limit { get; } = "selector";
}

/// <summary>
/// The interaction state a dynamic pseudo-class is matched against. Script-driven states are invisible to the library,
/// so the default is "nothing hovered, focused, active or targeted". All handles must belong to the document queried.
/// </summary>
public sealed class InteractionState
{
    private Node _focus;
    private bool _focusVisible;
    private Node _hover;
    private Node _hoverControl;
    private Node _active;
    private Node _activeControl;
    private Node _target;
    private Node _targetCurrent;
    private NodeSet? _targetCurrentNodes;
    private HashSet<int>? _targetCurrentLive;
    private FormStateOverrides? _form;

    /// <summary>The host's answer to "has this link been visited"; null means none has. Read only when <see cref="VisitedPass"/> is set.</summary>
    internal Func<Node, bool>? VisitedLinks { get; init; }

    /// <summary>True for the pass that computes how visited links paint: <c>:visited</c> matches the links <see cref="VisitedLinks"/> accepts and <c>:link</c> does not. Every other match treats every link as unvisited, so a page cannot learn the history from a selector or a computed style.</summary>
    internal bool VisitedPass { get; init; }

    internal bool IsVisited(Node link) => VisitedLinks is { } f && f(link);

    /// <summary>
    /// Form state that differs from the document's attributes (<c>:checked</c>, <c>:disabled</c>, <c>:enabled</c>, <c>:indeterminate</c>, <c>:read-only</c>,
    /// <c>:read-write</c>); null or empty for none. Its elements must belong to the document queried.
    /// </summary>
    public FormStateOverrides? FormState { get => _form; init => _form = value; }

    /// <summary>The focused element (<c>:focus</c>), or the null node.</summary>
    public Node Focus { get => _focus; init => _focus = value; }

    /// <summary>Whether focus came from the keyboard or the page's own script, which makes <c>:focus-visible</c> match the focused element.</summary>
    public bool FocusVisible { get => _focusVisible; init => _focusVisible = value; }

    /// <summary>The hovered element; it and its ancestors match <c>:hover</c>.</summary>
    public Node Hover { get => _hover; init => _hover = value; }

    /// <summary>The control a hovered <c>label</c> stands for (HTML 4.16.3: a label's labeled control matches <c>:hover</c> with it); it and its ancestors match <c>:hover</c> too.</summary>
    public Node HoverControl { get => _hoverControl; init => _hoverControl = value; }

    /// <summary>The element being activated; it and its ancestors match <c>:active</c>.</summary>
    public Node Active { get => _active; init => _active = value; }

    /// <summary>The control an activated <c>label</c> stands for; it and its ancestors match <c>:active</c> too.</summary>
    public Node ActiveControl { get => _activeControl; init => _activeControl = value; }

    /// <summary>The element the URL fragment names (<c>:target</c>); it and its ancestors match <c>:target-within</c>.</summary>
    public Node Target { get => _target; init => _target = value; }

    /// <summary>The scroll target whose scroll marker is the active one (<c>:target-current</c>, CSS Overflow 5 section 3.3.1); only that element matches.</summary>
    public Node TargetCurrent { get => _targetCurrent; init => _targetCurrent = value; }

    /// <summary>More elements that are the current scroll target of their group; each matches <c>:target-current</c> like <see cref="TargetCurrent"/>. Null for none.</summary>
    public IReadOnlyCollection<Node>? TargetCurrentNodes { get => _targetCurrentNodes; init => _targetCurrentNodes = value is null ? null : NodeSet.From(value); }

    /// <summary>Points the state at the live style state's own set of current-target indices, which it edits in place. Not touched by <see cref="Set"/> or <see cref="CopyFrom"/>.</summary>
    internal void SetCurrentIndices(HashSet<int>? live) => _targetCurrentLive = live;

    /// <summary>Whether the element is a member of the current-target sets (not the single <see cref="TargetCurrent"/> node).</summary>
    internal bool InTargetCurrentSets(int el) =>
        (_targetCurrentNodes is not null && _targetCurrentNodes.Contains(el)) || (_targetCurrentLive is not null && _targetCurrentLive.Contains(el));

    private HashSet<long>? _disabledButtons;

    /// <summary>Points the state at the set of disabled scroll buttons, as keys of <c>PseudoNames.Key</c> (a live state edits its own set in place).</summary>
    internal void SetDisabledScrollButtons(HashSet<long>? keys) => _disabledButtons = keys;

    /// <summary>Whether the host said this scroll button (the key of its element and kind) is disabled.</summary>
    internal bool IsScrollButtonDisabled(long key) => _disabledButtons is not null && _disabledButtons.Contains(key);

    /// <summary>Points at the live form state this instance reads. Only the live style state calls this.</summary>
    internal void SetForm(FormStateOverrides? form) => _form = form;

    /// <summary>Overwrites every field but the form state. Only the live style state, which owns its instance and is single-writer, calls this.</summary>
    internal void Set(Node focus, bool focusVisible, Node hover, Node hoverControl, Node active, Node activeControl, Node target, Node targetCurrent)
    {
        _targetCurrent = targetCurrent;
        _focus = focus;
        _focusVisible = focusVisible;
        _hover = hover;
        _hoverControl = hoverControl;
        _active = active;
        _activeControl = activeControl;
        _target = target;
    }

    internal void CopyFrom(InteractionState other) =>
        Set(other._focus, other._focusVisible, other._hover, other._hoverControl, other._active, other._activeControl, other._target, other._targetCurrent);
}

/// <summary>The custom element facts a live tree supplies to <c>:defined</c> and <c>:state()</c>.</summary>
internal interface ICustomElementProbe
{
    /// <summary>Whether <c>:defined</c> matches the element (HTML 4.13: built-in elements and elements with a definition or in the failed/uncustomized state).</summary>
    bool IsDefined(Node element);

    /// <summary>Whether the element's custom state set holds <paramref name="state"/>.</summary>
    bool HasCustomState(Node element, string state);
}

/// <summary>Per-call options for matching and querying.</summary>
public sealed class SelectorMatchOptions
{
    /// <summary>
    /// The element <c>:scope</c> matches. When null, queries and <c>Matches</c> use the node they were called on. A
    /// document root as scope makes <c>:scope</c> match the document element; a fragment root makes it match nothing.
    /// </summary>
    public Node Scope { get; init; }

    /// <summary>The interaction state, or null for none.</summary>
    public InteractionState? State { get; init; }

    /// <summary>What <c>:defined</c> and <c>:state()</c> ask a custom element registry; set by the live tree's queries.</summary>
    internal ICustomElementProbe? Custom;

    /// <summary>Marks and counts shared between matches against one document and state (the cascade matches every element, so <c>:has()</c> and <c>:nth-*(of S)</c> are computed in bulk).</summary>
    internal SelectorBulkCache? BulkCache { get; init; }

    /// <summary>What container queries read while the cascade runs: the caller's container sizes and the styles of an element's ancestors.</summary>
    internal Css.ContainerEnv? Containers { get; init; }

    /// <summary>What <c>env()</c> reads while the cascade runs; null means the defaults. Set by the owner of the styles.</summary>
    internal Css.EnvironmentValues? Environment { get; set; }

    /// <summary>Tables reused by successive matches of one single-threaded owner (the live style state), so a match allocates nothing for its memos.</summary>
    internal MatchScratch? Scratch { get; init; }

    /// <summary>
    /// Set by the cascade for a document with shadow trees: which scope each tree has, so that a rule of a shadow tree's sheet finds the trees
    /// that read it.
    /// </summary>
    internal Css.ScopeMap? TreeMap;

    /// <summary>A scope the live tree sets per call so that a query allocates no options object; wins over <see cref="Scope"/>.</summary>
    internal Node ScopeOverride;

    internal static SelectorMatchOptions ForScope(Node scope) => new() { Scope = scope };

    /// <summary>The state of the scrollbar box being styled; none outside such a match.</summary>
    internal Css.ScrollbarState Scrollbar { get; private init; }

    /// <summary>The limit on the work of the cascade these options are matched for; null when there is none. A live document renews it at each change.</summary>
    internal MatchBudget? Budget { get; set; }

    // The same options with another cache. The working storage is each thread's own already.
    internal SelectorMatchOptions WithCache(SelectorBulkCache cache) => new()
    {
        Scope = Scope,
        State = State,
        Custom = Custom,
        Containers = Containers,
        Environment = Environment,
        Scratch = Scratch,
        TreeMap = TreeMap,
        ScopeOverride = ScopeOverride,
        Scrollbar = Scrollbar,
        BulkCache = cache,
        Budget = Budget,
    };

    // Without the bulk cache: the answers it keeps do not say which box they were found for.
    internal SelectorMatchOptions ForScrollbar(Css.ScrollbarState scrollbar) => new()
    {
        Scope = Scope,
        State = State,
        Custom = Custom,
        Containers = Containers,
        Environment = Environment,
        Scratch = Scratch,
        TreeMap = TreeMap,
        ScopeOverride = ScopeOverride,
        Scrollbar = scrollbar,
        Budget = Budget,
    };
}

/// <summary>
/// The options to match with while this is held: the given ones, with their bulk cache locked, or, when another thread holds that cache,
/// a copy with a spare cache of this thread's own. A read therefore never waits for another one. What a cache holds only saves work, so
/// the matches are the same with either.
/// </summary>
internal readonly ref struct MatchLease
{
    private readonly SelectorBulkCache? _held;
    private readonly SelectorBulkCache? _primary;
    private readonly SelectorBulkCache.Spare? _spare;

    public MatchLease(SelectorMatchOptions? options)
    {
        Options = options;
        if (options?.BulkCache is not { } primary)
        {
            return;
        }

        if (Monitor.TryEnter(primary))
        {
            _held = primary;
            return;
        }

        _primary = primary;
        _spare = primary.TakeSpare(options);
        Options = _spare.Options;
    }

    public SelectorMatchOptions? Options { get; }

    public void Dispose()
    {
        if (_held is not null)
        {
            Monitor.Exit(_held);
        }
        else if (_spare is not null)
        {
            _primary!.ReturnSpare(_spare);
        }
    }
}

/// <summary>Persistent bulk state for repeated matching. Not thread-safe: callers lock around its use, or take a <see cref="MatchLease"/>.</summary>
internal sealed class SelectorBulkCache
{
    public Dictionary<ComplexSelector, ulong[]> HasMarks { get; } = [];

    // A page with a few :has() arguments is marked by walking; with more, the elements are listed by name once and each argument
    // tries only those it names. The lists live as long as the marks: what would make one stale makes the other.
    private const int WalksBeforeNames = 2;
    private int _keyedWalks;
    private Dictionary<int, TreeNames>? _names;

    public TreeNames? NamesOf(Document doc, Compound k, int tree)
    {
        if (doc.IsLive || !TreeNames.Keyed(k))
        {
            return null;
        }

        if (_names is not null && _names.TryGetValue(tree, out TreeNames? names))
        {
            return names;
        }

        if (_keyedWalks < WalksBeforeNames)
        {
            _keyedWalks++;
            return null;
        }

        return (_names ??= [])[tree] = new TreeNames(doc, tree);
    }

    /// <summary>
    /// When set, a <c>:has()</c> argument is answered by walking from the anchor until the walks have visited as many nodes as the
    /// document has; only then is the whole document marked for it. Null marks at once, which suits a cascade over every element.
    /// </summary>
    public Dictionary<ComplexSelector, int>? HasWalked { get; set; }

    /// <summary>What the walks for a <c>:has()</c> argument of several compounds have visited, while <see cref="HasWalked"/> is null.</summary>
    public Dictionary<ComplexSelector, int> Walked { get; } = [];

    public Dictionary<Simple, NthOfCache> Nth { get; } = [];

    public LogicalMemo Logical { get; } = new();

    /// <summary>The steps building each selector's marks took, for the budgets that use them.</summary>
    public Dictionary<ComplexSelector, long> HasSteps { get; } = [];

    internal sealed record Spare(SelectorMatchOptions Source, SelectorMatchOptions Options);

    // Caches for the threads that found this one locked: no more of them than processors are kept.
    private Spare?[]? _spares;

    public Spare TakeSpare(SelectorMatchOptions source)
    {
        Spare?[] spares = LazyInitializer.EnsureInitialized(ref _spares, static () => new Spare?[Environment.ProcessorCount])!;
        for (int i = 0; i < spares.Length; i++)
        {
            if (Volatile.Read(ref spares[i]) is not null && Interlocked.Exchange(ref spares[i], null) is { } spare && ReferenceEquals(spare.Source, source))
            {
                return spare;
            }
        }

        // Walking from the anchor first: a spare is asked about a part of the document, and marking all of it for every :has() argument would
        // repeat on each thread what the first cache does once.
        var cache = new SelectorBulkCache { HasWalked = [] };
        cache.Logical.Counting = Logical.Counting;
        return new Spare(source, source.WithCache(cache));
    }

    public void ReturnSpare(Spare spare)
    {
        Spare?[]? spares = Volatile.Read(ref _spares);
        for (int i = 0; spares is not null && i < spares.Length; i++)
        {
            if (Interlocked.CompareExchange(ref spares[i], spare, null) is null)
            {
                return;
            }
        }
    }

    /// <summary>Selectors whose cached <c>:has()</c> marks were cleared by <see cref="InvalidateInteraction"/> and are rebuilt, into the same array, the next time they are asked.</summary>
    public HashSet<ComplexSelector> StaleHasMarks { get; } = [];

    private const SelectorDependencies StateDeps =
        SelectorDependencies.Hover | SelectorDependencies.Active | SelectorDependencies.Focus | SelectorDependencies.FocusWithin | SelectorDependencies.Target | SelectorDependencies.ScriptFormState | SelectorDependencies.HostState;

    /// <summary>
    /// Drops what the cache learned under the old interaction state: the marks of <c>:has()</c> arguments and the <c>:nth-*(of S)</c> tables
    /// that read a state pseudo-class, and every <c>:is()</c>/<c>:not()</c> answer. Nothing is allocated; the mark arrays are cleared and
    /// reused. Everything that reads only the document stays.
    /// </summary>
    public void InvalidateInteraction()
    {
        foreach (KeyValuePair<ComplexSelector, ulong[]> kv in HasMarks)
        {
            if ((kv.Key.Deps & StateDeps) != 0)
            {
                Array.Clear(kv.Value);
                StaleHasMarks.Add(kv.Key);
            }
        }

        foreach (ComplexSelector selector in Walked.Keys)
        {
            if ((selector.Deps & StateDeps) != 0)
            {
                Walked[selector] = 0;
            }
        }

        foreach (KeyValuePair<Simple, NthOfCache> kv in Nth)
        {
            if ((kv.Key.Deps & StateDeps) != 0)
            {
                kv.Value.Reset();
            }
        }

        Logical.Clear();

        // The spares answered under the old state too. State changes are not made while another thread reads.
        _spares = null;
    }
}
