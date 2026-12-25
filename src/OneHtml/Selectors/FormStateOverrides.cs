using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>The form state a user or a script can change after the document was parsed.</summary>
public enum FormStateKind : byte
{
    /// <summary>Checkedness of a checkbox or radio button, and selectedness of an <c>option</c> (<c>:checked</c>).</summary>
    Checked = 0,

    /// <summary>The disabled state a <c>disabled</c> attribute gives a control, <c>fieldset</c>, <c>optgroup</c> or <c>option</c> (<c>:disabled</c>, <c>:enabled</c>).</summary>
    Disabled = 1,

    /// <summary>The <c>indeterminate</c> state of a checkbox (<c>:indeterminate</c>).</summary>
    Indeterminate = 2,

    /// <summary>
    /// The constraint validity of a control, <c>form</c> or <c>fieldset</c> as the host computed it (HTML 4.10.20): true is valid, false is invalid.
    /// Constraint validation itself (custom validity, script-set values) is the host's; without an override the attribute-based approximation answers
    /// (<c>:valid</c>, <c>:invalid</c>, <c>:user-valid</c>, <c>:user-invalid</c>).
    /// </summary>
    Valid = 3,

    /// <summary>
    /// The user-interacted flag of a control (Selectors 4 6.3: the user has edited the control, or tried to submit its form). True lets
    /// <c>:user-valid</c> and <c>:user-invalid</c> match according to the control's validity.
    /// </summary>
    UserInteracted = 4,

    /// <summary>The popover showing state of an element with a <c>popover</c> attribute, or a <c>dialog</c> shown as a popover (<c>:popover-open</c>); fed by the host.</summary>
    PopoverOpen = 5,

    /// <summary>
    /// Whether an element is in the top layer as a modal (a <c>dialog</c> shown with <c>showModal()</c>) for <c>:modal</c>; fed by the host. A fullscreen
    /// element matches <c>:modal</c> through <see cref="Fullscreen"/>.
    /// </summary>
    Modal = 6,

    /// <summary>
    /// The value of an <c>input</c> or <c>textarea</c> after a user or a script set it (HTML 4.10.5.4, the dirty value flag): the string replaces what the
    /// <c>value</c> attribute (or a <c>textarea</c>'s text) says. Carried as text (<see cref="FormStateChange.Text"/>, <see cref="FormStateOverrides.GetValue"/>);
    /// the <see cref="bool"/> channel only says whether a value is set. <c>:placeholder-shown</c>, <c>:in-range</c>, <c>:out-of-range</c>, <c>:valid</c> and
    /// <c>:invalid</c> and the accessibility tree's value read it.
    /// </summary>
    Value = 7,

    /// <summary>Host state of a media element for <c>:playing</c> (Selectors 4, resource states): true when the element is in the state; fed by the host, which owns the media clock.</summary>
    Playing = 8,

    /// <summary>Host state of a media element for <c>:paused</c> (Selectors 4, resource states): true when the element is in the state; fed by the host, which owns the media clock.</summary>
    Paused = 9,

    /// <summary>Host state of a media element for <c>:seeking</c> (Selectors 4, resource states): true when the element is in the state; fed by the host, which owns the media clock.</summary>
    Seeking = 10,

    /// <summary>Host state of a media element for <c>:buffering</c> (Selectors 4, resource states): true when the element is in the state; fed by the host, which owns the media clock.</summary>
    Buffering = 11,

    /// <summary>Host state of a media element for <c>:stalled</c> (Selectors 4, resource states): true when the element is in the state; fed by the host, which owns the media clock.</summary>
    Stalled = 12,

    /// <summary>Host state of a media element for <c>:muted</c> (Selectors 4, resource states): true when the element is in the state; fed by the host, which owns the media clock.</summary>
    Muted = 13,

    /// <summary>Host state of a media element for <c>:volume-locked</c> (Selectors 4, resource states): true when the element is in the state; fed by the host, which owns the media clock.</summary>
    VolumeLocked = 14,

    /// <summary>
    /// Whether the picker or popup of an element is open, for <c>:open</c> (Selectors 4, HTML): a <c>select</c> or an <c>input</c> whose picker the host shows. An element that
    /// has a value here uses it in place of its <c>open</c> attribute, so a host can also close a <c>details</c> or <c>dialog</c> in style without touching the attribute.
    /// </summary>
    Open = 15,

    /// <summary>
    /// The fullscreen flag of an element (Fullscreen Standard) for <c>:fullscreen</c>, <c>:-webkit-full-screen</c> and <c>:modal</c>; fed by the host, which keeps the
    /// order of the fullscreen elements itself. Any number of elements can have it. There is no attribute behind it, so <see langword="false"/> is the same as
    /// <see langword="null"/> and reads back as <see langword="null"/>. A <see cref="Mutation.MutableDocument"/> ends it when the element or an ancestor is removed.
    /// </summary>
    Fullscreen = 16,
}

