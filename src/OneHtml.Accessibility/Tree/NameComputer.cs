using RecursiveAI.OneHtml.Selectors;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using RecursiveAI.OneHtml.Accessibility.Aria;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>Which label elements name which form controls (HTML section 4.10.4 "labeled control").</summary>
internal sealed class LabelIndex
{
    private readonly Dictionary<int, List<Node>> _labels = new();
    private readonly Dictionary<int, int> _targets = new();

    public static bool IsLabelable(Node n)
    {
        if (!n.IsElement || n.Namespace != ElementNamespace.Html)
        {
            return false;
        }

        switch (n.LocalName)
        {
            case "button":
            case "meter":
            case "output":
            case "progress":
            case "select":
            case "textarea":
                return true;
            case "input":
                return HtmlSemantics.GetInputType(n) != HtmlInputType.Hidden;
            default:
                // HTML 4.10.2: form-associated custom elements are labelable.
                return n.Document!.IsFormAssociatedCustomElement(n);
        }
    }

    /// <summary>The control a label labels, or the null node when it labels none.</summary>
    public Node TargetOf(Node label) => _targets.TryGetValue(label.Index, out int t) ? label.Document!.GetNode(t) : default;

    public IReadOnlyList<Node> For(Node control) => _labels.TryGetValue(control.Index, out List<Node>? l) ? l : [];

    public static LabelIndex Build(Document doc, System.Threading.CancellationToken ct)
    {
        var index = new LabelIndex();
        long budget = 2_000_000;
        int visited = 0;
        foreach (Node e in FlatTree.ShadowIncludingElements(doc))
        {
            if ((++visited & 1023) == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            if (e.Namespace != ElementNamespace.Html || e.LocalName != "label")
            {
                continue;
            }

            Node target = default;
            string? f = e.GetAttribute("for");
            if (f is not null)
            {
                Node t = f.Length == 0 ? default : e.GetReferencedElement(f);
                if (!t.IsNull && IsLabelable(t))
                {
                    target = t;
                }
            }
            else
            {
                // The first labelable descendant in tree order.
                // A shadow host with a reference target stands for the element it resolves to (HTML 4.10.4), which counts when it is labelable.
                for (Node d = e.NextInDocumentOrder(e); !d.IsNull && budget-- > 0; d = d.NextInDocumentOrder(e))
                {
                    if (d.IsElement && d.ShadowRoot is { IsNull: false } r && r.ReferenceTarget is not null)
                    {
                        Node resolved = d.ResolveReferenceTarget();
                        if (IsLabelable(resolved))
                        {
                            target = resolved;
                            break;
                        }

                        continue;
                    }

                    if (IsLabelable(d))
                    {
                        target = d;
                        break;
                    }
                }
            }

            if (!target.IsNull)
            {
                if (!index._labels.TryGetValue(target.Index, out List<Node>? list))
                {
                    index._labels[target.Index] = list = [];
                }

                list.Add(e);
                index._targets[e.Index] = target.Index;
            }
        }

        return index;
    }
}

/// <summary>
/// The accessible name and description computation (Accessible Name and Description Computation 1.2 section 4.3). The
/// algorithm is recursive by definition; here it is a loop over an explicit stack of frames, each frame a position in the
/// steps of one node, so depth of input never reaches the call stack. A node already being computed in the same mode is
/// skipped, which ends reference cycles.
/// </summary>
internal sealed class NameComputer
{
    private enum Stage : byte
    {
        Start,
        Refs,
        AriaLabel,
        Embedded,
        NativePre,
        Contents,
        Title,
        NativePost,
    }

    private enum StepKind : byte
    {
        Attr,
        Elements,
        Const,
    }

    private readonly record struct NativeStep(StepKind Kind, string? Name, string? Text, IReadOnlyList<Node>? Nodes);

    private sealed class Frame
    {
        public Node Node;
        public bool Top;
        public bool Direct;
        public bool InLabelledBy;
        public bool InNative;
        public HiddenReasons BaseMask;
        public bool SkipSelf;
        public bool Descendant;
        public bool FigureTried;
        public bool ForceContents;
        public Stage Stage;
        public Stage AfterRefs;
        public int OutStart;
        public List<Node>? Refs;
        public int RefIdx;
        public int RefMark = -1;
        public AxTextSource RefsSource;
        public bool RefsInNative;
        public List<NativeStep>? Native;
        public int NativeIdx;
        public int Phase;
        public Node Cursor;
        public List<int>? Owned;
        public int OwnedIdx;
        public bool PendingSpace;
        public AxTextSource Source;
        public string? Attribute;
        public List<Node>? Related;
        public bool Synthetic;
        public int VisitKey;
        public bool Visiting;

        // True once text other than white space went into the builder for this node or for a node below it.
        public bool HasText;

        public void Reset()
        {
            Top = false;
            FigureTried = false;
            SkipSelf = false;
            ForceContents = false;
            AfterRefs = default;
            Refs = null;
            RefIdx = 0;
            RefMark = -1;
            RefsSource = default;
            RefsInNative = false;
            Native = null;
            NativeIdx = 0;
            Phase = 0;
            Cursor = default;
            Owned = null;
            OwnedIdx = 0;
            PendingSpace = false;
            Source = default;
            Attribute = null;
            Related = null;
            Synthetic = false;
            VisitKey = 0;
            Visiting = false;
            HasText = false;
        }
    }

    private readonly Document _doc;
    private readonly DocumentStyles _styles;
    private readonly HiddenMap _hidden;
    private readonly RoleMap _roles;
    private readonly OwnsMap _owns;
    private readonly AccessibilityOptions _options;
    private readonly CounterResolver _counters;
    private readonly System.Threading.CancellationToken _ct;
    private LabelIndex? _labels;
    private readonly Func<Node, IReadOnlyList<Node>>? _labelsOf;
    private long _work;
    private readonly long _workLimit;

    // The most characters the names and descriptions of one tree may hold together. Nested elements and many references to one
    // element give names that grow with the square of the page.
    internal const long MaxTotalLength = 32 << 20;
    private int _topIndex = -1;

