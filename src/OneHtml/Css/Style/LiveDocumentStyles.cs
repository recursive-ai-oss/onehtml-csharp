using System;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Mutation;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// A change of the interaction state for <see cref="LiveDocumentStyles.ApplyState"/>: which of hover, active, focus and
/// <c>:target</c> move, and to which element. A value type, so building and passing one allocates nothing. Parts that are not
/// named keep their current value; naming a part with the null node clears it.
/// </summary>
public readonly struct ElementStateChange
{
    private const byte HoverPart = 1;
    private const byte ActivePart = 2;
    private const byte FocusPart = 4;
    private const byte TargetPart = 8;
    private const byte TargetCurrentPart = 16;
    private const byte SetPart = 32;
    private const byte AddPart = 64;
    private const byte RemovePart = 128;

    private readonly byte _parts;
    private readonly Node _hover;
    private readonly Node _active;
    private readonly Node _focus;
    private readonly Node _target;
    private readonly Node _targetCurrent;
    private readonly IReadOnlyCollection<Node>? _set;
    private readonly Node _add;
    private readonly Node _remove;
    private readonly FocusSource _source;

    private ElementStateChange(byte parts, Node hover, Node active, Node focus, FocusSource source, Node target, Node targetCurrent, IReadOnlyCollection<Node>? set, Node add, Node remove)
    {
        _set = set;
        _add = add;
        _remove = remove;
        _targetCurrent = targetCurrent;
        _parts = parts;
        _hover = hover;
        _active = active;
        _focus = focus;
        _source = source;
        _target = target;
    }

    /// <summary>True when no part is named, so applying the change does nothing.</summary>
    public bool IsEmpty => _parts == 0;

    internal bool SetsHover => (_parts & HoverPart) != 0;

    internal bool SetsActive => (_parts & ActivePart) != 0;

    internal bool SetsFocus => (_parts & FocusPart) != 0;

    internal bool SetsTarget => (_parts & TargetPart) != 0;

    internal bool SetsTargetCurrentSet => (_parts & SetPart) != 0;

    internal bool AddsTargetCurrent => (_parts & AddPart) != 0;

    internal bool RemovesTargetCurrent => (_parts & RemovePart) != 0;

    internal IReadOnlyCollection<Node>? TargetCurrentSetNodes => _set;

    internal Node TargetCurrentAddNode => _add;

    internal Node TargetCurrentRemoveNode => _remove;

    internal bool SetsTargetCurrent => (_parts & TargetCurrentPart) != 0;

    internal Node TargetCurrentNode => _targetCurrent;

    internal Node HoverNode => _hover;

    internal Node ActiveNode => _active;

    internal Node FocusNode => _focus;

    internal Node TargetNode => _target;

    internal FocusSource Source => _source;

    /// <summary>A change that moves the hover to this element (it and its ancestors match <c>:hover</c>).</summary>
    /// <param name="element">The hovered element, or the null node for none.</param>
    public static ElementStateChange Hover(Node element) => default(ElementStateChange).WithHover(element);

    /// <summary>A change that moves the activation to this element (it and its ancestors match <c>:active</c>).</summary>
    /// <param name="element">The active element, or the null node for none.</param>
    public static ElementStateChange Active(Node element) => default(ElementStateChange).WithActive(element);

    /// <summary>A change that moves focus to this element.</summary>
    /// <param name="element">The focused element, or the null node to clear focus.</param>
    /// <param name="source">How it got focus; it decides <c>:focus-visible</c>. Ignored when clearing.</param>
    public static ElementStateChange Focus(Node element, FocusSource source = FocusSource.Keyboard) => default(ElementStateChange).WithFocus(element, source);

    /// <summary>A change that moves <c>:target</c> to this element.</summary>
    /// <param name="element">The target element, or the null node for none.</param>
    public static ElementStateChange Target(Node element) => default(ElementStateChange).WithTarget(element);

    /// <summary>This change, also moving the hover.</summary>
    /// <param name="element">The hovered element, or the null node for none.</param>
    public ElementStateChange WithHover(Node element) => new((byte)(_parts | HoverPart), element, _active, _focus, _source, _target, _targetCurrent, _set, _add, _remove);

    /// <summary>This change, also moving the activation.</summary>
    /// <param name="element">The active element, or the null node for none.</param>
    public ElementStateChange WithActive(Node element) => new((byte)(_parts | ActivePart), _hover, element, _focus, _source, _target, _targetCurrent, _set, _add, _remove);

    /// <summary>This change, also moving focus.</summary>
    /// <param name="element">The focused element, or the null node to clear focus.</param>
    /// <param name="source">How it got focus. Ignored when clearing.</param>
    public ElementStateChange WithFocus(Node element, FocusSource source = FocusSource.Keyboard) => new((byte)(_parts | FocusPart), _hover, _active, element, source, _target, _targetCurrent, _set, _add, _remove);

    /// <summary>This change, also moving <c>:target</c>.</summary>
    /// <param name="element">The target element, or the null node for none.</param>
    public ElementStateChange WithTarget(Node element) => new((byte)(_parts | TargetPart), _hover, _active, _focus, _source, element, _targetCurrent, _set, _add, _remove);

    /// <summary>A change that moves <c>:target-current</c> to this element (CSS Overflow 5 section 3.3.1): the scroll target whose scroll marker is active.</summary>
    /// <param name="element">The current scroll target, or the null node for none.</param>
    public static ElementStateChange TargetCurrent(Node element) => default(ElementStateChange).WithTargetCurrent(element);

    /// <summary>This change, also moving <c>:target-current</c>.</summary>
    /// <param name="element">The current scroll target, or the null node for none.</param>
    public ElementStateChange WithTargetCurrent(Node element) => new((byte)(_parts | TargetCurrentPart), _hover, _active, _focus, _source, _target, element, _set, _add, _remove);

    /// <summary>
    /// A change that makes exactly these elements the current scroll targets, one per scroll marker group (<c>:target-current</c>; <see cref="StyleContext.TargetCurrentSet"/>).
    /// It replaces the set, and leaves the single <see cref="Target(Node)"/>-style node of <see cref="TargetCurrent(Node)"/> alone. Applied before <c>TargetCurrentRemove</c> and <c>TargetCurrentAdd</c> of the same change.
    /// </summary>
    /// <param name="elements">The elements; null or empty clears the set. Duplicates and null nodes are ignored.</param>
    public static ElementStateChange TargetCurrentSet(IReadOnlyCollection<Node>? elements) => default(ElementStateChange).WithTargetCurrentSet(elements);

    /// <summary>A change that adds one element to the current scroll targets (its group's marker became current), keeping the others.</summary>
    /// <param name="element">The element; the null node adds nothing.</param>
    public static ElementStateChange TargetCurrentAdd(Node element) => default(ElementStateChange).WithTargetCurrentAdd(element);

    /// <summary>A change that removes one element from the current scroll targets, keeping the others.</summary>
    /// <param name="element">The element; one that is not in the set, or the null node, removes nothing.</param>
    public static ElementStateChange TargetCurrentRemove(Node element) => default(ElementStateChange).WithTargetCurrentRemove(element);

    /// <summary>This change, also replacing the set of current scroll targets (see <see cref="TargetCurrentSet(IReadOnlyCollection{Node})"/>).</summary>
    /// <param name="elements">The elements; null or empty clears the set.</param>
    public ElementStateChange WithTargetCurrentSet(IReadOnlyCollection<Node>? elements) => new((byte)(_parts | SetPart), _hover, _active, _focus, _source, _target, _targetCurrent, elements ?? [], _add, _remove);

    /// <summary>This change, also adding one element to the current scroll targets. A change holds one added and one removed element; a later call replaces the earlier one.</summary>
    /// <param name="element">The element; the null node adds nothing.</param>
    public ElementStateChange WithTargetCurrentAdd(Node element) => new((byte)(_parts | AddPart), _hover, _active, _focus, _source, _target, _targetCurrent, _set, element, _remove);

    /// <summary>This change, also removing one element from the current scroll targets.</summary>
    /// <param name="element">The element; one that is not in the set removes nothing.</param>
    public ElementStateChange WithTargetCurrentRemove(Node element) => new((byte)(_parts | RemovePart), _hover, _active, _focus, _source, _target, _targetCurrent, _set, _add, element);
}

/// <summary>
/// The computed styles of a document under an interaction state that moves in place, for a caller that changes hover, active,
/// focus or <c>:target</c> many times a second. It is made from a <see cref="DocumentStyles"/> with <see cref="Create"/>, owns its
/// buffers, and never touches that object or any view made from it: those stay immutable snapshots. <see cref="ApplyState"/>
/// restyles only what the change can reach and allocates nothing in steady state; <see cref="ChangedElementIndices"/> lists the
/// elements whose style object changed; <see cref="GetStyle(int)"/> and <see cref="GetValue"/> read styles by element index
/// without building anything.
/// </summary>
/// <remarks>
/// <para>
/// Single writer: call <see cref="ApplyState"/> from one thread at a time, and do not read while it runs. Between calls any number
/// of threads may read. <see cref="ComputedStyle"/> objects it returns are shared, immutable and stay valid after later changes.
/// </para>
/// <para>
/// "Steady state" means after a warm-up in which each element and state was reached once: the first time an element meets a
/// state combination its style may be built (and cached in the shared style table), and a rule that uses <c>:has()</c> with a state
/// pseudo-class rebuilds its page-wide marks into the same array on the first match after each change. Reads of typed values
/// allocate once per style when first asked, then never. A cascade that rolls back (<c>revert</c>, <c>revert-layer</c>) allocates.
/// </para>
/// <para>
/// Media features and the viewport are fixed at creation, because they select which rules exist; to change them, make a new
/// <see cref="DocumentStyles"/> with <see cref="DocumentStyles.WithContext"/> and call <see cref="Create"/> again.
/// </para>
/// </remarks>
public sealed class LiveDocumentStyles
{
    private readonly DocumentStyles _snapshot;
    private readonly Document _doc;
    private readonly Arena _a;
    private readonly StyleEngine _engine;

    internal StyleEngine Engine => _engine;
    private readonly NodeSlots<ComputedStyle?> _styles;
    private readonly NodeSlots<int> _depth;
    private readonly NodeSlots<RuleSel[]?> _staticMatches;
    private readonly InteractionState _state = new();
    private readonly InteractionState _prevState = new();
    private readonly FormStateOverrides _formCur;
    private readonly FormStateOverrides _formPrev;
    private readonly List<int> _formTouchedIndex = [];
    private readonly List<FormStateKind> _formTouchedKind = [];
    private readonly List<int> _formRoots = [];
    private readonly SelectorMatchOptions _cur;
    private EnvironmentValues _env;
    private readonly SelectorMatchOptions _prev;
    private readonly SelectorBulkCache? _bulk;
    // Generated-box styles, kept for as long as what they were computed from is unchanged (see GetPseudoStyle). Never cleared; an entry is
    // overwritten in place, so a change and the reads after it allocate nothing once every box has been built.
    // Reading a box that is already built takes no lock, so a renderer's threads do not wait for one another. Writers hold the gate.
    private readonly ConcurrentDictionary<long, PseudoSlot> _pseudo = new();
    private readonly ConcurrentDictionary<(long, ScrollbarState), PseudoSlot> _scrollbars = new();
    private readonly object _pseudoGate = new();
    private readonly ConcurrentDictionary<string, int> _highlightNames = new(StringComparer.Ordinal);
    private int _stateVersion = 1;

    [ThreadStatic]
    private static List<int>? t_chain;

    private readonly record struct PseudoValue(ComputedStyle? Style, ComputedStyle? Origin, ComputedStyle? HighlightParent, int Version, int ButtonStamp, bool Contextual);

    // One entry, overwritten in place so that a rebuild allocates nothing. The sequence number is odd while a write is under way, and
    // differs afterwards, so a reader without the gate never takes half of one value and half of another.
    private sealed class PseudoSlot(in PseudoValue value)
    {
        private PseudoValue _value = value;
        private int _sequence;