/// <summary>
/// One change to the form state of one element, for <see cref="FormStateOverrides.With(ReadOnlySpan{FormStateChange})"/> and
/// <see cref="Css.LiveDocumentStyles.ApplyFormState"/>. A value type, so building a span of them allocates nothing.
/// </summary>
public readonly struct FormStateChange
{
    /// <summary>Makes a change.</summary>
    /// <param name="element">The element.</param>
    /// <param name="kind">Which state.</param>
    /// <param name="value">The new value; <see langword="null"/> removes the override, so the element reads its attributes again.</param>
    /// <exception cref="ArgumentException"><paramref name="kind"/> is <see cref="FormStateKind.Value"/> and <paramref name="value"/> is not null (a value is text: use <see cref="InputValue"/>).</exception>
    public FormStateChange(Node element, FormStateKind kind, bool? value)
    {
        if (kind == FormStateKind.Value && value is not null)
        {
            throw new ArgumentException("A value is text: use FormStateChange.InputValue.", nameof(value));
        }

        Element = element;
        Kind = kind;
        Value = value;
        Text = null;
    }

    private FormStateChange(Node element, string? text)
    {
        Element = element;
        Kind = FormStateKind.Value;
        Value = null;
        Text = text;
    }

    /// <summary>The text of a <see cref="FormStateKind.Value"/> change; <see langword="null"/> for any other kind, and for a value change that removes the override.</summary>
    public string? Text { get; }

    /// <summary>Sets the value of an <c>input</c> or <c>textarea</c> as a user or script left it (the dirty value flag set).</summary>
    /// <param name="element">The element.</param>
    /// <param name="text">The value, or <see langword="null"/> to read the attributes (or the text of a <c>textarea</c>) again.</param>
    public static FormStateChange InputValue(Node element, string? text) => new(element, text);

    /// <summary>The element whose state changes.</summary>
    public Node Element { get; }

    /// <summary>Which state.</summary>
    public FormStateKind Kind { get; }

    /// <summary>The new value, or <see langword="null"/> for "read the attributes".</summary>
    public bool? Value { get; }

    /// <summary>Sets checkedness (or an option's selectedness).</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The value, or <see langword="null"/> to read the attributes.</param>
    public static FormStateChange Checked(Node element, bool? value) => new(element, FormStateKind.Checked, value);

    /// <summary>Sets the disabled state.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The value, or <see langword="null"/> to read the attributes.</param>
    public static FormStateChange Disabled(Node element, bool? value) => new(element, FormStateKind.Disabled, value);

    /// <summary>Sets the indeterminate state of a checkbox.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The value, or <see langword="null"/> to read the attributes (not indeterminate).</param>
    public static FormStateChange Indeterminate(Node element, bool? value) => new(element, FormStateKind.Indeterminate, value);

    /// <summary>Sets the constraint validity the host computed for a control, form or fieldset.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True for valid, false for invalid, or <see langword="null"/> to use the attribute-based approximation.</param>
    public static FormStateChange Valid(Node element, bool? value) => new(element, FormStateKind.Valid, value);

    /// <summary>Sets the user-interacted flag of a control.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The flag, or <see langword="null"/> for false.</param>
    public static FormStateChange UserInteracted(Node element, bool? value) => new(element, FormStateKind.UserInteracted, value);

    /// <summary>Sets whether a popover is showing.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The state, or <see langword="null"/> for not showing.</param>
    public static FormStateChange PopoverOpen(Node element, bool? value) => new(element, FormStateKind.PopoverOpen, value);

    /// <summary>Sets whether an element is a modal in the top layer.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">The state, or <see langword="null"/> for not modal.</param>
    public static FormStateChange Modal(Node element, bool? value) => new(element, FormStateKind.Modal, value);

    /// <summary>Sets the host state behind <c>:playing</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange Playing(Node element, bool? value) => new(element, FormStateKind.Playing, value);

    /// <summary>Sets the host state behind <c>:paused</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange Paused(Node element, bool? value) => new(element, FormStateKind.Paused, value);

    /// <summary>Sets the host state behind <c>:seeking</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange Seeking(Node element, bool? value) => new(element, FormStateKind.Seeking, value);

    /// <summary>Sets the host state behind <c>:buffering</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange Buffering(Node element, bool? value) => new(element, FormStateKind.Buffering, value);

    /// <summary>Sets the host state behind <c>:stalled</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange Stalled(Node element, bool? value) => new(element, FormStateKind.Stalled, value);

    /// <summary>Sets the host state behind <c>:muted</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange Muted(Node element, bool? value) => new(element, FormStateKind.Muted, value);

    /// <summary>Sets the host state behind <c>:volume-locked</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange VolumeLocked(Node element, bool? value) => new(element, FormStateKind.VolumeLocked, value);

    /// <summary>Sets the host state behind <c>:open</c>.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is in the state, or <see langword="null"/> for not.</param>
    public static FormStateChange Open(Node element, bool? value) => new(element, FormStateKind.Open, value);

    /// <summary>Sets whether an element's fullscreen flag is set.</summary>
    /// <param name="element">The element.</param>
    /// <param name="value">True when the element is fullscreen; <see langword="null"/> or <see langword="false"/> when it is not.</param>
    public static FormStateChange Fullscreen(Node element, bool? value) => new(element, FormStateKind.Fullscreen, value);
}