    private readonly StringBuilder _sb = new();
    private readonly List<Frame> _stack = [];
    private readonly HashSet<int> _visiting = [];
    private readonly HashSet<int> _referenced = [];

    // One frame per depth, used again and again: a name from contents walks every node below the element.
    private readonly List<Frame> _frames = [];

    // Characters other than white space appended to the builder. Past MaxNameLength of them nothing more can show in the
    // name, so no more text is copied: without this each of many nested elements copies all the text inside it.
    private long _ink;

    // Long text nodes with their white space runs squeezed, so that the many ancestors that read one do not scan it each time.
    private Dictionary<int, string>? _longText;

    private char[] _collapsed = [];
    private string _lastLong = string.Empty;

    private const int LongText = 1024;
    private static readonly System.Buffers.SearchValues<char> WhiteSpace = System.Buffers.SearchValues.Create(" \t\n\f\r");
    private static readonly List<Node> NoRefs = [];
    private static readonly List<NativeStep> NoSteps = [];

    // labelsOf: finds the labels of one control without indexing every label of the document (used by a patch).
    public NameComputer(Document doc, DocumentStyles styles, HiddenMap hidden, RoleMap roles, OwnsMap owns, AccessibilityOptions options, CounterResolver counters, System.Threading.CancellationToken ct, Func<Node, IReadOnlyList<Node>>? labelsOf = null)
    {
        _labelsOf = labelsOf;

        _doc = doc;
        _styles = styles;
        _hidden = hidden;
        _roles = roles;
        _owns = owns;
        _options = options;
        _counters = counters;
        _ct = ct;
        _workLimit = options.NameWorkLimit(doc.NodeCount);
    }

    /// <summary>False for names that are only looked at, not held by the tree: they do not count towards <see cref="MaxTotalLength"/>.</summary>
    public bool HoldsNames { get; init; } = true;

    /// <summary>The characters of the names and descriptions held so far.</summary>
    public long TotalLength { get; set; }

    /// <summary>True once the work limit stopped a computation.</summary>
    public bool LimitReached { get; private set; }

    /// <summary>The control a <c>label</c> element labels (HTML section 4.10.4), or the null node; the label index is built on first use.</summary>
    public Node LabelTargetOf(Node label) => (_labels ??= LabelIndex.Build(_doc, _ct)).TargetOf(label);

    /// <summary>The label elements of a control; built on first use.</summary>
    public IReadOnlyList<Node> LabelsOf(Node control) => _labelsOf is not null ? _labelsOf(control) : (_labels ??= LabelIndex.Build(_doc, _ct)).For(control);

    /// <summary>The accessible name of an element (AccName 1.2 section 4.3.2 with the element as the root of the computation).</summary>
    public AxText ComputeName(Node element) =>
        Keep(Run(new Frame { Node = element, Top = true, Stage = Stage.Start }));

    /// <summary>The accessible description (AccName 1.2 section 4.3.3 as HTML-AAM and Core-AAM apply it).</summary>
    /// <param name="element">The element.</param>
    /// <param name="nameSource">Where the element's name came from; a <c>title</c> already used there is not the description.</param>
    public AxText ComputeDescription(Node element, AxTextSource nameSource) => Keep(Describe(element, nameSource));

    // A name or description that would take the tree past its total is left empty; a shorter one after it may still fit.
    private AxText Keep(AxText text)
    {
        if (!HoldsNames || text.Value.Length == 0)
        {
            return text;
        }

        if (TotalLength + text.Value.Length > MaxTotalLength)
        {
            LimitReached = true;
            return AxText.Empty;
        }

        TotalLength += text.Value.Length;
        return text;
    }

    private AxText Describe(Node element, AxTextSource nameSource)
    {
        List<Node> refs = ResolveRefs(element, "aria-describedby");
        if (refs.Count > 0)
        {
            AxText t = Run(new Frame
            {
                Node = element,
                Synthetic = true,
                Stage = Stage.Refs,
                Refs = refs,
                RefsSource = AxTextSource.DescribedBy,
                AfterRefs = Stage.NativePost,
                Related = refs,
            });
            if (!t.IsEmpty)
            {
                return t;
            }
        }

        string? d = element.GetAttribute("aria-description");
        if (d is not null && TreeText.Trim(d).Length > 0)
        {
            return new AxText(Limit(TreeText.Collapse(d)), AxTextSource.AriaDescription, "aria-description", []);
        }

        if (nameSource != AxTextSource.Title && element.GetAttribute("title") is { } title && TreeText.Trim(title).Length > 0)
        {
            return new AxText(Limit(TreeText.Collapse(title)), AxTextSource.Title, "title", []);
        }

        return AxText.Empty;
    }

    private string Limit(string s) => s.Length <= _options.MaxNameLength ? s : s[.._options.MaxNameLength];

    // The role the tree gives the element: the descendants of a button, tab or image keep their own role, as Chromium exposes them
    // (profile entry children-presentational), so a heading inside a button is still named from its contents.
    private AriaRole? RoleOf(Node n)
    {
        if (!n.IsElement)
        {
            return null;
        }

        NodeRole nr = _roles[n];
        return nr.Origin == RoleOrigin.ChildrenPresentational ? nr.ExplicitRole ?? nr.ImplicitRole : nr.Role;
    }

    private List<Node> ResolveRefs(Node el, string attribute)
    {
        string? v = el.GetAttribute(attribute);
        if (v is null)
        {
            return NoRefs;
        }

        var list = new List<Node>();

        int pos = 0;
        int count = 0;
        while (OwnsMap.NextToken(v, ref pos, out string token) && count++ < _options.MaxIdReferences)
        {
            Node t = el.GetReferencedElement(token);
            if (!t.IsNull && !list.Contains(t))
            {
                list.Add(t);
            }
        }

        return list;
    }

    // ---- the loop ----

