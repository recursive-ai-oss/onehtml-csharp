using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>
/// A DOM boundary point: a node and an offset into it. For a text node, comment or processing instruction the offset counts UTF-16
/// code units of its data; for any other node it counts children (DOM Standard 5.2, "boundary point").
/// </summary>
/// <param name="Node">The node. The null node only in a default value.</param>
/// <param name="Offset">The offset, from 0 to the node's length.</param>
public readonly record struct BoundaryPoint(MutableNode Node, int Offset);

/// <summary>
/// The live ranges and node iterators registered with one <see cref="MutableDocument"/>, so the mutation algorithms can adjust their
/// boundary points the way the DOM Standard requires (live range steps in "insert", "remove", "replace data" and "split a Text node",
/// the <c>normalize()</c> steps, and the NodeIterator pre-remove steps).
/// </summary>
/// <remarks>
/// <para>Only the mutation-time half of DOM ranges and node iterators lives here. Creating Range objects, comparing and cloning them,
/// extracting content, and iterator traversal and filtering are the caller's, built on this class and on ordinary
/// <see cref="MutableNode"/> calls; the caller reads the adjusted points through <see cref="LiveRange"/> and <see cref="LiveNodeIterator"/>.</para>
/// <para>Cost: with nothing registered, no mutation does any extra work and nothing allocates. With <c>R</c> registered ranges and
/// iterators, a removal costs O(R × depth) plus the node's index among its siblings, an insertion before a child costs O(R) plus that
/// child's index, and a data change or split costs O(R). Registered ranges are held strongly until <see cref="LiveRange.Unregister"/>.</para>
/// <para>Like the document, the set is for one writer thread at a time.</para>
/// </remarks>
public sealed class LiveRangeSet
{
    private readonly MutableDocument _doc;
    internal readonly List<LiveRange> Ranges = [];
    internal readonly List<LiveNodeIterator> Iterators = [];

    internal LiveRangeSet(MutableDocument doc) => _doc = doc;

    /// <summary>How many live ranges are registered.</summary>
    public int RangeCount => Ranges.Count;

    /// <summary>How many node iterators are registered.</summary>
    public int IteratorCount => Iterators.Count;

    /// <summary>Registers a live range. Its points are validated as <see cref="LiveRange.Set"/> does and then followed through every mutation.</summary>
    /// <param name="start">The start point.</param>
    /// <param name="end">The end point. The caller keeps start before end; the registry only adjusts, it never reorders.</param>
    /// <returns>The registered range; call <see cref="LiveRange.Unregister"/> when it is no longer needed.</returns>
    /// <exception cref="ArgumentException">A node is the null node.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/>, <see cref="DomExceptionKind.IndexSizeError"/> for an offset past the node's length, or <see cref="DomExceptionKind.LimitExceeded"/> past <see cref="MutableDocumentOptions.MaxLiveRanges"/>.</exception>
    public LiveRange Register(BoundaryPoint start, BoundaryPoint end)
    {
        int ss = _doc.LrCheckPoint(start);
        int es = _doc.LrCheckPoint(end);
        _doc.LrCheckRoom(Ranges.Count + Iterators.Count);
        var r = new LiveRange(this, ss, start.Offset, es, end.Offset) { Index = Ranges.Count };
        Ranges.Add(r);
        _doc.LrSetOn(true);
        return r;
    }

    /// <summary>Registers a range collapsed at one point.</summary>
    /// <param name="point">The point.</param>
    /// <returns>The registered range.</returns>
    /// <exception cref="DomException">As for <see cref="Register(BoundaryPoint, BoundaryPoint)"/>.</exception>
    public LiveRange Register(BoundaryPoint point) => Register(point, point);

