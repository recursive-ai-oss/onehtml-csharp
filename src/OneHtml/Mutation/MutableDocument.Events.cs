using System;
using System.Collections.Generic;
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

    // A shadow host keeps its shadow root in the aux column and the root keeps its host in the owner column (see AuxOf).
    internal int ShadowRootOfSlot(int s) => _kind[s] == (byte)NodeKind.Element && _aux[s] >= 0 && _kind[_aux[s]] == (byte)NodeKind.ShadowRoot ? _aux[s] : -1;

    internal int HostOfRootSlot(int s) => _kind[s] == (byte)NodeKind.ShadowRoot ? _owner[s] : -1;

    internal bool RootHasBit(int root, int bit) => _kind[root] == (byte)NodeKind.ShadowRoot && (_dataOff[root] & bit) != 0;

    internal bool IsShadowRootSlot(int s) => _kind[s] == (byte)NodeKind.ShadowRoot;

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
    /// DOM 4.2.2 "signal a slot change": adds the slot to the document's signal slots and asks the host for a notification at its next
    /// microtask checkpoint (the same request a queued mutation record makes). <see cref="NotifyMutationObservers"/> then fires
    /// <c>slotchange</c> at each slot, once. Slot assignment code calls this when a slot's assigned nodes change.
    /// </summary>
    /// <param name="slot">The slot element.</param>
    public void SignalSlotChange(MutableNode slot)
    {
        Check(slot);
        List<MutableNode> list = Events.SignalSlots ??= [];
        if (!list.Contains(slot))
        {
            list.Add(slot);
        }

        if (!_moQueued)
        {
            _moQueued = true;
            MutationObserverMicrotaskRequested?.Invoke();
        }
    }

    private MutableNode[]? TakeSignalSlots()
    {
        List<MutableNode>? list = _events?.SignalSlots;
        if (list is null || list.Count == 0)
        {
            return null;
        }

        MutableNode[] a = list.ToArray();
        list.Clear();
        return a;
    }

    private void FireSlotChanges(MutableNode[]? signals = null)
    {
        signals ??= TakeSignalSlots();
        if (signals is null)
        {
            return;
        }

        // DOM 4.3.1 step 6: slotchange is a bubbling event, not composed, fired at each slot that is still alive. Listener errors are
        // reported through the event hooks, so one slot cannot stop the next.
        foreach (MutableNode slot in signals)
        {
            if (slot.IsStale || !EventDispatcher.HasListeners(slot, "slotchange"))
            {
                continue;
            }

            EventDispatcher.Dispatch(slot, new DomEvent("slotchange", bubbles: true));
        }
    }
}
