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

    // Elements whose form state changed since TakeFormStateChanges last ran, each with the number of its last change.
    private Dictionary<ulong, long>? _formPending;

    // The PopoverOpen, Modal and Fullscreen states set or cleared since they were last taken. A host orders its top layer by them, so each keeps the
    // number of the change that set it (0 while cleared) and whether it was cleared before that, when the host may still list it in its old place.
    private Dictionary<(ulong Key, FormStateKind Kind), (long Set, bool Cleared)>? _topLayerChanges;

    // Numbers the changes, so that they can be told in the order they were made.
    private long _formChanges;

    // Reused by TakeFormStateChanges.
    private List<(long Number, ulong Key)>? _takeElements;
    private List<(long Number, ulong Key, FormStateKind Kind)>? _takeTopLayer;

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
        ForgetFormOverrides(); // the flag stays when only the text changes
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

    private void NoteFormChange(ulong key) => (_formPending ??= [])[key] = ++_formChanges;

    private static bool IsTopLayer(FormStateKind kind) => kind is FormStateKind.PopoverOpen or FormStateKind.Modal or FormStateKind.Fullscreen;

    private void NoteTopLayerChange(ulong key, FormStateKind kind, bool set)
    {
        _topLayerChanges ??= [];
        _topLayerChanges[(key, kind)] = set ? (_formChanges + 1, _topLayerChanges.ContainsKey((key, kind))) : (0, true);
    }

    // The states that removal ends (the top layer ones), while they are set; null until the first one.
    private HashSet<(ulong Key, FormStateKind Kind)>? _endsOnRemoval;

    private bool _hadFullscreen;

    // The states that removal ended, in order (key 0 where the host has set it again since), and where in that list each one last is. A snapshot
    // remembers how long the list was when it was made, so a restyle knows what ended between two snapshots, for elements removed and put back too.
    private List<(ulong Key, FormStateKind Kind)>? _ended;
    private Dictionary<(ulong Key, FormStateKind Kind), int>? _endedAt;

    internal int EndedStateCount => _ended?.Count ?? 0;

    // The states, with elements as `to` numbers them, that ended after `from` was made and whose elements are in `to`; null when there are none.
    internal List<(int Index, FormStateKind Kind)>? EndedStatesBetween(WorkingSnapshot from, WorkingSnapshot to)
    {
        List<(int, FormStateKind)>? result = null;
        for (int i = from.EndedStates; i < to.EndedStates; i++)
        {
            (ulong key, FormStateKind kind) = _ended![i];
            int index = key == 0 ? -1 : to.IndexOf(key);
            if (index >= 0)
            {
                (result ??= []).Add((index, kind));
            }
        }

        return result;
    }

    private void NoteEndable(ulong key, FormStateKind kind, bool set)
    {
        if (!set)
        {
            _endsOnRemoval?.Remove((key, kind));
            return;
        }

        (_endsOnRemoval ??= []).Add((key, kind));
        _hadFullscreen |= kind == FormStateKind.Fullscreen;
        if (_endedAt is not null && _endedAt.Remove((key, kind), out int at))
        {
            _ended![at] = (0, kind);
        }
    }

    // Removing steps (Fullscreen Standard; HTML, the dialog element and the popover attribute): the states of a removed node's shadow-including
    // inclusive descendants that put them in the top layer end.
    private void EndTopLayerStates(int removed)
    {
        List<(ulong Key, FormStateKind Kind)>? gone = null;
        foreach ((ulong key, FormStateKind kind) in _endsOnRemoval!)
        {
            if (Alive(key) && RecursiveAI.OneHtml.Events.TreeAlgo<MutableNode, RecursiveAI.OneHtml.Events.MutableNav>.IsShadowIncludingInclusiveAncestor(Make(removed), Make((int)(uint)key)))
            {
                (gone ??= []).Add((key, kind));
            }
        }

        if (gone is null)
        {
            return;
        }

        // The set's order is not defined; the order of the elements and kinds is.
        gone.Sort();
        foreach ((ulong key, FormStateKind kind) in gone)
        {
            SetFormFlag(key, kind, null);
            _ended ??= [];
            (_endedAt ??= [])[(key, kind)] = _ended.Count;
            _ended.Add((key, kind));
        }
    }

    // The overrides the live view reads, or null when there are none.
    internal FormStateOverrides? CurrentFormOverrides() => _formStates is { Count: > 0 } ? _formOverrides ??= BuildFormOverrides() : null;

    /// <summary>
    /// The form state of this document as the nodes of <paramref name="snapshot"/> see it: checkedness and selectedness that differ from the
    /// attributes, disabled and indeterminate overrides, and the validity, user-interacted, popover and modal state the host fed. Put it in a
    /// <see cref="StyleContext"/> (<c>FormState</c>) to style the snapshot, or pass it to the accessibility tree through that context. Elements that are not
    /// in the snapshot are left out.
    /// <para>
    /// The same instance comes back, without allocating, for the same snapshot until the form state changes (a call of <see cref="SetFormState"/>, a
    /// state the document changes itself, a typed value, or the release of an element that has state), so callers can compare it by reference.
    /// An instance never changes once returned. Each snapshot keeps the last one made for it, no longer than the snapshot itself is kept.
    /// </para>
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

        if (_formStates is not { Count: > 0 })
        {
            return FormStateOverrides.Empty;
        }

        // Kept on the snapshot: it lives no longer than the snapshot does, and a caller who alternates between snapshots gets each one's own.
        if (snapshot.FormOverrides is not { } kept || snapshot.FormOverridesStamp != _formStamp)
        {
            snapshot.FormOverrides = kept = BuildFormOverrides(snapshot.Document, snapshot);
            snapshot.FormOverridesStamp = _formStamp;
        }

        return kept;
    }

    // Counts what can change the overrides of a snapshot: a change of state, and the release of an element that has some.
    private long _formStamp;

    // The overrides handed out are never changed; the next call for them builds others.
    private void ForgetFormOverrides()
    {
        _formOverrides = null;
        _formStamp++;
    }

    /// <summary>
    /// The form state changes since the last call, for <see cref="LiveDocumentStyles.ApplyFormState"/>: one change per state of each element that
    /// changed and is in <paramref name="snapshot"/>, carrying its current value (null when it is not set). Applying them restyles only what the
    /// state reaches. Elements that are not in the snapshot yet stay pending for a later snapshot.
    /// <para>
    /// Elements come in the order of their last change. The <see cref="FormStateKind.PopoverOpen"/>, <see cref="FormStateKind.Modal"/> and
    /// <see cref="FormStateKind.Fullscreen"/> states that were set since the last call come after all of them, each as true, in the order they were set.
    /// One that was cleared and set again appears twice: first as null with its element's other states, then as true in its new place. A host that
    /// keeps its top layer as a list, removing on null or false and appending on true what is not listed, so has the right order. While an element of
    /// the document is not in the snapshot yet, the states set after its own are reported now and again with it (as null, then true).
    /// </para>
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
        List<(long Number, ulong Key)> elements = _takeElements ??= [];
        elements.Clear();
        foreach (KeyValuePair<ulong, long> pending in _formPending)
        {
            elements.Add((pending.Value, pending.Key));
        }

        elements.Sort();
        List<(long Number, ulong Key, FormStateKind Kind)> topLayer = _takeTopLayer ??= [];
        topLayer.Clear();
        if (_topLayerChanges is { Count: > 0 })
        {
            foreach (var change in _topLayerChanges)
            {
                topLayer.Add((change.Value.Set, change.Key.Key, change.Key.Kind));
            }

            topLayer.Sort();
        }

        foreach ((long _, ulong key) in elements)
        {
            if (!Alive(key))
            {
                _formPending.Remove(key);
                continue;
            }

            int index = snapshot.IndexOf(key);
            if (index < 0)
            {
                continue;
            }

            _formPending.Remove(key);
            var n = new Node(snapshot.Document, index);
            uint flags = _formStates is not null && _formStates.TryGetValue(key, out uint f) ? f : (uint)0;
            // A document that never had a fullscreen element reports no fullscreen state.
            int last = (int)(_hadFullscreen ? FormStateKind.Fullscreen : FormStateKind.Open);
            for (int k = 0; k <= last; k++)
            {
                if (k == (int)FormStateKind.Value)
                {
                    continue; // carried as text below
                }

                var kind = (FormStateKind)k;
                bool? value = DecodeForm(flags, kind);
                if (IsTopLayer(kind) && _topLayerChanges is not null && _topLayerChanges.TryGetValue((key, kind), out var change) && change.Set != 0)
                {
                    if (!change.Cleared)
                    {
                        continue; // told once, in its place below
                    }

                    value = null;
                }

                into.Add(new FormStateChange(n, kind, value));
            }

            into.Add(FormStateChange.InputValue(n, _formValues is not null && _formValues.TryGetValue(key, out string? text) ? text : null));
        }

        // The first state, in the order they were set, whose element the document has and the snapshot does not: those set after it are kept, to be
        // told again behind it.
        bool held = false;
        foreach ((long number, ulong key, FormStateKind kind) in topLayer)
        {
            if (!Alive(key))
            {
                _topLayerChanges!.Remove((key, kind));
                continue;
            }

            int index = snapshot.IndexOf(key);
            if (index < 0)
            {
                held |= number != 0 && Make((int)(uint)key).IsConnected;
                continue;
            }

            if (number != 0)
            {
                into.Add(new FormStateChange(new Node(snapshot.Document, index), kind, true));
                if (held)
                {
                    _topLayerChanges![(key, kind)] = (number, true);
                    _formPending[key] = number;
                    continue;
                }
            }

            _topLayerChanges!.Remove((key, kind));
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
