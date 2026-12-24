using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility.Rendered;
using RecursiveAI.OneHtml.Accessibility.Tree;

namespace RecursiveAI.OneHtml.Accessibility;

/// <summary>Why a node is hidden from the accessibility tree or ignored by it. Several can apply at once.</summary>
[Flags]
public enum HiddenReasons : ushort
{
    /// <summary>Not hidden.</summary>
    None = 0,

    /// <summary><c>display: none</c>, computed on the element itself (CSS Display 3 section 2.5).</summary>
    DisplayNone = 1,

    /// <summary>The <c>hidden</c> attribute, which the HTML Standard's rendering section turns into <c>display: none</c> (HTML section 15.3.1).</summary>
    HiddenAttribute = 2,

    /// <summary>A <c>template</c> element or its contents: never rendered.</summary>
    Template = 4,

    /// <summary>Content of a <c>details</c> element that is not open, other than its first <c>summary</c> (HTML section 4.11.1).</summary>
    ClosedDetails = 8,

    /// <summary>Inside an element whose <c>content-visibility</c> is <c>hidden</c> (CSS Containment 2 section 4).</summary>
    ContentVisibilityHidden = 16,

    /// <summary><c>visibility: hidden</c> or <c>collapse</c> computed on the element (CSS Display 3 section 3.4). A descendant can show again.</summary>
    VisibilityHidden = 32,

    /// <summary><c>aria-hidden="true"</c> on the element or an ancestor (WAI-ARIA 1.2 section 6.6.1).</summary>
    AriaHidden = 64,

    /// <summary>The <c>inert</c> attribute on the element or an ancestor (HTML section 6.6.3).</summary>
    Inert = 128,
}

/// <summary>What is known about hiding that depends on layout: zero size, clipping, off-screen positions.</summary>
public enum LayoutHiding : byte
{
    /// <summary>Not known: it needs layout, which this library does not do.</summary>
    Unknown = 0,
}

/// <summary>Hidden status of a node and where it comes from.</summary>
/// <param name="Reasons">Every reason that applies.</param>
/// <param name="Origin">The element the strongest reason is set on (the node itself or an ancestor); null node when nothing hides it.</param>
/// <param name="IsInherited">True when <paramref name="Origin"/> is an ancestor and not the node itself.</param>
public readonly record struct HiddenInfo(HiddenReasons Reasons, Node Origin, bool IsInherited)
{
    /// <summary>True when any reason applies.</summary>
    public bool IsHidden => Reasons != HiddenReasons.None;

    /// <summary>True when the node generates no accessibility object at all (not rendered, or its contents are skipped).</summary>
    public bool IsNotRendered => (Reasons & (HiddenReasons.DisplayNone | HiddenReasons.HiddenAttribute | HiddenReasons.Template | HiddenReasons.ClosedDetails | HiddenReasons.ContentVisibilityHidden)) != 0;

    /// <summary>The reason reported first: not rendered kinds, then <c>aria-hidden</c>, then <c>inert</c>, then <c>visibility</c>.</summary>
    public HiddenReasons Primary
    {
        get
        {
            ReadOnlySpan<HiddenReasons> order =
            [
                HiddenReasons.DisplayNone, HiddenReasons.HiddenAttribute, HiddenReasons.Template, HiddenReasons.ClosedDetails,
                HiddenReasons.ContentVisibilityHidden, HiddenReasons.AriaHidden, HiddenReasons.Inert, HiddenReasons.VisibilityHidden,
            ];
            foreach (HiddenReasons r in order)
            {
                if ((Reasons & r) != 0)
                {
                    return r;
                }
            }

            return HiddenReasons.None;
        }
    }

    /// <summary>Hiding that depends on layout is not known without rendered facts.</summary>
    public static LayoutHiding LayoutDependent => LayoutHiding.Unknown;
}

/// <summary>Which step of the accessible name computation produced a text (AccName 1.2 section 4.3.2).</summary>
public enum AxTextSource : byte
{
    /// <summary>No text.</summary>
    None = 0,