    private AxText Run(Frame top)
    {
        _sb.Clear();
        _stack.Clear();
        _visiting.Clear();
        _referenced.Clear();
        _ink = 0;
        top.OutStart = 0;
        _topIndex = top.Node.Index;
        _stack.Add(top);
        int steps = 0;
        while (_stack.Count > 0)
        {
            if ((++steps & 1023) == 0)
            {
                _ct.ThrowIfCancellationRequested();
            }

            Step(_stack[^1]);
        }

        _work += _sb.Length / 64;
        string? text = CollapseBuilder();
        _sb.Clear();
        if (text is null)
        {
            return AxText.Empty;
        }

        return new AxText(text, top.Source, top.Attribute, top.Related ?? []);
    }

    // White space collapsed as TreeText.Collapse does it, then cut to the longest name kept; null when there is no text.
    // Nested elements often have the same long name, which is then one string.
    private string? CollapseBuilder()
    {
        if (_sb.Length > _collapsed.Length)
        {
            _collapsed = new char[Math.Max(_sb.Length, Math.Max(256, _collapsed.Length * 2))];
        }

        int n = 0;
        bool pendingSpace = false;
        foreach (ReadOnlyMemory<char> chunk in _sb.GetChunks())
        {
            foreach (char c in chunk.Span)
            {
                if (TreeText.IsWs(c))
                {
                    pendingSpace = n > 0;
                    continue;
                }

                if (pendingSpace)
                {
                    _collapsed[n++] = ' ';
                    pendingSpace = false;
                }

                _collapsed[n++] = c;
            }
        }

        if (n == 0)
        {
            return null;
        }

        ReadOnlySpan<char> text = _collapsed.AsSpan(0, n);
        if (n > _options.MaxNameLength)
        {
            text = text[.._options.MaxNameLength];
        }

        if (text.Length < LongText)
        {
            return new string(text);
        }

        return text.SequenceEqual(_lastLong) ? _lastLong : _lastLong = new string(text);
    }

    // Appends text for a node. The result is the same as appending all of it, once white space is collapsed and the name cut.
    private void Emit(Frame f, ReadOnlySpan<char> s)
    {
        if (s.IsEmpty)
        {
            return;
        }

        long room = _options.MaxNameLength + 1L - _ink;
        if (room <= 0)
        {
            // Past the cut: only whether there is text, and that something was appended, still matter.
            f.HasText = f.HasText || s.ContainsAnyExcept(WhiteSpace);
            _sb.Append(' ');
            return;
        }

        if (s.Length <= room && s.Length <= LongText)
        {
            int ink = 0;
            foreach (char c in s)
            {
                if (!TreeText.IsWs(c))
                {
                    ink++;
                }
            }

            _ink += ink;
            f.HasText |= ink > 0;
            _sb.Append(s);
            return;
        }

        while (!s.IsEmpty && room > 0)
        {
            int word = s.IndexOfAnyExcept(WhiteSpace);
            if (word != 0)
            {
                _sb.Append(' ');
                if (word < 0)
                {
                    return;
                }

                s = s[word..];
            }

            int end = s.IndexOfAny(WhiteSpace);
            if (end < 0)
            {
                end = s.Length;
            }

            int take = (int)Math.Min(end, room);
            _sb.Append(s[..take]);
            _ink += take;
            room -= take;
            f.HasText = true;
            s = s[end..];
        }
    }

    // As CollapseBuilder, but leading and trailing white space stays as one space each.
    private string Squeeze(string s)
    {
        long room = _options.MaxNameLength + 1L;
        var sb = new StringBuilder();
        ReadOnlySpan<char> rest = s;
        while (!rest.IsEmpty && room > 0)
        {
            int word = rest.IndexOfAnyExcept(WhiteSpace);
            if (word != 0)
            {
                sb.Append(' ');
                if (word < 0)
                {
                    break;
                }

                rest = rest[word..];
            }

            int end = rest.IndexOfAny(WhiteSpace);
            if (end < 0)
            {
                end = rest.Length;
            }

            int take = (int)Math.Min(end, room);
            sb.Append(rest[..take]);
            room -= take;
            rest = rest[end..];
        }

        return sb.ToString();
    }

    private void EmitText(Frame f, Node text)
    {
        ReadOnlySpan<char> data = text.Data;
        Node parent = text.FlatParent;
        string transform = parent.IsElement ? _styles.GetStyle(parent).GetPropertyValue(CssIds.TextTransform) : string.Empty;
        bool plain = transform.Length == 0 || transform == "none";
        if (data.Length <= LongText)
        {
            Emit(f, plain ? data : TreeText.ApplyTextTransform(data.ToString(), transform));
            return;
        }

        _longText ??= [];
        if (!_longText.TryGetValue(text.Index, out string? squeezed))
        {
            string s = data.ToString();
            _longText[text.Index] = squeezed = Squeeze(plain ? s : TreeText.ApplyTextTransform(s, transform));
        }

        Emit(f, squeezed);
    }

    private void Finish(Frame f, AxTextSource source, string? attribute = null, List<Node>? related = null)
    {
        f.Source = source;
        f.Attribute = attribute;
        f.Related = related ?? f.Related;
        Pop(f);
    }

    private void Pop(Frame f)
    {
        if (f.Visiting)
        {
            _visiting.Remove(f.VisitKey);
        }

        _stack.RemoveAt(_stack.Count - 1);
        if (f.HasText && _stack.Count > 0)
        {
            _stack[^1].HasText = true;
        }
    }

    private void Fail(Frame f)
    {
        f.HasText = false;
        _sb.Length = f.OutStart;
        f.Source = AxTextSource.None;
        Pop(f);
    }

    private void Push(Frame parent, Node node, bool direct, bool inLabelledBy, bool inNative, bool descendant)
    {
        // The stack holds the top frame and then one frame of this list per depth.
        int depth = _stack.Count - 1;
        if (depth == _frames.Count)
        {
            _frames.Add(new Frame());
        }

        Frame f = _frames[depth];
        HiddenReasons baseMask = direct ? HiddenReasons.None : parent.BaseMask;
        f.Reset();
        f.Node = node;
        f.Direct = direct;
        f.InLabelledBy = inLabelledBy;
        f.InNative = inNative;
        f.Stage = Stage.Start;
        f.OutStart = _sb.Length;
        f.BaseMask = baseMask;
        f.Descendant = descendant;
        _stack.Add(f);
    }

