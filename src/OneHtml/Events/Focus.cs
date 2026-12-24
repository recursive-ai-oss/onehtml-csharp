using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Events;

/// <summary>
/// HTML focus management over a live document: the focusable-area rules, a shadow host's focus delegate, the sequential focus
/// navigation order, and the focus update steps with the events they fire. The host decides when focus moves; this class says what
/// moves and what is dispatched. Rendering is the host's: override <see cref="EventHostHooks.IsFocusable"/> to leave out boxes that
/// are not rendered.
/// </summary>
public static class Focus
{
    private static readonly EventHostHooks s_defaults = new();

    // A popover that is showing is in the top layer state the host reported (MutableDocument.SetFormState with FormStateKind.PopoverOpen).
    private static Func<MutableNode, bool>? PopoverTest(MutableDocument doc) => !doc.HasFormStates ? null : n => doc.GetFormState(n, FormStateKind.PopoverOpen) is true;

    /// <summary>
    /// The markup-only test for a focusable area (HTML 6.6.2): an element with a valid tabindex, or a link with an href, a button,
    /// select, textarea or iframe, a visible input, the first summary of a details, or an editing host; not disabled and not a shadow
    /// host that delegates focus. It knows nothing about rendering or inertness.
    /// </summary>
    /// <param name="element">The element.</param>
    public static bool IsFocusableByMarkup(MutableNode element) =>
        FocusAlgo<MutableNode, MutableNav>.IsFocusableByMarkup(element, BuiltInActivation.IsDisabled);

    /// <summary>The element's tabindex value (HTML 6.6.3), or null when the attribute is absent or not an integer.</summary>
    /// <param name="element">The element.</param>
    public static int? TabIndexValue(MutableNode element) => FocusAlgo<MutableNode, MutableNav>.TabIndex(element);

    /// <summary>
    /// HTML 6.6.4 "focus delegate": for a shadow host whose root delegates focus, the first focusable area among the root's descendants
    /// (an autofocus candidate first), looking through nested delegating hosts; the null node for a host that does not delegate, and
    /// when nothing is focusable.
    /// </summary>
    /// <param name="host">The shadow host.</param>
    /// <param name="trigger">What caused the focus change.</param>
    /// <param name="hooks">Supplies the focusability test; null uses the document's hooks.</param>
    public static MutableNode FocusDelegate(MutableNode host, FocusTrigger trigger = FocusTrigger.Other, EventHostHooks? hooks = null)
    {
        hooks ??= host.Document!.EventHooks ?? s_defaults;
        return FocusAlgo<MutableNode, MutableNav>.FocusDelegate(host, trigger, hooks.IsFocusable);
    }

    /// <summary>
    /// The sequential focus navigation order of a tree (HTML 6.6.5): the focusable areas in the flattened tabindex-ordered focus
    /// navigation scope of the document, where shadow hosts and slots own scopes. Elements with a negative tabindex are left out,
    /// positive ones come first in ascending order. The host drops what it will not focus (rendering).
    /// </summary>
    /// <param name="root">The document (or the root of a tree).</param>
    /// <param name="into">Receives the elements in order; cleared first.</param>
    /// <param name="hooks">Supplies the focusability test; null uses the document's hooks.</param>
    /// <param name="maxItems">The most elements to return.</param>
    public static void SequentialOrder(MutableNode root, List<MutableNode> into, EventHostHooks? hooks = null, int maxItems = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(into);
        hooks ??= root.Document!.EventHooks ?? s_defaults;
        into.Clear();
        FocusAlgo<MutableNode, MutableNav>.SequentialOrder(root, hooks.IsFocusable, into, maxItems, PopoverTest(root.Document!));
    }

    /// <summary>
    /// The element Tab (<paramref name="forward"/>) or Shift+Tab moves focus to from <paramref name="start"/> (HTML 6.6.5 "sequential
    /// navigation search algorithm"), or the null node at either end. Works from an element that is not in the order too: it is placed by
    /// tree order within its scope, then within the scope of the host or slot it climbs to.
    /// </summary>
    /// <param name="root">The document.</param>
    /// <param name="start">The element that has focus.</param>
    /// <param name="forward">True for Tab.</param>
    /// <param name="hooks">Supplies the focusability test; null uses the document's hooks.</param>
    public static MutableNode NextSequential(MutableNode root, MutableNode start, bool forward = true, EventHostHooks? hooks = null)
    {
        hooks ??= root.Document!.EventHooks ?? s_defaults;
        return FocusAlgo<MutableNode, MutableNav>.NextSequential(root, start, forward, hooks.IsFocusable, PopoverTest(root.Document!));
    }

