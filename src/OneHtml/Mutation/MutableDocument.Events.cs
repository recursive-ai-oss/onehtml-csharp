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

    // DOM 4.3.1 step 6: slotchange bubbles, is not composed, and is fired at each signalled slot that is still alive. Listener errors go
    // to the event hooks, so one slot cannot stop the next. Called from NotifyMutationObservers before the slot-change hooks run.
    private void FireSlotChangeEvent(MutableNode slot)
    {
        if (!slot.IsStale && EventDispatcher.HasListeners(slot, "slotchange"))
        {
            EventDispatcher.Dispatch(slot, new DomEvent("slotchange", bubbles: true));
        }
    }
}