    private const HiddenReasons Considered = HiddenMap.NotRenderedMask | HiddenReasons.AriaHidden | HiddenReasons.VisibilityHidden;

    /// <summary>
    /// AccName 1.2 step 2A with the note on step 2B: a node hidden for a reason its referenced root does not share is left
    /// out; a root that is itself hidden brings its whole subtree in, whatever hides it.
    /// </summary>
    private HiddenReasons HiddenFor(Node n, HiddenReasons baseMask)
    {
        HiddenReasons r = n.Kind == NodeKind.Text
            ? (_hidden.Own(n.Index) & HiddenMap.NotRenderedMask) | (_hidden.Reasons(n.Index) & HiddenReasons.VisibilityHidden)
            : _hidden.Own(n.Index) & Considered;
        return r & ~baseMask;
    }

    /// <summary>
    /// <see cref="HiddenFor"/> for a text node, except that the style of the slot a text node is assigned to does not hide it when the slot sits inside an
    /// element: Chromium reads such slotted text into a name although the slot is <c>visibility: hidden</c> or <c>display: none</c>, whereas a hidden
    /// ancestor of the slot, a hidden slot that is a direct child of the shadow root, or a hidden element in the slot still hides it (profile entry
    /// name-hidden-slot-text).
    /// </summary>
    private HiddenReasons HiddenForText(Node text, HiddenReasons baseMask)
    {
        HiddenReasons r = HiddenFor(text, baseMask);
        if (r == HiddenReasons.None)
        {
            return r;
        }

        Node slot = text.FlatParent;
        if (slot.IsElement && slot.IsSlot && slot.ParentElement is { IsElement: true } above)
        {
            HiddenReasons inherited = _hidden.Reasons(above.Index);
            return (inherited & (HiddenMap.NotRenderedMask | HiddenReasons.VisibilityHidden)) & ~baseMask;
        }

        return r;
    }

    private void Step(Frame f)
    {
        switch (f.Stage)
        {
            case Stage.Start:
                DoStart(f);
                break;
            case Stage.Refs:
                DoRefs(f);
                break;
            case Stage.AriaLabel:
                DoAriaLabel(f);
                break;
            case Stage.Embedded:
                DoEmbedded(f);
                break;
            case Stage.NativePre:
                DoNativePre(f);
                break;
            case Stage.Contents:
                DoContents(f);
                break;
            case Stage.Title:
                DoTitle(f);
                break;
            default:
                DoNativePost(f);
                break;
        }
    }

    private void DoStart(Frame f)
    {
        Node n = f.Node;
        if (++_work > _workLimit)
        {
            LimitReached = true;
            Fail(f);
            return;
        }

        // AccName 1.2 step 2A: a hidden node contributes nothing unless it is the root or directly referenced.
        if (f.Top || f.Direct)
        {
            f.BaseMask |= n.IsElement ? _hidden.Reasons(n.Index) & Considered : HiddenReasons.None;
        }
        else
        {
            HiddenReasons hidden = HiddenFor(n, f.BaseMask);
            if (hidden != HiddenReasons.None)
            {
                // A node that is only visibility: hidden still lets visible descendants through.
                if (hidden == HiddenReasons.VisibilityHidden && n.IsElement)
                {
                    f.SkipSelf = true;
                }
                else
                {
                    Fail(f);
                    return;
                }
            }

            if (n.Index == _topIndex && !f.InLabelledBy)
            {
                // The element being named is not part of its own label. Reached again inside the aria-labelledby chain it started, though, it is
                // read once more as ordinary content with step 2B skipped (AccName 1.2 step 2B: "not already part of an aria-labelledby traversal"):
                // a popup labelled by the component that holds it names itself with the items it contains (profile entry name-labelledby-root-content).
                Fail(f);
                return;
            }

            if (_referenced.Contains(n.Index))
            {
                // Already used as the target of an aria-labelledby or aria-describedby in this computation: not counted twice.
                Fail(f);
                return;
            }
        }

        f.VisitKey = (n.Index << 1) | (f.InLabelledBy ? 1 : 0);
        if (!_visiting.Add(f.VisitKey))
        {
            Fail(f);
            return;
        }

        f.Visiting = true;

        if (n.Kind == NodeKind.Text)
        {
            // Step 2G.
            Emit(f, n.Data);
            Finish(f, AxTextSource.TextNode);
            return;
        }

        if (!n.IsElement)
        {
            Fail(f);
            return;
        }

        if (f.SkipSelf)
        {
            f.ForceContents = true;
            f.Stage = Stage.Contents;
            return;
        }

        // Step 2B: aria-labelledby, unless already inside one.
        if (!f.InLabelledBy)
        {
            List<Node> refs = ResolveRefs(n, "aria-labelledby");
            if (refs.Count > 0)
            {
                f.Refs = refs;
                f.RefIdx = 0;
                f.RefsSource = AxTextSource.LabelledBy;
                f.AfterRefs = Stage.AriaLabel;
                f.RefsInNative = false;
                f.Stage = Stage.Refs;
                return;
            }
        }

        f.Stage = Stage.AriaLabel;
    }

    private void DoRefs(Frame f)
    {
        if (f.RefMark >= 0)
        {
            // A referenced node finished: separate it from the text before it with one space.
            if (_sb.Length > f.RefMark && f.RefMark > f.OutStart)
            {
                _sb.Insert(f.RefMark, ' ');
            }

            f.RefMark = -1;
        }

        if (f.RefIdx < f.Refs!.Count)
        {
            Node r = f.Refs[f.RefIdx++];
            if (f.RefsSource is AxTextSource.LabelledBy or AxTextSource.DescribedBy)
            {
                _referenced.Add(r.Index);
            }

            f.RefMark = _sb.Length;
            Push(f, r, direct: !f.RefsInNative, inLabelledBy: !f.RefsInNative, inNative: f.RefsInNative, descendant: false);
            return;
        }

        if (f.HasText)
        {
            Finish(f, f.RefsSource, null, f.Refs);
            return;
        }

        _sb.Length = f.OutStart;
        if (f.Synthetic)
        {
            Fail(f);
            return;
        }

        f.Related = null;
        f.Stage = f.AfterRefs;
    }