    /// <summary>Registers a node iterator's position so removals move it as DOM Standard 6.1 requires.</summary>
    /// <param name="root">The iterator's root.</param>
    /// <param name="reference">The reference node; normally the root at the start.</param>
    /// <param name="pointerBeforeReference">Whether the pointer is before the reference.</param>
    /// <returns>The registered iterator record.</returns>
    /// <exception cref="ArgumentException">A node is the null node.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/> or <see cref="DomExceptionKind.LimitExceeded"/>.</exception>
    public LiveNodeIterator RegisterIterator(MutableNode root, MutableNode reference, bool pointerBeforeReference)
    {
        int rs = _doc.LrCheckNode(root);
        int fs = _doc.LrCheckNode(reference);
        _doc.LrCheckRoom(Ranges.Count + Iterators.Count);
        var it = new LiveNodeIterator(this, rs, fs, pointerBeforeReference) { Index = Iterators.Count };
        Iterators.Add(it);
        _doc.LrSetOn(true);
        return it;
    }

    internal void Remove(LiveRange r)
    {
        int i = r.Index;
        if (i < 0 || i >= Ranges.Count || !ReferenceEquals(Ranges[i], r))
        {
            return;
        }

        LiveRange last = Ranges[^1];
        Ranges[i] = last;
        last.Index = i;
        Ranges.RemoveAt(Ranges.Count - 1);
        r.Index = -1;
        _doc.LrSetOn(Ranges.Count + Iterators.Count > 0);
    }

    internal void Remove(LiveNodeIterator it)
    {
        int i = it.Index;
        if (i < 0 || i >= Iterators.Count || !ReferenceEquals(Iterators[i], it))
        {
            return;
        }

        LiveNodeIterator last = Iterators[^1];
        Iterators[i] = last;
        last.Index = i;
        Iterators.RemoveAt(Iterators.Count - 1);
        it.Index = -1;
        _doc.LrSetOn(Ranges.Count + Iterators.Count > 0);
    }

    internal MutableDocument Document => _doc;
}

/// <summary>
/// A registered live range: two boundary points that the mutation algorithms keep up to date (DOM Standard 5.5 and 5.6).
/// </summary>
/// <remarks>
/// Reading <see cref="Start"/> and <see cref="End"/> gives the current points. Setting them here is a raw store of already-validated
/// points: the Range algorithms that decide what to set (<c>setStart</c> collapsing the other end, root checks, and so on) are the
/// caller's. If a boundary node is released with <see cref="MutableDocument.Release"/>, the range is reset to the document node at offset 0.
/// </remarks>
public sealed class LiveRange
{
    private readonly LiveRangeSet _set;

    internal int Index;
    internal int SS;
    internal int SO;
    internal int ES;
    internal int EO;

    internal LiveRange(LiveRangeSet set, int ss, int so, int es, int eo)
    {
        _set = set;
        SS = ss;
        SO = so;
        ES = es;
        EO = eo;
    }

    /// <summary>The start point.</summary>
    public BoundaryPoint Start => new(_set.Document.Make(SS), SO);

    /// <summary>The end point.</summary>
    public BoundaryPoint End => new(_set.Document.Make(ES), EO);

    /// <summary>The start node.</summary>
    public MutableNode StartNode => _set.Document.Make(SS);

    /// <summary>The start offset.</summary>
    public int StartOffset => SO;

    /// <summary>The end node.</summary>
    public MutableNode EndNode => _set.Document.Make(ES);

    /// <summary>The end offset.</summary>
    public int EndOffset => EO;

    /// <summary>True until <see cref="Unregister"/> is called.</summary>
    public bool IsRegistered => Index >= 0;

    /// <summary>Stores both points.</summary>
    /// <param name="start">The new start.</param>
    /// <param name="end">The new end.</param>
    /// <exception cref="ArgumentException">A node is the null node.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/>, <see cref="DomExceptionKind.StaleNode"/> or <see cref="DomExceptionKind.IndexSizeError"/>; nothing changes then.</exception>
    public void Set(BoundaryPoint start, BoundaryPoint end)
    {
        int ss = _set.Document.LrCheckPoint(start);
        int es = _set.Document.LrCheckPoint(end);
        SS = ss;
        SO = start.Offset;
        ES = es;
        EO = end.Offset;
    }

