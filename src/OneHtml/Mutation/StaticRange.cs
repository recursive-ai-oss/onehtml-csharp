using System;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>The dictionary a <see cref="StaticRange"/> is made from (DOM Standard 5.4, <c>StaticRangeInit</c>).</summary>
/// <param name="StartContainer">The node the range starts in.</param>
/// <param name="StartOffset">The offset in <paramref name="StartContainer"/>.</param>
/// <param name="EndContainer">The node the range ends in.</param>
/// <param name="EndOffset">The offset in <paramref name="EndContainer"/>.</param>
public readonly record struct StaticRangeInit(MutableNode StartContainer, int StartOffset, MutableNode EndContainer, int EndOffset);

/// <summary>
/// A DOM <c>StaticRange</c> (DOM Standard 5.4): two boundary points that never change, whatever happens to the tree afterwards.
/// </summary>
/// <remarks>
/// <para>Unlike <see cref="LiveRange"/> it is not registered anywhere and costs nothing during mutation. The offsets are not
/// validated against the containers' lengths, and the start may come after the end; the spec leaves both to the user of the range
/// (Input Events 2 hands them to scripts as they are).</para>
/// <para>The one check is the constructor's: a document type node is refused with <see cref="DomExceptionKind.InvalidNodeTypeError"/>.
/// The library has no attribute nodes, so the spec's second refusal (an <c>Attr</c> container) cannot arise here; a runtime that wraps
/// attributes as nodes applies it before calling.</para>
/// </remarks>
public sealed class StaticRange
{
    /// <summary>Makes a range from the four values of a <see cref="StaticRangeInit"/>.</summary>
    /// <param name="init">The boundary points.</param>
    /// <exception cref="ArgumentException">A container is the null node.</exception>
    /// <exception cref="DomException">A container is a document type (<c>InvalidNodeTypeError</c>).</exception>
    public StaticRange(StaticRangeInit init)
    {
        if (init.StartContainer.IsNull || init.EndContainer.IsNull)
        {
            throw new ArgumentException("A static range needs both containers.", nameof(init));
        }

        if (init.StartContainer.Kind == NodeKind.DocumentType || init.EndContainer.Kind == NodeKind.DocumentType)
        {
            throw new DomException(DomExceptionKind.InvalidNodeTypeError, "A static range cannot start or end in a document type.");
        }

        StartContainer = init.StartContainer;
        StartOffset = init.StartOffset;
        EndContainer = init.EndContainer;
        EndOffset = init.EndOffset;
    }

    /// <summary>Makes a range from two boundary points. Same rules as <see cref="StaticRange(StaticRangeInit)"/>.</summary>
    /// <param name="start">The start.</param>
    /// <param name="end">The end.</param>
    public StaticRange(BoundaryPoint start, BoundaryPoint end)
        : this(new StaticRangeInit(start.Node, start.Offset, end.Node, end.Offset))
    {
    }

    /// <summary>The node the range starts in.</summary>
    public MutableNode StartContainer { get; }

    /// <summary>The start offset, as given.</summary>
    public int StartOffset { get; }

    /// <summary>The node the range ends in.</summary>
    public MutableNode EndContainer { get; }

    /// <summary>The end offset, as given.</summary>
    public int EndOffset { get; }

    /// <summary>The start as a boundary point.</summary>
    public BoundaryPoint Start => new(StartContainer, StartOffset);

    /// <summary>The end as a boundary point.</summary>
    public BoundaryPoint End => new(EndContainer, EndOffset);

    /// <summary>True when start and end are the same node and the same offset (DOM 5.4, "collapsed").</summary>
    public bool Collapsed => StartContainer == EndContainer && StartOffset == EndOffset;
}
