using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Events;

/// <summary>
/// DOM 2.9 "dispatch": builds the event path, runs the capturing and bubbling phases with retargeting through shadow trees, and runs
/// activation behaviour. One dispatcher serves nodes of a <see cref="MutableDocument"/> and <see cref="HostEventTarget"/>s alike.
/// </summary>
public static class EventDispatcher
{
    private const DomExceptionKind InvalidState = DomExceptionKind.InvalidStateError;

    private static readonly EventHostHooks s_defaultHooks = new();

    [ThreadStatic]
    private static TreePathItem<MutableNode>[]? t_scratch;

    /// <summary>
    /// The DOM <c>dispatchEvent</c> steps (DOM 2.9): computes the path up front, so listeners may change the tree, commit, or dispatch
    /// other events, runs the capturing then bubbling phases, then the activation behaviour of a <c>click</c>. A listener's exception is
    /// passed to <see cref="EventHostHooks.ReportException"/> and the dispatch continues. The event keeps its <see cref="DomEvent.Target"/> and
    /// related target as the last listener saw them, except that a target inside a shadow tree is cleared (DOM 2.9 "clearTargets").
    /// Allocates nothing for an event no listener on the path wants, and nothing per listener call.
    /// </summary>
    /// <param name="target">Where to dispatch.</param>
    /// <param name="e">The event. Set <see cref="DomEvent.RelatedTarget"/>, <see cref="DomEvent.IsTrusted"/> and <see cref="DomEvent.TimeStamp"/> first.</param>
    /// <param name="hooks">The host hooks; null uses the target document's, then the defaults.</param>
    /// <returns>False when a listener canceled the event (the DOM return value of <c>dispatchEvent</c>).</returns>
    /// <exception cref="DomException">The event is already being dispatched, or was never given a type (kind InvalidStateError).</exception>
    public static bool Dispatch(EventTargetRef target, DomEvent e, EventHostHooks? hooks = null) => Dispatch(target, e, hooks, default);

    /// <summary>
    /// Dispatches like <see cref="Dispatch(EventTargetRef, DomEvent, EventHostHooks?)"/> with the DOM Standard's legacy target override
    /// flag (DOM 2.9 "dispatch"). The HTML Standard sets it when it fires <c>load</c> and <c>pageshow</c> at a window: the path, the current
    /// target and the phase are the window's, but <see cref="DomEvent.Target"/> and <see cref="DomEvent.SrcElement"/> are the window's
    /// document. A host firing those two events passes the window as <paramref name="target"/> and the document's root node as
    /// <paramref name="targetOverride"/>.
    /// </summary>
    /// <remarks>
    /// The override stands in for the target as the target of the first item of the path, and nothing else: the path, the retargeting of the
    /// related and touch targets and the skip of a dispatch whose related target is the target all use <paramref name="target"/>. It holds
    /// for this dispatch only and is not kept by the event, except that <see cref="DomEvent.Target"/> still shows it afterwards, unless it
    /// is inside a shadow tree (cleared like any such target). The library does not check the two arguments against each other: for a
    /// target that is not a window, or an override that is not a document, the override is shown as given in the same way. The DOM
    /// Standard never does that, so only the two window events are meant to use it.
    /// </remarks>
    /// <param name="target">Where to dispatch.</param>
    /// <param name="e">The event, as for the other overload.</param>
    /// <param name="hooks">The host hooks; null uses the target document's, then the defaults. A window has no document to take them from.</param>
    /// <param name="targetOverride">What the event reports as its target; the default value means no override.</param>
    /// <returns>False when a listener canceled the event.</returns>
    /// <exception cref="DomException">The event is already being dispatched, or was never given a type (kind InvalidStateError).</exception>
    public static bool Dispatch(EventTargetRef target, DomEvent e, EventHostHooks? hooks, EventTargetRef targetOverride)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (target.IsNull)
        {
            throw new ArgumentException("The target is the null target.", nameof(target));
        }

        if (e.IsDispatching || !e.IsInitialized)
        {
            throw new DomException(InvalidState, e.IsDispatching ? "The event is already being dispatched." : "The event has not been initialized with a type.");
        }