    private static bool IsEmbeddedControl(AriaRole? role) =>
        role is { Name: "textbox" or "combobox" or "listbox" or "slider" or "spinbutton" or "progressbar" or "meter" or "scrollbar" };

    /// <summary>AccName 1.2 step 2E: a control inside a label, a referenced element or the contents being read contributes its value.</summary>
    private bool IsEmbedded(Frame f, AriaRole? role) =>
        !f.Top && f.Node.Index != _topIndex && (f.InLabelledBy || f.InNative || f.Descendant) && IsEmbeddedControl(role);

    private void DoAriaLabel(Frame f)
    {
        Node n = f.Node;
        string? label = StateBuilder.AriaAttr(n, "aria-label");
        AriaRole? role = RoleOf(n);
        bool embedded = IsEmbedded(f, role);
        if (embedded && label is not null && role is { Name: "progressbar" or "meter" } && string.IsNullOrEmpty(EmbeddedValue(n, role)))
        {
            // A progress indicator with no value to contribute is named by its label (profile entry name-descendant-roles).
            embedded = false;
        }

        if (label is not null && TreeText.Trim(label).Length > 0 && !embedded)
        {
            // Step 2C.
            Emit(f, label);
            Finish(f, AxTextSource.AriaLabel, "aria-label");
            return;
        }

        f.Stage = Stage.Embedded;
    }

    private void DoEmbedded(Frame f)
    {
        Node n = f.Node;
        AriaRole? role = RoleOf(n);
        f.Stage = Stage.NativePre;
        if (!IsEmbedded(f, role))
        {
            return;
        }

        // Step 2E: a control inside a label contributes its value.
        string? text = EmbeddedValue(n, role!);
        if (text is null)
        {
            f.ForceContents = true;
            return;
        }

        Emit(f, text);
        Finish(f, AxTextSource.Contents);
    }

    private FormStateOverrides? FormState => _styles.Context.HasFormState ? _styles.Context.FormState : null;

    private string? EmbeddedValue(Node n, AriaRole role)
    {
        bool html = n.Namespace == ElementNamespace.Html;
        switch (role.Name)
        {
            case "textbox":
                if (html && n.LocalName == "input")
                {
                    return FormReads.InputValue(n, FormState) ?? string.Empty;
                }

                if (html && n.LocalName == "textarea")
                {
                    return FormReads.TextareaText(n, FormState);
                }

                return null;
            case "combobox":
            case "listbox":
                if (html && n.LocalName == "select")
                {
                    return SelectedOptionsText(n, FormState);
                }

                if (html && n.LocalName == "input")
                {
                    return FormReads.InputValue(n, FormState) ?? string.Empty;
                }

                return AriaSelectedText(n) is { Length: > 0 } picked ? picked : null;
            default:
            {
                string? vt = n.GetAttribute("aria-valuetext");
                if (vt is not null && TreeText.Trim(vt).Length > 0)
                {
                    return vt;
                }

                string? vn = n.GetAttribute("aria-valuenow");
                if (vn is not null && TreeText.Trim(vn).Length > 0)
                {
                    return vn;
                }

                if (html && n.LocalName == "input")
                {
                    return FormReads.InputValue(n, FormState) ?? string.Empty;
                }

                if (html && n.LocalName is "progress" or "meter")
                {
                    return n.GetAttribute("value") ?? string.Empty;
                }

                return string.Empty;
            }
        }
    }

    private static string OptionText(Node option)
    {
        string? label = option.GetAttribute("label");
        return label is { Length: > 0 } ? label : TreeText.Collapse(option.TextContent ?? string.Empty);
    }

    internal static string SelectedOptionsText(Node select, FormStateOverrides? form = null)
    {
        var sb = new StringBuilder();
        Node firstEnabled = default;
        Node lastSelected = default;
        bool multiple = select.HasAttribute("multiple");
        int visited = 0;
        for (Node d = select.NextInDocumentOrder(select); !d.IsNull && visited++ < 100_000; d = d.NextInDocumentOrder(select))
        {
            if (!d.IsElement || d.Namespace != ElementNamespace.Html || d.LocalName != "option")
            {
                continue;
            }

            if (firstEnabled.IsNull && !FormReads.OptionDisabled(d, form))
            {
                firstEnabled = d;
            }

            if (FormReads.Selected(d, form))
            {
                lastSelected = d;
                if (multiple)
                {
                    if (sb.Length > 0)
                    {
                        sb.Append(' ');
                    }

                    sb.Append(OptionText(d));
                }
            }
        }

        if (multiple)
        {
            return sb.ToString();
        }

        // HTML 4.10.7 selectedness: the last option marked selected, else the first option that is not disabled.
        Node chosen = !lastSelected.IsNull ? lastSelected : firstEnabled;
        return chosen.IsNull ? string.Empty : OptionText(chosen);
    }

    private static string AriaSelectedText(Node widget)
    {
        var sb = new StringBuilder();
        int visited = 0;
        for (Node d = widget.NextInDocumentOrder(widget); !d.IsNull && visited++ < 100_000; d = d.NextInDocumentOrder(widget))
        {
            if (d.IsElement && TreeText.EqualsIgnoreCase(d.GetAttribute("aria-selected"), "true"))
            {
                if (sb.Length > 0)
                {
                    sb.Append(' ');
                }

                sb.Append(TreeText.Collapse(d.TextContent ?? string.Empty));
            }
        }

        return sb.ToString();
    }

