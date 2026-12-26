using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

public sealed partial class MutableDocument
{
    private const int CeMarker = int.MinValue;

    private enum CeKind : byte
    {
        Upgrade,
        Connected,
        Disconnected,
        Adopted,
        AttributeChanged,
        FormAssociated,
        FormReset,
        FormDisabled,
        FormStateRestore,
        ConnectedMove,
    }

    private sealed class CeReaction(CeKind kind, CustomElementDefinition def)
    {
        public CeKind Kind { get; } = kind;
        public CustomElementDefinition Def { get; } = def;
        public string? A;
        public string? B;
        public string? C;
        public string? NsUri;
        public object? Obj;
        public MutableDocument? Doc1;
        public MutableDocument? Doc2;
        public MutableNode Node;
    }

    private sealed class CeData
    {
        public CustomElementState State;
        public CustomElementDefinition? Def;
        public string? IsValue;
        public Queue<CeReaction>? Queue;
        public ElementInternals? Internals;
        public bool AttachedInternals;
        public int FormOwner = -1;
        public bool Disabled;

        // The element's (or shadow root's) custom element registry: the document's global one unless set otherwise (DOM 4.9 "custom element registry").
        public RegMode Mode;
        public CustomElementRegistry? Scoped;
        public bool KeepNull;

        // A detached node whose node document is the template contents owner document (a clone or a fragment of template content).
        public bool TemplateDocument;
    }

    // What an element's or shadow root's custom element registry is: the document's global registry (the default, stored as nothing), null, or a scoped one.
    private enum RegMode : byte
    {
        Global = 0,
        Null = 1,
        Scoped = 2,
    }

    private readonly record struct RegSel(RegMode Mode, CustomElementRegistry? Scoped)
    {
        public static RegSel Global => new(RegMode.Global, null);

        public static RegSel Null => new(RegMode.Null, null);

        public static RegSel Of(CustomElementRegistry? r) => r is null ? Null : r.IsScoped ? new(RegMode.Scoped, r) : Global;
    }

    private CustomElementRegistry? _ceRegistry;

    // The document's own custom element registry (DOM 4.5 "custom element registry" of a document): null for a document made by createDocument,
    // createHTMLDocument, DOMParser or new Document(); the global registry for a document that is a window's (a parsed or navigated one, the default);
    // a scoped registry once it was initialized with one. The elements and shadow roots with no entry of their own have this registry.
    private RegMode _ceDocMode;
    private CustomElementRegistry? _ceDocScoped;

    private RegSel DocSel => new(_ceDocMode, _ceDocScoped);

    // The "effective global custom element registry" of a registry (DOM 4.5): itself when global, else null.
    private static RegSel EffectiveGlobal(RegSel sel) => sel.Mode == RegMode.Global ? RegSel.Global : RegSel.Null;

    private bool IsDocDefault(RegSel sel) => sel.Mode == _ceDocMode && ReferenceEquals(sel.Scoped, _ceDocScoped);

    // Makes a document a null-registry one (the documents DOM creates without a browsing context). Only before anything refers to its registry.
    private void CeUseNullDocumentRegistry() => _ceDocMode = RegMode.Null;
    private int _ceDefCount;
    private List<CustomElementRegistry>? _ceScopedRegistries;
    private Dictionary<object, CustomElementRegistry>? _ceActiveConstructors;
    private Dictionary<int, CeData>? _ceData;
    private List<List<MutableNode>>? _ceStack;
    private List<MutableNode>? _ceBackup;
    private Stack<List<MutableNode>>? _cePool;
    private bool _ceBackupFlag;
    private IDisposable? _ceHookToken;
    private HashSet<int>? _ceFaces;
    private bool _ceInsertConnected;
    private bool _ceRemoveConnected;
    private bool _ceFormsDirty;
    private int _ceDepth;
    private HashSet<int>? _ceTxnChanged;
    private List<int>? _ceTxnOrder;

    /// <summary>
    /// The custom element registry of this document (HTML 4.13.4), created on first use. A document that never reads this property and never
    /// creates an element with an <c>is</c> value pays nothing for custom elements.
    /// </summary>
    public CustomElementRegistry CustomElements
    {
        get
        {
            if (_ceRegistry is null)
            {
                _ceRegistry = new CustomElementRegistry(this, false);
                CeScanParsed();
            }

            return _ceRegistry;
        }
    }

    private bool CeActive => _ceDefCount > 0;

    internal void CeDefinitionAdded() => _ceDefCount++;

    internal int CeStackDepth => _ceStack?.Count ?? 0;

    internal bool CeBackupPending => _ceBackup is { Count: > 0 };

    // ---- registry data ----

    // What the parser decided before the registry existed: the "is value" of an element comes from its is attribute, an element with a
    // customelementregistry attribute and everything below it has a null registry, so has everything in a shadow root made from a template with
    // shadowrootcustomelementregistry, and so has everything in template content (HTML 4.13.6, 13.2.6.4.4; DOM 4.2.1, the inert document).
    private void CeScanParsed()
    {
        var stack = new Stack<(int Slot, RegSel Sel, bool Tpl)>();
        stack.Push((0, DocSel, false));
        while (stack.Count > 0)
        {
            (int s, RegSel sel, bool tpl) = stack.Pop();
            if (_kind[s] == (byte)NodeKind.Element)
            {
                RegSel mine = sel;
                bool marker = _ns[s] == (byte)ElementNamespace.Html && _attrCount[s] > 0 && AttrValueOf(s, "customelementregistry") is not null;
                if (marker)
                {
                    mine = RegSel.Null;
                }

                if (_ns[s] == (byte)ElementNamespace.Html && _attrCount[s] > 0)
                {
                    string? v = AttrValueOf(s, "is");
                    if (v is not null)
                    {
                        CeData d = CeEnsure(s);
                        d.IsValue = v;
                        d.State = CustomElementState.Undefined;
                    }
                }

                if (!IsDocDefault(mine))
                {
                    CeSetSel(s, mine);
                }

                if (marker)
                {
                    CeEnsure(s).KeepNull = true;
                }

                sel = mine;
                int root = RootOfHost(s);
                if (root >= 0)
                {
                    RegSel rootSel = (_dataOff[root] & ShadowBits.NullRegistry) != 0 || tpl ? RegSel.Null : DocSel;
                    if (!IsDocDefault(rootSel))
                    {
                        CeSetSel(root, rootSel);
                        CeEnsure(root).KeepNull = (_dataOff[root] & ShadowBits.NullRegistry) != 0;
                    }

                    stack.Push((root, rootSel, tpl));
                }

                if (_name[s] == N.Template && _ns[s] == (byte)ElementNamespace.Html && AuxOf(s) >= 0)
                {
                    stack.Push((AuxOf(s), RegSel.Null, true));
                }
            }

            for (int c = _last[s]; c >= 0; c = _prev[c])
            {
                stack.Push((c, sel, tpl));
            }
        }
    }

    private string? AttrValueOf(int s, string name)
    {
        int atom = _names.Find(name.AsSpan());
        if (atom < 0)
        {
            return null;
        }

        for (int k = 0; k < _attrCount[s]; k++)
        {
            AttrRec r = AttrRecAt(_attrStart[s] + k);
            if (r.Name == atom && r.Ns == AttributeNamespace.None)
            {
                return new string(_pool, r.Off, r.Len);
            }
        }

        return null;
    }

    private CustomElementState CeDefaultState(int s) =>
        _kind[s] == (byte)NodeKind.Element && _ns[s] == (byte)ElementNamespace.Html && TreeBuilder.IsValidCustomElementName(_names.NameOf(_name[s]))
            ? CustomElementState.Undefined
            : CustomElementState.Uncustomized;

    private CeData? CeGet(int s) => _ceData is not null && _ceData.TryGetValue(s, out CeData? d) ? d : null;

