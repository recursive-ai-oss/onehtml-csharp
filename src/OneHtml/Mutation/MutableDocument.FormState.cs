using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

// Form control state kept on the node apart from the content attributes (HTML 4.10.5.4 checkedness and its dirty flag, 4.10.7 selectedness),
// the state the host feeds (validity, user interaction, popover and modal), and the ways to hand all of it to the cascade.
public sealed partial class MutableDocument
{
    private readonly int _atomChecked;

    // Elements whose checkedness (input) or selectedness (option) was set by a user or a script, so the checked and selected attributes no
    // longer drive it. Keys of released nodes are ignored when read.
    private HashSet<ulong>? _formDirty;

    // Elements whose form state changed since TakeFormStateChanges last ran.
    private HashSet<ulong>? _formPending;

    // The value a user or script set on an input or textarea (the dirty value flag is its presence). Keys of released nodes are ignored when read.
    private Dictionary<ulong, string>? _formValues;

    internal string? FormValue(MutableNode element) => _formValues is not null && _formValues.TryGetValue(element.Key, out string? v) ? v : null;

    // Sets or clears (null) the value override; the flag channel and the pending list follow, so the cascade and the tree hear of it.
    internal void SetFormValue(MutableNode element, string? text)
    {
        if (string.Equals(FormValue(element), text, StringComparison.Ordinal))
        {
            return;
        }

        if (text is null)
        {
            _formValues!.Remove(element.Key);
        }
        else
        {
            (_formValues ??= [])[element.Key] = text;
        }

        SetFormFlag(element.Key, FormStateKind.Value, text is null ? null : true);
        _formOverrides = null;
        NoteFormChange(element.Key);
    }

    private void SetDirtyChecked(MutableNode element, bool dirty)
    {
        if (dirty)
        {
            (_formDirty ??= []).Add(element.Key);
        }
        else
        {
            _formDirty?.Remove(element.Key);
        }
    }

    internal bool IsDirtyChecked(MutableNode element) => _formDirty is not null && _formDirty.Contains(element.Key);

    private void NoteFormChange(ulong key) => (_formPending ??= []).Add(key);

    // The elements with the fullscreen flag; null until the first one.
    private HashSet<ulong>? _fullscreen;

    // The elements that lost the flag by being removed, in order (0 where the host has set it again since). A snapshot remembers how long this was
    // when it was made, so a restyle knows which elements lost it between two snapshots, those removed and put back included.
    private List<ulong>? _fullscreenEnded;

    internal int FullscreenEndedCount => _fullscreenEnded?.Count ?? 0;

    // The elements, as `to` numbers them, that lost the flag after `from` was made and are in `to`; null when there are none.
    internal List<int>? FullscreenEndedBetween(WorkingSnapshot from, WorkingSnapshot to)
    {
        List<int>? result = null;
        for (int i = from.FullscreenEnded; i < to.FullscreenEnded; i++)
        {
            ulong key = _fullscreenEnded![i];
            int index = key == 0 ? -1 : to.IndexOf(key);
            if (index >= 0)
            {
                (result ??= []).Add(index);
            }
        }

        return result;
    }

    private void NoteFullscreen(ulong key, bool set)
    {
        if (!set)
        {
            _fullscreen?.Remove(key);
            return;
        }

        (_fullscreen ??= []).Add(key);
        for (int i = 0; _fullscreenEnded is not null && i < _fullscreenEnded.Count; i++)
        {
            if (_fullscreenEnded[i] == key)
            {
                _fullscreenEnded[i] = 0;
            }
        }
    }

    // Fullscreen Standard, removing steps: the fullscreen elements among a removed node's shadow-including inclusive descendants lose the flag.
    private void EndFullscreen(int removed)
    {
        List<ulong>? gone = null;
        foreach (ulong key in _fullscreen!)
        {
            if (Alive(key) && RecursiveAI.OneHtml.Events.TreeAlgo<MutableNode, RecursiveAI.OneHtml.Events.MutableNav>.IsShadowIncludingInclusiveAncestor(Make(removed), Make((int)(uint)key)))
            {
                (gone ??= []).Add(key);
            }
        }

        foreach (ulong key in gone ?? [])
        {
            SetFormFlag(key, FormStateKind.Fullscreen, null);
            (_fullscreenEnded ??= []).Add(key);
        }
    }

