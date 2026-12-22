using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>An element's custom element state (HTML 4.13.3 "custom element state").</summary>
public enum CustomElementState : byte
{
    /// <summary>The element has a valid custom element name or an <c>is</c> value but no definition has been applied to it yet.</summary>
    Undefined = 0,

    /// <summary>The definition's constructor threw, or returned another object, while the element was being upgraded or constructed.</summary>
    Failed = 1,

    /// <summary>An element that is not a custom element candidate: every element with a name that is not a valid custom element name and no <c>is</c> value, and every non-HTML element.</summary>
    Uncustomized = 2,

    /// <summary>The definition's constructor is running on the element during an upgrade.</summary>
    Precustomized = 3,

    /// <summary>The element has been upgraded or constructed successfully.</summary>
    Custom = 4,
}

/// <summary>The lifecycle callbacks a <see cref="CustomElementDefinition"/> implements. A reaction is queued only for a callback the definition declares (HTML 4.13.6 "enqueue a custom element callback reaction").</summary>
[Flags]
public enum CustomElementCallbacks
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><c>connectedCallback</c>.</summary>
    Connected = 1,

    /// <summary><c>disconnectedCallback</c>.</summary>
    Disconnected = 2,

    /// <summary><c>adoptedCallback</c>.</summary>
    Adopted = 4,

    /// <summary><c>attributeChangedCallback</c>; queued only for the names in <see cref="CustomElementDefinition.ObservedAttributes"/>.</summary>
    AttributeChanged = 8,

    /// <summary><c>formAssociatedCallback</c>.</summary>
    FormAssociated = 16,

    /// <summary><c>formResetCallback</c>.</summary>
    FormReset = 32,

    /// <summary><c>formDisabledCallback</c>.</summary>
    FormDisabled = 64,

    /// <summary><c>formStateRestoreCallback</c>.</summary>
    FormStateRestore = 128,

    /// <summary><c>connectedMoveCallback</c>.</summary>
    ConnectedMove = 256,
}

/// <summary>
/// A custom element definition (HTML 4.13.3 "custom element definition"): the host's description of one custom element class. The host derives
/// from it, supplies the data the specification reads from the class when it is defined, and implements the constructor and the lifecycle
/// callbacks. <see cref="CustomElementRegistry.Define"/> reads the data once; changing a property later has no effect.
/// </summary>
/// <remarks>
/// A script runtime implements <see cref="Construct"/> by running the class's constructor, which in turn calls
/// <see cref="CustomElementRegistry.ConstructHtmlElement"/> (the "HTML element constructor" steps). A C# host can derive and do the same, or
/// return an element it made with <see cref="CustomElementRegistry.ConstructHtmlElement"/> directly.
/// </remarks>
public abstract class CustomElementDefinition
{
    private HashSet<string>? _observed;
    private CustomElementCallbacks _callbacks;
    private bool _disableInternals;
    private bool _disableShadow;
    private bool _formAssociated;
    private object _identity = null!;
    internal CustomElementRegistry? Registry;
    internal readonly List<int> ConstructionStack = [];