    /// <summary>The element that has focus in the document, or the null node; a focused element that was released or left the document is not reported.</summary>
    /// <param name="document">The document.</param>
    public static MutableNode FocusedElement(MutableDocument document)
    {
        MutableNode f = document.EventsOrNull?.Focused ?? default;
        return f.IsNull || f.IsStale || !f.IsConnected ? default : f;
    }

    /// <summary>
    /// <c>documentOrShadowRoot.activeElement</c> (HTML 6.6.6): the focused element retargeted against the scope, or the null node when the
    /// focus is not in this tree scope.
    /// </summary>
    /// <param name="scope">A document or a shadow root.</param>
    public static MutableNode ActiveElement(MutableNode scope)
    {
        MutableNode f = FocusedElement(scope.Document!);
        if (f.IsNull)
        {
            return default;
        }

        MutableNode c = TreeAlgo<MutableNode, MutableNav>.Retarget(f, scope);
        return !c.IsNull && TreeAlgo<MutableNode, MutableNav>.Root(c) == scope && c.Kind == NodeKind.Element ? c : default;
    }

    /// <summary>
    /// The focusing steps (HTML 6.6.4) for an element: resolves a delegating shadow host to its delegate, then runs the focus update
    /// steps. Does nothing when the element is not focusable and has no delegate, is inert, or already has focus.
    /// </summary>
    /// <param name="target">The element to focus.</param>
    /// <param name="trigger">What caused the focus change.</param>
    /// <param name="timeStamp">The host's clock reading for the events.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    /// <returns>True when the element (or its delegate) now has focus.</returns>
    public static bool FocusElement(MutableNode target, FocusTrigger trigger = FocusTrigger.Other, double timeStamp = 0, EventHostHooks? hooks = null) =>
        FocusCore(target, trigger, timeStamp, hooks, null);

    /// <summary>
    /// <see cref="FocusElement"/> that also records how focus arrived (<see cref="MutableDocument.FocusSource"/>), which decides <c>:focus-visible</c>:
    /// <see cref="FocusSource.Keyboard"/> for Tab and script, <see cref="FocusSource.PointingDevice"/> for a click. A click uses <see cref="FocusTrigger.Click"/> as well.
    /// </summary>
    /// <param name="target">The element to focus.</param>
    /// <param name="source">How focus arrives.</param>
    /// <param name="trigger">What caused the focus change.</param>
    /// <param name="timeStamp">The host's clock reading for the events.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    /// <returns>True when the element (or its delegate) now has focus.</returns>
    public static bool FocusElementWithSource(MutableNode target, FocusSource source, FocusTrigger trigger = FocusTrigger.Other, double timeStamp = 0, EventHostHooks? hooks = null) =>
        FocusCore(target, trigger, timeStamp, hooks, source);

    /// <summary>
    /// <see cref="FocusElementWithSource"/> with a choice of the order the focus events fire in; see <see cref="FocusEventOrder"/>.
    /// </summary>
    /// <param name="target">The element to focus.</param>
    /// <param name="order">The order of the four focus events.</param>
    /// <param name="source">How focus arrives.</param>
    /// <param name="trigger">What caused the focus change.</param>
    /// <param name="timeStamp">The host's clock reading for the events.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    /// <returns>True when the element (or its delegate) now has focus.</returns>
    public static bool FocusElementInOrder(MutableNode target, FocusEventOrder order, FocusSource? source = null, FocusTrigger trigger = FocusTrigger.Other, double timeStamp = 0, EventHostHooks? hooks = null) =>
        FocusCore(target, trigger, timeStamp, hooks, source, order);

