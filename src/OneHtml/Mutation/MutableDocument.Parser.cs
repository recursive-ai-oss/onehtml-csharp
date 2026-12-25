using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Encodings;

namespace RecursiveAI.OneHtml.Mutation;

// The operations the incremental parser needs from the working tree, by slot. They follow the DOM Standard's steps for
// the parser (HTML 13.2.6.1 "create an element for a token", "insert a character", "insert a comment"): the nodes are
// made and linked without the pre-insertion validity checks that a script's calls get, because the tree
// construction rules already decide where everything goes, and the same hooks, mutation records and version counters
// run as for any other change.
public sealed partial class MutableDocument
{
    /// <summary>A working document with only a document node, for the incremental parser.</summary>
    internal static MutableDocument CreateForParser(MutableDocumentOptions options, bool scripting)
    {
        var arena = new Arena(8, 8, options.MaxNodes, options.MaxTotalAttributes);
        arena.AddNode(NodeKind.Document, (byte)ElementNamespace.Html, -1);
        var empty = new Document(arena, new NameTable(), SourceText.FromString(string.Empty), QuirksMode.NoQuirks, false, -1, -1, string.Empty, string.Empty, [])
        {
            ScriptingEnabled = scripting,
        };
        return Create(empty, options);
    }

    /// <summary>The document's compatibility mode (what <c>document.compatMode</c> reports): set by the parser from the doctype (or its absence), and by <c>DocumentInput.Open</c> to no-quirks. A document made from a parsed <see cref="Document"/> starts with that document's mode.</summary>
    public QuirksMode Mode => _mode;

    // The parsers that hold handles to nodes of this document, told when one is adopted away. Weak: a dropped parser is not kept alive.
    private List<WeakReference<TreeBuilder>>? _parsers;

    internal void ParserAttach(TreeBuilder parser)
    {
        _parsers ??= [];
        for (int i = _parsers.Count - 1; i >= 0; i--)
        {
            if (!_parsers[i].TryGetTarget(out TreeBuilder? held))
            {
                _parsers.RemoveAt(i);
            }
            else if (ReferenceEquals(held, parser))
            {
                return;
            }
        }

        _parsers.Add(new WeakReference<TreeBuilder>(parser));
    }

    // Called while src still has the originals.
    private void TellParsersOfAdoption(MutableDocument src, List<(int Old, int New)> pairs)
    {
        if (src._parsers is not { } parsers)
        {
            return;
        }

        foreach (WeakReference<TreeBuilder> held in parsers)
        {
            if (held.TryGetTarget(out TreeBuilder? parser) && parser.NodesAdopted(src, this, pairs))
            {
                ParserAttach(parser);
            }
        }
    }

    internal NameTable ParserNames => _names;

    internal NodeKind ParserKind(int s) => (NodeKind)_kind[s];

    internal byte ParserNs(int s) => _ns[s];

    internal int ParserName(int s) => _name[s];

    internal int ParserParent(int s) => _parent[s];

    internal int ParserFirst(int s) => _first[s];

    internal int ParserLast(int s) => _last[s];

    internal int ParserNext(int s) => _next[s];

    internal int ParserPrev(int s) => _prev[s];

    internal int ParserAux(int s) => _aux[s];

    internal bool ParserIsIntegration(int s) => (_flags[s] & FIntegration) != 0;

    internal bool ParserAlive(ulong key) => Alive(key);

    internal int ParserDataLength(int s) => _dataLen[s];

