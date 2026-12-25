using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

// MutationObserver support (DOM Standard 4.3 and the "remove" steps of 4.2.3). A document with no registered observer
// keeps _moRegs null or empty, so every hook below is one field test and nothing else.
public sealed partial class MutableDocument
{
    internal sealed class MoOptions
    {
        public bool ChildList;
        public bool Attributes;
        public bool CharacterData;
        public bool Subtree;
        public bool AttributeOldValue;
        public bool CharacterDataOldValue;
        public string[]? AttributeFilter;
    }

    // A registered observer of the DOM Standard, or a transient registered observer when Source is set.
    internal sealed class MoReg
    {
        public MoReg(MutableDocument doc, int slot, MutationObserver observer, MoOptions options, MoReg? source)
        {
            Doc = doc;
            Slot = slot;
            Observer = observer;
            Options = options;
            Source = source;
        }

        public MutableDocument Doc { get; }
        public int Slot { get; }
        public MutationObserver Observer { get; }
        public MoOptions Options { get; set; }
        public MoReg? Source { get; }
    }

    private Dictionary<int, List<MoReg>>? _moRegs;
    private readonly HashSet<MutationObserver> _moPending = [];
    private bool _moQueued;
    private int _moQueuedRecords;

    /// <summary>
    /// Called once when the first mutation record of a round is queued, or the first transient registration is made (the DOM Standard's "queue a mutation observer microtask"). A host
    /// schedules <see cref="NotifyMutationObservers"/> for its next microtask checkpoint from here. The callback runs in the middle of an
    /// edit, so it must only schedule: it must not read or change the document. Default: none.
    /// </summary>
    public Action? MutationObserverMicrotaskRequested { get; set; }

    /// <summary>
    /// Called with each exception a mutation observer callback throws (the DOM Standard's "report the exception"), after which the remaining
    /// observers are still notified. When it is null, the exceptions are collected and thrown from <see cref="NotifyMutationObservers"/> after
    /// every observer has been notified: the single exception, or an <see cref="AggregateException"/> for several. Default: none.
    /// </summary>
    public Action<Exception>? MutationObserverExceptionReporter { get; set; }

    /// <summary>True when a notification was requested (a record was queued since the last <see cref="NotifyMutationObservers"/>), the DOM Standard's "mutation observer microtask queued" flag.</summary>
    public bool HasPendingMutationObservers => _moQueued;

    private bool MoOn => _moRegs is { Count: > 0 };

    private void MoPrecheck()
    {
        if (_moQueuedRecords >= _opt.MaxQueuedMutationRecords)
        {
            throw new DomException(DomExceptionKind.LimitExceeded, "MaxQueuedMutationRecords (" + _opt.MaxQueuedMutationRecords + ") records are waiting for NotifyMutationObservers.");
        }
    }

    internal void MoRecordsTaken(int n) => _moQueuedRecords = Math.Max(0, _moQueuedRecords - n);

    // ---- registration (DOM 4.3.2 observe) ----