    private CeData CeEnsure(int s)
    {
        _ceData ??= [];
        if (!_ceData.TryGetValue(s, out CeData? d))
        {
            // An entry made for a node that had none keeps the registry the node had by default: the document's.
            d = new CeData { State = CeDefaultState(s), Mode = _ceDocMode, Scoped = _ceDocScoped };
            _ceData[s] = d;
        }

        return d;
    }

    private CustomElementState CeState(int s)
    {
        CeData? d = CeGet(s);
        return d is not null ? d.State : CeDefaultState(s);
    }

    private void CeForget(int s)
    {
        if (_ceData is null)
        {
            return;
        }

        _ceData.Remove(s);
        _ceFaces?.Remove(s);
    }

    private int CeCheckElement(MutableNode n)
    {
        int s = Check(n);
        return s;
    }

    internal CustomElementState CeStateOf(MutableNode element) => CeState(CeCheckElement(element));

    internal CustomElementDefinition? CeDefinitionOf(MutableNode element) => CeGet(CeCheckElement(element))?.Def;

    internal string? CeIsValueOf(MutableNode element) => CeGet(CeCheckElement(element))?.IsValue;

    internal bool CeIsDefined(MutableNode element)
    {
        int s = CeCheckElement(element);
        if (_kind[s] != (byte)NodeKind.Element)
        {
            return false;
        }

        if (_ns[s] != (byte)ElementNamespace.Html)
        {
            return true;
        }

        return CeState(s) is CustomElementState.Uncustomized or CustomElementState.Custom;
    }

    // ---- definition lookup and creation ----

    // HTML 4.13.3 "look up a custom element definition".
    // A scoped registry that came along with an element adopted from another document is not consulted: its definitions construct elements of its own
    // document, and this library keeps one set of reaction queues per document.
    private CustomElementDefinition? CeLookup(CustomElementRegistry? reg, ElementNamespace ns, string localName, string? isValue)
    {
        if (reg is not { Count: > 0 } || ns != ElementNamespace.Html || !ReferenceEquals(reg.Document, this))
        {
            return null;
        }

        if (reg.TryLookup(localName, out CustomElementDefinition? d) && d!.Extends is null && d.LocalName == localName)
        {
            return d;
        }

        if (isValue is not null && reg.TryLookup(isValue, out d) && d!.LocalName == localName && d.Extends is not null)
        {
            return d;
        }

        return null;
    }

    /// <summary>
    /// DOM <c>createElement(localName, { is })</c> (DOM 4.5 "create an element" with the synchronous custom elements flag set): looks up a custom element
    /// definition for the name and <paramref name="isValue"/> in this document's registry, and constructs an autonomous custom element
    /// synchronously. With no definition the element is made as <see cref="CreateElement(string, ElementNamespace)"/> makes it, in state
    /// <see cref="CustomElementState.Undefined"/> when it has a valid custom element name or an <paramref name="isValue"/>.
    /// </summary>
    /// <param name="localName">The element name.</param>
    /// <param name="ns">The namespace.</param>
    /// <param name="isValue">The <c>is</c> value, or null. It is not copied to an attribute.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacter"/> for a malformed name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElement(string localName, ElementNamespace ns, string? isValue) => CreateElementCore(localName, ns, isValue, DocSel);

