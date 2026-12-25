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

/// <summary>
/// The kinds of failure a mutation can report through <see cref="DomException"/>. Each of the DOM Standard's exception names has a member of
/// the same name; the first four also keep the shorter names they had before (the same value). See <see cref="DomException.Name"/>.
/// </summary>
public enum DomExceptionKind
{
    /// <summary>The insertion would make a tree the DOM does not allow (DOM Standard, "ensure pre-insertion validity"). <c>HierarchyRequestError</c>.</summary>
    HierarchyRequest = 0,

    /// <summary>The DOM name of <see cref="HierarchyRequest"/>.</summary>
    HierarchyRequestError = HierarchyRequest,

    /// <summary>A reference child is not a child of the parent. <c>NotFoundError</c>.</summary>
    NotFound = 1,

    /// <summary>The DOM name of <see cref="NotFound"/>.</summary>
    NotFoundError = NotFound,

    /// <summary>A name or token is not allowed. <c>InvalidCharacterError</c>.</summary>
    InvalidCharacter = 2,

    /// <summary>The DOM name of <see cref="InvalidCharacter"/>.</summary>
    InvalidCharacterError = InvalidCharacter,

    /// <summary>A node belongs to another <see cref="MutableDocument"/> where the operation does not adopt it (<see cref="MutableNode.GetAttributeNode"/> and the like). Inserting a node of another document adopts it instead. <c>WrongDocumentError</c>.</summary>
    WrongDocument = 3,

    /// <summary>The DOM name of <see cref="WrongDocument"/>.</summary>
    WrongDocumentError = WrongDocument,

    /// <summary>A handle refers to a node that was released. Not a DOM exception: a handle that outlived its node.</summary>
    StaleNode = 4,

    /// <summary>A limit of <see cref="MutableDocumentOptions"/> would be exceeded. Not a DOM exception.</summary>
    LimitExceeded = 5,

    /// <summary>An argument is not valid in the way a WebIDL <c>TypeError</c> reports, such as a <see cref="MutationObserverInit"/> that watches nothing.</summary>
    TypeError = 6,

    /// <summary>An offset is past the end of the data. <c>IndexSizeError</c>.</summary>
    IndexSizeError = 7,

    /// <summary>A qualified name and namespace do not go together. <c>NamespaceError</c>. Thrown by <see cref="MutableDocument.CreateElementNS"/>, <see cref="MutableDocument.CreateAttributeNS"/> and <see cref="MutableNode.SetAttributeNS"/>.</summary>
    NamespaceError = 8,

    /// <summary>The object is in a state that does not allow the operation. <c>InvalidStateError</c>. The XML serializer throws it for a tree that cannot be written as well-formed XML.</summary>
    InvalidStateError = 9,

    /// <summary>The operation is not supported. <c>NotSupportedError</c>. Thrown by attaching a shadow root to an element that cannot host one or already has one, and by cloning or importing a shadow root.</summary>
    NotSupportedError = 10,

    /// <summary>A string does not parse (an empty class token; later selectors). <c>SyntaxError</c>.</summary>
    SyntaxError = 11,

    /// <summary>An attribute node is already in use by another element. <c>InUseAttributeError</c>. Thrown by <see cref="MutableNode.SetAttributeNode"/>.</summary>
    InUseAttributeError = 12,

    /// <summary>The node is of a type the operation cannot use. <c>InvalidNodeTypeError</c>. The XML serializer throws it for a tree that cannot be written as well-formed XML.</summary>
    InvalidNodeTypeError = 13,

    /// <summary>The operation is not allowed. <c>NotAllowedError</c>. The XML serializer throws it for a tree that cannot be written as well-formed XML.</summary>
    NotAllowedError = 14,
}