        EventState? st = null;
        if (target.IsNode)
        {
            _ = target.Node.Kind; // throws for a released node before anything changes
            st = target.Node.Document!.Events;
            hooks ??= st.Hooks;
        }

        if (targetOverride.IsNode)
        {
            _ = targetOverride.Node.Kind; // as for the target: a released node throws before anything changes
        }

        hooks ??= s_defaultHooks;
        if (st is null)
        {
            return DispatchCore(target, e, hooks, st, targetOverride);
        }

        st.BeginDispatch();
        try
        {
            return DispatchCore(target, e, hooks, st, targetOverride);
        }
        finally
        {
            st.EndDispatch();
        }
    }

    private static bool DispatchCore(EventTargetRef target, DomEvent e, EventHostHooks hooks, EventState? st, EventTargetRef targetOverride)
    {
        e.SetDispatching(true);
        e.NonPassiveListenerInvoked = false;
        e.ResetPath();
        e.EventPhase = EventPhase.None;
        MutableNode originalTargetNode = target.Node;
        EventTargetRef activationTarget = default;
        object? activationState = null;
        bool clearTargets = false;
        try
        {
            BuildPath(target, e, st);
            int count = e.PathCount;
            PathItem[] path = e.PathArray;

            // DOM 2.9 "dispatch": the first item is appended with targetOverride, which is the target unless the legacy flag is set.
            if (!targetOverride.IsNull && count > 0)
            {
                path[0].ShadowAdjusted = targetOverride;
            }

            bool isActivationEvent = e is MouseEvent && e.Type == "click";
            if (isActivationEvent && st is not null)
            {
                for (int i = 0; i < count; i++)
                {
                    EventTargetRef inv = path[i].Invocation;
                    if (inv.IsNode && BuiltInActivation.Has(inv.Node, st) && (i == 0 || !path[i].ShadowAdjusted.IsNull || e.Bubbles))
                    {
                        activationTarget = inv;
                        break;
                    }
                }
            }

            clearTargets = count > 0 ? ComputeClearTargets(e, count) : InShadowTree(e.RelatedTarget);

            if (!activationTarget.IsNull)
            {
                activationState = BuiltInActivation.LegacyPre(activationTarget.Node, e, st!);
            }

            for (int i = count - 1; i >= 0; i--)
            {
                e.EventPhase = path[i].ShadowAdjusted.IsNull ? EventPhase.Capturing : EventPhase.AtTarget;
                Invoke(e, i, capturing: true, hooks);
                path = e.PathArray;
            }

            for (int i = 0; i < count; i++)
            {
                if (path[i].ShadowAdjusted.IsNull)
                {
                    if (!e.Bubbles)
                    {
                        continue;
                    }

                    e.EventPhase = EventPhase.Bubbling;
                }
                else
                {
                    e.EventPhase = EventPhase.AtTarget;
                }

                Invoke(e, i, capturing: false, hooks);
                path = e.PathArray;
            }
        }
        finally
        {
            e.EventPhase = EventPhase.None;
            e.CurrentTarget = default;
            e.ReleasePath();
            e.SetDispatching(false);
            e.ClearFlagsAfterDispatch();
            if (clearTargets)
            {
                e.Target = default;
                e.RelatedTarget = default;
                ClearTouches(e);
            }
        }

        // A listener may have released the element. There is then nothing left to activate or to revert.
        if (!activationTarget.IsNull && !activationTarget.Node.IsStale)
        {
            if (!e.DefaultPrevented)
            {
                BuiltInActivation.Activate(activationTarget.Node, e, originalTargetNode, hooks, st!);
            }
            else
            {
                BuiltInActivation.LegacyCanceled(activationTarget.Node, e, activationState, st!);
            }
        }

        return !e.DefaultPrevented;
    }

    // ---- the path ----

    private static void BuildPath(EventTargetRef target, DomEvent e, EventState? st)
    {
        EventTargetRef related = e.RelatedTarget;
        if (target.IsHost)
        {
            BuildHostPath(target, e, related);
            return;
        }

        TreePathItem<MutableNode>[] items = t_scratch ??= new TreePathItem<MutableNode>[16];
        MutableNode relNode = related.IsNode ? related.Node : default;
        int n = TreeAlgo<MutableNode, MutableNav>.BuildPath(target.Node, relNode, e.Composed, ref items, out bool reachedTop);
        t_scratch = items;
        for (int i = 0; i < n; i++)
        {
            ref TreePathItem<MutableNode> it = ref items[i];
            e.AppendPath(new PathItem
            {
                Invocation = it.Invocation,
                ShadowAdjusted = it.ShadowAdjusted,
                Related = related.IsHost ? related : it.Related,
                InvocationInShadowTree = it.InvocationInShadowTree,
                RootOfClosedTree = it.RootOfClosedTree,
                SlotInClosedTree = it.SlotInClosedTree,
            });
        }

        if (n > 0 && reachedTop && st is not null)
        {
            MutableNode top = items[n - 1].Invocation;
            if (top.Kind == NodeKind.Document && st.Window is { } window && e.Type != "load")
            {
                AppendHostItems(e, window, related);
            }
        }

        // Lists that host objects own are fetched now: holding them and their objects keeps the path's listeners, even for a node that
        // is adopted while the event is on its way. A node without one now is looked up again when its turn comes.
        if (st is { HasOwnedLists: true })
        {
            PathItem[] path = e.PathArray;
            for (int i = 0; i < n; i++)
            {
                if (st.GetOwned(path[i].Invocation.Node, out IEventListenerOwner? owner) is { } owned)
                {
                    e.SetOwned(i, owned, owner!);
                }
            }
        }

        FillTouches(e, n);

        // The thread keeps the buffer; the nodes in it must not stay reachable from there.
        Array.Clear(items);
    }

    private static void BuildHostPath(EventTargetRef target, DomEvent e, EventTargetRef related)
    {
        // A host target is its own shadow-adjusted target. Retargeting a node against a non-node climbs out of every shadow tree (DOM 4.8).
        EventTargetRef rel = RelatedForHost(related);
        if (!(target != rel || target == related))
        {
            return;
        }

        e.AppendPath(new PathItem { Invocation = target, ShadowAdjusted = target, Related = rel });
        AppendHostItems(e, target.Host!.GetTheParent(e).Host, related);
        FillTouches(e, e.PathCount);
    }

    private static EventTargetRef RelatedForHost(EventTargetRef related) =>
        related.IsNode ? new EventTargetRef(TreeAlgo<MutableNode, MutableNav>.Retarget(related.Node, default)) : related;

    // The host targets above a node tree or a host target, each with no shadow-adjusted target of its own, as DOM 2.9 does for a Window
    // parent. The walk stops where a host is the retargeted related target.
    private static void AppendHostItems(DomEvent e, HostEventTarget? first, EventTargetRef related)
    {
        HostEventTarget? p = first;
        int guard = 0;
        while (p is not null)
        {
            EventTargetRef rel = RelatedForHost(related);
            if (new EventTargetRef(p) == rel)
            {
                return;
            }

            e.AppendPath(new PathItem { Invocation = p, ShadowAdjusted = default, Related = rel });
            if (++guard > 1024)
            {
                throw new DomException(DomExceptionKind.LimitExceeded, "A host event target chain is longer than 1024 targets.");
            }

            p = p.GetTheParent(e).Host;
        }
    }

    private static void FillTouches(DomEvent e, int pathCount)
    {
        int tc = e.TouchTargetCount;
        if (tc == 0 || pathCount == 0)
        {
            return;
        }

        EventTargetRef[] store = e.TouchPaths(tc * (pathCount + 1));
        // The original targets live in the last row, so each listener sees its own retargeted copy and the event can be restored.
        for (int j = 0; j < tc; j++)
        {
            store[tc * pathCount + j] = e.GetTouchTarget(j);
        }

        PathItem[] path = e.PathArray;
        for (int i = 0; i < pathCount; i++)
        {
            for (int j = 0; j < tc; j++)
            {
                EventTargetRef t = store[tc * pathCount + j];
                if (t.IsNode)
                {
                    MutableNode against = path[i].Invocation.IsNode ? path[i].Invocation.Node : default;
                    t = TreeAlgo<MutableNode, MutableNav>.Retarget(t.Node, against);
                }

                store[i * tc + j] = t;
            }
        }

        e.TouchRows = pathCount;
    }

    private static void RestoreTouches(DomEvent e)
    {
        int tc = e.TouchTargetCount;
        if (tc == 0 || e.TouchRows == 0)
        {
            return;
        }

        EventTargetRef[] store = e.TouchPaths(0);
        for (int j = 0; j < tc; j++)
        {
            e.SetTouchTarget(j, store[tc * e.TouchRows + j]);
        }

        e.TouchRows = 0;
    }

    private static void ClearTouches(DomEvent e)
    {
        int tc = e.TouchTargetCount;
        for (int j = 0; j < tc; j++)
        {
            e.SetTouchTarget(j, default);
        }
    }

    private static bool ComputeClearTargets(DomEvent e, int count)
    {
        PathItem[] path = e.PathArray;
        int idx = count - 1;
        while (idx >= 0 && path[idx].ShadowAdjusted.IsNull)
        {
            idx--;
        }

        if (idx < 0)
        {
            return false;
        }

        if (InShadowTree(path[idx].ShadowAdjusted) || InShadowTree(path[idx].Related))
        {
            return true;
        }

        int tc = e.TouchTargetCount;
        if (tc > 0)
        {
            EventTargetRef[] store = e.TouchPaths(0);
            for (int j = 0; j < tc; j++)
            {
                if (InShadowTree(store[idx * tc + j]))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool InShadowTree(EventTargetRef t)
    {
        if (!t.IsNode)
        {
            return false;
        }

        MutableNode root = TreeAlgo<MutableNode, MutableNav>.Root(t.Node);
        return root.Kind == NodeKind.ShadowRoot;
    }

    // ---- invoking listeners ----

    private static void Invoke(DomEvent e, int index, bool capturing, EventHostHooks hooks)
    {
        PathItem[] path = e.PathArray;
        int j = index;
        while (j > 0 && path[j].ShadowAdjusted.IsNull)
        {
            j--;
        }

        e.Target = path[j].ShadowAdjusted;
        e.RelatedTarget = path[index].Related;
        int tc = e.TouchTargetCount;
        if (tc > 0)
        {
            EventTargetRef[] store = e.TouchPaths(0);
            for (int k = 0; k < tc; k++)
            {
                e.SetTouchTarget(k, store[index * tc + k]);
            }
        }

        if (e.StopPropagationFlag)
        {
            return;
        }

        EventTargetRef current = path[index].Invocation;
        e.CurrentTarget = current;
        EventListenerList? list = e.OwnedList(index)
            ?? (current.IsNode ? current.Node.Document!.EventsOrNull?.Get(current.Node) : current.Host!.ListenersOrNull);
        if (list is null || list.IsEmpty)
        {
            // Nothing to call; the legacy-name retry below finds nothing either.
            return;
        }

        bool inShadow = path[index].InvocationInShadowTree;
        bool found = InnerInvoke(e, list, capturing, inShadow, hooks);
        if (!found && LegacyType(e.Type, e.IsTrusted) is { } legacy)
        {
            string original = e.Type;
            e.SetTypeInternal(legacy);
            InnerInvoke(e, list, capturing, inShadow, hooks);
            e.SetTypeInternal(original);
        }
    }

    // The name a target's listeners are tried under when it has none for the event's own type. DOM 2.9 "invoke" lists the four animation and
    // transition names, for trusted events only. wheel to mousewheel is not in the Standard: browsers do it, for events made by script too.
    private static string? LegacyType(string type, bool trusted) => type switch
    {
        "wheel" => "mousewheel",
        "animationend" when trusted => "webkitAnimationEnd",
        "animationiteration" when trusted => "webkitAnimationIteration",
        "animationstart" when trusted => "webkitAnimationStart",
        "transitionend" when trusted => "webkitTransitionEnd",
        _ => null,
    };

    private static bool InnerInvoke(DomEvent e, EventListenerList list, bool capturing, bool inShadowTree, EventHostHooks hooks)
    {
        _ = inShadowTree; // only decides the window's "current event" attribute, which is the script runtime's
        bool found = false;
        int n = list.BeginWalk();
        try
        {
            string type = e.Type;
            for (int i = 0; i < n; i++)
            {
                ListenerEntry l = list.Items[i];
                if (l.Removed || !string.Equals(l.Type, type, StringComparison.Ordinal))
                {
                    continue;
                }

                found = true;
                if (capturing ? !l.Capture : l.Capture)
                {
                    continue;
                }

                EventCallback? cb = l.Callback;
                if (l.Once)
                {
                    list.Remove(l);
                }

                if (cb is null)
                {
                    continue;
                }

                if (l.Passive)
                {
                    e.SetInPassive(true);
                }
                else
                {
                    e.NonPassiveListenerInvoked = true;
                }

                try
                {
                    cb(e);
                }
                catch (Exception ex)
                {
                    hooks.ReportException(ex, e, e.CurrentTarget);
                }

                e.SetInPassive(false);
                if (e.StopImmediate)
                {
                    break;
                }
            }
        }
        finally
        {
            list.EndWalk();
        }

        return found;
    }

    // ---- listener presence ----

    /// <summary>
    /// A cheap, conservative answer to "can a listener of this type run for an event dispatched here?": true when any node of the target's
    /// document has a listener of the type, or any host target above the document does. It builds no path and allocates nothing; a false
    /// answer means no event object needs to be made.
    /// </summary>
    /// <param name="target">Where the event would be dispatched.</param>
    /// <param name="type">The event type.</param>
    public static bool HasListeners(EventTargetRef target, string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return HasAny(target, type) || (LegacyType(type, true) is { } legacy && HasAny(target, legacy));
    }

    private static bool HasAny(EventTargetRef target, string type)
    {
        if (target.IsHost)
        {
            for (HostEventTarget? h = target.Host; h is not null;)
            {
                if (h.HasListeners(type))
                {
                    return true;
                }

                EventTargetRef p = h.GetTheParent(NullProbe.Instance);
                h = p.Host;
            }

            return false;
        }

        EventState? st = target.Node.Document?.EventsOrNull;
        if (st is null)
        {
            return false;
        }

        if (st.AnyListener(type))
        {
            return true;
        }

        for (HostEventTarget? h = st.Window; h is not null;)
        {
            if (h.HasListeners(type))
            {
                return true;
            }

            EventTargetRef p = h.GetTheParent(NullProbe.Instance);
            h = p.Host;
        }

        return false;
    }

    /// <summary>
    /// True when a listener that is not passive is registered for the event's type at any point of the path an event dispatched at the
    /// target would take. Hosts ask this for <c>wheel</c> and <c>touchstart</c> style events before scrolling, since only non-passive
    /// listeners can cancel them. Builds the path (no allocation in steady state) and does not dispatch.
    /// </summary>
    /// <param name="target">Where the event would be dispatched.</param>
    /// <param name="e">An initialized event: its type, composed flag and related target decide the path.</param>
    public static bool HasNonPassiveListeners(EventTargetRef target, DomEvent e)
    {
        ArgumentNullException.ThrowIfNull(e);
        if (e.IsDispatching)
        {
            throw new DomException(InvalidState, "The event is being dispatched.");
        }

        EventState? st = target.IsNode ? target.Node.Document!.Events : null;
        e.ResetPath();
        try
        {
            BuildPath(target, e, st);
            PathItem[] path = e.PathArray;
            for (int i = 0; i < e.PathCount; i++)
            {
                EventTargetRef inv = path[i].Invocation;
                EventListenerList? l = e.OwnedList(i) ?? (inv.IsNode ? inv.Node.Document!.EventsOrNull?.Get(inv.Node) : inv.Host!.ListenersOrNull);
                if (l is not null && (l.HasType(e.Type, true)
                    || (LegacyType(e.Type, e.IsTrusted) is { } legacy && !l.HasType(e.Type, false) && l.HasType(legacy, true))))
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            e.ReleasePath();
            RestoreTouches(e);
        }
    }

    private sealed class NullProbe : DomEvent
    {
        public static readonly NullProbe Instance = new();
    }
}