        /// <summary>Replaces the value. Callers hold the gate.</summary>
        public void Write(in PseudoValue value)
        {
            Interlocked.Increment(ref _sequence);
            _value = value;
            Volatile.Write(ref _sequence, _sequence + 1);
        }

        public bool TryRead(out PseudoValue value)
        {
            int before = Volatile.Read(ref _sequence);
            value = _value;
            Volatile.ReadBarrier();
            return (before & 1) == 0 && Volatile.Read(ref _sequence) == before;
        }
    }

    private static void Put<TKey>(ConcurrentDictionary<TKey, PseudoSlot> into, TKey key, in PseudoValue value)
        where TKey : notnull
    {
        if (into.TryGetValue(key, out PseudoSlot? slot))
        {
            slot.Write(value);
        }
        else
        {
            into[key] = new PseudoSlot(value);
        }
    }

    // The scroll buttons the host says are disabled (keys of PseudoNames.Key), and, per button whose state ever changed, the number of the change. A cached
    // button style is current only while its number is the one it was built under, so a change rebuilds exactly the buttons it moved.
    private readonly HashSet<long> _disabledButtons = [];
    private readonly Dictionary<long, int> _buttonStamps = [];
    private int _buttonGeneration;

    // Per-change scratch, reused so a change allocates nothing.
    private readonly NodeSlots<int> _fullStamp;
    private readonly NodeSlots<int> _withinStamp;
    private readonly NodeSlots<int> _affectedStamp;
    private readonly NodeSlots<int> _queuedStamp;

    // Under container rules: the elements below which a container query can answer differently, by the style replaced there or above.
    private NodeSlots<int>? _queriesStamp;
    // With shadow roots the two walks of TestBelow meet most elements twice; each is matched once per anchor.
    private readonly NodeSlots<int> _testedStamp;
    private int _reach;
    private int _epoch;
    private int[] _affected = new int[64];
    private int _affectedCount;
    private int[] _changed = new int[64];
    private int _changedCount;
    private readonly PriorityQueue<int, int> _queue = new();
    private readonly List<FocusAnchor> _anchorsChanged = [];
    private readonly List<FocusAnchor> _anchorsPicked = [];
    private readonly List<RuleSel> _candidates = [];
    private readonly List<RuleSel> _oldMatches = [];
    private readonly List<RuleSel> _newMatches = [];
    private readonly Stack<(int Parent, int Level)> _levels = new();

    private Node _hover;
    private Node _active;
    private Node _focus;
    private Node _target;
    private Node _targetCurrent;
    private readonly HashSet<int> _currentSet = [];
    private readonly HashSet<int> _prevSet = [];
    private FocusSource _focusSource;

    // A document with shadow roots: parents, children and reach follow the flat tree (CSS Scoping 1 §2.2).
    private readonly bool _flat;

    // What ToSnapshot needs so as to cost what changed: the snapshot it made last and what was current then, the elements whose style object was
    // replaced since (and ever since creation, for ChangedElements), one bit per node.
    private readonly object _snapshotGate = new();
    private DocumentStyles? _last;
    private int _lastVersion;
    private int _lastButtons;
    private readonly ulong[] _replacedSinceLast;
    private readonly ulong[] _replacedEver;
    private FormStateOverrides? _formSnapshot;

    private int FlatDepthOf(int i)
    {
        int d = 0;
        for (int p = _flat ? _doc.Shadow.FlatParent(_a, i) : _a.Parent[i]; p >= 0 && d < 1 << 20; p = _flat ? _doc.Shadow.FlatParent(_a, p) : _a.Parent[p])
        {
            d++;
        }

        return d;
    }

    private LiveDocumentStyles(DocumentStyles snapshot, LiveDocumentStyles? previous = null)
    {
        _snapshot = snapshot;
        _doc = snapshot.Document;
        _a = _doc.Arena;
        _flat = _doc.Shadow.HasRoots;
        _engine = snapshot.Engine;
        StyleContext c = snapshot.Context;
        _hover = c.Hover;
        _active = c.Active;
        _focus = c.Focus;
        _target = c.Target;
        _targetCurrent = c.TargetCurrent;
        foreach (Node member in c.TargetCurrentSet)
        {
            _currentSet.Add(member.Index);
        }

        _prevSet.UnionWith(_currentSet);
        _focusSource = c.Focus.IsNull ? FocusSource.Keyboard : c.FocusSource;
        _env = c.Environment;
        SetState(_state, _focus, _focusSource, _hover, _active, _target, _targetCurrent);
        _prevState.CopyFrom(_state);
        _formCur = FormStateOverrides.CreateLive(_doc);
        _formPrev = FormStateOverrides.CreateLive(_doc);
        _formCur.CopyFrom(c.FormState);
        _formPrev.CopyFrom(c.FormState);
        _state.SetForm(_formCur);
        _state.SetCurrentIndices(_currentSet);
        _prevState.SetCurrentIndices(_prevSet);
        _prevState.SetForm(_formPrev);
        foreach ((Node button, PseudoElementKind buttonKind) in c.DisabledScrollButtons)
        {
            _disabledButtons.Add(PseudoNames.Key(button.Index, buttonKind));
        }

        _state.SetDisabledScrollButtons(_disabledButtons);
        _prevState.SetDisabledScrollButtons(_disabledButtons);
        _bulk = _engine.UsesBulkCaches ? new SelectorBulkCache() : null;
        var scratch = new MatchScratch();
        // Container queries read the sizes the starting context carried and the styles kept here (ancestors are always restyled before descendants).
        ContainerEnv? containers = _engine.Db.HasContainerRules || !c.ContainerSizes.IsEmpty ? new ContainerEnv(_doc, c.ContainerSizes, i => _styles![i]) : null;
        ScopeMap? map = _engine.FrameOf(_doc) is { } frame ? new ScopeMap(frame, _engine.Db) : null;
        _cur = new SelectorMatchOptions { Scope = _doc.DocumentElement, State = _state, BulkCache = _bulk, Scratch = scratch, Containers = containers, Environment = _env, TreeMap = map };
        _prev = new SelectorMatchOptions { Scope = _doc.DocumentElement, State = _prevState, Scratch = scratch, Containers = containers, Environment = _env, TreeMap = map };

        int n = _doc.NodeCount;
        _styles = new NodeSlots<ComputedStyle?>(n);
        if (_bulk is not null && snapshot.Budget is not null)
        {
            _bulk.Logical.Counting = true;
        }

        _replacedSinceLast = new ulong[(n + 63) >> 6];
        _replacedEver = new ulong[(n + 63) >> 6];
        _depth = new NodeSlots<int>(n);
        _staticMatches = new NodeSlots<RuleSel[]?>(n);
        _fullStamp = new NodeSlots<int>(n);
        _withinStamp = new NodeSlots<int>(n);
        _affectedStamp = new NodeSlots<int>(n);
        _queuedStamp = new NodeSlots<int>(n);
        _testedStamp = new NodeSlots<int>(_flat ? n : 0);

        // Piece by piece, so that the pieces which hold what those of the styles before hold are theirs.
        var styles = new ComputedStyle?[NodeSlots<ComputedStyle?>.PieceSize];
        var depths = new int[NodeSlots<int>.PieceSize];
        for (int piece = 0; piece < _styles.PieceCount; piece++)
        {
            Array.Clear(styles);
            Array.Clear(depths);
            int first = piece * styles.Length;
            for (int i = first; i < n && i < first + styles.Length; i++)
            {
                if (_a.Kind[i] != (byte)NodeKind.Element)
                {
                    continue;
                }

                int p = _flat ? _doc.Shadow.FlatParent(_a, i) : _a.Parent[i];
                depths[i - first] = _flat ? FlatDepthOf(i) : (p >= 0 && _a.Kind[p] == (byte)NodeKind.Element ? (p >= first ? depths[p - first] : _depth[p]) + 1 : 0);
                styles[i - first] = snapshot.StyleOf(i);
            }

            _styles.Fill(piece, styles, previous?._styles, mayShare: true);
            _depth.Fill(piece, depths, previous?._depth, mayShare: true);
        }

        // Reading the snapshot is reading the styles it was built with: the count goes on until the first change.
        _cur.Budget = snapshot.Budget;

        // Boxes the snapshot already knows that no state can change.
        foreach ((long key, ComputedStyle style) in snapshot.CarriedPseudoStyles.Present)
        {
            Put(_pseudo, key, new PseudoValue(style, _styles[(int)(key >> 6)], null, _stateVersion, 0, false));
        }

        foreach (long key in snapshot.CarriedPseudoStyles.Absent)
        {
            SetAbsentBit(key, _styles[(int)(key >> 6)]!);
        }

        foreach (long key in snapshot.CarriedPseudoStyles.Boxless)
        {
            _boxless.MarkBoxless(key);
        }
    }

    // The boxes of the live styles of the snapshot before that no state can change, for the elements the restyle leaves alone.
    private void CarryPseudoStyles(LiveDocumentStyles previous, RestyleResult restyle, int[] oldToNew)
    {
        if (restyle.FullRecompute || !ReferenceEquals(previous._engine, _engine))
        {
            return;
        }

        var distrust = new HashSet<int>(restyle.RestyledElements);
        distrust.UnionWith(restyle.PseudoElementsMayDiffer ?? []);

        // The new index of an element whose entries can move over: it is not listed and its own style is the object it was.
        int Target(long key)
        {
            int old = (int)(key >> 6);
            int now = old < oldToNew.Length ? oldToNew[old] : -1;
            return now >= 0 && !distrust.Contains(now) && ReferenceEquals(_styles[now], previous._styles[old]) && !PseudoNames.InShadowScope(_doc, now) ? now : -1;
        }

        foreach (long key in previous._boxless.Boxless)
        {
            int now = Target(key);
            if (now >= 0)
            {
                _boxless.MarkBoxless(PseudoNames.Key(now, (PseudoElementKind)(key & 63)));
            }
        }

        lock (previous._pseudoGate)
        {
            foreach ((long key, PseudoSlot held) in previous._pseudo)
            {
                // Never torn: writers hold the gate.
                held.TryRead(out PseudoValue slot);
                var kind = (PseudoElementKind)(key & 63);
                if (slot.Contextual || slot.HighlightParent is not null || slot.ButtonStamp != 0 || !PseudoNames.CarriesOver(kind))
                {
                    continue;
                }

                int now = Target(key);
                if (now >= 0 && ReferenceEquals(slot.Origin, _styles[now]))
                {
                    Put(_pseudo, PseudoNames.Key(now, kind), slot with { Version = _stateVersion });
                }
            }

            for (int k = 0; k < previous._absentBits.Length; k++)
            {
                long[]? words = previous._absentBits[k];
                if (words is null || !PseudoNames.CarriesOver((PseudoElementKind)k))
                {
                    continue;
                }

                for (int w = 0; w < words.Length; w++)
                {
                    for (ulong bits = (ulong)words[w]; bits != 0; bits &= bits - 1)
                    {
                        long key = PseudoNames.Key((w << 6) + BitOperations.TrailingZeroCount(bits), (PseudoElementKind)k);
                        int now = Target(key);
                        if (now >= 0 && previous.AbsentBitSet(key, previous._styles[(int)(key >> 6)]!))
                        {
                            SetAbsentBit(PseudoNames.Key(now, (PseudoElementKind)k), _styles[now]!);
                        }
                    }
                }
            }
        }
    }

    /// <summary>
    /// Makes live styles from a <see cref="DocumentStyles"/>, starting in its context (its media features are fixed from here on, its
    /// hover, active, focus and target are the starting state). Computes the style of every element, so it costs about
    /// <see cref="DocumentStyles.ComputeAll"/>; the argument is not changed and keeps working as before.
    /// </summary>
    /// <param name="styles">The styles to start from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="styles"/> is null.</exception>
    public static LiveDocumentStyles Create(DocumentStyles styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        return new LiveDocumentStyles(styles);
    }

    // The result of rebasing this view onto the snapshot it is already of.
    private RebaseResult? _unchanged;

