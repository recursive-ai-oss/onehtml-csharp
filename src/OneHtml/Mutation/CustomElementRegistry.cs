using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// The custom element registry of one document (HTML 4.13.4 <c>CustomElementRegistry</c>), the custom element reactions stack with its
/// backup element queue (HTML 4.13.6), and the "HTML element constructor" steps (HTML 3.2.8.?). Reach it through
/// <see cref="MutableDocument.CustomElements"/>. Constructors, lifecycle callbacks and promises belong to the host: it describes a class with a
/// <see cref="CustomElementDefinition"/>, and learns that a name was defined from <see cref="Defined"/> (the host resolves its
/// <c>whenDefined</c> promises there).
/// </summary>
/// <remarks>
/// <para>A document with no definitions pays nothing for any of this: no hook is registered and no element carries custom element data until
/// the first <see cref="Define"/>. The structure keeps the registry a separate object so a registry per shadow root can be added later; today every
/// element uses its document's registry.</para>
/// <para>Everything runs on the editing thread. See <c>docs/custom-elements.md</c> for the host's side of each hook.</para>
/// </remarks>
public sealed class CustomElementRegistry
{
    private readonly List<CustomElementDefinition> _definitions = [];
    private readonly Dictionary<string, CustomElementDefinition> _byName = new(StringComparer.Ordinal);
    private readonly Dictionary<object, CustomElementDefinition> _byIdentity = new(ReferenceEqualityComparer.Instance);

    private Action<Exception>? _reporter;
    private Action? _backupRequested;
    private Action? _checkpoint;
    private bool _automaticScopes = true;

    internal CustomElementRegistry(MutableDocument document, bool scoped)
    {
        Document = document;
        IsScoped = scoped;
    }

    /// <summary>
    /// True for a scoped registry (<c>new CustomElementRegistry()</c> of the HTML Standard, made with
    /// <see cref="MutableDocument.CreateScopedCustomElementRegistry"/>): it can be given to a shadow root, an element or a subtree, and holds
    /// autonomous definitions only. False for <see cref="MutableDocument.CustomElements"/>, the document's global registry (HTML 4.13.4 "is scoped").
    /// </summary>
    public bool IsScoped { get; }

    /// <summary>The document this registry belongs to.</summary>
    public MutableDocument Document { get; }

    /// <summary>The number of definitions.</summary>
    public int Count => _definitions.Count;

    /// <summary>The definitions in the order they were defined.</summary>
    public IReadOnlyList<CustomElementDefinition> Definitions => _definitions;

    /// <summary>
    /// The host's "element definition is running" flag (HTML 4.13.4 <c>define</c>, step 14 and 20): the host sets it while it reads the class's
    /// properties for a <see cref="CustomElementDefinition"/>, so a <c>define</c> call made from a getter throws
    /// <see cref="DomExceptionKind.NotSupportedError"/>. <see cref="Define"/> also sets it while it runs.
    /// </summary>
    public bool DefinitionRunning { get; set; }

    /// <summary>Called after a name was defined and its upgrade reactions were queued (HTML 4.13.4 <c>define</c> step 23): the host resolves the <c>whenDefined</c> promise for the name here. The reactions have not run yet when the call comes from inside the host's reaction scope.</summary>
    public Action<CustomElementDefinition>? Defined { get; set; }

    /// <summary>
    /// Receives an exception thrown by a constructor or a lifecycle callback while reactions run (HTML "report the exception"). When it is null,
    /// the exceptions of one invocation are rethrown after every reaction of it has run (several as an <see cref="AggregateException"/>), and a
    /// constructor that throws during <see cref="MutableDocument.CreateElement(string, ElementNamespace, string?)"/> leaves a failed element
    /// and rethrows.
    /// </summary>
    public Action<Exception>? ExceptionReporter
    {
        get => IsScoped ? Document.CustomElements.ExceptionReporter : _reporter;
        set
        {
            if (IsScoped)
            {
                Document.CustomElements.ExceptionReporter = value;
            }
            else
            {
                _reporter = value;
            }
        }
    }

