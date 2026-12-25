using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Events;

/// <summary>
/// Something an event can be dispatched at: a node of a <see cref="MutableDocument"/> or a host target (a window, an abort signal, a
/// message port, anything the host builds on <see cref="HostEventTarget"/>). The default value is "no target".
/// </summary>
public readonly struct EventTargetRef : IEquatable<EventTargetRef>
{
    private readonly MutableNode _node;
    private readonly HostEventTarget? _host;

    /// <summary>Wraps a node.</summary>
    /// <param name="node">The node.</param>
    public EventTargetRef(MutableNode node)
    {
        _node = node;
        _host = null;
    }

    /// <summary>Wraps a host target.</summary>
    /// <param name="host">The host target.</param>
    public EventTargetRef(HostEventTarget host)
    {
        _node = default;
        _host = host;
    }

    /// <summary>True for the default value.</summary>
    public bool IsNull => _host is null && _node.IsNull;

    /// <summary>True when this is a node.</summary>
    public bool IsNode => !_node.IsNull;

    /// <summary>True when this is a host target.</summary>
    public bool IsHost => _host is not null;

    /// <summary>The node, or the null node when this is a host target or null.</summary>
    public MutableNode Node => _node;

    /// <summary>The host target, or null when this is a node or null.</summary>
    public HostEventTarget? Host => _host;

    /// <summary>Wraps a node.</summary>
    /// <param name="node">The node.</param>
    public static implicit operator EventTargetRef(MutableNode node) => new(node);

    /// <summary>Wraps a host target.</summary>
    /// <param name="host">The host target.</param>
    public static implicit operator EventTargetRef(HostEventTarget? host) => host is null ? default : new(host);

    /// <inheritdoc/>
    public bool Equals(EventTargetRef other) => ReferenceEquals(_host, other._host) && _node.Equals(other._node);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is EventTargetRef r && Equals(r);

    /// <inheritdoc/>
    public override int GetHashCode() => _host is not null ? System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_host) : _node.GetHashCode();

    /// <summary>Equality.</summary>
    public static bool operator ==(EventTargetRef left, EventTargetRef right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(EventTargetRef left, EventTargetRef right) => !left.Equals(right);

    /// <inheritdoc/>
    public override string ToString() => _host is not null ? "host:" + _host.GetType().Name : _node.IsNull ? "null" : "node:" + _node.Key;
}

/// <summary>
/// An event target that is not a node: a window, an abort signal, a message port, a request. Hosts create one (or subclass it to
/// give the target a different parent) and dispatch through <see cref="DispatchEvent"/>, so one dispatcher serves every target
/// (DOM 2.7 and 2.9). A plain instance has no parent.
/// </summary>
public class HostEventTarget
{
    private EventListenerList? _listeners;

    /// <summary>Anything the host wants to keep with the target, such as its wrapper object. Never read by the library.</summary>
    public object? HostData { get; set; }

    /// <summary>
    /// True for a window-like global object. It decides the passive default of <c>touchstart</c>, <c>touchmove</c>, <c>wheel</c> and
    /// <c>mousewheel</c> listeners (DOM 2.7) and that the target counts as a "Window" in the dispatch algorithm's path steps. Default false.
    /// </summary>
    public virtual bool IsGlobalObject => false;

    /// <summary>
    /// The target's "get the parent" algorithm (DOM 2.4). Return a host target to continue the path through it; a node is not allowed
    /// here and ends the path. The default is no parent. Called once per dispatch step, while the path is built, never while a
    /// listener runs.
    /// </summary>
    /// <param name="e">The event being dispatched.</param>
    public virtual EventTargetRef GetTheParent(DomEvent e) => default;

    /// <summary>True when a listener of the type is registered on this target.</summary>
    /// <param name="type">The event type.</param>
    public bool HasListeners(string type) => _listeners is { IsEmpty: false } l && l.HasType(type, false);

    internal bool HasNonPassive(string type) => _listeners is { IsEmpty: false } l && l.HasType(type, true);

    internal EventListenerList? ListenersOrNull => _listeners;

    internal EventListenerList ListenersOrCreate => _listeners ??= new EventListenerList(null);

    /// <summary>Adds a listener (DOM 2.7 addEventListener). See <see cref="NodeEvents.AddEventListener"/> for the rules.</summary>
    /// <param name="type">The event type, compared ordinally.</param>
    /// <param name="callback">The callback.</param>
    /// <param name="options">Capture, once, passive and abort signal.</param>
    /// <param name="key">What identifies the listener for duplicates and removal; the callback when null.</param>
    /// <returns>A token for the new listener, or the default token when nothing was added.</returns>
    public ListenerToken AddEventListener(string type, EventCallback callback, ListenerOptions options = default, object? key = null) =>
        ListenerOps.Add(this, type, callback, options, key);

