using System;

namespace RecursiveAI.OneHtml.Mutation;

/// <summary>Where <see cref="MutableNode.InsertAdjacentHtml"/> puts the parsed nodes, relative to the element (DOM Parsing, <c>insertAdjacentHTML</c>).</summary>
public enum InsertPosition
{
    /// <summary>Before the element, as its previous siblings.</summary>
    BeforeBegin = 0,

    /// <summary>Inside the element, before its first child.</summary>
    AfterBegin = 1,

    /// <summary>Inside the element, after its last child.</summary>
    BeforeEnd = 2,

    /// <summary>After the element, as its next siblings.</summary>
    AfterEnd = 3,
}

/// <summary>The kinds of failure a mutation can report through <see cref="DomException"/>.</summary>
public enum DomExceptionKind
{
    /// <summary>The insertion would make a tree the DOM does not allow (DOM Standard, "ensure pre-insertion validity").</summary>
    HierarchyRequest = 0,

    /// <summary>A reference child is not a child of the parent.</summary>
    NotFound = 1,

    /// <summary>A name or token is not allowed.</summary>
    InvalidCharacter = 2,

    /// <summary>A node belongs to another <see cref="MutableDocument"/>.</summary>
    WrongDocument = 3,

    /// <summary>A handle refers to a node that was released.</summary>
    StaleNode = 4,

    /// <summary>A limit of <see cref="MutableDocumentOptions"/> would be exceeded.</summary>
    LimitExceeded = 5,

    /// <summary>The operation is not supported for this node, as <c>NotSupportedError</c> in the DOM (attaching a shadow root to an element that cannot host one).</summary>
    NotSupported = 6,
}

/// <summary>A DOM-level failure. The document is unchanged when one is thrown, except for <see cref="DomExceptionKind.LimitExceeded"/> from observer nesting, where the commit is complete.</summary>
public sealed class DomException : InvalidOperationException
{
    internal DomException(DomExceptionKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    /// <summary>What went wrong.</summary>
    public DomExceptionKind Kind { get; }
}

/// <summary>The interaction contexts of a style context that can point at a node.</summary>
[Flags]
public enum InteractionContexts
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>The focused element.</summary>
    Focus = 1,

    /// <summary>The hovered element.</summary>
    Hover = 2,

    /// <summary>The active element.</summary>
    Active = 4,

    /// <summary>The <c>:target</c> element.</summary>
    Target = 8,
}

/// <summary>Limits and settings of a <see cref="MutableDocument"/>. Every limit is checked before the work or allocation it guards; a violation throws <see cref="DomException"/> with kind <see cref="DomExceptionKind.LimitExceeded"/> and changes nothing.</summary>
public sealed class MutableDocumentOptions
{
    /// <summary>The most live slots (attached or detached nodes). Default 4,194,304.</summary>
    public int MaxNodes { get; init; } = 4 * 1024 * 1024;

    /// <summary>The most attributes on one element. Default 1,024.</summary>
    public int MaxAttributesPerElement { get; init; } = 1024;

    /// <summary>The most attributes in the document. Default 4,194,304.</summary>
    public int MaxTotalAttributes { get; init; } = 4 * 1024 * 1024;

    /// <summary>The deepest tree an insertion may make. Default 4,096.</summary>
    public int MaxDepth { get; init; } = 4096;

    /// <summary>The most characters in one attribute value or one text node. Default 1,048,576.</summary>
    public int MaxValueLength { get; init; } = 1024 * 1024;

    /// <summary>The most characters in all live attribute values and character data together. Default 268,435,456.</summary>
    public long MaxValueStoreChars { get; init; } = 256L * 1024 * 1024;

    /// <summary>The most distinct element and attribute names the document may add to the fixed ones. Default 1,048,576.</summary>
    public int MaxNames { get; init; } = 1024 * 1024;

    /// <summary>The most commits made from inside observers during one delivery. Default 64.</summary>
    public int MaxObserverNesting { get; init; } = 64;

    /// <summary>How many commits back <see cref="MutableDocument.ChangesSince"/> can name nodes precisely. Default 256.</summary>
    public int JournalCommits { get; init; } = 256;

    /// <summary>The parse limits for <see cref="MutableDocument.ParseFragment(string, MutableNode)"/> and <see cref="MutableNode.SetInnerHtml"/>; <see langword="null"/> means <see cref="ParseLimits.Default"/>.</summary>
    public ParseLimits? FragmentLimits { get; init; }
}
