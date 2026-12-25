using System;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Events;

internal static class ListenerOps
{
    public static ListenerToken Add(HostEventTarget host, string type, EventCallback callback, ListenerOptions options, object? key) =>
        AddCore(host.ListenersOrCreate, type, callback, options, key, host.IsGlobalObject);

    public static ListenerToken Add(MutableNode node, string type, EventCallback callback, ListenerOptions options, object? key)
    {
        if (node.IsNull)
        {
            throw new ArgumentException("The node is the null node.", nameof(node));
        }

        // Resolve the node first so a released node throws before anything is registered.
        _ = node.Kind;
        return AddCore(node.Document!.Events.GetOrCreate(node), type, callback, options, key, IsPassiveDefaultTarget(node));
    }

    // DOM 2.7 "default passive value": true for a window, a document, a document element or a body, for touch and wheel events.
    private static bool IsPassiveDefaultTarget(MutableNode node)
    {
        if (node.Kind == NodeKind.Document)
        {
            return true;
        }

        if (node.Kind != NodeKind.Element)
        {
            return false;
        }

        MutableNode docEl = node.Document!.DocumentElement;
        if (node == docEl)
        {
            return true;
        }

        return node.LocalName == "body" && node.Namespace == ElementNamespace.Html && !docEl.IsNull && node.Parent == docEl && FirstBody(docEl) == node;
    }

    private static MutableNode FirstBody(MutableNode docEl)
    {
        for (MutableNode c = docEl.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element && c.Namespace == ElementNamespace.Html && (c.LocalName == "body" || c.LocalName == "frameset"))
            {
                return c;
            }
        }

        return default;
    }

    private static bool IsPassiveDefaultType(string type) => type is "touchstart" or "touchmove" or "wheel" or "mousewheel";

    private static ListenerToken AddCore(EventListenerList list, string type, EventCallback callback, ListenerOptions o, object? key, bool passiveDefaultTarget)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(callback);
        if (o.Signal.IsCancellationRequested)
        {
            return default;
        }

        object k = key ?? callback;
        if (list.Find(type, k, o.Capture) is not null)
        {
            return default;
        }

        var e = new ListenerEntry
        {
            Type = type,
            Callback = callback,
            Key = k,
            Capture = o.Capture,
            Once = o.Once,
            Passive = o.Passive ?? (passiveDefaultTarget && IsPassiveDefaultType(type)),
        };
        list.Add(e);
        if (o.Signal.CanBeCanceled)
        {
            // The signal can outlive the node by far and must not keep the callback, or through it the node, alive: the list does that.
            e.SignalRegistration = o.Signal.Register(
                static s =>
                {
                    if (((WeakReference<ListenerEntry>)s!).TryGetTarget(out ListenerEntry? entry))
                    {
                        entry.Owner?.Remove(entry);
                    }
                },
                new WeakReference<ListenerEntry>(e));
            list.Signalled(e);
        }

        return new ListenerToken(e);
    }

    public static bool Remove(HostEventTarget host, string type, object key, bool capture) => host.ListenersOrNull is { } l && RemoveCore(l, type, key, capture);

    public static bool Remove(MutableNode node, string type, object key, bool capture)
    {
        _ = node.Kind;
        return node.Document!.Events.Get(node) is { } l && RemoveCore(l, type, key, capture);
    }

    private static bool RemoveCore(EventListenerList list, string type, object key, bool capture)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(key);
        if (list.Find(type, key, capture) is { } e)
        {
            list.Remove(e);
            return true;
        }

        return false;
    }

    public static void SetHandler(HostEventTarget host, string type, EventCallback? handler) =>
        SetHandlerCore(handler is null ? host.ListenersOrNull : host.ListenersOrCreate, type, handler, host.IsGlobalObject);

    public static void SetHandler(MutableNode node, string type, EventCallback? handler)
    {
        _ = node.Kind;
        EventState st = node.Document!.Events;
        SetHandlerCore(handler is null ? st.Get(node) : st.GetOrCreate(node), type, handler, IsPassiveDefaultTarget(node));
    }

    // HTML 8.1.8.1: setting a handler activates it (one listener at the end of the list), setting it again replaces the callback
    // where it stands, and setting null deactivates it (the listener is removed, so a later set goes to the end again).
    private static void SetHandlerCore(EventListenerList? list, string type, EventCallback? handler, bool passiveDefaultTarget)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (list is null)
        {
            return;
        }

        ListenerEntry? e = list.FindHandler(type);
        if (handler is null)
        {
            if (e is not null)
            {
                list.Remove(e);
            }

            return;
        }

        if (e is not null)
        {
            e.Callback = handler;
            return;
        }

        list.Add(new ListenerEntry { Type = type, Callback = handler, IsHandler = true, Passive = passiveDefaultTarget && IsPassiveDefaultType(type) });
    }
}

