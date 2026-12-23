using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Events;

// The tree questions the event algorithms ask (DOM 2.5, 4.2.2, 4.8). Two implementations, one over immutable snapshot nodes and one
// over the working layer's nodes, share the generic algorithms below, so a renderer reading snapshots and a script runtime
// dispatching on live nodes see the same paths.
internal interface ITreeNav<T> where T : struct, IEquatable<T>
{
    static abstract bool IsNull(T n);

    /// <summary>The tree parent: null for a document, a fragment, a shadow root, a detached root.</summary>
    static abstract T Parent(T n);

    static abstract bool IsShadowRoot(T n);

    static abstract T Host(T root);

    static abstract bool IsClosed(T root);

    /// <summary>DOM "find a slot" for a slottable that is assigned; the null node when the node is not assigned.</summary>
    static abstract T AssignedSlot(T n);

    static abstract T FirstChild(T n);

    static abstract T NextSibling(T n);

    static abstract NodeKind Kind(T n);

    /// <summary>True for an element in the HTML namespace whose local name is <paramref name="name"/>.</summary>
    static abstract bool IsHtml(T n, string name);

    static abstract string? GetAttribute(T n, string name);

    /// <summary>The shadow root of an element, or the null node.</summary>
    static abstract T ShadowRootOf(T n);

    static abstract bool IsDelegatingRoot(T root);

    static abstract bool HasAssignedNodes(T slot);
}

internal readonly struct SnapshotNav : ITreeNav<Node>
{
    public static bool IsNull(Node n) => n.IsNull;

    public static Node Parent(Node n) => n.Parent;

    public static bool IsShadowRoot(Node n) => n.IsShadowRoot;

    public static Node Host(Node root) => root.Host;

    public static bool IsClosed(Node root) => root.ShadowRootMode == ShadowRootMode.Closed;

    public static Node AssignedSlot(Node n) => n.AssignedSlot;

    public static Node FirstChild(Node n) => n.FirstChild;

    public static Node NextSibling(Node n) => n.NextSibling;

    public static NodeKind Kind(Node n) => n.Kind;

    public static bool IsHtml(Node n, string name) => n.IsElement && n.Namespace == ElementNamespace.Html && n.LocalName == name;

    public static string? GetAttribute(Node n, string name) => n.GetAttribute(name);

    public static Node ShadowRootOf(Node n) => n.ShadowRoot;

    public static bool IsDelegatingRoot(Node root) => root.DelegatesFocus;

    public static bool HasAssignedNodes(Node slot) => slot.AssignedNodes().Count > 0;
}

internal readonly struct MutableNav : ITreeNav<MutableNode>
{
    public static bool IsNull(MutableNode n) => n.IsNull;

    public static MutableNode Parent(MutableNode n) => n.Parent;

    public static bool IsShadowRoot(MutableNode n) => !n.IsNull && n.IsShadowRoot;

    public static MutableNode Host(MutableNode root) => root.Host;

    public static bool IsClosed(MutableNode root) => root.ShadowRootMode == ShadowRootMode.Closed;

    public static bool IsDelegatingRoot(MutableNode root) => root.DelegatesFocus;

    public static bool HasAssignedNodes(MutableNode slot) => slot.Document!.AssignedNodesOf(slot.Slot, false).Count > 0;

    public static MutableNode FirstChild(MutableNode n) => n.FirstChild;

    public static MutableNode NextSibling(MutableNode n) => n.NextSibling;

    public static NodeKind Kind(MutableNode n) => n.Kind;

    public static bool IsHtml(MutableNode n, string name) => n.Kind == NodeKind.Element && n.Namespace == ElementNamespace.Html && n.LocalName == name;

    public static string? GetAttribute(MutableNode n, string name) => n.GetAttribute(name);

    public static MutableNode ShadowRootOf(MutableNode n) => n.ShadowRoot;

    // The slot the working layer assigned the node to (named or manual assignment, DOM 4.2.2 "assign slottables").
    public static MutableNode AssignedSlot(MutableNode n) => n.Document!.Make(n.Document!.AssignedSlotOf(n.Slot));
}

internal struct TreePathItem<T>
{
    public T Invocation;
    public T ShadowAdjusted;
    public T Related;
    public bool InvocationInShadowTree;
    public bool RootOfClosedTree;
    public bool SlotInClosedTree;
}