    /// <summary>
    /// The live styles for the snapshot a commit of a <see cref="MutableDocument"/> produced, from the live styles of the snapshot before it and the
    /// restyle of that commit. The result equals <see cref="Create"/> on the restyled styles with the previous interaction state (focus, hover, active,
    /// target and form state) applied through the node map; state that pointed at a node the new snapshot does not have is dropped and reported in
    /// <see cref="RebaseResult.ClearedContexts"/>. Styles the restyle did not replace are carried over as objects, so the cost is the restyled
    /// elements plus a pass over the arrays, not a cascade per element. <paramref name="previous"/> is not changed. When
    /// <paramref name="from"/> and <paramref name="to"/> are the same snapshot and <paramref name="restyle"/> is the restyle of no changes of what
    /// <paramref name="previous"/>.<see cref="ToSnapshot"/> last returned, <see cref="RebaseResult.Styles"/> is <paramref name="previous"/> itself.
    /// </summary>
    /// <param name="previous">The live styles of <paramref name="from"/>.</param>
    /// <param name="restyle">The restyle of the commit (<c>previous.ToSnapshot().Restyle(commit)</c>, or a restyle of any styles of <paramref name="from"/>).</param>
    /// <param name="from">The snapshot <paramref name="previous"/> was made for.</param>
    /// <param name="to">The snapshot the restyle is of.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">The styles and snapshots do not belong together.</exception>
    public static RebaseResult Rebase(LiveDocumentStyles previous, RestyleResult restyle, WorkingSnapshot from, WorkingSnapshot to, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(restyle);
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (!ReferenceEquals(previous._doc, from.Document))
        {
            throw new ArgumentException("The live styles are not of the first snapshot.", nameof(previous));
        }

        if (!ReferenceEquals(restyle.Styles.Document, to.Document) || !ReferenceEquals(from.Source, to.Source))
        {
            throw new ArgumentException("The restyle is not of the second snapshot.", nameof(restyle));
        }

        // Nothing changed and the restyle is of what previous last gave out: previous is already what would be built here.
        if (restyle.IsUnchanged && ReferenceEquals(from, to) && ReferenceEquals(restyle.Styles, previous._last) && restyle.ClearedContexts == InteractionContexts.None)
        {
            return previous._unchanged ??= new RebaseResult(previous, InteractionContexts.None);
        }

        return RebaseOnto(previous, restyle, from, to, cancellationToken);
    }

    // Apart from Rebase so that the way out above does not pay for the closure in here.
    private static RebaseResult RebaseOnto(LiveDocumentStyles previous, RestyleResult restyle, WorkingSnapshot from, WorkingSnapshot to, CancellationToken cancellationToken)
    {
        StyleContext old = previous.GetContext();
        int[] oldToNew = from.MapToShared(to);
        Node Map(Node n) => n.IsNull ? default : to.ToNode(from.ToMutable(n));
        Node focus = Map(old.Focus);
        Node hover = Map(old.Hover);
        Node active = Map(old.Active);
        Node target = Map(old.Target);
        Node targetCurrent = Map(old.TargetCurrent);
        var currentSet = new List<Node>();
        foreach (Node n in old.TargetCurrentSet)
        {
            Node m = Map(n);
            if (!m.IsNull)
            {
                currentSet.Add(m);
            }
        }

        InteractionContexts cleared = restyle.ClearedContexts;
        if (!old.Focus.IsNull && focus.IsNull)
        {
            cleared |= InteractionContexts.Focus;
        }

        if (!old.Hover.IsNull && hover.IsNull)
        {
            cleared |= InteractionContexts.Hover;
        }

        if (!old.Active.IsNull && active.IsNull)
        {
            cleared |= InteractionContexts.Active;
        }

        if (!old.Target.IsNull && target.IsNull)
        {
            cleared |= InteractionContexts.Target;
        }

        if ((!old.TargetCurrent.IsNull && targetCurrent.IsNull) || currentSet.Count < old.TargetCurrentSet.Count)
        {
            cleared |= InteractionContexts.TargetCurrent;
        }

        StyleContext have = restyle.Styles.Context;
        ScrollButtonSet buttons = ScrollButtonSet.From(old.DisabledScrollButtons.Select(p => (Map(p.Element), p.Kind)));
        FormStateOverrides form = old.FormState.Rebind(to.Document, oldToNew);
        if (restyle.EndedStates is { } ended)
        {
            form = DocumentStyles.EndStates(form, to.Document, ended);
        }
        DocumentStyles styles = restyle.Styles;
        if (!have.Focus.Equals(focus) || !have.Hover.Equals(hover) || !have.Active.Equals(active) || !have.Target.Equals(target) || !have.TargetCurrent.Equals(targetCurrent) || !have.TargetCurrentSet.Equals(NodeSet.From(currentSet)) || !have.DisabledScrollButtons.Equals(buttons) || have.FocusSource != old.FocusSource || !have.FormState.Equals(form) || !have.Environment.Equals(old.Environment))
        {
            styles = styles.WithContext(have with { Environment = old.Environment, Focus = focus, FocusSource = focus.IsNull ? have.FocusSource : old.FocusSource, Hover = hover, Active = active, Target = target, TargetCurrent = targetCurrent, TargetCurrentSet = NodeSet.From(currentSet), DisabledScrollButtons = buttons, FormState = form }, cancellationToken);
        }

        var live = new LiveDocumentStyles(styles, previous);
        live.CarryPseudoStyles(previous, restyle, oldToNew);
        return new RebaseResult(live, cleared);
    }

    /// <summary>The document.</summary>
    public Document Document => _doc;

    /// <summary>
    /// True once the styles this view started from, or a change since, would have passed <see cref="StyleSourceOptions.MaxMatchSteps"/>.
    /// Each change otherwise starts a count of its own. From then on the count is not renewed: what was computed with its rules keeps
    /// them, and nothing else gets author and user rules.
    /// </summary>
    public bool MatchLimitExceeded => _cur.Budget is { Exceeded: true } || _snapshot.MatchLimitExceeded;

    // Each change of state is a computation of its own, unless the limit was already passed.
    private void RenewBudget()
    {
        if (_cur.Budget is { Exceeded: false } budget)
        {
            _cur.Budget = new MatchBudget(budget.Max, budget.Throws);
        }
    }