    /// <summary>
    /// Called when an element is first put on the backup element queue (HTML 4.13.6 "enqueue an element on the appropriate element queue" with an
    /// empty reactions stack): the host schedules a microtask that calls <see cref="ProcessBackupElementQueue"/>.
    /// </summary>
    public Action? BackupQueueMicrotaskRequested
    {
        get => IsScoped ? Document.CustomElements.BackupQueueMicrotaskRequested : _backupRequested;
        set
        {
            if (IsScoped)
            {
                Document.CustomElements.BackupQueueMicrotaskRequested = value;
            }
            else
            {
                _backupRequested = value;
            }
        }
    }

    /// <summary>
    /// Whether a public mutating method of <see cref="MutableNode"/> and <see cref="MutableDocument"/> that is called with no reactions scope
    /// pushed runs inside one of its own (so a C# caller sees the reactions run before the method returns). Default true. A host that pushes
    /// its own scope around every <c>[CEReactions]</c> operation is not affected: an operation inside a pushed scope never opens another.
    /// Set it to false to get the specification's behaviour for calls made with no scope: reactions go on the backup element queue.
    /// </summary>
    public bool AutomaticReactionScopes
    {
        get => IsScoped ? Document.CustomElements.AutomaticReactionScopes : _automaticScopes;
        set
        {
            if (IsScoped)
            {
                Document.CustomElements.AutomaticReactionScopes = value;
            }
            else
            {
                _automaticScopes = value;
            }
        }
    }

    /// <summary>The document's "throw on dynamic markup insertion counter" (HTML 8.4): raised while a parser-created custom element is constructed. The host's <c>document.write</c> and <c>open</c> throw <see cref="DomExceptionKind.InvalidStateError"/> while it is above zero.</summary>
    public int ThrowOnDynamicMarkupInsertionCounter
    {
        get => IsScoped ? Document.CustomElements.ThrowOnDynamicMarkupInsertionCounter : _dynamicMarkupCounter;
        internal set
        {
            if (IsScoped)
            {
                Document.CustomElements.ThrowOnDynamicMarkupInsertionCounter = value;
            }
            else
            {
                _dynamicMarkupCounter = value;
            }
        }
    }

    private int _dynamicMarkupCounter;

    /// <summary>Called by the parser's "create an element for a token" before a custom element is constructed (HTML 13.2.6.1, step 6): the host performs a microtask checkpoint, but only when its JavaScript execution context stack is empty.</summary>
    public Action? PerformMicrotaskCheckpoint
    {
        get => IsScoped ? Document.CustomElements.PerformMicrotaskCheckpoint : _checkpoint;
        set
        {
            if (IsScoped)
            {
                Document.CustomElements.PerformMicrotaskCheckpoint = value;
            }
            else
            {
                _checkpoint = value;
            }
        }
    }

    /// <summary>The number of element queues on the custom element reactions stack.</summary>
    public int ReactionsStackDepth => Document.CeStackDepth;

    /// <summary>True when elements wait on the backup element queue.</summary>
    public bool HasPendingBackupQueue => Document.CeBackupPending;

    internal IReadOnlyDictionary<string, CustomElementDefinition> ByName => _byName;

    internal bool TryLookup(string name, out CustomElementDefinition? definition)
    {
        bool ok = _byName.TryGetValue(name, out CustomElementDefinition? d);
        definition = d;
        return ok;
    }

    internal void Add(CustomElementDefinition definition)
    {
        _definitions.Add(definition);
        Document.CeDefinitionAdded();
        _byName[definition.Name] = definition;
        _byIdentity[definition.CapturedIdentity] = definition;
    }

    internal bool HasIdentity(object identity) => _byIdentity.ContainsKey(identity);

    internal CustomElementDefinition? GetByIdentity(object identity) => _byIdentity.TryGetValue(identity, out CustomElementDefinition? d) ? d : null;

    /// <summary>
    /// Defines a custom element (HTML 4.13.4 <c>define</c>) and queues an upgrade reaction for every element of the document, in shadow-including
    /// tree order, that the definition applies to. Run it inside a reactions scope, or let the automatic scope run the upgrades before it returns.
    /// </summary>
    /// <param name="definition">The class. Its data is read once, here.</param>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is null.</exception>
    /// <exception cref="DomException">In the specification's order: <see cref="DomExceptionKind.SyntaxError"/> when the name is not a valid custom element name; <see cref="DomExceptionKind.NotSupportedError"/> when the name or the constructor is already defined, when the definition extends a valid custom element name or an element with no interface of its own, when it was defined in another registry, or while <see cref="DefinitionRunning"/>. Upgrade failures are reported, not thrown.</exception>
    public void Define(CustomElementDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        Document.CeDefine(this, definition);
    }

