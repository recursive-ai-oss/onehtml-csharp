using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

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
    }

    private sealed class CeReaction(CeKind kind, CustomElementDefinition def)
    {
        public CeKind Kind { get; } = kind;
        public CustomElementDefinition Def { get; } = def;
        public string? A;
        public string? B;
        public string? C;
        public AttributeNamespace Ns;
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
    }

    private CustomElementRegistry? _ceRegistry;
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
    private bool _ceSuppressImport;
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
                _ceRegistry = new CustomElementRegistry(this);
                CeScanIsValues();
            }

            return _ceRegistry;
        }
    }

    private bool CeActive => _ceRegistry is { Count: > 0 };

    internal int CeStackDepth => _ceStack?.Count ?? 0;

    internal bool CeBackupPending => _ceBackup is { Count: > 0 };

    // ---- registry data ----

    // The "is value" of an element parsed before the registry existed comes from its is attribute, which is where the parser took it.
    private void CeScanIsValues()
    {
        for (int s = 0; s < _count; s++)
        {
            if ((_flags[s] & FLive) == 0 || _kind[s] != (byte)NodeKind.Element || _ns[s] != (byte)ElementNamespace.Html || _attrCount[s] == 0)
            {
                continue;
            }

            string? v = AttrValueOf(s, "is");
            if (v is not null)
            {
                CeData d = CeEnsure(s);
                d.IsValue = v;
                d.State = CustomElementState.Undefined;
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
            d = new CeData { State = CeDefaultState(s) };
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
    private CustomElementDefinition? CeLookup(ElementNamespace ns, string localName, string? isValue)
    {
        if (_ceRegistry is not { Count: > 0 } reg || ns != ElementNamespace.Html)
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
    public MutableNode CreateElement(string localName, ElementNamespace ns, string? isValue)
    {
        ArgumentNullException.ThrowIfNull(localName);
        CheckElementName(localName);
        bool own = CeBegin(false);
        try
        {
            return Make(CeCreate(ns == ElementNamespace.Html ? AsciiLower(localName) : localName, ns, isValue, true));
        }
        finally
        {
            CeEnd(own);
        }
    }

    private int CeNewElement(string localName, ElementNamespace ns) => CreateElementAtom(ns, InternName(localName));

    // DOM 4.5 "create an element", HTML 4.13.3 steps for custom elements. The name is already checked and case-folded.
    private int CeCreate(string localName, ElementNamespace ns, string? isValue, bool sync)
    {
        CustomElementDefinition? def = CeLookup(ns, localName, isValue);
        if (def is null)
        {
            int s = CeNewElement(localName, ns);
            if (isValue is not null && ns == ElementNamespace.Html)
            {
                CeData d = CeEnsure(s);
                d.IsValue = isValue;
                d.State = CustomElementState.Undefined;
            }

            return s;
        }

        if (def.Extends is not null)
        {
            int s = CeNewElement(localName, ns);
            CeData d = CeEnsure(s);
            d.IsValue = isValue;
            d.State = CustomElementState.Undefined;
            CeEnqueueUpgrade(s, def);
            return s;
        }

        if (!sync)
        {
            int s = CeNewElement(localName, ns);
            CeEnsure(s).State = CustomElementState.Undefined;
            CeEnqueueUpgrade(s, def);
            return s;
        }

        CeEnterDepth();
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
            return r;
        }
        catch (Exception e) when (e is not (DomException { Kind: DomExceptionKind.LimitExceeded } or OutOfMemoryException))
        {
            int s = CeNewElement(localName, ns);
            CeEnsure(s).State = CustomElementState.Failed;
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
        }
    }

    private void CeEnterDepth()
    {
        if (_ceDepth >= _opt.MaxCustomElementNesting)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxCustomElementNesting (" + _opt.MaxCustomElementNesting + ") would be exceeded.");
        }

        _ceDepth++;
    }

    // HTML 13.2.6.1 "create an element for a token".
    internal MutableNode CeCreateForToken(string localName, ElementNamespace ns, IReadOnlyList<MutableAttr> attributes, bool forFragment)
    {
        CheckElementName(localName);
        string name = ns == ElementNamespace.Html ? AsciiLower(localName) : localName;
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
        CustomElementDefinition? def = CeLookup(ns, name, isValue);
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
            int s = CeCreate(name, ns, isValue, willExecute);
            result = Make(s);
            foreach (MutableAttr a in attributes)
            {
                result.SetAttribute(a.Namespace, a.LocalName, a.Value);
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
    private void CeFinishCreatedFromMarkup(int s, string? isValue)
    {
        if (_ceRegistry is null || _ceSuppressImport)
        {
            return;
        }

        if (isValue is not null)
        {
            CeData d = CeEnsure(s);
            d.IsValue = isValue;
            d.State = CustomElementState.Undefined;
        }

        CustomElementDefinition? def = CeLookup((ElementNamespace)_ns[s], _names.NameOf(_name[s]), isValue);
        if (def is not null)
        {
            CeEnsure(s).State = CustomElementState.Undefined;
            CeEnqueueUpgrade(s, def);
        }
    }

    private bool CeInTemplateContent(int s)
    {
        int root = CeTreeRoot(s);
        return _kind[root] == (byte)NodeKind.DocumentFragment && _owner[root] >= 0;
    }

    // ---- HTML element constructor (HTML 3.2.8.1) ----

    internal MutableNode CeConstructHtmlElement(CustomElementDefinition definition)
    {
        if (!ReferenceEquals(definition.Registry, _ceRegistry) || _ceRegistry is null)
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
            if (definition.CapturedFormAssociated)
            {
                (_ceFaces ??= []).Add(s);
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

    // ---- define and upgrade ----

    internal void CeDefine(CustomElementDefinition def)
    {
        CustomElementRegistry reg = CustomElements;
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
        if (_ceRegistry is not { Count: > 0 } || _kind[s] != (byte)NodeKind.Element || _ns[s] != (byte)ElementNamespace.Html)
        {
            return false;
        }

        string name = _names.NameOf(_name[s]);
        string? isValue = CeGet(s)?.IsValue;
        if (!TreeBuilder.IsValidCustomElementName(name) && isValue is null)
        {
            return false;
        }

        return CeLookup(ElementNamespace.Html, name, isValue) is { CapturedDisableShadow: true };
    }

    internal void CeUpgradeTree(MutableNode root)
    {
        int r = Check(root);
        CustomElementRegistry reg = CustomElements;
        _ = reg;
        bool own = CeBegin(true);
        try
        {
            foreach (int s in Subtree(r))
            {
                if (_kind[s] == (byte)NodeKind.Element)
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

        CustomElementDefinition? def = CeLookup((ElementNamespace)_ns[s], _names.NameOf(_name[s]), CeGet(s)?.IsValue);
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
            CeEnqueueAttributeChanged(s, _names.NameOf(r.Name), null, new string(_pool, r.Off, r.Len), r.Ns);
        }

        if (IsConnectedSlot(s))
        {
            CeEnqueueCallback(s, CeKind.Connected, null);
        }

        def.ConstructionStack.Add(s);
        CeEnterDepth();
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
            throw;
        }
        finally
        {
            _ceDepth--;
            def.ConstructionStack.RemoveAt(def.ConstructionStack.Count - 1);
        }

        if (def.CapturedFormAssociated)
        {
            (_ceFaces ??= []).Add(s);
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
    }

    // ---- reactions ----

    private void CeEnqueueUpgrade(int s, CustomElementDefinition def)
    {
        CeData d = CeEnsure(s);
        (d.Queue ??= new()).Enqueue(new CeReaction(CeKind.Upgrade, def));
        CeEnqueueElement(s);
    }

    private void CeEnqueueAttributeChanged(int s, string name, string? oldValue, string? newValue, AttributeNamespace ns)
    {
        CeData? d = CeGet(s);
        CustomElementDefinition? def = d?.Def;
        if (def is null || (def.CapturedCallbacks & CustomElementCallbacks.AttributeChanged) == 0 || !def.Observed.Contains(name))
        {
            return;
        }

        var r = new CeReaction(CeKind.AttributeChanged, def) { A = name, B = oldValue, C = newValue, Ns = ns };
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
        if (_ceStack.Count >= _opt.MaxCustomElementNesting)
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
            case CeKind.Adopted:
                def.Adopted(el, r.Doc1!, r.Doc2!);
                break;
            case CeKind.AttributeChanged:
                def.AttributeChanged(el, r.A!, r.B, r.C, r.Ns);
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
        if (_ceRegistry is not { AutomaticReactionScopes: true } || (!force && _ceRegistry.Count == 0) || (_ceStack is { Count: > 0 }))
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

        public override void ChildrenChangedSteps(MutableNode parent)
        {
            if (d._ceFormsDirty)
            {
                d._ceFormsDirty = false;
                d.CeRefreshFaces();
            }
        }

        public override void AdoptingSteps(MutableNode node, MutableDocument oldDocument)
        {
            int s = node.Slot;
            if (d._kind[s] == (byte)NodeKind.Element && d.CeState(s) == CustomElementState.Custom)
            {
                d.CeEnqueueCallback(s, CeKind.Adopted, null, from: oldDocument);
            }
        }

        public override void CloningSteps(MutableNode copy, MutableNode source, bool subtree)
        {
            int c = copy.Slot;
            if (d._kind[c] == (byte)NodeKind.Element && d._ns[c] == (byte)ElementNamespace.Html)
            {
                d.CeFinishCreatedFromMarkup(c, d.CeGet(source.Slot)?.IsValue);
            }
        }

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value)
        {
            int s = element.Slot;
            CeData? data = d.CeGet(s);
            if (data is { State: CustomElementState.Custom })
            {
                d.CeEnqueueAttributeChanged(s, localName, oldValue, value, ns);
            }

            if (d._ceFaces is { Count: > 0 } && ns == AttributeNamespace.None && localName is "disabled" or "form" or "readonly" or "id")
            {
                d.CeRefreshFaces();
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
                if (n != root && CeIsHtml(n, "form") && AttrValueOf(n, "id") == fa && CeTreeRoot(n) == root)
                {
                    return n;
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

    internal CustomElementFacts? CeBuildFacts(List<int> order)
    {
        if (_ceData is null || _ceData.Count == 0)
        {
            return null;
        }

        var undefined = new System.Collections.BitArray(order.Count);
        Dictionary<int, string[]>? states = null;
        Dictionary<int, KeyValuePair<string, string>[]>? aria = null;
        for (int i = 0; i < order.Count; i++)
        {
            int s = order[i];
            if (_kind[s] != (byte)NodeKind.Element || _ns[s] != (byte)ElementNamespace.Html)
            {
                continue;
            }

            CustomElementState st = CeState(s);
            undefined[i] = st is not (CustomElementState.Uncustomized or CustomElementState.Custom);
            if (CeGet(s)?.Internals is { } ints)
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

        return new CustomElementFacts(undefined, states, aria);
    }
}
