using System;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Events;

/// <summary>The callback of an event listener. The current target is <see cref="DomEvent.CurrentTarget"/>.</summary>
/// <param name="e">The event being dispatched.</param>
public delegate void EventCallback(DomEvent e);

/// <summary>Options for adding an event listener (DOM 2.7 <c>AddEventListenerOptions</c>).</summary>
public readonly struct ListenerOptions
{
    /// <summary>Listen in the capturing phase instead of the bubbling phase. Default false.</summary>
    public bool Capture { get; init; }

    /// <summary>Remove the listener just before its first call. Default false.</summary>
    public bool Once { get; init; }

    /// <summary>
    /// When true, <see cref="DomEvent.PreventDefault"/> inside the listener does nothing. When null (the default) the DOM Standard's default
    /// applies: true for <c>touchstart</c>, <c>touchmove</c>, <c>wheel</c> and <c>mousewheel</c> on a window, a document, a document
    /// element or a body, false otherwise.
    /// </summary>
    public bool? Passive { get; init; }

    /// <summary>
    /// An abort signal: when it is already canceled the listener is not added, and when it is canceled later the listener is removed
    /// (DOM 2.7 "add an event listener"). Pass the token of the script runtime's abort signal.
    /// </summary>
    public CancellationToken Signal { get; init; }

    /// <summary>Options with only <see cref="Capture"/> set.</summary>
    /// <param name="capture">The capture flag.</param>
    public static ListenerOptions ForCapture(bool capture) => new() { Capture = capture };
}

internal sealed class ListenerEntry
{
    public string Type = string.Empty;
    public EventCallback? Callback;
    public object? Key;          // identity used for duplicate detection and removal; the callback itself unless the caller gave one
    public bool Capture;
    public bool Once;
    public bool Passive;
    public bool Removed;
    public bool IsHandler;       // an event handler IDL attribute (HTML 8.1.8.1): its callback is replaced in place
    public EventListenerList? Owner;
    public CancellationTokenRegistration SignalRegistration;
}

/// <summary>
/// A handle that removes one listener, for abort-signal style removal and for callers that cannot keep the callback. Removing a
/// listener that is already gone does nothing.
/// </summary>
public readonly struct ListenerToken : IEquatable<ListenerToken>
{
    private readonly object? _entry;

    internal ListenerToken(ListenerEntry entry) => _entry = entry;

    /// <summary>True for a token that came from a successful add. False for the default value and for an add that was skipped (a duplicate, or an aborted signal).</summary>
    public bool IsValid => _entry is not null;

    /// <summary>True while the listener is still registered.</summary>
    public bool IsActive => _entry is ListenerEntry { Removed: false } e && e.Owner is { IsReleased: false };

    /// <summary>Removes the listener (DOM 2.7 "remove an event listener"). Safe to call during dispatch: the listener is not called after this returns.</summary>
    public void Remove()
    {
        if (_entry is ListenerEntry e)
        {
            e.Owner?.Remove(e);
        }
    }

    /// <inheritdoc/>
    public bool Equals(ListenerToken other) => ReferenceEquals(_entry, other._entry);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ListenerToken t && Equals(t);

    /// <inheritdoc/>
    public override int GetHashCode() => _entry is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_entry);

    /// <summary>Equality.</summary>
    public static bool operator ==(ListenerToken left, ListenerToken right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(ListenerToken left, ListenerToken right) => !left.Equals(right);
}

/// <summary>
/// Implemented by the host's object for a node that is to own the node's event listeners and handlers, so that they live and die with
/// that object: a listener that refers to its own node then does not keep the object alive. See <see cref="EventHostHooks.GetListenerOwner"/>.
/// </summary>
public interface IEventListenerOwner
{
    /// <summary>The node's listeners, or null before there are any. Only the library sets it; the host keeps it and gives it back.</summary>
    EventListenerList? Listeners { get; set; }
}

// What the document keeps in place of a list a host object owns: the counts behind the quick answer "nobody listens", and the
// abort registrations, so that releasing the node can undo both after the object is gone. It refers to no callback.
internal sealed class ListenerTally(EventState state, ulong key)
{
    private readonly List<string> _types = new(1);
    private List<CancellationTokenRegistration>? _signals;

    public EventState State { get; private set; } = state;

    public ulong Key { get; private set; } = key;

    /// <summary>The node was released: the list, if anyone still holds it, has no listeners any more.</summary>
    public bool Released { get; private set; }

    public void Counted(string type, int delta)
    {
        if (Released)
        {
            return;
        }

        if (delta > 0)
        {
            _types.Add(type);
        }
        else
        {
            _types.Remove(type);
        }

        State.Counted(type, delta);
    }

    public void Signalled(CancellationTokenRegistration registration) => (_signals ??= []).Add(registration);

    public void Unsignalled(CancellationTokenRegistration registration) => _signals?.Remove(registration);

    // The list was in the document's own table until now, which has counted it already.
    public void TakeOver(string type, CancellationTokenRegistration registration)
    {
        _types.Add(type);
        if (registration != default)
        {
            Signalled(registration);
        }
    }

    public void MoveTo(EventState to, ulong key)
    {
        foreach (string type in _types)
        {
            State.Counted(type, -1);
            to.Counted(type, +1);
        }

        State = to;
        Key = key;
    }

