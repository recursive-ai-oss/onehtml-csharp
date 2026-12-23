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
internal sealed partial class TreeBuilder
{
    private readonly MutableDocument? _doc;
    private ulong[] _liveKeys = [];
    private readonly Dictionary<ulong, int>? _idOfKey;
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
        SetKey(0, 0);
        _mode = Mode.Initial;
    }

    // The working node a mirror element is being linked into while it is made, or -1: it decides the element's custom element registry.
    private int _registryParent = -1;

    private ReadOnlySpan<char> Txt => _text is not null ? _text : _tz.TextView;

    private void SetKey(int id, int slot)
    {
        if (id >= _liveKeys.Length)
        {
            Array.Resize(ref _liveKeys, Math.Max(id + 1, _liveKeys.Length * 2));
        }

        ulong key = _doc!.KeyOf(slot);
        _liveKeys[id] = key;
        _idOfKey![key] = id;
    }

    /// <summary>The working node of a mirror element, making it first if it was never linked.</summary>
    private int RealOf(int id)
    {
        ulong k = id < _liveKeys.Length ? _liveKeys[id] : 0;
        if (k == 0)
        {
            return Realize(id);
        }

        if (!_doc!.ParserAlive(k))
        {
            throw new DomException(DomExceptionKind.StaleNode, "A node the parser is still building into was released.");
        }

        return (int)(uint)k;
    }

    private int Realize(int id)
    {
        MutableDocument doc = _doc!;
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

                    slot = doc.ParserCreateForToken(_names.NameOf(_a.Name[id]), (ElementNamespace)_a.Ns[id], attrs, (_a.Flags[id] & F.IntegrationPoint) != 0, _registryParent);
                    SetKey(id, slot);
                }
                else
                {
                    slot = doc.ParserCreateElement((ElementNamespace)_a.Ns[id], _a.Name[id], (_a.Flags[id] & F.IntegrationPoint) != 0);
                    SetKey(id, slot);
                    int start = _a.AttrStart[id];
                    for (int i = 0; i < _a.AttrCount[id]; i++)
                    {
                        int row = start + i;
                        doc.ParserAddAttribute(slot, (AttributeNamespace)((_a.AFlags[row] & AF.NsMask) >> AF.NsShift), _a.AName[row], AttrValue(row));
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
                    SetKey(content, doc.ParserAux(slot));
                }

                return slot;
            case NodeKind.DocumentType:
                slot = doc.ParserCreateDoctype(_a.Name[id]);
                SetKey(id, slot);
                return slot;
            default:
                throw new InvalidOperationException("The parser has no working node for a mirror node of kind " + (NodeKind)_a.Kind[id] + ".");
        }
    }

    /// <summary>The mirror id of a working node, making a mirror for one the parser did not build (a script made it).</summary>
    private int IdOfSlot(int slot)
    {
        MutableDocument doc = _doc!;
        ulong key = doc.KeyOf(slot);
        if (_idOfKey!.TryGetValue(key, out int known))
        {
            return known;
        }

        int id = _a.AddNode(doc.ParserKind(slot), doc.ParserNs(slot), doc.ParserKind(slot) is NodeKind.Element or NodeKind.ProcessingInstruction or NodeKind.DocumentType ? doc.ParserName(slot) : -1);
        if (doc.ParserIsIntegration(slot))
        {
            _a.Flags[id] |= F.IntegrationPoint;
        }

        SetKey(id, slot);
        int aux = doc.ParserAux(slot);
        if (aux >= 0 && doc.ParserKind(slot) == NodeKind.Element)
        {
            _a.Aux[id] = IdOfSlot(aux);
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

        int p = _doc.ParserParent(RealOf(id));
        return p < 0 ? -1 : IdOfSlot(p);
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
        int ps = RealOf(parent);
        _registryParent = ps;
        int ns;
        try
        {
            ns = RealOf(node);
        }
        finally
        {
            _registryParent = -1;
        }

        _doc.ParserInsert(ps, ns, before < 0 ? -1 : RealOf(before));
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
            _doc.ParserRemove(RealOf(node));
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

        MutableDocument doc = _doc!;
        if (_textRunLength == 0)
        {
            _textRunParent = parent;
            _textRunBefore = before;
            int prev = TextBefore(RealOf(parent), before);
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
    private int TextBefore(int parentSlot, int before)
    {
        MutableDocument doc = _doc!;
        int prev = before < 0 ? doc.ParserLast(parentSlot) : doc.ParserPrev(RealOf(before));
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
        MutableDocument doc = _doc!;
        int ps = RealOf(_textRunParent);
        ReadOnlySpan<char> data = _textRun.AsSpan(0, length);
        int prev = TextBefore(ps, _textRunBefore);
        if (prev >= 0)
        {
            doc.ParserAppendText(prev, data);
        }
        else
        {
            doc.ParserInsert(ps, doc.ParserCreateData(NodeKind.Text, 0, data), _textRunBefore < 0 ? -1 : RealOf(_textRunBefore));
        }

        if (_textRun.Length > KeptTextCapacity)
        {
            _textRun = [];
        }
    }

    private void InsertDataLive(int parent, int before, NodeKind kind, int nameAtom, ReadOnlySpan<char> data)
    {
        MutableDocument doc = _doc!;
        int ps = RealOf(parent);
        int bs = before < 0 ? -1 : RealOf(before);
        doc.ParserInsert(ps, doc.ParserCreateData(kind, nameAtom, data), bs);
    }

    // The adoption agency algorithm's "take all of the child nodes of furthest block and append them to the new element".
    private void MoveChildrenLive(int from, int to)
    {
        MutableDocument doc = _doc!;
        int fs = RealOf(from);
        int ts = RealOf(to);
        for (int c = doc.ParserFirst(fs); c >= 0; c = doc.ParserFirst(fs))
        {
            doc.ParserInsert(ts, c, -1);
        }
    }

    private void AttachShadowLive(int host, int root, int bits, string? referenceTarget, string? adoptedSpecs)
    {
        int slot = _doc!.ParserAttachShadow(RealOf(host), bits, referenceTarget, adoptedSpecs);
        SetKey(root, slot);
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
                script = _doc!.Make(RealOf(id));
                return LiveStatus.ScriptReady;
            }
        }
    }
}