    /// <summary>Creates a definition for an autonomous custom element (<paramref name="extends"/> null) or a customized built-in element.</summary>
    /// <param name="name">The name the element is defined with: the tag name of an autonomous element, the <c>is</c> value of a customized built-in. Checked by <see cref="CustomElementRegistry.Define"/>.</param>
    /// <param name="extends">The local name of the built-in element a customized built-in extends; null for an autonomous element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    protected CustomElementDefinition(string name, string? extends = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Extends = extends;
        LocalName = extends ?? name;
    }

    /// <summary>The name the element was defined with.</summary>
    public string Name { get; }

    /// <summary>The local name of the built-in element this one extends, or null for an autonomous element.</summary>
    public string? Extends { get; }

    /// <summary>The local name of the elements this definition applies to: <see cref="Extends"/> for a customized built-in, else <see cref="Name"/>.</summary>
    public string LocalName { get; }

    /// <summary>Whether this defines a customized built-in element (the definition's name differs from its local name).</summary>
    public bool IsCustomizedBuiltIn => Extends is not null;

    /// <summary>The registry the definition was defined in; null before <see cref="CustomElementRegistry.Define"/>.</summary>
    public CustomElementRegistry? DefinedIn => Registry;

    /// <summary>The attribute local names whose changes queue <c>attributeChangedCallback</c> (the class's <c>observedAttributes</c>). Default: none.</summary>
    public virtual IReadOnlyCollection<string> ObservedAttributes => [];

    /// <summary>The callbacks the class has. Default: none.</summary>
    public virtual CustomElementCallbacks Callbacks => CustomElementCallbacks.None;

    /// <summary>Whether <c>attachInternals()</c> is disabled for the class (<c>disabledFeatures</c> contains <c>internals</c>). Default false.</summary>
    public virtual bool DisableInternals => false;

    /// <summary>Whether <c>attachShadow()</c> is disabled for the class (<c>disabledFeatures</c> contains <c>shadow</c>). Default false.</summary>
    public virtual bool DisableShadow => false;

    /// <summary>Whether the class is a form-associated custom element (<c>static formAssociated</c> is true). Default false.</summary>
    public virtual bool FormAssociated => false;

    /// <summary>
    /// The object that stands for the constructor: <see cref="CustomElementRegistry.Define"/> refuses a second definition with the same
    /// identity, and <see cref="CustomElementRegistry.GetName"/> looks a name up by it. Default: the definition itself. A script runtime
    /// returns the constructor function object.
    /// </summary>
    public virtual object ConstructorIdentity => this;

    internal IReadOnlySet<string> Observed => _observed ?? [];

    internal CustomElementCallbacks CapturedCallbacks => _callbacks;

    internal bool CapturedDisableInternals => _disableInternals;

    internal bool CapturedDisableShadow => _disableShadow;

    internal bool CapturedFormAssociated => _formAssociated;

    internal object CapturedIdentity => _identity;

    internal void Capture()
    {
        _observed = [];
        foreach (string s in ObservedAttributes)
        {
            _observed.Add(s);
        }

        _callbacks = Callbacks;
        _disableInternals = DisableInternals;
        _disableShadow = DisableShadow;
        _formAssociated = FormAssociated;
        _identity = ConstructorIdentity;
    }

    /// <summary>
    /// Runs the class's constructor with no arguments (HTML 4.13.5 "construct"), for "create an element" with the synchronous custom elements
    /// flag and for an upgrade, and returns what it returned. The constructor reaches <see cref="CustomElementRegistry.ConstructHtmlElement"/>,
    /// which supplies the element. An exception it throws is reported (or, for an upgrade, makes the element <see cref="CustomElementState.Failed"/>).
    /// </summary>
    /// <param name="document">The document the registry belongs to.</param>
    /// <returns>The constructed element.</returns>
    public abstract MutableNode Construct(MutableDocument document);

    /// <summary><c>connectedCallback</c>: the element was inserted into a connected tree.</summary>
    /// <param name="element">The element.</param>
    public virtual void Connected(MutableNode element)
    {
    }

    /// <summary><c>disconnectedCallback</c>: the element was removed from a connected tree.</summary>
    /// <param name="element">The element.</param>
    public virtual void Disconnected(MutableNode element)
    {
    }

    /// <summary>
    /// <c>connectedMoveCallback</c>: the element was moved within a connected tree by <see cref="MutableNode.MoveBefore"/>. When
    /// <see cref="Callbacks"/> does not include <see cref="CustomElementCallbacks.ConnectedMove"/>, a move queues
    /// <see cref="Disconnected"/> then <see cref="Connected"/> instead.
    /// </summary>
    /// <param name="element">The element.</param>
    public virtual void ConnectedMove(MutableNode element)
    {
    }

    /// <summary><c>adoptedCallback</c>: the element moved to another document. The library cannot adopt between documents yet, so this is never called today.</summary>
    /// <param name="element">The element.</param>
    /// <param name="oldDocument">The document it came from.</param>
    /// <param name="newDocument">The document it is in now.</param>
    public virtual void Adopted(MutableNode element, MutableDocument oldDocument, MutableDocument newDocument)
    {
    }

    /// <summary><c>attributeChangedCallback</c>: an observed attribute was added, changed (also to the same value) or removed.</summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The attribute's local name.</param>
    /// <param name="oldValue">The value before; null when it was added.</param>
    /// <param name="newValue">The value after; null when it was removed.</param>
    /// <param name="ns">The attribute's namespace.</param>
    public virtual void AttributeChanged(MutableNode element, string localName, string? oldValue, string? newValue, AttributeNamespace ns)
    {
    }

    /// <summary>
    /// <c>attributeChangedCallback</c> with the attribute's namespace as a URI, so the namespace of any <c>setAttributeNS</c> attribute reaches the host.
    /// This is the method the library calls. The default maps the URI to <see cref="AttributeNamespace"/> (the XLink, XML and XMLNS namespaces, <see cref="AttributeNamespace.Other"/> for any other) and calls <see cref="AttributeChanged"/>, so a host that overrides only that one keeps working.
    /// </summary>
    /// <param name="element">The element.</param>
    /// <param name="localName">The attribute's local name.</param>
    /// <param name="oldValue">The value before; null when it was added.</param>
    /// <param name="newValue">The value after; null when it was removed.</param>
    /// <param name="namespaceUri">The attribute's namespace URI; null for no namespace.</param>
    public virtual void AttributeChangedNs(MutableNode element, string localName, string? oldValue, string? newValue, string? namespaceUri)
    {
        AttributeNamespace ns = namespaceUri switch
        {
            null => AttributeNamespace.None,
            XmlNames.XLink => AttributeNamespace.XLink,
            XmlNames.Xml => AttributeNamespace.Xml,
            XmlNames.Xmlns => AttributeNamespace.Xmlns,
            _ => AttributeNamespace.Other,
        };
        AttributeChanged(element, localName, oldValue, newValue, ns);
    }

    /// <summary><c>formAssociatedCallback</c>: the element's form owner changed.</summary>
    /// <param name="element">The element.</param>
    /// <param name="form">The new form owner; the null node when it has none.</param>
    public virtual void FormAssociatedCallback(MutableNode element, MutableNode form)
    {
    }

    /// <summary><c>formResetCallback</c>: the form owner was reset.</summary>
    /// <param name="element">The element.</param>
    public virtual void FormReset(MutableNode element)
    {
    }

    /// <summary><c>formDisabledCallback</c>: the element's disabled state changed.</summary>
    /// <param name="element">The element.</param>
    /// <param name="disabled">The new disabled state.</param>
    public virtual void FormDisabled(MutableNode element, bool disabled)
    {
    }

    /// <summary><c>formStateRestoreCallback</c>: the host restores state (autofill, history navigation).</summary>
    /// <param name="element">The element.</param>
    /// <param name="state">The state to restore, as the host stored it.</param>
    /// <param name="mode"><c>restore</c> or <c>autocomplete</c>.</param>
    public virtual void FormStateRestore(MutableNode element, object? state, string mode)
    {
    }
}