/// <summary>
/// Form state that differs from what the document's attributes say: a checkbox the user ticked, a control a script disabled, a
/// tri-state checkbox. Any number of elements can carry overrides. The object is immutable and belongs to one document; make a variant with
/// <c>With…</c>, put it in a <see cref="Css.StyleContext"/> (or an <see cref="InteractionState"/>) and every selector that reads form
/// state sees it. Without an override an element reads its attributes, as before.
/// </summary>
/// <remarks>
/// <para>
/// What an override means (HTML Standard 4.16.3, 4.10.5.1.15, 4.10.7): <see cref="FormStateKind.Checked"/> replaces the checkedness of an
/// <c>input</c> of type checkbox or radio, and the selectedness of an <c>option</c>, that the <c>checked</c> and <c>selected</c> attributes
/// would give (what <c>input.checked = …</c> and <c>option.selected = …</c> do); <see cref="FormStateKind.Disabled"/> replaces the presence of
/// the <c>disabled</c> attribute on a control, <c>fieldset</c>, <c>optgroup</c> or <c>option</c>; <see cref="FormStateKind.Indeterminate"/> sets the
/// <c>indeterminate</c> property of a checkbox. An override on any other kind of element is accepted and has no effect.
/// </para>
/// <para>
/// Overrides are literal: they do not do what a browser's script and user-interface layer does around them. Checking a radio button does not
/// uncheck the others of its group, and selecting an option does not deselect the others of a single-choice <c>select</c>; state each element
/// that changed.
/// </para>
/// <para>
/// Related state follows from the overrides because the pseudo-classes read it: <c>:enabled</c> is the complement of <c>:disabled</c>; a
/// disabled <c>fieldset</c> disables the controls in it (except in its first <c>legend</c>) and a disabled <c>optgroup</c> its options;
/// <c>:read-only</c> and <c>:read-write</c> follow disabledness; a radio button is <c>:indeterminate</c> when no member of its named group is
/// checked (its own checkedness when it has no name). Not following: <c>:default</c> (it reads content attributes), <c>:required</c>,
/// <c>:optional</c>, <c>:placeholder-shown</c>, <c>:in-range</c> and <c>:out-of-range</c>, which keep reading attributes (script-set values
/// and custom validity are not modelled). <c>:valid</c> and <c>:invalid</c> read attributes too unless the host states a validity with
/// <see cref="FormStateKind.Valid"/>; <c>:user-valid</c> and <c>:user-invalid</c> also need <see cref="FormStateKind.UserInteracted"/>; <c>:popover-open</c>
/// and <c>:modal</c> read <see cref="FormStateKind.PopoverOpen"/> and <see cref="FormStateKind.Modal"/>, and <c>:fullscreen</c> (and <c>:modal</c>)
/// <see cref="FormStateKind.Fullscreen"/>.
/// </para>
/// </remarks>
public sealed class FormStateOverrides : IEquatable<FormStateOverrides>
{
    private const int CheckedShift = 0;
    private const int DisabledShift = 2;
    private const int IndeterminateShift = 4;
    private const int ValidShift = 6;
    private const int UserInteractedShift = 8;
    private const int PopoverOpenShift = 10;
    private const int ModalShift = 12;
    private const int ValueShift = 14;
    // A value is only ever set or not, so it needs one of its two bits; the fullscreen flag, which has nothing to be false against, takes the other.
    private const int FullscreenShift = 15;
    private const int PlayingShift = 16;
    private const int PausedShift = 18;
    private const int SeekingShift = 20;
    private const int BufferingShift = 22;
    private const int StalledShift = 24;
    private const int MutedShift = 26;
    private const int VolumeLockedShift = 28;
    private const int OpenShift = 30;

    /// <summary>No overrides.</summary>
    public static FormStateOverrides Empty { get; } = new(null, null);

    private readonly Document? _doc;
    private readonly Dictionary<int, uint>? _sparse;
    private readonly Css.NodeSlots<uint>? _dense;
    private Dictionary<int, string>? _text;

    // The elements with the fullscreen flag, and (built when first asked for) the shadow hosts whose shadow trees hold one.
    private HashSet<int>? _fullscreen;
    private HashSet<int>? _fullscreenHosts;