    /// <summary><c>aria-labelledby</c> (step 2B).</summary>
    LabelledBy,

    /// <summary><c>aria-label</c> (step 2C).</summary>
    AriaLabel,

    /// <summary>A native label element: <c>label</c>, <c>legend</c>, <c>caption</c>, <c>figcaption</c>, SVG <c>title</c> (step 2D).</summary>
    NativeLabelElement,

    /// <summary>A native attribute: <c>alt</c>, button <c>value</c>, <c>optgroup</c> or <c>track</c> <c>label</c> (step 2D).</summary>
    NativeAttribute,

    /// <summary>The element's contents (step 2F).</summary>
    Contents,

    /// <summary>The <c>title</c> attribute (step 2I).</summary>
    Title,

    /// <summary>The <c>placeholder</c> attribute (HTML-AAM section 4.1.2 fallback).</summary>
    Placeholder,

    /// <summary>The text of a text node (step 2G).</summary>
    TextNode,

    /// <summary>The document's <c>title</c> element.</summary>
    DocumentTitle,

    /// <summary><c>aria-describedby</c>.</summary>
    DescribedBy,

    /// <summary><c>aria-description</c>.</summary>
    AriaDescription,

    /// <summary>The <c>summary</c> element of a <c>details</c> element.</summary>
    Summary,
}

/// <summary>A name or description and where it came from.</summary>
/// <param name="Value">The text, with whitespace collapsed and trimmed; empty when there is none.</param>
/// <param name="Source">The step that produced it, <see cref="AxTextSource.None"/> when <paramref name="Value"/> is empty.</param>
/// <param name="Attribute">For attribute sources, the attribute name.</param>
/// <param name="RelatedElements">For <c>aria-labelledby</c>, <c>aria-describedby</c> and native label elements, the elements read.</param>
public readonly record struct AxText(string Value, AxTextSource Source, string? Attribute, IReadOnlyList<Node> RelatedElements)
{
    /// <summary>The empty text.</summary>
    public static AxText Empty { get; } = new(string.Empty, AxTextSource.None, null, []);

    /// <summary>True when there is no text.</summary>
    public bool IsEmpty => Value.Length == 0;

    /// <inheritdoc />
    public override string ToString() => Value;
}

/// <summary>The kinds of tree diagnostics.</summary>
public enum AxDiagnosticKind : byte
{
    /// <summary>A diagnostic of the role layer; see <see cref="AxDiagnostic.RoleKind"/>.</summary>
    Role,

    /// <summary>An ID reference in a relation attribute names no element, or only an element outside the tree.</summary>
    BrokenIdReference,

    /// <summary>A role requires a parent role the final tree does not provide (WAI-ARIA 1.2 section 5.2.3).</summary>
    MissingRequiredContext,

    /// <summary>A role requires owned elements the final tree does not provide (WAI-ARIA 1.2 section 5.2.4).</summary>
    MissingRequiredOwnedElements,

    /// <summary>A focusable element is hidden by <c>aria-hidden</c>: it can be reached but is not exposed (WAI-ARIA 1.2 section 6.6.1).</summary>
    FocusableUnderAriaHidden,

    /// <summary>An interactive element has no accessible name.</summary>
    NamelessInteractive,

    /// <summary>A role that requires a name has an empty one.</summary>
    EmptyNameRequired,

    /// <summary>An <c>aria-owns</c> reference was not honoured; <see cref="AxDiagnostic.Message"/> says why.</summary>
    AriaOwnsIgnored,

    /// <summary>A limit was reached and the result is partial for this node.</summary>
    LimitExceeded,
}

/// <summary>One thing found while computing the tree.</summary>
/// <param name="Kind">What kind of finding.</param>
/// <param name="Node">The element it concerns.</param>
/// <param name="Attribute">The attribute involved, if any.</param>
/// <param name="Value">The offending value, if any.</param>
/// <param name="Message">A short English description.</param>
/// <param name="RoleKind">For <see cref="AxDiagnosticKind.Role"/>, the role layer's kind.</param>
public readonly record struct AxDiagnostic(AxDiagnosticKind Kind, Node Node, string? Attribute, string? Value, string Message, Aria.RoleDiagnosticKind? RoleKind = null);

