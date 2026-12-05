using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Events;

/// <summary>What caused a focus change; it decides which candidate a shadow host's focus delegate prefers (HTML 6.6.4).</summary>
public enum FocusTrigger : byte
{
    /// <summary>Script or any other cause ("other").</summary>
    Other = 0,

    /// <summary>A click: an element with an autofocus attribute is only a candidate when it is click focusable.</summary>
    Click = 1,
}

// HTML 6.6: focus delegates, focus navigation scopes and the sequential focus navigation order, written once for snapshot and live nodes.
internal static class FocusAlgo<T, TNav>
    where T : struct, IEquatable<T>
    where TNav : ITreeNav<T>
{
    // A focus delegate can name a host that delegates in turn; the nesting is bounded by this counter, never by recursion on input depth.
    private const int MaxDelegateDepth = 128;

    public static int? TabIndex(T n)
    {
        string? v = TNav.GetAttribute(n, "tabindex");
        if (v is null)
        {
            return null;
        }

        int i = 0;
        while (i < v.Length && v[i] is ' ' or '\t' or '\n' or '\f' or '\r')
        {
            i++;
        }

        bool neg = false;
        if (i < v.Length && v[i] is '+' or '-')
        {
            neg = v[i] == '-';
            i++;
        }

        if (i >= v.Length || v[i] is < '0' or > '9')
        {
            return null;
        }

        long val = 0;
        while (i < v.Length && v[i] is >= '0' and <= '9')
        {
            val = val * 10 + (v[i] - '0');
            if (val > int.MaxValue)
            {
                return null;
            }

            i++;
        }

        return neg ? (int)-val : (int)val;
    }

    public static bool DelegatesFocusHost(T n)
    {
        T root = TNav.ShadowRootOf(n);
        return !TNav.IsNull(root) && DelegatesFocus(root);
    }

    public static bool DelegatesFocus(T root) => TNav.IsDelegatingRoot(root);

    /// <summary>The markup-only notion of "focusable area" (HTML 6.6.2) used when the host supplies none.</summary>
    public static bool IsFocusableByMarkup(T n, Func<T, bool>? isDisabled)
    {
        if (TNav.Kind(n) != NodeKind.Element || DelegatesFocusHost(n))
        {
            return false;
        }

        if (isDisabled is not null && isDisabled(n))
        {
            return false;
        }

        if (TabIndex(n) is not null)
        {
            return true;
        }

        if (TNav.IsHtml(n, "a") || TNav.IsHtml(n, "area"))
        {
            return TNav.GetAttribute(n, "href") is not null;
        }

        if (TNav.IsHtml(n, "button") || TNav.IsHtml(n, "select") || TNav.IsHtml(n, "textarea") || TNav.IsHtml(n, "iframe"))
        {
            return true;
        }

        if (TNav.IsHtml(n, "input"))
        {
            return !string.Equals(TNav.GetAttribute(n, "type"), "hidden", StringComparison.OrdinalIgnoreCase);
        }

        if (TNav.IsHtml(n, "summary"))
        {
            T p = TNav.Parent(n);
            if (TNav.IsNull(p) || !TNav.IsHtml(p, "details"))
            {
                return false;
            }

            for (T c = TNav.FirstChild(p); !TNav.IsNull(c); c = TNav.NextSibling(c))
            {
                if (TNav.IsHtml(c, "summary"))
                {
                    return c.Equals(n);
                }
            }

            return false;
        }

        string? ce = TNav.GetAttribute(n, "contenteditable");
        return ce is not null && (ce.Length == 0 || string.Equals(ce, "true", StringComparison.OrdinalIgnoreCase) || string.Equals(ce, "plaintext-only", StringComparison.OrdinalIgnoreCase));
    }

    // Next element in tree order below scope, not entering shadow roots (a root is not a child).
    private static T NextInScope(T n, T scope)
    {
        T c = TNav.FirstChild(n);
        if (!TNav.IsNull(c))
        {
            return c;
        }

        while (!TNav.IsNull(n) && !n.Equals(scope))
        {
            T s = TNav.NextSibling(n);
            if (!TNav.IsNull(s))
            {
                return s;
            }

            n = TNav.Parent(n);
        }

        return default;
    }

    /// <summary>HTML 6.6.4 "focus delegate" for a shadow host (or any element), and "get the focusable area" for a delegating host.</summary>
    public static T FocusDelegate(T target, FocusTrigger trigger, Func<T, bool> isFocusable, int depth = 0)
    {
        if (depth > MaxDelegateDepth)
        {
            return default;
        }

        T root = TNav.ShadowRootOf(target);
        if (!TNav.IsNull(root))
        {
            if (!DelegatesFocus(root))
            {
                return default;
            }
        }

        T whereToLook = TNav.IsNull(root) ? target : root;

        // The autofocus delegate: the first descendant with an autofocus attribute that is (or delegates to) a focus target.
        for (T d = NextInScope(whereToLook, whereToLook); !TNav.IsNull(d); d = NextInScope(d, whereToLook))
        {
            if (TNav.Kind(d) != NodeKind.Element || TNav.GetAttribute(d, "autofocus") is null)
            {
                continue;
            }

            T area = isFocusable(d) ? d : FocusableAreaOf(d, trigger, isFocusable, depth + 1);
            if (TNav.IsNull(area) || (trigger == FocusTrigger.Click && !isFocusable(area)))
            {
                continue;
            }

            return area;
        }

        for (T d = NextInScope(whereToLook, whereToLook); !TNav.IsNull(d); d = NextInScope(d, whereToLook))
        {
            if (TNav.Kind(d) != NodeKind.Element)
            {
                continue;
            }

            T area = isFocusable(d) ? d : FocusableAreaOf(d, trigger, isFocusable, depth + 1);
            if (!TNav.IsNull(area))
            {
                return area;
            }
        }

        return default;
    }

    // "Get the focusable area" for an element that is not itself a focusable area: only a delegating host yields one.
    private static T FocusableAreaOf(T element, FocusTrigger trigger, Func<T, bool> isFocusable, int depth)
    {
        if (DelegatesFocusHost(element))
        {
            return FocusDelegate(element, trigger, isFocusable, depth);
        }

        return default;
    }

    public static T GetFocusableArea(T target, FocusTrigger trigger, Func<T, bool> isFocusable, T currentlyFocused)
    {
        if (TNav.IsNull(target) || TNav.Kind(target) != NodeKind.Element)
        {
            return default;
        }

        if (isFocusable(target))
        {
            return target;
        }

        if (DelegatesFocusHost(target))
        {
            if (!TNav.IsNull(currentlyFocused) && TreeAlgo<T, TNav>.IsShadowIncludingInclusiveAncestor(target, currentlyFocused))
            {
                return currentlyFocused;
            }

            return FocusDelegate(target, trigger, isFocusable);
        }

        return default;
    }

    // ---- sequential focus navigation order (HTML 6.6.5) ----

    // The invokers of the popovers that are showing during one call: each owns a scope that holds its popover (HTML 6.6.2 "focus navigation owner").
    // Per thread and per instantiation, so the helpers below stay free of an extra argument; set and cleared by the two entry points.
    [ThreadStatic]
    private static HashSet<T>? s_invokers;

    private static bool IsScopeOwner(T n) =>
        TNav.Kind(n) == NodeKind.Element && (!TNav.IsNull(TNav.ShadowRootOf(n)) || TNav.IsHtml(n, "slot") || (s_invokers is not null && s_invokers.Contains(n)));

    public static void SequentialOrder(T root, Func<T, bool> isFocusable, List<T> output, int maxItems, Func<T, bool>? isShowingPopover = null)
    {
        Dictionary<T, T>? invokers = FindInvokers(root, isShowingPopover);
        s_invokers = invokers is null ? null : [.. invokers.Values];
        try
        {
            var buckets = new Dictionary<T, List<T>>();
            Build(root, buckets, null, invokers);
            FlattenScope(root, buckets, isFocusable, output, maxItems);
        }
        finally
        {
            s_invokers = null;
        }
    }

    // HTML 6.6.2: a popover that is showing belongs to the scope of its invoker, the button whose popovertarget names it, so that Tab goes from the
    // invoker into the popover and on to what follows the invoker. The invoker is taken as the first such button in tree order, in the popover's own
    // tree, that is not inside the popover and does not ask to hide it. Returns null when nothing is showing.
    private static Dictionary<T, T>? FindInvokers(T root, Func<T, bool>? isShowingPopover)
    {
        if (isShowingPopover is null)
        {
            return null;
        }

        Dictionary<T, T>? result = null;
        var trees = new Stack<T>();
        trees.Push(root);
        var ids = new Dictionary<string, T>(StringComparer.Ordinal);
        var buttons = new List<(T Button, string Target)>();
        while (trees.Count > 0)
        {
            T treeRoot = trees.Pop();
            ids.Clear();
            buttons.Clear();
            for (T n = NextInScope(treeRoot, treeRoot); !TNav.IsNull(n); n = NextInScope(n, treeRoot))
            {
                if (TNav.Kind(n) != NodeKind.Element)
                {
                    continue;
                }

                T sr = TNav.ShadowRootOf(n);
                if (!TNav.IsNull(sr))
                {
                    trees.Push(sr);
                }

                string? id = TNav.GetAttribute(n, "id");
                if (!string.IsNullOrEmpty(id))
                {
                    ids.TryAdd(id, n);
                }

                string? target = TNav.GetAttribute(n, "popovertarget");
                if (target is not null && IsInvokerButton(n) && !string.Equals(TNav.GetAttribute(n, "popovertargetaction"), "hide", StringComparison.OrdinalIgnoreCase))
                {
                    buttons.Add((n, target));
                }
            }

            foreach ((T button, string target) in buttons)
            {
                if (!ids.TryGetValue(target, out T popover) || TNav.GetAttribute(popover, "popover") is null || !isShowingPopover(popover) || (result is not null && result.ContainsKey(popover)))
                {
                    continue;
                }

                bool inside = false;
                for (T a = button; !TNav.IsNull(a); a = TNav.Parent(a))
                {
                    if (a.Equals(popover))
                    {
                        inside = true;
                        break;
                    }
                }

                if (!inside)
                {
                    (result ??= [])[popover] = button;
                }
            }
        }

        return result;
    }

    // HTML 4.10.6 / 4.10.5.1.18: the popover target attributes apply to a button and to an input in the button, submit, reset or image state.
    private static bool IsInvokerButton(T n)
    {
        if (TNav.IsHtml(n, "button"))
        {
            return true;
        }

        if (!TNav.IsHtml(n, "input"))
        {
            return false;
        }

        string? type = TNav.GetAttribute(n, "type");
        return type is not null && (string.Equals(type, "button", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "submit", StringComparison.OrdinalIgnoreCase)
            || string.Equals(type, "reset", StringComparison.OrdinalIgnoreCase) || string.Equals(type, "image", StringComparison.OrdinalIgnoreCase));
    }

    // Buckets every element under its focus navigation owner (HTML 6.6.2). The key is the owner node; the root is the default owner.
    private static void Build(T root, Dictionary<T, List<T>> buckets, Dictionary<T, T>? ownerOf, Dictionary<T, T>? invokers)
    {
        var trees = new Stack<(T Root, T Owner)>();
        trees.Push((root, root));
        while (trees.Count > 0)
        {
            (T treeRoot, T treeOwner) = trees.Pop();
            Walk(treeRoot, treeOwner, buckets, trees, ownerOf, invokers);
        }
    }

    // The flattened tabindex-ordered focus navigation scope of an owner (HTML 6.6.2), appended to output.
    private static void FlattenScope(T owner, Dictionary<T, List<T>> buckets, Func<T, bool> isFocusable, List<T> output, int maxItems)
    {
        var work = new Stack<(List<T> Items, int Index)>();
        work.Push((OrderedScope(owner, buckets, isFocusable), 0));
        while (work.Count > 0)
        {
            (List<T> items, int idx) = work.Pop();
            if (idx >= items.Count)
            {
                continue;
            }

            T item = items[idx];
            work.Push((items, idx + 1));
            if (isFocusable(item) && output.Count < maxItems)
            {
                output.Add(item);
            }

            if (IsScopeOwner(item))
            {
                work.Push((OrderedScope(item, buckets, isFocusable), 0));
            }
        }
    }

    /// <summary>
    /// The sequential navigation search algorithm (HTML 6.6.5) for the element Tab or Shift+Tab moves to from <paramref name="start"/>. A start
    /// in the order moves to its neighbour. A start that is not (a negative tabindex, or inside a scope whose owner was left out) is
    /// placed by tree order within its own scope, then within the scope of the owner it climbs to, as browsers do: from the end of a
    /// shadow tree focus goes on to what follows the host. Null when nothing is left in that direction.
    /// </summary>
    public static T NextSequential(T root, T start, bool forward, Func<T, bool> isFocusable, Func<T, bool>? isShowingPopover = null)
    {
        Dictionary<T, T>? invokers = FindInvokers(root, isShowingPopover);
        s_invokers = invokers is null ? null : [.. invokers.Values];
        try
        {
            return NextSequentialCore(root, start, forward, isFocusable, invokers);
        }
        finally
        {
            s_invokers = null;
        }
    }

    private static T NextSequentialCore(T root, T start, bool forward, Func<T, bool> isFocusable, Dictionary<T, T>? invokers)
    {
        var buckets = new Dictionary<T, List<T>>();
        var ownerOf = new Dictionary<T, T>();
        Build(root, buckets, ownerOf, invokers);
        var flat = new List<T>();
        FlattenScope(root, buckets, isFocusable, flat, int.MaxValue);
        int at = flat.IndexOf(start);
        if (at >= 0)
        {
            int n = forward ? at + 1 : at - 1;
            return n >= 0 && n < flat.Count ? flat[n] : default;
        }

        T cur = start;
        for (int guard = 0; guard < 100_000 && !TNav.IsNull(cur); guard++)
        {
            if (!ownerOf.TryGetValue(cur, out T owner))
            {
                return default;
            }

            List<T> top = OrderedScope(owner, buckets, isFocusable);
            int idx = top.IndexOf(cur);  // one scan per climbed level
            if (idx < 0)
            {
                // Not in the scope's tabindex order: take the nearest scope item by tree order.
                List<T> members = buckets[owner];
                var position = new Dictionary<T, int>(members.Count);
                for (int i = 0; i < members.Count; i++)
                {
                    position[members[i]] = i;
                }

                int pos = position[cur];
                int best = -1;
                int bestPos = 0;
                for (int i = 0; i < top.Count; i++)
                {
                    int p = position[top[i]];
                    if (forward ? p > pos && (best < 0 || p < bestPos) : p < pos && (best < 0 || p > bestPos))
                    {
                        best = i;
                        bestPos = p;
                    }
                }

                if (best >= 0)
                {
                    T found = EdgeOf(top[best], forward, buckets, isFocusable);
                    if (!TNav.IsNull(found))
                    {
                        return found;
                    }
                }
            }
            else
            {
                for (int i = forward ? idx + 1 : idx - 1; i >= 0 && i < top.Count; i += forward ? 1 : -1)
                {
                    T found = EdgeOf(top[i], forward, buckets, isFocusable);
                    if (!TNav.IsNull(found))
                    {
                        return found;
                    }
                }
            }

            if (owner.Equals(root))
            {
                return default;
            }

            cur = owner;
        }

        return default;
    }

    // First (forward) or last (backward) focusable area of an item and its scope.
    private static T EdgeOf(T item, bool forward, Dictionary<T, List<T>> buckets, Func<T, bool> isFocusable)
    {
        var list = new List<T>();
        if (isFocusable(item))
        {
            list.Add(item);
        }

        if (IsScopeOwner(item))
        {
            FlattenScope(item, buckets, isFocusable, list, int.MaxValue);
        }

        return list.Count == 0 ? default : forward ? list[0] : list[^1];
    }

    // Walks one tree depth-first, giving each element its focus navigation owner; hosts push their shadow root's tree as a new frame.
    private static void Walk(T treeRoot, T treeOwner, Dictionary<T, List<T>> buckets, Stack<(T Root, T Owner)> trees, Dictionary<T, T>? ownerMap, Dictionary<T, T>? invokers)
    {
        bool inShadowTree = TNav.IsShadowRoot(treeRoot);
        T cur = TNav.FirstChild(treeRoot);
        var ownerOf = new Stack<T>();
        ownerOf.Push(treeOwner);
        while (!TNav.IsNull(cur))
        {
            T parent = TNav.Parent(cur);
            T owner;
            T inherited = ownerOf.Peek();
            if (!TNav.IsNull(parent) && !TNav.IsNull(TNav.ShadowRootOf(parent)))
            {
                owner = TNav.AssignedSlot(cur);
            }
            else if (inShadowTree && !TNav.IsNull(parent) && TNav.IsHtml(parent, "slot"))
            {
                // A slot's fallback content is its own scope while the slot has nothing assigned, and is not rendered otherwise.
                owner = TNav.HasAssignedNodes(parent) ? default : parent;
            }
            else
            {
                owner = inherited;
            }

            if (invokers is not null && TNav.Kind(cur) == NodeKind.Element && invokers.TryGetValue(cur, out T invoker))
            {
                owner = invoker;
            }

            if (TNav.Kind(cur) == NodeKind.Element)
            {
                if (!TNav.IsNull(owner))
                {
                    if (!buckets.TryGetValue(owner, out List<T>? list))
                    {
                        buckets[owner] = list = [];
                    }

                    list.Add(cur);
                    if (ownerMap is not null)
                    {
                        ownerMap[cur] = owner;
                    }
                }

                T sr = TNav.ShadowRootOf(cur);
                if (!TNav.IsNull(sr))
                {
                    trees.Push((sr, cur));
                }
            }

            T first = TNav.FirstChild(cur);
            if (!TNav.IsNull(first))
            {
                ownerOf.Push(owner);
                cur = first;
                continue;
            }

            while (!TNav.IsNull(cur))
            {
                T s = TNav.NextSibling(cur);
                if (!TNav.IsNull(s))
                {
                    cur = s;
                    break;
                }

                cur = TNav.Parent(cur);
                if (TNav.IsNull(cur) || cur.Equals(treeRoot))
                {
                    cur = default;
                    break;
                }

                ownerOf.Pop();
            }
        }

    }

    // The tabindex-ordered focus navigation scope of an owner: positive tabindex ascending, then the rest in tree order.
    private static List<T> OrderedScope(T owner, Dictionary<T, List<T>> buckets, Func<T, bool> isFocusable)
    {
        var result = new List<T>();
        if (!buckets.TryGetValue(owner, out List<T>? members))
        {
            return result;
        }

        var positive = new List<(int Tab, int Seq, T Node)>();
        foreach (T m in members)
        {
            int? tab = TabIndex(m);
            if (tab is < 0)
            {
                continue;
            }

            if (!IsScopeOwner(m) && !isFocusable(m))
            {
                continue;
            }

            if (tab is > 0)
            {
                positive.Add((tab.Value, positive.Count, m));
            }
        }

        positive.Sort(static (a, b) => a.Tab != b.Tab ? a.Tab.CompareTo(b.Tab) : a.Seq.CompareTo(b.Seq));
        foreach ((_, _, T node) in positive)
        {
            result.Add(node);
        }

        foreach (T m in members)
        {
            int? tab = TabIndex(m);
            if (tab is < 0 or > 0)
            {
                continue;
            }

            if (IsScopeOwner(m) || isFocusable(m))
            {
                result.Add(m);
            }
        }

        return result;
    }
}