    public void Release()
    {
        foreach (string type in _types)
        {
            State.Counted(type, -1);
        }

        if (_signals is not null)
        {
            foreach (CancellationTokenRegistration r in _signals)
            {
                r.Dispose();
            }
        }

        _types.Clear();
        _signals = null;
        Released = true;
    }
}

/// <summary>
/// The event listeners and handlers of one node. A host that owns a node's listeners (<see cref="IEventListenerOwner"/>) keeps this
/// object with its own object for the node; it has nothing for the host to read. Only the library creates one.
/// </summary>
/// <remarks>
/// One target's event listener list (DOM 2.7). Adding appends; removing marks the entry removed and, when no dispatch is walking the
/// list, compacts it. A dispatch walks the entries that existed when it started and skips the ones marked removed, which is the
/// DOM Standard's "clone the list, and check the removed flag" without the copy.
/// </remarks>
public sealed class EventListenerList
{
    private ListenerEntry[] _items = new ListenerEntry[4];
    private int _count;
    private int _walkers;
    private bool _dirty;
    // A node's list is counted by the document that keeps it, or through a tally when a host object owns it; a host target's by neither.
    private object? _counter;

    internal EventListenerList(EventState? state, ulong key = 0)
    {
        _counter = state;
        Key = key;
    }

    // The node key the document's own table has the list under.
    internal ulong Key { get; private set; }

    internal EventState? State => _counter as EventState;

    internal ListenerTally? Tally => _counter as ListenerTally;

    internal bool IsReleased => Tally is { Released: true };

    // From the document's table to a host object: the counts stay, the tally now remembers them.
    internal ListenerTally HandOver()
    {
        var tally = new ListenerTally((EventState)_counter!, Key);
        for (int i = 0; i < _count; i++)
        {
            if (!_items[i].Removed)
            {
                tally.TakeOver(_items[i].Type, _items[i].SignalRegistration);
            }
        }

        _counter = tally;
        return tally;
    }

    // Adoption into another document, for a list the document keeps.
    internal void MoveTo(EventState to, ulong key)
    {
        for (int i = 0; i < _count; i++)
        {
            if (!_items[i].Removed)
            {
                State?.Counted(_items[i].Type, -1);
                to.Counted(_items[i].Type, +1);
            }
        }

        _counter = to;
        Key = key;
    }

    internal void Signalled(ListenerEntry e) => Tally?.Signalled(e.SignalRegistration);

    private void Counted(string type, int delta)
    {
        if (_counter is EventState state)
        {
            state.Counted(type, delta);
        }
        else
        {
            (_counter as ListenerTally)?.Counted(type, delta);
        }
    }

    internal int Count => _count;

    internal ListenerEntry[] Items => _items;

    internal bool IsEmpty => _count == 0;

    /// <summary>Starts a walk over the entries present now; call <see cref="EndWalk"/> in a finally block.</summary>
    internal int BeginWalk()
    {
        _walkers++;
        return _count;
    }

    internal void EndWalk()
    {
        if (--_walkers == 0 && _dirty)
        {
            Compact();
        }
    }

    internal ListenerEntry? Find(string type, object key, bool capture)
    {
        for (int i = 0; i < _count; i++)
        {
            ListenerEntry e = _items[i];
            if (!e.Removed && !e.IsHandler && e.Capture == capture && string.Equals(e.Type, type, StringComparison.Ordinal) && Equals(e.Key, key))
            {
                return e;
            }
        }

        return null;
    }

    internal ListenerEntry? FindHandler(string type)
    {
        for (int i = 0; i < _count; i++)
        {
            ListenerEntry e = _items[i];
            if (!e.Removed && e.IsHandler && string.Equals(e.Type, type, StringComparison.Ordinal))
            {
                return e;
            }
        }

        return null;
    }

    internal void Add(ListenerEntry e)
    {
        if (_count == _items.Length)
        {
            Array.Resize(ref _items, _count * 2);
        }

        e.Owner = this;
        _items[_count++] = e;
        Counted(e.Type, +1);
    }

    internal void Remove(ListenerEntry e)
    {
        if (e.Removed)
        {
            return;
        }

        e.Removed = true;
        e.SignalRegistration.Dispose();
        Tally?.Unsignalled(e.SignalRegistration);
        Counted(e.Type, -1);
        if (_walkers == 0)
        {
            Compact();
        }
        else
        {
            _dirty = true;
        }
    }

    internal bool HasType(string type, bool nonPassiveOnly)
    {
        for (int i = 0; i < _count; i++)
        {
            ListenerEntry e = _items[i];
            if (!e.Removed && (!e.IsHandler || e.Callback is not null) && (!nonPassiveOnly || !e.Passive) && string.Equals(e.Type, type, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    internal void Clear()
    {
        for (int i = 0; i < _count; i++)
        {
            if (!_items[i].Removed)
            {
                _items[i].Removed = true;
                _items[i].SignalRegistration.Dispose();
                Tally?.Unsignalled(_items[i].SignalRegistration);
                Counted(_items[i].Type, -1);
            }
        }

        if (_walkers == 0)
        {
            Compact();
        }
        else
        {
            _dirty = true;
        }
    }

    private void Compact()
    {
        int w = 0;
        for (int i = 0; i < _count; i++)
        {
            if (!_items[i].Removed)
            {
                _items[w++] = _items[i];
            }
        }

        Array.Clear(_items, w, _count - w);
        _count = w;
        _dirty = false;
    }
}