/// <summary>The relations a node has to other nodes.</summary>
public enum AxRelationKind : byte
{
    /// <summary><c>aria-owns</c>, after re-parenting.</summary>
    Owns,

    /// <summary><c>aria-controls</c> and the native <c>list</c> attribute.</summary>
    Controls,

    /// <summary><c>aria-labelledby</c>.</summary>
    LabelledBy,

    /// <summary><c>aria-describedby</c>.</summary>
    DescribedBy,

    /// <summary><c>aria-details</c>.</summary>
    Details,

    /// <summary><c>aria-errormessage</c>.</summary>
    ErrorMessage,

    /// <summary><c>aria-flowto</c>.</summary>
    FlowTo,

    /// <summary><c>aria-activedescendant</c>.</summary>
    ActiveDescendant,
}

/// <summary>An ID-reference relation of a node, resolved.</summary>
/// <param name="Kind">Which relation.</param>
/// <param name="Attribute">The attribute that states it.</param>
/// <param name="Elements">The elements the valid IDs name, in attribute order, without repeats. For <see cref="AxRelationKind.Owns"/> only the elements that were adopted.</param>
/// <param name="Targets">The tree nodes of <paramref name="Elements"/> that have one (an element that is not rendered has none).</param>
/// <param name="BrokenIds">The IDs that name no element.</param>
public readonly record struct AxRelation(AxRelationKind Kind, string Attribute, IReadOnlyList<Node> Elements, IReadOnlyList<AxNode> Targets, IReadOnlyList<string> BrokenIds);

/// <summary>The tristate of <c>aria-checked</c> and <c>aria-pressed</c>.</summary>
public enum AxTristate : byte
{
    /// <summary>false</summary>
    False = 0,

    /// <summary>true</summary>
    True,

    /// <summary>mixed</summary>
    Mixed,
}

/// <summary>States and properties of a node (WAI-ARIA 1.2 sections 6.2 and 6.3), from ARIA attributes and the HTML-AAM native mappings. A null member means the node does not have it.</summary>
public sealed class AxStates
{
    /// <summary>A copy with the same values, for a node that carries another's states over and changes some.</summary>
    internal AxStates Clone() => (AxStates)MemberwiseClone();

    // The position in a set and the table positions of a node in a patched tree are worked out the first time one is read (they depend on
    // the other members of the set or table, which an edit elsewhere in it changes), so an edit that adds or removes a row does not renumber
    // the rows after it. The raw fields hold what the node had; _pending says they may be out of date.
    private int? _posInSet, _setSize, _rowIndex, _rowCount, _colIndex, _colCount, _rowSpan, _colSpan;
    private PositionSource? _pending;

    internal PositionSource? PendingPositions
    {
        get => Volatile.Read(ref _pending);
        set => Volatile.Write(ref _pending, value);
    }

    private void Settle()
    {
        if (Volatile.Read(ref _pending) is { Tree: not null } source)
        {
            source.Tree.SettlePositions(source, this);
        }
    }

    /// <summary>Takes the position values of <paramref name="other"/> as they stand, without working them out, and its pending state.</summary>
    internal void CarryPositions(AxStates other)
    {
        _posInSet = other._posInSet;
        _setSize = other._setSize;
        PosInSetComputed = other.PosInSetComputed;
        SetSizeComputed = other.SetSizeComputed;
        _rowIndex = other._rowIndex;
        _colIndex = other._colIndex;
        _rowCount = other._rowCount;
        _colCount = other._colCount;
        _rowSpan = other._rowSpan;
        _colSpan = other._colSpan;
        GridComputed = other.GridComputed;
        if (other.PendingPositions is not null)
        {
            PendingPositions = PositionSource.Inherited;
        }
    }

