using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;

namespace RecursiveAI.OneHtml.Dom;

internal enum LiveStatus
{
    NeedMoreInput,
    Yielded,
    ScriptReady,
    EndOfDocument,
}

// The tree builder when it builds into a MutableDocument that scripts may change between tokens (HTML 13.2.6, with
// scripting). The builder keeps its own small record of every element it made (the "mirror": name, namespace,
// attributes and the flags the algorithm needs), numbered as in a batch parse. The tree itself is the working
// document's: a mirror element gets its working node when it is first linked into the tree, and every question about
// parents and siblings is asked of the working tree, so what a script did to the tree is what the parser sees.
//
// A script may move a node the parser is still filling into another document. Adoption copies it there and frees the
// original, and tells the parsers that know the node (NodesAdopted). The parser goes on into the copy (HTML 13.2.6
// holds elements, not places), and makes what goes into it in that node's document (13.2.6.1, "create an element for a
// token"). So every operation on a node is asked of DocOf(its mirror), which is the parser's own document nearly always.
internal sealed partial class TreeBuilder
{
    private readonly MutableDocument? _doc;
    private ulong[] _liveKeys = [];
    private readonly Dictionary<ulong, int>? _idOfKey;

    // The mirrors whose node was adopted into another document: that document by mirror id, and the mirror by document and key.
    private Dictionary<int, MutableDocument>? _awayDocs;
    private Dictionary<(MutableDocument, ulong), int>? _awayIds;
    private int _scriptReady = -1;

    // The script element about to be made in the working document, and where its text starts in the page source.
    private int _scriptElement = -1;
    private SourcePosition _scriptPosition;
    private bool _metaEncodingTentative;

    // HTML 13.2.6.1 "pending text": consecutive characters are held here and go into the tree as one insertion or one
    // "replace data", so a run costs time and memory in proportion to its length however it was tokenized.
    private const int KeptTextCapacity = 1 << 16;
    private char[] _textRun = [];
    private int _textRunLength;
    private int _textRunParent;
    private int _textRunBefore;
    private int _textRunBase;

    /// <summary>Called when a <c>&lt;meta&gt;</c> declares an encoding while the encoding is still tentative.</summary>
    internal Action<Encodings.WhatwgEncoding>? OnMetaEncoding { get; set; }

    /// <summary>HTML "abort a parser": pops every open element; the document keeps what was built.</summary>
    internal void AbortLive()
    {
        FlushText();

        while (_sp > 0)
        {
            Pop();
        }

        _scriptReady = -1;
        _stop = true;
    }

    /// <summary>Stops the parse after the token being processed (the host must restart with another encoding).</summary>
    internal void StopLive() => _stop = true;

    /// <summary>Whether a <c>&lt;meta&gt;</c> may still change the encoding (HTML 13.2.3.4 confidence tentative).</summary>
    public bool MetaEncodingTentative
    {
        get => _metaEncodingTentative;
        set => _metaEncodingTentative = value;
    }

    public TreeBuilder(MutableDocument doc, HtmlTokenizer tokenizer, ParseOptions options, ParseLimits limits)
    {
        TakeScratch();
        _doc = doc;
        _liveKeys = new ulong[64];
        _idOfKey = [];
        _tz = tokenizer;
        _options = options;
        _limits = limits;
        _scripting = options.ScriptingEnabled;
        _names = doc.ParserNames;
        _a = new Arena(256, 128, limits.MaxNodes, limits.MaxTotalAttributes);
        _a.AddNode(NodeKind.Document, Html, -1);
        SetKey(0, doc, 0);
        doc.ParserAttach(this);
        _mode = Mode.Initial;
    }

    // The mirror of the node the node being made goes into, or -1: it decides the node's document and custom element registry.
    private int _intendedParent = -1;

    private ReadOnlySpan<char> Txt => _text is not null ? _text : _tz.TextView;

    private MutableDocument DocOf(int id) => _awayDocs is { } away && away.TryGetValue(id, out MutableDocument? d) ? d : _doc!;

    private void SetKey(int id, MutableDocument doc, int slot)
    {
        if (id >= _liveKeys.Length)
        {
            Array.Resize(ref _liveKeys, Math.Max(id + 1, _liveKeys.Length * 2));
        }

        ulong key = doc.KeyOf(slot);
        _liveKeys[id] = key;
        if (ReferenceEquals(doc, _doc))
        {
            _idOfKey![key] = id;
            _awayDocs?.Remove(id);
        }
        else
        {
            (_awayDocs ??= [])[id] = doc;
            (_awayIds ??= [])[(doc, key)] = id;
        }
    }