    /// <summary>Stores the start point only.</summary>
    /// <param name="start">The new start.</param>
    /// <exception cref="DomException">As for <see cref="Set"/>.</exception>
    public void SetStart(BoundaryPoint start)
    {
        SS = _set.Document.LrCheckPoint(start);
        SO = start.Offset;
    }

    /// <summary>Stores the end point only.</summary>
    /// <param name="end">The new end.</param>
    /// <exception cref="DomException">As for <see cref="Set"/>.</exception>
    public void SetEnd(BoundaryPoint end)
    {
        ES = _set.Document.LrCheckPoint(end);
        EO = end.Offset;
    }

    /// <summary>Stops following mutations. The points keep their last values. Unregistering twice does nothing.</summary>
    public void Unregister() => _set.Remove(this);
}

/// <summary>
/// A registered node iterator position: root, reference node and pointer-before-reference flag, adjusted by the NodeIterator pre-remove
/// steps (DOM Standard 6.1) whenever a node is removed.
/// </summary>
/// <remarks>Traversal and filtering are the caller's; it moves the reference with <see cref="Set"/>. When the candidate reference of a traversal in progress is set (<see cref="SetCandidate"/>), it is adjusted too. If the root or reference node is released, the iterator is unregistered.</remarks>
public sealed class LiveNodeIterator
{
    private readonly LiveRangeSet _set;

    internal int Index;
    internal int Root;
    internal int Ref;
    internal bool Before;
    internal int Cand = -1;
    internal bool CandBefore;

    internal LiveNodeIterator(LiveRangeSet set, int root, int reference, bool before)
    {
        _set = set;
        Root = root;
        Ref = reference;
        Before = before;
    }

    /// <summary>The iterator's root.</summary>
    public MutableNode RootNode => _set.Document.Make(Root);

    /// <summary>The reference node.</summary>
    public MutableNode Reference => _set.Document.Make(Ref);

    /// <summary>True when the pointer is before the reference node.</summary>
    public bool PointerBeforeReference => Before;

    /// <summary>The candidate reference of a traversal in progress, or the null node.</summary>
    public MutableNode CandidateReference => _set.Document.Make(Cand);

    /// <summary>The candidate's pointer-before flag; meaningful only while <see cref="CandidateReference"/> is not null.</summary>
    public bool CandidatePointerBeforeReference => CandBefore;

    /// <summary>True until <see cref="Unregister"/> is called or the root or reference node is released.</summary>
    public bool IsRegistered => Index >= 0;

    /// <summary>Sets the reference and the pointer flag.</summary>
    /// <param name="reference">The new reference node.</param>
    /// <param name="pointerBeforeReference">The new flag.</param>
    /// <exception cref="ArgumentException">The node is the null node.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/> or <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public void Set(MutableNode reference, bool pointerBeforeReference)
    {
        Ref = _set.Document.LrCheckNode(reference);
        Before = pointerBeforeReference;
    }

    /// <summary>Sets the candidate reference of a traversal in progress.</summary>
    /// <param name="candidate">The candidate node.</param>
    /// <param name="pointerBeforeReference">Its flag.</param>
    /// <exception cref="ArgumentException">The node is the null node.</exception>
    /// <exception cref="DomException"><see cref="DomExceptionKind.WrongDocument"/> or <see cref="DomExceptionKind.StaleNode"/>.</exception>
    public void SetCandidate(MutableNode candidate, bool pointerBeforeReference)
    {
        Cand = _set.Document.LrCheckNode(candidate);
        CandBefore = pointerBeforeReference;
    }

    /// <summary>Clears the candidate reference.</summary>
    public void ClearCandidate() => Cand = -1;

    /// <summary>Stops following mutations. Unregistering twice does nothing.</summary>
    public void Unregister() => _set.Remove(this);
}