    /// <summary>Forgets what was worked out for this node, keeping what the author gave.</summary>
    internal void ForgetComputedPositions()
    {
        if (PosInSetComputed)
        {
            _posInSet = null;
            PosInSetComputed = false;
        }

        if (SetSizeComputed)
        {
            _setSize = null;
            SetSizeComputed = false;
        }

        int g = GridComputed;
        if ((g & 1) != 0) _rowIndex = null;
        if ((g & 2) != 0) _colIndex = null;
        if ((g & 4) != 0) _rowCount = null;
        if ((g & 8) != 0) _colCount = null;
        if ((g & 16) != 0) _rowSpan = null;
        if ((g & 32) != 0) _colSpan = null;
        GridComputed = 0;
    }

    internal AxStates()
    {
    }

    /// <summary>Expanded or collapsed.</summary>
    public bool? Expanded { get; internal set; }

    /// <summary>Checked, unchecked or mixed.</summary>
    public AxTristate? Checked { get; internal set; }

    /// <summary>Selected.</summary>
    public bool? Selected { get; internal set; }

    /// <summary>Pressed, not pressed or mixed.</summary>
    public AxTristate? Pressed { get; internal set; }

    /// <summary>Disabled, by <c>aria-disabled</c>, the native attribute, a disabled fieldset or an ancestor's <c>aria-disabled</c>.</summary>
    public bool Disabled { get; internal set; }

    /// <summary>Required.</summary>
    public bool Required { get; internal set; }

    /// <summary><c>aria-invalid</c>: <c>true</c>, <c>grammar</c> or <c>spelling</c>; null when absent or false.</summary>
    public string? Invalid { get; internal set; }

    /// <summary>True when the element fails the constraint validation Chromium reports as invalid (see the Chromium profile); separate from <see cref="Invalid"/>, which is only what <c>aria-invalid</c> says.</summary>
    internal bool ConstraintInvalid { get; set; }

    /// <summary>Read-only.</summary>
    public bool ReadOnly { get; internal set; }

    /// <summary>Hierarchical level (headings, <c>aria-level</c>).</summary>
    public int? Level { get; internal set; }

    /// <summary>Position in the set, given or computed (Core-AAM section 5.4).</summary>
    public int? PosInSet { get { Settle(); return _posInSet; } internal set => _posInSet = value; }

    /// <summary>True when <see cref="PosInSet"/> was worked out from the siblings rather than given by <c>aria-posinset</c>.</summary>
    internal bool PosInSetComputed { get; set; }

    /// <summary>True when <see cref="SetSize"/> was counted rather than given by <c>aria-setsize</c>.</summary>
    internal bool SetSizeComputed { get; set; }

    /// <summary>Size of the set, given or computed.</summary>
    public int? SetSize { get { Settle(); return _setSize; } internal set => _setSize = value; }

    /// <summary>Which of the table positions (<see cref="RowIndex"/>, <see cref="ColIndex"/>, <see cref="RowCount"/>, <see cref="ColCount"/>, <see cref="RowSpan"/>, <see cref="ColSpan"/>) were worked out from the table rather than given, as bits 1, 2, 4, 8, 16 and 32.</summary>
    internal int GridComputed { get; set; }

    internal void FillRowIndex(int v)
    {
        if (_rowIndex is null)
        {
            _rowIndex = v;
            GridComputed |= 1;
        }
    }

    internal void FillColIndex(int v)
    {
        if (_colIndex is null)
        {
            _colIndex = v;
            GridComputed |= 2;
        }
    }

    internal void FillRowCount(int v)
    {
        if (_rowCount is null)
        {
            _rowCount = v;
            GridComputed |= 4;
        }
    }

    internal void FillColCount(int v)
    {
        if (_colCount is null)
        {
            _colCount = v;
            GridComputed |= 8;
        }
    }

    internal void FillRowSpan(int v)
    {
        if (_rowSpan is null)
        {
            _rowSpan = v;
            GridComputed |= 16;
        }
    }

    internal void FillColSpan(int v)
    {
        if (_colSpan is null)
        {
            _colSpan = v;
            GridComputed |= 32;
        }
    }

