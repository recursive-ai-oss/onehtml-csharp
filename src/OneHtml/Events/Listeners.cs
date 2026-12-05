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
    public ListenerList? Owner;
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
    public bool IsActive => _entry is ListenerEntry { Removed: false };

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
/// One target's event listener list (DOM 2.7). Adding appends; removing marks the entry removed and, when no dispatch is walking the
/// list, compacts it. A dispatch walks the entries that existed when it started and skips the ones marked removed, which is the
/// DOM Standard's "clone the list, and check the removed flag" without the copy.
/// </summary>
internal sealed class ListenerList
{
    private ListenerEntry[] _items = new ListenerEntry[4];
    private int _count;
    private int _walkers;
    private bool _dirty;
    private readonly EventState? _owner;

    public ListenerList(EventState? owner) => _owner = owner;

    public int Count => _count;

    public ListenerEntry[] Items => _items;

    public bool IsEmpty => _count == 0;

    /// <summary>Starts a walk over the entries present now; call <see cref="EndWalk"/> in a finally block.</summary>
    public int BeginWalk()
    {
        _walkers++;
        return _count;
    }

    public void EndWalk()
    {
        if (--_walkers == 0 && _dirty)
        {
            Compact();
        }
    }

    public ListenerEntry? Find(string type, object key, bool capture)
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

    public ListenerEntry? FindHandler(string type)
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

    public void Add(ListenerEntry e)
    {
        if (_count == _items.Length)
        {
            Array.Resize(ref _items, _count * 2);
        }

        e.Owner = this;
        _items[_count++] = e;
        _owner?.Counted(e.Type, +1);
    }

    public void Remove(ListenerEntry e)
    {
        if (e.Removed)
        {
            return;
        }

        e.Removed = true;
        e.SignalRegistration.Dispose();
        _owner?.Counted(e.Type, -1);
        if (_walkers == 0)
        {
            Compact();
        }
        else
        {
            _dirty = true;
        }
    }

    public bool HasType(string type, bool nonPassiveOnly)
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

    public void Clear()
    {
        for (int i = 0; i < _count; i++)
        {
            if (!_items[i].Removed)
            {
                _items[i].Removed = true;
                _items[i].SignalRegistration.Dispose();
                _owner?.Counted(_items[i].Type, -1);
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