    private void DoNativePre(Frame f)
    {
        f.Native ??= BuildNative(f.Node);
        while (f.NativeIdx < f.Native.Count)
        {
            NativeStep st = f.Native[f.NativeIdx++];
            switch (st.Kind)
            {
                case StepKind.Attr:
                {
                    string? v = f.Node.GetAttribute(st.Name!);
                    if (v is not null && st.Name == "alt" && !f.Direct && TreeText.Trim(v).Length == 0)
                    {
                        // HTML-AAM: an image with an empty alt is decorative; no other attribute names it.
                        Fail(f);
                        return;
                    }

                    if (v is not null && TreeText.Trim(v).Length > 0)
                    {
                        Emit(f, v);
                        Finish(f, AxTextSource.NativeAttribute, st.Name);
                        return;
                    }

                    break;
                }

                case StepKind.Elements:
                    if (st.Nodes is { Count: > 0 })
                    {
                        f.Refs = [.. st.Nodes];
                        f.RefIdx = 0;
                        f.RefsSource = AxTextSource.NativeLabelElement;
                        f.RefsInNative = true;
                        f.AfterRefs = Stage.NativePre;
                        f.Stage = Stage.Refs;
                        return;
                    }

                    break;
                default:
                    break;
            }
        }

        f.Stage = Stage.Contents;
    }

    private List<NativeStep> BuildNative(Node n)
    {
        List<NativeStep>? steps = null;
        if (n.Namespace == ElementNamespace.Svg)
        {
            // SVG-AAM section 5.2: a title child element names the element.
            for (Node c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                if (c.IsElement && c.Namespace == ElementNamespace.Svg && c.LocalName == "title")
                {
                    (steps ??= []).Add(new NativeStep(StepKind.Elements, null, null, [c]));
                    break;
                }
            }

            return steps ?? NoSteps;
        }

        if (n.Namespace != ElementNamespace.Html)
        {
            return NoSteps;
        }

        switch (n.LocalName)
        {
            case "input":
                switch (HtmlSemantics.GetInputType(n))
                {
                    case HtmlInputType.Hidden:
                        break;
                    case HtmlInputType.Image:
                        (steps ??= []).Add(new NativeStep(StepKind.Elements, null, null, LabelsOf(n)));
                        (steps ??= []).Add(new NativeStep(StepKind.Attr, "alt", null, null));
                        break;
                    case HtmlInputType.Button:
                    case HtmlInputType.Submit:
                    case HtmlInputType.Reset:
                        (steps ??= []).Add(new NativeStep(StepKind.Elements, null, null, LabelsOf(n)));
                        (steps ??= []).Add(new NativeStep(StepKind.Attr, "value", null, null));
                        break;
                    default:
                        (steps ??= []).Add(new NativeStep(StepKind.Elements, null, null, LabelsOf(n)));
                        break;
                }

                break;
            case "button":
            case "select":
            case "textarea":
            case "meter":
            case "progress":
            case "output":
                (steps ??= []).Add(new NativeStep(StepKind.Elements, null, null, LabelsOf(n)));
                break;
            case "img":
            case "area":
                (steps ??= []).Add(new NativeStep(StepKind.Attr, "alt", null, null));
                break;
            case "fieldset":
                AddChild(ref steps, n, "legend");
                break;
            case "table":
                AddChild(ref steps, n, "caption");
                break;
            case "figure":
                AddChild(ref steps, n, "figcaption");
                break;
            case "optgroup":
            case "track":
                (steps ??= []).Add(new NativeStep(StepKind.Attr, "label", null, null));
                break;
            case "option":
                (steps ??= []).Add(new NativeStep(StepKind.Attr, "label", null, null));
                break;
            default:
                // HTML 4.10.2 and HTML-AAM: a form-associated custom element is labelable, so its labels name it like a native control's.
                if (LabelIndex.IsLabelable(n))
                {
                    (steps ??= []).Add(new NativeStep(StepKind.Elements, null, null, LabelsOf(n)));
                }

                break;
        }

        return steps ?? NoSteps;
    }

    private void AddChild(ref List<NativeStep>? steps, Node n, string local)
    {
        for (Node c = n.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.IsElement && c.Namespace == ElementNamespace.Html && c.LocalName == local && !_hidden.NotRendered(c.Index))
            {
                (steps ??= []).Add(new NativeStep(StepKind.Elements, null, null, [c]));
                return;
            }
        }
    }

    private bool ContentsAllowed(Frame f)
    {
        if (f.Node.Namespace == ElementNamespace.Html && f.Node.LocalName == "select")
        {
            // The options of a select are shown only in its popup: they are not its contents.
            return false;
        }

        if (f.ForceContents)
        {
            return true;
        }

        if (!f.Top)
        {
            return f.InLabelledBy || f.InNative || !f.Descendant || DescendantContentsAllowed(f.Node);
        }

        AriaRole? role = RoleOf(f.Node);
        if (role is not null)
        {
            // A row is not named from its cells: the cells carry the text (profile entry row-name).
            // Profile entry name-from-contents-roles: Chromium names a dt (a term) from its contents, which WPT html-aam does not expect of a dfn, and a time not at all.
            return (role.Name == "term" && f.Node.LocalName == "dt") || (role.NameFromContents && role.Name is not ("row" or "time"));
        }

        // HTML-AAM: summary has no role of its own but is named from its contents.
        return f.Node.Namespace == ElementNamespace.Html && f.Node.LocalName == "summary";
    }

    // Roles whose children a name from contents reads when the role is met inside the contents being read (profile entry name-descendant-roles):
    // the roles that take their name from contents, the text-level and structural roles that have no name of their own, and `directory`/`doc-*` links and
    // headings. Chromium reads nothing from the others (group, toolbar, table, grid, row, tree, menu, the landmarks, document structure such as
    // article, figure, note, dialog and status, and widgets such as slider, listbox, combobox and tablist), although WAI-ARIA gives them no name from
    // contents either, so a tree item named from its contents does not take the items of its nested group.
    private static readonly HashSet<string> DescendantRoles = new(StringComparer.Ordinal)
    {
        "button", "cell", "checkbox", "columnheader", "gridcell", "heading", "link", "menuitem", "menuitemcheckbox", "menuitemradio", "option", "radio", "rowheader",
        "switch", "tab", "tooltip", "treeitem", "textbox", "searchbox", "caption", "code", "definition", "deletion", "directory", "emphasis", "generic", "insertion",
        "list", "listitem", "mark", "math", "none", "paragraph", "presentation", "strong", "subscript", "superscript", "term", "time", "graphics-object",
        "doc-backlink", "doc-biblioref", "doc-glossref", "doc-noteref", "doc-subtitle",
    };