    /// <summary>Row position in a table or grid, counting from 1: <c>aria-rowindex</c> when given, otherwise worked out from the rows (HTML-AAM table rules). Set on rows and cells.</summary>
    public int? RowIndex { get { Settle(); return _rowIndex; } internal set => _rowIndex = value; }

    /// <summary>Number of rows in a table or grid: <c>aria-rowcount</c> when given (-1 means unknown), otherwise the rows counted.</summary>
    public int? RowCount { get { Settle(); return _rowCount; } internal set => _rowCount = value; }

    /// <summary>Column position of a cell, counting from 1: <c>aria-colindex</c> when given, otherwise where the cell sits after the spans of the cells before it.</summary>
    public int? ColIndex { get { Settle(); return _colIndex; } internal set => _colIndex = value; }

    /// <summary>Number of columns in a table or grid: <c>aria-colcount</c> when given (-1 means unknown), otherwise the widest row.</summary>
    public int? ColCount { get { Settle(); return _colCount; } internal set => _colCount = value; }

    /// <summary>Rows a cell spans: <c>aria-rowspan</c> or, on a <c>td</c> or <c>th</c>, its <c>rowspan</c> (0 reaches the end of the row group).</summary>
    public int? RowSpan { get { Settle(); return _rowSpan; } internal set => _rowSpan = value; }

    /// <summary>Columns a cell spans: <c>aria-colspan</c> or, on a <c>td</c> or <c>th</c>, its <c>colspan</c>.</summary>
    public int? ColSpan { get { Settle(); return _colSpan; } internal set => _colSpan = value; }

    /// <summary>The current value of a range or the text value (<c>aria-valuenow</c> or native).</summary>
    public double? ValueNow { get; internal set; }

    /// <summary>Minimum of a range.</summary>
    public double? ValueMin { get; internal set; }

    /// <summary>Maximum of a range.</summary>
    public double? ValueMax { get; internal set; }

    /// <summary><c>aria-valuetext</c>.</summary>
    public string? ValueText { get; internal set; }

    /// <summary>The value a widget shows: the text of a text field, the chosen option of a combobox, the number of a range.</summary>
    public string? Value { get; internal set; }

    /// <summary><c>aria-live</c>: <c>off</c>, <c>polite</c> or <c>assertive</c>; includes the role's implicit value.</summary>
    public string? Live { get; internal set; }

    /// <summary><c>aria-atomic</c>.</summary>
    public bool? Atomic { get; internal set; }

    /// <summary><c>aria-relevant</c>.</summary>
    public string? Relevant { get; internal set; }

    /// <summary><c>aria-busy</c>.</summary>
    public bool Busy { get; internal set; }

    /// <summary><c>aria-modal</c>.</summary>
    public bool Modal { get; internal set; }

    /// <summary><c>aria-current</c>: <c>true</c>, <c>page</c>, <c>step</c>, <c>location</c>, <c>date</c> or <c>time</c>; null when absent or false.</summary>
    public string? Current { get; internal set; }

    /// <summary><c>aria-haspopup</c>: <c>true</c>, <c>menu</c>, <c>listbox</c>, <c>tree</c>, <c>grid</c> or <c>dialog</c>; null when absent or false.</summary>
    public string? HasPopup { get; internal set; }

    /// <summary><c>aria-orientation</c>, or the role's default.</summary>
    public string? Orientation { get; internal set; }

    /// <summary><c>aria-multiselectable</c> or a <c>select</c> with <c>multiple</c>.</summary>
    public bool MultiSelectable { get; internal set; }

    /// <summary><c>aria-multiline</c> or a <c>textarea</c>.</summary>
    public bool Multiline { get; internal set; }

    /// <summary><c>aria-autocomplete</c>, when not <c>none</c>.</summary>
    public string? AutoComplete { get; internal set; }

    /// <summary><c>aria-keyshortcuts</c>.</summary>
    public string? KeyShortcuts { get; internal set; }

    /// <summary><c>aria-roledescription</c>.</summary>
    public string? RoleDescription { get; internal set; }