    /// <summary>Removes the listener with this callback (or key), type and capture flag.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="callbackOrKey">The callback, or the key given to add.</param>
    /// <param name="capture">The capture flag.</param>
    /// <returns>True when a listener was removed.</returns>
    public bool RemoveEventListener(string type, object callbackOrKey, bool capture = false) => ListenerOps.Remove(this, type, callbackOrKey, capture);

    /// <summary>Sets or clears an event handler IDL attribute such as <c>onabort</c> (HTML 8.1.8.1); see <see cref="NodeEvents.SetEventHandler"/>.</summary>
    /// <param name="type">The event type without the "on" prefix.</param>
    /// <param name="handler">The handler, or null to deactivate it.</param>
    public void SetEventHandler(string type, EventCallback? handler) => ListenerOps.SetHandler(this, type, handler);

    /// <summary>The current event handler for the type, or null.</summary>
    /// <param name="type">The event type.</param>
    public EventCallback? GetEventHandler(string type) => _listeners?.FindHandler(type)?.Callback;

    /// <summary>Dispatches an event at this target (DOM 2.9). See <see cref="EventDispatcher.Dispatch(EventTargetRef, DomEvent, EventHostHooks?)"/>.</summary>
    /// <param name="e">The event.</param>
    /// <param name="hooks">Host hooks; null uses the defaults.</param>
    /// <returns>False when the event was canceled.</returns>
    public bool DispatchEvent(DomEvent e, EventHostHooks? hooks = null) => EventDispatcher.Dispatch(this, e, hooks);
}

/// <summary>The per-document event state: listener tables, counters, host hooks, focus and slot signals.</summary>
internal sealed class EventState
{
    // By slot: the list itself, or the tally of a list a host object owns. The key says which node the entry is for.
    private object?[] _items = new object?[16];
    private ulong[] _keys = new ulong[16];
    private readonly Dictionary<string, int> _typeCounts = new(StringComparer.Ordinal);
    private Dictionary<ulong, ActivationBehavior>? _activation;

    // Dispatches running on this document, and what they need until the outermost one has ended: a released or adopted node keeps its
    // entry, because a dispatch still calls the listeners of the path it built, and the owner objects it was given stay alive.
    private int _dispatching;
    private List<ulong>? _releasedInDispatch;
    private HashSet<object>? _held;

    public EventState(MutableDocument doc) => Document = doc;

    public MutableDocument Document { get; }

    public HostEventTarget? Window;
    public EventHostHooks? Hooks;
    public MutableNode Focused;

    /// <summary>Counts changes of <see cref="Focused"/>, so a focus update can tell that a listener moved focus.</summary>
    public int FocusGeneration;

    public void SetFocused(MutableNode node)
    {
        if (Focused != node)
        {
            Focused = node;
            FocusGeneration++;
        }
    }
    public bool HasActivationRegistrations => _activation is { Count: > 0 };

    /// <summary>True once a host object has owned a list here, so a dispatch has to fetch those lists as it builds its path.</summary>
    public bool HasOwnedLists { get; private set; }

    public void Counted(string type, int delta)
    {
        _typeCounts.TryGetValue(type, out int n);
        n += delta;
        if (n <= 0)
        {
            _typeCounts.Remove(type);
        }
        else
        {
            _typeCounts[type] = n;
        }
    }

    public bool AnyListener(string type) => _typeCounts.TryGetValue(type, out int n) && n > 0;

    public void BeginDispatch() => _dispatching++;

    public void EndDispatch()
    {
        if (--_dispatching != 0)
        {
            return;
        }

        _held?.Clear();
        if (_releasedInDispatch is { Count: > 0 } released)
        {
            foreach (ulong key in released)
            {
                Drop(key);
            }

            released.Clear();
        }
    }

    // The node with this key was released: nothing kept for it stays.
    public void Release(ulong key)
    {
        if (_dispatching > 0)
        {
            (_releasedInDispatch ??= []).Add(key);
        }
        else
        {
            Drop(key);
        }
    }

    private void Drop(ulong key)
    {
        int s = (int)(uint)key;

        // Another key here means the slot was used again and GetOrCreate has dropped the old entry already.
        if (s < _keys.Length && _keys[s] == key)
        {
            // A list that moved to another node by adoption is no longer this entry's to clear.
            if (_items[s] is EventListenerList list && list.State == this && list.Key == key)
            {
                list.Clear();
            }
            else if (_items[s] is ListenerTally tally && tally.State == this && tally.Key == key)
            {
                tally.Release();
            }

            _items[s] = null;
            _keys[s] = 0;
        }

        _activation?.Remove(key);
    }

