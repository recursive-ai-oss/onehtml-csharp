using System;
using System.Collections;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>The constraint validation flags of a form-associated custom element (HTML 4.10.20.2 <c>ValidityState</c>).</summary>
[Flags]
public enum ValidationProblems
{
    /// <summary>No flag: the element is valid.</summary>
    None = 0,

    /// <summary><c>valueMissing</c>.</summary>
    ValueMissing = 1,

    /// <summary><c>typeMismatch</c>.</summary>
    TypeMismatch = 2,

    /// <summary><c>patternMismatch</c>.</summary>
    PatternMismatch = 4,

    /// <summary><c>tooLong</c>.</summary>
    TooLong = 8,

    /// <summary><c>tooShort</c>.</summary>
    TooShort = 16,

    /// <summary><c>rangeUnderflow</c>.</summary>
    RangeUnderflow = 32,

    /// <summary><c>rangeOverflow</c>.</summary>
    RangeOverflow = 64,

    /// <summary><c>stepMismatch</c>.</summary>
    StepMismatch = 128,

    /// <summary><c>badInput</c>.</summary>
    BadInput = 256,

    /// <summary><c>customError</c>. Not set by <see cref="ElementInternals.SetValidity"/> on its own; a flag set there is kept as given.</summary>
    CustomError = 512,
}

/// <summary>
/// The <c>CustomStateSet</c> of an element (HTML 4.13.7): the names <c>:state(name)</c> matches. A set of strings in insertion order; every
/// change is a change of the document (the next commit rebuilds the snapshot so selectors see it).
/// </summary>
public sealed class CustomStateSet : IReadOnlyCollection<string>
{
    private readonly List<string> _items = [];
    private readonly HashSet<string> _set = new(StringComparer.Ordinal);
    private readonly Action _changed;

    internal CustomStateSet(Action changed)
    {
        _changed = changed;
    }

    /// <summary>The number of states.</summary>
    public int Count => _items.Count;

    /// <summary>Whether <paramref name="state"/> is in the set (exact comparison).</summary>
    /// <param name="state">A state name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    public bool Contains(string state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return _set.Contains(state);
    }

    /// <summary>Adds a state; false when it was already there.</summary>
    /// <param name="state">A state name. Any string is allowed; only identifiers can be matched by <c>:state()</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    public bool Add(string state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_set.Add(state))
        {
            return false;
        }

        _items.Add(state);
        _changed();
        return true;
    }

    /// <summary>Removes a state; false when it was not there.</summary>
    /// <param name="state">A state name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="state"/> is null.</exception>
    public bool Remove(string state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (!_set.Remove(state))
        {
            return false;
        }

        _items.Remove(state);
        _changed();
        return true;
    }

    /// <summary>Removes every state.</summary>
    public void Clear()
    {
        if (_items.Count == 0)
        {
            return;
        }

        _items.Clear();
        _set.Clear();
        _changed();
    }

    /// <summary>Enumerates the states in the order they were added.</summary>
    public IEnumerator<string> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>
/// <c>ElementInternals</c> (HTML 4.13.7): what a custom element's class holds to take part in forms, constraint validation, accessibility
/// defaults and CSS custom states. The library keeps the data and enforces the specification's checks; events (<c>invalid</c>), label and form
/// lookups by the DOM and focusing belong to the host.
/// </summary>
public sealed class ElementInternals
{
    private readonly MutableDocument _doc;
    private readonly int _slot;
    private readonly ulong _key;
    private readonly SortedDictionary<string, string> _aria = new(StringComparer.Ordinal);
    private ValidationProblems _flags;
    private string _message = string.Empty;
    private MutableNode _anchor;

    internal ElementInternals(MutableDocument doc, int slot, ulong key)
    {
        _doc = doc;
        _slot = slot;
        _key = key;
        States = new CustomStateSet(() => doc.CeStateSetChanged(slot));
    }

    /// <summary>The element the internals belong to.</summary>
    public MutableNode Element => _doc.HandleOfKey(_key);

    /// <summary>The element's custom states, for <c>:state()</c>.</summary>
    public CustomStateSet States { get; }

    /// <summary>
    /// <c>ElementInternals.shadowRoot</c> (HTML 4.13.7): the element's shadow root, closed or open, when the element attached it itself while it was being
    /// constructed or custom, or the parser made it from a declarative template; the null node otherwise.
    /// </summary>
    public MutableNode ShadowRoot => _doc.CeInternalsShadowRoot(_slot);

    /// <summary>The submission value set by <see cref="SetFormValue"/>; null for "no value". Opaque to the library (a string, a file or form data in a browser).</summary>
    public object? FormValue { get; private set; }

    /// <summary>The state set by <see cref="SetFormValue"/>: what the host stores for restoring the control. Opaque to the library.</summary>
    public object? FormState { get; private set; }

    /// <summary>
    /// The element's role from <c>ElementInternals.role</c> and the <c>aria-*</c> defaults it set: a name-to-value map of the reflected
    /// attributes (<c>role</c>, <c>ariaLabel</c> as <c>aria-label</c>, and so on). The library only stores them; the attributes on the element win
    /// when the accessibility tree reads them (WAI-ARIA 1.2, default semantics).
    /// </summary>
    public IReadOnlyDictionary<string, string> AriaDefaults => _aria;