    /// <summary>
    /// <paramref name="from"/> is about to free the nodes it gave to <paramref name="to"/>: the parser's handles follow them. True when the
    /// parser knew one of them.
    /// </summary>
    internal bool NodesAdopted(MutableDocument from, MutableDocument to, List<(int Old, int New)> pairs)
    {
        bool known = false;
        foreach ((int old, int made) in pairs)
        {
            ulong key = from.KeyOf(old);
            int id = 0;
            if (ReferenceEquals(from, _doc) ? _idOfKey!.Remove(key, out id) : _awayIds is not null && _awayIds.Remove((from, key), out id))
            {
                SetKey(id, to, made);
                known = true;
            }
        }

        return known;
    }

    // The parser's atom for a name, as an atom of another document of its.
    private int AtomIn(MutableDocument doc, int atom) => ReferenceEquals(doc, _doc) || atom < 0 ? atom : doc.ParserNames.Intern(_names.NameOf(atom));

    /// <summary>The slot, in <see cref="DocOf"/>, of the working node of a mirror element, making it first if it was never linked.</summary>
    private int RealOf(int id)
    {
        ulong k = id < _liveKeys.Length ? _liveKeys[id] : 0;
        if (k == 0)
        {
            return Realize(id);
        }

        if (!DocOf(id).ParserAlive(k))
        {
            throw new DomException(DomExceptionKind.StaleNode, "A node the parser is still building into was released.");
        }

        return (int)(uint)k;
    }

    private int Realize(int id)
    {
        int parent = _intendedParent;
        MutableDocument doc = parent >= 0 ? DocOf(parent) : _doc!;
        int slot;
        switch ((NodeKind)_a.Kind[id])
        {
            case NodeKind.Element:
                if (doc.ParserHasRegistry)
                {
                    // The element gets the custom element registry of the node it is being created for (HTML 13.2.6.1, "looking up a custom
                    // element registry"); the same rule as the batch parse, which reads it from the finished tree.
                    // HTML 13.2.6.1 "create an element for a token" with "will execute script": the registry constructs a custom element
                    // synchronously and appends the token's attributes afterwards.
                    var attrs = new List<MutableAttr>(_a.AttrCount[id]);
                    int first = _a.AttrStart[id];
                    for (int i = 0; i < _a.AttrCount[id]; i++)
                    {
                        int row = first + i;
                        attrs.Add(new MutableAttr((AttributeNamespace)((_a.AFlags[row] & AF.NsMask) >> AF.NsShift), _names.NameOf(_a.AName[row]), new string(AttrValue(row))));
                    }

                    slot = doc.ParserCreateForToken(_names.NameOf(_a.Name[id]), (ElementNamespace)_a.Ns[id], attrs, (_a.Flags[id] & F.IntegrationPoint) != 0, parent >= 0 ? RealOf(parent) : -1);
                    SetKey(id, doc, slot);
                }
                else
                {
                    slot = doc.ParserCreateElement((ElementNamespace)_a.Ns[id], AtomIn(doc, _a.Name[id]), (_a.Flags[id] & F.IntegrationPoint) != 0);
                    SetKey(id, doc, slot);
                    int start = _a.AttrStart[id];
                    for (int i = 0; i < _a.AttrCount[id]; i++)
                    {
                        int row = start + i;
                        doc.ParserAddAttribute(slot, (AttributeNamespace)((_a.AFlags[row] & AF.NsMask) >> AF.NsShift), AtomIn(doc, _a.AName[row]), AttrValue(row));
                    }
                }

                if (id == _scriptElement)
                {
                    doc.ParserSetScriptPosition(slot, _scriptPosition);
                    _scriptElement = -1;
                }

                int content = _a.Aux[id];
                if (content >= 0 && _a.Kind[content] == (byte)NodeKind.DocumentFragment)
                {
                    SetKey(content, doc, doc.ParserAux(slot));
                }

                return slot;
            case NodeKind.DocumentType:
                slot = doc.ParserCreateDoctype(AtomIn(doc, _a.Name[id]));
                SetKey(id, doc, slot);
                return slot;
            default:
                throw new InvalidOperationException("The parser has no working node for a mirror node of kind " + (NodeKind)_a.Kind[id] + ".");
        }
    }