    // What GroupDelta answers from, by radio group: built when first asked for, because it needs the tables of the whole tree, which most
    // pages never need, and kept up to date from then on.
    private Dictionary<int, int>? _delta;
    private int _count;

    private FormStateOverrides(Document? doc, Dictionary<int, uint>? sparse)
    {
        _doc = doc;
        _sparse = sparse;
    }

    // The live styles keep a mutable instance with arrays indexed by node, so a change costs no allocation and a read is an array load.
    private FormStateOverrides(Document doc)
    {
        _doc = doc;
        _dense = new Css.NodeSlots<uint>(doc.NodeCount);
    }

    /// <summary>True when no element has an override.</summary>
    public bool IsEmpty => _count == 0;

    /// <summary>The number of elements that have at least one override.</summary>
    public int Count => _count;

    /// <summary>The checkedness override of an element, or <see langword="null"/> when it reads its attributes.</summary>
    /// <param name="element">The element.</param>
    public bool? GetChecked(Node element) => Decode(Read(element), CheckedShift);

    /// <summary>The disabled override of an element, or <see langword="null"/> when it reads its attributes.</summary>
    /// <param name="element">The element.</param>
    public bool? GetDisabled(Node element) => Decode(Read(element), DisabledShift);

    /// <summary>The indeterminate override of an element, or <see langword="null"/> when it reads its attributes.</summary>
    /// <param name="element">The element.</param>
    public bool? GetIndeterminate(Node element) => Decode(Read(element), IndeterminateShift);

    /// <summary>The host-computed validity override of an element, or <see langword="null"/> when it reads its attributes.</summary>
    /// <param name="element">The element.</param>
    public bool? GetValid(Node element) => Decode(Read(element), ValidShift);

    /// <summary>The user-interacted flag of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetUserInteracted(Node element) => Decode(Read(element), UserInteractedShift);

    /// <summary>The popover-open state of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetPopoverOpen(Node element) => Decode(Read(element), PopoverOpenShift);


    /// <summary>The host state behind <c>:playing</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetPlaying(Node element) => Decode(Read(element), PlayingShift);

    /// <summary>These overrides with the host state behind <c>:playing</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithPlaying(Node element, bool? value) => With(FormStateChange.Playing(element, value));

    /// <summary>The host state behind <c>:paused</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetPaused(Node element) => Decode(Read(element), PausedShift);

    /// <summary>These overrides with the host state behind <c>:paused</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithPaused(Node element, bool? value) => With(FormStateChange.Paused(element, value));

    /// <summary>The host state behind <c>:seeking</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetSeeking(Node element) => Decode(Read(element), SeekingShift);

    /// <summary>These overrides with the host state behind <c>:seeking</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithSeeking(Node element, bool? value) => With(FormStateChange.Seeking(element, value));

    /// <summary>The host state behind <c>:buffering</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetBuffering(Node element) => Decode(Read(element), BufferingShift);

    /// <summary>These overrides with the host state behind <c>:buffering</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithBuffering(Node element, bool? value) => With(FormStateChange.Buffering(element, value));

    /// <summary>The host state behind <c>:stalled</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetStalled(Node element) => Decode(Read(element), StalledShift);

    /// <summary>These overrides with the host state behind <c>:stalled</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithStalled(Node element, bool? value) => With(FormStateChange.Stalled(element, value));

    /// <summary>The host state behind <c>:muted</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetMuted(Node element) => Decode(Read(element), MutedShift);

    /// <summary>These overrides with the host state behind <c>:muted</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithMuted(Node element, bool? value) => With(FormStateChange.Muted(element, value));

    /// <summary>The host state behind <c>:volume-locked</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetVolumeLocked(Node element) => Decode(Read(element), VolumeLockedShift);

    /// <summary>These overrides with the host state behind <c>:volume-locked</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithVolumeLocked(Node element, bool? value) => With(FormStateChange.VolumeLocked(element, value));

    /// <summary>The host state behind <c>:open</c> of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetOpen(Node element) => Decode(Read(element), OpenShift);

    /// <summary>These overrides with the host state behind <c>:open</c> of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithOpen(Node element, bool? value) => With(FormStateChange.Open(element, value));

    /// <summary>Whether the fullscreen flag of an element is set: <see langword="true"/>, or <see langword="null"/> when it is not.</summary>
    /// <param name="element">The element.</param>
    public bool? GetFullscreen(Node element) => Decode(Read(element), FormStateKind.Fullscreen);

    /// <summary>These overrides with the fullscreen flag of one element changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">True when the element is fullscreen; <see langword="null"/> or <see langword="false"/> when it is not.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithFullscreen(Node element, bool? value) => With(FormStateChange.Fullscreen(element, value));

