using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>The kind of change a <see cref="MutationRecord"/> describes (DOM Standard 4.3.3, <c>MutationRecord.type</c>).</summary>
public enum MutationRecordType
{
    /// <summary>An attribute was set, changed or removed.</summary>
    Attributes = 0,

    /// <summary>The data of a text node, comment or processing instruction changed.</summary>
    CharacterData = 1,

    /// <summary>Children were added to or removed from a node.</summary>
    ChildList = 2,
}

/// <summary>One observed change (DOM Standard 4.3.3). Records are immutable; the node lists are shared read-only arrays.</summary>
public sealed class MutationRecord
{
    private static readonly MutableNode[] NoNodes = [];

    internal MutationRecord(MutationRecordType type, MutableNode target, MutableNode[]? added, MutableNode[]? removed, MutableNode previous, MutableNode next, string? attributeName, string? attributeNamespace, string? oldValue)
    {
        Type = type;
        Target = target;
        AddedNodes = added ?? NoNodes;
        RemovedNodes = removed ?? NoNodes;
        PreviousSibling = previous;
        NextSibling = next;
        AttributeName = attributeName;
        AttributeNamespace = attributeNamespace;
        OldValue = oldValue;
    }

    /// <summary>The kind of change.</summary>
    public MutationRecordType Type { get; }

    /// <summary>The DOM <c>type</c> string: <c>attributes</c>, <c>characterData</c> or <c>childList</c>.</summary>
    public string TypeName => Type switch
    {
        MutationRecordType.Attributes => "attributes",
        MutationRecordType.CharacterData => "characterData",
        _ => "childList",
    };

    /// <summary>The node whose attribute, data or children changed.</summary>
    public MutableNode Target { get; }

    /// <summary>The nodes added by a child-list change, in tree order; empty otherwise.</summary>
    public IReadOnlyList<MutableNode> AddedNodes { get; }

    /// <summary>The nodes removed by a child-list change, in tree order; empty otherwise.</summary>
    public IReadOnlyList<MutableNode> RemovedNodes { get; }

    /// <summary>For a child-list change, the sibling before the added or removed nodes; the null node for other changes or when there was none.</summary>
    public MutableNode PreviousSibling { get; }

    /// <summary>For a child-list change, the sibling after the added or removed nodes; the null node for other changes or when there was none.</summary>
    public MutableNode NextSibling { get; }

    /// <summary>For an attribute change, the attribute's local name; otherwise <see langword="null"/>.</summary>
    public string? AttributeName { get; }

    /// <summary>For a change to a namespaced attribute, its namespace URI; otherwise <see langword="null"/>.</summary>
    public string? AttributeNamespace { get; }

    /// <summary>The value before the change, only when the observer asked for it (<see cref="MutationObserverInit.AttributeOldValue"/> or <see cref="MutationObserverInit.CharacterDataOldValue"/>) and the change is an attribute or data change; otherwise <see langword="null"/>.</summary>
    public string? OldValue { get; }
}

/// <summary>What a <see cref="MutationObserver"/> watches (DOM Standard 4.3.2, <c>MutationObserverInit</c>). A <see langword="null"/> flag is "not given", which matters for the defaults described on each member.</summary>
public sealed class MutationObserverInit
{
    /// <summary>Observe additions and removals of the target's children. Default: false.</summary>
    public bool? ChildList { get; init; }

    /// <summary>Observe the target's attributes. When not given it defaults to true if <see cref="AttributeOldValue"/> or <see cref="AttributeFilter"/> is given.</summary>
    public bool? Attributes { get; init; }

    /// <summary>Observe the target's character data. When not given it defaults to true if <see cref="CharacterDataOldValue"/> is given.</summary>
    public bool? CharacterData { get; init; }

    /// <summary>Also observe the target's descendants. Default: false.</summary>
    public bool? Subtree { get; init; }

    /// <summary>Record the attribute's value before the change. Needs attribute observation.</summary>
    public bool? AttributeOldValue { get; init; }

    /// <summary>Record the data before the change. Needs character-data observation.</summary>
    public bool? CharacterDataOldValue { get; init; }

    /// <summary>Observe only attributes with these local names (compared exactly, and only attributes with no namespace). Needs attribute observation.</summary>
    public IReadOnlyList<string>? AttributeFilter { get; init; }
}

/// <summary>
/// A DOM <c>MutationObserver</c> over a <see cref="MutableDocument"/> (DOM Standard 4.3). Records are queued as the document is edited and
/// handed to the callback only when the host calls <see cref="MutableDocument.NotifyMutationObservers"/>. An observer that watches nothing
/// costs the document nothing. Observers are not thread-safe; use them from the thread that edits the document.
/// </summary>
public sealed class MutationObserver
{
    private static long s_sequence;

    private readonly Action<IReadOnlyList<MutationRecord>, MutationObserver> _callback;

    internal readonly long Sequence = Interlocked.Increment(ref s_sequence);
    internal readonly List<MutationRecord> Queue = [];
    internal readonly List<MutableDocument.MoReg> Regs = [];
    internal readonly List<MutableDocument.MoReg> Transients = [];

    /// <summary>Creates an observer.</summary>
    /// <param name="callback">Called with the queued records and this observer by <see cref="MutableDocument.NotifyMutationObservers"/>, once per notification and only when there are records.</param>
    /// <exception cref="ArgumentNullException"><paramref name="callback"/> is null.</exception>
    public MutationObserver(Action<IReadOnlyList<MutationRecord>, MutationObserver> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        _callback = callback;
    }

    /// <summary>Starts observing <paramref name="target"/> (DOM <c>observe</c>). Observing a node this observer already watches replaces its options.</summary>
    /// <param name="target">The node to watch; any kind of node, including a document or fragment.</param>
    /// <param name="options">What to watch.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is the null node.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.TypeError"/> when none of childList, attributes and characterData is true after the defaults, or when attributeOldValue or attributeFilter is given with attributes false, or characterDataOldValue with characterData false; <see cref="DomExceptionKind.StaleNode"/> for a released node.</exception>
    public void Observe(MutableNode target, MutationObserverInit options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (target.IsNull)
        {
            throw new ArgumentException("The target is the null node.", nameof(target));
        }

        target.Document!.MoObserve(this, target, options);
    }

    /// <summary>Stops observing everything and drops the queued records (DOM <c>disconnect</c>).</summary>
    public void Disconnect()
    {
        foreach (MutableDocument.MoReg r in Regs.ToArray())
        {
            r.Doc.MoRemoveReg(r);
        }

        foreach (MutableDocument.MoReg r in Transients.ToArray())
        {
            r.Doc.MoRemoveReg(r);
        }

        Regs.Clear();
        Transients.Clear();
        DrainQueue();
    }

    /// <summary>Returns the queued records and empties the queue (DOM <c>takeRecords</c>).</summary>
    /// <returns>The records in the order they were queued; empty when there are none.</returns>
    public IReadOnlyList<MutationRecord> TakeRecords() => DrainQueue();

    internal MutationRecord[] DrainQueue()
    {
        if (Queue.Count == 0)
        {
            return [];
        }

        MutationRecord[] all = Queue.ToArray();
        Queue.Clear();
        foreach (MutationRecord r in all)
        {
            r.Target.Document!.MoRecordsTaken(1);
        }

        return all;
    }

    internal void Invoke(MutationRecord[] records) => _callback(records, this);
}