    /// <summary>Whether the element is form-associated (its definition says so).</summary>
    public bool IsFormAssociated => _doc.CeIsFormAssociated(_slot);

    /// <summary>The validity flags set by <see cref="SetValidity"/>. Throws when the element is not form-associated.</summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated.</exception>
    public ValidationProblems Validity
    {
        get
        {
            RequireFace();
            return _flags;
        }
    }

    /// <summary>True when no validity flag is set. Throws when the element is not form-associated.</summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated.</exception>
    public bool IsValid => Validity == ValidationProblems.None;

    /// <summary>The validation message set by <see cref="SetValidity"/>; empty when the element is valid.</summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated.</exception>
    public string ValidationMessage
    {
        get
        {
            RequireFace();
            return _message;
        }
    }

    /// <summary>The anchor element validation UI should point at; the null node when none was given.</summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated.</exception>
    public MutableNode ValidationAnchor
    {
        get
        {
            RequireFace();
            return _anchor;
        }
    }

    /// <summary>
    /// Whether the element is a candidate for constraint validation (HTML 4.10.20.3): a form-associated custom element that is not
    /// disabled (by its own <c>disabled</c> attribute or a disabled <c>fieldset</c>), has no <c>readonly</c> attribute and has no
    /// <c>datalist</c> ancestor.
    /// </summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated.</exception>
    public bool WillValidate
    {
        get
        {
            RequireFace();
            return _doc.CeWillValidate(_slot);
        }
    }

    /// <summary>The element's form owner (HTML 4.10.18.3), or the null node. Throws when the element is not form-associated.</summary>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated.</exception>
    public MutableNode Form
    {
        get
        {
            RequireFace();
            return _doc.CeFormOwnerHandle(_slot);
        }
    }

    /// <summary>
    /// <c>setFormValue()</c> (HTML 4.13.7): sets the submission value and, when <paramref name="state"/> is given, the state; with only
    /// <paramref name="value"/>, the state is the value as well.
    /// </summary>
    /// <param name="value">The value; null for "no value".</param>
    /// <param name="state">The state; the value when omitted.</param>
    /// <param name="stateGiven">True when the caller passed a state, even a null one.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated.</exception>
    public void SetFormValue(object? value, object? state = null, bool stateGiven = false)
    {
        RequireFace();
        FormValue = value;
        FormState = stateGiven ? state : value;
    }

    /// <summary>
    /// <c>setValidity()</c> (HTML 4.13.7), in the specification's order of checks. Line breaks in the message are normalized to U+000A.
    /// </summary>
    /// <param name="flags">The flags; <see cref="ValidationProblems.None"/> makes the element valid and clears the message and anchor.</param>
    /// <param name="message">The message; required (non-empty) when a flag is set.</param>
    /// <param name="anchor">An element in the shadow-including subtree of this element to anchor validation UI to; the null node for none.</param>
    /// <exception cref="DomException"><see cref="DomExceptionKind.NotSupportedError"/> when the element is not form-associated; <see cref="DomExceptionKind.TypeError"/> when a flag is set and the message is empty, or the anchor is not an HTML element; <see cref="DomExceptionKind.NotFoundError"/> when the anchor is not a shadow-including descendant of the element.</exception>
    public void SetValidity(ValidationProblems flags, string? message = null, MutableNode anchor = default)
    {
        RequireFace();
        if (flags != ValidationProblems.None && string.IsNullOrEmpty(message))
        {
            throw new DomException(DomExceptionKind.TypeError, "A validity flag needs a non-empty message.");
        }

        if (!anchor.IsNull)
        {
            _doc.CeCheckAnchor(_slot, anchor);
        }

        if (flags == ValidationProblems.None)
        {
            _flags = ValidationProblems.None;
            _message = string.Empty;
            _anchor = default;
            _doc.CeSetFaceValid(_slot, true);
            return;
        }

        _flags = flags;
        _message = NormalizeNewlines(message!);
        _anchor = anchor;
        _doc.CeSetFaceValid(_slot, false);
    }

    /// <summary>Sets or removes (null value) one reflected ARIA default: <c>role</c> or an <c>aria-*</c> name.</summary>
    /// <param name="name">The attribute name, such as <c>role</c> or <c>aria-label</c>.</param>
    /// <param name="value">The value; null removes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public void SetAriaDefault(string name, string? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (value is null)
        {
            _aria.Remove(name);
        }
        else
        {
            _aria[name] = value;
        }

        _doc.CeStateSetChanged(_slot);
    }

    private void RequireFace()
    {
        if (!_doc.CeIsFormAssociated(_slot))
        {
            throw new DomException(DomExceptionKind.NotSupportedError, "The element is not a form-associated custom element.");
        }
    }

    private static string NormalizeNewlines(string s)
    {
        if (s.IndexOf('\r', StringComparison.Ordinal) < 0)
        {
            return s;
        }

        return s.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
    }
}