    internal void MoObserve(MutationObserver mo, MutableNode target, MutationObserverInit init)
    {
        int slot = Check(target);
        bool attributes = init.Attributes ?? (init.AttributeOldValue.HasValue || init.AttributeFilter is not null);
        bool characterData = init.CharacterData ?? init.CharacterDataOldValue.HasValue;
        bool childList = init.ChildList ?? false;
        if (!childList && !attributes && !characterData)
        {
            throw new DomException(DomExceptionKind.TypeError, "At least one of childList, attributes and characterData must be true.");
        }

        if (init.AttributeOldValue == true && !attributes)
        {
            throw new DomException(DomExceptionKind.TypeError, "attributeOldValue needs attributes.");
        }

        if (init.AttributeFilter is not null && !attributes)
        {
            throw new DomException(DomExceptionKind.TypeError, "attributeFilter needs attributes.");
        }

        if (init.CharacterDataOldValue == true && !characterData)
        {
            throw new DomException(DomExceptionKind.TypeError, "characterDataOldValue needs characterData.");
        }

        string[]? filter = null;
        if (init.AttributeFilter is not null)
        {
            filter = new string[init.AttributeFilter.Count];
            for (int i = 0; i < filter.Length; i++)
            {
                filter[i] = init.AttributeFilter[i] ?? throw new ArgumentNullException(nameof(init), "attributeFilter has a null entry.");
            }
        }

        var options = new MoOptions
        {
            ChildList = childList,
            Attributes = attributes,
            CharacterData = characterData,
            Subtree = init.Subtree ?? false,
            AttributeOldValue = init.AttributeOldValue ?? false,
            CharacterDataOldValue = init.CharacterDataOldValue ?? false,
            AttributeFilter = filter,
        };

        _moRegs ??= [];
        if (!_moRegs.TryGetValue(slot, out List<MoReg>? list))
        {
            list = [];
            _moRegs[slot] = list;
        }

        foreach (MoReg r in list)
        {
            if (r.Source is null && ReferenceEquals(r.Observer, mo))
            {
                // Replacing the options drops the transient registrations that came from the old ones.
                foreach (MoReg t in mo.Transients.ToArray())
                {
                    if (ReferenceEquals(t.Source, r))
                    {
                        MoRemoveReg(t);
                        mo.Transients.Remove(t);
                    }
                }

                r.Options = options;
                return;
            }
        }

        var reg = new MoReg(this, slot, mo, options, null);
        list.Add(reg);
        mo.Regs.Add(reg);
    }

    // Removes a registration from this document's table only; the caller fixes the observer's lists.
    internal void MoRemoveReg(MoReg reg)
    {
        if (_moRegs is null || !_moRegs.TryGetValue(reg.Slot, out List<MoReg>? list))
        {
            return;
        }

        list.Remove(reg);
        if (list.Count == 0)
        {
            _moRegs.Remove(reg.Slot);
        }
    }

    // A released slot loses its registrations, so a reused slot starts clean.
    private void MoForgetSlot(int slot)
    {
        if (_moRegs is null || !_moRegs.TryGetValue(slot, out List<MoReg>? list))
        {
            return;
        }

        _moRegs.Remove(slot);
        foreach (MoReg r in list)
        {
            r.Observer.Regs.Remove(r);
            r.Observer.Transients.Remove(r);
        }
    }

    // ---- queueing (DOM 4.3.1 "queue a mutation record") ----

    private void MoMarkPending(MutationObserver mo)
    {
        _moPending.Add(mo);
        if (!_moQueued)
        {
            _moQueued = true;
            MutationObserverMicrotaskRequested?.Invoke();
        }
    }

    private static bool MoMatches(MoReg reg, int node, int target, MutationRecordType type, string? name, AttributeNamespace ns)
    {
        MoOptions o = reg.Options;
        if (node != target && !o.Subtree)
        {
            return false;
        }

        switch (type)
        {
            case MutationRecordType.Attributes:
                if (!o.Attributes)
                {
                    return false;
                }

                if (o.AttributeFilter is not null)
                {
                    return ns == AttributeNamespace.None && Array.IndexOf(o.AttributeFilter, name) >= 0;
                }

                return true;
            case MutationRecordType.CharacterData:
                return o.CharacterData;
            default:
                return o.ChildList;
        }
    }

    private static string? NamespaceUri(AttributeNamespace ns) => ns switch
    {
        AttributeNamespace.XLink => "http://www.w3.org/1999/xlink",
        AttributeNamespace.Xml => "http://www.w3.org/XML/1998/namespace",
        AttributeNamespace.Xmlns => "http://www.w3.org/2000/xmlns/",
        _ => null,
    };