    /// <summary>The modal state of an element, or <see langword="null"/> when not set.</summary>
    /// <param name="element">The element.</param>
    public bool? GetModal(Node element) => Decode(Read(element), ModalShift);

    /// <summary>
    /// The elements whose form state differs between these overrides and <paramref name="other"/>, in document order: an element that has an override in one
    /// and not the other, or whose state or value differs. Both belong to the same document (an empty one belongs to any).
    /// </summary>
    /// <param name="other">The overrides to compare with.</param>
    /// <returns>The differing elements of the document, or an empty list.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is null.</exception>
    /// <exception cref="ArgumentException">The two belong to different documents.</exception>
    public IReadOnlyList<Node> GetDifferences(FormStateOverrides other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Document? doc = _count > 0 ? _doc : other._doc;
        if (_count > 0 && other._count > 0 && !ReferenceEquals(_doc, other._doc))
        {
            throw new ArgumentException("The overrides belong to different documents.", nameof(other));
        }

        var indices = new SortedSet<int>();
        foreach ((int index, uint flags) in Entries())
        {
            if (other.Get(index) != flags || !string.Equals(TextOf(index), other.TextOf(index), StringComparison.Ordinal))
            {
                indices.Add(index);
            }
        }

        foreach ((int index, uint flags) in other.Entries())
        {
            if (Get(index) != flags || !string.Equals(TextOf(index), other.TextOf(index), StringComparison.Ordinal))
            {
                indices.Add(index);
            }
        }

        var result = new List<Node>(indices.Count);
        foreach (int i in indices)
        {
            result.Add(new Node(doc!, i));
        }

        return result;
    }

    /// <summary>The value a user or script set on an <c>input</c> or <c>textarea</c> (the dirty value flag), or <see langword="null"/> when the attributes apply.</summary>
    /// <param name="element">An element of the document these overrides belong to.</param>
    /// <exception cref="ArgumentException">The node is not an element.</exception>
    public string? GetValue(Node element) => Read(element) == 0 ? null : TextOf(element.Index);

    /// <summary>These overrides with one checkedness changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The value, or <see langword="null"/> to remove the override.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithChecked(Node element, bool? value) => With(FormStateChange.Checked(element, value));

    /// <summary>These overrides with one disabled state changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The value, or <see langword="null"/> to remove the override.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithDisabled(Node element, bool? value) => With(FormStateChange.Disabled(element, value));

    /// <summary>These overrides with one indeterminate state changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The value, or <see langword="null"/> to remove the override.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithIndeterminate(Node element, bool? value) => With(FormStateChange.Indeterminate(element, value));

    /// <summary>These overrides with one host-computed validity changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">True for valid, false for invalid, or <see langword="null"/> to remove the override.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithValid(Node element, bool? value) => With(FormStateChange.Valid(element, value));

    /// <summary>These overrides with one user-interacted flag changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The flag, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithUserInteracted(Node element, bool? value) => With(FormStateChange.UserInteracted(element, value));

    /// <summary>These overrides with one popover-open state changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithPopoverOpen(Node element, bool? value) => With(FormStateChange.PopoverOpen(element, value));

    /// <summary>These overrides with one modal state changed.</summary>
    /// <param name="element">An element of the document the overrides belong to (any element when they are empty).</param>
    /// <param name="value">The state, or <see langword="null"/> to remove it.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides WithModal(Node element, bool? value) => With(FormStateChange.Modal(element, value));

    /// <summary>These overrides with the value of an <c>input</c> or <c>textarea</c> set.</summary>
    /// <param name="element">The element.</param>
    /// <param name="text">The value, or <see langword="null"/> to read the attributes again.</param>
    /// <returns>A new instance.</returns>
    public FormStateOverrides WithValue(Node element, string? text) => With(FormStateChange.InputValue(element, text));

    /// <summary>These overrides with one change applied.</summary>
    /// <param name="change">The change.</param>
    /// <exception cref="ArgumentException">The node is not an element, or belongs to another document.</exception>
    public FormStateOverrides With(FormStateChange change) => With([change]);

    /// <summary>These overrides with several changes applied in order (a later change to the same element and state wins). One copy for all of them.</summary>
    /// <param name="changes">The changes.</param>
    /// <exception cref="ArgumentException">A node is not an element, or belongs to another document.</exception>
    public FormStateOverrides With(ReadOnlySpan<FormStateChange> changes)
    {
        Document? doc = _doc;
        foreach (FormStateChange c in changes)
        {
            Check(c.Element, ref doc);
        }

        if (doc is null)
        {
            return this;
        }

        var copy = new FormStateOverrides(doc, _sparse is null ? [] : new Dictionary<int, uint>(_sparse));
        copy._count = _count;
        if (_fullscreen is not null)
        {
            copy._fullscreen = new HashSet<int>(_fullscreen);
        }

        if (_text is not null)
        {
            copy._text = new Dictionary<int, string>(_text);
        }

        foreach (FormStateChange c in changes)
        {
            if (c.Kind == FormStateKind.Value)
            {
                copy.SetText(c.Element.Index, c.Text);
            }
            else
            {
                copy.Set(c.Element.Index, c.Kind, c.Value);
            }
        }

        return copy._count == 0 ? Empty : copy;
    }