    private bool DescendantContentsAllowed(Node n)
    {
        AriaRole? role = RoleOf(n);
        if (role is null || n.Namespace == ElementNamespace.Svg)
        {
            return true;
        }

        if (DescendantRoles.Contains(role.Name))
        {
            return true;
        }

        // A native table and its row groups and rows are read, although the same roles written on a div are not (Chrome 156: <div role=button>B<table>...T
        // gives "B T" and a div with role=table gives "B").
        if (n.Namespace == ElementNamespace.Html && n.LocalName is "table" or "thead" or "tbody" or "tfoot" or "tr" && n.GetAttribute("role") is null)
        {
            return true;
        }

        // `form` and `region` written as a role on an element that gives them no name are plain containers in Chromium.
        return role.Name is "form" or "region" && n.GetAttribute("role") is not null && n.GetAttribute("aria-label") is null && n.GetAttribute("aria-labelledby") is null;
    }

    private void DoContents(Frame f)
    {
        if (!ContentsAllowed(f))
        {
            f.Stage = Stage.Title;
            return;
        }

        if (f.PendingSpace)
        {
            _sb.Append(' ');
            f.PendingSpace = false;
        }

        Node el = f.Node;
        while (true)
        {
            switch (f.Phase)
            {
                case 0:
                    f.Phase = 1;
                    if (!f.SkipSelf)
                    {
                        AppendPseudo(f, PseudoElementKind.Before);
                    }

                    f.Cursor = el.FlatFirstChild;
                    break;
                case 1:
                {
                    if (f.Cursor.IsNull)
                    {
                        f.Phase = 2;
                        f.Owned = _owns.OwnedBy(el.Index);
                        f.OwnedIdx = 0;
                        break;
                    }

                    Node c = f.Cursor;
                    f.Cursor = c.FlatNextSibling;
                    if (c.IsElement && _owns.OwnerOf(c.Index) >= 0)
                    {
                        break;
                    }

                    if (VisitChild(f, c))
                    {
                        return;
                    }

                    break;
                }

                case 2:
                {
                    if (f.Owned is null || f.OwnedIdx >= f.Owned.Count)
                    {
                        f.Phase = 3;
                        break;
                    }

                    Node oc = _doc.GetNode(f.Owned[f.OwnedIdx++]);
                    if (VisitChild(f, oc))
                    {
                        return;
                    }

                    break;
                }

                case 3:
                    f.Phase = 4;
                    if (!f.SkipSelf)
                    {
                        AppendPseudo(f, PseudoElementKind.After);
                    }

                    break;
                default:
                    if (f.HasText)
                    {
                        Finish(f, AxTextSource.Contents);
                        return;
                    }

                    // A descendant that holds only white space keeps it (it separates its neighbours), unless a title can name it.
                    if (!f.Top && !f.Direct && _sb.Length > f.OutStart && f.Node.GetAttribute("title") is null)
                    {
                        Finish(f, AxTextSource.Contents);
                        return;
                    }

                    _sb.Length = f.OutStart;
                    f.Stage = Stage.Title;
                    return;
            }
        }
    }

    /// <summary>Handles one child of a contents traversal; true when a frame was pushed for it.</summary>
    private bool VisitChild(Frame f, Node c)
    {
        if (++_work > _workLimit)
        {
            LimitReached = true;
            return false;
        }

        if (c.Kind == NodeKind.Text)
        {
            if (HiddenForText(c, f.BaseMask) == HiddenReasons.None)
            {
                EmitText(f, c);
            }

            return false;
        }

        if (!c.IsElement)
        {
            return false;
        }

        HiddenReasons hiddenReasons = HiddenFor(c, f.BaseMask);
        if (hiddenReasons != HiddenReasons.None && hiddenReasons != HiddenReasons.VisibilityHidden)
        {
            return false;
        }

        // SVG 2 (Rendering): style, script and metadata are never rendered, so their text is no content, and Chromium reads a desc only for
        // an aria-labelledby or aria-describedby reference (profile entry svg-unrendered-elements). This also covers a hidden referenced
        // root, whose hidden descendants are otherwise read.
        if (c.Namespace == ElementNamespace.Svg && (c.LocalName is "style" or "script" or "metadata" || (c.LocalName == "desc" && !f.InLabelledBy)))
        {
            return false;
        }

        if (c.Namespace == ElementNamespace.Html && c.LocalName == "br")
        {
            _sb.Append(' ');
            return false;
        }

        // Block-level children are set off by a space on each side; inline ones run together (step 2F.ii).
        if (!IsInline(c))
        {
            _sb.Append(' ');
            f.PendingSpace = true;
        }

        Push(f, c, direct: false, inLabelledBy: f.InLabelledBy, inNative: f.InNative, descendant: true);
        return true;
    }