    // An old value that is still in the character pool is given as a range (oldOffset, oldLength) and becomes a string only
    // when an interested observer asked for it: copying a long value for nobody would cost its length at every change.
    private void MoQueue(MutationRecordType type, int target, string? name, AttributeNamespace ns, string? oldValue, List<int>? added, List<int>? removed, int previous, int next, MutableNode[]? removedHandles = null, string? attributeNamespaceUri = null, int oldOffset = -1, int oldLength = 0)
    {
        if (_moRegs is null)
        {
            return;
        }

        List<(MutationObserver Observer, string? Old)>? interested = null;
        Dictionary<MutationObserver, int>? index = null;
        for (int n = target; n >= 0; n = _parent[n])
        {
            if (!_moRegs.TryGetValue(n, out List<MoReg>? list))
            {
                continue;
            }

            foreach (MoReg reg in list)
            {
                if (!MoMatches(reg, n, target, type, name, ns))
                {
                    continue;
                }

                interested ??= [];
                index ??= [];
                if (!index.TryGetValue(reg.Observer, out int at))
                {
                    at = interested.Count;
                    index[reg.Observer] = at;
                    interested.Add((reg.Observer, null));
                }

                if ((type == MutationRecordType.Attributes && reg.Options.AttributeOldValue) || (type == MutationRecordType.CharacterData && reg.Options.CharacterDataOldValue))
                {
                    if (oldValue is null && oldOffset >= 0)
                    {
                        oldValue = new string(_pool, oldOffset, oldLength);
                    }

                    interested[at] = (reg.Observer, oldValue);
                }
            }
        }

        if (interested is null)
        {
            return;
        }

        MutableNode[]? addedNodes = added is null || added.Count == 0 ? null : HandlesOf(added);
        MutableNode[]? removedNodes = removedHandles ?? (removed is null || removed.Count == 0 ? null : HandlesOf(removed));
        MutableNode target0 = Make(target);
        MutableNode prev = Make(previous);
        MutableNode nxt = Make(next);
        string? nsUri = attributeNamespaceUri ?? NamespaceUri(ns);
        foreach ((MutationObserver mo, string? old) in interested)
        {
            mo.Queue.Add(new MutationRecord(type, target0, addedNodes, removedNodes, prev, nxt, name, nsUri, old));
            _moQueuedRecords++;
            MoMarkPending(mo);
        }
    }

    private MutableNode[] HandlesOf(List<int> slots)
    {
        var a = new MutableNode[slots.Count];
        for (int i = 0; i < a.Length; i++)
        {
            a[i] = Make(slots[i]);
        }

        return a;
    }

    // removedHandles are taken before any hook can run (a hook may release a removed node, which makes handles made later stale).
    private void MoQueueChildList(int parent, List<int>? added, List<int>? removed, int previous, int next, MutableNode[]? removedHandles = null) =>
        MoQueue(MutationRecordType.ChildList, parent, null, AttributeNamespace.None, null, added, removed, previous, next, removedHandles);

    // Call before the data changes.
    private void MoQueueCharacterData(int slot) =>
        MoQueue(MutationRecordType.CharacterData, slot, null, AttributeNamespace.None, null, null, null, -1, -1, oldOffset: _dataOff[slot], oldLength: _dataLen[slot]);

    private void MoQueueAttribute(int element, AttributeNamespace ns, string name, string? oldValue, string? nsUri = null, int oldOffset = -1, int oldLength = 0) =>
        MoQueue(MutationRecordType.Attributes, element, name, ns, oldValue, null, null, -1, -1, null, nsUri, oldOffset, oldLength);

    // DOM 4.2.3 "remove" steps, from the point a node leaves its parent: the removing steps, transient registered observers, the record
    // unless suppressed, then the children changed steps.
    private void MoRemoveNode(int node, bool suppress)
    {
        int parent = _parent[node];
        if (parent < 0)
        {
            return;
        }

        bool observed = MoOn;
        bool hooked = _hooks is not null;
        if (!observed && !hooked)
        {
            UnlinkFromParent(node);
            return;
        }

        int previous = _prev[node];
        int next = _next[node];
        MutableNode[]? removedHandles = observed && !suppress ? [Make(node)] : null;
        UnlinkFromParent(node);
        if (Wanted(MutationSteps.Removing))
        {
            FireRemoving(node, parent);
        }

        if (observed && _moRegs is not null)
        {
            MoAddTransients(parent, node);
            if (!suppress)
            {
                MoQueueChildList(parent, null, [node], previous, next, removedHandles);
            }
        }

        if (hooked)
        {
            FireChildrenChanged(parent);
        }
    }

