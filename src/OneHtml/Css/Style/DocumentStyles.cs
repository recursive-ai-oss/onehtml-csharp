using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>A generated box that CSS styles through a pseudo-element.</summary>
public enum PseudoElementKind : byte
{
    /// <summary><c>::before</c>.</summary>
    Before = 0,

    /// <summary><c>::after</c>.</summary>
    After = 1,

    /// <summary><c>::marker</c>.</summary>
    Marker = 2,

    /// <summary><c>::selection</c>, the highlight of selected content (CSS Pseudo-Elements 4 section 3). Only the highlight properties apply; see <see cref="DocumentStyles.GetPseudoStyle(Node, PseudoElementKind)"/>.</summary>
    Selection = 3,

    /// <summary><c>::placeholder</c>, the placeholder text of an <c>input</c> or <c>textarea</c> that has a <c>placeholder</c> attribute.</summary>
    Placeholder = 4,

    /// <summary><c>::slider-thumb</c> (Chrome: <c>::-webkit-slider-thumb</c>, Firefox: <c>::-moz-range-thumb</c>), the handle of an <c>input type=range</c>.</summary>
    SliderThumb = 5,

    /// <summary><c>::slider-track</c> (Chrome: <c>::-webkit-slider-runnable-track</c>, Firefox: <c>::-moz-range-track</c>), the track of an <c>input type=range</c>.</summary>
    SliderTrack = 6,

    /// <summary><c>::slider-fill</c> (Firefox: <c>::-moz-range-progress</c>), the part of the track before the thumb of an <c>input type=range</c>.</summary>
    SliderFill = 7,

    /// <summary><c>::first-line</c>, the first formatted line of a block container (CSS Pseudo-Elements 4 section 2.1). Only the properties that apply to the line are kept (fonts, color, backgrounds, text spacing and decoration); the extent of the line is layout's.</summary>
    FirstLine = 8,

    /// <summary><c>::first-letter</c>, the first letter of a block container's first line (CSS Pseudo-Elements 4 section 2.2). The properties of <see cref="FirstLine"/> plus margins, padding, borders, <c>float</c> and <c>initial-letter</c>; the letter itself is layout's.</summary>
    FirstLetter = 9,

    /// <summary><c>::scroll-marker-group</c> (CSS Overflow 5), the container of the scroll markers of a scroll container. A regular generated box: its style exists when a rule styles it.</summary>
    ScrollMarkerGroup = 10,

    /// <summary><c>::spelling-error</c> (CSS Pseudo-Elements 4 section 3), the highlight of text the user agent marked as misspelled. A highlight pseudo-element, like <see cref="Selection"/>.</summary>
    SpellingError = 11,

    /// <summary><c>::grammar-error</c> (CSS Pseudo-Elements 4 section 3), the highlight of text the user agent marked as ungrammatical. A highlight pseudo-element, like <see cref="Selection"/>.</summary>
    GrammarError = 12,

    /// <summary><c>::file-selector-button</c> (CSS Pseudo-Elements 4 section 5), the button of an <c>input type=file</c>; null for any other element.</summary>
    FileSelectorButton = 13,

    /// <summary><c>::scroll-button(up)</c> (CSS Overflow 5). A rule written <c>::scroll-button(*)</c> styles every direction.</summary>
    ScrollButtonUp = 14,

    /// <summary><c>::scroll-button(down)</c>.</summary>
    ScrollButtonDown = 15,

    /// <summary><c>::scroll-button(left)</c>.</summary>
    ScrollButtonLeft = 16,

    /// <summary><c>::scroll-button(right)</c>.</summary>
    ScrollButtonRight = 17,

    /// <summary><c>::scroll-button(block-start)</c>.</summary>
    ScrollButtonBlockStart = 18,

    /// <summary><c>::scroll-button(block-end)</c>.</summary>
    ScrollButtonBlockEnd = 19,

    /// <summary><c>::scroll-button(inline-start)</c>.</summary>
    ScrollButtonInlineStart = 20,

    /// <summary><c>::scroll-button(inline-end)</c>.</summary>
    ScrollButtonInlineEnd = 21,

    /// <summary><c>::scroll-button(prev)</c>.</summary>
    ScrollButtonPrev = 22,

    /// <summary><c>::scroll-button(next)</c>.</summary>
    ScrollButtonNext = 23,

    /// <summary>
    /// <c>::details-content</c> (CSS Pseudo-Elements 4 section 4.3), the box that holds a <c>details</c> element's content after its first <c>summary</c>. Served for
    /// <c>details</c> elements; the content's text inherits from it. A rule written <c>::slotted(*)::details-content</c> or
    /// <c>::part(x)::details-content</c> styles it for slotted or exported elements.
    /// </summary>
    DetailsContent = 24,

    /// <summary>
    /// <c>::backdrop</c> (CSS Positioned Layout 4 section 5.2, Fullscreen), the box painted just below an element in the top layer: a <c>dialog</c> shown modally, a
    /// popover that is showing, or a fullscreen element. Served only while the element is in the top layer according to the form state the
    /// <see cref="StyleContext"/> or live state carries (<see cref="FormStateOverrides.WithPopoverOpen"/>, <see cref="FormStateOverrides.WithModal"/>, <see cref="FormStateOverrides.WithFullscreen"/>); null otherwise.
    /// It inherits from the originating element, as the current specification text says.
    /// </summary>
    Backdrop = 25,

    /// <summary>
    /// <c>::before::marker</c> (CSS Pseudo-Elements 4 section 4.2), the marker of the <c>::before</c> box when that box is a list item. Served when the
    /// element has a <see cref="Before"/> style and a rule styles the nested marker; it inherits from the <c>::before</c> style. Null otherwise.
    /// </summary>
    BeforeMarker = 26,

    /// <summary><c>::after::marker</c>, the marker of the <c>::after</c> box when that box is a list item. Like <see cref="BeforeMarker"/>, inheriting from the <c>::after</c> style.</summary>
    AfterMarker = 27,

    /// <summary>
    /// <c>::scroll-marker</c> (CSS Overflow 5 section 3.3), the marker a scroll target gets in the <c>::scroll-marker-group</c> of its scroll container. A generated
    /// box like <see cref="Before"/>: its style exists when a rule styles it, and the box exists only if its <see cref="ComputedStyle.Content"/> is neither
    /// <c>normal</c> nor <c>none</c>. It inherits from the originating element. A rule such as <c>::scroll-marker:target-current</c> reads
    /// <see cref="StyleContext.TargetCurrent"/>.
    /// </summary>
    ScrollMarker = 28,

    /// <summary>
    /// <c>::column</c> (CSS Multicol 2), the columns of a multicol container. Columns are made by layout, so there is one style per multicol element, shared by
    /// all its columns; it inherits from the element. Its box always exists when a rule styles it.
    /// </summary>
    Column = 29,

    /// <summary>
    /// <c>::column::scroll-marker</c> (CSS Multicol 2), the scroll marker of a column of a multicol container (one style per multicol element). Like <see cref="ScrollMarker"/>,
    /// the box exists only if <see cref="ComputedStyle.Content"/> is neither <c>normal</c> nor <c>none</c>. It inherits from the <see cref="Column"/> style, or from the element when no
    /// rule styles <c>::column</c>.
    /// </summary>
    ColumnScrollMarker = 30,

    /// <summary><c>::column::scroll-marker-group</c> (CSS Multicol 2), the group of the column scroll markers of a multicol container. Inherits like <see cref="ColumnScrollMarker"/>.</summary>
    ColumnScrollMarkerGroup = 31,

    /// <summary>
    /// <c>::-webkit-scrollbar</c>, the scrollbar of a scroll container (non-standard; Chrome's behaviour). Like the other scrollbar pseudo-elements it
    /// may be asked of any element, inherits from that element, and has a style only when a rule styles it. One element has several scrollbar boxes that
    /// differ by orientation, position and pointer state, which <see cref="DocumentStyles.GetPseudoStyle(Node, PseudoElementKind, ScrollbarState)"/> takes.
    /// </summary>
    WebkitScrollbar = 32,

    /// <summary><c>::-webkit-scrollbar-thumb</c>, the draggable part of the track.</summary>
    WebkitScrollbarThumb = 33,

    /// <summary><c>::-webkit-scrollbar-track</c>, the track.</summary>
    WebkitScrollbarTrack = 34,

    /// <summary><c>::-webkit-scrollbar-track-piece</c>, the part of the track on one side of the thumb.</summary>
    WebkitScrollbarTrackPiece = 35,

    /// <summary><c>::-webkit-scrollbar-button</c>, a button at an end of the scrollbar.</summary>
    WebkitScrollbarButton = 36,

    /// <summary><c>::-webkit-scrollbar-corner</c>, the square where the two scrollbars meet.</summary>
    WebkitScrollbarCorner = 37,

    /// <summary><c>::-webkit-resizer</c>, the drag handle of a resizable element.</summary>
    WebkitResizer = 38,

    /// <summary>
    /// <c>::-webkit-color-swatch-wrapper</c> (Chrome), the box inside an <c>input type=color</c> that holds the swatch; null for any other element.
    /// </summary>
    WebkitColorSwatchWrapper = 39,

    /// <summary>
    /// <c>::-webkit-color-swatch</c> (Chrome), the box of an <c>input type=color</c> that shows the value's color; null for any other element. It inherits from
    /// <see cref="WebkitColorSwatchWrapper"/>, and its <c>background-color</c> is the input's value unless an author declaration is <c>!important</c>.
    /// </summary>
    WebkitColorSwatch = 40,

    /// <summary><c>::-webkit-inner-spin-button</c> (Chrome), the arrows of an <c>input type=number</c>; null for any other element.</summary>
    WebkitInnerSpinButton = 41,

    /// <summary>
    /// <c>::-webkit-search-cancel-button</c> (Chrome), the button that clears an <c>input type=search</c>; null for any other element. While the value is empty
    /// its <c>opacity</c> is 0 and its <c>pointer-events</c> are none, whatever normal author declarations say.
    /// </summary>
    WebkitSearchCancelButton = 42,
}

/// <summary>Why a restyle recomputed every style instead of only those a change could reach.</summary>
public enum FullRecomputeReason
{
    /// <summary>It did not: the change was applied incrementally.</summary>
    None,

    /// <summary>The tree has another shape and <see cref="StyleChange.OldToNew"/> was not given, so no element can be matched with its old style.</summary>
    NoNodeMap,

    /// <summary>The document went into or out of quirks mode, which changes how selectors and values are read everywhere.</summary>
    QuirksModeChanged,

    /// <summary>
    /// The <c>@layer</c> order of the document's sheets, or of a shadow tree that is still there, changed (CSS Cascade 5 section 6.4). No longer
    /// reported: such a change restyles in place and lists the elements that differ.
    /// </summary>
    LayerOrderChanged,

    /// <summary>
    /// A custom property registration (<c>@property</c>) was added, removed or changed (CSS Properties and Values API 1). No longer reported:
    /// such a change restyles in place and lists every element.
    /// </summary>
    RegisteredPropertiesChanged,

    /// <summary>The old or the new styles passed <see cref="StyleSourceOptions.MaxMatchSteps"/>, so none are kept.</summary>
    MatchLimit,
}

/// <summary>The outcome of <see cref="DocumentStyles.Restyle"/>.</summary>
/// <param name="Styles">The styles of the new document.</param>
/// <param name="RestyledElements">The indices (<see cref="Node.Index"/>) of the elements whose style object was replaced, ascending. The list may name an element whose values are the same, such as a form control whose <c>::placeholder</c> may differ. Empty after a full recompute, which replaces everything.</param>
/// <param name="FullRecompute">True when the change could not be applied incrementally (the tree shape differs) and every style is computed afresh.</param>
/// <param name="PseudoElementsMayDiffer">The indices of the elements whose <c>::before</c>, <c>::after</c> or <c>::marker</c> style may differ from the old document's, ascending: a superset of <paramref name="RestyledElements"/> that adds the elements whose pseudo-element rules match differently (an attribute, class or id change reaching a selector before the pseudo-element, a shape change, an added, removed or edited rule). Without any pseudo-element rule it is just the changed elements; after a full recompute it is empty.</param>
public sealed record RestyleResult(DocumentStyles Styles, IReadOnlyList<int> RestyledElements, bool FullRecompute, IReadOnlyList<int>? PseudoElementsMayDiffer = null)
{
    internal IReadOnlyList<(int Index, FormStateKind Kind)>? EndedStates { get; init; }

    // Set on the result for a snapshot that is the one the styles are of.
    internal bool IsUnchanged { get; init; }

    /// <summary>
    /// The indices, ascending, of elements in <see cref="RestyledElements"/> whose old and new styles differ at most in custom properties: every other
    /// property computes to the same value and is specified the same way, so a renderer can leave what it made from them. An element in which nothing
    /// differs at all, restyled only because its parent's style object is new, is listed too. The parent itself may have
    /// changed: what a renderer derives from both, such as the blockified display of a flex item, it has to look at again. It has to take the new style
    /// object from <see cref="Styles"/>, and look again at whatever it reads from custom properties itself (<c>var()</c> in keyframes among it) and at
    /// the pseudo-element styles (<see cref="PseudoElementsMayDiffer"/>). The list may be incomplete, and is empty after a full recompute: an element of <see cref="RestyledElements"/> that is not listed may differ in anything.
    /// </summary>
    public IReadOnlyList<int> CustomPropertiesOnly { get; init; } = [];

    /// <summary>Why <see cref="FullRecompute"/> is true; <see cref="FullRecomputeReason.None"/> otherwise.</summary>
    public FullRecomputeReason Reason { get; init; }

    /// <summary>
    /// The <c>@keyframes</c> names whose winning rule differs from the old styles': added, removed, or with other text, ascending (ordinal). A rule that moved
    /// without changing its text is not listed. Elements that use such a name keep their computed style, so they are not in <see cref="RestyledElements"/>: read
    /// <see cref="DocumentStyles.GetAnimationKeyframes"/> again for them. Empty when no keyframes changed.
    /// </summary>
    public IReadOnlyList<string> ChangedKeyframes { get; init; } = [];

    /// <summary>
    /// The interaction contexts (focus, hover, active, target) of the old styles that pointed at a node the new document does not have, and so are
    /// none in <see cref="DocumentStyles.Context"/> of <see cref="Styles"/>. What to focus instead, and any blur or focus events, are the caller's.
    /// </summary>
    public InteractionContexts ClearedContexts { get; init; }
}

/// <summary>
/// The computed styles of a document under a <see cref="StyleContext"/>: the cascade (CSS Cascade 5) run over the
/// user-agent sheet, user sheets, <c>style</c> and <c>link</c> elements and <c>style=""</c> attributes. Styles are computed
/// per element on first request (parents first) and shared between elements that cascade to the same values.
/// Thread-safe for reading.
/// </summary>
/// <remarks>
/// <see cref="WithContext"/> and <see cref="Restyle"/> return a view that shares this object's styles and recomputes only
/// the elements the change can reach. See <c>docs/cascade.md</c>.
/// </remarks>
public sealed partial class DocumentStyles
{
    private readonly Document _doc;
    private readonly StyleContext _context;
    private readonly StyleSourceOptions _options;
    private readonly StyleEngine _engine;

    // The rules behind these styles, for the tests of what a gather takes over.
    internal RuleDatabase Database => _engine.Db;
    private readonly SelectorMatchOptions _match;
    private NodeSlots<ComputedStyle?>? _styles;
    private DocumentStyles? _fallback;
    private Dictionary<int, ComputedStyle>? _overlay;

    // ChangedElements of a view whose overlay has been merged with the ones below it.
    private int[]? _changed;

    // See CustomPropertiesOnly.
    private int[]? _customOnly;
    // Pseudo-element styles that a derived view can start with (see CarryPseudoStyles), and those only this view can use.
    private PseudoStyleCache _pseudo = new();
    private PseudoStyleCache? _pseudoLocal;

    // Scrollbar boxes asked for with a state; the stateless ones are in _pseudo.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<(long, ScrollbarState), ComputedStyle?> _scrollbars = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<long, ComputedStyle?> _highlights = new();
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> _highlightNames = new(StringComparer.Ordinal);

    private DocumentStyles(Document doc, StyleContext context, StyleSourceOptions options, StyleEngine engine, DocumentStyles? fallback)
    {
        _doc = doc;
        _context = context;
        _options = options;
        _engine = engine;
        _fallback = fallback;
        _formAttributed = ReferenceEquals(fallback?._doc, doc) ? fallback!._formAttributed : null;
        _match = new SelectorMatchOptions
        {
            Scope = doc.DocumentElement,
            State = context.ToInteractionState(),
            BulkCache = engine.UsesBulkCaches ? new SelectorBulkCache() : null,
            Containers = engine.Db.HasContainerRules || !context.ContainerSizes.IsEmpty ? new ContainerEnv(doc, context.ContainerSizes, StyleOf) : null,
            Environment = context.Environment,
            TreeMap = engine.FrameOf(doc) is { } frame ? new ScopeMap(frame, engine.Db) : null,
        };
        if (options.MaxMatchSteps is { } steps)
        {
            _match.Budget = new MatchBudget(steps, options.MatchLimitBehavior == MatchLimitBehavior.Throw);
            if (_match.BulkCache is { } counting)
            {
                counting.Logical.Counting = true;
            }
        }

        if (fallback is null)
        {
            _styles = new NodeSlots<ComputedStyle?>(doc.NodeCount);
        }
        else
        {
            _overlay = [];
        }
    }

    /// <summary>The document.</summary>
    public Document Document => _doc;

    /// <summary>
    /// The <c>@keyframes</c> rule that wins for <paramref name="name"/> (case-sensitive; a string and an identifier name the same rule), or null. See <see cref="KeyframesRule"/>
    /// for what wins. Rules inside a <c>@media</c> or <c>@supports</c> that does not apply under the <see cref="Context"/> do not exist.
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

    /// <summary>
    /// The effective <c>@counter-style</c> rules of the tree that holds <paramref name="scope"/> (CSS Counter Styles 3 section 3), in cascade order (origin, layer, source order of the
    /// winning rule). For the document tree that is the document's rules; for a shadow tree, its own rules and those of the trees around it that it does not shadow
    /// (counter-style names are tree-scoped). One rule per name, and only rules that define a counter style; see <see cref="CounterStyleRule"/>. A rule inside an
    /// <c>@media</c>, <c>@supports</c> or <c>@layer</c> block takes part exactly when the block applies under the <see cref="Context"/>.
    /// </summary>
    /// <param name="scope">Any node of the tree; the null node means the document tree.</param>
    /// <exception cref="ArgumentException">The node belongs to another document.</exception>
    public IReadOnlyList<CounterStyleRule> GetCounterStyleRules(Node scope = default) => _engine.Db.CounterStylesIn(CounterScope(scope));

    /// <summary>The rule a counter-style name written in the tree that holds <paramref name="scope"/> refers to, or null (names are case-sensitive, and tree-scoped as in <see cref="GetCounterStyleRules"/>).</summary>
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

        int root = Node.RootIndex(_doc.Arena, scope.Index);
        return _doc.Arena.Kind[root] != (byte)NodeKind.ShadowRoot ? -1 : _engine.FrameOf(_doc) is { } frame ? frame.KeyOf(root) : root;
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

    internal StyleSourceOptions SourceOptions => _options;

    internal StyleEngine Engine => _engine;

    /// <summary>The context the styles were computed under.</summary>
    public StyleContext Context => _context;

    /// <summary>The sheets taken into the cascade, in cascade order: user agent, user, then author sheets in document order (imports follow their importer).</summary>
    public IReadOnlyList<StyleSheetInfo> Sheets => _engine.Db.Sheets;

    /// <summary>What could not be gathered: missing sheets, import cycles, skipped rules, dropped selectors (at most 256 are kept).</summary>
    public IReadOnlyList<StyleDiagnostic> Diagnostics => !MatchLimitExceeded ? _engine.Db.Diagnostics
        : [.. _engine.Db.Diagnostics, new StyleDiagnostic(StyleDiagnosticKind.LimitExceeded,
            "Applying the style rules would take more than " + _options.MaxMatchSteps?.ToString(System.Globalization.CultureInfo.InvariantCulture) + " match steps.")];

    /// <summary>
    /// True once computing these styles would have passed <see cref="StyleSourceOptions.MaxMatchSteps"/>, so that an element was left
    /// without author and user rules, or a call threw (<see cref="StyleSourceOptions.MatchLimitBehavior"/>). Styles are computed on
    /// first request, so call <see cref="ComputeAll"/> before reading this to learn it for the whole document.
    /// </summary>
    public bool MatchLimitExceeded => ExceededBudget() is not null;

    private MatchBudget? ExceededBudget()
    {
        for (DocumentStyles? v = this; v is not null; v = v._fallback)
        {
            if (v._match.Budget is { Exceeded: true } budget)
            {
                return budget;
            }
        }

        return null;
    }

    // The count a live view goes on from: the one that ran out, which knows what kept its rules, else this view's.
    internal MatchBudget? Budget => ExceededBudget() ?? _match.Budget;

    // What the count of this view stands at, for the tests.
    internal long MatchSteps => _match.Budget?.Spent ?? 0;

    /// <summary>True when a rule that styles <c>::before</c>, <c>::after</c> or <c>::marker</c> reads an interaction state (<c>:hover</c>, <c>:focus</c>, …), so a change of <see cref="StyleContext"/> can change generated content that <see cref="ChangedElements"/> does not list.</summary>
    public bool HasInteractivePseudoElementRules => _engine.Db.PseudoElementDynamic;

    /// <summary>The number of style rules (nested rules and declaration runs counted separately) in the cascade.</summary>
    public int RuleCount => _engine.Db.Rules.Count;

    /// <summary>The number of distinct style objects built so far, across this view and the ones it shares an engine with.</summary>
    public int DistinctStyleCount => _engine.StyleCount;

    /// <summary>For a view made by <see cref="WithContext"/> or <see cref="Restyle"/>: the indices of the elements whose style differs from the view it was made from, ascending. Empty for a fresh view.</summary>
    public IReadOnlyList<int> ChangedElements
    {
        get
        {
            if (_changed is not null)
            {
                // A list, as for a view that was not merged, and a new one each time: the caller may change it.
                return new List<int>(_changed);
            }

            if (_overlay is null)
            {
                return [];
            }

            var l = new List<int>(_overlay.Keys);
            l.Sort();
            return l;
        }
    }