    /// <summary>The target of a link, as written in <c>href</c>.</summary>
    public string? Url { get; internal set; }

    /// <summary>Editable text: <c>plaintext</c> for text controls, <c>richtext</c> for <c>contenteditable</c>.</summary>
    public string? Editable { get; internal set; }
}

/// <summary>Keyboard focus facts of a node (HTML section 6.6).</summary>
/// <param name="IsFocusable">The node can take focus now: focusable by markup, rendered, visible, enabled and not inert.</param>
/// <param name="TabIndex">The parsed <c>tabindex</c> attribute, if valid.</param>
/// <param name="SequentialIndex">Position in the sequential focus navigation order, or -1 when the node is not in it (not focusable, or <c>tabindex</c> negative).</param>
public readonly record struct AxFocus(bool IsFocusable, int? TabIndex, int SequentialIndex)
{
    /// <summary>True when sequential navigation reaches the node.</summary>
    public bool IsTabbable => SequentialIndex >= 0;
}

/// <summary>Limits and switches for <see cref="AccessibilityTree.Build"/>.</summary>
public sealed class AccessibilityOptions
{
    /// <summary>
    /// The document's URL, used to turn the <c>href</c> of a link and the <c>src</c> of an image into the absolute <see cref="AxStates.Url"/>
    /// (a <c>base</c> element's <c>href</c> is applied on top of it). Without it, or when the value cannot be resolved, the attribute value is
    /// reported as written. The resolution uses the platform's URI parser, not the WHATWG URL parser, so unusual URLs may differ.
    /// </summary>
    public string? BaseUrl { get; init; }

    /// <summary>
    /// The most work all name and description computations of one tree may do together: a unit for each node met or entered, and one for
    /// each 64 characters of text put together. Past it the remaining names are cut short or left empty,
    /// <see cref="AccessibilityTree.LimitReached"/> is true and a limit diagnostic is recorded. When not set, the limit is 4,194,304, or
    /// 16 for each node of the document where that is more, and the property reads 4,194,304; a value that is set is used as it is.
    /// </summary>
    /// <remarks>
    /// The names and descriptions a tree holds are also limited to 33,554,432 characters in all, a string that several nodes share counted
    /// for each; one that would pass that is left empty and reported in the same way.
    /// </remarks>
    public int MaxNameWork
    {
        get => SetNameWork ?? DefaultNameWork;
        init => SetNameWork = value;
    }

    private const int DefaultNameWork = 4_194_304;

    // MaxNameWork as the caller set it; null when not set, so that the default may grow with the document.
    private int? SetNameWork { get; init; }

    internal long NameWorkLimit(int nodeCount) => SetNameWork ?? Math.Max(DefaultNameWork, 16L * nodeCount);

    /// <summary>The longest name or description kept, in UTF-16 units; longer text is cut. Default 65536.</summary>
    public int MaxNameLength { get; init; } = 65536;

    /// <summary>The most ID references read from one attribute. Default 4096.</summary>
    public int MaxIdReferences { get; init; } = 4096;

    /// <summary>The most steps all <c>aria-owns</c> ancestor checks together may take; past it, further <c>aria-owns</c> references are ignored. Default 16 million.</summary>
    public int MaxOwnsWork { get; init; } = 16_000_000;

    /// <summary>
    /// What a browser's layout engine said about this exact document under this exact style context, or <see langword="null"/> (the
    /// default) to compute the tree from markup and style alone. With facts the tree applies the choices Chromium makes once layout is
    /// known: which generic containers are left out as uninteresting, layout tables, list markers and layout-dependent hiding
    /// (profile entries <c>layout-generic-pruning</c>, <c>layout-table</c>, <c>list-marker-node</c>, <c>layout-hidden</c>).
    /// Without facts the tree is exactly what it was before facts existed.
    /// <see cref="AccessibilityTree.Build"/> throws <see cref="ArgumentException"/> when the facts were built for another document
    /// or another style context. Facts describe one snapshot: <see cref="AccessibilityTree.Update(Editing.EditResult, Css.RestyleResult, System.Threading.CancellationToken)"/>
    /// and <see cref="AccessibilityTree.WithContext(Css.StyleContext, System.Threading.CancellationToken)"/> never carry them over.
    /// </summary>
    public RenderedFacts? Facts { get; init; }