    internal bool ParserHasElementChild(int s)
    {
        for (int c = _first[s]; c >= 0; c = _next[c])
        {
            if (_kind[c] == (byte)NodeKind.Element)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the document has custom element definitions, so parser-made elements go through "create an element for a token" of the registry.</summary>
    internal bool ParserCeActive => CeActive;

    /// <summary>True once the document has a custom element registry (a script asked for it): parser-made elements then take their registry from where they go.</summary>
    internal bool ParserHasRegistry => _ceRegistry is not null;

    internal bool ParserDynamicMarkupBlocked => _ceRegistry is { ThrowOnDynamicMarkupInsertionCounter: > 0 };

    internal void ParserPushQueue() => CePush();

    internal void ParserPopQueue() => CePopAndInvoke();

    internal int ParserCreateForToken(string localName, ElementNamespace ns, IReadOnlyList<MutableAttr> attributes, bool integrationPoint, int registryParent)
    {
        int s = (registryParent >= 0
            ? CeCreateForToken(localName, ns, attributes, forFragment: false, Make(registryParent), parentGiven: true)
            : CeCreateForToken(localName, ns, attributes, forFragment: false)).Slot;
        if (integrationPoint)
        {
            _flags[s] |= FIntegration;
        }

        return s;
    }

    internal int ParserAttributeCount(int s) => _attrCount[s];

    internal void ParserSetDoctype(QuirksMode mode, string publicId, string systemId)
    {
        _mode = mode;
        _publicId = publicId;
        _systemId = systemId;
    }

    internal int ParserCreateElement(ElementNamespace ns, int atom, bool integrationPoint)
    {
        int s = CreateElementAtom(ns, atom);
        if (integrationPoint)
        {
            _flags[s] |= FIntegration;
        }

        return s;
    }

    // DOM 4.9 "append an attribute": the element is new, so no observer can see it and nothing is journaled.
    internal void ParserAddAttribute(int e, AttributeNamespace ns, int atom, ReadOnlySpan<char> value)
    {
        AddAttrCore(e, ns, atom, value);
        BumpAttribute(atom);
        if (_hooks is not null)
        {
            FireAttribute(e, _names.NameOf(atom), ns, null, new string(value));
        }
    }

    // The same, for an element that is in the tree: the attribute is added only when it is not there yet.
    internal void ParserAddAttributeIfMissing(int e, int atom, ReadOnlySpan<char> value)
    {
        if (FindAttr(e, AttributeNamespace.None, atom) >= 0)
        {
            return;
        }

        // The ordinary "append an attribute": the element may be observed and indexed by id.
        SetAttrValueCore<NoFormHook>(e, -1, AttributeNamespace.None, atom, new string(value), 0, 0, 0);
    }

    // Parser-inserted script elements only; scripts are few, so a table rather than a column.
    private Dictionary<int, SourcePosition>? _scriptPositions;

    internal void ParserSetScriptPosition(int s, SourcePosition position) => (_scriptPositions ??= [])[s] = position;

    internal SourcePosition? ScriptTextPositionOf(int s) =>
        _scriptPositions is not null && _scriptPositions.TryGetValue(s, out SourcePosition p) ? p : null;

    // Adoption copies the node into another document's store; the position goes with it (cloning and importing do not).
    private void TakeScriptPositions(MutableDocument src, List<(int Old, int New)> pairs)
    {
        if (src._scriptPositions is null)
        {
            return;
        }

        foreach ((int old, int nw) in pairs)
        {
            if (src.ScriptTextPositionOf(old) is { } position)
            {
                ParserSetScriptPosition(nw, position);
            }
        }
    }

    internal void ParserCheckValue(int length) => CheckValue(length);

    internal int ParserCreateData(NodeKind kind, int nameAtom, ReadOnlySpan<char> data)
    {
        CheckValue(data.Length);
        int s = NewSlot(kind, ElementNamespace.Html, nameAtom);
        try
        {
            _dataOff[s] = PoolAdd(data);
        }
        catch
        {
            ReleaseSlotNow(s);
            throw;
        }

        _dataLen[s] = data.Length;
        return s;
    }

    internal int ParserCreateDoctype(int nameAtom) => NewSlot(NodeKind.DocumentType, ElementNamespace.Html, nameAtom);

    // DOM 4.2.3 "insert" for one node, as the parser does it (HTML 13.2.6.1 "insert an element at the adjusted insertion location").
    internal void ParserInsert(int parent, int node, int reference)
    {
        // A script may have put the insertion location inside the node the parser is about to move there. Then it is not possible to insert
        // it (HTML 13.2.6.1), and linking it would make it its own ancestor. Only a node that holds something can hold the location.
        if (node == parent || ((_first[node] >= 0 || _aux[node] >= 0) && ContainsHostIncluding(node, parent)))
        {
            return;
        }

        if (MoOn)
        {
            MoPrecheck();
        }

        int postStart = _post.Count;
        try
        {
            ScBeginDefer();
            _scParserNode = node;
            try
            {
                bool observed = MoOn;
                int previous = observed ? (reference >= 0 ? _prev[reference] : _last[parent]) : -1;
                MoRemoveNode(node, false);
                LinkInserted(parent, node, ref reference);
                if (observed)
                {
                    MoQueueChildList(parent, [node], null, previous, reference);
                }
            }
            finally
            {
                _scParserNode = -1;
                ScEndDefer();
            }

            if (_hooks is not null)
            {
                FireChildrenChanged(parent);
                FirePostConnection(postStart);
            }
        }
        finally
        {
            if (_post.Count > postStart)
            {
                CutBack(_post, postStart);
            }
        }
    }

    // DOM "replace all with null" within the document node, as document.open() does (HTML 8.4.2 step 11): every child leaves through the
    // ordinary removal steps, so hooks, mutation records and (later) live range adjustments run.
    internal void ParserReplaceAllWithNull()
    {
        if (MoOn || _hooks is not null)
        {
            MoPrecheck();
            ReplaceAllObserved(0, ReadOnlySpan<int>.Empty);
        }
        else
        {
            RemoveAllChildren(0);
        }

        _dirty = true;
    }

    internal void ParserRemove(int node)
    {
        int p = _parent[node];
        if (p >= 0)
        {
            RemoveNode(p, node);
        }
    }

    // DOM 4.10 "replace data" with offset = length and count = 0: how flushed parser text joins an existing text node. Live
    // ranges need no adjustment, since no offset lies past the old end.
    internal void ParserAppendText(int slot, ReadOnlySpan<char> data)
    {
        int oldLen = _dataLen[slot];
        CheckValue(checked(oldLen + data.Length));
        if (MoOn)
        {
            MoPrecheck();
            MoQueueCharacterData(slot);
        }

        TouchText(slot);
        PoolAppend(slot, data);
        _dirty = true;
        _treeVersion++;
        DataReplaced(slot);
    }

    // HTML 13.2.6.4.4, the template start tag with a shadowrootmode attribute: the steps that attach a shadow root fail, and the template is an
    // ordinary one, when the host already has a shadow root (made by a script that ran earlier in the parse) or attaching would throw. The
    // parser asks first, so that no exception from here ever leaves the parse unfinished. Each condition mirrors a throw in AttachShadowRoot.
    internal bool ParserShadowBlocked(int host)
    {
        if (_kind[host] != (byte)NodeKind.Element || _ns[host] != (byte)ElementNamespace.Html || RootOfHost(host) >= 0 || CeShadowDisabled(host))
        {
            return true;
        }

        string name = _names.NameOf(_name[host]);
        return !IsValidShadowHostName(name)
            || (IsValidCustomName(name) && CustomElementDisablesShadow is { } disables && disables(name))
            || ShadowIncludingDepth(host) + 1 > _opt.MaxDepth;
    }

    // DOM 4.2.14 "attach a shadow root", for a declarative shadow root (HTML 13.2.6.4.4): the same steps as attachShadow, with the declarative flag.
    internal int ParserAttachShadow(int host, int bits, string? referenceTarget, string? adoptedSpecs)
    {
        var init = new ShadowRootInit((bits & ShadowBits.Closed) != 0 ? ShadowRootMode.Closed : ShadowRootMode.Open)
        {
            DelegatesFocus = (bits & ShadowBits.DelegatesFocus) != 0,
            Clonable = (bits & ShadowBits.Clonable) != 0,
            Serializable = (bits & ShadowBits.Serializable) != 0,
            SlotAssignment = (bits & ShadowBits.Manual) != 0 ? SlotAssignmentMode.Manual : SlotAssignmentMode.Named,
        };
        int root = AttachShadowRoot(host, init, declarative: true).Slot;
        // HTML 13.2.6.4.4: the root is available to the host's element internals, and shadowrootcustomelementregistry gives it a null registry that stays null.
        _dataOff[root] |= ShadowBits.AvailableToInternals | (bits & ShadowBits.NullRegistry);
        if (_ceRegistry is not null)
        {
            if ((bits & ShadowBits.NullRegistry) != 0)
            {
                CeSetSel(root, RegSel.Null);
                CeEnsure(root).KeepNull = true;
            }
            else if (CeInTemplateContent(host))
            {
                CeSetSel(root, RegSel.Null);
            }
        }

        SetRefTarget(root, referenceTarget);
        SetAdoptedSpecs(root, adoptedSpecs);
        return root;
    }
}