    /// <summary>
    /// For a view made by <see cref="WithContext"/> with a context that differs only in <see cref="StyleContext.RegisteredProperties"/>: the indices,
    /// ascending, of the elements in <see cref="ChangedElements"/> whose old and new styles differ at most in custom properties, by the rules of
    /// <see cref="RestyleResult.CustomPropertiesOnly"/>: every other property computes to the same value and is specified the same way. A renderer
    /// takes the new style object for each, and looks again at whatever it reads from custom properties itself (<c>var()</c> in keyframes among it) and
    /// at the pseudo-element styles, any of which may differ. The list may be incomplete: an element of <see cref="ChangedElements"/> that is not
    /// listed may differ in anything. Empty for every other view.
    /// </summary>
    public IReadOnlyList<int> CustomPropertiesOnly => _customOnly is null ? [] : (int[])_customOnly.Clone();

    /// <summary>Gathers the style sources of a document and prepares the cascade. No element style is computed yet.</summary>
    /// <param name="document">The document.</param>
    /// <param name="context">The media features and interaction state; <see cref="StyleContext.Default"/> when null. Node handles in it must belong to <paramref name="document"/>.</param>
    /// <param name="options">Where linked sheets come from and the bounds; defaults when null (no resolver, so linked sheets are reported missing).</param>
    /// <param name="cancellationToken">Cancels the gathering.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is null.</exception>
    /// <exception cref="ArgumentException">The context names a node of another document.</exception>
    /// <exception cref="OperationCanceledException">Cancelled.</exception>
    public static DocumentStyles Create(Document document, StyleContext? context = null, StyleSourceOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        context ??= StyleContext.Default;
        options ??= new StyleSourceOptions();
        CheckContext(document, context);
        RuleDatabase db = new RuleGatherer(document, context, options, cancellationToken).Build();
        return new DocumentStyles(document, context, options, new StyleEngine(document, context, db, options), null);
    }

    private static void CheckContext(Document document, StyleContext context)
    {
        if (context.HasFormState && !context.FormState.BelongsTo(document))
        {
            throw new ArgumentException("The style context's form state names an element of another document.", nameof(context));
        }

        if (!context.ContainerSizes.IsEmpty && !ReferenceEquals(context.ContainerSizes.Document, document))
        {
            throw new ArgumentException("The style context's container sizes name elements of another document.", nameof(context));
        }

        foreach (Node n in new[] { context.Focus, context.Hover, context.Active, context.Target, context.TargetCurrent }.Concat(context.TargetCurrentSet).Concat(context.DisabledScrollButtons.Select(p => p.Element)))
        {
            if (!n.IsNull && (!ReferenceEquals(n.Document, document) || !n.IsElement))
            {
                throw new ArgumentException("The style context names a node that is not an element of the document.", nameof(context));
            }
        }
    }

