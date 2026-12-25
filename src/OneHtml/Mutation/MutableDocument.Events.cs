using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;

namespace RecursiveAI.OneHtml.Mutation;

// The event system's view of a working document: per-document listener tables and a few raw reads of the shadow columns.
// The event code lives in RecursiveAI.OneHtml.Events; this file is the only place it reaches into the node columns.
public sealed partial class MutableDocument
{
    private EventState? _events;

    internal EventState Events => _events ??= new EventState(this);

    internal EventState? EventsOrNull => _events;

    // DOM "adopt" keeps the node, so its listeners go with it. Called while src still holds the old subtree.
    private void TransferListeners(MutableDocument src, System.Collections.Generic.List<(int Old, int New)> pairs)
    {
        if (src._events is not { } from)
        {
            return;
        }

        foreach ((int old, int now) in pairs)
        {
            from.MoveTo(src.KeyOf(old), Events, KeyOf(now));
        }
    }

    /// <summary>
    /// The window-like host target that stands above the document node in event paths (HTML: the document's relevant global object).
    /// Null when the document has no browsing context, which is the default; the document node is then the top of every path.
    /// An event of type <c>load</c> never goes above the document (DOM 2.9, a document's get the parent algorithm).
    /// </summary>
    public HostEventTarget? EventWindow
    {
        get => _events?.Window;
        set => Events.Window = value;
    }

    /// <summary>
    /// The host hooks event dispatch uses on this document: the exception report, activation callbacks (link follow, form
    /// submission, popups) and focusability. Null means the defaults, which swallow listener exceptions and do nothing for the
    /// host-owned activation behaviours.
    /// </summary>
    public EventHostHooks? EventHooks
    {
        get => _events?.Hooks;
        set => Events.Hooks = value;
    }

    /// <summary>
    /// HTML 8.4.3 "erase all event listeners and handlers", given this document: removes every listener and event handler of the document and of
    /// every shadow-including descendant of it (open and closed shadow roots included), and of the window target when asked. Nodes outside the
    /// tree, template contents and host-registered activation behaviours are untouched. It is what <c>document.open()</c> does before it
    /// replaces the children (steps 9 and 10); <see cref="Parsing.DocumentOpenHost.EraseEventListeners"/> calls it by default.
    /// </summary>
    /// <param name="includeWindow">Also erase the listeners of <see cref="EventWindow"/> (step 10, when the document is the window's active document). Default false.</param>
    public void EraseAllEventListeners(bool includeWindow = false)
    {
        if (_events is null)
        {
            return;
        }

        // An explicit stack: the walk never follows input depth.
        var stack = new System.Collections.Generic.Stack<MutableNode>();
        stack.Push(Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            _events.Get(n)?.Clear();
            if (n.Kind == NodeKind.Element)
            {
                MutableNode sr = n.ShadowRoot;
                if (!sr.IsNull)
                {
                    stack.Push(sr);
                }
            }

            for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                stack.Push(c);
            }
        }

        if (includeWindow)
        {
            _events.Window?.ListenersOrNull?.Clear();
        }
    }

    // DOM 4.3.1 step 6: slotchange bubbles, is not composed, is made by the user agent (so isTrusted is true, DOM 2.2 "fire an event"), and is fired at each signalled slot that is still alive. Listener errors go
    // to the event hooks, so one slot cannot stop the next. Called from NotifyMutationObservers before the slot-change hooks run.
    private static void FireSlotChangeEvent(MutableNode slot)
    {
        if (!slot.IsStale && EventDispatcher.HasListeners(slot, "slotchange"))
        {
            EventDispatcher.Dispatch(slot, new DomEvent("slotchange", bubbles: true) { IsTrusted = true });
        }
    }
}