    /// <summary>The definition registered under <paramref name="name"/> (HTML 4.13.4 <c>get</c>), or null.</summary>
    /// <param name="name">A name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public CustomElementDefinition? Get(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return _byName.TryGetValue(name, out CustomElementDefinition? d) ? d : null;
    }

    /// <summary>The name a constructor was defined under (HTML 4.13.4 <c>getName</c>), or null.</summary>
    /// <param name="constructorIdentity">The <see cref="CustomElementDefinition.ConstructorIdentity"/> of a definition.</param>
    /// <exception cref="ArgumentNullException"><paramref name="constructorIdentity"/> is null.</exception>
    public string? GetName(object constructorIdentity)
    {
        ArgumentNullException.ThrowIfNull(constructorIdentity);
        return _byIdentity.TryGetValue(constructorIdentity, out CustomElementDefinition? d) ? d.Name : null;
    }

    /// <summary>
    /// Tries to upgrade every element in <paramref name="root"/>'s shadow-including inclusive subtree, in tree order (HTML 4.13.4 <c>upgrade</c>):
    /// queues an upgrade reaction for each element that has a definition. It upgrades detached trees too.
    /// </summary>
    /// <param name="root">The root node.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public void Upgrade(MutableNode root) => Document.CeUpgradeTree(this, root);

    /// <summary>
    /// <c>initialize(root)</c> (HTML 4.13.4): gives this registry to every inclusive descendant of <paramref name="root"/> that has a null registry
    /// (and to a shadow root or the document root that has none), permanently, and tries to upgrade the elements that now belong to it.
    /// </summary>
    /// <param name="root">The root: an element, a shadow root, a fragment or the document.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when this is the global registry and the root is the document, or does not belong to the global registry.</exception>
    public void Initialize(MutableNode root) => Document.CeInitialize(this, root);

    /// <summary>
    /// The definition a constructor stands for when the host runs the base <c>HTMLElement</c> constructor (HTML 3.2.8.1 steps 1 to 3): the one in the
    /// registry the constructor is being run for during an upgrade or <c>createElement</c>, else the one in the global registry, else null (a scoped-only
    /// constructor called directly: the host throws a <c>TypeError</c>).
    /// </summary>
    /// <param name="constructorIdentity">The <see cref="CustomElementDefinition.ConstructorIdentity"/> of the running constructor (<c>new.target</c>).</param>
    /// <returns>The definition, or null.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="constructorIdentity"/> is null.</exception>
    public CustomElementDefinition? ResolveConstructor(object constructorIdentity)
    {
        ArgumentNullException.ThrowIfNull(constructorIdentity);
        return Document.CeResolveConstructor(constructorIdentity);
    }

    /// <summary>The custom element state of an element (HTML 4.13.3). Non-elements and non-HTML elements are <see cref="CustomElementState.Uncustomized"/>.</summary>
    /// <param name="element">A node of this document.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public CustomElementState GetState(MutableNode element) => Document.CeStateOf(element);

    /// <summary>The definition an element was upgraded or constructed with (HTML "custom element definition"), or null.</summary>
    /// <param name="element">A node of this document.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public CustomElementDefinition? GetDefinition(MutableNode element) => Document.CeDefinitionOf(element);

    /// <summary>The element's <c>is</c> value (DOM "is value": set when the element was created, not read from the attribute), or null.</summary>
    /// <param name="element">A node of this document.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public string? GetIsValue(MutableNode element) => Document.CeIsValueOf(element);

    /// <summary>
    /// The CSS <c>:defined</c> test (HTML 4.13.3): true when the element is <see cref="CustomElementState.Uncustomized"/> or
    /// <see cref="CustomElementState.Custom"/>. Accepts any node; a non-element is not defined.
    /// </summary>
    /// <param name="element">A node of this document.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public bool IsDefined(MutableNode element) => Document.CeIsDefined(element);

    /// <summary>
    /// The "HTML element constructor" steps (HTML 3.2.8.1): what the base <c>HTMLElement</c> constructor does when the class's constructor calls
    /// <c>super()</c>. With an empty construction stack it makes a new element in the <see cref="CustomElementState.Custom"/> state; during an
    /// upgrade it returns the element being upgraded and marks it constructed.
    /// </summary>
    /// <param name="definition">The definition the constructor belongs to (found from <c>new.target</c> by the host).</param>
    /// <returns>The element for <c>this</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="definition"/> is null.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.TypeError"/> when the definition is not defined in this registry or the element was already constructed (the construction stack ends in an "already constructed" marker).</exception>
    public MutableNode ConstructHtmlElement(CustomElementDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return Document.CeConstructHtmlElement(definition);
    }

    /// <summary>
    /// Pushes a new element queue onto the custom element reactions stack (HTML 4.13.6). The host calls it before every <c>[CEReactions]</c>
    /// operation and <see cref="PopElementQueueAndInvokeReactions"/> after it, or uses <see cref="EnterReactionsScope"/>.
    /// </summary>
    public void PushElementQueue() => Document.CePush();

    /// <summary>Pops the current element queue and invokes the reactions in it, in queue order (HTML 4.13.6 "invoke custom element reactions"): upgrades run constructors, callbacks run the definition's methods.</summary>
    /// <exception cref="InvalidOperationException">The stack is empty.</exception>
    /// <exception cref="Exception">The first exception a constructor or callback threw, when no <see cref="ExceptionReporter"/> is set (several as an <see cref="AggregateException"/>), after all reactions ran.</exception>
    public void PopElementQueueAndInvokeReactions() => Document.CePopAndInvoke();

    /// <summary>Pushes an element queue and returns a value whose disposal pops it and invokes the reactions: <c>using (registry.EnterReactionsScope()) { ... }</c>.</summary>
    public ReactionsScope EnterReactionsScope()
    {
        Document.CePush();
        return new ReactionsScope(Document);
    }

    /// <summary>
    /// Processes the backup element queue (HTML 4.13.6 step "queue a microtask"): the host calls it from the microtask that
    /// <see cref="BackupQueueMicrotaskRequested"/> asked for. Does nothing when the queue is empty.
    /// </summary>
    public void ProcessBackupElementQueue() => Document.CeProcessBackup();

    /// <summary>The "create an element for a token" steps of the HTML parser (HTML 13.2.6.1) for an element the parser creates; see <c>docs/custom-elements.md</c>.</summary>
    /// <param name="localName">The token's tag name.</param>
    /// <param name="ns">The namespace the element is created in.</param>
    /// <param name="attributes">The token's attributes in order, after duplicates were dropped. The <c>is</c> attribute among them gives the <c>is</c> value.</param>
    /// <param name="forFragment">True when the parser was created for the fragment parsing algorithm: then the element is not constructed synchronously.</param>
    /// <returns>The new element, detached, with its attributes appended after construction.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> for a bad name; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElementForToken(string localName, ElementNamespace ns, IReadOnlyList<MutableAttr> attributes, bool forFragment = false)
    {
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(attributes);
        return Document.CeCreateForToken(localName, ns, attributes, forFragment);
    }

    /// <summary>
    /// <see cref="CreateElementForToken(string, ElementNamespace, IReadOnlyList{MutableAttr}, bool)"/> for a parser that knows where the element will go: the
    /// element gets the custom element registry of <paramref name="registryParent"/> (HTML 13.2.6.1, "looking up a custom element registry given
    /// targetParent"): an element's or a shadow root's own, null in template content and in a plain fragment, the document's global one for the document.
    /// An HTML element with a <c>customelementregistry</c> attribute gets a null registry and keeps it null, with either overload.
    /// </summary>
    /// <param name="localName">The token's tag name.</param>
    /// <param name="ns">The namespace the element is created in.</param>
    /// <param name="attributes">The token's attributes in order.</param>
    /// <param name="registryParent">The node the element will be inserted into.</param>
    /// <param name="forFragment">True when the parser was created for the fragment parsing algorithm.</param>
    /// <returns>The new element, detached.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.InvalidCharacterError"/> for a bad name; <see cref="DomExceptionKind.WrongDocument"/>; <see cref="DomExceptionKind.StaleNode"/>; <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public MutableNode CreateElementForToken(string localName, ElementNamespace ns, IReadOnlyList<MutableAttr> attributes, MutableNode registryParent, bool forFragment = false)
    {
        ArgumentNullException.ThrowIfNull(localName);
        ArgumentNullException.ThrowIfNull(attributes);
        return Document.CeCreateForToken(localName, ns, attributes, forFragment, registryParent, parentGiven: true);
    }

    /// <summary>
    /// The element's CSS-visible custom state check for <c>:state(name)</c> (CSS Selectors 4 / HTML 4.13.7): true when the element's
    /// <see cref="ElementInternals.States"/> contains <paramref name="state"/>.
    /// </summary>
    /// <param name="element">A node of this document.</param>
    /// <param name="state">The state name; compared exactly.</param>
    public bool HasCustomState(MutableNode element, string state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return Document.CeHasState(element, state);
    }

    /// <summary>HTML <c>attachInternals()</c>: creates the element's <see cref="ElementInternals"/>.</summary>
    /// <param name="element">The element.</param>
    /// <returns>The new internals object.</returns>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element has an <c>is</c> value, is not <see cref="CustomElementState.Precustomized"/> or <see cref="CustomElementState.Custom"/>, its definition disables internals, or internals were attached already.</exception>
    public ElementInternals AttachInternals(MutableNode element) => Document.CeAttachInternals(element);

    /// <summary>
    /// The shadow-attachment check of DOM <c>attachShadow</c> (DOM 4.9, step "if element's local name is a valid custom element name, or element's
    /// is value is non-null"): throws <see cref="DomExceptionKind.NotSupportedError"/> when the element's custom element definition disables shadow roots.
    /// </summary>
    /// <param name="element">The prospective host.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/>; <see cref="DomExceptionKind.WrongDocument"/>; <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public void CheckAttachShadow(MutableNode element) => Document.CeCheckAttachShadow(element);

    /// <summary>Queues <c>formAssociatedCallback</c> (HTML 4.10.18.? "form owner changes") for a form-associated custom element: for the host's own form code. The library queues it itself for the owner changes it can see.</summary>
    /// <param name="element">A form-associated custom element.</param>
    /// <param name="form">The new form owner, or the null node.</param>
    public void EnqueueFormAssociated(MutableNode element, MutableNode form) => Document.CeEnqueueFormAssociated(element, form);

    /// <summary>Queues <c>formResetCallback</c> for a form-associated custom element (HTML 4.10.21.3 "reset algorithm").</summary>
    /// <param name="element">A form-associated custom element.</param>
    public void EnqueueFormReset(MutableNode element) => Document.CeEnqueueFormReset(element);

    /// <summary>Queues <c>formResetCallback</c> for every form-associated custom element whose form owner is <paramref name="form"/> (HTML 4.10.21.3, "reset" of a form element), in tree order.</summary>
    /// <param name="form">A form element.</param>
    public void ResetForm(MutableNode form) => Document.CeResetForm(form);

    /// <summary>Queues <c>formStateRestoreCallback</c> (HTML 4.13.? "restore"): for the host's autofill and history restore.</summary>
    /// <param name="element">A form-associated custom element.</param>
    /// <param name="state">The state to restore.</param>
    /// <param name="mode"><c>restore</c> or <c>autocomplete</c>.</param>
    public void EnqueueFormStateRestore(MutableNode element, object? state, string mode)
    {
        ArgumentNullException.ThrowIfNull(mode);
        Document.CeEnqueueFormStateRestore(element, state, mode);
    }

    /// <summary>Re-reads the form owner and disabled state of every form-associated custom element and queues the callbacks that changed. The library does this for the mutations it sees; call it after a change the library cannot see.</summary>
    public void RefreshFormAssociations() => Document.CeRefreshFaces();
}

/// <summary>A pushed element queue; disposing pops it and invokes its reactions (<see cref="CustomElementRegistry.EnterReactionsScope"/>).</summary>
public readonly struct ReactionsScope : IDisposable
{
    private readonly MutableDocument? _doc;

    internal ReactionsScope(MutableDocument doc)
    {
        _doc = doc;
    }

    /// <summary>Pops the queue and invokes the reactions in it. May throw what <see cref="CustomElementRegistry.PopElementQueueAndInvokeReactions"/> throws.</summary>
    public void Dispose() => _doc?.CePopAndInvoke();
}