    /// <inheritdoc />
    public bool Equals(FormStateOverrides? other)
    {
        if (ReferenceEquals(this, other))
        {
            return true;
        }

        if (other is null || _count != other._count)
        {
            return false;
        }

        if (_count == 0)
        {
            return true;
        }

        if (!ReferenceEquals(_doc, other._doc))
        {
            return false;
        }

        foreach ((int index, uint flags) in Entries())
        {
            if (other.Get(index) != flags || !string.Equals(TextOf(index), other.TextOf(index), StringComparison.Ordinal))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as FormStateOverrides);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        int h = _count;
        foreach ((int index, uint flags) in Entries())
        {
            h += unchecked(index * 31 + (int)flags);
        }

        return h;
    }

    // ---- internals ----

    // Whether flags that differ (the exclusive or of two) include the disabled state, or one that puts a box in the top layer or takes it out.
    internal static bool ChangesDisabled(uint bits) => (bits & (3u << DisabledShift)) != 0;

    internal static bool ChangesTopLayer(uint bits) => (bits & ((3u << PopoverOpenShift) | (3u << ModalShift) | (1u << FullscreenShift))) != 0;

    internal static FormStateOverrides CreateLive(Document doc) => new(doc);

    internal uint Get(int index)
    {
        if (_dense is not null)
        {
            return (uint)index < (uint)_dense.Length ? _dense[index] : (uint)0;
        }

        return _sparse is not null && _sparse.TryGetValue(index, out uint f) ? f : (uint)0;
    }

    internal static bool? CheckedOf(uint flags) => Decode(flags, CheckedShift);

    internal static bool? DisabledOf(uint flags) => Decode(flags, DisabledShift);

    internal static bool? IndeterminateOf(uint flags) => Decode(flags, IndeterminateShift);

    internal static bool? ValidOf(uint flags) => Decode(flags, ValidShift);

    internal static bool? UserInteractedOf(uint flags) => Decode(flags, UserInteractedShift);

    internal static bool? PopoverOpenOf(uint flags) => Decode(flags, PopoverOpenShift);

    internal static bool? ModalOf(uint flags) => Decode(flags, ModalShift);

    internal static bool? HasValueOf(uint flags) => Decode(flags, FormStateKind.Value);

    internal static bool FullscreenOf(uint flags) => (flags & (1u << FullscreenShift)) != 0;

    internal static bool InTopLayer(uint flags) => PopoverOpenOf(flags) is true || ModalOf(flags) is true || FullscreenOf(flags);

    internal static bool? OpenOf(uint flags) => Decode(flags, OpenShift);

    internal static bool? StateOf(uint flags, FormStateKind kind) => Decode(flags, kind);

    /// <summary>One state out of an element's packed flags.</summary>
    internal static bool? Decode(uint flags, FormStateKind kind) => kind switch
    {
        FormStateKind.Value or FormStateKind.Fullscreen => ((flags >> ShiftOf(kind)) & 1) != 0 ? true : null,
        _ => Decode(flags, ShiftOf(kind)),
    };

    /// <summary>The packed flags with one state changed.</summary>
    internal static uint Encode(uint flags, FormStateKind kind, bool? value)
    {
        int shift = ShiftOf(kind);
        if (kind is FormStateKind.Value or FormStateKind.Fullscreen)
        {
            return (flags & ~(1u << shift)) | ((value is true ? 1u : 0u) << shift);
        }

        uint v = value is null ? 0u : value.Value ? 1u : 2u;
        return (flags & ~(3u << shift)) | (v << shift);
    }

    /// <summary>True when an element has the fullscreen flag.</summary>
    internal bool HasFullscreen => _fullscreen is { Count: > 0 };

    /// <summary>The elements with the fullscreen flag, in no defined order; null or empty when there is none.</summary>
    internal IReadOnlyCollection<int>? FullscreenElements => _fullscreen;

    /// <summary>
    /// Whether <c>:fullscreen</c> matches (Fullscreen Standard): the element's flag is set, or it is a shadow host with such an element in its shadow tree, at
    /// any depth of nested trees. The standard asks that of the topmost fullscreen element only; the order of the elements is the host's, so every one counts.
    /// </summary>
    internal bool MatchesFullscreen(Node element)
    {
        if (_fullscreen is not { Count: > 0 })
        {
            return false;
        }

        int index = element.Index;
        if (FullscreenOf(Get(index)))
        {
            return true;
        }

        Arena a = element.Document!.Arena;
        int root = a.Aux[index];
        return root >= 0 && root < a.Kind.Length && a.Kind[root] == (byte)NodeKind.ShadowRoot && FullscreenHosts(element.Document!).Contains(index);
    }