    /// <summary>The mirror id of a working node, making a mirror for one the parser did not build (a script made it).</summary>
    private int IdOfSlot(MutableDocument doc, int slot)
    {
        ulong key = doc.KeyOf(slot);
        int known = 0;
        if (ReferenceEquals(doc, _doc) ? _idOfKey!.TryGetValue(key, out known) : _awayIds is not null && _awayIds.TryGetValue((doc, key), out known))
        {
            return known;
        }

        int id = _a.AddNode(doc.ParserKind(slot), doc.ParserNs(slot), doc.ParserKind(slot) is not (NodeKind.Element or NodeKind.ProcessingInstruction or NodeKind.DocumentType) ? -1
            : ReferenceEquals(doc, _doc) ? doc.ParserName(slot) : _names.Intern(doc.ParserNames.NameOf(doc.ParserName(slot))));
        if (doc.ParserIsIntegration(slot))
        {
            _a.Flags[id] |= F.IntegrationPoint;
        }

        SetKey(id, doc, slot);
        if (!ReferenceEquals(doc, _doc))
        {
            doc.ParserAttach(this);
        }

        int aux = doc.ParserAux(slot);
        if (aux >= 0 && doc.ParserKind(slot) == NodeKind.Element)
        {
            _a.Aux[id] = IdOfSlot(doc, aux);
        }

        return id;
    }

    private int ParentOf(int id)
    {
        if (_doc is null)
        {
            return _a.Parent[id];
        }

        if (id >= _liveKeys.Length || _liveKeys[id] == 0)
        {
            return -1;
        }

        MutableDocument doc = DocOf(id);
        int p = doc.ParserParent(RealOf(id));
        return p < 0 ? -1 : IdOfSlot(doc, p);
    }

    private void LinkInsert(int parent, int before, int node)
    {
        if (_doc is null)
        {
            if (_a.Parent[node] >= 0)
            {
                _a.Detach(node);
            }

            _a.Insert(parent, before, node);
            return;
        }

        FlushText();
        MutableDocument doc = DocOf(parent);
        RealizeFor(parent, node);
        int ns = Adopted(doc, node);
        doc.ParserInsert(RealOf(parent), ns, before < 0 || !ReferenceEquals(DocOf(before), doc) ? -1 : RealOf(before));
    }

    private void RealizeFor(int parent, int node)
    {
        _intendedParent = parent;
        try
        {
            _ = RealOf(node);
        }
        finally
        {
            _intendedParent = -1;
        }
    }

    // The node's slot in the document it is about to be inserted into; a node of another one is adopted first (DOM 4.2.3 "insert").
    private int Adopted(MutableDocument doc, int node)
    {
        MutableDocument from = DocOf(node);
        if (!ReferenceEquals(from, doc))
        {
            doc.AdoptNode(from.Make(RealOf(node)));
        }

        return RealOf(node);
    }

    private void LinkDetach(int node)
    {
        if (_doc is null)
        {
            _a.Detach(node);
            return;
        }

        if (node < _liveKeys.Length && _liveKeys[node] != 0)
        {
            DocOf(node).ParserRemove(RealOf(node));
        }
    }

    // HTML 13.2.6.1 "insert a character": the data joins the pending text, which is flushed first when it belongs to another
    // insertion location.
    private void InsertCharsLive(int parent, int before, ReadOnlySpan<char> s)
    {
        if (s.IsEmpty)
        {
            return;
        }

        if (_textRunLength > 0 && (parent != _textRunParent || before != _textRunBefore))
        {
            FlushText();
        }

        MutableDocument doc = DocOf(parent);
        if (_textRunLength == 0)
        {
            _textRunParent = parent;
            _textRunBefore = before;
            int prev = TextBefore(doc, RealOf(parent), before);
            _textRunBase = prev >= 0 ? doc.ParserDataLength(prev) : 0;
        }

        // The length limit of the node the text will end up in is checked before the buffer grows.
        int length = checked(_textRunLength + s.Length);
        doc.ParserCheckValue(checked(_textRunBase + length));
        if (length > _textRun.Length)
        {
            Array.Resize(ref _textRun, (int)Math.Max(length, Math.Min(2L * _textRun.Length, Array.MaxLength)));
        }

        s.CopyTo(_textRun.AsSpan(_textRunLength));
        _textRunLength = length;
    }