    private static bool FocusCore(MutableNode target, FocusTrigger trigger, double timeStamp, EventHostHooks? hooks, FocusSource? source, FocusEventOrder order = FocusEventOrder.Standard)
    {
        MutableDocument doc = target.Document!;
        hooks ??= doc.EventHooks ?? s_defaults;
        MutableNode current = FocusedElement(doc);
        MutableNode area = FocusAlgo<MutableNode, MutableNav>.GetFocusableArea(target, trigger, hooks.IsFocusable, current);
        if (area.IsNull || hooks.IsInert(area))
        {
            return false;
        }

        if (area == current)
        {
            if (source is { } same)
            {
                doc.FocusSource = same;
            }

            return true;
        }

        UpdateCore(doc, current, area, timeStamp, hooks, source, order);
        return !area.IsStale;
    }

    /// <summary>The unfocusing steps (HTML 6.6.4): removes focus from the element when it is, or contains as a delegating host, the focused one.</summary>
    /// <param name="target">The element to blur.</param>
    /// <param name="timeStamp">The host's clock reading for the events.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    public static void Unfocus(MutableNode target, double timeStamp = 0, EventHostHooks? hooks = null)
    {
        MutableDocument doc = target.Document!;
        hooks ??= doc.EventHooks ?? s_defaults;
        MutableNode current = FocusedElement(doc);
        if (current.IsNull)
        {
            return;
        }

        if (target == current || (FocusAlgoDelegates(target) && TreeAlgo<MutableNode, MutableNav>.IsShadowIncludingInclusiveAncestor(target.ShadowRoot, current)))
        {
            Update(doc, current, default, timeStamp, hooks);
        }
    }

    private static bool FocusAlgoDelegates(MutableNode n) => FocusAlgo<MutableNode, MutableNav>.DelegatesFocusHost(n);

    /// <summary>
    /// The focus update steps (HTML 6.6.4) with the UI Events focus sequence: <c>blur</c> then <c>focusout</c> at the old element, the
    /// focused element changes, then <c>focus</c> then <c>focusin</c> at the new one. All are focus events made by the
    /// user agent (trusted), composed, and not cancelable; <c>blur</c> and <c>focus</c> do not bubble. The related target of each is the
    /// other element and is retargeted per listener by the dispatcher. Either side may be the null node (nothing focused).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="oldFocus">The element losing focus, or the null node.</param>
    /// <param name="newFocus">The element gaining focus, or the null node.</param>
    /// <param name="timeStamp">The host's clock reading for the events.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    public static void Update(MutableDocument document, MutableNode oldFocus, MutableNode newFocus, double timeStamp = 0, EventHostHooks? hooks = null) =>
        UpdateCore(document, oldFocus, newFocus, timeStamp, hooks, null);

    /// <summary>
    /// <see cref="Update"/> that also records how focus arrived (<see cref="MutableDocument.FocusSource"/>) before <see cref="EventHostHooks.FocusChanged"/> runs, so
    /// a host that restyles there sees <c>:focus</c>, <c>:focus-within</c> and <c>:focus-visible</c> for the new state.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="oldFocus">The element losing focus, or the null node.</param>
    /// <param name="newFocus">The element gaining focus, or the null node.</param>
    /// <param name="source">How focus arrives.</param>
    /// <param name="timeStamp">The host's clock reading for the events.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    public static void UpdateWithSource(MutableDocument document, MutableNode oldFocus, MutableNode newFocus, FocusSource source, double timeStamp = 0, EventHostHooks? hooks = null) =>
        UpdateCore(document, oldFocus, newFocus, timeStamp, hooks, source);

    /// <summary>
    /// <see cref="UpdateWithSource"/> with a choice of the order the focus events fire in; see <see cref="FocusEventOrder"/>.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="oldFocus">The element losing focus, or the null node.</param>
    /// <param name="newFocus">The element gaining focus, or the null node.</param>
    /// <param name="order">The order of the four focus events.</param>
    /// <param name="source">How focus arrives, or null to leave it.</param>
    /// <param name="timeStamp">The host's clock reading for the events.</param>
    /// <param name="hooks">Host hooks; null uses the document's.</param>
    public static void UpdateInOrder(MutableDocument document, MutableNode oldFocus, MutableNode newFocus, FocusEventOrder order, FocusSource? source = null, double timeStamp = 0, EventHostHooks? hooks = null) =>
        UpdateCore(document, oldFocus, newFocus, timeStamp, hooks, source, order);