    /// <summary>The shadow hosts above the fullscreen elements. Built once and kept until the elements (or, on a mutable document, the tree) change.</summary>
    internal HashSet<int> FullscreenHosts(Document doc)
    {
        if (_fullscreenHosts is { } known)
        {
            return known;
        }

        var hosts = new HashSet<int>();
        if (_fullscreen is not null)
        {
            // A node seen once has had everything above it walked, so the walks together are linear.
            var seen = new HashSet<int>();
            var above = new List<int>();
            foreach (int element in _fullscreen)
            {
                above.Clear();
                AddHostsAbove(doc.Arena, element, above, seen);
                hosts.UnionWith(above);
            }
        }

        return _fullscreenHosts = hosts;
    }

    /// <summary>Appends the shadow hosts of the trees an element is in, innermost first.</summary>
    internal static void AddHostsAbove(Arena a, int index, List<int> into, HashSet<int>? seen = null)
    {
        for (int i = index, guard = 0; i >= 0 && guard < 1 << 20 && (seen is null || seen.Add(i)); guard++)
        {
            int p = a.Parent[i];
            if (p >= 0 && a.Kind[p] == (byte)NodeKind.ShadowRoot)
            {
                i = a.Aux[p];
                if (i >= 0)
                {
                    into.Add(i);
                }
            }
            else
            {
                i = p;
            }
        }
    }

    /// <summary>Drops what was worked out from the tree, which has changed.</summary>
    internal void ForgetTreeFacts()
    {
        _fullscreenHosts = null;
        _delta = null;
    }

    /// <summary>The text of the value override of an element, or null.</summary>
    internal string? TextOf(int index) => _text is not null && _text.TryGetValue(index, out string? t) ? t : null;

    /// <summary>Sets or removes the value override of an element in place; true when it changed.</summary>
    internal bool SetText(int index, string? text)
    {
        string? before = TextOf(index);
        if (string.Equals(before, text, StringComparison.Ordinal))
        {
            return false;
        }

        Set(index, FormStateKind.Value, text is null ? null : true);
        if (text is null)
        {
            _text!.Remove(index);
        }
        else
        {
            (_text ??= [])[index] = text;
        }

        return true;
    }

    private static int ShiftOf(FormStateKind kind) => kind switch
    {
        FormStateKind.Checked => CheckedShift,
        FormStateKind.Disabled => DisabledShift,
        FormStateKind.Indeterminate => IndeterminateShift,
        FormStateKind.Valid => ValidShift,
        FormStateKind.UserInteracted => UserInteractedShift,
        FormStateKind.PopoverOpen => PopoverOpenShift,
        FormStateKind.Value => ValueShift,
        FormStateKind.Modal => ModalShift,
        FormStateKind.Fullscreen => FullscreenShift,
        _ => (int)kind * 2,
    };

    /// <summary>The checked members a radio group gains (or loses, when negative) from the overrides, relative to its attributes.</summary>
    internal int GroupDelta(int group)
    {
        Dictionary<int, int> delta = Volatile.Read(ref _delta) ?? BuildDeltas();
        return delta.TryGetValue(group, out int d) ? d : 0;
    }

    // Any number of threads may read an immutable instance, so the map is complete before it is published.
    private Dictionary<int, int> BuildDeltas()
    {
        var delta = new Dictionary<int, int>();
        if (_count > 0)
        {
            foreach ((int index, uint flags) in Entries())
            {
                AddDelta(delta, index, 0, flags);
            }
        }

        return Interlocked.CompareExchange(ref _delta, delta, null) ?? delta;
    }

    // What an element's checkedness going from one set of flags to another does to the count of its radio group.
    private void AddDelta(Dictionary<int, int> delta, int index, uint old, uint now)
    {
        if (Decode(old, CheckedShift) == Decode(now, CheckedShift) || !_doc!.Index.Forms.RadioGroupOf.TryGetValue(index, out int group))
        {
            return;
        }

        bool attr = ElementState.Has(new Node(_doc, index), "checked");
        int change = EffectiveChecked(now, attr) - EffectiveChecked(old, attr);
        if (change != 0)
        {
            delta.TryGetValue(group, out int cur);
            delta[group] = cur + change;
        }
    }

    internal bool IsLive => _dense is not null;

    internal bool BelongsTo(Document doc) => _count == 0 || ReferenceEquals(_doc, doc);