/// <summary>The DOM algorithms over a tree, written once for any <see cref="ITreeNav{T}"/>.</summary>
internal static class TreeAlgo<T, TNav>
    where T : struct, IEquatable<T>
    where TNav : ITreeNav<T>
{
    // Guards against a corrupted host chain; a real tree is far shallower.
    private const int MaxPath = 1 << 20;

    public static T Root(T n)
    {
        if (TNav.IsNull(n))
        {
            return n;
        }

        T p;
        while (!TNav.IsNull(p = TNav.Parent(n)))
        {
            n = p;
        }

        return n;
    }

    /// <summary>DOM "shadow-including inclusive ancestor": walks up from <paramref name="descendant"/> through parents and hosts.</summary>
    public static bool IsShadowIncludingInclusiveAncestor(T ancestor, T descendant)
    {
        int guard = 0;
        T n = descendant;
        while (!TNav.IsNull(n))
        {
            if (n.Equals(ancestor))
            {
                return true;
            }

            T p = TNav.Parent(n);
            if (TNav.IsNull(p))
            {
                p = TNav.IsShadowRoot(n) ? TNav.Host(n) : default;
            }

            n = p;
            if (++guard > MaxPath)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>DOM 4.8 "retarget an object A against an object B".</summary>
    public static T Retarget(T a, T b)
    {
        int guard = 0;
        while (!TNav.IsNull(a))
        {
            T root = Root(a);
            if (!TNav.IsShadowRoot(root) || (!TNav.IsNull(b) && IsShadowIncludingInclusiveAncestor(root, b)))
            {
                return a;
            }

            a = TNav.Host(root);
            if (++guard > MaxPath)
            {
                return default;
            }
        }

        return a;
    }

    /// <summary>
    /// DOM 2.5 a node's "get the parent": the assigned slot, else the parent; a shadow root's is its host, or null when the event
    /// is not composed and the root is the root of the event's target (the first item of the path).
    /// </summary>
    public static T GetTheParent(T node, bool composed, T pathTarget)
    {
        T slot = TNav.AssignedSlot(node);
        if (!TNav.IsNull(slot))
        {
            return slot;
        }

        T p = TNav.Parent(node);
        if (!TNav.IsNull(p))
        {
            return p;
        }

        if (TNav.IsShadowRoot(node))
        {
            if (!composed && node.Equals(Root(pathTarget)))
            {
                return default;
            }

            return TNav.Host(node);
        }

        return default;
    }

    /// <summary>
    /// The node part of DOM 2.9's path construction. Fills <paramref name="items"/> (grown as needed) and returns the count; the
    /// count is 0 when dispatch would skip the path because the target and the retargeted related target are the same node.
    /// <paramref name="reachedTop"/> is true when the walk ended at a node with no parent rather than at the related target.
    /// </summary>
    public static int BuildPath(T target, T related, bool composed, ref TreePathItem<T>[] items, out bool reachedTop)
    {
        reachedTop = false;
        T relatedRetargeted = Retarget(related, target);
        if (!(!target.Equals(relatedRetargeted) || target.Equals(related)))
        {
            return 0;
        }

        T firstTarget = target;
        T targetRoot = Root(target);
        T curRoot = targetRoot;
        int count = 0;
        Append(ref items, ref count, target, target, relatedRetargeted, curRoot, false);

        bool slottable = !TNav.IsNull(TNav.AssignedSlot(target));
        bool slotInClosed = false;
        T prev = target;
        T parent = GetTheParent(target, composed, firstTarget);
        if (!TNav.IsNull(parent))
        {
            curRoot = RootAfterStep(prev, parent, curRoot);
        }

        while (!TNav.IsNull(parent))
        {
            if (slottable)
            {
                slottable = false;
                T pr = curRoot;
                if (TNav.IsShadowRoot(pr) && TNav.IsClosed(pr))
                {
                    slotInClosed = true;
                }
            }

            if (!TNav.IsNull(TNav.AssignedSlot(parent)))
            {
                slottable = true;
            }

            T rel = Retarget(related, parent);

            // "target's root is a shadow-including inclusive ancestor of parent": parent stays inside target's root until the walk steps from
            // that root out to its host.
            bool inside = !(TNav.IsShadowRoot(prev) && prev.Equals(targetRoot));
            if (inside)
            {
                Append(ref items, ref count, parent, default, rel, curRoot, slotInClosed);
            }
            else if (parent.Equals(rel))
            {
                parent = default;
                prev = default;
                break;
            }
            else
            {
                target = parent;
                targetRoot = curRoot;
                Append(ref items, ref count, parent, target, rel, curRoot, slotInClosed);
            }

            if (count > MaxPath)
            {
                throw new DomException(DomExceptionKind.LimitExceeded, "The event path is longer than " + MaxPath + " items.");
            }

            prev = parent;
            parent = GetTheParent(parent, composed, firstTarget);
            if (!TNav.IsNull(parent))
            {
                curRoot = RootAfterStep(prev, parent, curRoot);
            }

            slotInClosed = false;
        }

        reachedTop = TNav.IsNull(parent) && !TNav.IsNull(prev);
        return count;
    }

    // The root of the node reached by one get-the-parent step: the same root for a tree parent; a slot or a host starts in another tree.
    private static T RootAfterStep(T from, T to, T currentRoot)
    {
        T p = TNav.Parent(from);
        if (!TNav.IsNull(p) && p.Equals(to))
        {
            return currentRoot;
        }

        return Root(to);
    }

    private static void Append(ref TreePathItem<T>[] items, ref int count, T invocation, T adjusted, T related, T root, bool slotInClosed)
    {
        if (count == items.Length)
        {
            Array.Resize(ref items, Math.Max(8, count * 2));
        }

        items[count++] = new TreePathItem<T>
        {
            Invocation = invocation,
            ShadowAdjusted = adjusted,
            Related = related,
            InvocationInShadowTree = TNav.IsShadowRoot(root),
            RootOfClosedTree = TNav.IsShadowRoot(invocation) && TNav.IsClosed(invocation),
            SlotInClosedTree = slotInClosed,
        };
    }
}

/// <summary>One item of an event path over snapshot nodes (DOM 2.9 "event path item").</summary>
public readonly struct EventPathItem
{
    internal EventPathItem(Node invocation, Node adjusted, Node related, bool inShadow, bool rootOfClosed, bool slotInClosed)
    {
        InvocationTarget = invocation;
        ShadowAdjustedTarget = adjusted;
        RelatedTarget = related;
        InvocationTargetInShadowTree = inShadow;
        RootOfClosedTree = rootOfClosed;
        SlotInClosedTree = slotInClosed;
    }

    /// <summary>The node whose listeners run at this item.</summary>
    public Node InvocationTarget { get; }

    /// <summary>The target as this item sees it: the event's target retargeted, or the null node for an item whose tree sees only a host.</summary>
    public Node ShadowAdjustedTarget { get; }

    /// <summary>The related target retargeted against this item's node, or the null node.</summary>
    public Node RelatedTarget { get; }

    /// <summary>True when the invocation target is in a shadow tree.</summary>
    public bool InvocationTargetInShadowTree { get; }

    /// <summary>True when the invocation target is a closed shadow root.</summary>
    public bool RootOfClosedTree { get; }

    /// <summary>True when this item is a slot reached from a slottable of a closed tree.</summary>
    public bool SlotInClosedTree { get; }
}

/// <summary>
/// The DOM event path questions over immutable snapshot nodes, for readers that do not dispatch: a renderer working out what a hit
/// test would reach, an accessibility consumer, a test. The dispatcher uses the same algorithms on live nodes.
/// </summary>
public static class ShadowDom
{
    [ThreadStatic]
    private static TreePathItem<Node>[]? s_scratch;

    /// <summary>
    /// DOM 2.5 "get the parent" for a node, for an event dispatched at <paramref name="node"/>. A slottable's parent is its assigned slot.
    /// A shadow root's is its host, or the null node when <paramref name="composed"/> is false. A document, a fragment and a detached
    /// root have none (a window above a document is the host's, not a node).
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="composed">The event's composed flag.</param>
    public static Node GetTheParent(Node node, bool composed) => node.IsNull ? default : TreeAlgo<Node, SnapshotNav>.GetTheParent(node, composed, node);

    /// <summary>
    /// The same, for an event whose target is <paramref name="eventTarget"/>: a non-composed event stops at the root of that target's tree
    /// only, so a slot's tree above a light-tree target is still left through its host.
    /// </summary>
    /// <param name="node">The node.</param>
    /// <param name="composed">The event's composed flag.</param>
    /// <param name="eventTarget">The node the event was dispatched at (the first item of its path).</param>
    public static Node GetTheParent(Node node, bool composed, Node eventTarget) =>
        node.IsNull ? default : TreeAlgo<Node, SnapshotNav>.GetTheParent(node, composed, eventTarget);

    /// <summary>DOM 4.8 "retarget": <paramref name="a"/> as seen from <paramref name="b"/>, climbing out of shadow trees that do not contain <paramref name="b"/>.</summary>
    /// <param name="a">The node to retarget; the null node gives the null node.</param>
    /// <param name="b">The node it is seen from; the null node retargets to the outermost host.</param>
    public static Node Retarget(Node a, Node b) => TreeAlgo<Node, SnapshotNav>.Retarget(a, b);

    /// <summary>
    /// The event path DOM 2.9 builds for an event dispatched at <paramref name="target"/> (target first, outermost last), over the
    /// snapshot's shadow trees and slots. A window above the document is the host's and is not listed.
    /// </summary>
    /// <param name="target">The node the event is dispatched at.</param>
    /// <param name="composed">The event's composed flag.</param>
    /// <param name="into">Receives the items; at most its length are written.</param>
    /// <returns>The number of items in the path, which may exceed <c>into.Length</c>.</returns>
    public static int ComposedPath(Node target, bool composed, Span<EventPathItem> into) => ComposedPath(target, default, composed, into);

    /// <summary>The path with a related target: it is retargeted for each item and ends the path where it retargets to the item's own node (DOM 2.9).</summary>
    /// <param name="target">The node the event is dispatched at.</param>
    /// <param name="relatedTarget">The event's related target, or the null node.</param>
    /// <param name="composed">The event's composed flag.</param>
    /// <param name="into">Receives the items; at most its length are written.</param>
    /// <returns>The number of items in the path, which may exceed <c>into.Length</c>.</returns>
    public static int ComposedPath(Node target, Node relatedTarget, bool composed, Span<EventPathItem> into)
    {
        if (target.IsNull)
        {
            return 0;
        }

        TreePathItem<Node>[] items = s_scratch ??= new TreePathItem<Node>[16];
        int n = TreeAlgo<Node, SnapshotNav>.BuildPath(target, relatedTarget, composed, ref items, out _);
        s_scratch = items;
        for (int i = 0; i < n && i < into.Length; i++)
        {
            ref TreePathItem<Node> it = ref items[i];
            into[i] = new EventPathItem(it.Invocation, it.ShadowAdjusted, it.Related, it.InvocationInShadowTree, it.RootOfClosedTree, it.SlotInClosedTree);
        }

        // The thread keeps the buffer; the nodes in it must not stay reachable from there.
        Array.Clear(items);
        return n;
    }

    /// <summary>
    /// The markup-only test for a focusable area over a snapshot (HTML 6.6.2): a valid tabindex, a link with an href, a button, select,
    /// textarea or iframe, a visible input, the first summary of a details, or an editing host; not disabled by its own attribute and
    /// not a shadow host that delegates focus. A renderer passes its own test to the functions below to account for rendering.
    /// </summary>
    /// <param name="element">The element.</param>
    public static bool IsFocusableByMarkup(Node element) => FocusAlgo<Node, SnapshotNav>.IsFocusableByMarkup(element, SnapshotDisabled);

    private static bool SnapshotDisabled(Node n) =>
        n.IsElement && n.Namespace == ElementNamespace.Html && n.LocalName is "button" or "input" or "select" or "textarea" && n.HasAttribute("disabled");

    /// <summary>
    /// HTML 6.6.4 "focus delegate" over a snapshot: for a shadow host whose root delegates focus, the first focusable area among the root's
    /// descendants (an element with an autofocus attribute first), looking through nested delegating hosts. The null node for a host
    /// that does not delegate and when nothing is focusable.
    /// </summary>
    /// <param name="host">The shadow host.</param>
    /// <param name="trigger">What caused the focus change.</param>
    /// <param name="isFocusable">The host's test for a focusable area; null uses <see cref="IsFocusableByMarkup(Node)"/>.</param>
    public static Node FocusDelegate(Node host, FocusTrigger trigger = FocusTrigger.Other, Func<Node, bool>? isFocusable = null) =>
        host.IsNull ? default : FocusAlgo<Node, SnapshotNav>.FocusDelegate(host, trigger, isFocusable ?? IsFocusableByMarkup);

    /// <summary>
    /// The sequential focus navigation order of a snapshot (HTML 6.6.5): the focusable areas of the flattened tabindex-ordered focus
    /// navigation scope of <paramref name="root"/>, where shadow hosts and slots own scopes. A negative tabindex is left out and positive
    /// ones come first, ascending. A renderer walks the list for Tab and Shift+Tab.
    /// </summary>
    /// <param name="root">The document node (or another tree root).</param>
    /// <param name="into">Receives the elements in order; cleared first.</param>
    /// <param name="isFocusable">The host's test for a focusable area; null uses <see cref="IsFocusableByMarkup(Node)"/>.</param>
    /// <param name="maxItems">The most elements to return.</param>
    public static void SequentialFocusOrder(Node root, System.Collections.Generic.List<Node> into, Func<Node, bool>? isFocusable = null, int maxItems = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (!root.IsNull)
        {
            FocusAlgo<Node, SnapshotNav>.SequentialOrder(root, isFocusable ?? IsFocusableByMarkup, into, maxItems);
        }
    }

    /// <summary>
    /// <see cref="SequentialFocusOrder(Node, System.Collections.Generic.List{Node}, Func{Node, bool}?, int)"/> with the top layer taken from <paramref name="formState"/>:
    /// a popover that is showing (<see cref="FormStateOverrides.GetPopoverOpen"/>) sits in the scope of its invoker, so its focusable contents come right after the
    /// invoker (HTML 6.6.2). The invoker is the first <c>button</c> (or button-like <c>input</c>) in tree order whose <c>popovertarget</c> names the popover and that is
    /// not inside it and does not have <c>popovertargetaction=hide</c>.
    /// </summary>
    /// <param name="root">The document node (or another tree root).</param>
    /// <param name="into">Receives the elements in order; cleared first.</param>
    /// <param name="isFocusable">The host's test for a focusable area; null uses <see cref="IsFocusableByMarkup(Node)"/>.</param>
    /// <param name="maxItems">The most elements to return.</param>
    /// <param name="formState">The top-layer state, or null for none.</param>
    public static void SequentialFocusOrder(Node root, System.Collections.Generic.List<Node> into, Func<Node, bool>? isFocusable, int maxItems, FormStateOverrides? formState)
    {
        ArgumentNullException.ThrowIfNull(into);
        into.Clear();
        if (!root.IsNull)
        {
            FocusAlgo<Node, SnapshotNav>.SequentialOrder(root, isFocusable ?? IsFocusableByMarkup, into, maxItems, PopoverTest(formState));
        }
    }

    /// <summary><see cref="NextSequentialFocus(Node, Node, bool, Func{Node, bool}?)"/> with showing popovers placed after their invokers, as <see cref="SequentialFocusOrder(Node, System.Collections.Generic.List{Node}, Func{Node, bool}?, int, FormStateOverrides?)"/> does.</summary>
    /// <param name="root">The document node.</param>
    /// <param name="start">The element that has focus.</param>
    /// <param name="forward">True for Tab.</param>
    /// <param name="isFocusable">The host's test for a focusable area; null uses <see cref="IsFocusableByMarkup(Node)"/>.</param>
    /// <param name="formState">The top-layer state, or null for none.</param>
    public static Node NextSequentialFocus(Node root, Node start, bool forward, Func<Node, bool>? isFocusable, FormStateOverrides? formState) =>
        root.IsNull || start.IsNull ? default : FocusAlgo<Node, SnapshotNav>.NextSequential(root, start, forward, isFocusable ?? IsFocusableByMarkup, PopoverTest(formState));

    private static Func<Node, bool>? PopoverTest(FormStateOverrides? formState) =>
        formState is null ? null : n => formState.GetPopoverOpen(n) is true;

    /// <summary>
    /// The element Tab (<paramref name="forward"/>) or Shift+Tab goes to from <paramref name="start"/> over a snapshot (HTML 6.6.5), or the
    /// null node. A start outside the order is placed by tree order within its scope and the scopes of the hosts and slots above it.
    /// </summary>
    /// <param name="root">The document node.</param>
    /// <param name="start">The element that has focus.</param>
    /// <param name="forward">True for Tab.</param>
    /// <param name="isFocusable">The host's test for a focusable area; null uses <see cref="IsFocusableByMarkup(Node)"/>.</param>
    public static Node NextSequentialFocus(Node root, Node start, bool forward = true, Func<Node, bool>? isFocusable = null) =>
        root.IsNull || start.IsNull ? default : FocusAlgo<Node, SnapshotNav>.NextSequential(root, start, forward, isFocusable ?? IsFocusableByMarkup);
}