/// <summary>A DOM-level failure. The document is unchanged when one is thrown, except for <see cref="DomExceptionKind.LimitExceeded"/> from observer nesting, where the commit is complete.</summary>
public sealed class DomException : InvalidOperationException
{
    /// <summary>Makes the exception a script runtime throws for <c>new DOMException(message, name)</c> or reports from its own DOM-shaped operations.</summary>
    /// <param name="kind">What went wrong; <see cref="Name"/> is derived from it.</param>
    /// <param name="message">The message.</param>
    public DomException(DomExceptionKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    /// <summary>What went wrong.</summary>
    public DomExceptionKind Kind { get; }

    /// <summary>The DOM Standard's exception name for <see cref="Kind"/>, such as <c>HierarchyRequestError</c> (what <c>DOMException.name</c> holds); <c>TypeError</c> for a type error; <c>StaleNode</c> and <c>LimitExceeded</c> for the two kinds that are not DOM exceptions.</summary>
    public string Name => Kind switch
    {
        DomExceptionKind.HierarchyRequest => "HierarchyRequestError",
        DomExceptionKind.NotFound => "NotFoundError",
        DomExceptionKind.InvalidCharacter => "InvalidCharacterError",
        DomExceptionKind.WrongDocument => "WrongDocumentError",
        DomExceptionKind.IndexSizeError => "IndexSizeError",
        DomExceptionKind.NamespaceError => "NamespaceError",
        DomExceptionKind.InvalidStateError => "InvalidStateError",
        DomExceptionKind.NotSupportedError => "NotSupportedError",
        DomExceptionKind.SyntaxError => "SyntaxError",
        DomExceptionKind.InUseAttributeError => "InUseAttributeError",
        DomExceptionKind.InvalidNodeTypeError => "InvalidNodeTypeError",
        DomExceptionKind.NotAllowedError => "NotAllowedError",
        DomExceptionKind.TypeError => "TypeError",
        DomExceptionKind.StaleNode => "StaleNode",
        _ => "LimitExceeded",
    };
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

    /// <summary>The element whose scroll marker is the current one (<c>:target-current</c>).</summary>
    TargetCurrent = 16,
}

/// <summary>Limits and settings of a <see cref="MutableDocument"/>. Every limit is checked before the work or allocation it guards; a violation throws <see cref="DomException"/> with kind <see cref="DomExceptionKind.LimitExceeded"/> and changes nothing.</summary>
public sealed class MutableDocumentOptions
{
    /// <summary>The most live slots (attached or detached nodes). Default 4,194,304.</summary>
    public int MaxNodes { get; init; } = 4 * 1024 * 1024;

    /// <summary>The most attributes on one element. Default 1,024.</summary>
    public int MaxAttributesPerElement { get; init; } = 4096;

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

    /// <summary>The most mutation records that may wait for <see cref="MutableDocument.NotifyMutationObservers"/> across the observers of the document. Checked before each edit while any observer is registered, so one edit can pass it by the records that edit queues. Default 1,048,576.</summary>
    public int MaxQueuedMutationRecords { get; init; } = 1024 * 1024;

    /// <summary>The most live ranges and node iterators that may be registered at once (<see cref="MutableDocument.LiveRanges"/>). Every removal visits each of them, so this also bounds the work one mutation does. Default 1,048,576.</summary>
    public int MaxLiveRanges { get; init; } = 1024 * 1024;

    /// <summary>The deepest nesting of custom element work: constructors that construct other custom elements, and reaction scopes pushed inside reactions. Default 256.</summary>
    public int MaxCustomElementNesting { get; init; } = 256;

    /// <summary>How many commits back <see cref="MutableDocument.ChangesSince"/> can name nodes precisely. Default 256.</summary>
    public int JournalCommits { get; init; } = 256;

    /// <summary>
    /// About how much memory the change records kept for <see cref="MutableDocument.ChangesSince"/> may take, in bytes: the records of
    /// inserted, removed, moved and changed nodes and the old and new values they hold. The oldest commits are forgotten first, and the
    /// latest commit is kept whatever its size. Asking for changes since a forgotten version gives a result with
    /// <see cref="DocumentChanges.IsApproximate"/> true, as beyond <see cref="JournalCommits"/>. Zero or less keeps only the latest commit.
    /// Default 8,388,608.
    /// </summary>
    public long JournalBytes { get; init; } = 8 * 1024 * 1024;

    /// <summary>The longest XML text <see cref="MutableDocument.ParseXml"/> accepts, in characters; longer input is refused before any work. Default 67,108,864.</summary>
    public int MaxXmlInputLength { get; init; } = 64 * 1024 * 1024;

    /// <summary>The most characters all entity references of one XML parse may expand to, counted as each reference is expanded. Bounds entity-expansion attacks. Default 4,194,304.</summary>
    public long MaxEntityExpansionChars { get; init; } = 4L * 1024 * 1024;

    /// <summary>The deepest nesting of entity references in one XML parse (an entity whose text refers to another). Default 32.</summary>
    public int MaxEntityNesting { get; init; } = 32;

    /// <summary>The parse limits for <see cref="MutableDocument.ParseFragment(string, MutableNode)"/> and <see cref="MutableNode.SetInnerHtml"/>; <see langword="null"/> means <see cref="ParseLimits.Default"/>.</summary>
    public ParseLimits? FragmentLimits { get; init; }

    /// <summary>The initial value of <see cref="MutableDocument.AdoptedSheetSpecifierResolver"/>, so that roots a document is made with (parsed, or copied from a snapshot) resolve their <c>shadowrootadoptedstylesheets</c> specifiers. Default null: none resolve.</summary>
    public MutableDocument.AdoptedSheetResolver? AdoptedSheetSpecifierResolver
    {
        get => _specifierResolver;
        init
        {
            _specifierResolver = value;
            ResolveSpecs = value is null ? null : MutableDocument.ResolveSpecsHook;
        }
    }

    private MutableDocument.AdoptedSheetResolver? _specifierResolver;

    internal Action<MutableDocument, int, string>? ResolveSpecs { get; private set; }
}