    // DOM 4.2.3 "remove" and "move": subtree observers of the old place keep watching the node until the records are delivered.
    private void MoAddTransients(int parent, int node)
    {
        if (_moRegs is null)
        {
            return;
        }

        for (int a = parent; a >= 0; a = _parent[a])
        {
            if (!_moRegs.TryGetValue(a, out List<MoReg>? list))
            {
                continue;
            }

            // Registrations added below only go onto the removed node's list, never the one being walked.
            foreach (MoReg reg in list.ToArray())
            {
                if (!reg.Options.Subtree)
                {
                    continue;
                }

                // A transient made from a transient keeps pointing at the registration it ultimately came from, so replacing that
                // registration (or disconnecting) ends the whole chain.
                var transient = new MoReg(this, node, reg.Observer, reg.Options, reg.Source ?? reg);
                if (!_moRegs.TryGetValue(node, out List<MoReg>? own))
                {
                    own = [];
                    _moRegs[node] = own;
                }

                own.Add(transient);
                reg.Observer.Transients.Add(transient);
                MoMarkPending(reg.Observer);
            }
        }
    }

    // DOM 4.2.3 "replace all": the nodes become the only children; one record when anything was added or removed. Several nodes are first
    // gathered into a fragment (replaceChildren's "convert nodes into a node"), which moves each out of its place with a record of its own;
    // a single node goes in as it is, so a node that is already a child is simply part of the removed and added lists.
    private void ReplaceAllObserved(int parent, ReadOnlySpan<int> nodes)
    {
        // The select updates a replace-all would cause run once, after its last child.
        ScBeginDefer();
        try
        {
            ReplaceAllObservedCore(parent, nodes);
        }
        finally
        {
            ScEndDefer();
        }
    }

    private void ReplaceAllObservedCore(int parent, ReadOnlySpan<int> nodes)
    {
        bool observed = MoOn;
        // The two lists are used again by the next replace all (records copy what they keep). A hook may replace children in the middle of
        // this one, which then finds them taken and makes its own.
        List<int> added = RentList(ref _addedList);
        bool single = nodes.Length == 1;
        if (single)
        {
            if (IsFragmentLike(nodes[0]))
            {
                for (int c = _first[nodes[0]]; c >= 0; c = _next[c])
                {
                    added.Add(c);
                }
            }
            else
            {
                added.Add(nodes[0]);
            }
        }
        else
        {
            var seen = new HashSet<int>();
            foreach (int n in nodes)
            {
                if (IsFragmentLike(n))
                {
                    var kids = new List<int>();
                    for (int c = _first[n]; c >= 0; c = _next[c])
                    {
                        kids.Add(c);
                    }

                    MutableNode[]? kidsH = observed ? HandlesOf(kids) : null;
                    foreach (int c in kids)
                    {
                        MoRemoveNode(c, true);
                    }

                    if (kids.Count > 0)
                    {
                        MoQueueChildList(n, null, kids, -1, -1, kidsH);
                    }

                    AddMoved(added, seen, kids);
                }
                else
                {
                    MoRemoveNode(n, false);
                    AddMoved(added, seen, [n]);
                }
            }
        }

        List<int> removed = RentList(ref _removedList);
        for (int c = _first[parent]; c >= 0; c = _next[c])
        {
            removed.Add(c);
        }

        MutableNode[]? removedH = observed ? HandlesOf(removed) : null;
        foreach (int c in removed)
        {
            MoRemoveNode(c, true);
        }

        if (single)
        {
            int n = nodes[0];
            if (IsFragmentLike(n))
            {
                MutableNode[]? addedH = observed ? HandlesOf(added) : null;
                foreach (int c in added)
                {
                    MoRemoveNode(c, true);
                }

                if (added.Count > 0)
                {
                    MoQueueChildList(n, null, added, -1, -1, addedH);
                }
            }
            else
            {
                MoRemoveNode(n, false);
            }
        }

        foreach (int n in nodes)
        {
            if (IsFragmentLike(n))
            {
                _height[n] = 0;
            }
        }

        int postStart = _post.Count;
        try
        {
            int reference = -1;
            foreach (int n in added)
            {
                LinkInserted(parent, n, ref reference);
            }

            _dirty = true;
            if (observed && (added.Count > 0 || removed.Count > 0))
            {
                MoQueueChildList(parent, added, removed, -1, -1, removedH);
            }

            if (_hooks is not null)
            {
                FireChildrenChanged(parent);
                FirePostConnection(postStart);
            }
        }
        finally
        {
            if (_post.Count > postStart)
            {
                CutBack(_post, postStart);
            }
        }

        ReturnList(ref _addedList, added);
        ReturnList(ref _removedList, removed);
    }