    /// <summary>
    /// True when the element's box is a plain inline one, whose text runs on with its neighbours. Profile entry
    /// <c>name-block-spacing</c>: a <c>display: contents</c> element and a child of a flex or grid container (blockified, CSS Display 3
    /// section 2.7) are set off by spaces like blocks.
    /// </summary>
    private bool IsInline(Node el)
    {
        DisplayValue d = _styles.GetStyle(el).Display;
        if (d.Kind == DisplayKind.Contents && el.IsSlot)
        {
            // A slot's contents run on with its neighbours: Chrome 156 gives "LX" for a slotted "L" beside the text "X" (profile entry name-hidden-slot-text).
            return true;
        }

        if (el.Namespace == ElementNamespace.Svg && el.LocalName == "svg")
        {
            // An embedded svg is set off from the text around it by spaces (Chrome 156: "Loading" beside a progressbar svg named "Loading").
            return false;
        }

        if (d.Kind != DisplayKind.Box || d.Outside != DisplayOutside.Inline || d.Inside != DisplayInside.Flow || d.IsListItem)
        {
            return false;
        }

        Node parent = el.FlatParent;
        if (parent.IsElement)
        {
            DisplayValue pd = _styles.GetStyle(parent).Display;
            if (pd.Kind == DisplayKind.Box && pd.Inside is DisplayInside.Flex or DisplayInside.Grid or DisplayInside.GridLanes)
            {
                return false;
            }
        }

        return true;
    }

    private void AppendPseudo(Frame f, PseudoElementKind kind)
    {
        Node el = f.Node;
        if (TextBox(_styles, el, kind) is not { } ps)
        {
            return;
        }

        bool apart = SetsApart(ps);
        if (apart)
        {
            _sb.Append(' ');
        }

        foreach (ContentItem item in TextItems(ps.Content!))
        {
            switch (item.Kind)
            {
                case ContentItemKind.Text:
                    Emit(f, item.Text);
                    break;
                case ContentItemKind.Attr:
                    Emit(f, item.Text is null ? null : el.GetAttribute(item.Text) ?? item.Fallback);
                    break;
                case ContentItemKind.Counter:
                    Emit(f, _counters.Resolve(el, kind, item));
                    break;
                case ContentItemKind.OpenQuote:
                    Emit(f, "\u201C");
                    break;
                case ContentItemKind.CloseQuote:
                    Emit(f, "\u201D");
                    break;
                default:
                    break;
            }
        }

        if (apart)
        {
            _sb.Append(' ');
        }
    }

    // The three below are all a name reads of a pseudo-element, and are what an update compares to tell whether a name may have changed.
    internal static ComputedStyle? TextBox(DocumentStyles styles, Node el, PseudoElementKind kind)
    {
        ComputedStyle? ps = styles.HasGeneratedContent(el, kind) ? styles.GetPseudoStyle(el, kind) : null;
        return ps is { Display.IsRendered: true, Content: { IsNone: false, IsNormal: false } } ? ps : null;
    }

    internal static IReadOnlyList<ContentItem> TextItems(ContentValue content) => content.HasAlternativeText ? content.AlternativeText : content.Items;

    // Text that is not plain inline content, or is alternative text, is separated from what surrounds it by spaces.
    internal static bool SetsApart(ComputedStyle ps)
    {
        bool inline = ps.Display.Kind == DisplayKind.Contents || (ps.Display.Kind == DisplayKind.Box && ps.Display.Outside == DisplayOutside.Inline && ps.Display.Inside == DisplayInside.Flow);
        return !inline || ps.Content!.HasAlternativeText;
    }

    private void DoTitle(Frame f)
    {
        // Step 2I: the tooltip attribute.
        string? title = f.Node.GetAttribute("title");
        if (title is not null && TreeText.Trim(title).Length > 0)
        {
            Emit(f, title);
            Finish(f, AxTextSource.Title, "title");
            return;
        }

        f.Stage = Stage.NativePost;
    }

    private Node FigureCaption(Node img)
    {
        Node figure = img.Parent;
        if (!figure.IsElement || figure.Namespace != ElementNamespace.Html || figure.LocalName != "figure")
        {
            return default;
        }

        Node caption = default;
        for (Node c = figure.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Text)
            {
                foreach (char ch in c.Data)
                {
                    if (!TreeText.IsWs(ch))
                    {
                        return default;
                    }
                }
            }
            else if (c.IsElement && c.Namespace == ElementNamespace.Html && c.LocalName == "figcaption")
            {
                if (caption.IsNull && !_hidden.NotRendered(c.Index))
                {
                    caption = c;
                }
            }
            else if (c != img)
            {
                return default;
            }
        }

        return caption;
    }

    private void DoNativePost(Frame f)
    {
        Node n = f.Node;
        if (!f.Synthetic && n.Namespace == ElementNamespace.Html)
        {
            string local = n.LocalName;
            bool placeholderField = local == "textarea"
                || (local == "input" && HtmlSemantics.GetInputType(n) is HtmlInputType.Text or HtmlInputType.Search or HtmlInputType.Telephone or HtmlInputType.Url or HtmlInputType.Email or HtmlInputType.Password or HtmlInputType.Number);
            if (placeholderField && n.GetAttribute("placeholder") is { } ph && TreeText.Trim(ph).Length > 0)
            {
                Emit(f, ph);
                Finish(f, AxTextSource.Placeholder, "placeholder");
                return;
            }

            if (placeholderField && n.GetAttribute("aria-placeholder") is { } aph && TreeText.Trim(aph).Length > 0)
            {
                Emit(f, aph);
                Finish(f, AxTextSource.Placeholder, "aria-placeholder");
                return;
            }

            if (local == "img" && !f.FigureTried && n.GetAttribute("alt") is null && FigureCaption(n) is { IsNull: false } caption)
            {
                // HTML-AAM: an img with no alt that fills its figure is named by the figure's figcaption.
                f.FigureTried = true;
                f.Refs = [caption];
                f.RefIdx = 0;
                f.RefsSource = AxTextSource.NativeLabelElement;
                f.RefsInNative = true;
                f.AfterRefs = Stage.NativePost;
                f.Stage = Stage.Refs;
                return;
            }

            if (local == "input")
            {
                // The text a browser shows on a button with no value of its own (HTML section 4.10.5.1).
                string? text = HtmlSemantics.GetInputType(n) switch
                {
                    HtmlInputType.Submit or HtmlInputType.Image => "Submit",
                    HtmlInputType.Reset => "Reset",
                    _ => null,
                };
                if (text is not null)
                {
                    Emit(f, text);
                    Finish(f, AxTextSource.NativeAttribute);
                    return;
                }
            }
        }

        Fail(f);
    }
}