    /// <summary>
    /// The <c>@keyframes</c> rule that wins for <paramref name="name"/> (case-sensitive; a string and an identifier name the same rule), or null. See <see cref="KeyframesRule"/>
    /// for what wins. Rules inside a <c>@media</c> or <c>@supports</c> that does not apply under the context do not exist.
    /// </summary>
    /// <param name="name">The animation name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public KeyframesRule? GetKeyframesRule(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _engine.Db.KeyframeWinners.TryGetValue(name, out KeyframesRule? r) ? r : null;
    }

    /// <summary>The winning <c>@keyframes</c> rule of every name, by name ascending (ordinal).</summary>
    public IReadOnlyList<KeyframesRule> KeyframesRules => _engine.Db.SortedKeyframes();

    /// <summary>The effective <c>@counter-style</c> rules of the tree that holds <paramref name="scope"/>, in cascade order; see <see cref="DocumentStyles.GetCounterStyleRules"/>.</summary>
    /// <param name="scope">Any node of the tree; the null node means the document tree.</param>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    public IReadOnlyList<CounterStyleRule> GetCounterStyleRules(Node scope = default) => _engine.Db.CounterStylesIn(CounterScope(scope));

    /// <summary>The rule a counter-style name written in the tree that holds <paramref name="scope"/> refers to, or null; see <see cref="DocumentStyles.FindCounterStyleRule"/>.</summary>
    /// <param name="name">The counter-style name.</param>
    /// <param name="scope">Any node of the tree; the null node means the document tree.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    public CounterStyleRule? FindCounterStyleRule(string name, Node scope = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _engine.Db.FindCounterStyle(CounterScope(scope), name);
    }

    internal int CounterScope(Node scope)
    {
        if (scope.IsNull)
        {
            return -1;
        }

        if (!ReferenceEquals(scope.Document, _doc))
        {
            throw new ArgumentException("The node is not of this document.", nameof(scope));
        }

        int root = Node.RootIndex(_a, scope.Index);
        return _a.Kind[root] != (byte)NodeKind.ShadowRoot ? -1 : _engine.FrameOf(_doc) is { } frame ? frame.KeyOf(root) : root;
    }

    /// <summary>
    /// The keyframes of the animation called <paramref name="name"/> on the element whose style is <paramref name="style"/>: the winning rule's blocks with
    /// <c>var()</c> substituted from the style's custom properties, flow-relative properties mapped to physical ones, blocks with the same offset merged and
    /// ordered as Chrome's <c>getKeyframes()</c> reports them, and the element's own values added at 0% and 100% for properties a keyframe leaves out. No
    /// clock and no interpolation: the caller does that. Animation-tainted custom properties are not modelled: <c>var()</c> reads the element's computed custom
    /// properties as they are, without the effect of animations on them. Cost: one pass over the rule per call; use <see cref="GetAnimationKeyframes"/> to read
    /// an element's animations repeatedly.
    /// </summary>
    /// <param name="style">The element's computed style (or a pseudo-element's).</param>
    /// <param name="name">The animation name.</param>
    /// <param name="animationIndex">The animation's position in the element's <c>animation-name</c> list, which picks its items of the coordinated <c>animation-timing-function</c> and <c>animation-composition</c> lists (the lists repeat). Default 0.</param>
    /// <returns>The keyframes, or null when no rule has the name.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="animationIndex"/> is negative.</exception>
    public ResolvedKeyframes? ResolveKeyframes(ComputedStyle style, string name, int animationIndex = 0)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfNegative(animationIndex);
        return KeyframeResolver.Resolve(_engine.Db, style, name, animationIndex);
    }

    /// <summary>
    /// The resolved keyframes (see <see cref="ResolveKeyframes"/>) of each animation in the style's <c>animation-name</c> list, in list order: null for <c>none</c> and for a
    /// name with no <c>@keyframes</c> rule. Computed once per computed style and kept, so reading the same style again allocates nothing; elements that share a style object share the result.
    /// </summary>
    /// <param name="style">The element's computed style.</param>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is null.</exception>
    public IReadOnlyList<ResolvedKeyframes?> GetAnimationKeyframes(ComputedStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return _engine.Db.KeyframesOf(style);
    }

    /// <summary>The hovered element (it and its ancestors match <c>:hover</c>), or the null node.</summary>
    public Node Hover => _hover;

    /// <summary>The element being activated, or the null node.</summary>
    public Node Active => _active;

    /// <summary>The focused element, or the null node.</summary>
    public Node Focus => _focus;

    /// <summary>How <see cref="Focus"/> was given; <see cref="FocusSource.Keyboard"/> when nothing is focused.</summary>
    public FocusSource FocusSource => _focusSource;

    /// <summary>The element <c>:target</c> names, or the null node.</summary>
    public Node Target => _target;

    /// <summary>The scroll target whose scroll marker is the current one (<c>:target-current</c>), or the null node.</summary>
    public Node TargetCurrent => _targetCurrent;

    /// <summary>The elements that are the current scroll target of their group (see <see cref="StyleContext.TargetCurrentSet"/>), in document order. Builds a new collection.</summary>
    public IReadOnlyCollection<Node> TargetCurrentSet
    {
        get
        {
            var nodes = new List<Node>(_currentSet.Count);
            foreach (int i in _currentSet)
            {
                nodes.Add(new Node(_doc, i));
            }

            return NodeSet.From(nodes);
        }
    }

    /// <summary>The scroll buttons the host has said are disabled (see <see cref="StyleContext.DisabledScrollButtons"/>), sorted by element index then kind. Builds a new collection.</summary>
    public IReadOnlyCollection<(Node Element, PseudoElementKind Kind)> DisabledScrollButtons
    {
        get
        {
            var pairs = new List<(Node Element, PseudoElementKind Kind)>(_disabledButtons.Count);
            foreach (long key in _disabledButtons)
            {
                pairs.Add((new Node(_doc, (int)(key >> 6)), (PseudoElementKind)(key & 63)));
            }

            return ScrollButtonSet.From(pairs);
        }
    }

    /// <summary>
    /// Replaces the set of disabled scroll buttons (CSS Overflow 5 section 3.4; <see cref="StyleContext.DisabledScrollButtons"/>): a button in the set matches
    /// <c>:disabled</c> after <c>::scroll-button()</c>, every other one matches <c>:enabled</c>. Only the buttons whose state changes are rebuilt on their next
    /// <see cref="GetPseudoStyle(Node, PseudoElementKind)"/>; no element is restyled, so <see cref="ChangedElementIndices"/> is not touched. Nothing is applied when an argument is invalid.
    /// </summary>
    /// <param name="buttons">The (element, kind) pairs that are disabled; null or empty enables every button. Null nodes and duplicates are ignored.</param>
    /// <exception cref="ArgumentException">A node is not an element of the document, or a kind is not a scroll button kind.</exception>
    public void SetDisabledScrollButtons(IEnumerable<(Node Element, PseudoElementKind Kind)>? buttons)
    {
        ScrollButtonSet set = ScrollButtonSet.From(buttons);
        foreach ((Node element, _) in set)
        {
            CheckButtonElement(element);
        }

        HashSet<long> next = set.Keys;
        foreach (long key in _disabledButtons)
        {
            if (!next.Contains(key))
            {
                _buttonStamps[key] = ++_buttonGeneration;
            }
        }

        foreach (long key in next)
        {
            if (!_disabledButtons.Contains(key))
            {
                _buttonStamps[key] = ++_buttonGeneration;
            }
        }

        _disabledButtons.Clear();
        _disabledButtons.UnionWith(next);
    }

    /// <summary>Marks one scroll button disabled or enabled (see <see cref="SetDisabledScrollButtons"/>); the other buttons keep their state and their cached styles.</summary>
    /// <param name="element">The scroll container.</param>
    /// <param name="kind"><c>PseudoElementKind.ScrollButtonUp</c> to <c>ScrollButtonNext</c>.</param>
    /// <param name="disabled">True for <c>:disabled</c>, false for <c>:enabled</c>.</param>
    /// <exception cref="ArgumentException">The node is not an element of the document, or the kind is not a scroll button kind.</exception>
    public void SetScrollButtonDisabled(Node element, PseudoElementKind kind, bool disabled)
    {
        CheckButtonElement(element);
        if (!PseudoNames.IsScrollButton(kind))
        {
            throw new ArgumentException("The kind is not a scroll button.", nameof(kind));
        }

        long key = PseudoNames.Key(element.Index, kind);
        if (disabled ? _disabledButtons.Add(key) : _disabledButtons.Remove(key))
        {
            _buttonStamps[key] = ++_buttonGeneration;
        }
    }

    private void CheckButtonElement(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, _doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of the document.", nameof(element));
        }
    }

    /// <summary>True when a rule that styles <c>::before</c>, <c>::after</c> or <c>::marker</c> reads an interaction state, so <see cref="ChangedElementIndices"/> does not list every generated box that changed; read those through <see cref="GetPseudoStyle(Node, PseudoElementKind)"/>.</summary>
    public bool HasInteractivePseudoElementRules => _engine.Db.PseudoElementDynamic;

    /// <summary>The current context: the starting media features with the current interaction state. Builds a new object, so it is not for the per-change path.</summary>
    public StyleContext GetContext() =>
        _snapshot.Context with { Environment = _env, Focus = _focus, FocusSource = _focusSource, Hover = _hover, Active = _active, Target = _target, TargetCurrent = _targetCurrent, TargetCurrentSet = TargetCurrentSet, DisabledScrollButtons = DisabledScrollButtons, FormState = _formSnapshot ??= _formCur.ToImmutable() };

    /// <summary>
    /// An immutable <see cref="DocumentStyles"/> equal to the current state, with the values <see cref="DocumentStyles.WithContext"/> gives
    /// from the starting styles under <see cref="GetContext"/>, and <see cref="DocumentStyles.ChangedElements"/> listing the elements that differ
    /// from the starting styles. Later changes do not reach it. No element is matched against any rule: the styles are those held here, so the
    /// cost follows what changed since the last call, and while nothing has changed the same object is returned.
    /// </summary>
    public DocumentStyles ToSnapshot()
    {
        // A read of this object, which any number of threads may do between changes.
        lock (_snapshotGate)
        {
            if (_last is null || _lastVersion != _stateVersion || _lastButtons != _buttonGeneration)
            {
                _last = (_last ?? _snapshot).WithStyles(GetContext(), _styles, _replacedSinceLast, _replacedEver, _snapshot, _cur.Budget);
                _lastVersion = _stateVersion;
                _lastButtons = _buttonGeneration;
                Array.Clear(_replacedSinceLast);
            }

            return _last;
        }
    }

    /// <summary>The number of elements whose style object changed in the last <see cref="ApplyState"/>; 0 before the first.</summary>
    public int ChangedElementCount => _changedCount;

    /// <summary>
    /// The indices (<see cref="Node.Index"/>) of the elements whose style object the last <see cref="ApplyState"/> replaced, ascending.
    /// A view of an internal buffer: valid until the next <see cref="ApplyState"/>. Elements whose generated boxes changed are not
    /// included unless their own style changed (see <see cref="HasInteractivePseudoElementRules"/>).
    /// </summary>
    public ReadOnlySpan<int> ChangedElementIndices => _changed.AsSpan(0, _changedCount);

    /// <summary>
    /// Copies <see cref="ChangedElementIndices"/> into a caller-owned buffer. Allocation-free.
    /// </summary>
    /// <param name="destination">Where to write, ascending.</param>
    /// <returns>
    /// The number of indices written, which is <see cref="ChangedElementCount"/> or <c>destination.Length</c> if that is smaller: a buffer
    /// that is too small receives the lowest indices and the rest are not written (compare the result with <see cref="ChangedElementCount"/>).
    /// </returns>
    public int ChangedElementsInto(Span<int> destination)
    {
        int n = Math.Min(destination.Length, _changedCount);
        _changed.AsSpan(0, n).CopyTo(destination);
        return n;
    }

    /// <summary>The computed style of an element under the current state. Allocation-free.</summary>
    /// <param name="elementIndex">The <see cref="Node.Index"/> of an element of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is not an element of the document.</exception>
    public ComputedStyle GetStyle(int elementIndex)
    {
        if ((uint)elementIndex >= (uint)_styles.Length || _styles[elementIndex] is not { } s)
        {
            throw new ArgumentOutOfRangeException(nameof(elementIndex), "The index is not an element of the document.");
        }

        return s;
    }

    /// <summary>The computed style of an element under the current state. Allocation-free.</summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    public ComputedStyle GetStyle(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, _doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this document.", nameof(element));
        }

        return _styles[element.Index]!;
    }

    /// <summary>
    /// The computed style of an element under the current state when the caller supplies values for some custom properties; see
    /// <see cref="DocumentStyles.GetStyle(Node, CustomPropertyOverrides?)"/>. The result is not part of this view: <see cref="ChangedElementIndices"/>
    /// and the other reads are unaffected, and a later state change makes the next read compute again.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="overrides">The overrides; null for none.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document, or the overrides name elements of another document.</exception>
    public ComputedStyle GetStyle(Node element, CustomPropertyOverrides? overrides)
    {
        ComputedStyle plain = GetStyle(element);
        if (overrides is null || overrides.Count == 0)
        {
            return plain;
        }

        return overrides.Resolve(this, _generation, _doc, _engine, _cur, _staticMatches, _styleOfIndex ??= i => _styles[i]!, element.Index);
    }

    private Func<int, ComputedStyle>? _styleOfIndex;
    private Func<Node, CustomPropertyOverrides, ComputedStyle>? _styleWith;

    /// <summary>
    /// Writes into <paramref name="scratch"/> what the custom property overrides of <paramref name="element"/> change, as
    /// <see cref="DocumentStyles.ResolveInto"/> does, under the current state of this view.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="overrides">The overrides, made for elements of this document.</param>
    /// <param name="scratch">The caller's storage; it receives the result and is reused by the next call.</param>
    /// <exception cref="ArgumentNullException"><paramref name="overrides"/> or <paramref name="scratch"/> is null.</exception>
    /// <exception cref="ArgumentException">The node is not an element of this document, or the overrides name elements of another document.</exception>
    public void ResolveInto(Node element, CustomPropertyOverrides overrides, StyleScratch scratch) =>
        TypedOverrideResolver.Resolve(_doc, _engine, _styleOfIndex ??= i => _styles[i]!, _styleWith ??= (n, o) => GetStyle(n, o), element, overrides, scratch);
    private long _generation;

    /// <summary>
    /// The value of a property for an element, by ids: the shared object of the style table, as <see cref="ComputedStyle.GetValue(int)"/> reads it.
    /// Allocation-free.
    /// </summary>
    /// <param name="elementIndex">The <see cref="Node.Index"/> of an element of <see cref="Document"/>.</param>
    /// <param name="propertyId">An id from <see cref="PropertyTable.IdOf"/>.</param>
    /// <returns>The value, or null for an id that is not a property.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The index is not an element of the document.</exception>
    public StyleValue? GetValue(int elementIndex, int propertyId) => GetStyle(elementIndex).GetValue(propertyId);

    /// <summary>
    /// The style of a generated box under the current state, as <see cref="DocumentStyles.GetPseudoStyle(Node, PseudoElementKind)"/> reads it. A box is computed on
    /// first use and kept while what it was computed from is unchanged: the style it inherits from (the element's, or for the slider thumb
    /// and fill the track's), for <c>::selection</c> the highlight style above it, and, when a rule styling generated boxes reads
    /// interaction state, the state itself. So a state change leaves the cached boxes of elements it does not reach as they are, and a
    /// box it reaches is rebuilt on its next read, from the shared style table, without allocating. Safe to call from several threads between state changes.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="kind">Which pseudo-element.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    public ComputedStyle? GetPseudoStyle(Node element, PseudoElementKind kind)
    {
        ComputedStyle style = GetStyle(element);
        if (_engine.NoRuleStyles(kind) || PseudoNames.IsMissingBox(element, kind) || (kind == PseudoElementKind.Backdrop && !PseudoNames.InTopLayer(element, _cur)))
        {
            return null;
        }

        string name = PseudoNames.Of(kind);

        if (PseudoNames.IsHighlight(kind))
        {
            return HighlightOf(element, kind);
        }

        // The thumb and the fill sit inside the track, so they inherit from the track's style rather than the input's.
        ComputedStyle? generated = kind is PseudoElementKind.BeforeMarker or PseudoElementKind.AfterMarker
            ? GetPseudoStyle(element, kind == PseudoElementKind.BeforeMarker ? PseudoElementKind.Before : PseudoElementKind.After)
            : null;
        if (generated is null && kind is PseudoElementKind.BeforeMarker or PseudoElementKind.AfterMarker)
        {
            return null;
        }

        ComputedStyle origin = generated ?? (kind is PseudoElementKind.SliderThumb or PseudoElementKind.SliderFill
            ? GetPseudoStyle(element, PseudoElementKind.SliderTrack) ?? style
            : kind is PseudoElementKind.WebkitColorSwatch
                ? GetPseudoStyle(element, PseudoElementKind.WebkitColorSwatchWrapper) ?? style
            : kind is PseudoElementKind.ColumnScrollMarker or PseudoElementKind.ColumnScrollMarkerGroup
                ? GetPseudoStyle(element, PseudoElementKind.Column) ?? style
                : style);
        long key = PseudoNames.Key(element.Index, kind);
        if (TryCached(key, origin, null, out ComputedStyle? cached))
        {
            return cached;
        }

        ComputedStyle? built = _engine.ComputePseudo(element, name, origin, _cur, false, null, false, out bool contextual);
        Store(key, built, origin, null, contextual);
        return built;
    }

    // "No box" answers found without computing a style (see HasGeneratedContent). They follow from which rules match alone, so the ones no
    // state can change are kept for good, and the others for the state they were found under.
    private readonly PseudoStyleCache _boxless = new();
    private readonly ConcurrentDictionary<long, int> _boxlessUnderState = new();

    /// <summary>
    /// Whether the element generates a <c>::before</c> or <c>::after</c> box under the current state, as
    /// <see cref="DocumentStyles.HasGeneratedContent"/> says. Safe to call from several threads between state changes.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="kind"><see cref="PseudoElementKind.Before"/> or <see cref="PseudoElementKind.After"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is neither <c>::before</c> nor <c>::after</c>.</exception>
    public bool HasGeneratedContent(Node element, PseudoElementKind kind)
    {
        ComputedStyle style = GetStyle(element);
        PseudoNames.CheckGenerated(kind);
        if (_engine.NoRuleStyles(kind))
        {
            return false;
        }

        long key = PseudoNames.Key(element.Index, kind);
        if (TryCached(key, style, null, out ComputedStyle? cached))
        {
            return PseudoNames.MakesBox(cached);
        }

        if (_boxless.IsBoxless(key))
        {
            return false;
        }

        if ((_boxlessUnderState.TryGetValue(key, out int version) && version == _stateVersion) || !_engine.MayHaveBox(element, kind, _cur))
        {
            return false;
        }

        ComputedStyle? built = _engine.ComputeGeneratedBox(element, PseudoNames.Of(kind), style, _cur, out bool contextual, out bool boxless);
        if (!boxless)
        {
            Store(key, built, style, null, contextual);
            return PseudoNames.MakesBox(built);
        }

        if (!contextual)
        {
            _boxless.MarkBoxless(key);
        }
        else
        {
            _boxlessUnderState[key] = _stateVersion;
        }

        return false;
    }

    /// <summary>
    /// The style of one box of an element's custom scrollbar under the current state, as
    /// <see cref="DocumentStyles.GetPseudoStyle(Node, PseudoElementKind, ScrollbarState)"/> reads it.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="kind"><see cref="PseudoElementKind.WebkitScrollbar"/> to <see cref="PseudoElementKind.WebkitResizer"/>.</param>
    /// <param name="state">The state of the box; <see cref="ScrollbarState.None"/> is <see cref="GetPseudoStyle(Node, PseudoElementKind)"/>.</param>
    /// <returns>The style, or null when no rule styles that box.</returns>
    /// <exception cref="ArgumentException">The node is not an element of this document, or a state is given for a kind that is not a scrollbar kind.</exception>
    public ComputedStyle? GetPseudoStyle(Node element, PseudoElementKind kind, ScrollbarState state)
    {
        if (state == ScrollbarState.None)
        {
            return GetPseudoStyle(element, kind);
        }

        PseudoNames.CheckScrollbar(kind);
        ComputedStyle origin = GetStyle(element);
        if (_engine.NoRuleStyles(kind))
        {
            return null;
        }

        (long, ScrollbarState) key = (PseudoNames.Key(element.Index, kind), state);
        if (_scrollbars.TryGetValue(key, out PseudoSlot? held) && held.TryRead(out PseudoValue slot)
            && ReferenceEquals(slot.Origin, origin)
            && (!slot.Contextual || slot.Version == _stateVersion))
        {
            return slot.Style;
        }

        ComputedStyle? built = _engine.ComputePseudo(element, PseudoNames.Of(kind), origin, _cur.ForScrollbar(state), false, null, false, out bool contextual);
        lock (_pseudoGate)
        {
            Put(_scrollbars, key, new PseudoValue(built, origin, null, _stateVersion, 0, contextual));
        }

        return built;
    }

    private int ButtonStampOf(long key) => _buttonStamps.Count > 0 && _buttonStamps.TryGetValue(key, out int stamp) ? stamp : 0;

    // "No style" for a generated box is by far the commonest answer, so it is kept as one bit per element and kind, valid while the element's own
    // style object is the one it was found under (a different object clears the element's bits). A key with a button stamp, a highlight parent or a
    // derived origin, and an answer the state can change, keeps a full slot.
    private long[]?[] _absentBits = new long[]?[64];
    private ComputedStyle?[] _absentOrigin = [];

    private bool UsesAbsentBit(long key, ComputedStyle origin, ComputedStyle? highlightParent)
    {
        if (key < 0 || highlightParent is not null)
        {
            return false;
        }

        long idx = key >> 6;
        return idx < _styles.Length && ReferenceEquals(_styles[(int)idx], origin) && ButtonStampOf(key) == 0;
    }

    private bool AbsentBitSet(long key, ComputedStyle origin)
    {
        int idx = (int)(key >> 6);
        ComputedStyle?[] origins = Volatile.Read(ref _absentOrigin);

        // The origin first: it is published after the bits of the style before it are cleared.
        if (idx >= origins.Length || !ReferenceEquals(Volatile.Read(ref origins[idx]), origin))
        {
            return false;
        }

        long[]? words = Volatile.Read(ref _absentBits[(int)(key & 63)]);
        int w = idx >> 6;
        return words is not null && w < words.Length && (Volatile.Read(ref words[w]) & (1L << (idx & 63))) != 0;
    }

    private void ClearAbsentBit(long key)
    {
        long[]? words = key < 0 ? null : _absentBits[(int)(key & 63)];
        int idx = (int)(key >> 6);
        if (words is not null && (idx >> 6) < words.Length)
        {
            words[idx >> 6] &= ~(1L << (idx & 63));
        }
    }

    private void SetAbsentBit(long key, ComputedStyle origin)
    {
        int idx = (int)(key >> 6);
        int w = idx >> 6;
        int kind = (int)(key & 63);
        if (_absentOrigin.Length <= idx)
        {
            Array.Resize(ref _absentOrigin, Math.Max(_styles.Length, idx + 1));
        }

        if (!ReferenceEquals(_absentOrigin[idx], origin))
        {
            // The element's style changed since its other bits were recorded.
            foreach (long[]? other in _absentBits)
            {
                if (other is not null && w < other.Length)
                {
                    other[w] &= ~(1L << (idx & 63));
                }
            }

            Volatile.Write(ref _absentOrigin[idx], origin);
        }

        long[]? words = _absentBits[kind];
        if (words is null || w >= words.Length)
        {
            Array.Resize(ref words, Math.Max((_styles.Length >> 6) + 1, w + 1));
            Volatile.Write(ref _absentBits[kind], words);
        }

        words[w] |= 1L << (idx & 63);
    }

    private bool TryCached(long key, ComputedStyle origin, ComputedStyle? highlightParent, out ComputedStyle? style)
    {
        if (UsesAbsentBit(key, origin, highlightParent) && AbsentBitSet(key, origin))
        {
            style = null;
            return true;
        }

        if (_pseudo.TryGetValue(key, out PseudoSlot? held) && held.TryRead(out PseudoValue slot)
            && ReferenceEquals(slot.Origin, origin)
            && ReferenceEquals(slot.HighlightParent, highlightParent)
            && slot.ButtonStamp == ButtonStampOf(key)
            && (!slot.Contextual || slot.Version == _stateVersion))
        {
            style = slot.Style;
            return true;
        }

        style = null;
        return false;
    }

    private void Store(long key, ComputedStyle? style, ComputedStyle origin, ComputedStyle? highlightParent, bool contextual)
    {
        lock (_pseudoGate)
        {
            if (style is null && !contextual && UsesAbsentBit(key, origin, highlightParent))
            {
                SetAbsentBit(key, origin);
                _pseudo.TryRemove(key, out _);
                return;
            }

            ClearAbsentBit(key);
            Put(_pseudo, key, new PseudoValue(style, origin, highlightParent, _stateVersion, ButtonStampOf(key), contextual));
        }
    }

    // ::selection: each element's highlight style is built on its parent's (CSS Pseudo-Elements 4 section 3.2), so the chain is walked from
    // the root down and a level is rebuilt only when its own style, the highlight style above it or (with state rules) the state differs from
    // what it was built under. An explicit loop over a per-thread list, so depth does not recurse and a read allocates nothing.
    private ComputedStyle? HighlightOf(Node element, PseudoElementKind kind)
    {
        List<int> chain = t_chain ??= [];
        chain.Clear();
        for (int i = element.Index; i >= 0 && _a.Kind[i] == (byte)NodeKind.Element; i = _a.Parent[i])
        {
            chain.Add(i);
        }

        string name = PseudoNames.Of(kind);
        ComputedStyle? parent = null;
        for (int k = chain.Count - 1; k >= 0; k--)
        {
            int idx = chain[k];
            ComputedStyle origin = _styles[idx]!;
            long key = PseudoNames.Key(idx, kind);
            if (!TryCached(key, origin, parent, out ComputedStyle? own))
            {
                own = _engine.ComputePseudo(new Node(_doc, idx), name, origin, _cur, true, parent, false, out bool contextual);
                Store(key, own, origin, parent, contextual);
            }

            parent = own;
        }

        return parent;
    }

    /// <summary>
    /// The computed style of an element's highlight pseudo-element under the current state, as <see cref="DocumentStyles.GetHighlightStyle"/> reads it:
    /// <c>::highlight(name)</c>, or <c>"::selection"</c>, <c>"::spelling-error"</c>, <c>"::grammar-error"</c> or <c>"::target-text"</c>. Never null. Kept
    /// while what it was built from is unchanged, like <see cref="GetPseudoStyle(Node, PseudoElementKind)"/>; safe to call from several threads between state changes.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="name">The highlight; see <see cref="DocumentStyles.GetHighlightStyle"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document, or the name is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public ComputedStyle GetHighlightStyle(Node element, string name)
    {
        _ = GetStyle(element);
        string indexName = PseudoNames.HighlightIndexNameOf(name);
        if (!_highlightNames.TryGetValue(indexName, out int id))
        {
            lock (_pseudoGate)
            {
                // Past the bound a name is computed each time and not kept, so a caller cannot make the view grow without limit.
                if (!_highlightNames.TryGetValue(indexName, out id))
                {
                    id = _highlightNames.Count >= PseudoNames.MaxCachedHighlightNames ? -1 : _highlightNames[indexName] = _highlightNames.Count + 1;
                }
            }
        }

        List<int> chain = t_chain ??= [];
        chain.Clear();
        for (int i = element.Index; i >= 0 && _a.Kind[i] == (byte)NodeKind.Element; i = _a.Parent[i])
        {
            chain.Add(i);
        }

        ComputedStyle? parent = null;
        for (int k = chain.Count - 1; k >= 0; k--)
        {
            int idx = chain[k];
            ComputedStyle origin = _styles[idx]!;
            long key = long.MinValue | ((long)idx << 16) | ((long)id << 1);
            if (id < 0 || !TryCached(key, origin, parent, out ComputedStyle? own))
            {
                own = _engine.ComputePseudo(new Node(_doc, idx), indexName, origin, _cur, true, parent, false, out bool contextual);
                if (id >= 0)
                {
                    Store(key, own, origin, parent, contextual);
                }
            }

            parent = own;
        }

        if (parent is not null)
        {
            return parent;
        }

        // No rule styles this highlight on the element or an ancestor: the default highlight style, built on the element's own style.
        ComputedStyle self = _styles[element.Index]!;
        long defaultKey = long.MinValue | ((long)element.Index << 16) | ((long)id << 1) | 1;
        if (id >= 0 && TryCached(defaultKey, self, null, out ComputedStyle? cached))
        {
            return cached!;
        }

        ComputedStyle made = _engine.ComputePseudo(element, indexName, self, _cur, true, null, true, out bool reads)!;
        if (id >= 0)
        {
            Store(defaultKey, made, self, null, reads);
        }

        return made;
    }

    /// <summary>
    /// Moves hover, active, focus and/or <c>:target</c>, and restyles what the move reaches: the elements whose rules with a state
    /// pseudo-class match differently (through combinators and <c>:has()</c> too) and the descendants whose inherited values change.
    /// The result equals <see cref="DocumentStyles.WithContext"/> with the equivalent <see cref="StyleContext"/>. Read what changed
    /// from <see cref="ChangedElementIndices"/>. Allocation-free in steady state (see the type remarks).
    /// </summary>
    /// <param name="change">The parts to move.</param>
    /// <exception cref="ArgumentException">A named node is not an element of the document.</exception>
    public void ApplyState(in ElementStateChange change)
    {
        try
        {
            ApplyStateCore(in change);
        }
        finally
        {
            // Between calls the previous set equals the current one, so a form-state change reads the same state on both sides.
            _prevSet.Clear();
            _prevSet.UnionWith(_currentSet);
        }
    }

    private void ApplyStateCore(in ElementStateChange change)
    {
        _changedCount = 0;
        Node hover = change.SetsHover ? change.HoverNode : _hover;
        Node active = change.SetsActive ? change.ActiveNode : _active;
        Node focus = change.SetsFocus ? change.FocusNode : _focus;
        Node target = change.SetsTarget ? change.TargetNode : _target;
        Node targetCurrent = change.SetsTargetCurrent ? change.TargetCurrentNode : _targetCurrent;
        FocusSource source = change.SetsFocus ? change.Source : _focusSource;
        Check(hover);
        Check(active);
        Check(focus);
        Check(target);
        Check(targetCurrent);
        bool touchesSet = change.SetsTargetCurrentSet || change.AddsTargetCurrent || change.RemovesTargetCurrent;
        if (change.SetsTargetCurrentSet)
        {
            foreach (Node n in change.TargetCurrentSetNodes!)
            {
                Check(n);
            }
        }

        Check(change.TargetCurrentAddNode);
        Check(change.TargetCurrentRemoveNode);

        // The previous set is what the current one was when this call began, so the walk below sees only what this call moved.
        _prevSet.Clear();
        _prevSet.UnionWith(_currentSet);
        if (touchesSet)
        {
            if (change.SetsTargetCurrentSet)
            {
                _currentSet.Clear();
                foreach (Node n in change.TargetCurrentSetNodes!)
                {
                    if (!n.IsNull)
                    {
                        _currentSet.Add(n.Index);
                    }
                }
            }

            if (change.RemovesTargetCurrent && !change.TargetCurrentRemoveNode.IsNull)
            {
                _currentSet.Remove(change.TargetCurrentRemoveNode.Index);
            }

            if (change.AddsTargetCurrent && !change.TargetCurrentAddNode.IsNull)
            {
                _currentSet.Add(change.TargetCurrentAddNode.Index);
            }
        }

        bool setChanged = touchesSet && !_prevSet.SetEquals(_currentSet);
        if (focus.IsNull)
        {
            source = FocusSource.Keyboard;
        }

        if (hover.Equals(_hover) && active.Equals(_active) && focus.Equals(_focus) && target.Equals(_target) && targetCurrent.Equals(_targetCurrent) && source == _focusSource && !setChanged)
        {
            return;
        }

        RenewBudget();
        _prevState.CopyFrom(_state);
        _hover = hover;
        _active = active;
        _focus = focus;
        _target = target;
        _targetCurrent = targetCurrent;
        _focusSource = source;
        SetState(_state, focus, source, hover, active, target, targetCurrent);
        _bulk?.InvalidateInteraction();
        _stateVersion++;
        RuleDatabase db = _engine.Db;
        if (db.DynamicIndex.Count == 0 && !db.HasDynamicScoped)
        {
            return;
        }

        BeginEpoch();
        _affectedCount = 0;
        if (db.FocusAnchors is null)
        {
            ScanAll(db.DynamicIndex);
        }
        else
        {
            Anchored();
            if (db.StateNestedReach)
            {
                ScanAll(db.NestedReachIndex);
            }
        }

        AddScopedAffected();
        Restyle();
    }

    /// <summary>
    /// Sets the values <c>env()</c> reads (<see cref="StyleContext.Environment"/>) and restyles what depends on them: the elements whose style evaluated an
    /// <c>env()</c> and the descendants whose inherited values change with them. Nothing else is touched, and a page that never wrote <c>env()</c> does no work.
    /// The result equals <see cref="DocumentStyles.WithContext"/> with the same environment. Read what changed from <see cref="ChangedElementIndices"/>
    /// (cleared by this call as by <see cref="ApplyState"/>). Hover, focus, active, target and form state are untouched.
    /// </summary>
    /// <param name="environment">The new values; equal values change nothing.</param>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is null.</exception>
    public void ApplyEnvironment(EnvironmentValues environment)
    {
        ArgumentNullException.ThrowIfNull(environment);
        _changedCount = 0;
        if (environment.Equals(_env))
        {
            return;
        }

        RenewBudget();
        _env = environment;
        _cur.Environment = environment;
        _prev.Environment = environment;
        _stateVersion++;
        if (!_engine.EnvironmentUsed)
        {
            return;
        }

        BeginEpoch();
        _affectedCount = 0;
        for (int i = 0; i < _styles.Length; i++)
        {
            if (_styles[i] is { UsesEnvironment: true })
            {
                AddAffected(i);
            }
        }

        Restyle();
    }

    /// <summary>
    /// Changes form state (checkedness, disabledness, indeterminate state) of any number of elements at once and restyles what the change
    /// reaches: the elements whose rules with <c>:checked</c>, <c>:disabled</c>, <c>:enabled</c>, <c>:indeterminate</c>, <c>:read-only</c> or
    /// <c>:read-write</c> match differently (through combinators, <c>:has()</c> and <c>:not()</c> too), the controls a disabled <c>fieldset</c> or
    /// <c>optgroup</c> and the rest of a radio group depend on, and the descendants whose inherited values change. The result equals
    /// <see cref="DocumentStyles.WithContext"/> with the equivalent <see cref="StyleContext.FormState"/>. Read what changed from
    /// <see cref="ChangedElementIndices"/>. Allocation-free in steady state (see the type remarks). Overrides are literal, as
    /// <see cref="FormStateOverrides"/> says; hover, focus, active and target are untouched.
    /// </summary>
    /// <param name="changes">The changes, applied in order; a later change to the same element and state wins. Empty does nothing.</param>
    /// <exception cref="ArgumentException">A change names a node that is not an element of the document. Nothing is applied.</exception>
    public void ApplyFormState(ReadOnlySpan<FormStateChange> changes)
    {
        _changedCount = 0;
        foreach (FormStateChange c in changes)
        {
            if (c.Element.IsNull || !ReferenceEquals(c.Element.Document, _doc) || !c.Element.IsElement)
            {
                throw new ArgumentException("A change names a node that is not an element of the document.", nameof(changes));
            }
        }

        _formTouchedIndex.Clear();
        _formTouchedKind.Clear();
        _formRoots.Clear();
        foreach (FormStateChange c in changes)
        {
            if (c.Kind == FormStateKind.Value ? _formCur.SetText(c.Element.Index, c.Text) : _formCur.Set(c.Element.Index, c.Kind, c.Value))
            {
                _formTouchedIndex.Add(c.Element.Index);
                _formTouchedKind.Add(c.Kind);
            }
        }

        if (_formTouchedIndex.Count == 0)
        {
            return;
        }

        _formSnapshot = null;
        RenewBudget();

        try
        {
            // The interaction side of the before state is the state now: an earlier hover or focus move already restyled for it.
            _prevState.CopyFrom(_state);
            _bulk?.InvalidateInteraction();
            RuleDatabase db = _engine.Db;
            _stateVersion++;
            if (db.DynamicIndex.Count == 0 && !db.HasDynamicScoped)
            {
                return;
            }

            BeginEpoch();
            _affectedCount = 0;
            for (int i = 0; i < _formTouchedIndex.Count; i++)
            {
                var x = new Node(_doc, _formTouchedIndex[i]);
                _formRoots.Add(x.Index);
                FormDependents.Add(x, _formTouchedKind[i], _formRoots);
            }

            // A box entering or leaving the top layer moves the end of the :hover and :active chains, so the hovered and the active
            // element are re-read when one did.
            bool topLayer = false;
            for (int i = 0; i < _formTouchedKind.Count; i++)
            {
                if (_formTouchedKind[i] is FormStateKind.PopoverOpen or FormStateKind.Modal or FormStateKind.Fullscreen)
                {
                    topLayer = true;
                    if (!_hover.IsNull)
                    {
                        _formRoots.Add(_hover.Index);
                    }

                    if (!_active.IsNull)
                    {
                        _formRoots.Add(_active.Index);
                    }

                    break;
                }
            }

            if (db.FocusAnchors is null)
            {
                ScanAll(db.DynamicIndex);
            }
            else
            {
                for (int i = 0; i < _formRoots.Count; i++)
                {
                    Root(new Node(_doc, _formRoots[i]));
                }

                if (db.StateNestedReach)
                {
                    ScanAll(db.NestedReachIndex);
                }
            }

            if (topLayer)
            {
                AddScopedAffected();
            }
            else
            {
                AddScopedFormAffected();
            }

            Restyle();
        }
        finally
        {
            // The state the next change is compared against is the one just applied.
            for (int i = 0; i < _formTouchedIndex.Count; i++)
            {
                if (_formTouchedKind[i] == FormStateKind.Value)
                {
                    _formPrev.SetText(_formTouchedIndex[i], _formCur.TextOf(_formTouchedIndex[i]));
                }
                else
                {
                    _formPrev.Set(_formTouchedIndex[i], _formTouchedKind[i], _formCur.ValueOf(_formTouchedIndex[i], _formTouchedKind[i]));
                }
            }
        }
    }

    private void Check(Node n)
    {
        if (!n.IsNull && (!ReferenceEquals(n.Document, _doc) || !n.IsElement))
        {
            throw new ArgumentException("The state names a node that is not an element of the document.", nameof(n));
        }
    }

    // The same interaction state a StyleContext gives the matcher: :focus-visible after keyboard focus, and after pointer focus only on
    // text-entry controls and editing hosts; the control of a hovered or active label matches with it.
    private static void SetState(InteractionState s, Node focus, FocusSource source, Node hover, Node active, Node target, Node targetCurrent) =>
        s.Set(focus, !focus.IsNull && (source == FocusSource.Keyboard || ElementState.IsTextEntryOrEditingHost(focus)), hover, LabelControl.Of(hover), active, LabelControl.Of(active), target, targetCurrent);

    private void BeginEpoch()
    {
        if (++_epoch == int.MaxValue)
        {
            _fullStamp.Clear();
            _withinStamp.Clear();
            _affectedStamp.Clear();
            _queuedStamp.Clear();
            _markStamp?.Clear();
            _besideStamp?.Clear();
            _cleanStamp?.Clear();
            if (_queriesStamp is not null)
            {
                _queriesStamp.Clear();
            }

            _epoch = 1;
        }
    }

    private void AddAffected(int index)
    {
        if (_affectedStamp[index] == _epoch)
        {
            return;
        }

        _affectedStamp[index] = _epoch;
        if (_affectedCount == _affected.Length)
        {
            Array.Resize(ref _affected, _affected.Length * 2);
        }

        _affected[_affectedCount++] = index;
    }

    // ---- finding what a state change reaches ----
    //
    // Selectors 4 section 9: a user-action pseudo-class matches an element and, for :hover, :active and :focus-within, its ancestors. So a
    // compound that reads state can change its match only at the elements the state moved from or to, and at their ancestors. From such
    // an anchor a selector reaches only along its own combinators: below, and to later siblings with their descendants (a :has() argument
    // reads from the ancestors, and with a sibling combinator from their earlier siblings). Only the selectors whose anchor changed are
    // tested, and only over that reach. This is the walk the focus overlay uses, widened to every state and made allocation-free.

    private void Anchored()
    {
        InteractionState p = _prevState;
        InteractionState c = _state;
        if (!p.Hover.Equals(c.Hover))
        {
            Root(p.Hover);
            Root(c.Hover);
        }

        if (!p.HoverControl.Equals(c.HoverControl))
        {
            Root(p.HoverControl);
            Root(c.HoverControl);
        }

        if (!p.Active.Equals(c.Active))
        {
            Root(p.Active);
            Root(c.Active);
        }

        if (!p.ActiveControl.Equals(c.ActiveControl))
        {
            Root(p.ActiveControl);
            Root(c.ActiveControl);
        }

        if (!p.Focus.Equals(c.Focus) || p.FocusVisible != c.FocusVisible)
        {
            Root(p.Focus);
            Root(c.Focus);
        }

        if (!p.Target.Equals(c.Target))
        {
            Root(p.Target);
            Root(c.Target);
        }

        foreach (int i in _currentSet)
        {
            if (!_prevSet.Contains(i))
            {
                Root(new Node(_doc, i));
            }
        }

        foreach (int i in _prevSet)
        {
            if (!_currentSet.Contains(i))
            {
                Root(new Node(_doc, i));
            }
        }

        if (!p.TargetCurrent.Equals(c.TargetCurrent))
        {
            Root(p.TargetCurrent);
            Root(c.TargetCurrent);
        }
    }

    // Visits a node a state moved to or from, in full, then its ancestors for the compounds that match along the chain. An ancestor
    // visited before has had all of its own ancestors visited, so the walk stops there.
    private void Root(Node x)
    {
        if (x.IsNull || !x.IsElement || _fullStamp[x.Index] == _epoch)
        {
            return;
        }

        Visit(x.Index, true);
        if (!_flat)
        {
            for (int i = _a.Parent[x.Index]; i >= 0 && _a.Kind[i] == (byte)NodeKind.Element && _withinStamp[i] != _epoch; i = _a.Parent[i])
            {
                Visit(i, false);
            }

            return;
        }

        // The state follows the flat tree, and a :has() reads from the ancestors in the node trees, which are others for a child of a host that
        // no slot takes. So both chains are walked, and to the end: an element of one says nothing about what is above it in the other.
        for (int i = _doc.Shadow.FlatParent(_a, x.Index), guard = 0; i >= 0 && _a.Kind[i] == (byte)NodeKind.Element && guard < 1 << 20; i = _doc.Shadow.FlatParent(_a, i), guard++)
        {
            if (_withinStamp[i] != _epoch)
            {
                Visit(i, false);
            }
        }

        for (int i = _a.Parent[x.Index], guard = 0; i >= 0 && guard < 1 << 20; i = _a.Parent[i], guard++)
        {
            if (_a.Kind[i] == (byte)NodeKind.ShadowRoot)
            {
                i = _a.Aux[i];
            }

            if (_a.Kind[i] == (byte)NodeKind.Element && _withinStamp[i] != _epoch)
            {
                Visit(i, false);
            }
        }
    }

    private void Visit(int index, bool full)
    {
        if (full)
        {
            _fullStamp[index] = _epoch;
        }

        _withinStamp[index] = _epoch;
        RuleDatabase db = _engine.Db;
        List<FocusAnchor> anchors = db.FocusAnchors!;
        var p = new Node(_doc, index);
        _anchorsChanged.Clear();
        SelectorMatcher.ChangedFocusAnchors(p, Candidates(p, anchors), _prev, _cur, !full, _anchorsChanged);
        for (int i = 0; i < _anchorsChanged.Count; i++)
        {
            TestReach(p, _anchorsChanged[i]);
        }

        // An earlier sibling of a changed element or of one of its ancestors can match a :has() with a sibling combinator.
        if (db.HasSidewaysFocus)
        {
            for (Node s = p.PreviousSibling; !s.IsNull; s = s.PreviousSibling)
            {
                if (!s.IsElement)
                {
                    continue;
                }

                _anchorsChanged.Clear();
                SelectorMatcher.ChangedFocusAnchors(s, Candidates(s, anchors), _prev, _cur, true, _anchorsChanged, true);
                for (int i = 0; i < _anchorsChanged.Count; i++)
                {
                    TestReach(s, _anchorsChanged[i]);
                }
            }
        }
    }

    // The anchors whose compound the element could satisfy (by its id, class or type), in a reused list.
    private List<FocusAnchor> Candidates(Node e, List<FocusAnchor> anchors)
    {
        _anchorsPicked.Clear();
        _candidates.Clear();
        _engine.Db.FocusAnchorIndex!.Collect(e, _candidates);
        for (int i = 0; i < _candidates.Count; i++)
        {
            _anchorsPicked.Add(anchors[_candidates[i].Sel]);
        }

        return _anchorsPicked;
    }

    private void TestReach(Node p, FocusAnchor a)
    {
        if (_flat && ++_reach == int.MaxValue)
        {
            _testedStamp.Clear();
            _reach = 1;
        }

        // The element itself first: the anchor compound may be the selector's subject.
        if (SelectorMatcher.MatchesComplex(p, a.Selector, _prev, a.ScopeRoot) != SelectorMatcher.MatchesComplex(p, a.Selector, _cur, a.ScopeRoot))
        {
            AddAffected(p.Index);
        }

        if (a.ReachesBelow)
        {
            TestBelow(p, a);
        }

        if (a.ReachesBeside)
        {
            TestBeside(p, a, false);
            if (_flat)
            {
                TestBeside(p, a, true);
            }
        }
    }

    private void TestBeside(Node p, FocusAnchor a, bool flatTree)
    {
        for (Node sib = flatTree ? p.FlatNextSibling : p.NextSibling; !sib.IsNull; sib = flatTree ? sib.FlatNextSibling : sib.NextSibling)
        {
            if (!sib.IsElement)
            {
                continue;
            }

            TestOne(sib, a);
            if (a.ReachesBelow)
            {
                TestBelow(sib, a);
            }
        }
    }

    // The descendant elements an anchor can reach: all of them, or only as many levels as its child combinators allow. In a document with
    // shadow roots they are walked twice. Combinators follow the node trees, into a host's shadow tree from :host, so a slotted or unslotted
    // child of a host is reached from the host there; what follows ::slotted() hangs below the anchor in the flat tree only.
    private void TestBelow(Node root, FocusAnchor a)
    {
        if (!_flat)
        {
            if (a.MaxDepth == int.MaxValue)
            {
                foreach (Node d in root.DescendantElements)
                {
                    TestOne(d, a);
                }

                return;
            }

            TestLevels(root.Index, a, false);
            return;
        }

        TestLevels(root.Index, a, false);
        TestLevels(root.Index, a, true);
    }

    private void TestLevels(int root, FocusAnchor a, bool flatTree)
    {
        _levels.Clear();
        _levels.Push((root, 1));
        while (_levels.Count > 0)
        {
            (int parent, int level) = _levels.Pop();
            for (int c = flatTree ? _doc.Shadow.FlatFirstChild(_a, parent) : _a.First[parent]; c >= 0; c = flatTree ? _doc.Shadow.FlatNextSibling(_a, c) : _a.Next[c])
            {
                if (_a.Kind[c] != (byte)NodeKind.Element)
                {
                    continue;
                }

                TestOne(new Node(_doc, c), a);
                if (level < a.MaxDepth)
                {
                    _levels.Push((c, level + 1));
                }
            }

            // A shadow tree's top elements are one level below its host.
            int shadow = !flatTree && _flat ? _a.Aux[parent] : -1;
            if (shadow >= 0 && _a.Kind[shadow] == (byte)NodeKind.ShadowRoot)
            {
                for (int c = _a.First[shadow]; c >= 0; c = _a.Next[c])
                {
                    if (_a.Kind[c] != (byte)NodeKind.Element)
                    {
                        continue;
                    }

                    TestOne(new Node(_doc, c), a);
                    if (level < a.MaxDepth)
                    {
                        _levels.Push((c, level + 1));
                    }
                }
            }
        }
    }

    private void TestOne(Node e, FocusAnchor a)
    {
        if (_flat)
        {
            if (_testedStamp[e.Index] == _reach)
            {
                return;
            }

            _testedStamp[e.Index] = _reach;
        }

        if (_affectedStamp[e.Index] != _epoch && SelectorMatcher.MatchesComplex(e, a.Selector, _prev, a.ScopeRoot) != SelectorMatcher.MatchesComplex(e, a.Selector, _cur, a.ScopeRoot))
        {
            AddAffected(e.Index);
        }
    }

    // The slow case: a state pseudo-class inside a logical argument with a combinator ('a:not(.x:hover b)'): the element that matches is
    // not on the chain the state moved along, so the anchors cannot find it. Every element is matched against just those selectors
    // (the rest are found by the anchors) under both states.
    private void ScanAll(RuleIndex dynamic)
    {
        // Shadow trees are outside the document's descendants; their elements are found by index.
        if (_flat)
        {
            for (int i = 0; i < _a.Kind.Length && i < _styles.Length; i++)
            {
                if (_a.Kind[i] == (byte)NodeKind.Element)
                {
                    ScanOne(new Node(_doc, i), dynamic);
                }
            }

            return;
        }

        foreach (Node e in _doc.Root.DescendantElements)
        {
            ScanOne(e, dynamic);
        }
    }

    private void ScanOne(Node e, RuleIndex dynamic)
    {
        _candidates.Clear();
        dynamic.Collect(e, _candidates);
        if (_candidates.Count == 0)
        {
            return;
        }

        _oldMatches.Clear();
        _newMatches.Clear();
        SelectorMatcher.FilterMatching(e, _candidates, _prev, _oldMatches);
        SelectorMatcher.FilterMatching(e, _candidates, _cur, _newMatches);
        if (!SameMatches(_oldMatches, _newMatches))
        {
            AddAffected(e.Index);
        }
    }

    private static bool SameMatches(List<RuleSel> a, List<RuleSel> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!ReferenceEquals(a[i].Rule, b[i].Rule) || a[i].Sel != b[i].Sel)
            {
                return false;
            }
        }

        return true;
    }

    // The rules of one tree that style an element of another (:host(...), ::slotted(), ::part()) read state through the element's own chain, so their
    // matches are compared, under the old and the new state, for the elements they can style: hosts, slotted elements and elements with a part name.
    private int[]? _scopedCandidates;
    private readonly List<RuleSel> _scopedOld = [];
    private readonly List<RuleSel> _scopedNew = [];
    private readonly HashSet<int> _reachSeen = [];
    private readonly Stack<int> _reachPending = new();

    private void AddScopedAffected()
    {
        if (!_flat || !_engine.Db.HasDynamicScoped)
        {
            return;
        }

        foreach (int i in ScopedCandidates())
        {
            CompareScoped(i);
        }
    }

    private int[] ScopedCandidates()
    {
        if (_scopedCandidates is null)
        {
            var list = new List<int>();
            for (int i = 0; i < _a.Count; i++)
            {
                if (_a.Kind[i] == (byte)NodeKind.Element && (_a.Aux[i] >= 0 || _doc.Shadow.AssignedSlot(i) >= 0 || new Node(_doc, i).HasAttribute("part")))
                {
                    list.Add(i);
                }
            }

            _scopedCandidates = [.. list];
        }

        return _scopedCandidates;
    }

    private void CompareScoped(int i)
    {
        if (_affectedStamp[i] == _epoch)
        {
            return;
        }

        RestyleWork.Compared++;
        var e = new Node(_doc, i);
        _engine.ScopedMatches(e, _prev, _scopedOld, true);
        _engine.ScopedMatches(e, _cur, _scopedNew, true);
        if (!SameMatches(_scopedOld, _scopedNew))
        {
            AddAffected(i);
        }
    }

    // Where the :host, ::slotted() and ::part() rules read form state, seen from the element they style.
    [Flags]
    private enum ScopedReads
    {
        None = 0,

        // Some rule reads it, at least from the element itself.
        Self = 1,

        // From an ancestor, in the node trees or the flat tree (the slot, the host, what is above them).
        Above = 2,

        // From a sibling of the element or of an ancestor.
        Beside = 4,

        // From inside the element, an ancestor or (with Beside) their siblings, through :has().
        Within = 8,

        // A rule of the document, or :host-context(): ancestors outside every shadow tree are read too.
        Outside = 16,

        // Which elements the rules that read state can style.
        Hosts = 32,
        Slotted = 64,
        Parts = 128,
    }

    private const SelectorDependencies ChangeableFormState = SelectorDependencies.ScriptFormState | SelectorDependencies.HostState;

    private int _scopedReads = -1;
    private NodeSlots<int>? _markStamp;
    private NodeSlots<int>? _besideStamp;

    // Elements a walk of this change passed without finding anything, so that the next one stops there.
    private NodeSlots<int>? _cleanStamp;

    private ScopedReads ReadsOfScopedRules()
    {
        if (_scopedReads < 0)
        {
            ScopedReads reads = ScopedReads.None;
            RuleDatabase db = _engine.Db;
            foreach ((Dictionary<int, List<RuleSel>> map, ScopedReads styled) in (ReadOnlySpan<(Dictionary<int, List<RuleSel>>, ScopedReads)>)
                [(db.HostRules, ScopedReads.Hosts), (db.SlottedRules, ScopedReads.Slotted), (db.PartRules, ScopedReads.Parts)])
            {
                foreach (List<RuleSel> list in map.Values)
                {
                    foreach (RuleSel m in list)
                    {
                        ComplexSelector selector = m.Rule.Selectors!.Items[m.Sel];
                        if ((selector.Deps & ChangeableFormState) != 0)
                        {
                            reads |= styled | ReadsOf(selector, m.Rule.ScopeRoot < 0);
                        }
                    }
                }
            }

            _scopedReads = (int)reads;
        }

        return (ScopedReads)_scopedReads;
    }

    // Errs on the wide side: a reach too large only costs comparisons.
    private static ScopedReads ReadsOf(ComplexSelector selector, bool outerRule)
    {
        ScopedReads reads = ScopedReads.Self | (outerRule ? ScopedReads.Outside : ScopedReads.None);
        if (Array.Exists(selector.Combs, c => c is Combinator.NextSibling or Combinator.SubsequentSibling))
        {
            reads |= ScopedReads.Beside;
        }

        for (int j = 0; j < selector.Compounds.Length; j++)
        {
            Compound compound = selector.Compounds[j];
            bool subject = j == selector.Compounds.Length - 1;
            bool afterPart = false;
            foreach (Simple part in compound.Parts)
            {
                afterPart |= part.Scope == ScopeKind.Part;
                if ((part.Deps & ChangeableFormState) == 0)
                {
                    continue;
                }

                // The state is the element's own only in the argument of ::slotted(), after ::part() and on the :host subject.
                bool own = subject && (part.Scope == ScopeKind.Slotted || afterPart || (compound.Slotted is null && compound.Part is null));
                reads |= (own ? ScopedReads.None : ScopedReads.Above) | ReadsInside(part);
            }
        }

        return reads;
    }

    // What the arguments of a simple selector add: combinators, :has(), "of S" and :host-context() read other elements.
    private static ScopedReads ReadsInside(Simple simple)
    {
        ScopedReads reads = ScopedReads.None;
        var pending = new Stack<Simple>();
        pending.Push(simple);
        while (pending.TryPop(out Simple? s))
        {
            if (s.Scope == ScopeKind.HostContext)
            {
                reads |= ScopedReads.Above | ScopedReads.Outside;
            }

            if (s.Kind == SimpleKind.Logical && s.Logical == LogicalKind.Has)
            {
                reads |= ScopedReads.Above | ScopedReads.Within;
            }

            if (s.Sub is null)
            {
                continue;
            }

            if (s.Kind == SimpleKind.Nth)
            {
                reads |= ScopedReads.Above | ScopedReads.Beside;
            }

            foreach (ComplexSelector inner in s.Sub.Items)
            {
                foreach (Combinator c in inner.Combs)
                {
                    reads |= ScopedReads.Above | (c is Combinator.NextSibling or Combinator.SubsequentSibling ? ScopedReads.Beside : ScopedReads.None);
                }

                if (inner.IsRelative && inner.Leading is Combinator.NextSibling or Combinator.SubsequentSibling)
                {
                    reads |= ScopedReads.Beside;
                }

                foreach (Compound compound in inner.Compounds)
                {
                    foreach (Simple part in compound.Parts)
                    {
                        pending.Push(part);
                    }
                }
            }
        }

        return reads;
    }

    // Compares the scoped rules of the elements whose matches a change of the state of _formRoots can move, and of no others: typing in one field
    // of a page of components looks at that field.
    private void AddScopedFormAffected()
    {
        if (!_flat || !_engine.Db.HasDynamicScoped)
        {
            return;
        }

        ScopedReads reads = ReadsOfScopedRules();
        if (reads == ScopedReads.None)
        {
            return;
        }

        int[] candidates = ScopedCandidates();
        if ((reads & (ScopedReads.Above | ScopedReads.Beside | ScopedReads.Within)) == 0)
        {
            foreach (int x in _formRoots)
            {
                if (Array.BinarySearch(candidates, x) >= 0 && CanBeStyled(x, reads))
                {
                    CompareScoped(x);
                }
            }

            return;
        }

        // Marks the changed elements (with :has(), their ancestors too) and, for sibling combinators, the parents of the marked.
        NodeSlots<int> mark = _markStamp ??= new NodeSlots<int>(_queuedStamp.Length);
        NodeSlots<int> beside = _besideStamp ??= new NodeSlots<int>(_queuedStamp.Length);
        foreach (int x in _formRoots)
        {
            for (int i = x; i >= 0; i = _a.Parent[i])
            {
                if (_a.Kind[i] == (byte)NodeKind.ShadowRoot)
                {
                    i = _a.Aux[i];
                }

                mark[i] = _epoch;
                if (_a.Parent[i] is >= 0 and int parent)
                {
                    beside[parent] = _epoch;
                }

                if ((reads & ScopedReads.Within) == 0)
                {
                    break;
                }
            }
        }

        NodeSlots<int> clean = _cleanStamp ??= new NodeSlots<int>(_queuedStamp.Length);
        foreach (int c in candidates)
        {
            if (CanBeStyled(c, reads) && Reads(c, reads, mark, beside, clean))
            {
                CompareScoped(c);
            }
        }
    }

    // Whether one of the rules that read state can style the element at all: a :host rule styles hosts only, and so on.
    private bool CanBeStyled(int i, ScopedReads reads) =>
        ((reads & ScopedReads.Hosts) != 0 && _a.Aux[i] >= 0)
        || ((reads & ScopedReads.Slotted) != 0 && _doc.Shadow.AssignedSlot(i) >= 0)
        || ((reads & ScopedReads.Parts) != 0 && new Node(_doc, i).HasAttribute("part"));

    // Whether a rule styling the candidate can read one of the marked elements: walks the slots it goes through and the ancestors.
    private bool Reads(int candidate, ScopedReads reads, NodeSlots<int> mark, NodeSlots<int> beside, NodeSlots<int> clean)
    {
        _reachPending.Clear();
        _reachPending.Push(candidate);
        _reachSeen.Clear();
        while (_reachPending.TryPop(out int i))
        {
            if ((i != candidate && clean[i] == _epoch) || !_reachSeen.Add(i))
            {
                continue;
            }

            if (_a.Kind[i] == (byte)NodeKind.Element)
            {
                bool hit = mark[i] == _epoch || ((reads & ScopedReads.Beside) != 0 && _a.Parent[i] is >= 0 and int p && beside[p] == _epoch);
                // A rule of a shadow tree reads its own tree, the hosts and the element it styles, not the page around the outermost host.
                if (hit && (i == candidate || (reads & ScopedReads.Outside) != 0 || _a.Aux[i] >= 0 || _a.Kind[Node.RootIndex(_a, i)] == (byte)NodeKind.ShadowRoot))
                {
                    return true;
                }
            }

            if ((reads & ScopedReads.Above) == 0)
            {
                continue;
            }

            int parent = _a.Parent[i];
            if (parent >= 0 && _a.Kind[parent] == (byte)NodeKind.ShadowRoot)
            {
                parent = _a.Aux[parent];
            }

            if (parent >= 0 && _a.Kind[parent] == (byte)NodeKind.Element)
            {
                _reachPending.Push(parent);
            }

            if (_doc.Shadow.AssignedSlot(i) is >= 0 and int slot)
            {
                _reachPending.Push(slot);
            }
        }

        foreach (int i in _reachSeen)
        {
            clean[i] = _epoch;
        }

        return false;
    }

    // ---- recomputing the affected elements, parents first, and what inheritance carries below ----

    private void Restyle()
    {
        if (_affectedCount == 0)
        {
            return;
        }

        // Ancestors come first below, so what container queries find from here on stays true.
        _cur.Containers?.StylesChange();
        _queue.Clear();
        for (int i = 0; i < _affectedCount; i++)
        {
            int e = _affected[i];
            _queuedStamp[e] = _epoch;
            _queue.Enqueue(e, _depth[e]);
        }

        while (_queue.TryDequeue(out int idx, out int depth))
        {
            int p = _flat ? _doc.Shadow.FlatParent(_a, idx) : _a.Parent[idx];
            ComputedStyle? parent = p >= 0 && _a.Kind[p] == (byte)NodeKind.Element ? _styles[p] : null;
            // An element no rule match moved for only inherits something new: its winning declarations are the ones it has, so the
            // cascade is not run again, the shared style for them under the new parent is looked up. Where a container query above can
            // answer differently, its rules are matched again.
            RuleDatabase db = _engine.Db;
            bool queries = db.HasContainerRules && (db.HasContainerCustomReaders || (_queriesStamp is not null && p >= 0 && _queriesStamp[p] == _epoch));
            ComputedStyle? old = _styles[idx];
            ComputedStyle? fresh = _affectedStamp[idx] != _epoch && parent is not null && !queries && old is not null ? _engine.Reparent(old, parent, _cur) : null;
            if (fresh is null)
            {
                fresh = _engine.Compute(new Node(_doc, idx), parent, _cur, _staticMatches);
            }

            if (ReferenceEquals(fresh, _styles[idx]))
            {
                continue;
            }

            // A style that read env() is never shared, so a recompute makes a new object even when nothing it computes moved: keep the old one then.
            if (fresh.UsesEnvironment && _styles[idx] is { } kept && ReferenceEquals(kept.Parent, parent) && fresh.FastValueEquals(kept))
            {
                continue;
            }

            if (db.HasContainerRules && (queries || old is null || DocumentStyles.MovesContainerQueries(old, fresh, p < 0 || _a.Kind[p] != (byte)NodeKind.Element)))
            {
                (_queriesStamp ??= new NodeSlots<int>(_queuedStamp.Length))[idx] = _epoch;
            }

            _styles[idx] = fresh;
            _generation++;
            _replacedSinceLast[idx >> 6] |= 1UL << idx;
            _replacedEver[idx >> 6] |= 1UL << idx;
            if (_changedCount == _changed.Length)
            {
                Array.Resize(ref _changed, _changed.Length * 2);
            }

            _changed[_changedCount++] = idx;
            for (int c = _flat ? _doc.Shadow.FlatFirstChild(_a, idx) : _a.First[idx]; c >= 0; c = _flat ? _doc.Shadow.FlatNextSibling(_a, c) : _a.Next[c])
            {
                if (_a.Kind[c] == (byte)NodeKind.Element && _queuedStamp[c] != _epoch)
                {
                    _queuedStamp[c] = _epoch;
                    _queue.Enqueue(c, depth + 1);
                }
            }
        }

        _changed.AsSpan(0, _changedCount).Sort();
    }
}

/// <summary>The outcome of <see cref="LiveDocumentStyles.Rebase"/>.</summary>
/// <param name="Styles">The live styles of the new snapshot.</param>
/// <param name="ClearedContexts">The interaction contexts of the previous live styles that pointed at a node the new snapshot does not have, and are now none. Blur and focus events, and what to focus instead, are the caller's.</param>
public sealed record RebaseResult(LiveDocumentStyles Styles, InteractionContexts ClearedContexts);