    /// <summary>Applies one change in place; true when it changed anything. Only for instances this class created for in-place use, and for building a copy.</summary>
    internal bool Set(int index, FormStateKind kind, bool? value)
    {
        uint old = Get(index);
        uint now = Encode(old, kind, value);
        if (old == now)
        {
            return false;
        }

        if (kind == FormStateKind.Checked && _delta is { } delta)
        {
            AddDelta(delta, index, old, now);
        }

        if (kind == FormStateKind.Fullscreen)
        {
            if (value is true)
            {
                (_fullscreen ??= []).Add(index);
            }
            else
            {
                _fullscreen!.Remove(index);
            }

            _fullscreenHosts = null;
        }

        if (old == 0)
        {
            _count++;
        }
        else if (now == 0)
        {
            _count--;
        }

        if (_dense is not null)
        {
            _dense[index] = now;
        }
        else if (now == 0)
        {
            _sparse!.Remove(index);
        }
        else
        {
            _sparse![index] = now;
        }

        return true;
    }

    private static int EffectiveChecked(uint flags, bool attribute) => Decode(flags, CheckedShift) is { } b ? (b ? 1 : 0) : (attribute ? 1 : 0);

    /// <summary>The elements with overrides and their flag bytes, in no defined order.</summary>
    internal IEnumerable<(int Index, uint Flags)> Entries()
    {
        if (_dense is not null)
        {
            for (int i = 0; i < _dense.Length; i++)
            {
                if (_dense[i] != 0)
                {
                    yield return (i, _dense[i]);
                }
            }
        }
        else if (_sparse is not null)
        {
            foreach (KeyValuePair<int, uint> kv in _sparse)
            {
                yield return (kv.Key, kv.Value);
            }
        }
    }

    /// <summary>An immutable copy of this object's content (the live state's current overrides).</summary>
    internal FormStateOverrides ToImmutable()
    {
        if (_count == 0)
        {
            return Empty;
        }

        var copy = new FormStateOverrides(_doc, []);
        foreach ((int index, uint flags) in Entries())
        {
            copy.SetFlags(index, flags, TextOf(index));
        }

        return copy;
    }

    /// <summary>The overrides carried to another version of the document: entries follow <paramref name="oldToNew"/> (null for the same indices) and are dropped when the new node is not an element.</summary>
    internal FormStateOverrides Rebind(Document newDoc, int[]? oldToNew)
    {
        if (_count == 0)
        {
            return Empty;
        }

        if (ReferenceEquals(newDoc, _doc))
        {
            return this;
        }

        var copy = new FormStateOverrides(newDoc, []);
        foreach ((int index, uint flags) in Entries())
        {
            int to = oldToNew is null ? index : index < oldToNew.Length ? oldToNew[index] : -1;
            if (to >= 0 && to < newDoc.NodeCount && newDoc.Arena.Kind[to] == (byte)NodeKind.Element)
            {
                copy.SetFlags(to, flags, TextOf(index));
            }
        }

        return copy._count == 0 ? Empty : copy;
    }

    /// <summary>Applies every override of <paramref name="other"/> (same document) to this in-place instance.</summary>
    internal void CopyFrom(FormStateOverrides other)
    {
        foreach ((int index, uint flags) in other.Entries())
        {
            SetFlags(index, flags, other.TextOf(index));
        }
    }

    internal bool? ValueOf(int index, FormStateKind kind) =>
        Decode(Get(index), kind);

    private void SetFlags(int index, uint flags, string? text)
    {
        SetText(index, text);
        Set(index, FormStateKind.Checked, Decode(flags, CheckedShift));
        Set(index, FormStateKind.Disabled, Decode(flags, DisabledShift));
        Set(index, FormStateKind.Indeterminate, Decode(flags, IndeterminateShift));
        Set(index, FormStateKind.Valid, Decode(flags, ValidShift));
        Set(index, FormStateKind.UserInteracted, Decode(flags, UserInteractedShift));
        Set(index, FormStateKind.PopoverOpen, Decode(flags, PopoverOpenShift));
        Set(index, FormStateKind.Modal, Decode(flags, ModalShift));
        for (int k = (int)FormStateKind.Playing; k <= (int)FormStateKind.Fullscreen; k++)
        {
            Set(index, (FormStateKind)k, Decode(flags, (FormStateKind)k));
        }
    }

    private static bool? Decode(uint flags, int shift) => ((flags >> shift) & 3) switch { 1 => true, 2 => false, _ => null };

    private uint Read(Node element)
    {
        if (element.IsNull || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element.", nameof(element));
        }

        return _count == 0 || !ReferenceEquals(element.Document, _doc) ? (uint)0 : Get(element.Index);
    }

    private static void Check(Node element, ref Document? doc)
    {
        if (element.IsNull || !element.IsElement)
        {
            throw new ArgumentException("The node is not an element.", nameof(element));
        }

        if (doc is not null && !ReferenceEquals(doc, element.Document))
        {
            throw new ArgumentException("The node belongs to another document than the overrides.", nameof(element));
        }

        doc ??= element.Document;
    }
}