    /// <summary>The computed style of an element, computing it (and its ancestors') on first use.</summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    public ComputedStyle GetStyle(Node element)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, _doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this document.", nameof(element));
        }

        return StyleOf(element.Index);
    }

    /// <summary>
    /// The properties whose <c>:visited</c> values take effect: the color-type ones (HTML Standard 4.16.3 and Selectors 4 section 8.3). Everything else a
    /// <c>:visited</c> rule sets is for layout and so is never read from <see cref="GetVisitedStyle"/>.
    /// </summary>
    public static IReadOnlyList<string> VisitedColorProperties { get; } =
    [
        "color", "background-color", "border-top-color", "border-right-color", "border-bottom-color", "border-left-color",
        "border-block-start-color", "border-block-end-color", "border-inline-start-color", "border-inline-end-color",
        "outline-color", "column-rule-color", "text-decoration-color", "text-emphasis-color", "caret-color", "fill", "stroke",
    ];

    private DocumentStyles? _visitedPass;

    private Lock[]? _gates;

    /// <summary>
    /// The style the element paints its colors with, where <see cref="StyleContext.VisitedLinks"/> says which links are visited: links the host accepts
    /// match <c>:visited</c> and not <c>:link</c>, and a descendant of one inherits its colors. Read only the properties in <see cref="VisitedColorProperties"/>
    /// from the result; layout and every other property come from <see cref="GetStyle(Node)"/>, which answers as if no link were visited, as does every
    /// selector match, so neither a script's <c>getComputedStyle</c> nor a selector can reveal the history. Without a visited-link function this is
    /// <see cref="GetStyle(Node)"/>. The second cascade is made on first use and kept with this object.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    public ComputedStyle GetVisitedStyle(Node element)
    {
        if (_context.VisitedLinks is null)
        {
            return GetStyle(element);
        }

        DocumentStyles pass = _visitedPass ??= Create(_doc, _context with { VisitedPass = true }, _options);
        return pass.GetStyle(element);
    }

    /// <summary>
    /// The computed style of an element when the caller supplies values for some custom properties (see <see cref="CustomPropertyOverrides"/>):
    /// animated values that sit in the animation origin of the cascade, so <c>var()</c> in standard properties, registered-property computation and
    /// inheritance into descendants all follow them. Elements the overrides do not reach (not an overridden element and not below one) return the
    /// plain style. With <see langword="null"/> or an empty set this is <see cref="GetStyle(Node)"/>.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="overrides">The overrides, made for elements of this document; null for none.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document, or the overrides name elements of another document.</exception>
    public ComputedStyle GetStyle(Node element, CustomPropertyOverrides? overrides)
    {
        ComputedStyle plain = GetStyle(element);
        if (overrides is null || overrides.Count == 0)
        {
            return plain;
        }

        return overrides.Resolve(this, 0, _doc, _engine, _match, null, _styleOf ??= StyleOf, element.Index);
    }

    private Func<int, ComputedStyle>? _styleOf;
    private Func<Node, CustomPropertyOverrides, ComputedStyle>? _styleWith;

    /// <summary>
    /// Writes into <paramref name="scratch"/> what the custom property overrides of <paramref name="element"/> change: the values of the overridden custom
    /// properties, and every standard property that reads one through <c>var()</c> or inherits such a value, for the element and the descendants that
    /// inherit it (in document order). It equals what <see cref="GetStyle(Node, CustomPropertyOverrides?)"/> gives, found without building a
    /// <see cref="ComputedStyle"/> per element.
    /// <para>
    /// <b>The allocation-free path</b> applies when every override of the element is typed (<see cref="CustomPropertyOverrides.SetTyped"/>) for a registered
    /// property of a typed syntax (<c>&lt;number&gt;</c>, <c>&lt;integer&gt;</c>, <c>&lt;length&gt;</c>, <c>&lt;percentage&gt;</c>, <c>&lt;length-percentage&gt;</c> or
    /// <c>&lt;color&gt;</c>; a colour made by <c>rgb()</c> or hex), no ancestor and no descendant has overrides of its own, the document has no shadow roots, and
    /// every declaration that reads the property is exactly <c>var(--name)</c> (a fallback is allowed) in a longhand that accepts the value whatever its
    /// magnitude. After the buffers and the per-declaration caches are warm (a few calls), a call allocates nothing. Any element for which that does not hold
    /// is computed by the ordinary cascade and its changed values are written as text (<see cref="ResolvedValue.HasTypedValue"/> is false); the result is
    /// the same, only the cost differs.
    /// </para>
    /// <para>
    /// Only the overrides set on <paramref name="element"/> itself are resolved: to read a descendant's own overrides, call again with that element. An element
    /// without overrides gives an empty result. Values the overrides do not change are not written (read them from <see cref="GetStyle(Node)"/>), except
    /// that an overridden custom property is always written for the element, even when it equals the plain value.
    /// </para>
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="overrides">The overrides, made for elements of this document.</param>
    /// <param name="scratch">The caller's storage; it receives the result and is reused by the next call.</param>
    /// <exception cref="ArgumentNullException"><paramref name="overrides"/> or <paramref name="scratch"/> is null.</exception>
    /// <exception cref="ArgumentException">The node is not an element of this document, or the overrides name elements of another document.</exception>
    public void ResolveInto(Node element, CustomPropertyOverrides overrides, StyleScratch scratch) =>
        TypedOverrideResolver.Resolve(_doc, _engine, _styleOf ??= StyleOf, _styleWith ??= (n, o) => GetStyle(n, o), element, overrides, scratch);

    /// <summary>
    /// The computed style of a generated box of an element (CSS Pseudo-Elements 4): <c>::before</c>, <c>::after</c>,
    /// <c>::marker</c>, <c>::selection</c> or <c>::placeholder</c>. It inherits from the element's style. The result is
    /// <see langword="null"/> when no rule styles that pseudo-element, which also means no box is generated for <c>::before</c> and
    /// <c>::after</c>; when a style is returned the box exists only if its <see cref="ComputedStyle.Content"/> is neither <c>normal</c>
    /// nor <c>none</c> (<c>::marker</c> is generated by list items regardless). Thread-safe; computed on first use and cached.
    /// <para>
    /// <c>::selection</c> is a highlight pseudo-element: only <c>color</c>, <c>background-color</c>, the <c>text-decoration-*</c> longhands
    /// that colour and shape the line, <c>text-underline-offset</c>, <c>text-shadow</c>, <c>fill</c>, <c>stroke</c>, <c>stroke-width</c> and custom
    /// properties apply, and they inherit from the highlight style of the parent element when that has one (highlight inheritance); the
    /// style exists for an element when a rule matches it or any ancestor. The other properties are the originating element's.
    /// <c>::placeholder</c> exists for an <c>input</c> of a text-like type or a <c>textarea</c> with a non-empty <c>placeholder</c>
    /// attribute, null for any other element; its user-agent style (grey <c>color</c>, <c>pointer-events: none</c>, <c>display: none</c>
    /// while a value hides the placeholder) wins over author <c>display</c>, <c>line-height</c> and <c>pointer-events</c>.
    /// The <c>-webkit-</c> parts of the color, number and search inputs are null on other elements. See <c>docs/cascade.md</c>.
    /// </para>
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="kind">Which pseudo-element.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    public ComputedStyle? GetPseudoStyle(Node element, PseudoElementKind kind)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, _doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this document.", nameof(element));
        }

        if (_engine.NoRuleStyles(kind) || PseudoNames.IsMissingBox(element, kind) || (kind == PseudoElementKind.Backdrop && !PseudoNames.InTopLayer(element, _match)))
        {
            return null;
        }

        string name = PseudoNames.Of(kind);
        long key = PseudoNames.Key(element.Index, kind);
        if (_pseudo.TryGetValue(key, out ComputedStyle? cached) || (Volatile.Read(ref _pseudoLocal) is { } own && own.TryGetValue(key, out cached)))
        {
            return cached;
        }

        ComputedStyle? built;
        bool contextual = true;
        if (PseudoNames.IsHighlight(kind))
        {
            built = _engine.ComputeHighlight(element, kind, StyleOf, LocalPseudo(), _match);
        }
        else
        {
            // The thumb and the fill sit inside the track, so they inherit from the track's style rather than the input's.
            // The marker of a generated box inherits from that box.
            ComputedStyle? parent = kind is PseudoElementKind.SliderThumb or PseudoElementKind.SliderFill
                ? GetPseudoStyle(element, PseudoElementKind.SliderTrack) ?? StyleOf(element.Index)
                : kind is PseudoElementKind.WebkitColorSwatch
                    ? GetPseudoStyle(element, PseudoElementKind.WebkitColorSwatchWrapper) ?? StyleOf(element.Index)
                : kind is PseudoElementKind.BeforeMarker or PseudoElementKind.AfterMarker
                    ? GetPseudoStyle(element, kind == PseudoElementKind.BeforeMarker ? PseudoElementKind.Before : PseudoElementKind.After)
                    : kind is PseudoElementKind.ColumnScrollMarker or PseudoElementKind.ColumnScrollMarkerGroup
                        ? GetPseudoStyle(element, PseudoElementKind.Column) ?? StyleOf(element.Index)
                        : StyleOf(element.Index);
            built = parent is null ? null : _engine.ComputePseudo(element, name, parent, _match, false, null, false, out contextual);
        }

        return (!contextual && PseudoNames.CarriesOver(kind) ? _pseudo : LocalPseudo()).GetOrAdd(key, built);
    }

    private PseudoStyleCache LocalPseudo() => LazyInitializer.EnsureInitialized(ref _pseudoLocal)!;

    /// <summary>
    /// Whether the element generates a <c>::before</c> or <c>::after</c> box: whether <see cref="GetPseudoStyle(Node, PseudoElementKind)"/> gives a
    /// style whose <see cref="ComputedStyle.Content"/> is neither <c>normal</c> nor <c>none</c>. When no matching rule declares <c>content</c>
    /// the answer is found without computing that style, so ask this before asking for the style: most pages match many elements with
    /// <c>*, ::before, ::after</c> and give few of them a box. When the answer is true the style is computed and kept, and asking for it next is a
    /// look-up.
    /// <para>
    /// Only <c>content</c> decides. A box counts even when its own or its element's <c>display</c> is <c>none</c>, when the content is an empty
    /// string, and on elements that a renderer draws without their generated boxes (replaced elements, form controls); those are the
    /// renderer's to leave out. A value that reads as <c>normal</c> once <c>var()</c>, <c>inherit</c> or <c>revert</c> are applied is no box.
    /// </para>
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="kind"><see cref="PseudoElementKind.Before"/> or <see cref="PseudoElementKind.After"/>.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is neither <c>::before</c> nor <c>::after</c>.</exception>
    public bool HasGeneratedContent(Node element, PseudoElementKind kind)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, _doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this document.", nameof(element));
        }

        PseudoNames.CheckGenerated(kind);
        if (_engine.NoRuleStyles(kind))
        {
            return false;
        }

        long key = PseudoNames.Key(element.Index, kind);
        PseudoStyleCache? own = Volatile.Read(ref _pseudoLocal);
        if (_pseudo.TryGetValue(key, out ComputedStyle? style) || (own is not null && own.TryGetValue(key, out style)))
        {
            return PseudoNames.MakesBox(style);
        }

        if (_pseudo.IsBoxless(key) || (own is not null && own.IsBoxless(key)) || !_engine.MayHaveBox(element, kind, _match))
        {
            return false;
        }

        ComputedStyle? built = _engine.ComputeGeneratedBox(element, PseudoNames.Of(kind), StyleOf(element.Index), _match, out bool contextual, out bool boxless);
        PseudoStyleCache cache = contextual ? LocalPseudo() : _pseudo;
        if (boxless)
        {
            cache.MarkBoxless(key);
            return false;
        }

        return PseudoNames.MakesBox(cache.GetOrAdd(key, built));
    }

    // For live styles, which start from what this view holds.
    internal PseudoStyleCache CarriedPseudoStyles => _pseudo;

    /// <summary>
    /// The computed style of one box of an element's custom scrollbar (the <c>::-webkit-scrollbar</c> family and <c>::-webkit-resizer</c>; non-standard,
    /// Chrome's behaviour). <paramref name="state"/> says which box is asked about: the scrollbar pseudo-classes written after the pseudo-element match
    /// by it, <c>:enabled</c> matching unless <see cref="ScrollbarState.Disabled"/> is set. It is supplied by the host, which lays the scrollbar out;
    /// it is not part of the <see cref="StyleContext"/>, and pseudo-classes written before the pseudo-element still match the element itself.
    /// With <see cref="ScrollbarState.None"/> this is <see cref="GetPseudoStyle(Node, PseudoElementKind)"/>.
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="kind"><see cref="PseudoElementKind.WebkitScrollbar"/> to <see cref="PseudoElementKind.WebkitResizer"/>.</param>
    /// <param name="state">The state of the box.</param>
    /// <returns>The style, or null when no rule styles that box.</returns>
    /// <exception cref="ArgumentException">The node is not an element of this document, or a state is given for a kind that is not a scrollbar kind.</exception>
    public ComputedStyle? GetPseudoStyle(Node element, PseudoElementKind kind, ScrollbarState state)
    {
        if (state == ScrollbarState.None)
        {
            return GetPseudoStyle(element, kind);
        }

        PseudoNames.CheckScrollbar(kind);
        if (element.IsNull || !ReferenceEquals(element.Document, _doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this document.", nameof(element));
        }

        if (_engine.NoRuleStyles(kind))
        {
            return null;
        }

        (long, ScrollbarState) key = (PseudoNames.Key(element.Index, kind), state);
        if (_scrollbars.TryGetValue(key, out ComputedStyle? cached))
        {
            return cached;
        }

        ComputedStyle? built = _engine.ComputePseudo(element, PseudoNames.Of(kind), StyleOf(element.Index), _match.ForScrollbar(state));
        return _scrollbars.GetOrAdd(key, built);
    }

    /// <summary>
    /// The computed style of an element's highlight pseudo-element (CSS Pseudo-Elements 4 section 3): <c>::highlight(name)</c> for a custom highlight,
    /// or one of the user agent's, <c>"::selection"</c>, <c>"::spelling-error"</c>, <c>"::grammar-error"</c> and <c>"::target-text"</c> (the colons are
    /// required and the letters are ASCII case-insensitive; anything else is a custom name, which is case-sensitive). The library holds no highlight
    /// registry, so the caller says which names exist and which ranges they cover.
    /// <para>
    /// Only the highlight properties apply (section 3.1): <c>color</c>, <c>background-color</c>, the <c>text-decoration</c> longhands,
    /// <c>text-shadow</c>, the SVG paints <c>fill</c> and <c>stroke</c>, <c>stroke-width</c>, and custom properties; every other property is dropped from the
    /// rules, and is the originating element's inherited value or its initial value. The style inherits from the same highlight of the parent element
    /// (section 3.2, highlight inheritance), not from the originating element, even for properties that do not inherit (a parent's
    /// <c>background-color</c> reaches its children's highlight); custom properties are the exception, which come from the originating element as they
    /// do in Chrome. <c>var()</c> reads the originating element's custom properties overlaid with those the highlight's own rules set. A name no rule
    /// uses, or an element none of whose ancestors have a rule for it, gets the default highlight style: the element's inherited values and the
    /// initial value of every highlight property that does not inherit. The result is never null.
    /// </para>
    /// </summary>
    /// <param name="element">An element of <see cref="Document"/>.</param>
    /// <param name="name">The highlight, as described above.</param>
    /// <exception cref="ArgumentException">The node is not an element of this document, or the name is empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public ComputedStyle GetHighlightStyle(Node element, string name)
    {
        if (element.IsNull || !ReferenceEquals(element.Document, _doc) || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element of this document.", nameof(element));
        }

        string indexName = PseudoNames.HighlightIndexNameOf(name);
        System.Collections.Concurrent.ConcurrentDictionary<long, ComputedStyle?> cache = _highlights;
        if (!_highlightNames.TryGetValue(indexName, out int id))
        {
            if (_highlightNames.Count >= PseudoNames.MaxCachedHighlightNames)
            {
                // Past the bound a name is computed in a cache of its own call, so a caller cannot make the view grow without limit.
                id = 0;
                cache = new();
            }
            else
            {
                id = _highlightNames.GetOrAdd(indexName, _ => _highlightNames.Count + 1);
            }
        }

        return _engine.ComputeNamedHighlight(element, indexName, i => ((long)i << 16) | ((long)id << 1), StyleOf, cache, _match);
    }

    /// <summary>
    /// Computes the style of every element now, in document order. This is the call to give a time limit: the token is looked at
    /// between elements and inside the work for one element, so that a page of very many rules or very long selectors stops too.
    /// </summary>
    /// <param name="cancellationToken">Cancels the walk.</param>
    /// <returns>The number of elements.</returns>
    public int ComputeAll(CancellationToken cancellationToken = default)
    {
        int n = 0;
        using CallerStop.Scope stop = CallerStop.Use(cancellationToken);
        foreach (Node e in AllElements(_doc))
        {
            n++;
            cancellationToken.ThrowIfCancellationRequested();
            StyleOf(e.Index);
        }

        return n;
    }

    // The style of an element where one was computed, else null.
    private ComputedStyle? Held(int index) =>
        _overlay is not null ? (_overlay.TryGetValue(index, out ComputedStyle? s) ? s : _fallback!.Held(index)) : _styles![index];

    internal ComputedStyle StyleOf(int index)
    {
        if (_overlay is not null)
        {
            return _overlay.TryGetValue(index, out ComputedStyle? s) ? s : _fallback!.StyleOf(index);
        }

        ComputedStyle? cur = _styles![index];
        if (cur is not null)
        {
            return cur;
        }

        Arena a = _doc.Arena;

        // Values inherit along the flat tree (CSS Scoping 1 §2.2): a slotted element from its slot, a shadow tree's top level from the host.
        bool flat = _doc.Shadow.HasRoots;

        // The usual case in a walk in document order: the parent's style is already there, so there is nothing to collect first.
        int up = flat ? _doc.Shadow.FlatParent(a, index) : a.Parent[index];
        if (up < 0 || a.Kind[up] != (byte)NodeKind.Element)
        {
            return ComputeAndShare(index, null);
        }

        if (_styles[up] is { } known)
        {
            return ComputeAndShare(index, known);
        }

        var pending = new List<int>();
        int k = index;
        ComputedStyle? parent = null;
        while (true)
        {
            pending.Add(k);
            int p = flat ? _doc.Shadow.FlatParent(a, k) : a.Parent[k];
            if (p < 0 || a.Kind[p] != (byte)NodeKind.Element)
            {
                break;
            }

            ComputedStyle? ps = _styles[p];
            if (ps is not null)
            {
                parent = ps;
                break;
            }

            k = p;
        }

        for (int i = pending.Count - 1; i >= 0; i--)
        {
            parent = ComputeAndShare(pending[i], parent);
        }

        return parent!;
    }

    // Computes an element's style from its parent's and stores it, keeping the one that won if another thread stored first.
    //
    // Threads that style different parts of a document all need the elements above their parts, and the first of those (the root with its
    // custom properties) costs far more than a leaf. So an element with children is computed by one thread while the others that need it
    // wait. A gate is held for one element's cascade, which asks only for styles that are there already: gates never nest.
    private ComputedStyle ComputeAndShare(int index, ComputedStyle? parent)
    {
        if (_doc.Arena.First[index] < 0)
        {
            return ComputeAndStore(index, parent);
        }

        Lock[] gates = LazyInitializer.EnsureInitialized(ref _gates, static () => [new(), new(), new(), new(), new(), new(), new(), new()])!;
        lock (gates[index & (gates.Length - 1)])
        {
            return Volatile.Read(ref _styles!.Slot(index)) ?? ComputeAndStore(index, parent);
        }
    }

    private ComputedStyle ComputeAndStore(int index, ComputedStyle? parent)
    {
        RestyleWork.Computed++;
        ComputedStyle built = _engine.Compute(new Node(_doc, index), parent, _match);
        return Interlocked.CompareExchange(ref _styles!.Slot(index), built, null) ?? built;
    }

    // ---- interaction overlay ----

    /// <summary>
    /// The styles under another context, equal to what <see cref="Create"/> gives under it. Elements the change does not reach keep their style
    /// objects and are shared with this view. When only the interaction state differs, the elements recomputed are those a rule with a dynamic
    /// pseudo-class (<c>:hover</c>, <c>:focus</c>, <c>:focus-visible</c>, <c>:focus-within</c>, <c>:active</c>, <c>:target</c>, also inside
    /// <c>:has()</c>) matches differently, plus their descendants wherever inheritance changes a value. When the media features differ, no sheet
    /// is parsed again, and while every media query answers as before the rules are not gathered again either (the resolver is then not asked).
    /// The elements recomputed are those matched by rules the queries added or removed, those that read the viewport's size or the preferred
    /// color scheme when that changed, and their descendants.
    /// When only <see cref="StyleContext.RegisteredProperties"/> differ, no sheet is read again and no rules are gathered. Every element gets a new style
    /// object, since a style answers for the registrations it was computed under, and <see cref="ChangedElements"/> lists them all;
    /// <see cref="CustomPropertiesOnly"/> says which of them differ in nothing else. Selectors are matched again only when the new registrations drop or
    /// restore a declaration, or a <c>@container</c> query reads custom properties. When the registrations in force are the same as before (the same
    /// name, syntax, inheritance and initial value for each), every style object is kept.
    /// Everything is recomputed when the change is one this does not narrow: registered properties together with anything else, the default font,
    /// layer order, a media change together with an interaction or form state change, or a changed size or scheme that keyframes, registered initial
    /// values or shadow-tree host, slot or part rules read.
    /// </summary>
    /// <param name="context">The new context; node handles in it must belong to <see cref="Document"/>.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is null.</exception>
    /// <exception cref="ArgumentException">The context names a node of another document.</exception>
    public DocumentStyles WithContext(StyleContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);
        CheckContext(_doc, context);
        if (_match.Budget is null)
        {
            return WithContextFrom(context, cancellationToken);
        }

        // Styles that ran out of match steps lack rules in places that depend on the order they were read in: nothing is derived
        // from them, and finding what a change reaches in such a document is itself unbounded work.
        if (!MatchLimitExceeded)
        {
            DocumentStyles view = WithContextFrom(context, cancellationToken);
            if (ReferenceEquals(view, this) || !view.MatchLimitExceeded)
            {
                return view;
            }
        }

        return context.Equals(_context) ? this : Create(_doc, context, _options, cancellationToken);
    }

    private DocumentStyles WithContextFrom(StyleContext context, CancellationToken cancellationToken)
    {
        // A host asks again with the same container sizes at every layout: the view of the last call answers.
        if (Volatile.Read(ref _lastSized) is { } last && last._context.Equals(context with { ContainerSizes = last._context.ContainerSizes })
            && ContainerSizes.Same(last._context.ContainerSizes, context.ContainerSizes))
        {
            return last;
        }

        if (!ReferenceEquals(context.RegisteredProperties, _context.RegisteredProperties) && context.Equals(_context with { RegisteredProperties = context.RegisteredProperties }))
        {
            return WithRegistrations(context, cancellationToken);
        }

        if (!context.Media.Equals(_context.Media) || !ReferenceEquals(context.RegisteredProperties, _context.RegisteredProperties) || !string.Equals(context.DefaultFontFamily, _context.DefaultFontFamily, StringComparison.Ordinal))
        {
            return WithMedia(context, cancellationToken);
        }

        var view = new DocumentStyles(_doc, context, _options, _engine, this);
        view._scopedCandidates = Volatile.Read(ref _scopedCandidates);
        var affected = new HashSet<int>();
        bool roots = _doc.Shadow.HasRoots;
        if ((_engine.Db.DynamicIndex.Count > 0 || _engine.Db.HasDynamicScoped) && !SameInteraction(_context, context))
        {
            if (TryFocusAffected(_context, context, view._match, affected, cancellationToken))
            {
                view.NarrowFocus = true;
            }
            else if (TryFormStateAffected(view, affected, cancellationToken))
            {
                view.NarrowFormState = true;
            }
            else
            {
                var cand = new List<List<RuleSel>>();
                var oldM = new List<RuleSel>();
                var newM = new List<RuleSel>();
                int n = 0;
                foreach (Node e in AllElements(_doc))
                {
                    if ((++n & 255) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }

                    view.ComparedElements++;
                    StyleEngine.MatchSet(e, _engine.Db.DynamicIndex, _match, cand, oldM);
                    StyleEngine.MatchSet(e, _engine.Db.DynamicIndex, view._match, cand, newM);
                    if (!SameMatches(oldM, newM))
                    {
                        affected.Add(e.Index);
                    }
                }
            }
        }

        if (roots && _engine.Db.HasDynamicScoped)
        {
            AddScopedDifferences(view, null, affected, dynamicOnly: true, cancellationToken);
        }

        // Elements whose generated boxes a changed container size can change, though their own style stays.
        var boxes = new HashSet<int>();
        AddContainerReaders(view, context.ContainerSizes, affected, boxes, cancellationToken);
        bool environmentChanged = !context.Environment.Equals(_context.Environment);
        if (environmentChanged)
        {
            // Only a style that evaluated env() reads the values; the worklist carries a changed one on to the elements that inherit from it. Styles are
            // computed lazily and the view shares this one's, so every element is computed here (under the values it was asked for) before it is known.
            foreach (Node e in AllElements(_doc))
            {
                if (StyleOf(e.Index).UsesEnvironment)
                {
                    affected.Add(e.Index);
                }
            }
        }

        // An env() style is rebuilt as a new object whether or not its values moved, so a change of environment compares by value.
        // When container sizes alone differ, `affected` holds every element whose matching rules or own declarations may differ, and the rest
        // only inherit. A change of state also relies on everything below being matched again.
        bool sizesOnly = !environmentChanged && SameInteraction(_context, context) && ReferenceEquals(_context.FormState, context.FormState);
        view.RunWorklist(affected, environmentChanged, cancellationToken, inheritOnlyFrom: sizesOnly ? _doc : null);

        // With every element style the same object, the two views share what they know; otherwise the copy leaves the replaced ones behind.
        boxes.UnionWith(view._overlay!.Keys);
        view._pseudo = boxes.Count == 0 ? _pseudo : _pseudo.Carry(null, boxes, null);
        if (!context.ContainerSizes.IsEmpty)
        {
            Volatile.Write(ref _lastSized, view);
        }

        return view;
    }

    // The styles under a context whose element styles the caller holds already (live styles): `styles` by node index, `replaced` the elements whose
    // style object may not be this view's, `replacedEver` those that may not be `start`'s. Nothing is matched or computed.
    internal DocumentStyles WithStyles(StyleContext context, NodeSlots<ComputedStyle?> styles, ulong[] replaced, ulong[] replacedEver, DocumentStyles start, MatchBudget? budget)
    {
        var view = new DocumentStyles(_doc, context, _options, _engine, this) { _scopedCandidates = Volatile.Read(ref _scopedCandidates) };
        view._match.Budget = budget;
        for (int w = 0; w < replaced.Length; w++)
        {
            for (ulong bits = replaced[w]; bits != 0; bits &= bits - 1)
            {
                int i = (w << 6) + System.Numerics.BitOperations.TrailingZeroCount(bits);
                if (!ReferenceEquals(styles[i], StyleOf(i)))
                {
                    view._overlay!.Add(i, styles[i]!);
                }
            }
        }

        view._pseudo = view._overlay!.Count == 0 ? _pseudo : _pseudo.Carry(null, view._overlay.Keys, null);
        view.Flatten(null);

        List<int>? changed = null;
        for (int w = 0; w < replacedEver.Length; w++)
        {
            for (ulong bits = replacedEver[w]; bits != 0; bits &= bits - 1)
            {
                int i = (w << 6) + System.Numerics.BitOperations.TrailingZeroCount(bits);
                ComputedStyle now = styles[i]!, then = start.StyleOf(i);

                // A style that read env() is never shared, so equal values can sit in another object.
                if (!ReferenceEquals(now, then) && !(now.UsesEnvironment && ReferenceEquals(now.Parent, then.Parent) && now.FastValueEquals(then)))
                {
                    (changed ??= []).Add(i);
                }
            }
        }

        view._changed = changed is null ? [] : [.. changed];
        return view;
    }

    // Only the registered properties differ. The rules are the same, so the styles are made anew from the declarations that won before, as after a
    // changed @property rule.
    private DocumentStyles WithRegistrations(StyleContext context, CancellationToken cancellationToken)
    {
        var engine = new StyleEngine(_doc, context, _engine.Db, _options, _engine);
        HashSet<string> names = ChangedRegistrations(_engine.Registry, engine.Registry);
        if (names.Count == 0)
        {
            var alike = new DocumentStyles(_doc, context, _options, _engine, this) { _pseudo = _pseudo };
            alike._scopedCandidates = Volatile.Read(ref _scopedCandidates);
            return alike;
        }

        if (_engine.FrameOf(_doc) is { } frame)
        {
            engine.SetFrame(_doc, frame);
        }

        var view = new DocumentStyles(_doc, context, _options, engine, this);
        view._scopedCandidates = Volatile.Read(ref _scopedCandidates);
        if (view._match.BulkCache is { } bulk)
        {
            bulk.HasWalked = [];
        }

        HashSet<int> every = NodeSetPool.Rent();
        foreach (Node e in AllElements(_doc))
        {
            every.Add(e.Index);
        }

        HashSet<int> affected = NodeSetPool.Rent();
        bool matchAgain = !SameDeclarationsSurvive(_engine, engine, _doc);
        if (matchAgain)
        {
            affected.UnionWith(every);
        }

        // Container queries that read custom properties answer as before for an element whose ancestors hold what they held in the properties the
        // queries name. That does not help where one of the names is registered anew: its value may be compared otherwise, though written the same.
        string[]? queried = _engine.Db.HasContainerCustomReaders ? NamesQueried(_engine.Db) : null;
        bool reinherit = !_engine.Db.HasScopedKeyframes && (!_engine.Db.HasContainerCustomReaders || (queried is not null && !names.Overlaps(queried)));
        ulong[]? customOnly = view.RunWorklist(affected, true, cancellationToken, replace: every, reinherit: reinherit, classify: true, visit: matchAgain ? null : every, queried: queried);
        var changed = new List<int>(view._overlay?.Keys ?? Enumerable.Empty<int>());
        changed.Sort();
        view.Flatten(changed);
        view._customOnly = Marked(changed, customOnly);
        NodeSetPool.Return(affected);
        NodeSetPool.Return(every);
        return view;
    }

    // Whether an element no changed rule reaches can take the declarations it had under new parents. A container query that reads custom properties,
    // and a scoped @keyframes name, are resolved by more than that.
    private bool MayReinherit(StyleEngine engine) =>
        !engine.Db.HasContainerCustomReaders && !_engine.Db.HasContainerCustomReaders && !engine.Db.HasScopedKeyframes;

    // The names whose registration was added, removed or changed.
    private static HashSet<string> ChangedRegistrations(PropertyRegistry? a, PropertyRegistry? b)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (RegisteredProperty p in a?.All ?? [])
        {
            if (b is null || !b.TryGet(p.Name, out RegisteredProperty? q) || q!.Syntax != p.Syntax || q.Inherits != p.Inherits || q.InitialValue != p.InitialValue)
            {
                names.Add(p.Name);
            }
        }

        foreach (RegisteredProperty p in b?.All ?? [])
        {
            if (a is null || !a.TryGet(p.Name, out _))
            {
                names.Add(p.Name);
            }
        }

        return names;
    }

    // The custom properties the @container conditions name. Null when the text does not tell: an escape may spell a name, and the body of a custom
    // function may read any.
    private static string[]? NamesQueried(RuleDatabase db)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<ContainerCondition>();
        foreach (StyleRule rule in db.Rules)
        {
            for (ContainerCondition? c = rule.Container; c is not null && seen.Add(c); c = c.Outer)
            {
                string text = c.Text;
                if (text.Contains('\\'))
                {
                    return null;
                }

                for (int i = text.IndexOf("--", StringComparison.Ordinal); i >= 0; i = text.IndexOf("--", i, StringComparison.Ordinal))
                {
                    int end = i + 2;
                    while (end < text.Length && (char.IsAsciiLetterOrDigit(text[end]) || text[end] is '-' or '_' || text[end] >= 0x80))
                    {
                        end++;
                    }

                    if (end < text.Length && text[end] == '(')
                    {
                        return null;
                    }

                    names.Add(text[i..end]);
                    i = end;
                }
            }
        }

        return [.. names];
    }

    private static bool Differ(ComputedStyle a, ComputedStyle b, string[] names)
    {
        foreach (string name in names)
        {
            bool had = a.TryGetCustomProperty(name, out string was);
            if (b.TryGetCustomProperty(name, out string now) != had || (had && was != now))
            {
                return true;
            }
        }

        return false;
    }

    // Other media features, registered properties or default font. The sheets are not parsed again, and while every media query answers as before
    // the rule set is kept as it is. Styles are kept too, except those that read what changed: the elements matched by rules the queries added or
    // removed, and by declarations that read the viewport's size or the color scheme preference when that changed.
    private DocumentStyles WithMedia(StyleContext context, CancellationToken cancellationToken)
    {
        RuleDatabase old = _engine.Db;
        TreeFrame? frame = _engine.FrameOf(_doc);
        bool sameRules = old.AnswersAlike(context.Media);
        RuleDatabase db = sameRules ? old : new RuleGatherer(_doc, context, _options, cancellationToken).Follow(old, frame?.RootOfKey).Build();
        var engine = new StyleEngine(_doc, context, db, _options, _engine);
        if (sameRules && frame is not null)
        {
            engine.SetFrame(_doc, frame);
        }

        bool resized = context.Media.Width != _context.Media.Width || context.Media.Height != _context.Media.Height;
        bool recolored = context.Media.ColorScheme != _context.Media.ColorScheme;
        MediaDependencies? reads = resized || recolored ? db.MediaDependencies : null;

        // Registered properties and the platform font family change every element's custom properties or computed font, not just some.
        // A change of anything but the media, the container sizes and the environment at the same time is not narrowed either.
        if (!ReferenceEquals(context.RegisteredProperties, _context.RegisteredProperties)
            || !string.Equals(context.DefaultFontFamily, _context.DefaultFontFamily, StringComparison.Ordinal)
            || !SameInteraction(_context, context) || !context.FormState.Equals(_context.FormState) || context.VisitedPass != _context.VisitedPass
            || !context.DisabledScrollButtons.Equals(_context.DisabledScrollButtons)
            || (resized && (reads!.SizeEverywhere || context.RegisteredProperties.Any(static p => p.InitialValue is { } v && MediaDependencies.ReadsSize(v))))
            || (recolored && reads!.SchemeEverywhere)
            || (!sameRules && FullReason(old, db) != FullRecomputeReason.None))
        {
            return new DocumentStyles(_doc, context, _options, engine, null);
        }

        var view = new DocumentStyles(_doc, context, _options, engine, this);
        if (view._match.BulkCache is { } bulk)
        {
            bulk.HasWalked = [];
        }

        var affected = new HashSet<int>();

        // Elements whose style object cannot be kept even when its values read the same: what they resolve to is different.
        var replace = new HashSet<int>();
        if (!sameRules)
        {
            AddRuleReach(view, db, RuleChanges.Between(old.Rules, db.Rules), null, affected, null, cancellationToken);
            if (_doc.Shadow.HasRoots)
            {
                AddScopedDifferences(view, null, affected, dynamicOnly: false, cancellationToken);
            }
        }

        if (reads is not null)
        {
            AddMediaReaders(view, resized ? reads.SizeRules : [], recolored ? reads.SchemeRules : [], resized, recolored, replace, cancellationToken);
        }

        AddContainerDescendants(_context.ContainerSizes, context.ContainerSizes, replace, cancellationToken);
        if (!context.Environment.Equals(_context.Environment))
        {
            foreach (Node e in AllElements(_doc))
            {
                if (StyleOf(e.Index).UsesEnvironment)
                {
                    affected.Add(e.Index);
                }
            }
        }

        affected.UnionWith(replace);
        view.RunWorklist(affected, true, cancellationToken, replace);
        var changed = new List<int>(view._overlay!.Keys);
        changed.Sort();
        view.Flatten(changed);
        return view;
    }

    // The elements that read the viewport's size or the color scheme preference themselves: by a rule that matches them or by their own attributes.
    private void AddMediaReaders(DocumentStyles view, List<StyleRule> sizeRules, List<StyleRule> schemeRules, bool resized, bool recolored, HashSet<int> into, CancellationToken cancellationToken)
    {
        var index = new RuleIndex(view._engine.Db.Quirks);
        foreach (StyleRule r in sizeRules.Count == 0 ? schemeRules : schemeRules.Count == 0 ? sizeRules : [.. sizeRules, .. schemeRules])
        {
            for (int s = 0; s < r.Selectors!.Count; s++)
            {
                // A pseudo-element's style is computed again by every view.
                if (!r.Selectors.HasPseudoElement(s))
                {
                    index.Add(new RuleSel(r, s, r.Selectors.GetSpecificity(s)), r.Selectors.GetKey(s));
                }
            }
        }

        var cand = new List<List<RuleSel>>();
        var matched = new List<RuleSel>();
        int count = 0;
        foreach (Node e in AllElements(_doc))
        {
            if ((++count & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            // The element's own declarations: those its attributes give it (presentational hints) and its style attribute.
            (StyleRule? hints, StyleRule? inline) = view._engine.OwnRules(e);
            bool own = Reads(hints, resized, recolored) || Reads(inline, resized, recolored);

            if (!own && index.Count > 0)
            {
                StyleEngine.MatchSet(e, index, view._match, cand, matched);
                own = matched.Count > 0;
            }

            if (own)
            {
                into.Add(e.Index);
            }
        }
    }

    private static bool Reads(StyleRule? rule, bool resized, bool recolored)
    {
        if (rule is not null)
        {
            foreach (CssNode d in rule.DeclNodes)
            {
                if ((resized && MediaDependencies.ReadsSize(d)) || (recolored && MediaDependencies.ReadsScheme(d)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // A container whose size was added, removed or changed can change which rules apply to its descendants (container queries) and what their cq units
    // are, and nothing else: the element itself does not read its own size. So the elements below each such container are recomputed, and the
    // worklist carries a changed style on to the elements it reaches by inheritance.
    private void AddContainerDescendants(ContainerSizes from, ContainerSizes to, HashSet<int> affected, CancellationToken cancellationToken)
    {
        if (ReferenceEquals(from, to))
        {
            return;
        }

        var changed = new List<int>();
        ContainerSizes.Differences(from, to, changed);
        bool flat = _doc.Shadow.HasRoots;
        int n = 0;
        foreach (int idx in changed)
        {
            if (idx >= _doc.NodeCount || _doc.Arena.Kind[idx] != (byte)NodeKind.Element)
            {
                continue;
            }

            var container = new Node(_doc, idx);
            if (flat)
            {
                foreach (Node d in container.FlatDescendants)
                {
                    if (d.IsElement)
                    {
                        affected.Add(d.Index);
                    }

                    if ((++n & 1023) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }
            }
            else
            {
                foreach (Node d in container.DescendantElements)
                {
                    affected.Add(d.Index);
                    if ((++n & 1023) == 0)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                    }
                }
            }
        }
    }

    // A container whose size differs can change, below it, the elements that a rule inside @container selects and the lengths in cq units:
    // the first have their rules matched again, the second are in the style itself. Everything else only inherits, which the worklist carries.
    private void AddContainerReaders(DocumentStyles view, ContainerSizes to, HashSet<int> affected, HashSet<int> boxes, CancellationToken cancellationToken)
    {
        if (ReferenceEquals(_context.ContainerSizes, to))
        {
            return;
        }

        var changed = new List<int>();
        ContainerSizes.Differences(_context.ContainerSizes, to, changed);
        if (changed.Count == 0)
        {
            return;
        }

        ContainerReaders readers = _engine.Db.GetContainerReaders();
        HashSet<int>? scoped = readers.ScopedElements || readers.ScopedBoxes ? [.. ScopedCandidates().Select(e => e.Index)] : null;
        var seen = new HashSet<int>();
        var cand = new List<List<RuleSel>>();
        var matched = new List<RuleSel>();
        bool flat = _doc.Shadow.HasRoots;
        int n = 0;
        foreach (int idx in changed)
        {
            if (idx >= _doc.NodeCount || _doc.Arena.Kind[idx] != (byte)NodeKind.Element)
            {
                continue;
            }

            var container = new Node(_doc, idx);
            foreach (Node d in flat ? container.FlatDescendants : (IEnumerable<Node>)container.DescendantElements)
            {
                if ((++n & 255) == 0)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                }

                if (!d.IsElement || !seen.Add(d.Index))
                {
                    continue;
                }

                if (readers.Boxes is { } boxIndex)
                {
                    StyleEngine.MatchSet(d, boxIndex, view._match, cand, matched, pseudo: true);
                    if (matched.Count > 0)
                    {
                        boxes.Add(d.Index);
                    }
                }

                if (readers.ScopedBoxes && scoped!.Contains(d.Index))
                {
                    boxes.Add(d.Index);
                }

                if (affected.Contains(d.Index))
                {
                    continue;
                }

                bool reads = StyleOf(d.Index).UsesContainerUnits || (readers.ScopedElements && scoped!.Contains(d.Index));
                if (!reads && readers.Elements is { } index)
                {
                    StyleEngine.MatchSet(d, index, view._match, cand, matched);
                    reads = matched.Count > 0;
                }

                if (reads)
                {
                    affected.Add(d.Index);
                }
            }
        }

        if (boxes.Count > 0 && _engine.Db.PseudoIndex.Keys.Any(k => k is "selection" or "spelling-error" or "grammar-error" || PseudoNames.IsNamedHighlightIndex(k)))
        {
            AddHighlightDescendants(_doc.Arena, boxes);
        }
    }

    // When only the focused element differs and no rule that reads focus uses :focus inside :has(), a selector's match can change only
    // at an "anchor": an element, among the two focused ones and their ancestors (for :focus-within), whose compound with the focus
    // pseudo-class matches differently. From an anchor a match reaches only along the rest of that selector: its descendants, and its
    // later siblings with their descendants. So only the selectors whose anchor changed are tested, and only over that reach: the
    // cost of one overlay follows the part of the page the focus can reach, not the page. False when the case does not apply.
    private bool TryFocusAffected(StyleContext from, StyleContext to, SelectorMatchOptions toOptions, HashSet<int> affected, CancellationToken cancellationToken)
    {
        List<FocusAnchor>? anchors = _engine.Db.FocusAnchors;
        // A form-state change also reaches elements the anchors do not name (the controls a fieldset disables, the rest of a radio group),
        // so it takes the scan of every element.
        // In a document with shadow trees the walk follows the flat tree, and a selector that looks sideways or reads focus through a
        // combinator inside a logical argument takes the full scan, as do the cases below.
        bool flat = _doc.Shadow.HasRoots;
        if (anchors is null || (_engine.Db.StateNestedReach && flat) || (_engine.Db.HasSidewaysFocus && flat) || !from.Hover.Equals(to.Hover) || !from.Active.Equals(to.Active) || !from.Target.Equals(to.Target) || !from.TargetCurrent.Equals(to.TargetCurrent) || !from.TargetCurrentSet.Equals(to.TargetCurrentSet) || !from.FormState.Equals(to.FormState))
        {
            return false;
        }

        var changed = new List<FocusAnchor>();
        var picked = new List<FocusAnchor>();
        var cand = new List<RuleSel>();
        foreach (Node x in new[] { from.Focus, to.Focus })
        {
            foreach (Node p in FocusChain(x, flat))
            {
                cancellationToken.ThrowIfCancellationRequested();
                // Only :focus-within compounds can change at an ancestor of the focused element.
                changed.Clear();
                SelectorMatcher.ChangedFocusAnchors(p, CandidateAnchors(p, anchors, picked, cand), _match, toOptions, p.Index != x.Index, changed);
                foreach (FocusAnchor a in changed)
                {
                    TestReach(p, a, toOptions, affected, flat, cancellationToken);
                }

                // An earlier sibling of the focused element or of one of its ancestors can match a :has() with a sibling combinator.
                if (_engine.Db.HasSidewaysFocus)
                {
                    for (Node s = p.PreviousSibling; !s.IsNull; s = s.PreviousSibling)
                    {
                        if (!s.IsElement)
                        {
                            continue;
                        }

                        changed.Clear();
                        SelectorMatcher.ChangedFocusAnchors(s, CandidateAnchors(s, anchors, picked, cand), _match, toOptions, true, changed, true);
                        foreach (FocusAnchor a in changed)
                        {
                            TestReach(s, a, toOptions, affected, flat, cancellationToken);
                        }
                    }
                }
            }
        }

        return true;
    }

    // The element and its ancestors; with shadow roots those of the flat tree and of the node trees, which a child of a host that no slot takes
    // does not share (a :has() reads from the latter).
    private static IEnumerable<Node> FocusChain(Node x, bool flat)
    {
        var seen = new HashSet<int>();
        for (Node p = x; !p.IsNull && p.IsElement && seen.Add(p.Index); p = flat ? p.FlatParent : p.ParentElement)
        {
            yield return p;
        }

        for (Node p = flat ? x : default; !p.IsNull && p.IsElement; p = p.Parent.IsShadowRoot ? p.Parent.Host : p.ParentElement)
        {
            if (seen.Add(p.Index))
            {
                yield return p;
            }
        }
    }

    // The anchors whose compound the element could satisfy (by its id, class or type), in a reused list.
    private List<FocusAnchor> CandidateAnchors(Node e, List<FocusAnchor> anchors, List<FocusAnchor> into, List<RuleSel> scratch)
    {
        into.Clear();
        scratch.Clear();
        _engine.Db.FocusAnchorIndex!.Collect(e, scratch);
        foreach (RuleSel rs in scratch)
        {
            into.Add(anchors[rs.Sel]);
        }

        return into;
    }

    private void TestReach(Node p, FocusAnchor a, SelectorMatchOptions toOptions, HashSet<int> affected, bool flat, CancellationToken cancellationToken)
    {
        // The element itself first: the anchor compound may be the selector's subject.
        if (SelectorMatcher.MatchesComplex(p, a.Selector, _match, a.ScopeRoot) != SelectorMatcher.MatchesComplex(p, a.Selector, toOptions, a.ScopeRoot))
        {
            affected.Add(p.Index);
        }

        int n = 0;
        if (a.ReachesBelow)
        {
            TestBelow(p, a, toOptions, affected, flat, ref n, cancellationToken);
        }

        if (a.ReachesBeside)
        {
            TestBeside(p, a, toOptions, affected, flat, false, ref n, cancellationToken);
            if (flat)
            {
                TestBeside(p, a, toOptions, affected, flat, true, ref n, cancellationToken);
            }
        }
    }

    private void TestBeside(Node p, FocusAnchor a, SelectorMatchOptions toOptions, HashSet<int> affected, bool flat, bool flatTree, ref int n, CancellationToken cancellationToken)
    {
        for (Node sib = flatTree ? p.FlatNextSibling : p.NextSibling; !sib.IsNull; sib = flatTree ? sib.FlatNextSibling : sib.NextSibling)
        {
            if (!sib.IsElement)
            {
                continue;
            }

            TestOne(sib, a, toOptions, affected, ref n, cancellationToken);
            if (a.ReachesBelow)
            {
                TestBelow(sib, a, toOptions, affected, flat, ref n, cancellationToken);
            }
        }
    }

    // The descendant elements of an element that the rest of the selector can reach: all of them, or only as many levels as the
    // selector's child combinators allow ("li:focus-within > a" reaches the li's children, not its whole subtree). With shadow roots they are
    // walked twice: combinators follow the node trees, into a host's shadow tree from :host, and what follows ::slotted() hangs below the
    // anchor in the flat tree only.
    private void TestBelow(Node root, FocusAnchor a, SelectorMatchOptions toOptions, HashSet<int> affected, bool flat, ref int n, CancellationToken cancellationToken)
    {
        if (!flat && a.MaxDepth == int.MaxValue)
        {
            foreach (Node d in root.DescendantElements)
            {
                TestOne(d, a, toOptions, affected, ref n, cancellationToken);
            }

            return;
        }

        var stack = new Stack<(Node Parent, int Level)>();
        for (int walk = 0; walk < (flat ? 2 : 1); walk++)
        {
            bool flatTree = walk == 1;
            stack.Push((root, 1));
            while (stack.Count > 0)
            {
                (Node parent, int level) = stack.Pop();
                for (Node c = flatTree ? parent.FlatFirstChild : parent.FirstChild; !c.IsNull; c = flatTree ? c.FlatNextSibling : c.NextSibling)
                {
                    if (!c.IsElement)
                    {
                        continue;
                    }

                    TestOne(c, a, toOptions, affected, ref n, cancellationToken);
                    if (level < a.MaxDepth)
                    {
                        stack.Push((c, level + 1));
                    }
                }

                // A shadow tree's top elements are one level below its host.
                Node shadow = flat && !flatTree && parent.IsElement ? parent.ShadowRoot : default;
                for (Node c = shadow.IsNull ? default : shadow.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    if (!c.IsElement)
                    {
                        continue;
                    }

                    TestOne(c, a, toOptions, affected, ref n, cancellationToken);
                    if (level < a.MaxDepth)
                    {
                        stack.Push((c, level + 1));
                    }
                }
            }
        }
    }

    private void TestOne(Node e, FocusAnchor a, SelectorMatchOptions toOptions, HashSet<int> affected, ref int n, CancellationToken cancellationToken)
    {
        if ((++n & 1023) == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (!affected.Contains(e.Index) && SelectorMatcher.MatchesComplex(e, a.Selector, _match, a.ScopeRoot) != SelectorMatcher.MatchesComplex(e, a.Selector, toOptions, a.ScopeRoot))
        {
            affected.Add(e.Index);
        }
    }

    private static bool SameInteraction(StyleContext a, StyleContext b) =>
        a.Focus.Equals(b.Focus) && a.Hover.Equals(b.Hover) && a.Active.Equals(b.Active) && a.Target.Equals(b.Target) && a.TargetCurrent.Equals(b.TargetCurrent) && a.TargetCurrentSet.Equals(b.TargetCurrentSet)
        && (a.Focus.IsNull || a.FocusSource == b.FocusSource) && a.FormState.Equals(b.FormState);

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

    // ---- restyle after a change ----

    /// <summary>
    /// The styles of a changed document. Only elements the change can reach are recomputed: each changed element; elements
    /// that a selector reading a changed attribute, class or id matches differently (descendant, sibling, <c>:has()</c> and
    /// <c>:nth-*</c> reach included, found by matching the affected selectors in the old and new document); elements the
    /// added, removed or edited rules match (<see cref="StyleChange.SheetsChanged"/>); elements whose state rules match
    /// differently because an element the context names, or one of its ancestors, was moved or removed; and descendants whose inherited
    /// values change. Everything else keeps its style object.
    /// </summary>
    /// <param name="newDocument">The document after the change. It must have the same tree shape as <see cref="Document"/>: the same node count, and the same parent and kind for every node index.</param>
    /// <param name="change">What changed.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    public RestyleResult Restyle(Document newDocument, StyleChange change, CancellationToken cancellationToken = default) =>
        RestyleWith(newDocument, change, _options, cancellationToken);

    private static List<string> KeyframesDiff(DocumentStyles old, DocumentStyles now)
    {
        Dictionary<string, KeyframesRule> a = old._engine.Db.KeyframeWinners, b = now._engine.Db.KeyframeWinners;
        if (ReferenceEquals(a, b) || (a.Count == 0 && b.Count == 0 && old._engine.Db.ScopedKeyframeWinners.Count == 0 && now._engine.Db.ScopedKeyframeWinners.Count == 0))
        {
            return [];
        }

        var names = new List<string>();
        foreach (KeyValuePair<string, KeyframesRule> kv in a)
        {
            if (!b.TryGetValue(kv.Key, out KeyframesRule? other) || other.Signature != kv.Value.Signature)
            {
                names.Add(kv.Key);
            }
        }

        foreach (string k in b.Keys)
        {
            if (!a.ContainsKey(k))
            {
                names.Add(k);
            }
        }

        Dictionary<(int Tree, string Name), string> before = ScopedKeyframes(old._engine.Db), after = ScopedKeyframes(now._engine.Db);
        foreach (((int Tree, string Name) key, string signature) in after)
        {
            if ((!before.TryGetValue(key, out string? was) || was != signature) && !names.Contains(key.Name))
            {
                names.Add(key.Name);
            }
        }

        foreach ((int Tree, string Name) key in before.Keys)
        {
            if (!after.ContainsKey(key) && !names.Contains(key.Name))
            {
                names.Add(key.Name);
            }
        }

        names.Sort(StringComparer.Ordinal);
        return names;
    }

    private static Dictionary<(int Tree, string Name), string> ScopedKeyframes(RuleDatabase db)
    {
        var rules = new Dictionary<(int, string), string>();
        foreach (((int root, string name), KeyframesRule rule) in db.ScopedKeyframeWinners)
        {
            rules[(root, name)] = rule.Signature;
        }

        return rules;
    }

    private RestyleResult? _unchanged;

    internal RestyleResult Unchanged => _unchanged ??= new RestyleResult(this, [], false) { IsUnchanged = true };

    // The options of the new view: the same as this view's, except that an edit of a linked sheet swaps that sheet's text in
    // the resolver (see DocumentStylesEditing).
    internal RestyleResult RestyleWith(Document newDocument, StyleChange change, StyleSourceOptions options, CancellationToken cancellationToken)
    {
        RestyleResult result;
        if (_match.Budget is null)
        {
            result = RestyleCore(newDocument, change, options, cancellationToken);
        }
        else
        {
            // As for WithContext: nothing is derived from styles that ran out of match steps.
            RestyleResult? derived = MatchLimitExceeded ? null : RestyleCore(newDocument, change, options, cancellationToken);
            result = derived is not null && (derived.FullRecompute || !derived.Styles.MatchLimitExceeded)
                ? derived
                : RecomputeAfterLimit(newDocument, change, options, cancellationToken);
        }

        result = result with { ClearedContexts = ClearedBy(_context, result.Styles._context) };
        return ReferenceEquals(result.Styles._engine.Db, _engine.Db) ? result : result with { ChangedKeyframes = KeyframesDiff(this, result.Styles) };
    }

    private static InteractionContexts ClearedBy(StyleContext before, StyleContext after)
    {
        InteractionContexts c = InteractionContexts.None;
        if (!before.Focus.IsNull && after.Focus.IsNull)
        {
            c |= InteractionContexts.Focus;
        }

        if (!before.Hover.IsNull && after.Hover.IsNull)
        {
            c |= InteractionContexts.Hover;
        }

        if (!before.Active.IsNull && after.Active.IsNull)
        {
            c |= InteractionContexts.Active;
        }

        if (!before.Target.IsNull && after.Target.IsNull)
        {
            c |= InteractionContexts.Target;
        }

        if ((!before.TargetCurrent.IsNull && after.TargetCurrent.IsNull) || before.TargetCurrentSet.Count > after.TargetCurrentSet.Count)
        {
            c |= InteractionContexts.TargetCurrent;
        }

        return c;
    }

    private RestyleResult RecomputeAfterLimit(Document newDocument, StyleChange change, StyleSourceOptions options, CancellationToken cancellationToken)
    {
        int[]? oldToNew = OldToNewOf(newDocument, change);
        StyleContext context = NewContext(newDocument, change, oldToNew);
        return new RestyleResult(Create(newDocument, context, options, cancellationToken), [], true) { Reason = FullRecomputeReason.MatchLimit };
    }

    private int[]? OldToNewOf(Document newDocument, StyleChange change)
    {
        if (change.OldToNew is not { } map)
        {
            return null;
        }

        if (map.Count != _doc.NodeCount)
        {
            throw new ArgumentException("OldToNew must have one entry per node of the old document.", nameof(change));
        }

        // The map is only read, so one that needs no correction is used as it is.
        int[]? oldToNew = map as int[];
        if (oldToNew is null || !IsMap(oldToNew, newDocument.NodeCount))
        {
            oldToNew = new int[map.Count];
            for (int i = 0; i < oldToNew.Length; i++)
            {
                oldToNew[i] = map[i] >= 0 && map[i] < newDocument.NodeCount ? map[i] : -1;
            }
        }

        return oldToNew;
    }

    private StyleContext NewContext(Document newDocument, StyleChange change, int[]? oldToNew)
    {
        StyleContext context = Rebind(_context, newDocument, oldToNew);
        return change.EndedStates is { } ended ? context with { FormState = EndStates(context.FormState, newDocument, ended) } : context;
    }

    private RestyleResult RestyleCore(Document newDocument, StyleChange change, StyleSourceOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(newDocument);
        ArgumentNullException.ThrowIfNull(change);
        int[]? oldToNew = OldToNewOf(newDocument, change);
        StyleContext newContext = NewContext(newDocument, change, oldToNew);

        bool sameShape = SameShape(_doc, newDocument);
        if (!sameShape && oldToNew is null)
        {
            return new RestyleResult(Create(newDocument, newContext, options, cancellationToken), [], true) { Reason = FullRecomputeReason.NoNodeMap };
        }

        // An identity map is only a shortcut when the tree has the same shape: a node can keep its index and still have a new parent
        // (the last child of an earlier sibling moves into it), and then the shape change has to be found.
        if (oldToNew is not null && sameShape && IsIdentity(oldToNew, newDocument.NodeCount))
        {
            oldToNew = null;
        }

        StyleEngine engine = _engine;
        RuleDatabase? newDb = null;
        bool registered = false;
        bool everyElement = false;
        bool layersMoved = false;
        bool roots = _doc.Shadow.HasRoots || newDocument.Shadow.HasRoots;

        // The rules of a document with shadow roots name their trees by node index. While the sheets and the trees stay the same, the database is
        // kept and the new document's root indices are mapped to the old ones; otherwise it is gathered again, keeping each tree's number,
        // which is what a style remembers.
        bool reindexed = roots && (oldToNew is not null || !sameShape);
        bool gather = change.SheetsChanged;
        if (roots && !gather)
        {
            if (_doc.Shadow.HasRoots && newDocument.Shadow.HasRoots && TreeFrame.TryFollow(_doc, engine.FrameOf(_doc), newDocument, oldToNew, engine.Db, options, out TreeFrame? frame)
                && (change.Seed is { Moved.Length: 0 } || TreeFrame.KeepsSheetOrder(_doc, newDocument, oldToNew, options)))
            {
                engine.SetFrame(newDocument, frame);
            }
            else
            {
                gather = reindexed;
            }
        }

        RuleChanges? gathered = null;
        if (gather)
        {
            RuleGatherer gatherer = new RuleGatherer(newDocument, newContext, options, cancellationToken).Follow(_engine.Db, Compose(engine.FrameOf(_doc)?.RootOfKey, oldToNew));
            newDb = gatherer.Build();
            gathered = gatherer.Changes;
            engine = new StyleEngine(newDocument, newContext, newDb, options, _engine);
            FullRecomputeReason reason = FullReason(_engine.Db, newDb);
            if (reason == FullRecomputeReason.QuirksModeChanged)
            {
                return new RestyleResult(new DocumentStyles(newDocument, newContext, options, engine, null), [], true) { Reason = reason };
            }

            // Another layer order or other registrations can change any element, and nothing else that is kept from the view before: every
            // element is computed and compared, so that a renderer learns which ones differ, and where only custom properties do. Under
            // other registrations the same declarations still win where no changed rule reaches, so only those elements are matched again.
            everyElement = reason != FullRecomputeReason.None;
            layersMoved = reason == FullRecomputeReason.LayerOrderChanged;
            registered = everyElement && !SameRegistrations(_engine.Db, newDb);
        }

        RuleChanges? ruleChanges = newDb is null ? null : gathered ?? RuleChanges.Between(_engine.Db.Rules, newDb.Rules);
        int[]? newToOld = null;
        DocumentStyles fallback = this;
        if (oldToNew is not null)
        {
            newToOld = Inverse(oldToNew, newDocument.NodeCount);

            fallback = Remapped(newDocument, newContext, engine, newToOld, oldToNew);
        }

        // The old rules are also matched against the new document. A tree has one number in both rule sets, so the view's map of numbers to
        // roots serves them both.
        var view = new DocumentStyles(newDocument, newContext, options, engine, fallback);
        if (!ReferenceEquals(fallback, this))
        {
            // The styles carried to new indices compute what they lack as part of this restyle.
            view._match.Budget = fallback._match.Budget;
        }

        if (view._match.BulkCache is { } bulk)
        {
            // A restyle matches a few elements: walking for their :has() beats marking the whole tree for every selector.
            bulk.HasWalked = [];
        }

        HashSet<int> affected = NodeSetPool.Rent();
        if (roots && newDb is not null)
        {
            AddTreesWithOtherRules(newDocument, _engine.Db, newDb, affected);
        }

        // Elements beside and below what came, went or moved. Their own content and ancestors are as before, so they are restyled only where a
        // selector that reads positions answers otherwise for them (AddPositionReach).
        HashSet<int> beside = NodeSetPool.Rent();
        ShapeNames? names = null;
        // The siblings whose own place changed, and the elements right beside a gap, where the edit says where the gaps are.
        HashSet<int>? positional = null;
        List<int>? neighbours = null;
        if (newToOld is not null)
        {
            if (change.Seed is { Gaps: not null } precise)
            {
                AddPreciseShape(newDocument, newToOld, precise, engine.StructureNeeds | _engine.StructureNeeds, engine.UsesStructure || _engine.UsesStructure, engine.UsesHas || _engine.UsesHas, engine.UsesStructureBelow || _engine.UsesStructureBelow, affected, beside, out HashSet<int>? siblings);
                positional = siblings;
                if (siblings is not null)
                {
                    neighbours = [];
                    foreach (ShapeGap g in precise.Gaps!)
                    {
                        foreach (int n in (ReadOnlySpan<int>)[g.Before, g.After])
                        {
                            if (n >= 0)
                            {
                                neighbours.Add(n);
                            }
                        }
                    }
                }

                names = NamesOfShape(newDocument, oldToNew!, newToOld, precise, siblings);
            }
            else if (change.Seed is { } seed)
            {
                AddSeededShape(newDocument, seed, engine.UsesStructure, engine.UsesStructureBelow || _engine.UsesStructureBelow, affected, beside);
            }
            else
            {
                AddShapeChanges(newDocument, oldToNew!, newToOld, engine.UsesStructure, engine.UsesStructureBelow || _engine.UsesStructureBelow, affected, beside);
            }
        }

        if (roots && newToOld is not null && (engine.UsesStructure || _engine.UsesStructure))
        {
            AddShadowTreesBeside(newDocument, affected, beside);
        }

        // :has() rules reach from a changed node to its ancestors and beside them (AddHasReach); the seeds are what the shape
        // change touched, before any attribute reach is added.
        // What a :has() argument reads is below or after its anchor, so the walk up to the anchors needs what came and went, the parents
        // and the neighbours. Only an argument that looks outside its anchor needs everything beside and below a gap as well.
        HasSeeds? hasSeeds = newToOld is not null && _engine.UsesHas ? new HasSeeds(affected, beside, neighbours) : null;

        // Pseudo-element rules are not part of an element's own style, so the reach below skips them. The elements they
        // can restyle are found the same way, in a second pass over the pseudo-element selectors only, and reported apart.
        bool anyPseudo = _engine.Db.PseudoIndex.Count > 0 || (engine.Db.PseudoIndex.Count > 0);
        HashSet<int>? pseudoAffected = anyPseudo ? NodeSetPool.Rent() : null;
        pseudoAffected?.UnionWith(affected);

        // While the rules and the trees stay, an element that was there and was edited only in ways its own cascade does not read is left
        // to the comparisons below: they look at the selectors that read what changed, and cascade it only where one answers otherwise.
        bool compareEdited = newDb is null && !roots;
        if (compareEdited && newToOld is not null && change.Seed is { Gaps: not null } edit)
        {
            LeaveEditedParents(newDocument, change.Elements, edit, newToOld, affected);
        }

        foreach (ElementChange ch in change.Elements)
        {
            if (ch.NodeIndex >= 0 && ch.NodeIndex < newDocument.NodeCount && newDocument.Arena.Kind[ch.NodeIndex] == (byte)NodeKind.Element
                && !(compareEdited && CascadesAsBefore(ch, newToOld)))
            {
                affected.Add(ch.NodeIndex);
            }
        }

        if (beside.Count > 0)
        {
            AddPositionReach(view, positional, beside, newToOld!, affected, pseudo: false, names, cancellationToken);
            if (pseudoAffected is not null)
            {
                AddPositionReach(view, positional, beside, newToOld!, pseudoAffected, pseudo: true, names, cancellationToken);

                // The pseudo-element rules of another tree (:host(), ::slotted(), ::part()) are not compared, so what they can style counts as changed.
                if (roots)
                {
                    foreach (Node e in view.ScopedCandidates())
                    {
                        if (beside.Contains(e.Index))
                        {
                            pseudoAffected.Add(e.Index);
                        }
                    }
                }
            }
        }

        if (pseudoAffected is not null)
        {
            foreach (ElementChange ch in change.Elements)
            {
                if (ch.NodeIndex >= 0 && ch.NodeIndex < newDocument.NodeCount && newDocument.Arena.Kind[ch.NodeIndex] == (byte)NodeKind.Element)
                {
                    pseudoAffected.Add(ch.NodeIndex);
                }
            }

            if (hasSeeds is not null)
            {
                AddHasReach(view, hasSeeds, newToOld, pseudoAffected, pseudo: true, names, cancellationToken);
            }

            AddSelectorReach(view, change, newToOld, pseudoAffected, cancellationToken, pseudo: true);
        }

        if (hasSeeds is not null)
        {
            AddHasReach(view, hasSeeds, newToOld, affected, pseudo: false, names, cancellationToken);
        }

        AddSelectorReach(view, change, newToOld, affected, cancellationToken);
        CarryFormAttributed(view, change);
        // An element removed and put back looks as before in the tree and has lost its top layer state.
        if (StateChainsChanged(view, oldToNew) || FullscreenReachChanged(view, oldToNew) || change.EndedStates is not null)
        {
            AddStateReach(view, newToOld, affected, pseudoAffected, cancellationToken);
        }

        if (newDb is not null && !layersMoved)
        {
            AddRuleReach(view, newDb, ruleChanges!, newToOld, affected, pseudoAffected, cancellationToken);
        }

        if (roots)
        {
            if (change.FlatSeeds is { Count: > 0 } flatSeeds)
            {
                AddFlatSeeds(newDocument, flatSeeds, affected);
            }

            // A moved host takes its shadow tree to other ancestors, which :host-context() there reads.
            foreach (int moved in change.Seed?.Moved ?? [])
            {
                foreach (int i in Subtree(newDocument, moved))
                {
                    affected.Add(i);
                    pseudoAffected?.Add(i);
                }
            }

            bool inPlace = newToOld is null || change.Seed is not null;
            bool compareScoped = MayMatchScopedRulesOtherwise(view, change, ruleChanges, oldToNew, newToOld);
            AddFlatParentChanges(view, newToOld, inPlace, affected);
            if (pseudoAffected is not null)
            {
                // ::slotted()::before and the like follow the slot: an element can keep its own style and lose its pseudo-element's.
                AddFlatParentChanges(view, newToOld, inPlace, pseudoAffected);
                if (compareScoped)
                {
                    AddScopedPseudoDifferences(view, newToOld, pseudoAffected, cancellationToken);
                }
            }

            if (compareScoped)
            {
                AddScopedDifferences(view, newToOld, affected, dynamicOnly: false, cancellationToken);
            }
            if (change.FlatSeeds is { Count: > 0 } || change.Seed is { Inserted.Length: > 0 } or { Moved.Length: > 0 } or { Parents.Length: > 0 })
            {
                AddHasSlottedReach(view, newToOld, affected, cancellationToken);
            }
        }

        // HTML 15.3.1: the hint of every link reads an attribute of the body element, so a change of it is a change of theirs.
        if (!string.Equals(PresentationalHints.BodyLinkColor(_doc), PresentationalHints.BodyLinkColor(newDocument), StringComparison.Ordinal))
        {
            foreach (Node e in AllElements(newDocument))
            {
                if (e.LocalName is "a" or "area")
                {
                    affected.Add(e.Index);
                }
            }
        }

        // After a gather, too, an element that is not listed only inherits something new: no changed rule reaches it, or what it reaches says what
        // its style holds already. A scoped @keyframes name is resolved by more than that, and a container query that reads custom properties
        // by the ancestors' (one that only reads sizes is followed by the worklist).
        bool reinherit = !layersMoved && MayReinherit(engine);
        // A kept style would answer for the registry it was built under, so with a new one every style is replaced.
        HashSet<int>? replace = null;
        HashSet<int>? inherit = null, every = null;
        if (everyElement)
        {
            every = NodeSetPool.Rent();
            foreach (Node e in AllElements(newDocument))
            {
                every.Add(e.Index);
                pseudoAffected?.Add(e.Index);
            }

            replace = registered ? every : null;
            if (layersMoved || (registered && !SameDeclarationsSurvive(_engine, engine, newDocument)))
            {
                affected.UnionWith(every);
            }
            else
            {
                inherit = every;
            }
        }

        ulong[]? customOnly = view.RunWorklist(affected, !ReferenceEquals(engine, _engine), cancellationToken, replace, inheritOnlyFrom: ReferenceEquals(engine, _engine) ? _doc : null, newToOld: newToOld, reinherit: reinherit, classify: true, visit: inherit);
        if (pseudoAffected is not null)
        {
            view.NameControls(pseudoAffected, ref customOnly);
        }

        var changed = new List<int>(view._overlay!.Keys);
        changed.Sort();
        List<int> pseudoList = [];
        if (pseudoAffected is not null)
        {
            pseudoAffected.UnionWith(changed);
            if (engine.Db.PseudoIndex.ContainsKey("selection") || engine.Db.PseudoIndex.ContainsKey("spelling-error") || engine.Db.PseudoIndex.ContainsKey("grammar-error")
                || engine.Db.PseudoIndex.Keys.Any(PseudoNames.IsNamedHighlightIndex))
            {
                AddHighlightDescendants(view._doc.Arena, pseudoAffected);
            }

            pseudoList.AddRange(pseudoAffected);
            pseudoList.Sort();
        }

        view.Flatten(changed);

        // A gather makes a new engine: the rules may differ. Without one, only the listed elements can have other pseudo-element styles.
        if (ReferenceEquals(engine, _engine))
        {
            view._pseudo = _pseudo.Carry(oldToNew, pseudoAffected is null ? changed : pseudoList, newDocument.Shadow.HasRoots ? i => !PseudoNames.InShadowScope(newDocument, i) : null);
        }

        // Nothing keeps a set: what is handed on was copied from them.
        NodeSetPool.Return(affected);
        NodeSetPool.Return(beside);
        NodeSetPool.Return(positional);
        NodeSetPool.Return(every);
        NodeSetPool.Return(pseudoAffected);
        return new RestyleResult(view, changed, false, pseudoList) { CustomPropertiesOnly = Marked(changed, customOnly) };
    }

    // Pairs of old and new styles found alike while restyling; a power of two. A pair that was pushed out is compared again.
    private const int PairCacheSize = 256;

    private static bool IsMarked(ulong[] bits, int index) => (bits[index >> 6] & (1UL << index)) != 0;

    // A shadow tree whose sheets are now those of other trees, or no longer are, reads another set of rules, though no rule may have been added
    // or removed. Its host and everything below the host can be reached by them (:host, ::slotted() and the trees inside).
    private static void AddTreesWithOtherRules(Document newDoc, RuleDatabase before, RuleDatabase now, HashSet<int> affected)
    {
        Arena a = newDoc.Arena;
        var below = new Stack<int>();
        foreach ((int tree, int root) in now.TreeRoots)
        {
            // A tree taken in without a gather is not listed by the rules before, and read none of them.
            bool other = before.TreeRoots.ContainsKey(tree) ? before.ScopeOf(tree) != now.ScopeOf(tree)
                : tree >= before.NextTreeId && now.ScopeOf(tree) != tree && now.ScopeOf(tree) > 0;
            if (other)
            {
                below.Push(a.Aux[root]);
            }
        }

        var seen = new HashSet<int>();
        while (below.Count > 0)
        {
            int n = below.Pop();
            if (!seen.Add(n))
            {
                continue;
            }

            if (a.Kind[n] == (byte)NodeKind.Element)
            {
                affected.Add(n);
                int shadow = a.Aux[n];
                if (shadow >= 0 && a.Kind[shadow] == (byte)NodeKind.ShadowRoot)
                {
                    below.Push(shadow);
                }
            }

            for (int c = a.First[n]; c >= 0; c = a.Next[c])
            {
                below.Push(c);
            }
        }
    }

    // Those of the indices whose bit is set, in the order given.
    private static int[] Marked(List<int> indices, ulong[]? bits)
    {
        if (bits is null)
        {
            return [];
        }

        int count = 0;
        foreach (ulong word in bits)
        {
            count += BitOperations.PopCount(word);
        }

        var marked = new int[count];
        int n = 0;
        foreach (int i in indices)
        {
            if (IsMarked(bits, i))
            {
                marked[n++] = i;
            }
        }

        return marked;
    }

    // Where the old rules' trees are in the new document: by key in the old one, then by node from old to new.
    private static int[]? Compose(int[]? rootOfKey, int[]? oldToNew)
    {
        if (rootOfKey is null || oldToNew is null)
        {
            return rootOfKey ?? oldToNew;
        }

        var map = new int[rootOfKey.Length];
        for (int i = 0; i < map.Length; i++)
        {
            map[i] = rootOfKey[i] >= 0 ? oldToNew[rootOfKey[i]] : -1;
        }

        return map;
    }

    // What of the old rules the styles of elements no rule change reaches still depend on.
    private static FullRecomputeReason FullReason(RuleDatabase old, RuleDatabase now)
    {
        if (now.Quirks != old.Quirks)
        {
            return FullRecomputeReason.QuirksModeChanged;
        }

        // A tree that came or went orders no one else's layers, so only those in both are compared: the document (0) and the shadow trees, each
        // under the scope it reads its rules from.
        if (now.LayerSignatures.TryGetValue(0, out string? layers) && (!old.LayerSignatures.TryGetValue(0, out string? had) || had != layers))
        {
            return FullRecomputeReason.LayerOrderChanged;
        }

        foreach (int tree in now.TreeRoots.Keys)
        {
            if (old.TreeRoots.ContainsKey(tree) && now.ScopeOf(tree) > 0 && old.ScopeOf(tree) > 0 && now.LayerSignatures.TryGetValue(now.ScopeOf(tree), out string? inner)
                && old.LayerSignatures.TryGetValue(old.ScopeOf(tree), out string? before) && before != inner)
            {
                return FullRecomputeReason.LayerOrderChanged;
            }
        }

        return SameRegistrations(old, now)
            ? FullRecomputeReason.None
            : FullRecomputeReason.RegisteredPropertiesChanged;
    }

    // A declaration whose value does not match the registered syntax is dropped before the cascade ranks, so other registrations can make
    // another declaration win without any rule having changed. Only declarations of the names whose syntax changed are parsed for this: a
    // large sheet holds mostly rules that no element ever had parsed.
    private static bool SameDeclarationsSurvive(StyleEngine was, StyleEngine now, Document doc)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        AddOtherSyntax(was.Registry, now.Registry);
        AddOtherSyntax(now.Registry, was.Registry);
        if (names.Count == 0)
        {
            return true;
        }

        foreach (StyleRule rule in now.Db.Rules)
        {
            foreach (CssNode d in rule.DeclNodes)
            {
                // Two hyphens, or an escape that may spell them.
                ReadOnlySpan<char> raw = d.Raw;
                if ((raw.StartsWith("--", StringComparison.Ordinal) || raw.Contains('\\')) && names.Contains(d.Name))
                {
                    if (!Alike(rule))
                    {
                        return false;
                    }

                    break;
                }
            }
        }

        foreach (Node e in AllElements(doc))
        {
            if (e.FindAttr(N.Style) is int at && at >= 0 && MayDeclare(e.AttrValue(at)) && now.OwnRules(e).Style is { } inline && !Alike(inline))
            {
                return false;
            }
        }

        return true;

        // The registrations of a that drop values and are not in b with the same syntax.
        void AddOtherSyntax(PropertyRegistry? a, PropertyRegistry? b)
        {
            foreach (RegisteredProperty p in a?.All ?? [])
            {
                if (!p.IsUniversal && (b is null || !b.TryGet(p.Name, out RegisteredProperty? q) || q!.Syntax != p.Syntax))
                {
                    names.Add(p.Name);
                }
            }
        }

        bool MayDeclare(ReadOnlySpan<char> style)
        {
            if (style.Contains('\\'))
            {
                return true;
            }

            foreach (string name in names)
            {
                if (style.Contains(name, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        bool Alike(StyleRule rule)
        {
            foreach (ParsedDeclaration d in rule.Parsed)
            {
                foreach (StyleValue v in d.Values)
                {
                    if (v.CustomName is { } name && names.Contains(name) && (was.Registry?.Survives(v, name) ?? true) != (now.Registry?.Survives(v, name) ?? true))
                    {
                        return false;
                    }
                }
            }

            return true;
        }
    }

    private static bool SameRegistrations(RuleDatabase old, RuleDatabase now)
    {
        Dictionary<string, RegisteredProperty> a = old.PropertyRules, b = now.PropertyRules;
        if (a.Count != b.Count)
        {
            return false;
        }

        foreach ((string name, RegisteredProperty p) in a)
        {
            if (!b.TryGetValue(name, out RegisteredProperty? q) || p.Syntax != q.Syntax || p.Inherits != q.Inherits || p.InitialValue != q.InitialValue)
            {
                return false;
            }
        }

        return true;
    }

    // A restyled view reads what it did not replace from the view before, and a page restyles thousands of times. So the overlays are
    // merged, which keeps a read one step deep and lets the views between be collected; an overlay that has grown large becomes an array.
    private void Flatten(List<int>? changed)
    {
        if (_fallback?._overlay is null && (_fallback?._fallback is null))
        {
            return;
        }

        if (changed is not null)
        {
            _changed = [.. changed];
        }

        // The views merged away here take their counts with them: keep one that ran out.
        if (_fallback.ExceededBudget() is { } ran)
        {
            _match.Budget = ran;
        }

        while (_fallback is { _fallback: not null } below)
        {
            if (below._overlay is { } theirs)
            {
                foreach ((int index, ComputedStyle style) in theirs)
                {
                    _overlay!.TryAdd(index, style);
                }
            }
            else
            {
                break;
            }

            _fallback = below._fallback;
        }

        if (_overlay!.Count > (_doc.NodeCount / 8) + 64 && _fallback is { _overlay: null } dense)
        {
            NodeSlots<ComputedStyle?> styles = Carried(_doc, null, null);
            _styles = styles;
            _overlay = null;
            _fallback = null;
        }
    }

    // The styles of a document as a table for its nodes, or for those of the next document where newToOld says which node each was
    // (-1 for a new one). For the next document, a style not computed yet is computed here, from the document it belongs to. A piece of the table whose nodes are all where they were
    // is taken over unlooked at, and nodes that moved together are copied together, so the cost follows what changed and not the document.
    private NodeSlots<ComputedStyle?> Carried(Document doc, int[]? newToOld, int[]? oldToNew)
    {
        // The dense table at the bottom, and what the views above it have in its place, the upper ones last.
        DocumentStyles bottom = this;
        var above = new List<Dictionary<int, ComputedStyle>>(2);
        while (bottom._styles is null)
        {
            above.Add(bottom._overlay!);
            bottom = bottom._fallback!;
        }

        NodeSlots<ComputedStyle?> prior = bottom._styles;
        var own = new List<(int Index, int Depth, ComputedStyle Style)>();
        for (int depth = 0; depth < above.Count; depth++)
        {
            foreach ((int index, ComputedStyle style) in above[depth])
            {
                int now = oldToNew is null ? index : index < oldToNew.Length ? oldToNew[index] : -1;
                if (now >= 0 && now < doc.NodeCount && (newToOld is null || newToOld[now] == index))
                {
                    own.Add((now, depth, style));
                }
            }
        }

        // By node, and of one node's the upper view's last.
        own.Sort(static (x, y) => x.Index != y.Index ? x.Index.CompareTo(y.Index) : y.Depth.CompareTo(x.Depth));

        var styles = new NodeSlots<ComputedStyle?>(doc.NodeCount);
        ComputedStyle?[]? values = null;
        ReadOnlySpan<byte> kinds = doc.Arena.Kind.AsSpan(0, doc.NodeCount), was = _doc.Arena.Kind.AsSpan(0, _doc.NodeCount);
        int nextOwn = 0, size = NodeSlots<ComputedStyle?>.PieceSize;
        for (int piece = 0; piece < styles.PieceCount; piece++)
        {
            int first = piece * size, length = Math.Min(size, styles.Length - first);
            bool patched = nextOwn < own.Count && own[nextOwn].Index < first + length;
            if (!patched && first + length <= was.Length && (newToOld is null || IndexRuns.Length(newToOld.AsSpan(first, length), first) == length)
                && kinds.Slice(first, length).SequenceEqual(was.Slice(first, length)) && styles.TryTake(piece, prior))
            {
                continue;
            }

            RestyleWork.Carried += length;
            values ??= new ComputedStyle?[size];
            Array.Clear(values);
            for (int i = 0; i < length;)
            {
                int old = newToOld is null ? first + i : newToOld[first + i];
                int run = 1;
                if (old >= 0)
                {
                    while (i + run < length && (newToOld is null ? first + i + run : newToOld[first + i + run]) == old + run)
                    {
                        run++;
                    }

                    run = Math.Max(1, Math.Min(run, prior.Length - old));
                    if (old < prior.Length)
                    {
                        prior.CopyTo(old, values.AsSpan(i, run));
                    }
                }

                i += run;
            }

            for (; nextOwn < own.Count && own[nextOwn].Index < first + length; nextOwn++)
            {
                values[own[nextOwn].Index - first] = own[nextOwn].Style;
            }

            // In document order, so that a parent's style is there for its children.
            for (int i = 0; i < length; i++)
            {
                if (kinds[first + i] != (byte)NodeKind.Element)
                {
                    values[i] = null;
                }
                else if (values[i] is null && newToOld is not null && newToOld[first + i] is >= 0 and int old)
                {
                    values[i] = StyleOf(old);
                }
            }

            bool complete = true;
            for (int i = 0; complete && i < length; i++)
            {
                complete = values[i] is not null || kinds[first + i] != (byte)NodeKind.Element;
            }

            styles.Fill(piece, values, prior, complete);
        }

        return styles;
    }

    private static bool IsMap(int[] map, int newCount) => !map.AsSpan().ContainsAnyExceptInRange(-1, newCount - 1);

    private static bool IsIdentity(int[] map, int newCount) => map.Length == newCount && IndexRuns.Length(map, 0) == newCount;

    // The inverse of a map: for each new node the old one it was, or -1.
    private static int[] Inverse(int[] oldToNew, int newCount)
    {
        var newToOld = new int[newCount];
        Array.Fill(newToOld, -1);
        for (int o = 0; o < oldToNew.Length;)
        {
            int to = oldToNew[o];
            if (to < 0)
            {
                o++;
                continue;
            }

            int run = IndexRuns.Length(oldToNew.AsSpan(o, Math.Min(oldToNew.Length - o, newCount - to)), to);
            IndexRuns.Fill(newToOld.AsSpan(to, run), o);
            o += run;
        }

        return newToOld;
    }

    /// <summary>The old styles carried over to the new document's node indices; elements without an old counterpart compute when read.</summary>
    private DocumentStyles Remapped(Document newDocument, StyleContext context, StyleEngine engine, int[] newToOld, int[] oldToNew)
    {
        var mid = new DocumentStyles(newDocument, context, _options, engine, null);
        mid._styles = Carried(newDocument, newToOld, oldToNew);
        return mid;
    }

    // Elements the tree edit itself touches: new, moved, or next to something that was added, removed or moved (CSS Selectors 4
    // sibling combinators and position pseudo-classes), and the parents whose child list changed (:empty).
    private void AddShapeChanges(Document newDoc, int[] oldToNew, int[] newToOld, bool structural, bool below, HashSet<int> affected, HashSet<int> beside)
    {
        Arena na = newDoc.Arena;
        Arena oa = _doc.Arena;
        var parentsTouched = new HashSet<int>();
        for (int n = 0; n < newToOld.Length; n++)
        {
            int o = newToOld[n];
            int np = na.Parent[n];
            bool isElement = na.Kind[n] == (byte)NodeKind.Element;
            bool touched = o < 0, placed = touched;
            if (!touched && isElement)
            {
                int op = oa.Parent[o];
                placed = op < 0 ? np >= 0 : np < 0 || oldToNew[op] != np;
                touched = placed || PrevElementMapped(oa, oldToNew, o) != PrevElement(na, n);
            }

            if (touched)
            {
                if (isElement && !placed)
                {
                    beside.Add(n);
                }
                else if (isElement)
                {
                    // Under a new parent an element has new ancestors, and so has everything inside it.
                    for (int i = n; i >= 0; i = Node.NextPreorder(na, i, n))
                    {
                        if (na.Kind[i] == (byte)NodeKind.Element)
                        {
                            affected.Add(i);
                        }
                    }
                }

                if (np >= 0)
                {
                    parentsTouched.Add(np);
                }
            }
        }

        // Removed nodes touch the parent they left.
        for (int o = 0; o < oldToNew.Length; o++)
        {
            if (oldToNew[o] < 0 && oa.Parent[o] >= 0 && oldToNew[oa.Parent[o]] is var p and >= 0)
            {
                parentsTouched.Add(p);
            }
        }

        ExpandTouchedParents(na, parentsTouched, structural, below, affected, beside);
    }

    // The elements a tree edit seeds directly: inserted subtrees, moved elements, and the parents whose child list changed. Equal in effect to
    // the comparison above when the caller names exactly what changed.
    private static void AddSeededShape(Document newDoc, ShapeSeed seed, bool structural, bool below, HashSet<int> affected, HashSet<int> beside)
    {
        Arena na = newDoc.Arena;
        var stack = new Stack<int>();
        // A moved subtree has new ancestors, so everything in it is looked at, like an inserted one.
        foreach (int r in seed.Inserted.Concat(seed.Moved))
        {
            stack.Push(r);
            while (stack.Count > 0)
            {
                int n = stack.Pop();
                if (na.Kind[n] == (byte)NodeKind.Element)
                {
                    affected.Add(n);
                }

                for (int c = na.First[n]; c >= 0; c = na.Next[c])
                {
                    stack.Push(c);
                }
            }
        }

        ExpandTouchedParents(na, [.. seed.Parents], structural, below, affected, beside);
    }

    // What a tree edit can change among the siblings, looked up from the places it changed (ShapeSeed.Gaps) instead of by restyling every child of
    // each touched parent: only the neighbours and the sides of the list the rules read (see StructureNeeds). Equal in effect to
    // AddSeededShape for these rules.
    private void AddPreciseShape(Document newDoc, int[] newToOld, ShapeSeed seed, StructureNeeds needs, bool structural, bool hasRules, bool below, HashSet<int> affected, HashSet<int> beside, out HashSet<int>? positional)
    {
        positional = null;
        Arena na = newDoc.Arena;
        var stack = new Stack<int>();
        // A moved subtree has new ancestors and a new place, so everything in it is looked at, like an inserted one.
        foreach (int r in seed.Inserted.Concat(seed.Moved))
        {
            stack.Push(r);
            while (stack.Count > 0)
            {
                int n = stack.Pop();
                if (na.Kind[n] == (byte)NodeKind.Element)
                {
                    affected.Add(n);
                }

                for (int c = na.First[n]; c >= 0; c = na.Next[c])
                {
                    stack.Push(c);
                }
            }
        }

        foreach (int p in seed.Parents)
        {
            if (na.Kind[p] == (byte)NodeKind.Element)
            {
                affected.Add(p);
            }
        }

        if (!structural)
        {
            return;
        }

        // The siblings whose match can differ, and the parents that became or stopped being empty.
        HashSet<int> siblings = NodeSetPool.Rent();
        positional = siblings;
        void Add(int i)
        {
            if (i >= 0 && siblings.Add(i))
            {
                beside.Add(i);
            }
        }

        bool neighbours = hasRules || (needs & (StructureNeeds.Edge | StructureNeeds.Next)) != 0;
        bool later = (needs & StructureNeeds.Later) != 0, earlier = (needs & StructureNeeds.Earlier) != 0, ofType = (needs & StructureNeeds.EdgeOfType) != 0;
        HashSet<int>? laterSeen = later ? NodeSetPool.Rent() : null, earlierSeen = earlier ? NodeSetPool.Rent() : null;
        foreach (ShapeGap g in seed.Gaps!)
        {
            if (neighbours)
            {
                Add(g.Before);
                Add(g.After);
            }

            if (later)
            {
                for (int c = g.After; c >= 0; c = na.Next[c])
                {
                    if (na.Kind[c] == (byte)NodeKind.Element)
                    {
                        if (!laterSeen!.Add(c))
                        {
                            break;
                        }

                        Add(c);
                    }
                }
            }

            if (earlier)
            {
                for (int c = g.Before; c >= 0; c = na.Prev[c])
                {
                    if (na.Kind[c] == (byte)NodeKind.Element)
                    {
                        if (!earlierSeen!.Add(c))
                        {
                            break;
                        }

                        Add(c);
                    }
                }
            }

            // The first or last element of a type changes hands between the elements of that type: the nearest ones on each side.
            if (ofType && g.Type is { } type)
            {
                for (int c = g.Before; c >= 0; c = na.Prev[c])
                {
                    if (na.Kind[c] == (byte)NodeKind.Element && new Node(newDoc, c).LocalName == type)
                    {
                        Add(c);
                        break;
                    }
                }

                for (int c = g.After; c >= 0; c = na.Next[c])
                {
                    if (na.Kind[c] == (byte)NodeKind.Element && new Node(newDoc, c).LocalName == type)
                    {
                        Add(c);
                        break;
                    }
                }
            }
        }

        NodeSetPool.Return(laterSeen);
        NodeSetPool.Return(earlierSeen);

        // A parent that became or stopped being empty: what an :empty before a combinator reaches is every later sibling and everything below.
        bool emptyReach = (needs & StructureNeeds.EmptyReach) != 0;
        if (emptyReach)
        {
            foreach (int p in seed.Parents)
            {
                int o = p < newToOld.Length ? newToOld[p] : -1;
                if (o >= 0 && na.Kind[p] == (byte)NodeKind.Element && IsEmptyElement(newDoc, p) != IsEmptyElement(_doc, o))
                {
                    Add(p);
                    for (int c = na.Next[p]; c >= 0; c = na.Next[c])
                    {
                        if (na.Kind[c] == (byte)NodeKind.Element)
                        {
                            Add(c);
                        }
                    }
                }
            }
        }

        // A selector such as "li:last-child a" matches the descendants of a sibling by that sibling's position.
        if (!below && !emptyReach)
        {
            return;
        }

        HashSet<int> seen = NodeSetPool.Rent();
        foreach (int s in siblings)
        {
            if (!seen.Add(s))
            {
                continue;
            }

            stack.Push(s);
            while (stack.Count > 0)
            {
                int q = stack.Pop();
                for (int c = na.First[q]; c >= 0; c = na.Next[c])
                {
                    if (na.Kind[c] == (byte)NodeKind.Element)
                    {
                        beside.Add(c);
                        if (seen.Add(c))
                        {
                            stack.Push(c);
                        }
                    }
                }
            }
        }

        NodeSetPool.Return(seen);
    }

    // Selectors 4 :empty: no element children and no text with data (comments and processing instructions do not count).
    private static bool IsEmptyElement(Document doc, int el)
    {
        Arena a = doc.Arena;
        for (int c = a.First[el]; c >= 0; c = a.Next[c])
        {
            byte k = a.Kind[c];
            if (k == (byte)NodeKind.Element || (k == (byte)NodeKind.Text && new Node(doc, c).Data.Length > 0))
            {
                return false;
            }
        }

        return true;
    }

    private static void ExpandTouchedParents(Arena na, HashSet<int> parentsTouched, bool structural, bool below, HashSet<int> affected, HashSet<int> beside)
    {
        // With "below", everything under a touched parent is affected too: a selector such as "li:last-child a" or
        // "li + li > a" matches the descendants of a sibling by that sibling's position (Selectors 4 sections 14 and 16).
        // Each element is visited once, however many touched parents it sits under.
        HashSet<int>? seen = below ? [] : null;
        var stack = new Stack<int>();
        foreach (int p in parentsTouched)
        {
            if (na.Kind[p] == (byte)NodeKind.Element)
            {
                affected.Add(p);
            }

            if (!structural)
            {
                continue;
            }

            if (seen is not null && !seen.Add(p))
            {
                continue;
            }

            stack.Push(p);
            while (stack.Count > 0)
            {
                int q = stack.Pop();
                for (int c = na.First[q]; c >= 0; c = na.Next[c])
                {
                    if (na.Kind[c] != (byte)NodeKind.Element)
                    {
                        continue;
                    }

                    beside.Add(c);
                    if (seen is not null && seen.Add(c))
                    {
                        stack.Push(c);
                    }
                }
            }
        }
    }

    private static int PrevElement(Arena a, int i)
    {
        for (int p = a.Prev[i]; p >= 0; p = a.Prev[p])
        {
            if (a.Kind[p] == (byte)NodeKind.Element)
            {
                return p;
            }
        }

        return -1;
    }

    private static int PrevElementMapped(Arena a, int[] oldToNew, int o)
    {
        int p = PrevElement(a, o);
        return p < 0 ? -1 : oldToNew[p];
    }

    // A ::selection style inherits from the parent element's (highlight inheritance), so when an element's may differ, so may those of all
    // the elements below it.
    private static void AddHighlightDescendants(Arena a, HashSet<int> set)
    {
        var stack = new Stack<int>(set);
        while (stack.Count > 0)
        {
            for (int c = a.First[stack.Pop()]; c >= 0; c = a.Next[c])
            {
                if (a.Kind[c] == (byte)NodeKind.Element && set.Add(c))
                {
                    stack.Push(c);
                }
            }
        }
    }

    // The overrides without the top layer states that removal ended, for elements that are back in the document too.
    internal static FormStateOverrides EndStates(FormStateOverrides form, Document doc, IReadOnlyList<(int Index, FormStateKind Kind)> ended)
    {
        foreach ((int i, FormStateKind kind) in ended)
        {
            var element = new Node(doc, i);
            if (!form.IsEmpty && element.IsElement && kind switch
                {
                    FormStateKind.Fullscreen => form.GetFullscreen(element),
                    FormStateKind.Modal => form.GetModal(element),
                    _ => form.GetPopoverOpen(element),
                } is true)
            {
                form = form.With(new FormStateChange(element, kind, null));
            }
        }

        return form;
    }

    private static StyleContext Rebind(StyleContext c, Document doc, int[]? oldToNew)
    {
        Node Map(Node n)
        {
            int i = n.IsNull ? -1 : oldToNew is null ? n.Index : n.Index < oldToNew.Length ? oldToNew[n.Index] : -1;
            return i < 0 || i >= doc.NodeCount ? default : doc.GetNode(i);
        }

        StyleContext moved = c with { Focus = Map(c.Focus), Hover = Map(c.Hover), Active = Map(c.Active), Target = Map(c.Target), TargetCurrent = Map(c.TargetCurrent), TargetCurrentSet = NodeSet.From(c.TargetCurrentSet.Select(Map)), DisabledScrollButtons = ScrollButtonSet.From(c.DisabledScrollButtons.Select(p => (Map(p.Element), p.Kind))), FormState = c.FormState.Rebind(doc, oldToNew), ContainerSizes = c.ContainerSizes.Rebind(doc, oldToNew) };
        return c.VisitedSet is { } visited ? moved.WithVisitedLinks(visited.Select(Map)) : moved;
    }

    private static bool SameShape(Document a, Document b)
    {
        if (a.NodeCount != b.NodeCount)
        {
            return false;
        }

        Arena x = a.Arena;
        Arena y = b.Arena;
        int n = a.NodeCount;
        return x.Kind.AsSpan(0, n).SequenceEqual(y.Kind.AsSpan(0, n)) && x.Parent.AsSpan(0, n).SequenceEqual(y.Parent.AsSpan(0, n))
            && x.Name.AsSpan(0, n).SequenceEqual(y.Name.AsSpan(0, n)) && x.Ns.AsSpan(0, n).SequenceEqual(y.Ns.AsSpan(0, n))
            && x.Prev.AsSpan(0, n).SequenceEqual(y.Prev.AsSpan(0, n));
    }

    // Elements a change of attributes, text or custom element state can make match differently, by the invalidation sets of the
    // changed features (InvalidationMap): each names the selectors that read the feature and how far from the element their subjects are.
    private void AddSelectorReach(DocumentStyles view, StyleChange change, int[]? newToOld, HashSet<int> affected, CancellationToken ct, bool pseudo = false)
    {
        if (change.Elements.Count == 0)
        {
            return;
        }

        InvalidationMap map = _engine.Db.Invalidation;
        var plan = new InvalidationPlan();
        var attrs = new HashSet<string>(StringComparer.Ordinal);
        var tokens = new HashSet<string>(StringComparer.Ordinal);
        bool emptiness = map.Get(FeatureKind.Empty, string.Empty, pseudo).Count > 0;
        foreach (ElementChange ch in change.Elements)
        {
            int oldIdx = OldIndex(newToOld, ch.NodeIndex);
            if (oldIdx < 0 || oldIdx >= _doc.NodeCount || ch.NodeIndex >= view._doc.NodeCount || _doc.Arena.Kind[oldIdx] != (byte)NodeKind.Element)
            {
                continue;
            }

            // A change of text alone can make an element :empty or stop it being so without changing the shape of the tree.
            if (emptiness && IsEmptyElement(view._doc, ch.NodeIndex) != IsEmptyElement(_doc, oldIdx))
            {
                plan.Add(map.Get(FeatureKind.Empty, string.Empty, pseudo), ch.NodeIndex);
            }

            Node oldE = _doc.GetNode(oldIdx);
            Node newE = view._doc.GetNode(ch.NodeIndex);
            IEnumerable<string> names = ch.AttributeNames ?? AllAttributeNames(oldE, newE);
            foreach (string raw in names)
            {
                string name = raw.AsciiLower();
                attrs.Add(name);
                plan.Add(map.Get(FeatureKind.Attribute, name, pseudo), ch.NodeIndex);
                if (name == "class")
                {
                    tokens.Clear();
                    SymmetricDifference(oldE.GetAttribute("class"), newE.GetAttribute("class"), tokens);
                    foreach (string t in tokens)
                    {
                        plan.Add(map.Get(FeatureKind.Class, t, pseudo), ch.NodeIndex);
                    }
                }
                else if (name == "id")
                {
                    if (oldE.GetAttribute("id") is { Length: > 0 } a)
                    {
                        plan.Add(map.Get(FeatureKind.Id, a.AsciiLower(), pseudo), ch.NodeIndex);
                    }

                    if (newE.GetAttribute("id") is { Length: > 0 } b)
                    {
                        plan.Add(map.Get(FeatureKind.Id, b.AsciiLower(), pseudo), ch.NodeIndex);
                    }
                }
            }
        }

        // Form-state, :lang() and :dir() pseudo-classes read attributes the selector text does not name, on the element and on the ones around it.
        // Only the changes of an attribute one of them reads are followed.
        IReadOnlyList<Invalidation> state = map.Get(FeatureKind.State, string.Empty, pseudo);
        IReadOnlyList<Invalidation> custom = map.Get(FeatureKind.State, InvalidationMap.CustomStates, pseudo);
        if (state.Count > 0 || custom.Count > 0)
        {
            AddAttributeStateReach(view, change, newToOld, plan, state, custom, pseudo);
        }

        if (state.Count > 0)
        {
            AddContentStateReach(view, change, newToOld, plan, state, pseudo);
        }

        CompareMatches(view, plan, newToOld, affected, TurnCause.Feature, pseudo, ct);
    }

    // Form-state and :dir() pseudo-classes also read what an element holds: a form is invalid for the controls in it, a textarea's value and an
    // automatic direction are their text. So inserting, removing, moving and editing text can change them on elements no attribute edit names.
    private void AddContentStateReach(DocumentStyles view, StyleChange change, int[]? newToOld, InvalidationPlan plan, IReadOnlyList<Invalidation> state, bool pseudo)
    {
        Arena na = view._doc.Arena;
        bool content = false;
        bool everywhere = false;
        FormReach? reach = change.Seed is null || newToOld is null ? null : new FormReach(this, view, change, newToOld, state, plan, pseudo);
        var automatic = new List<int>();
        var seen = new HashSet<int>();
        foreach (ElementChange ch in change.Elements)
        {
            // An empty list of names stands for a change of the element's children or of their text.
            if (ch.AttributeNames is not { Count: 0 } || ch.NodeIndex < 0 || ch.NodeIndex >= view._doc.NodeCount)
            {
                continue;
            }

            content = true;
            Node changed = view._doc.GetNode(ch.NodeIndex);
            everywhere |= changed.Namespace == ElementNamespace.Html && changed.LocalName is "textarea" or "option" or "optgroup" or "select" or "output";
            for (int a = ch.NodeIndex; a >= 0 && na.Kind[a] == (byte)NodeKind.Element && seen.Add(a); a = na.Parent[a])
            {
                Node e = view._doc.GetNode(a);

                // A value is the text of all that is inside, so every control of these kinds above the change reads it.
                if (e.Namespace == ElementNamespace.Html && e.LocalName is "textarea" or "option" or "optgroup" or "select" or "output")
                {
                    reach?.Touch(OldIndex(newToOld, a), a);
                }

                if (e.Namespace == ElementNamespace.Html && (e.LocalName == "bdi" || string.Equals(e.GetAttribute("dir"), "auto", StringComparison.OrdinalIgnoreCase)))
                {
                    automatic.Add(a);
                }
            }
        }

        if (!content && reach is null)
        {
            return;
        }

        // Direction is inherited into shadow trees, which the walk below does not enter.
        if (automatic.Count > 0 && view._doc.Shadow.HasRoots)
        {
            plan.AddEverywhere(state);
            return;
        }

        // A control that came, went, moved or has other content reaches the controls, forms and fieldsets wherever they are (a form owner, a
        // radio group, a default button, validity), and no other element.
        if (reach is not null)
        {
            AddControlReach(reach, view, change, change.Seed!, newToOld!);
            reach.Finish();
        }
        else if (everywhere || HoldsChangedControls(view._doc, change, newToOld))
        {
            foreach (Node e in AllElements(view._doc))
            {
                if (IsControl(e))
                {
                    plan.Add(state, e.Index);
                }
            }
        }

        foreach (int root in automatic)
        {
            for (int i = root; i >= 0; i = Node.NextPreorder(na, i, root))
            {
                if (na.Kind[i] == (byte)NodeKind.Element)
                {
                    plan.Add(state, i);
                }
            }
        }
    }

    private static bool IsControl(Node e) => e.Namespace == ElementNamespace.Html
        && (e.LocalName is "input" or "select" or "textarea" or "button" or "option" or "optgroup" or "fieldset" or "legend" or "form" or "output"
            || (e.LocalName.Contains('-', StringComparison.Ordinal) && e.Document!.IsFormAssociatedCustomElement(e)));

    // Whether a form control came, went or moved: those reach the other controls of its form and radio group, and the form and fieldsets around it.
    private bool HoldsChangedControls(Document now, StyleChange change, int[]? newToOld)
    {
        if (newToOld is null)
        {
            return false;
        }

        Arena na = now.Arena;
        Arena oa = _doc.Arena;
        var survived = new bool[_doc.NodeCount];
        for (int n = 0; n < newToOld.Length; n++)
        {
            int o = newToOld[n];
            if (o >= 0)
            {
                survived[o] = true;
            }
            else if (na.Kind[n] == (byte)NodeKind.Element && IsControl(now.GetNode(n)))
            {
                return true;
            }
        }

        for (int o = 0; o < survived.Length; o++)
        {
            if (!survived[o] && oa.Kind[o] == (byte)NodeKind.Element && IsControl(_doc.GetNode(o)))
            {
                return true;
            }
        }

        foreach (int moved in change.Seed?.Moved ?? [])
        {
            for (int i = moved; i >= 0; i = Node.NextPreorder(na, i, moved))
            {
                if (na.Kind[i] == (byte)NodeKind.Element && IsControl(now.GetNode(i)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    // Stands in the list of changed attribute names for "the custom element state changed"; no attribute selector can name it.
    internal const string CustomStateChange = "\u0001custom-state";

    private void AddAttributeStateReach(DocumentStyles view, StyleChange change, int[]? newToOld, InvalidationPlan plan, IReadOnlyList<Invalidation> state, IReadOnlyList<Invalidation> custom, bool pseudo)
    {
        List<int>? read = null;
        List<string>? names = null;
        bool everywhere = false;
        foreach (ElementChange ch in change.Elements)
        {
            int oldIdx = OldIndex(newToOld, ch.NodeIndex);
            if (oldIdx < 0 || oldIdx >= _doc.NodeCount || ch.NodeIndex >= view._doc.NodeCount || _doc.Arena.Kind[oldIdx] != (byte)NodeKind.Element)
            {
                continue;
            }

            Node e = view._doc.GetNode(ch.NodeIndex);
            bool reads = false;
            if (ch.AttributeNames is null)
            {
                plan.Add(custom, ch.NodeIndex);
            }

            foreach (string raw in ch.AttributeNames ?? AllAttributeNames(_doc.GetNode(oldIdx), e))
            {
                string name = raw.AsciiLower();
                if (name == CustomStateChange)
                {
                    plan.Add(custom, ch.NodeIndex);

                    // An upgrade of a form-associated element also changes what the form pseudo-classes say about it and about its form.
                    everywhere |= view._doc.IsFormAssociatedCustomElement(e);
                }
                else if (name is "content" or "http-equiv" && e.LocalName == "meta")
                {
                    everywhere = true; // The pragma-set language is that of every element without one of its own (HTML 3.2.6.2).
                }
                // A state pseudo-class reads an id only as what a form attribute names (HTML 4.10.18.3): with no such attribute there is nothing to follow.
                else if (ReadByStatePseudoClass(name) && (name != "id" || HasFormAttributes(view, change)))
                {
                    reads = true;
                    (names ??= []).Add(name);
                }
            }

            if (reads)
            {
                (read ??= []).Add(ch.NodeIndex);
            }
        }

        if (state.Count == 0)
        {
            return;
        }

        // Where the elements whose state a change can reach are known, the selectors are followed from those.
        if (everywhere || (read is not null && StateReach(view, read, names!) is null))
        {
            plan.AddEverywhere(state);
        }
        else if (read is not null)
        {
            var reach = new FormReach(this, view, change, newToOld, state, plan, pseudo);
            foreach (int e in StateReach(view, read, names!)!)
            {
                reach.Add(e);
            }

            foreach (int e in read)
            {
                Node changed = view._doc.GetNode(e);
                if (IsControl(changed))
                {
                    reach.Touch(OldIndex(newToOld, e), e);
                }
                else
                {
                    reach.Around(view._doc, e, isOld: false);
                }
            }

            reach.Finish();
        }
    }

    // Attributes whose change reaches only the element, the elements below it (a disabled fieldset, a language, an editable host) and the ones above
    // it (a form or fieldset that is valid or not), as far as the state pseudo-classes read them. Others (name, type, form, selected, multiple, size,
    // and anything on a radio button, an option or a select) reach elements beside the one that changed (a radio group, the options of a select,
    // the default button of a form), which are not looked for, so every element is compared.
    private static bool ReachesNearOnly(string lowerName) =>
        lowerName is "checked" or "disabled" or "required" or "readonly" or "value" or "min" or "max" or "step" or "pattern" or "maxlength" or "minlength"
            or "placeholder" or "open" or "lang" or "dir" or "contenteditable" or "hidden" or "xml:lang" or "aria-disabled";

    private bool HasFormAttributes(DocumentStyles view, StyleChange change)
    {
        bool before = FormAttributed().Count > 0;
        CarryFormAttributed(view, change);
        return before || view.FormAttributed().Count > 0;
    }

    // The elements the state pseudo-class rules can match differently after edits of the named attributes of the changed elements, or null when
    // they cannot be named.
    private static List<int>? StateReach(DocumentStyles view, List<int> changed, List<string> names)
    {
        foreach (string a in names)
        {
            if (!ReachesNearOnly(a))
            {
                return null;
            }
        }

        var result = new List<int>();
        var seen = new HashSet<int>();
        var walked = new HashSet<int>();
        var stack = new Stack<int>();
        Arena arena = view._doc.Arena;
        foreach (int idx in changed)
        {
            Node e = view._doc.GetNode(idx);
            if (e.Namespace == ElementNamespace.Html
                && (e.LocalName is "select" or "option" or "optgroup" or "datalist" or "form"
                    || (e.LocalName == "input" && string.Equals(e.GetAttribute("type"), "radio", StringComparison.OrdinalIgnoreCase))))
            {
                return null;
            }

            // The element, what is below it (its shadow trees included: a language and a direction are inherited into them), and what is above it.
            stack.Push(idx);
            while (stack.Count > 0)
            {
                int n = stack.Pop();
                if (arena.Kind[n] == (byte)NodeKind.Element)
                {
                    if (!walked.Add(n))
                    {
                        continue;
                    }

                    if (seen.Add(n))
                    {
                        result.Add(n);
                    }

                    int root = arena.Aux[n];
                    if (root >= 0 && arena.Kind[root] == (byte)NodeKind.ShadowRoot)
                    {
                        stack.Push(root);
                    }
                }

                for (int c = arena.First[n]; c >= 0; c = arena.Next[c])
                {
                    stack.Push(c);
                }
            }

            // Above, only a direction taken from the content changes with it; forms and fieldsets are the caller's (FormReach).
            for (int a = arena.Parent[idx]; a >= 0; a = arena.Parent[a])
            {
                if (arena.Kind[a] == (byte)NodeKind.ShadowRoot)
                {
                    a = arena.Aux[a];
                }

                if (a >= 0 && arena.Kind[a] == (byte)NodeKind.Element)
                {
                    Node above = view._doc.GetNode(a);
                    if (above.Namespace == ElementNamespace.Html
                        && (above.LocalName == "bdi" || string.Equals(above.GetAttribute("dir"), "auto", StringComparison.OrdinalIgnoreCase)) && seen.Add(a))
                    {
                        result.Add(a);
                    }
                }
            }
        }

        return result;
    }

    // Elements whose :has() selectors match differently after a change of the tree shape (Selectors 4 section 4.5): the anchor is
    // an ancestor of what changed (or, for a relative selector with a sibling combinator, an earlier sibling of one), and the
    // selector's subject is where its combinators lead from the anchor.
    // The names of what came, went and moved and of what can have a new place, for leaving out the selectors the change cannot turn.
    private ShapeNames NamesOfShape(Document newDoc, int[] oldToNew, int[] newToOld, ShapeSeed seed, HashSet<int>? siblings)
    {
        var names = new ShapeNames();
        Arena na = newDoc.Arena;
        foreach (int r in seed.Inserted.Concat(seed.Moved))
        {
            for (int i = r; i >= 0; i = Node.NextPreorder(na, i, r))
            {
                if (na.Kind[i] == (byte)NodeKind.Element)
                {
                    names.Changed.Add(new Node(newDoc, i));
                    if (newToOld[i] >= 0)
                    {
                        names.Changed.Add(_doc.GetNode(newToOld[i]));
                    }
                }
            }
        }

        for (int o = 0, gone; (gone = oldToNew.AsSpan(o).IndexOf(-1)) >= 0;)
        {
            o += gone;
            if (_doc.Arena.Kind[o] == (byte)NodeKind.Element)
            {
                names.Changed.Add(_doc.GetNode(o));
            }

            o++;
        }

        void Take(ElementNames into, int i)
        {
            if (na.Kind[i] == (byte)NodeKind.Element)
            {
                into.Add(new Node(newDoc, i));
                if (newToOld[i] >= 0)
                {
                    into.Add(_doc.GetNode(newToOld[i]));
                }
            }
        }

        foreach (int p in seed.Parents)
        {
            Take(names.Parents, p);
            Take(names.Beside, p);
        }

        if (siblings is not null)
        {
            foreach (int s in siblings)
            {
                Take(names.Beside, s);
            }
        }

        return names;
    }

    // Where the walk to :has() anchors starts: from All for an argument that looks outside its anchor, from Near for the others.
    private sealed class HasSeeds
    {
        public readonly List<int> All;
        public readonly List<int> Near;

        public HasSeeds(HashSet<int> affected, HashSet<int> beside, List<int>? neighbours)
        {
            All = [.. affected];
            foreach (int e in beside)
            {
                if (!affected.Contains(e))
                {
                    All.Add(e);
                }
            }

            if (neighbours is null)
            {
                Near = All;
                return;
            }

            Near = [.. affected];
            foreach (int n in neighbours)
            {
                if (!affected.Contains(n))
                {
                    Near.Add(n);
                }
            }
        }
    }

    private void AddHasReach(DocumentStyles view, HasSeeds seeds, int[]? newToOld, HashSet<int> affected, bool pseudo, ShapeNames? names, CancellationToken ct)
    {
        // A change of attributes or text alone leaves the tree's shape as it was, so there is nothing to follow it from.
        if (seeds.All.Count == 0)
        {
            return;
        }

        IReadOnlyList<Invalidation> has = _engine.Db.Invalidation.Get(FeatureKind.Has, string.Empty, pseudo);
        if (names is not null)
        {
            has = ShapeNames.Relevant(has, names.Changed.CanTurnHas);
        }

        if (has.Count == 0)
        {
            return;
        }

        var plan = new InvalidationPlan();
        foreach (Invalidation set in has)
        {
            plan.AddFromAll(set, set.Reach.Outside ? seeds.All : seeds.Near);
        }

        CompareMatches(view, plan, newToOld, affected, TurnCause.Has, pseudo, ct);
    }

    // CSS Scoping 1: a shadow tree's rules can read where its host stands (:host(:first-child) p), so the trees of the hosts an edit came near
    // are looked at too, and those inside them.
    private static void AddShadowTreesBeside(Document newDoc, HashSet<int> affected, HashSet<int> beside)
    {
        Arena a = newDoc.Arena;
        var roots = new Stack<int>();
        void Take(int e)
        {
            int root = a.Kind[e] == (byte)NodeKind.Element ? a.Aux[e] : -1;
            if (root >= 0 && a.Kind[root] == (byte)NodeKind.ShadowRoot)
            {
                roots.Push(root);
            }
        }

        foreach (int e in affected)
        {
            Take(e);
        }

        foreach (int e in beside)
        {
            Take(e);
        }

        while (roots.TryPop(out int root))
        {
            for (int i = Node.NextPreorder(a, root, root); i >= 0; i = Node.NextPreorder(a, i, root))
            {
                if (a.Kind[i] == (byte)NodeKind.Element)
                {
                    beside.Add(i);
                    Take(i);
                }
            }
        }
    }

    // Adds those of the elements that match a selector reading positions (+, ~, :empty, :nth-* and the like, Selectors 4 sections 14 and 16)
    // differently in the old and the new document.
    private void AddPositionReach(DocumentStyles view, HashSet<int>? siblings, HashSet<int> beside, int[] newToOld, HashSet<int> affected, bool pseudo, ShapeNames? names, CancellationToken ct)
    {
        IReadOnlyList<Invalidation> sets = _engine.Db.Invalidation.Get(FeatureKind.Position, string.Empty, pseudo);
        if (names is not null)
        {
            sets = ShapeNames.Relevant(sets, c => names.Beside.CanMove(c, names.Parents));
        }

        if (sets.Count == 0)
        {
            return;
        }

        Arena a = view._doc.Arena;
        var matches = new Matches();
        int count = 0;
        foreach (Invalidation set in sets)
        {
            // Where the edit says which siblings moved, a selector is followed below them only from those it answers otherwise at.
            TurnProbes? probes = siblings is null || !set.Reach.Outside ? null : set.Probes(TurnCause.Position);
            if (probes is not null)
            {
                foreach (int s in siblings!)
                {
                    int was = newToOld[s];
                    if (was < 0)
                    {
                        continue;
                    }

                    if ((++count & 255) == 0)
                    {
                        ct.ThrowIfCancellationRequested();
                    }

                    bool[]? turned = null;
                    Node at = view._doc.GetNode(s);
                    for (int spread = 0; spread < probes.Probes.Length; spread++)
                    {
                        Probe(view, was, at, probes, spread, pseudo, matches, ref turned, set.Selectors.Count);
                    }

                    if (turned is null || probes.Marked(turned) is not { } part)
                    {
                        continue;
                    }

                    Compare(s, part.Index);
                    for (int i = Node.NextPreorder(a, s, s); i >= 0; i = Node.NextPreorder(a, i, s))
                    {
                        if (a.Kind[i] == (byte)NodeKind.Element)
                        {
                            Compare(i, part.Index);
                        }
                    }
                }
            }

            if ((probes is null ? set : probes.Opaque) is not { } blind)
            {
                continue;
            }

            // A selector that reads the positions of its subjects alone says nothing new about what is inside the siblings that moved.
            RuleIndex index = blind.Index;
            IEnumerable<int> elements = siblings is null ? beside
                : !set.Reach.Outside ? siblings
                : blind.Pivots is { } pivots ? WithInside(view._doc, siblings, newToOld, pivots)
                : beside;
            foreach (int e in elements)
            {
                Compare(e, index);
            }
        }

        void Compare(int e, RuleIndex index)
        {
            if ((++count & 255) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            int oi = newToOld[e];
            if (oi < 0 || affected.Contains(e))
            {
                return;
            }

            RestyleWork.Compared++;
            StyleEngine.MatchSet(_doc.GetNode(oi), index, _match, matches.Candidates, matches.Old, pseudo);
            StyleEngine.MatchSet(view._doc.GetNode(e), index, view._match, matches.Candidates, matches.New, pseudo);
            if (!SameMatches(matches.Old, matches.New))
            {
                affected.Add(e);
            }
        }
    }

    // The siblings, with everything inside those of them that one of the pivot names can be, before the change or after it.
    private HashSet<int> WithInside(Document now, HashSet<int> siblings, int[] newToOld, PivotNames pivots)
    {
        Arena a = now.Arena;
        var found = new HashSet<int>(siblings);
        foreach (int s in siblings)
        {
            if (!pivots.Has(new Node(now, s)) && !(newToOld[s] >= 0 && pivots.Has(_doc.GetNode(newToOld[s]))))
            {
                continue;
            }

            for (int i = Node.NextPreorder(a, s, s); i >= 0; i = Node.NextPreorder(a, i, s))
            {
                if (a.Kind[i] == (byte)NodeKind.Element)
                {
                    found.Add(i);
                }
            }
        }

        return found;
    }

    // Adds the elements the plan reaches that match some of its selectors differently in the old and the new document. Elements
    // without an old counterpart are new and are in the affected set already.
    private void CompareMatches(DocumentStyles view, InvalidationPlan plan, int[]? newToOld, HashSet<int> affected, TurnCause cause, bool pseudo, CancellationToken ct)
    {
        if (plan.IsEmpty)
        {
            return;
        }

        // The old match context belongs to the old document; the new one to the new document.
        var cand = new List<List<RuleSel>>();
        var oldM = new List<RuleSel>();
        var newM = new List<RuleSel>();
        bool shadow = view._doc.Shadow.HasRoots || _doc.Shadow.HasRoots;
        int count = 0;
        foreach ((IEnumerable<Node> elements, List<Invalidation> sets) in plan.Resolve(view._doc, shadow, (reach, pivots, sets) => Narrow(view, newToOld, cause, reach, pivots, sets, pseudo, ct), ct))
        {
            foreach (Node e in elements)
            {
                view.ComparedElements++;
                if ((++count & 255) == 0)
                {
                    ct.ThrowIfCancellationRequested();
                }

                if (affected.Contains(e.Index))
                {
                    continue;
                }

                int oi = OldIndex(newToOld, e.Index);
                if (oi < 0)
                {
                    continue;
                }

                RestyleWork.Compared++;
                Node oldNode = _doc.GetNode(oi);
                foreach (Invalidation set in sets)
                {
                    StyleEngine.MatchSet(oldNode, set.Index, _match, cand, oldM, pseudo);
                    StyleEngine.MatchSet(e, set.Index, view._match, cand, newM, pseudo);
                    if (!SameMatches(oldM, newM))
                    {
                        affected.Add(e.Index);
                        break;
                    }
                }
            }
        }
    }

    // Whether the cascade of an edited element reads nothing the edit changed, apart from what selectors read: a change of its children or
    // text (an empty list of names), or of attributes that no presentational hint, style attribute, slot or part comes from.
    private bool CascadesAsBefore(ElementChange change, int[]? newToOld)
    {
        if (change.AttributeNames is not { } names)
        {
            return false;
        }

        foreach (string name in names)
        {
            if (!(name.StartsWith("data-", StringComparison.OrdinalIgnoreCase) || name.StartsWith("aria-", StringComparison.OrdinalIgnoreCase)
                || name.Equals("tabindex", StringComparison.OrdinalIgnoreCase) || name.Equals("title", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        // attr() reads any attribute. An element with no style yet computes one from the new document when it is asked for.
        int old = OldIndex(newToOld, change.NodeIndex);
        return old >= 0 && Held(old) is not { ReadsAttributes: true };
    }

    // The parents of what came and went are listed with their edits; those that were there are on the list for that alone, and their edit
    // is taken up with the others. What a :has() reads below them is looked for from the seeds, which are taken before this.
    private static void LeaveEditedParents(Document newDoc, IReadOnlyList<ElementChange> changes, ShapeSeed seed, int[] newToOld, HashSet<int> affected)
    {
        var edited = new HashSet<int>();
        foreach (ElementChange ch in changes)
        {
            edited.Add(ch.NodeIndex);
        }

        var placed = new HashSet<int>(seed.Inserted);
        placed.UnionWith(seed.Moved);
        foreach (int p in seed.Parents)
        {
            if (p >= newToOld.Length || newToOld[p] < 0 || !edited.Contains(p))
            {
                continue;
            }

            int above = p;
            while (above >= 0 && !placed.Contains(above))
            {
                above = newDoc.Arena.Parent[above];
            }

            if (above < 0)
            {
                affected.Remove(p);
            }
        }
    }

    // The attributes that a form-state pseudo-class (HTML 4.16.3), :lang() or :dir() reads from an element. A change of any other cannot change
    // what those match. (:link and attribute selectors have entries of their own.)
    private static bool ReadByStatePseudoClass(string lowerName) =>
        lowerName is "checked" or "contenteditable" or "dir" or "disabled" or "form" or "hidden" or "id" or "is" or "lang" or "xml:lang" or "max"
            or "maxlength" or "min" or "minlength" or "multiple" or "name" or "open" or "pattern" or "placeholder" or "readonly" or "required"
            or "selected" or "size" or "step" or "type" or "value" or "high" or "low" or "optimum";

    private static IEnumerable<string> AllAttributeNames(Node a, Node b)
    {
        foreach (Attr at in a.Attributes)
        {
            yield return at.QualifiedName;
        }

        foreach (Attr at in b.Attributes)
        {
            yield return at.QualifiedName;
        }
    }

    private static void SymmetricDifference(string? a, string? b, HashSet<string> into)
    {
        var x = new HashSet<string>(Tokens(a), StringComparer.Ordinal);
        var y = new HashSet<string>(Tokens(b), StringComparer.Ordinal);
        foreach (string t in x)
        {
            if (!y.Contains(t))
            {
                into.Add(t.AsciiLower());
            }
        }

        foreach (string t in y)
        {
            if (!x.Contains(t))
            {
                into.Add(t.AsciiLower());
            }
        }
    }

    private static IEnumerable<string> Tokens(string? s)
    {
        if (string.IsNullOrEmpty(s))
        {
            yield break;
        }

        foreach (string t in s.Split([' ', '\t', '\n', '\r', '\f'], StringSplitOptions.RemoveEmptyEntries))
        {
            yield return t;
        }
    }

    private static int OldIndex(int[]? newToOld, int newIndex) => newToOld is null ? newIndex : newIndex >= 0 && newIndex < newToOld.Length ? newToOld[newIndex] : -1;

    /// <summary>
    /// Elements matched by a rule that was removed, added or moved between the old and new rule sets (<see cref="RuleChanges"/>), and, with
    /// <paramref name="pseudoAffected"/>, the elements whose pseudo-elements such a rule reaches. Both are found in one walk, which reads
    /// each element's names once however many rules changed.
    /// </summary>
    private void AddRuleReach(DocumentStyles view, RuleDatabase newDb, RuleChanges changes, int[]? newToOld, HashSet<int> affected, HashSet<int>? pseudoAffected, CancellationToken ct)
    {
        var oldIndex = new RuleIndex(_engine.Db.Quirks);
        var newIndex = new RuleIndex(newDb.Quirks);
        bool pseudos = pseudoAffected is not null;
        AddRules(oldIndex, changes.Removed, pseudos, _doc);
        AddRules(newIndex, changes.Added, pseudos, view._doc);
        if (oldIndex.Count == 0 && newIndex.Count == 0)
        {
            return;
        }

        // An element that a changed rule matches is left alone when its style would come out as it is (see NeutralRules). Generated boxes
        // have no key to compare with: they are reported whenever a changed rule reaches them.
        var neutral = new NeutralRules(_engine.Db, newDb, changes.Removed, _doc.Shadow.HasRoots || view._doc.Shadow.HasRoots);
        var cand = new List<List<RuleSel>>();
        var m = new List<RuleSel>();
        var mp = new List<RuleSel>();
        int count = 0;
        foreach (Node e in ElementsInReach(view, changes, newToOld))
        {
            view.LookedForRules++;
            if ((++count & 255) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            int oi = OldIndex(newToOld, e.Index);
            if (oi < 0)
            {
                continue;
            }

            bool own = !affected.Contains(e.Index), generated = pseudos && !pseudoAffected!.Contains(e.Index);
            if (!own && !generated)
            {
                continue;
            }

            if (oldIndex.Count > 0)
            {
                Node was = _doc.GetNode(oi);
                StyleEngine.MatchBoth(was, oldIndex, _match, cand, own ? m : null, generated ? mp : null);
                if (own && m.Count > 0 && !neutral.Removed(m, was, _match))
                {
                    affected.Add(e.Index);
                    own = false;
                }

                if (generated && mp.Count > 0)
                {
                    pseudoAffected!.Add(e.Index);
                    generated = false;
                }
            }

            if (newIndex.Count == 0 || (!own && !generated))
            {
                continue;
            }

            StyleEngine.MatchBoth(e, newIndex, view._match, cand, own ? m : null, generated ? mp : null);
            if (own && m.Count > 0 && !neutral.Added(m, StyleOf(oi), e, InTopLayer(view._match, e.Index)))
            {
                affected.Add(e.Index);
            }

            if (generated && mp.Count > 0)
            {
                pseudoAffected!.Add(e.Index);
            }
        }

        // A selector that needs a name on an ancestor, when no element of the document has that name, can match nothing here: it is left out,
        // so that a large sheet for parts the page does not show is not tried on every element.
        static void AddRules(RuleIndex index, List<StyleRule> rules, bool pseudos, Document doc)
        {
            HashSet<uint>? missing = null;
            if (rules.Count >= NameFilterRules && !doc.IsLive && HasDocumentTreeRule(rules))
            {
                var required = new HashSet<uint>();
                foreach (StyleRule r in rules)
                {
                    for (int s = 0; s < r.Selectors!.Count; s++)
                    {
                        if (pseudos || !r.Selectors.HasPseudoElement(s))
                        {
                            required.UnionWith(r.Selectors.Items[s].AncestorNames);
                        }
                    }
                }

                missing = AncestorFilter.Missing(doc, required);
            }

            foreach (StyleRule r in rules)
            {
                for (int s = 0; s < r.Selectors!.Count; s++)
                {
                    if ((pseudos || !r.Selectors.HasPseudoElement(s)) && (missing is null || !missing.Overlaps(r.Selectors.Items[s].AncestorNames)))
                    {
                        // Filed as the cascade files it, so that :root or [attr] is not asked of every element.
                        index.AddSelector(new RuleSel(r, s, r.Selectors.GetSpecificity(s)), r.Selectors.GetKey(s));
                    }
                }
            }
        }
    }

    // Collecting the names reads the whole document, which rules of shadow trees alone do not need.
    private static bool HasDocumentTreeRule(List<StyleRule> rules)
    {
        foreach (StyleRule r in rules)
        {
            if (r.ScopeRoot is -1 or StyleRule.EveryTree)
            {
                return true;
            }
        }

        return false;
    }

    // The elements the changed rules can match: a rule of the document or of a shadow root matches the elements of that tree only, and
    // one of a shadow root its host too (CSS Scoping 1 section 3). User-agent and user rules match in every tree.
    private IEnumerable<Node> ElementsInReach(DocumentStyles view, RuleChanges changes, int[]? newToOld)
    {
        Document doc = view._doc;
        var removed = new HashSet<int>();
        var added = new HashSet<int>();
        if (!doc.Shadow.HasRoots || !Trees(changes.Removed, _match.TreeMap, removed) || !Trees(changes.Added, view._match.TreeMap, added))
        {
            return AllElements(doc);
        }

        return Walk(removed, added);

        // The roots of the rules' trees, -1 for the document tree; false when a rule applies in every tree.
        static bool Trees(List<StyleRule> rules, ScopeMap? map, HashSet<int> into)
        {
            HashSet<int>? scopes = null;
            foreach (StyleRule r in rules)
            {
                int scope = r.ScopeRoot;
                if (scope == StyleRule.EveryTree)
                {
                    return false;
                }

                if (scope < 0 || map is null)
                {
                    into.Add(scope);
                }
                else
                {
                    (scopes ??= []).Add(scope);
                }
            }

            if (scopes is not null)
            {
                map!.AddRoots(scopes, into);
            }

            return true;
        }

        IEnumerable<Node> Walk(HashSet<int> removed, HashSet<int> added)
        {
            Arena a = doc.Arena;
            if (removed.Contains(-1) || added.Contains(-1))
            {
                foreach (Node e in Tree(0))
                {
                    yield return e;
                }
            }

            foreach (int host in doc.Shadow.Hosts)
            {
                int old = OldIndex(newToOld, host);
                if (added.Contains(a.Aux[host]) || (old >= 0 && removed.Contains(_doc.Arena.Aux[old])))
                {
                    yield return new Node(doc, host);
                    foreach (Node e in Tree(a.Aux[host]))
                    {
                        yield return e;
                    }
                }
            }
        }

        IEnumerable<Node> Tree(int root)
        {
            Arena a = doc.Arena;
            for (int i = Node.NextPreorder(a, root, root); i >= 0; i = Node.NextPreorder(a, i, root))
            {
                if (a.Kind[i] == (byte)NodeKind.Element)
                {
                    yield return new Node(doc, i);
                }
            }
        }
    }

    // Below this many rules, collecting the names of the document costs more than trying the rules.
    private const int NameFilterRules = 64;

    // Whether the element is in the top layer as fullscreen content, which changes what `display: contents` computes to.
    private static bool InTopLayer(SelectorMatchOptions options, int index) =>
        options.State?.FormState is { HasFullscreen: true } form && FormStateOverrides.FullscreenOf(form.Get(index));

    // ---- recompute the affected set and what inheritance carries below it ----

    // With inheritOnlyFrom (the document before the change), `affected` holds every element whose matching rules or own declarations may differ,
    // and the rules are the ones the old styles were built from: the others reached below them only inherit something new, and are not matched again (see Reparent).
    // With classify it returns a bit for each element whose style was replaced by one that differs at most in custom properties, or null when none
    // was found.
    // An element is looked at when its custom properties or its parent's style object are new, so a restyle that replaces no parent pays nothing.
    private ulong[]? RunWorklist(HashSet<int> affected, bool compareByValue, CancellationToken ct, HashSet<int>? replace = null, Document? inheritOnlyFrom = null, int[]? newToOld = null, bool reinherit = false, bool classify = false, HashSet<int>? visit = null, string[]? queried = null)
    {
        // `visit` names elements to look at besides the affected ones; with reinherit they are not matched again. `queried` are the custom properties
        // container queries read, given when those queries allow for reinheriting.
        if (affected.Count == 0 && visit is null)
        {
            return null;
        }

        Arena a = _doc.Arena;
        bool flat = _doc.Shadow.HasRoots;
        var queue = new PriorityQueue<int, int>();
        HashSet<int> queued = NodeSetPool.Rent();
        queued.UnionWith(affected);
        if (visit is not null)
        {
            queued.UnionWith(visit);
        }

        foreach (int e in queued)
        {
            queue.Enqueue(e, flat ? FlatDepth(e) : Depth(a, e));
        }

        // Container queries read the ancestors. A style() query, or a size query comparing with var(), reads their custom properties; any other
        // reads their standard values, so it answers as before below elements where only custom properties changed.
        RuleDatabase db = _engine.Db;
        bool inheritOnly = inheritOnlyFrom is not null && !db.HasContainerCustomReaders;
        HashSet<int>? restyled = (inheritOnly || reinherit) && db.HasContainerRules ? [] : null;

        // HTML 15.3.1: a link takes its colour from an attribute of the body element, which is not one of its own.
        bool linkHints = (inheritOnly && (PresentationalHints.BodyColorsLinks(_doc) || PresentationalHints.BodyColorsLinks(inheritOnlyFrom!)))
            || (reinherit && PresentationalHints.BodyColorsLinks(_doc));
        ulong[]? customOnly = null;

        // The replaced elements whose new style passes down to a child what the old one did, apart from custom properties.
        ulong[]? passing = null;
        (ComputedStyle? Old, ComputedStyle? Fresh)[]? pairs = null;
        Dictionary<(ComputedStyle, ComputedStyle), bool>? alikeStyles = null;
        int n = 0;
        while (queue.TryDequeue(out int idx, out int depth))
        {
            if ((++n & 255) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            int p = flat ? _doc.Shadow.FlatParent(a, idx) : a.Parent[idx];
            ComputedStyle? parent = p >= 0 && a.Kind[p] == (byte)NodeKind.Element ? StyleOf(p) : null;
            ComputedStyle? fresh = null;
            ComputedStyle? old = null;
            if ((inheritOnly || reinherit) && parent is not null && !affected.Contains(idx) && (restyled is null || !restyled.Contains(p))
                && !(linkHints && a.Kind[idx] == (byte)NodeKind.Element && new Node(_doc, idx).LocalName is "a" or "area"))
            {
                old = _fallback!.StyleOf(idx);
                fresh = _engine.Reparent(old, parent, _match);
            }

            RestyleWork.Cascaded++;

            if (fresh is null)
            {
                RestyleWork.FromNothing++;
                fresh = _engine.Compute(new Node(_doc, idx), parent, _match);
            }

            // A new element has no old style, and computing one only to compare would cascade it twice. Below a parent that kept its style
            // the element is not listed: its style goes where the view reads what it did not replace.
            if (newToOld is not null && newToOld[idx] < 0)
            {
                if (parent is null || !_overlay!.ContainsKey(p))
                {
                    Interlocked.CompareExchange(ref _fallback!._styles!.Slot(idx), fresh, null);
                    continue;
                }

                _overlay[idx] = fresh;
                if (restyled is not null && (restyled.Contains(p) || fresh.ContainerTraits.Type != 0))
                {
                    restyled.Add(idx);
                }

                QueueChildren(idx, depth, queue, queued);
                continue;
            }

            old ??= _fallback!.StyleOf(idx);
            // Typed values (em, %, currentcolor, bolder) resolve through the parent chain, so equal value text is only
            // enough when the old style still hangs below the same parent object.
            // An engine built by an earlier gather has not published the styles kept from before it, so it builds again what is already there: with
            // the same inputs and values that is no change either. Its inputs are other objects where their sheet was read again, so values are
            // compared then, as during the gather.
            // An element kept below a replaced parent that gives the same values still names the older one (see ComputedStyle.Alike), which
            // stands for the one the parent has now.
            bool sameParent = ReferenceEquals(old.Parent, parent);
            bool forced = replace?.Contains(idx) == true;
            bool same = ReferenceEquals(fresh, old) || (!forced && fresh.FastValueEquals(old) && (sameParent || ((classify || !_overlay!.ContainsKey(p)) && ComputedStyle.Alike(old.Parent, parent, ref alikeStyles)))
                && (compareByValue || !_engine.Made(old) || fresh.IsBuiltAs(old, parentsAlike: !sameParent)));
            if (same)
            {
                continue;
            }

            _overlay![idx] = fresh;

            // What a replaced style shares with the one before it, among elements that were there before.
            if (classify && (newToOld is null || newToOld[idx] >= 0))
            {
                // The parent passes down what it did: the old style hung below the very style the parent still has, or had before it was replaced
                // by one that passes down the same.
                bool below = sameParent || (passing is not null && parent is not null && IsMarked(passing, p) && ComputedStyle.Alike(old.Parent, _fallback!.StyleOf(p), ref alikeStyles));
                bool known = false;

                // Looked at for the list only where custom properties or the parent's style are new. Elements share styles, and what holds for one
                // pair of them holds for every element that has the pair.
                if (!sameParent || !ReferenceEquals(old.Custom, fresh.Custom))
                {
                    ref (ComputedStyle? Old, ComputedStyle? Fresh) alike = ref (pairs ??= new (ComputedStyle?, ComputedStyle?)[PairCacheSize])[fresh.Id & (PairCacheSize - 1)];
                    known = ReferenceEquals(alike.Fresh, fresh) && ReferenceEquals(alike.Old, old);
                    if (!known && below && old.DiffersAtMostInCustomProperties(fresh))
                    {
                        alike = (old, fresh);
                        known = true;
                    }

                    if (known)
                    {
                        (customOnly ??= new ulong[(_doc.NodeCount + 63) >> 6])[idx >> 6] |= 1UL << idx;
                    }
                }

                // A standard value of this element may have changed and still not be one that its children take.
                if (known || (below && (flat || a.First[idx] >= 0) && old.PassesDownTheSame(fresh)))
                {
                    (passing ??= new ulong[(_doc.NodeCount + 63) >> 6])[idx >> 6] |= 1UL << idx;
                }
            }

            // Marked: queries below can answer differently, because of this element or one above.
            if (restyled is not null && (restyled.Contains(p) || MovesContainerQueries(old, fresh, p < 0 || a.Kind[p] != (byte)NodeKind.Element)
                // A style() query needs no container type, and its values resolve against the container's standard values too.
                || (queried is not null && (!fresh.StandardValuesEqual(old) || Differ(old, fresh, queried)))))
            {
                restyled.Add(idx);
            }

            // Only the declarations that won are other ones: everything below computes to what it has, and is left as it is.
            if (!classify || forced || restyled?.Contains(idx) == true || !ComputedStyle.Alike(old, fresh, ref alikeStyles))
            {
                QueueChildren(idx, depth, queue, queued);
            }
        }

        NodeSetPool.Return(queued);
        return customOnly;
    }

    // A renderer makes the parts of a form control (::placeholder, the slider track) again when the control itself is listed, and need not
    // look for them in PseudoElementsMayDiffer. Below a replaced style where a part may differ, the control is therefore listed with a new
    // style object, though its own values are what they were. Nothing below it or beside it is.
    private void NameControls(HashSet<int> pseudoAffected, ref ulong[]? customOnly)
    {
        Arena a = _doc.Arena;
        bool flat = _doc.Shadow.HasRoots;
        foreach (int idx in pseudoAffected)
        {
            if (_overlay!.ContainsKey(idx) || a.Kind[idx] != (byte)NodeKind.Element)
            {
                continue;
            }

            var element = new Node(_doc, idx);
            if (element.Namespace != ElementNamespace.Html || element.LocalName is not ("input" or "textarea" or "meter" or "progress" or "details"))
            {
                continue;
            }

            int parent = flat ? _doc.Shadow.FlatParent(a, idx) : a.Parent[idx];
            for (int p = parent; p >= 0; p = flat ? _doc.Shadow.FlatParent(a, p) : a.Parent[p])
            {
                if (_overlay.ContainsKey(p))
                {
                    _overlay[idx] = _engine.Again(element, _fallback!.StyleOf(idx), StyleOf(parent), _match);
                    (customOnly ??= new ulong[(_doc.NodeCount + 63) >> 6])[idx >> 6] |= 1UL << idx;
                    break;
                }
            }
        }
    }

    private void QueueChildren(int idx, int depth, PriorityQueue<int, int> queue, HashSet<int> queued)
    {
        Arena a = _doc.Arena;
        if (_doc.Shadow.HasRoots)
        {
            for (int c = _doc.Shadow.FlatFirstChild(a, idx); c >= 0; c = _doc.Shadow.FlatNextSibling(a, c))
            {
                if (a.Kind[c] == (byte)NodeKind.Element && queued.Add(c))
                {
                    queue.Enqueue(c, depth + 1);
                }
            }

            return;
        }

        for (int c = a.First[idx]; c >= 0; c = a.Next[c])
        {
            if (a.Kind[c] == (byte)NodeKind.Element && queued.Add(c))
            {
                queue.Enqueue(c, depth + 1);
            }
        }
    }

    // Whether a style that replaced another can change what a container query below answers, when no query reads custom properties: a size
    // query reads the computed values of its query container, and of the root for rem and rlh units, and of no other element.
    internal static bool MovesContainerQueries(ComputedStyle old, ComputedStyle fresh, bool root) =>
        (root || old.ContainerTraits.Type != 0 || fresh.ContainerTraits.Type != 0) && !fresh.StandardValuesEqual(old);

    // The number of flat-tree ancestors: what orders a worklist so that every parent style is computed before its children's.
    private int FlatDepth(int index)
    {
        int d = 0;
        for (int p = _doc.Shadow.FlatParent(_doc.Arena, index); p >= 0 && d < 1 << 20; p = _doc.Shadow.FlatParent(_doc.Arena, p))
        {
            d++;
        }

        return d;
    }

    /// <summary>Every element of every tree of the document (shadow trees included), in index order; the document tree's elements in document order when there are no roots.</summary>
    internal static IEnumerable<Node> AllElements(Document doc)
    {
        if (!doc.Shadow.HasRoots)
        {
            foreach (Node e in doc.Root.DescendantElements)
            {
                yield return e;
            }

            yield break;
        }

        Arena a = doc.Arena;
        for (int i = 0; i < doc.NodeCount; i++)
        {
            if (a.Kind[i] == (byte)NodeKind.Element)
            {
                yield return new Node(doc, i);
            }
        }
    }

    // The view WithContext last built for a context with container sizes.
    private DocumentStyles? _lastSized;

    // True when the affected elements were followed from the changed form state (read by tests).
    internal bool NarrowFormState;

    // True when the overlay found its affected elements by the focus anchors and not by matching every element (read by tests).
    internal bool NarrowFocus;

    private Node[]? _scopedCandidates;

    // How many elements the last restyle that made this view looked at to find what a changed rule matches, to compare the matches of
    // the scoped rules, and to find new parents in the flat tree (read by tests).
    internal int LookedForRules;

    // The elements compared for a change of attributes, content or state (read by tests).
    internal int ComparedElements;
    internal int LookedForScopedRules;
    internal int LookedForFlatParents;

    // The elements a rule of another tree can style (:host(...), ::slotted(), ::part()): hosts, slotted elements and elements with a part
    // name. Only their scoped matches can differ, so the comparisons look at these and not at every element.
    // Whether an element that was there before can match a :host, ::slotted() or ::part() rule otherwise than before, apart from those the
    // restyle looks at anyway (new, moved and re-slotted ones). Every host, slotted element and part is compared then, so it pays to know:
    // where only elements came and went, the rules are the same, and no such rule reads positions, contents or states, none can.
    private bool MayMatchScopedRulesOtherwise(DocumentStyles view, StyleChange change, RuleChanges? rules, int[]? oldToNew, int[]? newToOld)
    {
        const SelectorDependencies ReadsMoreThanAncestors = SelectorDependencies.Has | SelectorDependencies.Empty | SelectorDependencies.Structural
            | SelectorDependencies.SiblingCombinator | SelectorDependencies.FormState | SelectorDependencies.ScriptFormState
            | SelectorDependencies.CustomState | SelectorDependencies.LangOrDir;
        if (newToOld is null || change.Seed is not { Moved.Length: 0 } || rules is { Removed.Count: > 0 } or { Added.Count: > 0 }
            || change.EndedStates is not null || StateChainsChanged(view, oldToNew) || FullscreenReachChanged(view, oldToNew)
            || ((_engine.Db.ScopedDependencies | view._engine.Db.ScopedDependencies) & ReadsMoreThanAncestors) != 0
            || HasForwardingSlot(_doc) || HasForwardingSlot(view._doc))
        {
            return true;
        }

        foreach (ElementChange ch in change.Elements)
        {
            // An empty list of names stands for a change of the element's children or of their text.
            if (ch.AttributeNames is not { Count: 0 } && OldIndex(newToOld, ch.NodeIndex) >= 0)
            {
                return true;
            }
        }

        return false;

        // A slot that is itself assigned to a slot passes its elements on: they can get other ::slotted() rules and keep their flat parent.
        static bool HasForwardingSlot(Document doc)
        {
            foreach (int slot in doc.Shadow.Slots)
            {
                if (doc.Shadow.AssignedSlot(slot) >= 0)
                {
                    return true;
                }
            }

            return false;
        }
    }

    private Node[] ScopedCandidates()
    {
        Node[]? c = Volatile.Read(ref _scopedCandidates);
        if (c is not null)
        {
            return c;
        }

        Arena a = _doc.Arena;
        ShadowData shadow = _doc.Shadow;
        var seen = new HashSet<int>();
        var list = new List<Node>();
        void Take(int i)
        {
            if (a.Kind[i] == (byte)NodeKind.Element && seen.Add(i))
            {
                list.Add(new Node(_doc, i));
            }
        }

        foreach (int host in shadow.Hosts)
        {
            Take(host);
        }

        foreach (int slot in shadow.Slots)
        {
            for (int x = shadow.FirstAssigned(slot); x >= 0; x = shadow.NextAssigned(x))
            {
                Take(x);
            }
        }

        foreach (int e in shadow.PartElements)
        {
            Take(e);
        }

        c = [.. list];
        Volatile.Write(ref _scopedCandidates, c);
        return c;
    }

    // Elements whose ::slotted()::before, ::part()::after and the like match differently here and in the old document: a rule of a shadow tree
    // came or went, or the element's slot or part names are others.
    private void AddScopedPseudoDifferences(DocumentStyles view, int[]? newToOld, HashSet<int> pseudoAffected, CancellationToken ct)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach ((_, string pseudo) in _engine.Db.ScopedPseudoRules.Keys)
        {
            names.Add(pseudo);
        }

        foreach ((_, string pseudo) in view._engine.Db.ScopedPseudoRules.Keys)
        {
            names.Add(pseudo);
        }

        if (names.Count == 0)
        {
            return;
        }

        var oldM = new List<RuleSel>();
        var newM = new List<RuleSel>();
        int count = 0;
        foreach (Node e in view.ScopedCandidates())
        {
            view.LookedForScopedRules++;
            if ((++count & 255) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            int oi = OldIndex(newToOld, e.Index);
            if (oi < 0 || pseudoAffected.Contains(e.Index))
            {
                continue;
            }

            foreach (string pseudo in names)
            {
                RestyleWork.Compared++;
                _engine.ScopedMatches(_doc.GetNode(oi), _match, oldM, false, pseudo);
                view._engine.ScopedMatches(e, view._match, newM, false, pseudo);
                bool same = oldM.Count == newM.Count;
                for (int i = 0; same && i < oldM.Count; i++)
                {
                    same = oldM[i].Sel == newM[i].Sel && StyleRule.SaysTheSame(oldM[i].Rule, newM[i].Rule);
                }

                if (!same)
                {
                    pseudoAffected.Add(e.Index);
                    break;
                }
            }
        }
    }

    // Elements whose scoped rules (:host, ::slotted(), ::part()) match differently here and in the old document, which the rule index does not see.
    private void AddScopedDifferences(DocumentStyles view, int[]? newToOld, HashSet<int> affected, bool dynamicOnly, CancellationToken ct)
    {
        if (!_engine.Db.HasScopedRules && !view._engine.Db.HasScopedRules)
        {
            return;
        }

        var oldM = new List<RuleSel>();
        var newM = new List<RuleSel>();
        int count = 0;
        foreach (Node e in view.ScopedCandidates())
        {
            view.LookedForScopedRules++;
            if ((++count & 255) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (affected.Contains(e.Index))
            {
                continue;
            }

            int oi = OldIndex(newToOld, e.Index);
            if (oi < 0)
            {
                continue;
            }

            RestyleWork.Compared++;
            _engine.ScopedMatches(_doc.GetNode(oi), _match, oldM, dynamicOnly);
            view._engine.ScopedMatches(e, view._match, newM, dynamicOnly);
            bool same = oldM.Count == newM.Count;
            for (int i = 0; same && i < oldM.Count; i++)
            {
                same = oldM[i].Sel == newM[i].Sel && StyleRule.SaysTheSame(oldM[i].Rule, newM[i].Rule);
            }

            if (!same)
            {
                affected.Add(e.Index);
            }
        }
    }

    // Elements whose parent in the flat tree is not what it was (a slot removed, a light child assigned elsewhere or to nothing): they inherit from
    // someone else now, and so does everything below them, which the worklist carries.
    // Where only the light children of hosts and the fallback content of slots can have another parent without having been inserted or
    // moved, which makes them affected already, "inPlace" is true and only those are looked at.
    private void AddFlatParentChanges(DocumentStyles view, int[]? newToOld, bool inPlace, HashSet<int> affected)
    {
        Document newDoc = view._doc;
        Arena na = newDoc.Arena;
        Arena oa = _doc.Arena;
        int[]? oldToNew = null;
        if (newToOld is not null)
        {
            oldToNew = new int[oa.Count];
            Array.Fill(oldToNew, -1);
            for (int n = 0; n < newToOld.Length; n++)
            {
                if (newToOld[n] >= 0 && newToOld[n] < oldToNew.Length)
                {
                    oldToNew[newToOld[n]] = n;
                }
            }
        }

        if (!inPlace)
        {
            for (int n = 0; n < newDoc.NodeCount; n++)
            {
                Look(n);
            }

            return;
        }

        foreach (List<int> parents in new[] { newDoc.Shadow.Hosts, newDoc.Shadow.Slots })
        {
            foreach (int p in parents)
            {
                for (int c = na.First[p]; c >= 0; c = na.Next[c])
                {
                    Look(c);
                }
            }
        }

        void Look(int n)
        {
            view.LookedForFlatParents++;
            if (na.Kind[n] != (byte)NodeKind.Element || affected.Contains(n))
            {
                return;
            }

            int o = OldIndex(newToOld, n);
            if (o < 0 || o >= _doc.NodeCount)
            {
                return;
            }

            int newFp = newDoc.Shadow.FlatParent(na, n);
            int oldFp = _doc.Shadow.FlatParent(oa, o);
            int mapped = oldFp < 0 ? -1 : oldToNew is null ? oldFp : oldFp < oldToNew.Length ? oldToNew[oldFp] : -1;
            if (mapped != newFp || (oldFp >= 0 && mapped < 0))
            {
                affected.Add(n);
            }
        }
    }

    // :has-slotted reads the flat tree: appending or removing a light child of a host changes what a slot has assigned, and with it
    // the slot and whatever its sibling and descendant combinators reach (CSS Scoping 1 section 3.4). The rules that mention it are
    // compared old against new, so only the elements whose match changed are restyled.
    private void AddHasSlottedReach(DocumentStyles view, int[]? newToOld, HashSet<int> affected, CancellationToken ct)
    {
        Invalidation slotted = _engine.Db.HasSlotted;
        if (slotted.Selectors.Count > 0)
        {
            var plan = new InvalidationPlan();
            plan.AddEverywhere([slotted]);
            CompareMatches(view, plan, newToOld, affected, TurnCause.Feature, false, ct);
        }
    }

    // A change of the tree's flat structure (a root attached, a slot's assignment) restyles what the flat tree rearranged: the host and its
    // light children, whose slot (if any) decides their parent and their ::slotted() rules, and the elements of the root.
    private static void AddFlatSeeds(Document newDoc, IReadOnlyList<int> seeds, HashSet<int> affected)
    {
        Arena a = newDoc.Arena;
        foreach (int s in seeds)
        {
            if (s < 0 || s >= newDoc.NodeCount)
            {
                continue;
            }

            int host = a.Kind[s] == (byte)NodeKind.ShadowRoot ? a.Aux[s] : s;
            if (host < 0 || a.Kind[host] != (byte)NodeKind.Element)
            {
                continue;
            }

            affected.Add(host);
            int root = a.Aux[host];
            if (root < 0 || a.Kind[root] != (byte)NodeKind.ShadowRoot)
            {
                // A slot: its host is the host of its tree.
                int r = Node.RootIndex(a, s);
                if (a.Kind[r] != (byte)NodeKind.ShadowRoot || a.Aux[r] < 0)
                {
                    continue;
                }

                host = a.Aux[r];
                root = r;
                affected.Add(s);
            }

            for (int c = a.First[host]; c >= 0; c = a.Next[c])
            {
                if (a.Kind[c] == (byte)NodeKind.Element)
                {
                    affected.Add(c);
                }
            }

            for (int i = Node.NextPreorder(a, root, root); i >= 0; i = Node.NextPreorder(a, i, root))
            {
                if (a.Kind[i] == (byte)NodeKind.Element && a.Name[i] == a.Name[s] && s == i)
                {
                    affected.Add(i);
                }
            }
        }
    }


    private static int Depth(Arena a, int index)
    {
        int d = 0;
        for (int p = a.Parent[index]; p >= 0; p = a.Parent[p])
        {
            d++;
        }

        return d;
    }
}