    public EventListenerList? Get(MutableNode node)
    {
        int s = node.Slot;
        if (s < 0 || s >= _items.Length || _keys[s] != node.Key)
        {
            return null;
        }

        object? item = _items[s];
        if (item is not ListenerTally tally)
        {
            return (EventListenerList?)item;
        }

        EventListenerList? list = Owned(node, tally, out IEventListenerOwner? owner);
        if (owner is not null)
        {
            Hold(owner);
        }

        return list;
    }

    // The list of a node's host object, when a host object owns it, and that object for the caller to keep while it uses the list.
    public EventListenerList? GetOwned(MutableNode node, out IEventListenerOwner? owner)
    {
        owner = null;
        int s = node.Slot;
        return s >= 0 && s < _items.Length && _keys[s] == node.Key && _items[s] is ListenerTally tally ? Owned(node, tally, out owner) : null;
    }

    private EventListenerList? Owned(MutableNode node, ListenerTally tally, out IEventListenerOwner? owner)
    {
        owner = node.IsStale ? null : Hooks?.GetListenerOwner(node, create: false);
        if (owner?.Listeners is { } list && list.Tally == tally)
        {
            return list;
        }

        owner = null;
        return null;
    }

    private void Hold(IEventListenerOwner owner)
    {
        if (_dispatching > 0)
        {
            (_held ??= new HashSet<object>(ReferenceEqualityComparer.Instance)).Add(owner);
        }
    }

    private int Reserve(ulong key)
    {
        int s = (int)(uint)key;
        if (s >= _items.Length)
        {
            int cap = Math.Max(s + 1, _items.Length * 2);
            Array.Resize(ref _items, cap);
            Array.Resize(ref _keys, cap);
        }

        if (_keys[s] != key)
        {
            // A reused slot: whatever the previous node left behind goes first, so the counts stay right.
            if (_keys[s] != 0)
            {
                Drop(_keys[s]);
            }

            _keys[s] = key;
        }

        return s;
    }

    // The list to add to. A node has one list, so that listeners run in the order they were added whoever added them: a host object
    // that appears for a node whose list the document keeps takes that list over.
    public EventListenerList GetOrCreate(MutableNode node)
    {
        // Asked first: the host's code may itself add a listener.
        IEventListenerOwner? owner = Hooks?.GetListenerOwner(node, create: true);
        ulong key = node.Key;
        int s = Reserve(key);
        object? item = _items[s];
        if (owner is null)
        {
            if (item is EventListenerList kept)
            {
                return kept;
            }

            if (item is ListenerTally owned)
            {
                if (Owned(node, owned, out IEventListenerOwner? holder) is { } theirs)
                {
                    Hold(holder!);
                    return theirs;
                }

                owned.Release();
            }

            var made = new EventListenerList(this, key);
            _items[s] = made;
            return made;
        }

        var tally = item as ListenerTally;
        EventListenerList? list = owner.Listeners;
        if (tally is null || list is null || list.Tally != tally)
        {
            tally?.Release();
            list = item as EventListenerList ?? new EventListenerList(this, key);
            _items[s] = list.HandOver();
            owner.Listeners = list;
            HasOwnedLists = true;
        }

        Hold(owner);
        return list;
    }

    // Adoption: the node is now another document's, under another key, and keeps its listeners and activation behaviour.
    public void MoveTo(ulong key, EventState to, ulong newKey)
    {
        int s = (int)(uint)key;
        object? item = s < _keys.Length && _keys[s] == key ? _items[s] : null;
        if (item is not null)
        {
            int n = to.Reserve(newKey);
            if (item is ListenerTally tally)
            {
                tally.MoveTo(to, newKey);
                to.HasOwnedLists = true;
            }
            else
            {
                ((EventListenerList)item).MoveTo(to, newKey);
            }

            to._items[n] = item;
        }

        if (_activation is not null && _activation.TryGetValue(key, out ActivationBehavior? behavior))
        {
            (to._activation ??= [])[newKey] = behavior;
        }

        // A running dispatch keeps the old entry until the release that follows an adoption is carried out.
        if (_dispatching == 0)
        {
            if (item is not null)
            {
                _items[s] = null;
                _keys[s] = 0;
            }

            _activation?.Remove(key);
        }
    }

    public void SetActivation(MutableNode node, ActivationBehavior? behavior)
    {
        if (behavior is null)
        {
            _activation?.Remove(node.Key);
            return;
        }

        (_activation ??= [])[node.Key] = behavior;
    }

    public ActivationBehavior? GetActivation(MutableNode node) => _activation is not null && _activation.TryGetValue(node.Key, out ActivationBehavior? b) ? b : null;
}