    /// <summary>
    /// The size of document, in nodes, from which <see cref="AccessibilityTree.Build"/> works a node's role, name, states and findings out the first time
    /// they are read instead of all at once, so the first look at a huge page costs what is read and not the size of the page. Every read gives the
    /// same value as an eager build; the tree's structure, <see cref="AxNode.Id"/> numbers and focus order are always complete. Smaller documents,
    /// and builds with <see cref="Facts"/>, are built eagerly. 0 builds every document lazily and <see cref="int.MaxValue"/> none. Default 8192.
    /// A document whose names could reach a limit on name computation (see <see cref="MaxNameWork"/>) is built eagerly, so that the limit falls on the same nodes.
    /// </summary>
    public int LazyBuildThreshold { get; init; } = 8192;

    /// <summary>
    /// Whether <c>noscript</c> follows its computed style like any other element, for a host that shows the page with scripting off. Default
    /// <see langword="false"/>: it is left out of the tree whatever its style, as in a browser that runs scripts (profile entry
    /// <c>noscript-not-rendered</c>). With <see langword="true"/> it is hidden only when its style or another reason hides it: the user-agent
    /// sheet still hides it under <see cref="Css.MediaFeatures.Scripting"/> <c>enabled</c> or <c>initial-only</c> (the default, <c>none</c>,
    /// does not). Parse with <see cref="ParseOptions.ScriptingEnabled"/> <see langword="false"/>, its default, to have the content as elements;
    /// with scripting enabled the parser makes it one text node of markup.
    /// </summary>
    public bool NoscriptFollowsStyle { get; init; }

    internal AccessibilityOptions WithFacts(RenderedFacts? facts) => new()
    {
        LazyBuildThreshold = LazyBuildThreshold,
        BaseUrl = BaseUrl,
        SetNameWork = SetNameWork,
        MaxNameLength = MaxNameLength,
        MaxIdReferences = MaxIdReferences,
        MaxOwnsWork = MaxOwnsWork,
        NoscriptFollowsStyle = NoscriptFollowsStyle,
        Facts = facts,
    };
}

/// <summary>What an <see cref="AccessibilityTree.Update(Editing.EditResult, Css.RestyleResult, System.Threading.CancellationToken)"/> did.</summary>
/// <param name="Incremental">True when names and descriptions of unchanged elements were carried over; false when the tree was built afresh (see <paramref name="FullRebuildReason"/>).</param>
/// <param name="FullRebuildReason">Why the tree was built afresh; null when <paramref name="Incremental"/>.</param>
/// <param name="ElementNodes">Element nodes in the new tree.</param>
/// <param name="NamesRecomputed">Element nodes whose accessible name and description were computed again.</param>
/// <param name="NamesReused">Element nodes whose name and description were carried over from the previous tree.</param>
public sealed record TreeUpdateInfo(bool Incremental, string? FullRebuildReason, int ElementNodes, int NamesRecomputed, int NamesReused)
{
    /// <summary>The share of element nodes whose name and description were computed again, 0 to 1.</summary>
    public double RecomputedShare => ElementNodes == 0 ? 0 : (double)NamesRecomputed / ElementNodes;

    /// <summary>
    /// True when the tree was patched: only the nodes the edit reached were computed again, and every other node of the earlier tree was carried
    /// over unchanged, so the cost followed the edit and not the size of the page. <see cref="NamesRecomputed"/> counts the nodes computed again.
    /// </summary>
    public bool Patched { get; init; }

    /// <summary>Why the update was not made as a patch (the edit changed the shape of the tree, touched an element the patch leaves to a rebuild, and so on); <see langword="null"/> when it was, or when no patch was tried.</summary>
    public string? PatchDeclined { get; init; }
}