    private List<int>? _addedList;
    private List<int>? _removedList;

    private static List<int> RentList(ref List<int>? kept)
    {
        List<int> list = kept ?? [];
        kept = null;
        return list;
    }

    private static void ReturnList(ref List<int>? kept, List<int> list)
    {
        if (list.Capacity <= 4096)
        {
            list.Clear();
            kept = list;
        }
    }

    // Appending a node already in the list moves it to the end, as appending to a fragment does.
    private static void AddMoved(List<int> list, HashSet<int> seen, List<int> nodes)
    {
        foreach (int n in nodes)
        {
            if (!seen.Add(n))
            {
                list.Remove(n);
            }

            list.Add(n);
        }
    }

    // ---- delivery (DOM 4.3.1 "notify mutation observers") ----

    /// <summary>
    /// The DOM Standard's "notify mutation observers" algorithm. The host calls it at its microtask checkpoint, after
    /// <see cref="MutationObserverMicrotaskRequested"/> fired or whenever <see cref="HasPendingMutationObservers"/> is true. Each observer
    /// that has records is called once, in the order the observers were created, with its records; transient registrations are dropped first.
    /// Edits made by a callback queue records for a later call and raise <see cref="MutationObserverMicrotaskRequested"/> again, so the
    /// host loops until <see cref="HasPendingMutationObservers"/> is false. Does nothing when nothing is pending.
    /// </summary>
    /// <exception cref="Exception">The exception a callback threw (several are wrapped in an <see cref="AggregateException"/>), when no <see cref="MutationObserverExceptionReporter"/> is set; all observers have been notified first.</exception>
    public void NotifyMutationObservers()
    {
        // 1. Clear the queued flag, so records queued by callbacks request a new notification.
        _moQueued = false;
        if (_moPending.Count == 0 && _signalSlots.Count == 0)
        {
            return;
        }

        // 2. The observers to notify, in creation order.
        var notify = new List<MutationObserver>(_moPending);
        _moPending.Clear();
        notify.Sort(static (a, b) => a.Sequence.CompareTo(b.Sequence));

        // 3, 4. The signal slots are taken and the list emptied (DOM 4.2.2.5); their slotchange is fired after the observers ran (step 6).
        List<int> signalSet = [.. _signalSlots];
        _signalSlots.Clear();
        _signalSet.Clear();
        List<Exception>? errors = null;
        foreach (MutationObserver mo in notify)
        {
            MutationRecord[] records = mo.DrainQueue();
            foreach (MoReg t in mo.Transients)
            {
                t.Doc.MoRemoveReg(t);
            }

            mo.Transients.Clear();
            if (records.Length == 0)
            {
                continue;
            }

            try
            {
                mo.Invoke(records);
            }
            catch (Exception e)
            {
                if (MutationObserverExceptionReporter is { } report)
                {
                    report(e);
                }
                else
                {
                    (errors ??= []).Add(e);
                }
            }
        }

        // 6. Fire slotchange at each signalled slot that is still there.
        foreach (int slot in signalSet)
        {
            if ((_flags[slot] & FLive) != 0)
            {
                FireSlotChange(slot);
            }
        }

        if (errors is not null)
        {
            throw errors.Count == 1 ? errors[0] : new AggregateException(errors);
        }
    }
}