/// <summary>
/// DomEvent target operations on a <see cref="MutableNode"/> (DOM 2.7 <c>EventTarget</c>). Listener tables are kept per document,
/// indexed by node slot, so a node without listeners costs nothing. A released node's listeners are dropped when its slot is reused.
/// </summary>
public static class NodeEvents
{
    /// <summary>
    /// DOM 2.7 <c>addEventListener</c>. A listener with the same type, key and capture flag as one already present is not added. When the
    /// options' signal is already canceled nothing is added; when it is canceled later the listener is removed.
    /// </summary>
    /// <param name="node">The target.</param>
    /// <param name="type">The event type, compared ordinally.</param>
    /// <param name="callback">The callback.</param>
    /// <param name="options">Capture, once, passive and signal.</param>
    /// <param name="key">What identifies the listener for the duplicate check and removal; the callback itself when null. A script runtime passes the script callback object here.</param>
    /// <returns>A token for the new listener, or the default token when nothing was added.</returns>
    public static ListenerToken AddEventListener(this MutableNode node, string type, EventCallback callback, ListenerOptions options = default, object? key = null) =>
        ListenerOps.Add(node, type, callback, options, key);

    /// <summary>DOM 2.7 <c>removeEventListener</c>.</summary>
    /// <param name="node">The target.</param>
    /// <param name="type">The event type.</param>
    /// <param name="callbackOrKey">The callback or key given to add.</param>
    /// <param name="capture">The capture flag.</param>
    /// <returns>True when a listener was removed.</returns>
    public static bool RemoveEventListener(this MutableNode node, string type, object callbackOrKey, bool capture = false) =>
        ListenerOps.Remove(node, type, callbackOrKey, capture);

    /// <summary>
    /// Sets or clears an event handler IDL attribute such as <c>onclick</c> (HTML 8.1.8.1). The first non-null value registers one
    /// listener at the end of the list; later values replace its callback in place, so its position among the other listeners stays;
    /// null removes the listener. A script runtime calls this for the attribute and for the content attribute once it has compiled it.
    /// </summary>
    /// <param name="node">The target.</param>
    /// <param name="type">The event type without the "on" prefix.</param>
    /// <param name="handler">The handler, or null.</param>
    public static void SetEventHandler(this MutableNode node, string type, EventCallback? handler) => ListenerOps.SetHandler(node, type, handler);

    /// <summary>The current event handler for the type, or null.</summary>
    /// <param name="node">The target.</param>
    /// <param name="type">The event type.</param>
    public static EventCallback? GetEventHandler(this MutableNode node, string type)
    {
        _ = node.Kind;
        return node.Document!.Events.Get(node)?.FindHandler(type)?.Callback;
    }

    /// <summary>True when a listener of the type is registered on this node.</summary>
    /// <param name="node">The node.</param>
    /// <param name="type">The event type.</param>
    public static bool HasEventListeners(this MutableNode node, string type)
    {
        _ = node.Kind;
        return node.Document!.Events.Get(node) is { IsEmpty: false } l && l.HasType(type, false);
    }

    /// <summary>Removes every listener and handler of the node (HTML "erase all event listeners and handlers").</summary>
    /// <param name="node">The node.</param>
    public static void RemoveAllEventListeners(this MutableNode node)
    {
        _ = node.Kind;
        node.Document!.Events.Get(node)?.Clear();
    }

    /// <summary>DOM 2.7 <c>dispatchEvent</c>; see <see cref="EventDispatcher.Dispatch(EventTargetRef, DomEvent, EventHostHooks?)"/>.</summary>
    /// <param name="node">The target.</param>
    /// <param name="e">The event.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    /// <returns>False when the event was canceled.</returns>
    public static bool DispatchEvent(this MutableNode node, DomEvent e, EventHostHooks? hooks = null) => EventDispatcher.Dispatch(node, e, hooks);

    /// <summary>
    /// Registers extra activation behaviour for an element (a host-owned control), or clears it with null. It makes the element an
    /// activation target for <c>click</c> events and runs after the built-in behaviour the element's name has.
    /// </summary>
    /// <param name="node">The element.</param>
    /// <param name="behavior">The behaviour, or null.</param>
    public static void SetActivationBehavior(this MutableNode node, ActivationBehavior? behavior)
    {
        _ = node.Kind;
        node.Document!.Events.SetActivation(node, behavior);
    }

    /// <summary>
    /// The HTML <c>click()</c> method: does nothing for a disabled form control; otherwise dispatches a synthetic, untrusted <c>click</c>
    /// <see cref="PointerEvent"/> (<see cref="PointerEvent.CreateSyntheticClick"/>) that bubbles, is cancelable and composed, so activation behaviour runs (HTML 4.10.18.5 and DOM 2.9).
    /// </summary>
    /// <param name="node">The element.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    public static void Click(this MutableNode node, EventHostHooks? hooks = null)
    {
        if (BuiltInActivation.IsDisabled(node))
        {
            return;
        }

        EventDispatcher.Dispatch(node, PointerEvent.CreateSyntheticClick(), hooks);
    }
}