    /// <summary>
    /// <see cref="CreateElement(string, ElementNamespace, string?)"/> with the <c>customElementRegistry</c> option of <c>createElement()</c>
    /// (DOM 4.5 "flatten element creation options"): the new element belongs to <paramref name="registry"/>, and its definition is looked up there.
    /// A null <paramref name="registry"/> gives the element a null registry, so it is never upgraded until <see cref="CustomElementRegistry.Initialize"/>.
    /// </summary>
    /// <param name="localName">The element name.</param>
    /// <param name="ns">The namespace.</param>
    /// <param name="isValue">The <c>is</c> value, or null. It must be null when a registry is given.</param>
    /// <param name="registry">The registry, a registry of this document (the global one or a scoped one), or null for a null registry.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when <paramref name="isValue"/> is not null, or the registry belongs to another document; <see cref="DomExceptionKind.InvalidCharacter"/> for a malformed name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElement(string localName, ElementNamespace ns, string? isValue, CustomElementRegistry? registry)
    {
        if (isValue is not null)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "The is option and the customElementRegistry option cannot be used together.");
        }

        CeCheckRegistryArgument(registry);

        return CreateElementCore(localName, ns, null, RegSel.Of(registry));
    }

    // The check of DOM 4.5 "flatten element creation options" and importNode: a registry argument belongs to this document, and a global registry is
    // allowed only when it is this document's own (a document without a browsing context has none).
    private void CeCheckRegistryArgument(CustomElementRegistry? registry)
    {
        if (registry is null)
        {
            return;
        }

        if (!ReferenceEquals(registry.Document, this))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "The registry belongs to another document.");
        }

        if (!registry.IsScoped && _ceDocMode != RegMode.Global)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "This document's custom element registry is not the global registry.");
        }
    }

    private MutableNode CreateElementCore(string localName, ElementNamespace ns, string? isValue, RegSel sel)
    {
        ArgumentNullException.ThrowIfNull(localName);
        CheckElementName(localName);
        bool own = CeBegin(false);
        try
        {
            return Make(CeCreate(ns == ElementNamespace.Html && !_xml ? AsciiLower(localName) : localName, ns, isValue, true, sel));
        }
        finally
        {
            CeEnd(own);
        }
    }

    private int CeNewElement(string localName, ElementNamespace ns) => CreateElementAtom(ns, InternName(localName));

    private CustomElementRegistry? CeRegistryOfSel(RegSel sel) => sel.Mode switch
    {
        RegMode.Global => _ceRegistry,
        RegMode.Null => null,
        _ => sel.Scoped,
    };

    // The registry of an element or shadow root (DOM 4.9): the document's global registry unless set otherwise.
    internal CustomElementRegistry? CeRegOf(int s)
    {
        return CeRegistryOfSel(CeSelOf(s));
    }

    private RegSel CeSelOf(int s)
    {
        CeData? d = CeGet(s);
        return d is null ? DocSel : new RegSel(d.Mode, d.Scoped);
    }

    // DOM 4.5 "clone a single node": the copy's registry is the original's; an original with a null registry that does not keep it null takes the fallback.
    private void CeCloneRegistry(int src, int copy, RegSel fallback)
    {
        if (_kind[src] != (byte)NodeKind.Element)
        {
            return;
        }

        CeData? d = CeGet(src);
        if (d is null)
        {
            return;
        }

        RegSel sel = new(d.Mode, d.Scoped);
        if (sel.Mode == RegMode.Null && !d.KeepNull)
        {
            sel = fallback;
        }

        CeSetSel(copy, sel);
        if (d.KeepNull)
        {
            CeEnsure(copy).KeepNull = true;
        }
    }

    private void CeCloneRootRegistry(int src, int copy)
    {
        CeData? d = CeGet(src);
        if (d is null)
        {
            return;
        }

        CeSetSel(copy, new RegSel(d.Mode, d.Scoped));
        if (d.KeepNull)
        {
            CeEnsure(copy).KeepNull = true;
        }
    }

    // The XML parser's "create an element for the token" (HTML 14.2, 13.2.6.1): an HTML element with a customelementregistry attribute gets a null
    // registry and keeps it, and so does everything inside such an element. The parser has no registry to look up, so only this is recorded.
    internal void CeXmlElementCreated(MutableNode element, MutableNode parent)
    {
        int s = element.Slot;
        bool marker = _ns[s] == (byte)ElementNamespace.Html && _attrCount[s] > 0 && AttrValueOf(s, "customelementregistry") is not null;
        bool inherited = !marker && !parent.IsNull && parent.Kind == NodeKind.Element && CeGet(parent.Slot) is { Mode: RegMode.Null };
        if (marker || inherited)
        {
            CeSetSel(s, RegSel.Null);
            if (marker)
            {
                CeEnsure(s).KeepNull = true;
            }
        }
    }

    private void CeSetSel(int s, RegSel sel)
    {
        if (IsDocDefault(sel) && CeGet(s) is null)
        {
            return;
        }

        CeData d = CeEnsure(s);
        d.Mode = sel.Mode;
        d.Scoped = sel.Scoped;
    }

    // DOM 4.5 "create an element", HTML 4.13.3 steps for custom elements. The name is already checked and case-folded.
    private int CeCreate(string localName, ElementNamespace ns, string? isValue, bool sync, RegSel sel)
    {
        CustomElementRegistry? registry = CeRegistryOfSel(sel);
        CustomElementDefinition? def = CeLookup(registry, ns, localName, isValue);
        if (def is null)
        {
            int s = CeNewElement(localName, ns);
            if (isValue is not null && ns == ElementNamespace.Html)
            {
                CeData d = CeEnsure(s);
                d.IsValue = isValue;
                d.State = CustomElementState.Undefined;
            }

            CeSetSel(s, sel);
            return s;
        }

        if (def.Extends is not null)
        {
            int s = CeNewElement(localName, ns);
            CeData d = CeEnsure(s);
            d.IsValue = isValue;
            d.State = CustomElementState.Undefined;
            CeSetSel(s, sel);
            CeEnqueueUpgrade(s, def);
            return s;
        }

        if (!sync)
        {
            int s = CeNewElement(localName, ns);
            CeEnsure(s).State = CustomElementState.Undefined;
            CeSetSel(s, sel);
            CeEnqueueUpgrade(s, def);
            return s;
        }

        CeEnterDepth();
        object identity = def.CapturedIdentity;
        _ceActiveConstructors ??= new(ReferenceEqualityComparer.Instance);
        _ceActiveConstructors.TryGetValue(identity, out CustomElementRegistry? previous);
        _ceActiveConstructors[identity] = registry!;
        try
        {
            MutableNode result = def.Construct(this);
            if (result.IsNull)
            {
                throw new DomException(DomExceptionKind.TypeError, "The constructor returned no element.");
            }

            if (!ReferenceEquals(result.Document, this))
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The constructor returned a node of another document.");
            }

            int r = Check(result);
            if (_kind[r] != (byte)NodeKind.Element || _ns[r] != (byte)ElementNamespace.Html)
            {
                throw new DomException(DomExceptionKind.TypeError, "The constructor did not return an HTML element.");
            }

            if (_attrCount[r] != 0)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The constructed element has attributes.");
            }

            if (_first[r] >= 0)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The constructed element has children.");
            }

            if (_parent[r] >= 0)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The constructed element has a parent.");
            }

            if (_names.NameOf(_name[r]) != localName)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The constructed element has another local name.");
            }

            CeGet(r)?.IsValue = null;
            CeSetSel(r, sel);
            return r;
        }
        catch (Exception e) when (e is not (DomException { Kind: DomExceptionKind.LimitExceeded } or OutOfMemoryException))
        {
            int s = CeNewElement(localName, ns);
            CeEnsure(s).State = CustomElementState.Failed;
            CeSetSel(s, sel);
            if (_ceRegistry?.ExceptionReporter is { } report)
            {
                report(e);
                return s;
            }

            throw;
        }
        finally
        {
            _ceDepth--;
            if (previous is null)
            {
                _ceActiveConstructors.Remove(identity);
            }
            else
            {
                _ceActiveConstructors[identity] = previous;
            }
        }
    }

    // Each level of nesting is a stack frame of the host's callback and of this library, and the limit allows more of them than
    // a small thread stack holds. Running out ends as the same limit, before it ends the process.
    private static bool CeStackShort(int depth) => depth >= 16 && !RuntimeHelpers.TryEnsureSufficientExecutionStack();

    private void CeEnterDepth()
    {
        if (_ceDepth >= _opt.MaxCustomElementNesting || CeStackShort(_ceDepth))
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxCustomElementNesting (" + _opt.MaxCustomElementNesting + ") would be exceeded.");
        }

        _ceDepth++;
    }

    // HTML 13.2.6.1 "create an element for a token".
    internal MutableNode CeCreateForToken(string localName, ElementNamespace ns, IReadOnlyList<MutableAttr> attributes, bool forFragment, MutableNode registryParent = default, bool parentGiven = false)
    {
        CheckElementName(localName);
        // The registry the parser gives the element: that of the node it is created for (HTML 13.2.6.1 step "looking up a custom element registry
        // given targetParent"), the document's when there is none; null, and kept null, for an HTML element with a customelementregistry attribute.
        RegSel sel = DocSel;
        if (parentGiven)
        {
            int p = Check(registryParent);
            sel = _kind[p] switch
            {
                (byte)NodeKind.Element or (byte)NodeKind.ShadowRoot => CeContextSel(p),
                (byte)NodeKind.Document => DocSel,
                _ => RegSel.Null,
            };
        }

        bool keepNull = false;
        if (ns == ElementNamespace.Html)
        {
            foreach (MutableAttr a in attributes)
            {
                if (a.Namespace == AttributeNamespace.None && a.LocalName == "customelementregistry")
                {
                    sel = RegSel.Null;
                    keepNull = true;
                    break;
                }
            }
        }

        string name = ns == ElementNamespace.Html && !_xml ? AsciiLower(localName) : localName;
        string? isValue = null;
        foreach (MutableAttr a in attributes)
        {
            if (a.Namespace == AttributeNamespace.None && a.LocalName == "is")
            {
                isValue = a.Value;
                break;
            }
        }

        CustomElementRegistry? reg = _ceRegistry;
        CustomElementDefinition? def = CeLookup(CeRegistryOfSel(sel), ns, name, isValue);
        bool willExecute = def is not null && !forFragment;
        if (willExecute)
        {
            reg!.ThrowOnDynamicMarkupInsertionCounter++;
            reg.PerformMicrotaskCheckpoint?.Invoke();
            CePush();
        }

        MutableNode result;
        try
        {
            int s = CeCreate(name, ns, isValue, willExecute, sel);
            if (keepNull)
            {
                CeEnsure(s).KeepNull = true;
            }

            result = Make(s);
            foreach (MutableAttr a in attributes)
            {
                SetParserAttrValue(result.Slot, a.Namespace, a.LocalName, a.Value);
            }
        }
        catch
        {
            if (willExecute)
            {
                reg!.ThrowOnDynamicMarkupInsertionCounter--;
                CePopAndInvokeQuiet();
            }

            throw;
        }

        if (willExecute)
        {
            try
            {
                CePopAndInvoke();
            }
            finally
            {
                reg!.ThrowOnDynamicMarkupInsertionCounter--;
            }
        }

        return result;
    }

    // Used after a failure: the reactions still run (the stack must balance) but an exception from them is dropped in favour of the first.
    private void CePopAndInvokeQuiet()
    {
        try
        {
            CePopAndInvoke();
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The caller is already propagating another failure.
        }
    }

    // An element made from markup (fragment parsing, import): DOM "create an element" with the synchronous flag unset.
    private void CeFinishCreatedFromMarkup(int s, string? isValue, RegSel sel)
    {
        if (_ceRegistry is null && IsDocDefault(sel))
        {
            return;
        }

        CeSetSel(s, sel);
        if (_ceRegistry is null)
        {
            return;
        }

        if (isValue is not null)
        {
            CeData d = CeEnsure(s);
            d.IsValue = isValue;
            d.State = CustomElementState.Undefined;
        }

        CustomElementDefinition? def = CeLookup(CeRegistryOfSel(sel), (ElementNamespace)_ns[s], _names.NameOf(_name[s]), isValue);
        if (def is not null)
        {
            CeEnsure(s).State = CustomElementState.Undefined;
            CeEnqueueUpgrade(s, def);
        }
    }

    // The node document of the node's tree is the template contents owner document: the tree is template content, or a detached piece of it.
    private bool CeInTemplateContent(int s)
    {
        int root = CeTreeRoot(s);
        return (_kind[root] == (byte)NodeKind.DocumentFragment && _owner[root] >= 0) || (_ceData is not null && CeGet(root) is { TemplateDocument: true });
    }

    // ---- HTML element constructor (HTML 3.2.8.1) ----

    internal MutableNode CeConstructHtmlElement(CustomElementDefinition definition)
    {
        if (definition.Registry is null || !ReferenceEquals(definition.Registry.Document, this))
        {
            throw new DomException(DomExceptionKind.TypeError, "Illegal constructor: the definition is not defined in this registry.");
        }

        List<int> stack = definition.ConstructionStack;
        if (stack.Count == 0)
        {
            int s = CeNewElement(definition.LocalName, ElementNamespace.Html);
            CeData d = CeEnsure(s);
            d.State = CustomElementState.Custom;
            d.Def = definition;

            // A customized built-in made by its own constructor keeps the definition name as its is value, so cloning it (DOM "clone a node"
            // replays the is value) finds the definition again and the copy is the same customized element.
            if (definition.Extends is not null)
            {
                d.IsValue = definition.Name;
            }

            // The registry of the new element is the one the constructor is being run for (HTML 3.2.8.1), else the definition's own.
            CustomElementRegistry? active = null;
            _ceActiveConstructors?.TryGetValue(definition.CapturedIdentity, out active);
            CeSetSel(s, RegSel.Of(active ?? definition.Registry));
            if (definition.CapturedFormAssociated)
            {
                (_ceFaces ??= []).Add(s);
                CeStartValid(s);
            }

            return Make(s);
        }

        int last = stack[^1];
        if (last == CeMarker)
        {
            throw new DomException(DomExceptionKind.TypeError, "The element was already constructed.");
        }

        stack[^1] = CeMarker;
        return Make(last);
    }

    // HTML 3.2.8.1 "HTML element constructors" steps 1-3, for the host: which definition a constructor stands for. A constructor being run for a
    // registry (an upgrade or a createElement) resolves there; any other call, such as `new C()` from author code, resolves in the global registry.
    internal CustomElementDefinition? CeResolveConstructor(object identity)
    {
        if (_ceActiveConstructors is not null && _ceActiveConstructors.TryGetValue(identity, out CustomElementRegistry? active) && active.GetByIdentity(identity) is { } found)
        {
            return found;
        }

        return _ceRegistry?.GetByIdentity(identity);
    }

    internal CustomElementRegistry CeCreateScoped()
    {
        _ = CustomElements;
        var r = new CustomElementRegistry(this, true);
        (_ceScopedRegistries ??= []).Add(r);
        return r;
    }

    // HTML 4.13.4 initialize(root).
    internal void CeInitialize(CustomElementRegistry reg, MutableNode rootNode)
    {
        if (!rootNode.IsNull && !ReferenceEquals(rootNode.Document, this))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "A registry initializes nodes of its own document only.");
        }

        int root = Check(rootNode);
        _ = CustomElements;
        bool own = CeBegin(true);
        try
        {
            // HTML 4.13.4 initialize(root): a global registry initializes only trees of the document whose registry it is; a document made without a
            // browsing context has a null registry, so no global registry initializes anything in it.
            if (!reg.IsScoped && (_kind[root] == (byte)NodeKind.Document || _ceDocMode != RegMode.Global || CeInTemplateContent(root)))
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "A global registry cannot initialize a document or a subtree of a document that has another registry.");
            }

            if (_kind[root] == (byte)NodeKind.Document && _ceDocMode == RegMode.Null)
            {
                CeMaterializeNullRegistries();
                _ceDocMode = RegMode.Scoped;
                _ceDocScoped = reg;
            }
            else if (_kind[root] == (byte)NodeKind.ShadowRoot && CeSelOf(root).Mode == RegMode.Null)
            {
                CeSetSel(root, RegSel.Of(reg));
                CeEnsure(root).KeepNull = false;
            }

            // The inclusive descendants of the root in tree order: shadow trees are separate trees and are not entered.
            var stack = new Stack<int>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                int s = stack.Pop();
                for (int c = _last[s]; c >= 0; c = _prev[c])
                {
                    stack.Push(c);
                }

                if (_kind[s] != (byte)NodeKind.Element)
                {
                    continue;
                }

                if (CeSelOf(s).Mode == RegMode.Null)
                {
                    CeSetSel(s, RegSel.Of(reg));
                    CeEnsure(s).KeepNull = false;
                }

                if (ReferenceEquals(CeRegOf(s), reg))
                {
                    CeTryUpgrade(s);
                }
            }
        }
        finally
        {
            CeEnd(own);
        }
    }

    // Gives every element and shadow root that has the document's null registry an entry of its own, so that the document can take another registry
    // without them (detached ones included) following it. The document-level state changes right after.
    private void CeMaterializeNullRegistries()
    {
        for (int s = 0; s < _count; s++)
        {
            if ((_flags[s] & FLive) != 0 && _kind[s] is (byte)NodeKind.Element or (byte)NodeKind.ShadowRoot && CeGet(s) is null)
            {
                CeEnsure(s).Mode = RegMode.Null;
            }
        }
    }

    // ---- adoption between the document and its template contents ----

    // Whether the node's node document is the template contents owner document: it is in template content, or it is the root of a detached copy of such content.
    private bool CeNodeIsInTemplateDocument(int s) => CeInTemplateContent(s);

    // The content of a template belongs to another document, the template contents owner document, whose custom element registry is null. A node that
    // moves between the two is adopted (DOM 4.5 "adopt"): a null registry that is not kept null, or a global one, is replaced by the effective global
    // registry of the new document's, or of the parent's, registry.
    // Whether a node taken out of a template's content is remembered as the template document's until it is inserted elsewhere:
    // custom elements and the adopting steps need to know.
    private bool TracksTemplateDocument => _ceData is not null || _ceRegistry is not null || Wanted(MutationSteps.Adopting);

    private void CeAdoptOnInsert(int parent, int node)
    {
        // Only a node that leaves template content is adopted into a document with a registry. One that goes into template content keeps what it has:
        // the web-platform-tests (scoped-registry-append.html, "Global registry element should gain effective global registry of scoped registry")
        // expect an element that was global to be global again after the content is adopted into a document.
        if (CeInTemplateContent(parent) || !CeInTemplateContent(node))
        {
            return;
        }

        CeAdoptRegistries(node);
    }

    // DOM 4.5 "adopt", for custom element registries: of a node that comes into this document and its shadow-including descendants, a null registry
    // that is not kept null, or a global one, becomes the effective global registry of the new document or parent.
    private void CeAdoptRegistries(int node)
    {
        foreach (int x in Subtree(node))
        {
            if (_kind[x] != (byte)NodeKind.Element && _kind[x] != (byte)NodeKind.ShadowRoot)
            {
                continue;
            }

            CeData? d = CeGet(x);
            RegMode mode = CeSelOf(x).Mode;
            bool keep = d?.KeepNull ?? false;
            if (!((mode == RegMode.Null && !keep) || mode == RegMode.Global))
            {
                continue;
            }

            RegSel reg;
            if (_kind[x] == (byte)NodeKind.ShadowRoot)
            {
                // DOM 4.5 "adopt": a shadow root takes the new document's effective global registry.
                reg = EffectiveGlobal(DocSel);
            }
            else
            {
                int p = x == node ? -1 : _parent[x];
                if (mode == RegMode.Global || p < 0 || _kind[p] == (byte)NodeKind.DocumentFragment)
                {
                    reg = DocSel;
                }
                else
                {
                    reg = _kind[p] == (byte)NodeKind.Document ? DocSel : CeSelOf(p);
                }

                reg = EffectiveGlobal(reg);
            }

            CeSetSel(x, reg);
        }
    }

    /// <summary>
    /// The registry of a node (DOM 4.9 "look up a custom element registry"): an element's or a shadow root's own, the global registry for the
    /// document, null for anything else. The global registry is <see cref="CustomElements"/>.
    /// </summary>
    /// <param name="node">A node of this document.</param>
    /// <returns>The registry, or null.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public CustomElementRegistry? GetCustomElementRegistry(MutableNode node)
    {
        int s = Check(node);
        switch ((NodeKind)_kind[s])
        {
            case NodeKind.Document:
                return _ceDocMode == RegMode.Global ? CustomElements : CeRegistryOfSel(DocSel);
            case NodeKind.Element or NodeKind.ShadowRoot:
                RegSel sel = CeSelOf(s);
                return sel.Mode == RegMode.Global ? CustomElements : CeRegistryOfSel(sel);
            default:
                return null;
        }
    }

    /// <summary>
    /// A scoped registry (<c>new CustomElementRegistry()</c> of the HTML Standard). It belongs to this document: it can be given to the elements and shadow
    /// roots of this document, and cannot be used with another.
    /// </summary>
    /// <returns>A new registry with <see cref="CustomElementRegistry.IsScoped"/> true and no definitions.</returns>
    public CustomElementRegistry CreateScopedCustomElementRegistry() => CeCreateScoped();

    // ---- define and upgrade ----

    internal void CeDefine(CustomElementRegistry reg, CustomElementDefinition def)
    {
        _ = CustomElements;
        bool own = CeBegin(true);
        try
        {
            if (!TreeBuilder.IsValidCustomElementName(def.Name))
            {
                throw new DomException(DomExceptionKind.SyntaxError, "\"" + def.Name + "\" is not a valid custom element name.");
            }

            if (def.Registry is not null)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The definition is already defined.");
            }

            if (reg.Get(def.Name) is not null)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The name \"" + def.Name + "\" is already defined.");
            }

            if (def.Extends is not null)
            {
                if (reg.IsScoped)
                {
                    throw new DomException(DomExceptionKind.NotSupportedError, "A scoped registry cannot define a customized built-in element.");
                }

                if (TreeBuilder.IsValidCustomElementName(def.Extends) || !CeKnownHtmlElement(def.Extends))
                {
                    throw new DomException(DomExceptionKind.NotSupportedError, "\"" + def.Extends + "\" cannot be extended.");
                }
            }

            if (reg.DefinitionRunning)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "A custom element definition is running.");
            }

            reg.DefinitionRunning = true;
            try
            {
                def.Capture();
            }
            finally
            {
                reg.DefinitionRunning = false;
            }

            if (reg.HasIdentity(def.CapturedIdentity))
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The constructor is already defined.");
            }

            def.Registry = reg;
            reg.Add(def);
            _ceHookToken ??= AddMutationHooks(new CeHooks(this));

            foreach (int s in Subtree(0))
            {
                if (_kind[s] != (byte)NodeKind.Element || _ns[s] != (byte)ElementNamespace.Html || _names.NameOf(_name[s]) != def.LocalName)
                {
                    continue;
                }

                if (def.Extends is not null && CeGet(s)?.IsValue != def.Name)
                {
                    continue;
                }

                // Only elements that belong to this registry (HTML 4.13.4 "upgrade particular elements within a document").
                if (!ReferenceEquals(CeRegOf(s), reg))
                {
                    continue;
                }

                CeEnqueueUpgrade(s, def);
            }

            reg.Defined?.Invoke(def);
        }
        finally
        {
            CeEnd(own);
        }
    }

    internal void CeCheckAttachShadow(MutableNode element)
    {
        int s = Check(element);
        if (CeShadowDisabled(s))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "The custom element definition disables shadow roots.");
        }
    }

    // DOM 4.9 attachShadow: a valid custom element name or an is value, and a definition that disables shadow.
    internal bool CeShadowDisabled(int s)
    {
        if (!CeActive || _kind[s] != (byte)NodeKind.Element || _ns[s] != (byte)ElementNamespace.Html)
        {
            return false;
        }

        string name = _names.NameOf(_name[s]);
        string? isValue = CeGet(s)?.IsValue;
        if (!TreeBuilder.IsValidCustomElementName(name) && isValue is null)
        {
            return false;
        }

        return CeLookup(CeRegOf(s), ElementNamespace.Html, name, isValue) is { CapturedDisableShadow: true };
    }

    internal void CeUpgradeTree(CustomElementRegistry reg, MutableNode root)
    {
        int r = Check(root);
        _ = CustomElements;
        bool own = CeBegin(true);
        try
        {
            foreach (int s in Subtree(r))
            {
                if (_kind[s] == (byte)NodeKind.Element && ReferenceEquals(CeRegOf(s), reg))
                {
                    CeTryUpgrade(s);
                }
            }
        }
        finally
        {
            CeEnd(own);
        }
    }

    private void CeTryUpgrade(int s)
    {
        if (CeState(s) is not (CustomElementState.Undefined or CustomElementState.Uncustomized))
        {
            return;
        }

        CustomElementDefinition? def = CeLookup(CeRegOf(s), (ElementNamespace)_ns[s], _names.NameOf(_name[s]), CeGet(s)?.IsValue);
        if (def is not null)
        {
            CeEnqueueUpgrade(s, def);
        }
    }

    // HTML 4.13.5 "upgrade an element". Throws what the constructor throws, after the element is marked failed.
    private void CeUpgrade(int s, CustomElementDefinition def)
    {
        CeData d = CeEnsure(s);
        if (d.State is not (CustomElementState.Undefined or CustomElementState.Uncustomized))
        {
            return;
        }

        d.Def = def;
        d.State = CustomElementState.Failed;
        MutableNode self = Make(s);
        for (int k = 0; k < _attrCount[s]; k++)
        {
            AttrRec r = AttrRecAt(_attrStart[s] + k);
            CeEnqueueAttributeChanged(s, _names.NameOf(r.Name), null, new string(_pool, r.Off, r.Len), AttrUriOfRow(r, 0));
        }

        if (IsConnectedSlot(s))
        {
            CeEnqueueCallback(s, CeKind.Connected, null);
        }

        try
        {
            CeEnterDepth();
        }
        catch (DomException)
        {
            FireCustomElementState(s, CustomElementState.Failed);
            throw;
        }

        def.ConstructionStack.Add(s);
        object identity = def.CapturedIdentity;
        _ceActiveConstructors ??= new(ReferenceEqualityComparer.Instance);
        _ceActiveConstructors.TryGetValue(identity, out CustomElementRegistry? previous);
        _ceActiveConstructors[identity] = def.Registry!;
        try
        {
            if (def.CapturedDisableShadow && RootOfHost(s) >= 0)
            {
                throw new DomException(DomExceptionKind.NotSupportedError, "The definition disables shadow roots and the element has one.");
            }

            d.State = CustomElementState.Precustomized;
            MutableNode result = def.Construct(this);
            if (!result.Equals(self))
            {
                throw new DomException(DomExceptionKind.TypeError, "The constructor did not return the element being upgraded.");
            }
        }
        catch
        {
            d.State = CustomElementState.Failed;
            d.Def = null;
            d.Queue?.Clear();
            FireCustomElementState(s, CustomElementState.Failed);
            throw;
        }
        finally
        {
            _ceDepth--;
            def.ConstructionStack.RemoveAt(def.ConstructionStack.Count - 1);
            if (previous is null)
            {
                _ceActiveConstructors.Remove(identity);
            }
            else
            {
                _ceActiveConstructors[identity] = previous;
            }
        }

        if (def.CapturedFormAssociated)
        {
            (_ceFaces ??= []).Add(s);
            CeStartValid(s);
            d.FormOwner = CeFormOwnerSlot(s);
            if (d.FormOwner >= 0)
            {
                CeEnqueueCallback(s, CeKind.FormAssociated, null, node: Make(d.FormOwner));
            }

            d.Disabled = CeIsDisabled(s);
            if (d.Disabled)
            {
                CeEnqueueCallback(s, CeKind.FormDisabled, null, flag: true);
            }
        }

        d.State = CustomElementState.Custom;
        CeStateSetChanged(s);
        FireCustomElementState(s, CustomElementState.Custom);
    }

    // ---- reactions ----

    private void CeEnqueueUpgrade(int s, CustomElementDefinition def)
    {
        CeData d = CeEnsure(s);
        (d.Queue ??= new()).Enqueue(new CeReaction(CeKind.Upgrade, def));
        CeEnqueueElement(s);
    }

    private void CeEnqueueAttributeChanged(int s, string name, string? oldValue, string? newValue, string? namespaceUri)
    {
        CeData? d = CeGet(s);
        CustomElementDefinition? def = d?.Def;
        if (def is null || (def.CapturedCallbacks & CustomElementCallbacks.AttributeChanged) == 0 || !def.Observed.Contains(name))
        {
            return;
        }

        var r = new CeReaction(CeKind.AttributeChanged, def) { A = name, B = oldValue, C = newValue, NsUri = namespaceUri };
        (d!.Queue ??= new()).Enqueue(r);
        CeEnqueueElement(s);
    }

    private void CeEnqueueCallback(int s, CeKind kind, object? obj, MutableNode node = default, bool flag = false, string? text = null, MutableDocument? from = null)
    {
        CeData? d = CeGet(s);
        CustomElementDefinition? def = d?.Def;
        if (def is null)
        {
            return;
        }

        CustomElementCallbacks need = kind switch
        {
            CeKind.Connected => CustomElementCallbacks.Connected,
            CeKind.Disconnected => CustomElementCallbacks.Disconnected,
            CeKind.Adopted => CustomElementCallbacks.Adopted,
            CeKind.FormAssociated => CustomElementCallbacks.FormAssociated,
            CeKind.FormReset => CustomElementCallbacks.FormReset,
            CeKind.FormDisabled => CustomElementCallbacks.FormDisabled,
            CeKind.FormStateRestore => CustomElementCallbacks.FormStateRestore,
            CeKind.ConnectedMove => CustomElementCallbacks.ConnectedMove,
            _ => CustomElementCallbacks.None,
        };
        if ((def.CapturedCallbacks & need) == 0)
        {
            return;
        }

        var r = new CeReaction(kind, def) { Obj = flag ? true : obj, Node = node, A = text, Doc1 = from, Doc2 = this };
        (d!.Queue ??= new()).Enqueue(r);
        CeEnqueueElement(s);
    }

    // HTML 4.13.6 "enqueue an element on the appropriate element queue".
    private void CeEnqueueElement(int s)
    {
        MutableNode el = Make(s);
        if (_ceStack is null || _ceStack.Count == 0)
        {
            (_ceBackup ??= []).Add(el);
            if (_ceBackupFlag)
            {
                return;
            }

            _ceBackupFlag = true;
            _ceRegistry?.BackupQueueMicrotaskRequested?.Invoke();
            return;
        }

        _ceStack[^1].Add(el);
    }

    internal void CePush()
    {
        _ceStack ??= [];
        if (_ceStack.Count >= _opt.MaxCustomElementNesting || CeStackShort(_ceStack.Count))
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxCustomElementNesting (" + _opt.MaxCustomElementNesting + ") would be exceeded.");
        }

        _cePool ??= new();
        _ceStack.Add(_cePool.Count > 0 ? _cePool.Pop() : []);
    }

    internal void CePopAndInvoke()
    {
        if (_ceStack is null || _ceStack.Count == 0)
        {
            throw new InvalidOperationException("The custom element reactions stack is empty.");
        }

        List<MutableNode> q = _ceStack[^1];
        _ceStack.RemoveAt(_ceStack.Count - 1);
        try
        {
            CeInvoke(q);
        }
        finally
        {
            q.Clear();
            _cePool!.Push(q);
        }
    }

    internal void CeProcessBackup()
    {
        List<MutableNode>? q = _ceBackup;
        if (q is null)
        {
            _ceBackupFlag = false;
            return;
        }

        try
        {
            CeInvoke(q);
        }
        finally
        {
            q.Clear();
            _ceBackupFlag = false;
        }
    }

    private void CeInvoke(List<MutableNode> queue)
    {
        List<Exception>? errors = null;
        Action<Exception>? report = _ceRegistry?.ExceptionReporter;
        for (int i = 0; i < queue.Count; i++)
        {
            MutableNode el = queue[i];
            if (el.IsStale)
            {
                continue;
            }

            int s = el.Slot;
            CeData? d = CeGet(s);
            if (d?.Queue is not { } q)
            {
                continue;
            }

            while (q.Count > 0)
            {
                CeReaction r = q.Dequeue();
                try
                {
                    CeRun(s, r);
                }
                catch (Exception e) when (e is not OutOfMemoryException)
                {
                    if (report is not null)
                    {
                        report(e);
                    }
                    else
                    {
                        (errors ??= []).Add(e);
                    }
                }

                if (el.IsStale)
                {
                    break;
                }
            }
        }

        if (errors is not null)
        {
            throw errors.Count == 1 ? errors[0] : new AggregateException(errors);
        }
    }

    private void CeRun(int s, CeReaction r)
    {
        MutableNode el = Make(s);
        CustomElementDefinition def = r.Def;
        switch (r.Kind)
        {
            case CeKind.Upgrade:
                CeUpgrade(s, def);
                break;
            case CeKind.Connected:
                def.Connected(el);
                break;
            case CeKind.Disconnected:
                def.Disconnected(el);
                break;
            case CeKind.ConnectedMove:
                def.ConnectedMove(el);
                break;
            case CeKind.Adopted:
                def.Adopted(el, r.Doc1!, r.Doc2!);
                break;
            case CeKind.AttributeChanged:
                def.AttributeChangedNs(el, r.A!, r.B, r.C, r.NsUri);
                break;
            case CeKind.FormAssociated:
                def.FormAssociatedCallback(el, r.Node);
                break;
            case CeKind.FormReset:
                def.FormReset(el);
                break;
            case CeKind.FormDisabled:
                def.FormDisabled(el, r.Obj is true);
                break;
            case CeKind.FormStateRestore:
                def.FormStateRestore(el, r.Obj, r.A!);
                break;
        }
    }

    // A call with no reactions scope pushed opens its own, so a C# caller sees the reactions before the call returns.
    internal bool CeBegin(bool force)
    {
        if (_ceRegistry is not { AutomaticReactionScopes: true } || (!force && !CeActive) || (_ceStack is { Count: > 0 }))
        {
            return false;
        }

        CePush();
        return true;
    }

    internal void CeEnd(bool own)
    {
        if (own)
        {
            CePopAndInvoke();
        }
    }

    // ---- hooks ----

    private sealed class CeHooks(MutableDocument d) : MutationHooks
    {
        public override void InsertionSteps(MutableNode inserted)
        {
            int s = inserted.Slot;
            if (d._kind[s] != (byte)NodeKind.Element)
            {
                return;
            }

            if (d._ceInsertConnected)
            {
                if (d.CeState(s) == CustomElementState.Custom)
                {
                    d.CeEnqueueCallback(s, CeKind.Connected, null);
                }
                else
                {
                    d.CeTryUpgrade(s);
                }
            }

            d.CeNoteForms(s);
        }

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent)
        {
            int s = removed.Slot;
            if (d._kind[s] != (byte)NodeKind.Element)
            {
                return;
            }

            if (d._ceRemoveConnected && d.CeState(s) == CustomElementState.Custom)
            {
                d.CeEnqueueCallback(s, CeKind.Disconnected, null);
            }

            d.CeNoteForms(s);
        }

        // DOM 4.2.3 "move" and HTML 4.13.6: connectedMoveCallback, or else disconnectedCallback then connectedCallback.
        public override void MovingSteps(MutableNode moved, MutableNode oldParent)
        {
            int s = moved.Slot;
            if (d._kind[s] != (byte)NodeKind.Element)
            {
                return;
            }

            if (d.CeState(s) == CustomElementState.Custom && d.IsConnectedSlot(s))
            {
                if ((d.CeGet(s)!.Def!.CapturedCallbacks & CustomElementCallbacks.ConnectedMove) != 0)
                {
                    d.CeEnqueueCallback(s, CeKind.ConnectedMove, null);
                }
                else
                {
                    d.CeEnqueueCallback(s, CeKind.Disconnected, null);
                    d.CeEnqueueCallback(s, CeKind.Connected, null);
                }
            }

            d.CeNoteForms(s);
        }

        public override void ChildrenChangedSteps(MutableNode parent)
        {
            if (d._ceFormsDirty)
            {
                d._ceFormsDirty = false;
                d.CeRefreshFaces();
            }
        }

        public override void CloningSteps(MutableNode copy, MutableNode source, bool subtree)
        {
            int c = copy.Slot;
            // A template's content belongs to an inert document without a registry: nothing in it is upgraded.
            int root = d.CeTreeRoot(c);
            if (d._kind[c] == (byte)NodeKind.Element && d._ns[c] == (byte)ElementNamespace.Html && !(d._kind[root] == (byte)NodeKind.DocumentFragment && d._owner[root] >= 0))
            {
                d.CeFinishCreatedFromMarkup(c, source.Document!.CeGet(source.Slot)?.IsValue, d.CeSelOf(c));
            }
        }

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value)
        {
            if (d._ceFaces is { Count: > 0 } && ns == AttributeNamespace.None && localName is "disabled" or "form" or "readonly" or "id")
            {
                d.CeRefreshFaces();
            }
        }

        // The callback carries the namespace URI, so any setAttributeNS namespace survives (the enum cannot name it).
        public override void AttributeChangeStepsNs(MutableNode element, string localName, string? namespaceUri, string? oldValue, string? value)
        {
            int s = element.Slot;
            CeData? data = d.CeGet(s);
            if (data is { State: CustomElementState.Custom })
            {
                d.CeEnqueueAttributeChanged(s, localName, oldValue, value, namespaceUri);
            }
        }
    }

    private bool CeIsHtml(int s, string name) => _kind[s] == (byte)NodeKind.Element && _ns[s] == (byte)ElementNamespace.Html && _names.NameOf(_name[s]) == name;

    private void CeNoteForms(int s)
    {
        if (_ceFaces is null)
        {
            return;
        }

        if (_ceFaces.Contains(s) || CeIsHtml(s, "form") || CeIsHtml(s, "fieldset") || CeIsHtml(s, "legend") || CeIsHtml(s, "datalist"))
        {
            _ceFormsDirty = true;
        }
    }

    // Called from LinkInserted and FireRemoving to say whether the node being worked on is connected, once per subtree.
    private bool CeEnterInsert(bool connected)
    {
        bool saved = _ceInsertConnected;
        _ceInsertConnected = connected;
        return saved;
    }

    private bool CeEnterRemove(bool connected)
    {
        bool saved = _ceRemoveConnected;
        _ceRemoveConnected = connected;
        return saved;
    }

    // ---- known HTML elements (HTML 4.13.4 define step: the element interface of extends must not be HTMLUnknownElement) ----

    private static readonly HashSet<string> s_knownHtml = new(StringComparer.Ordinal)
    {
        "a", "abbr", "acronym", "address", "area", "article", "aside", "audio", "b", "base", "basefont", "bdi", "bdo", "big", "blockquote", "body",
        "br", "button", "canvas", "caption", "center", "cite", "code", "col", "colgroup", "data", "datalist", "dd", "del", "details", "dfn",
        "dialog", "dir", "div", "dl", "dt", "em", "embed", "fieldset", "figcaption", "figure", "font", "footer", "form", "frame", "frameset",
        "h1", "h2", "h3", "h4", "h5", "h6", "head", "header", "hgroup", "hr", "html", "i", "iframe", "img", "input", "ins", "kbd", "label",
        "legend", "li", "link", "listing", "main", "map", "mark", "marquee", "menu", "meta", "meter", "nav", "nobr", "noembed", "noframes",
        "noscript", "object", "ol", "optgroup", "option", "output", "p", "param", "picture", "plaintext", "pre", "progress", "q", "rb", "rp",
        "rt", "rtc", "ruby", "s", "samp", "script", "search", "section", "select", "selectedcontent", "slot", "small", "source", "span", "strike",
        "strong", "style", "sub", "summary", "sup", "table", "tbody", "td", "template", "textarea", "tfoot", "th", "thead", "time", "title",
        "tr", "track", "tt", "u", "ul", "var", "video", "wbr", "xmp",
    };

    private static bool CeKnownHtmlElement(string name) => s_knownHtml.Contains(name);

    // ---- internals, states, forms ----

    internal ElementInternals CeAttachInternals(MutableNode element)
    {
        int s = Check(element);
        CeData? d = CeGet(s);
        if (d is null || d.IsValue is not null || d.State is not (CustomElementState.Precustomized or CustomElementState.Custom))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "attachInternals needs a custom element that is being or has been constructed.");
        }

        if (d.Def is null || d.Def.CapturedDisableInternals)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "The definition disables internals.");
        }

        if (d.AttachedInternals)
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "Internals were already attached.");
        }

        d.AttachedInternals = true;
        d.Internals = new ElementInternals(this, s, KeyOf(s));
        return d.Internals;
    }

    internal bool CeHasState(MutableNode element, string state)
    {
        int s = Check(element);
        return CeGet(s)?.Internals?.States.Contains(state) == true;
    }

    // HTML 4.13.7 ElementInternals.shadowRoot: the host's root, closed or not, when it is available to element internals.
    internal MutableNode CeInternalsShadowRoot(int s)
    {
        int root = RootOfHost(s);
        return root >= 0 && (_dataOff[root] & ShadowBits.AvailableToInternals) != 0 ? Make(root) : default;
    }

    internal bool CeHasStateSlot(int s, string state) => CeGet(s)?.Internals?.States.Contains(state) == true;

    internal void CeStateSetChanged(int slot)
    {
        CeNoteChanged(slot);
        _dirty = true;
        _treeVersion++;
    }

    // The elements whose custom element state or custom states changed in this transaction, in the order they changed.
    private void CeNoteChanged(int slot)
    {
        _ceTxnChanged ??= [];
        if (_ceTxnChanged.Add(slot))
        {
            (_ceTxnOrder ??= []).Add(slot);
        }
    }

    private List<MutableNode> CeTakeChanged()
    {
        var list = new List<MutableNode>();
        foreach (int s in _ceTxnOrder!)
        {
            if ((_flags[s] & FLive) != 0)
            {
                list.Add(Make(s));
            }
        }

        _ceTxnChanged!.Clear();
        _ceTxnOrder.Clear();
        return list;
    }

    internal bool CeIsFormAssociated(int s) => CeGet(s) is { State: CustomElementState.Custom or CustomElementState.Precustomized, Def.CapturedFormAssociated: true };

    internal MutableNode CeFormOwnerHandle(int s)
    {
        CeData? d = CeGet(s);
        return d is null || d.FormOwner < 0 ? default : Make(d.FormOwner);
    }

    private int CeTreeRoot(int s)
    {
        int x = s;
        for (int steps = 0; steps <= _count; steps++)
        {
            int p = _parent[x];
            if (p < 0)
            {
                if (_kind[x] == (byte)NodeKind.ShadowRoot)
                {
                    return x;
                }

                return x;
            }

            x = p;
        }

        return x;
    }

    // HTML 4.10.18.3 form owner: the form attribute names a form by id in the same tree; otherwise the nearest form ancestor.
    private int CeFormOwnerSlot(int s)
    {
        string? fa = AttrValueOf(s, "form");
        if (fa is not null)
        {
            int root = CeTreeRoot(s);
            foreach (int n in Subtree(root))
            {
                // HTML 4.10.18.3: the first element with the id decides, and it owns the control only when it is a form.
                if (n != root && AttrValueOf(n, "id") == fa && CeTreeRoot(n) == root)
                {
                    return CeIsHtml(n, "form") ? n : -1;
                }
            }

            return -1;
        }

        for (int p = _parent[s]; p >= 0; p = _parent[p])
        {
            if (CeIsHtml(p, "form"))
            {
                return p;
            }
        }

        return -1;
    }

    // HTML 4.10.18.? "disabled": a disabled attribute, or a disabled fieldset ancestor unless the element is in that fieldset's first legend.
    private bool CeIsDisabled(int s)
    {
        if (AttrValueOf(s, "disabled") is not null)
        {
            return true;
        }

        int child = s;
        for (int p = _parent[s]; p >= 0; child = p, p = _parent[p])
        {
            if (!CeIsHtml(p, "fieldset") || AttrValueOf(p, "disabled") is null)
            {
                continue;
            }

            int firstLegend = -1;
            for (int c = _first[p]; c >= 0; c = _next[c])
            {
                if (CeIsHtml(c, "legend"))
                {
                    firstLegend = c;
                    break;
                }
            }

            if (child != firstLegend)
            {
                return true;
            }
        }

        return false;
    }

    // A form-associated custom element is a candidate for constraint validation and valid until setValidity says otherwise (HTML 4.13.7.4); the
    // selectors read that from the Valid form state, so the element takes it on when it becomes form-associated.
    private void CeStartValid(int s)
    {
        MutableNode h = Make(s);
        if (FormFlag(h, FormStateKind.Valid) is null)
        {
            SetFormFlag(h.Key, FormStateKind.Valid, true);
        }
    }

    internal void CeSetFaceValid(int s, bool valid) => SetFormFlag(Make(s).Key, FormStateKind.Valid, valid);

    internal bool CeWillValidate(int s)
    {
        if (CeIsDisabled(s) || AttrValueOf(s, "readonly") is not null)
        {
            return false;
        }

        for (int p = _parent[s]; p >= 0; p = _parent[p])
        {
            if (CeIsHtml(p, "datalist"))
            {
                return false;
            }
        }

        return true;
    }

    internal void CeCheckAnchor(int s, MutableNode anchor)
    {
        int a = Check(anchor);
        if (_kind[a] != (byte)NodeKind.Element || _ns[a] != (byte)ElementNamespace.Html)
        {
            throw new DomException(DomExceptionKind.TypeError, "The anchor is not an HTML element.");
        }

        // Shadow-including descendant, inclusive of the element itself.
        int x = a;
        for (int steps = 0; steps <= _count && x >= 0; steps++)
        {
            if (x == s)
            {
                return;
            }

            int p = _parent[x];
            if (p < 0 && _kind[x] == (byte)NodeKind.ShadowRoot)
            {
                p = _owner[x];
            }

            x = p;
        }

        throw new DomException(DomExceptionKind.NotFoundError, "The anchor is not a descendant of the element.");
    }

    internal void CeRefreshFaces()
    {
        if (_ceFaces is not { Count: > 0 })
        {
            return;
        }

        foreach (int s in new List<int>(_ceFaces))
        {
            CeData? d = CeGet(s);
            if (d is null || (_flags[s] & FLive) == 0)
            {
                continue;
            }

            int owner = CeFormOwnerSlot(s);
            if (owner != d.FormOwner)
            {
                d.FormOwner = owner;
                CeEnqueueCallback(s, CeKind.FormAssociated, null, node: owner >= 0 ? Make(owner) : default);
            }

            bool dis = CeIsDisabled(s);
            if (dis != d.Disabled)
            {
                d.Disabled = dis;
                CeEnqueueCallback(s, CeKind.FormDisabled, null, flag: dis);
            }
        }
    }

    private int CeFace(MutableNode element)
    {
        int s = Check(element);
        if (!CeIsFormAssociated(s))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "The element is not a form-associated custom element.");
        }

        return s;
    }

    internal void CeEnqueueFormAssociated(MutableNode element, MutableNode form)
    {
        int s = CeFace(element);
        CeEnqueueCallback(s, CeKind.FormAssociated, null, node: form);
    }

    internal void CeEnqueueFormReset(MutableNode element) => CeEnqueueCallback(CeFace(element), CeKind.FormReset, null);

    internal void CeEnqueueFormStateRestore(MutableNode element, object? state, string mode) =>
        CeEnqueueCallback(CeFace(element), CeKind.FormStateRestore, state, text: mode);

    internal void CeResetForm(MutableNode form)
    {
        int f = Check(form);
        if (_ceFaces is null)
        {
            return;
        }

        foreach (int s in Subtree(CeTreeRoot(f)))
        {
            if (_ceFaces.Contains(s) && CeGet(s) is { } d && d.FormOwner == f)
            {
                CeEnqueueCallback(s, CeKind.FormReset, null);
            }
        }
    }

    // ---- snapshot facts ----

    // The registry an element inherits (HTML 13.3 "get the inherited custom element registry"): its parent's, or the document's when the parent is null or a plain fragment.
    private RegSel CeInheritedSel(int s)
    {
        int p = _parent[s];
        if (p < 0 || _kind[p] == (byte)NodeKind.DocumentFragment)
        {
            return CeInTemplateContent(s) ? RegSel.Null : DocSel;
        }

        return _kind[p] == (byte)NodeKind.Document ? DocSel : CeSelOf(p);
    }

    internal CustomElementFacts? CeBuildFacts(List<int> order)
    {
        if ((_ceData is null || _ceData.Count == 0) && _ceDocMode != RegMode.Scoped)
        {
            return null;
        }

        var undefined = new System.Collections.BitArray(order.Count);
        Dictionary<int, string[]>? states = null;
        Dictionary<int, KeyValuePair<string, string>[]>? aria = null;
        Dictionary<int, string>? isValues = null;
        HashSet<int>? registryAttrs = null;
        HashSet<int>? faces = null;
        for (int i = 0; i < order.Count; i++)
        {
            int s = order[i];
            if (_kind[s] == (byte)NodeKind.ShadowRoot)
            {
                // HTML 13.3: the shadowrootcustomelementregistry attribute is written unless the root and its document both use the global registry, or both null.
                RegSel docSel = CeInTemplateContent(s) ? RegSel.Null : DocSel;
                RegSel rootSel = CeSelOf(s);
                bool bothNull = docSel.Mode == RegMode.Null && rootSel.Mode == RegMode.Null;
                bool bothGlobal = docSel.Mode == RegMode.Global && rootSel.Mode == RegMode.Global;
                if (!bothNull && !bothGlobal)
                {
                    (registryAttrs ??= []).Add(i);
                }

                continue;
            }

            if (_kind[s] != (byte)NodeKind.Element || _ns[s] != (byte)ElementNamespace.Html)
            {
                continue;
            }

            CustomElementState st = CeState(s);
            undefined[i] = st is not (CustomElementState.Uncustomized or CustomElementState.Custom);
            CeData? data = CeGet(s);
            if (CeIsFormAssociated(s))
            {
                (faces ??= []).Add(i);
            }

            if (data?.IsValue is { } iv && AttrValueOf(s, "is") is null)
            {
                (isValues ??= [])[i] = iv;
            }

            if (data is not null && (!IsDocDefault(new RegSel(data.Mode, data.Scoped)) || CeInheritedSel(s).Mode != _ceDocMode) && _attrCount[s] >= 0)
            {
                RegSel mine = new(data.Mode, data.Scoped);
                RegSel inherited = CeInheritedSel(s);
                bool same = mine.Mode == inherited.Mode && ReferenceEquals(mine.Scoped, inherited.Scoped);
                if (!same && (mine.Mode is RegMode.Null or RegMode.Scoped) && AttrValueOf(s, "customelementregistry") is null)
                {
                    (registryAttrs ??= []).Add(i);
                }
            }

            if (data?.Internals is { } ints)
            {
                if (ints.States.Count > 0)
                {
                    (states ??= [])[i] = [.. ints.States];
                }

                if (ints.AriaDefaults.Count > 0)
                {
                    (aria ??= [])[i] = [.. ints.AriaDefaults];
                }
            }
        }

        return new CustomElementFacts(undefined, states, aria, isValues, registryAttrs, faces);
    }
}