    private static void UpdateCore(MutableDocument document, MutableNode oldFocus, MutableNode newFocus, double timeStamp, EventHostHooks? hooks, FocusSource? source, FocusEventOrder order = FocusEventOrder.Standard)
    {
        hooks ??= document.EventHooks ?? s_defaults;
        EventState st = document.Events;
        if (!oldFocus.IsNull && oldFocus == newFocus)
        {
            return;
        }

        if (oldFocus.IsNull && newFocus.IsNull)
        {
            return;
        }

        if (source is { } early && newFocus.IsNull)
        {
            document.FocusSource = early;
        }

        // HTML 6.6.4 "focus update steps" with UI Events' focus order, as browsers run them: the old focused area stops being the
        // focused area before blur and focusout fire (activeElement is the body then, and the old element has no :focus), and the new
        // element is designated afterwards, right before focus and focusin.
        //
        // A listener that moves focus ends the part of the update that would announce the change to an element that lost focus again.
        // Chrome (observed; the specs say nothing about listeners that move focus): when blur's listener moves focus, focusout still
        // fires at the old element, with no related target; when focus's listener moves focus, focusin is not fired at that element.
        int generation;
        bool deferOut = order == FocusEventOrder.FocusInOutAfter;
        if (!oldFocus.IsNull)
        {
            st.SetFocused(default);
            generation = st.FocusGeneration;
            if (!oldFocus.IsStale)
            {
                hooks.FocusChanged(oldFocus, default);
            }

            Fire(oldFocus, "blur", false, newFocus, timeStamp, hooks);
            if (!deferOut || newFocus.IsNull || newFocus.IsStale || st.FocusGeneration != generation)
            {
                Fire(oldFocus, "focusout", true, st.FocusGeneration != generation ? default : newFocus, timeStamp, hooks);
                deferOut = false;
            }
        }
        else
        {
            generation = st.FocusGeneration;
            deferOut = false;
        }

        if (newFocus.IsNull)
        {
            return;
        }

        // A handler that moved focus somewhere has already run its own update, so this one stops and focus never fires on an element
        // that lost it. A handler that only cleared focus changed nothing, so the new focus still goes ahead.
        // One released by a listener or hook above has nothing left to focus.
        if (st.FocusGeneration != generation || newFocus.IsStale)
        {
            return;
        }

        st.SetFocused(newFocus);
        if (source is { } how)
        {
            document.FocusSource = how;
        }

        int designated = st.FocusGeneration;
        hooks.FocusChanged(default, newFocus);
        Fire(newFocus, "focus", false, oldFocus, timeStamp, hooks);
        if (deferOut)
        {
            Fire(oldFocus, "focusout", true, st.FocusGeneration != designated ? default : newFocus, timeStamp, hooks);
        }

        if (st.FocusGeneration == designated)
        {
            Fire(newFocus, "focusin", true, oldFocus, timeStamp, hooks);
        }
    }

    private static void Fire(MutableNode target, string type, bool bubbles, MutableNode related, double timeStamp, EventHostHooks hooks)
    {
        if (target.IsStale || !EventDispatcher.HasListeners(target, type))
        {
            return;
        }

        var e = new FocusEvent(type, bubbles, false, composed: true)
        {
            IsTrusted = true,
            TimeStamp = timeStamp,
            RelatedTarget = related.IsNull || related.IsStale ? default : related,
        };
        EventDispatcher.Dispatch(target, e, hooks);
    }
}

/// <summary>The order the four focus events fire in when focus moves from one element to another.</summary>
public enum FocusEventOrder
{
    /// <summary>
    /// <c>blur</c> and <c>focusout</c> at the old element, then <c>focus</c> and <c>focusin</c> at the new one (UI Events, "focus event
    /// order"). What a click, Tab, script focus, a dialog closed by script or Escape, and <c>blur()</c> do in Chrome.
    /// </summary>
    Standard = 0,

    /// <summary>
    /// <c>blur</c> at the old element, <c>focus</c> at the new one, then <c>focusout</c> and <c>focusin</c>. What Chrome does when focus
    /// returns to the previously focused element as a <c>&lt;form method="dialog"&gt;</c> submission closes its dialog. A host
    /// passes it for that one path.
    /// </summary>
    FocusInOutAfter = 1,
}