    // The overrides the live view reads, or null when there are none.
    internal FormStateOverrides? CurrentFormOverrides() => _formStates is { Count: > 0 } ? _formOverrides ??= BuildFormOverrides() : null;

    /// <summary>
    /// The form state of this document as the nodes of <paramref name="snapshot"/> see it: checkedness and selectedness that differ from the
    /// attributes, disabled and indeterminate overrides, and the validity, user-interacted, popover and modal state the host fed. Put it in a
    /// <see cref="StyleContext"/> (<c>FormState</c>) to style the snapshot, or pass it to the accessibility tree through that context. Elements that are not
    /// in the snapshot are left out.
    /// </summary>
    /// <param name="snapshot">A snapshot of this document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshot"/> is of another document.</exception>
    public FormStateOverrides GetFormStateOverrides(WorkingSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ReferenceEquals(snapshot.Source, this))
        {
            throw new ArgumentException("The snapshot is of another document.", nameof(snapshot));
        }

        return _formStates is { Count: > 0 } ? BuildFormOverrides(snapshot.Document, snapshot) : FormStateOverrides.Empty;
    }

    /// <summary>
    /// The form state changes since the last call, for <see cref="LiveDocumentStyles.ApplyFormState"/>: one change per state of each element that
    /// changed and is in <paramref name="snapshot"/>, carrying its current value (null when it is not set). Applying them restyles only what the
    /// state reaches. Elements that are not in the snapshot yet stay pending for a later snapshot.
    /// </summary>
    /// <param name="snapshot">The snapshot the styles belong to.</param>
    /// <param name="into">Receives the changes (appended).</param>
    /// <returns>The number of changes appended.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshot"/> is of another document.</exception>
    public int TakeFormStateChanges(WorkingSnapshot snapshot, List<FormStateChange> into)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(into);
        if (!ReferenceEquals(snapshot.Source, this))
        {
            throw new ArgumentException("The snapshot is of another document.", nameof(snapshot));
        }

        if (_formPending is not { Count: > 0 })
        {
            return 0;
        }

        int before = into.Count;
        var done = new List<ulong>();
        foreach (ulong key in _formPending)
        {
            if (!Alive(key))
            {
                done.Add(key);
                continue;
            }

            int index = snapshot.IndexOf(key);
            if (index < 0)
            {
                continue;
            }

            done.Add(key);
            var n = new Node(snapshot.Document, index);
            uint flags = _formStates is not null && _formStates.TryGetValue(key, out uint f) ? f : (uint)0;
            // A document that never had a fullscreen element reports no fullscreen state.
            int last = (int)(_fullscreen is null ? FormStateKind.Open : FormStateKind.Fullscreen);
            for (int k = 0; k <= last; k++)
            {
                if (k == (int)FormStateKind.Value)
                {
                    continue; // carried as text below
                }

                into.Add(new FormStateChange(n, (FormStateKind)k, DecodeForm(flags, (FormStateKind)k)));
            }

            into.Add(FormStateChange.InputValue(n, _formValues is not null && _formValues.TryGetValue(key, out string? text) ? text : null));
        }

        foreach (ulong key in done)
        {
            _formPending.Remove(key);
        }

        return into.Count - before;
    }

    /// <summary>
    /// The host-fed interaction state (<see cref="HoverElement"/>, <see cref="ActiveElement"/>, <see cref="TargetElement"/>, <see cref="TargetCurrentElement"/>, the focused element
    /// and how it got focus) as a change to apply to the styles of <paramref name="snapshot"/>. Apply it with <see cref="LiveDocumentStyles.ApplyState"/>
    /// after <see cref="Focus.Update(MutableDocument, MutableNode, MutableNode, double, EventHostHooks?)"/> or any of the setters, and
    /// <c>:focus</c>, <c>:focus-within</c>, <c>:focus-visible</c>, <c>:hover</c>, <c>:active</c> and <c>:target</c> restyle. A named element that is not in the snapshot counts as none.
    /// </summary>
    /// <param name="snapshot">The snapshot the styles belong to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="snapshot"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="snapshot"/> is of another document.</exception>
    public ElementStateChange GetElementStateChange(WorkingSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (!ReferenceEquals(snapshot.Source, this))
        {
            throw new ArgumentException("The snapshot is of another document.", nameof(snapshot));
        }

        Node Map(MutableNode n) => n.IsNull || !Alive(n.Key) ? default : snapshot.IndexOf(n.Key) is var i and >= 0 ? new Node(snapshot.Document, i) : default;
        Node focus = Map(Focus.FocusedElement(this));
        return ElementStateChange.Hover(Map(_hover))
            .WithActive(Map(_active))
            .WithTarget(Map(_target))
            .WithTargetCurrent(Map(_targetCurrent))
            .WithTargetCurrentSet(TargetCurrentElements.Select(Map).Where(n => !n.IsNull).ToArray())
            .WithFocus(focus, _focusSource);
    }

    private FocusSource _focusSource;

    /// <summary>
    /// How the focused element got focus, which decides <c>:focus-visible</c> for it: <see cref="FocusSource.Keyboard"/> (also script focus, the default)
    /// or <see cref="FocusSource.PointingDevice"/>, after which only text-entry controls and editing hosts match. It is set by
    /// <see cref="Focus.UpdateWithSource"/> and <see cref="Focus.FocusElementWithSource"/>; <see cref="FocusVisible"/> follows it for live queries.
    /// </summary>
    public FocusSource FocusSource
    {
        get => _focusSource;
        set
        {
            _focusSource = value;
            MutableNode f = Focus.FocusedElement(this);
            _focusVisible = value == FocusSource.Keyboard || (!f.IsNull && ElementState.IsTextEntryOrEditingHost(LiveNode(f)));
        }
    }

    // HTML 4.10.5.4 "when the checked content attribute is added, set checkedness to true unless the dirty flag is set", likewise for selected;
    // and a radio button that becomes checked unchecks the rest of its group (4.10.5.1.16).
    private void FormAttributeChanged(int e, int atom, bool added)
    {
        if (_kind[e] != (byte)NodeKind.Element || _ns[e] != (byte)ElementNamespace.Html)
        {
            return;
        }

        int name = _name[e];
        if (!(atom == _atomChecked && name == N.Input) && !(atom == N.Selected && name == N.Option))
        {
            return;
        }

        MutableNode node = Make(e);
        if (IsDirtyChecked(node))
        {
            return;
        }

        if (_formStates is not null && FormFlag(node, FormStateKind.Checked) is not null)
        {
            SetFormFlag(node.Key, FormStateKind.Checked, null);
        }

        if (added && atom == _atomChecked)
        {
            BuiltInActivation.UncheckGroupMembers(node);
        }
    }

    internal bool ElementIs(int slot, int name) => _kind[slot] == (byte)NodeKind.Element && _ns[slot] == (byte)ElementNamespace.Html && _name[slot] == name;

    // Checkedness set by a user or a script (the checkedness setting algorithm, HTML 4.10.5.4): the dirty flag goes up, and the rest of a radio
    // group or of a single-choice select gives way.
    internal void SetCheckedState(MutableNode node, bool value, bool input)
    {
        SetFormFlag(node.Key, FormStateKind.Checked, value);
        SetDirtyChecked(node, true);
        if (!value)
        {
            return;
        }

        if (input)
        {
            BuiltInActivation.UncheckGroupMembers(node);
            return;
        }

        // HTML 4.10.7 selectedness setting algorithm: in a select without multiple, selecting an option deselects the others.
        int select = _parent[node.Slot];
        if (select >= 0 && ElementIs(select, N.Optgroup))
        {
            select = _parent[select];
        }

        if (select < 0 || !ElementIs(select, N.Select) || FindAttr(select, AttributeNamespace.None, N.Multiple) >= 0)
        {
            return;
        }

        MutableNode root = Make(select);
        for (MutableNode n = BuiltInActivation.NextPreorder(root, root); !n.IsNull; n = BuiltInActivation.NextPreorder(n, root))
        {
            if (n != node && ElementIs(n.Slot, N.Option) && n.Checked)
            {
                SetFormFlag(n.Key, FormStateKind.Checked, false);
            }
        }
    }

    internal void ClearCheckedState(MutableNode node)
    {
        SetFormFlag(node.Key, FormStateKind.Checked, null);
        SetDirtyChecked(node, false);
    }

    // What activation behaviour saves before it toggles a control and puts back when a listener cancels the click.
    internal (bool? Value, bool Dirty) SaveCheckedState(MutableNode node) => (FormFlag(node, FormStateKind.Checked), IsDirtyChecked(node));

    internal void RestoreCheckedState(MutableNode node, (bool? Value, bool Dirty) saved)
    {
        SetFormFlag(node.Key, FormStateKind.Checked, saved.Value);
        SetDirtyChecked(node, saved.Dirty);
    }
}