    // The text node just before an insertion location, or -1.
    private int TextBefore(MutableDocument doc, int parentSlot, int before)
    {
        int prev = before < 0 || !ReferenceEquals(DocOf(before), doc) ? doc.ParserLast(parentSlot) : doc.ParserPrev(RealOf(before));
        return prev >= 0 && doc.ParserKind(prev) == NodeKind.Text ? prev : -1;
    }

    // HTML 13.2.6.1 "flush pending text". The standard asks for it before any token that is not a character, before an element
    // is made, when the insertion location changes and after the text held by "in table text". It is also done whenever the
    // parser hands control back to the host, so the tree shows everything read so far.
    private void FlushText()
    {
        int length = _textRunLength;
        if (length == 0)
        {
            return;
        }

        _textRunLength = 0;
        MutableDocument doc = DocOf(_textRunParent);
        int ps = RealOf(_textRunParent);
        ReadOnlySpan<char> data = _textRun.AsSpan(0, length);
        int prev = TextBefore(doc, ps, _textRunBefore);
        if (prev >= 0)
        {
            doc.ParserAppendText(prev, data);
        }
        else
        {
            doc.ParserInsert(ps, doc.ParserCreateData(NodeKind.Text, 0, data), _textRunBefore < 0 || !ReferenceEquals(DocOf(_textRunBefore), doc) ? -1 : RealOf(_textRunBefore));
        }

        if (_textRun.Length > KeptTextCapacity)
        {
            _textRun = [];
        }
    }

    private void InsertDataLive(int parent, int before, NodeKind kind, int nameAtom, ReadOnlySpan<char> data)
    {
        MutableDocument doc = DocOf(parent);
        int ps = RealOf(parent);
        int bs = before < 0 || !ReferenceEquals(DocOf(before), doc) ? -1 : RealOf(before);
        doc.ParserInsert(ps, doc.ParserCreateData(kind, AtomIn(doc, nameAtom), data), bs);
    }

    // The adoption agency algorithm's "take all of the child nodes of furthest block and append them to the new element".
    private void MoveChildrenLive(int from, int to)
    {
        // The new element is made for the furthest block, so it belongs to that node's document.
        RealizeFor(from, to);
        MutableDocument source = DocOf(from);
        MutableDocument target = DocOf(to);
        for (int c = source.ParserFirst(RealOf(from)); c >= 0; c = source.ParserFirst(RealOf(from)))
        {
            int moved = ReferenceEquals(source, target) ? c : target.AdoptNode(source.Make(c)).Slot;
            target.ParserInsert(RealOf(to), moved, -1);
            if (target.ParserParent(moved) != RealOf(to))
            {
                break; // a script put the new element inside what would move into it
            }
        }
    }

    private void AttachShadowLive(int host, int root, int bits, string? referenceTarget, string? adoptedSpecs)
    {
        MutableDocument doc = DocOf(host);
        int slot = doc.ParserAttachShadow(RealOf(host), bits, referenceTarget, adoptedSpecs);
        SetKey(root, doc, slot);
    }

    /// <summary>
    /// Reads tokens until the input is used up, a script is ready, the budget is spent or the document ends.
    /// <paramref name="script"/> is the script element when the result is <see cref="LiveStatus.ScriptReady"/>.
    /// </summary>
    public LiveStatus Pump(int tokenBudget, long deadlineTimestamp, out MutableNode script, CancellationToken cancellationToken)
    {
        _ct = cancellationToken;
        script = default;
        int n = 0;
        while (true)
        {
            if (_stop)
            {
                FlushText();
                return LiveStatus.EndOfDocument;
            }

            if (n >= tokenBudget || ((n & 63) == 63 && deadlineTimestamp != 0 && Stopwatch.GetTimestamp() >= deadlineTimestamp))
            {
                FlushText();
                return LiveStatus.Yielded;
            }

            _tz.InForeignContent = AdjustedIsForeign();
            bool read;
            try
            {
                read = _tz.TryNext(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                // The parser stays usable, and the host may look at the tree before it goes on.
                FlushText();
                throw;
            }

            if (!read)
            {
                FlushText();
                return LiveStatus.NeedMoreInput;
            }

            if (_tz.Kind != HtmlTokenKind.Character)
            {
                FlushText();
            }

            ProcessCurrentToken(_tz.Kind);
            n++;
            if (_scriptReady >= 0)
            {
                int id = _scriptReady;
                _scriptReady = -1;
                script = DocOf(id).Make(RealOf(id));
                return LiveStatus.ScriptReady;
            }
        }
    }
}
