# Mutable working layer

**Status:** implemented. Everything here is an addition to the published API; no existing type changes behaviour. Section 14 lists where the built layer differs from the signatures and prose below (the differences win) and gives measured costs; figures marked *estimate* in sections 3 and 9 are the original design estimates, and section 14 has the measurements.

A `Document` never changes, and `Apply(edits)` returns the re-parse of edited markup. That is the right model for lossless source editing, and the wrong one for a program that mutates a live DOM many times a second (a script runtime, a UI toolkit). This layer adds a **mutable DOM** with the shape of the DOM Standard's mutation methods, stable node identity, a net-effect **change set** per commit, and immutable `Document` snapshots on demand that plug into `DocumentStyles`, `LiveDocumentStyles` and `AccessibilityTree`.

## 1. Model in one page

- A `MutableDocument` owns a mutable tree. It starts from a parsed `Document` (or an empty one) and is changed with DOM-style calls on `MutableNode` handles.
- **Reads see pending edits.** `appendChild` followed by `parentNode` shows the new parent immediately, as in the DOM. Snapshots (`Document`) show only committed state.
- **`Commit()` closes the current transaction.** It never re-parses, never rolls back and cannot fail on the content of the edits (every edit is validated when it is made). It returns a `DocumentCommit`: a version number, a `DocumentChanges` (what changed, net of the whole transaction) and a lazily built immutable `Document` snapshot.
- **Identity is a `MutableNode`**: document reference, slot and generation. It never changes for as long as the node lives, across any number of commits. A snapshot `Node` (document + index) is a *view* of a `MutableNode` at one version; `WorkingSnapshot` converts both ways.
- Snapshots are real `Document` objects, so selectors, `DocumentStyles`, `LiveDocumentStyles`, `AccessibilityTree`, the checker and the serializers work on them unchanged. They carry no source bytes (section 8).

### Why not `Apply`

`Apply` serializes the edit into markup, re-parses, and requires the re-parse to equal the expected tree. Trees built by DOM calls often cannot round-trip through markup: a `div` inside a `p`, a nested `a` or `form`, text directly inside `table`, an element with a name the tokenizer would not produce. A re-parse check would reject or silently reshape them. The working layer therefore builds snapshot columns directly from its own tree and never parses. (Fragment markup passed to `InnerHtml`-style calls does go through the fragment parser, as the DOM Standard says.)

## 2. Public API

Namespace `RecursiveAI.OneHtml.Mutation` (in `RecursiveAI.OneHtml`). Doc comments here are one line; the shipped ones state defaults and edge behaviour.

```csharp
public sealed class MutableDocument
{
    /// <summary>Starts a working document from a parsed document; each node's id equals its index in <paramref name="source"/>.</summary>
    public static MutableDocument Create(Document source, MutableDocumentOptions? options = null);

    /// <summary>The same as Create(Document.Parse(html)).</summary>
    public static MutableDocument Parse(string html, ParseOptions? parse = null, MutableDocumentOptions? options = null);

    public MutableDocumentOptions Options { get; }

    /// <summary>The document node (or the fragment root) of the working tree.</summary>
    public MutableNode Root { get; }
    public MutableNode DocumentElement { get; }

    // --- factories: detached nodes owned by this document ---
    public MutableNode CreateElement(string localName, ElementNamespace ns = ElementNamespace.Html);
    public MutableNode CreateTextNode(string data);
    public MutableNode CreateComment(string data);
    public MutableNode CreateDocumentFragment();
    /// <summary>HTML fragment parsing in the context of <paramref name="context"/>; returns a detached fragment holding the parsed nodes.</summary>
    public MutableNode ParseFragment(string html, MutableNode context);
    /// <summary>Copies a subtree of any snapshot (or of this document) into detached nodes; ids are new.</summary>
    public MutableNode Import(Node source, bool deep = true);
    public MutableNode CloneNode(MutableNode node, bool deep = false);

    // --- transactions ---
    /// <summary>True when edits were made since the last commit that changed something.</summary>
    public bool HasPendingChanges { get; }
    /// <summary>Closes the transaction; with nothing pending returns an empty commit at the current version and notifies nobody.</summary>
    public DocumentCommit Commit();
    /// <summary>Latest committed version; 0 is the starting document.</summary>
    public long Version { get; }
    /// <summary>The snapshot of the latest commit (built on first use).</summary>
    public WorkingSnapshot Snapshot(CancellationToken cancellationToken = default);
    /// <summary>Changes from an earlier snapshot of this document to the latest commit, merged as if they were one transaction.</summary>
    public DocumentChanges ChangesSince(WorkingSnapshot earlier);
    /// <summary>Called after each non-empty commit, in registration order, on the committing thread.</summary>
    public IDisposable Observe(Action<DocumentCommit> observer);

    // --- lifetime ---
    /// <summary>Frees a detached subtree's slots for reuse; handles into it become stale.</summary>
    public void Release(MutableNode detachedRoot);
    /// <summary>One more than the largest slot ever handed out; size slot-indexed side arrays to this and grow when it changes (it only grows).</summary>
    public int SlotCapacity { get; }
    public int NodeCount { get; }          // attached + detached, live slots
    public int AttachedNodeCount { get; }
    public int DetachedRootCount { get; }

    // --- serialization (plain HTML fragment serialization algorithm) ---
    public string SerializeChildren(MutableNode node, bool scriptingEnabled = false);
    public string SerializeNode(MutableNode node, bool scriptingEnabled = false);
}

public readonly struct MutableNode : IEquatable<MutableNode>
{
    public MutableDocument? Document { get; }          // null for the null node
    public bool IsNull { get; }
    /// <summary>A value unique to this node in its document for its lifetime; safe as a dictionary key from any thread.</summary>
    public ulong Key { get; }
    /// <summary>The node's slot, 0 ≤ Slot &lt; SlotCapacity. A consumer may index an array by it, and must compare <see cref="Key"/> to detect a reused slot.</summary>
    public int Slot { get; }
    public bool IsStale { get; }                        // released

    // --- reads (live; writer thread only) ---
    public NodeKind Kind { get; }
    public ElementNamespace Namespace { get; }
    public string LocalName { get; }
    public MutableNode Parent { get; }
    public MutableNode FirstChild { get; }
    public MutableNode LastChild { get; }
    public MutableNode NextSibling { get; }
    public MutableNode PreviousSibling { get; }
    public bool IsConnected { get; }                    // reaches Document.Root
    public MutableNode TemplateContent { get; }         // template elements: their content fragment
    public string? GetAttribute(string name);
    public bool HasAttribute(string name);
    public MutableAttributes Attributes { get; }        // (namespace, localName, value) in order
    public string Data { get; }                         // text, comment, PI
    public string TextContent { get; }
    public IEnumerable<MutableNode> Children { get; }   // struct enumerator, no allocation

    // --- structure (DOM "mutation methods"; each throws DomException before changing anything) ---
    public MutableNode AppendChild(MutableNode child);
    public MutableNode PrependChild(MutableNode child);
    public MutableNode InsertBefore(MutableNode child, MutableNode reference);   // reference null = append
    public MutableNode ReplaceChild(MutableNode newChild, MutableNode oldChild);
    public MutableNode RemoveChild(MutableNode child);
    public void Remove();                                                         // ChildNode.remove()
    public MutableNode MoveBefore(MutableNode node, MutableNode child);           // ParentNode.moveBefore(); child null = append
    public void ReplaceChildren(ReadOnlySpan<MutableNode> nodes);
    public void SetTextContent(string text);                                      // remove all children, insert one text node
    public void SetInnerHtml(string html);                                        // fragment-parse in this element's context, replace children
    public void InsertAdjacentHtml(InsertPosition position, string html);

    // --- attributes ---
    public void SetAttribute(string name, string value);
    public void SetAttribute(AttributeNamespace ns, string localName, string value);
    public bool RemoveAttribute(string name);
    public bool ToggleAttribute(string name, bool? force = null);

    // --- inline style (CSSOM single-property edits on the style attribute) ---
    /// <summary>Sets one declaration in the style attribute through the declaration helpers the editor uses; other declarations keep their text.</summary>
    public void SetStyleProperty(string property, string value, bool important = false);
    /// <summary>Removes one declaration; no-op when absent.</summary>
    public void RemoveStyleProperty(string property);

    // --- class list (DOMTokenList semantics over the class attribute) ---
    public bool AddClass(string token);
    public bool RemoveClass(string token);
    public bool ToggleClass(string token, bool? force = null);
    public bool HasClass(string token);

    // --- character data ---
    public void SetData(string data);                                             // text, comment, PI
}

public enum InsertPosition { BeforeBegin, AfterBegin, BeforeEnd, AfterEnd }

public sealed class MutableDocumentOptions
{
    public int MaxNodes { get; init; } = 4 * 1024 * 1024;              // live slots, attached or not
    public int MaxAttributesPerElement { get; init; } = 4096;
    public int MaxTotalAttributes { get; init; } = 4 * 1024 * 1024;
    public int MaxDepth { get; init; } = 4096;                         // tree depth after any insertion
    public int MaxValueLength { get; init; } = 1024 * 1024;            // one attribute value or one text node, in chars
    public long MaxValueStoreChars { get; init; } = 256L * 1024 * 1024; // live attribute and text characters
    public int MaxObserverNesting { get; init; } = 64;                 // commits made from inside observers during one delivery
    public int JournalCommits { get; init; } = 256;                    // how far back ChangesSince can name elements precisely
    public long JournalBytes { get; init; } = 8 * 1024 * 1024;         // about what the kept change records may weigh
    public ParseLimits? FragmentLimits { get; init; }                  // for ParseFragment / SetInnerHtml
}

public enum DomExceptionKind { HierarchyRequest, NotFound, InvalidCharacter, WrongDocument, StaleNode, LimitExceeded }

/// <summary>A DOM-level failure; the working document is unchanged.</summary>
public sealed class DomException : InvalidOperationException
{
    public DomExceptionKind Kind { get; }
}
```

Existing typed exceptions apply otherwise: `ArgumentNullException`/`ArgumentException` for bad arguments, `OperationCanceledException` for cancellation. `DomException` is the only new exception type; limit failures use `Kind == LimitExceeded` with the limit's name and value in the message (the working layer's limits are its own, not `HtmlLimitExceededException`).

### Rules the mutation methods follow

- **Insertion** follows the DOM Standard's "ensure pre-insertion validity", "pre-insert", "insert", "adopt" and "remove" algorithms: a node already in a tree is removed from its old parent first (that is how a move is made); inserting a document fragment inserts its children and empties it; an ancestor can't be inserted into its descendant; a document root accepts at most one element child, at most one doctype before it, comments and processing instructions; text can't be a child of a document; a node from another `MutableDocument` is adopted (copied into this document and the original released; `dom-node-model.md` section 6) after the checks pass. All checks happen before anything changes.
- **Attributes.** `SetAttribute(name, …)` on an HTML element lowercases the name with ASCII case folding (DOM "set an attribute value"; the document is an HTML document). Names must be non-empty and contain no ASCII whitespace, NUL, `/`, `>` or `=` (`InvalidCharacter`). Setting an existing attribute keeps its position; a new one goes last. Setting a value equal to the current one is a no-op and records nothing.
- **Class list** follows DOMTokenList: tokens split on ASCII whitespace; add/remove/toggle edit the `class` attribute through the ordered set serializer (duplicates collapse, order of first occurrence kept); a token with whitespace or an empty token is `InvalidCharacter`. A class edit that changes nothing writes nothing. A class edit that changes the token set rewrites the whole attribute value in normalized form, as the DOM does.
- **Text.** The DOM does not merge adjacent text nodes, so neither does a commit; `Normalize` merges them when a caller asks (`dom-node-model.md` section 4).
- **`SetInnerHtml`/`ParseFragment`** build a `FragmentContext` from the element (name, namespace, form association, quirks mode of the document) and use the existing fragment parser. A MathML `annotation-xml` context is an HTML integration point when its `encoding` attribute, at the time of the call, is `text/html` or `application/xhtml+xml` (HTML 13.2.6); how the element was made does not matter. Scripts stay inert text. `template` elements get a content fragment as the parser does. Markup that passes one of the document's limits throws and leaves none of its nodes behind.
- **Serialization of a `template`** and of void/raw-text elements follows HTML 13.3 as the existing `Document.SerializeNode` does.

### Moving a node

`MoveBefore` is the DOM Standard's "move" (4.2.3), a primitive of its own rather than a removal followed by an insertion. The node and the new parent must have the same shadow-including root; both may be in a disconnected tree. The node may be an element, text, comment or processing instruction, and a `child` equal to the node stands for its next sibling. A move to where the node already is still runs in full (records, range adjustments, custom element reactions) and lists nothing in the change set.

| State | Across a move |
|---|---|
| Node identity, attributes, form control value, checkedness and dirty flags | kept |
| Focus | kept, with no blur or focus events and no focus fix-up, also when the new place is inert or hidden (fix-up after rendering is the host's) |
| Host-reported states (popover showing, modal, open, media) | kept |
| `:hover`, `:active`, `:target` | the host's: the library keeps the node it was told, and a host that hit-tests reports again |
| Form owner, `disabled`, radio group, id and slot lookups, language, direction, style | read for the new place; a checked radio button whose form owner changes unchecks the others of its new group (HTML 4.10.5.1.16) |
| Live ranges, node iterators | pre-remove steps at the old place, then the insert adjustment at the new one, so a boundary inside the moved node collapses to the old parent |
| Mutation observers | a childList record for the old parent, then one for the new parent; subtree observers of the old place keep watching the node until delivery |
| Change set | one `Moved` entry, never `Removed` and `Inserted`; a restyle or tree update treats both places as changed |

## 3. Identity and the snapshot relationship

- **`MutableNode`** = (`MutableDocument`, `int slot`, `int generation`), 16 bytes like `Node`. Slots are the mutable tree's own indexes. A slot is never reused while its node exists. Detached nodes (removed, not re-inserted) stay valid because a script may re-insert them; they cost memory until the caller calls `Release(detachedRoot)`, which frees the subtree's slots, bumps their generations, and makes old handles report `IsStale` / throw `StaleNode`. Nothing is freed implicitly. `Release` also drops at once everything the document keeps for those nodes: event listeners and handlers, activation behaviors, adopted sheets and sheets set on style and link elements (in the current state and in every kept version, so style options for an old snapshot no longer name them), form state and internal per-node tables. A host need not drop any of it first, and may. While an event is being dispatched on the document, listeners and activation behaviors of released nodes are dropped when the outermost dispatch ends, so every listener on the path it built is still called. `Key` packs slot and generation.
- **The starting document.** `MutableDocument.Create(doc)` gives node `i` of `doc` the slot `i`; snapshot version 0 **is `doc` itself** (same object, source and lossless output intact). A consumer that already holds `Node` handles into `doc` can convert them with `snapshot.ToMutable(node)`.
- **Later snapshots.** A snapshot is a new `Document` whose indexes are the **document-order (pre-order) rank** of the attached nodes at that version, so that "document order = index order" still holds for every consumer that sorts by `Node.Index` (restyle lists, dependency lists, navigation lists). Indexes therefore change between snapshots, as they do after `Apply`; `MutableNode` does not.

```csharp
/// <summary>One immutable version of a MutableDocument: a Document plus the map between its nodes and stable identities. Free-threaded.</summary>
public sealed class WorkingSnapshot
{
    public MutableDocument Source { get; }
    public long Version { get; }
    public Document Document { get; }
    /// <summary>The view of a node at this version; the null node when it was not attached at this version.</summary>
    public Node ToNode(MutableNode node);
    /// <summary>True when the node is attached at this version (then <see cref="ToNode"/> returns a non-null node).</summary>
    public bool Contains(MutableNode node);
    /// <summary>The identity behind a snapshot node; throws if the node is from another document.</summary>
    public MutableNode ToMutable(Node node);
    /// <summary>Old index → new index for the nodes both snapshots hold (-1 when absent), the shape StyleChange.OldToNew wants.</summary>
    public int[] MapTo(WorkingSnapshot newer);
    /// <summary>The same, written into a caller buffer of length <c>Document.NodeCount</c>; allocates nothing.</summary>
    public void MapTo(WorkingSnapshot newer, Span<int> oldToNew);
}
```

**Guarantee:** `ToNode`, `ToMutable` and `Contains` are O(1) and allocate nothing. `ToMutable` is an array read; `ToNode` is a slot→index array read (kept per snapshot, 4 bytes per slot plus 4 per node for the reverse). Both include the generation so a reused slot is never mistaken for the old node.

### Can a commit produce an immutable snapshot, and at what cost?

Yes, lazily. `Commit()` itself is O(k) bookkeeping for k edits and builds nothing. `commit.Snapshot` (or `doc.Snapshot()`) walks the attached tree once with an explicit stack and writes the arena columns directly:

- Node and attribute columns are written fresh in pre-order (one pass, O(n + attributes)); parent/child/sibling indexes come from the slot→index map. *Estimate:* a few ns per node per column, about 70 bytes written per node and 30 per attribute; low single-digit milliseconds at 35k nodes. This is the cost the existing design avoids on the read path and pays here once per snapshot, not once per edit.
- Text and attribute values are **not copied**. The working document keeps one append-only character pool; snapshots point into it (the arena already stores values that are not verbatim source slices as offsets into a side store). A snapshot shares the pool array up to its length; growth allocates a new array and old snapshots keep theirs. Dead characters (replaced values) are compacted into a fresh pool when they exceed half of the live total; old snapshots keep the old pool.
- A commit that changed only character data, attributes and custom element state, or put a text node in another text node's place (no other node inserted, removed or moved) makes its snapshot from the last one built, when at most eight commits came since: the new arena shares the earlier columns and copies those that hold what changed, and the node numbering, slot map, keys and sibling tables are the earlier snapshot's (the id table too, unless an id changed). Changed text and attribute values copy two or four arrays (about 0.1 ms at 250,000 nodes). An attribute added or removed also lays the attribute columns and the two per-node columns that point into them out again, the rows of unchanged elements copied in runs. Custom element facts are read from the working tree again. Shadow trees and custom elements do not prevent it: what roots hold beside the columns (reference targets, adopted sheet specifiers) is read again, and slot assignments are computed from the columns by the new snapshot. Not patched: a document with manual slot assignment, a commit that attaches a shadow root or changes adopted sheets, attributes of a namespace other than XLink, XML and XMLNS when rows move, and a commit that touched template contents, which are in the snapshot but in no change set. A commit that inserts and removes up to 64 subtrees under elements (rows added to or removed from lists), together with any changes of attributes and text, splices instead: the earlier columns are copied around the places that changed with the indices after each shifted, the rows of the new nodes and changed elements are written from the working tree and the columns that hold the same value for every node are shared. A move, a pool compaction since the earlier snapshot, or any other kind of change builds the snapshot whole. The last snapshot built is kept as the starting point until the next one is built or a ninth commit passes; over several commits the change set is that of `ChangesSince`.
- Memory per retained snapshot ≈ the columns above (about 70 B/node + 30 B/attribute, *estimate*); the pool is shared. Snapshots are garbage-collected when unreferenced. The working document itself holds about the same column width per live slot (including detached ones) plus the pool.
- If nothing needs a snapshot (a consumer that only reads `DocumentChanges` and the live nodes) none is built, and commits cost O(k).

## 4. The change set

A commit's `DocumentChanges` describes the **net effect of the transaction**: it compares the tree at the start of the transaction with the tree at commit. It is not a log of calls. All data in it is immutable and free-threaded; node references are `MutableNode` identities plus values captured at commit (names, strings), so a consumer on another thread needs no access to the live tree.

```csharp
public sealed class DocumentCommit
{
    public MutableDocument Source { get; }
    public long Version { get; }                    // version after this commit
    public bool IsEmpty { get; }                    // nothing changed; Version equals the previous one
    public DocumentChanges Changes { get; }
    public WorkingSnapshot Snapshot { get; }         // built on first use and cached; GetSnapshot takes a token
    public WorkingSnapshot GetSnapshot(CancellationToken cancellationToken);
    public WorkingSnapshot? PreviousSnapshot { get; } // null until the previous version has been materialized
    /// <summary>The same information in the editor's ChangeSet shape (Added, Removed, Changed, MapToNew; Ranges is empty).</summary>
    public ChangeSet ToChangeSet(WorkingSnapshot previous, CancellationToken cancellationToken = default);
}

public sealed class DocumentChanges
{
    public long FromVersion { get; }
    public long ToVersion { get; }
    public bool IsEmpty { get; }
    public StyleImpact Impact { get; }
    /// <summary>Roots of subtrees that are attached now and were not attached before. Descendants are not listed.</summary>
    public IReadOnlyList<InsertedNode> Inserted { get; }
    /// <summary>Roots of subtrees that were attached before and are not now. Their nodes stay valid (detached) until released.</summary>
    public IReadOnlyList<RemovedNode> Removed { get; }
    /// <summary>Nodes attached before and now whose place changed.</summary>
    public IReadOnlyList<MovedNode> Moved { get; }
    /// <summary>Elements (attached before and now, not inserted) whose attribute set changed.</summary>
    public IReadOnlyList<AttributeChange> Attributes { get; }
    /// <summary>Elements whose class token set changed (derived from the class attribute change).</summary>
    public IReadOnlyList<ClassChange> Classes { get; }
    /// <summary>Elements whose inline style changed through <c>SetStyleProperty</c>/<c>RemoveStyleProperty</c>, one entry per property; a <c>style</c> attribute written as a whole is in <c>Attributes</c> only.</summary>
    public IReadOnlyList<InlineStyleChange> InlineStyles { get; }
    /// <summary>Text, comment and PI nodes (attached before and now, not inserted) whose data changed.</summary>
    public IReadOnlyList<TextChange> Text { get; }
    /// <summary>Parents whose list of children changed (insert, remove or move into, out of, or within them).</summary>
    public IReadOnlyList<MutableNode> ChildListChanged { get; }
    /// <summary>True when the list-valued members were not computed per node because the journal did not reach back (ChangesSince only); every surviving element must be treated as changed.</summary>
    public bool IsApproximate { get; }
}

public readonly record struct InsertedNode(MutableNode Node, MutableNode Parent, MutableNode PreviousSibling, MutableNode NextSibling);
public readonly record struct RemovedNode(MutableNode Node, MutableNode OldParent, MutableNode OldPreviousSibling, MutableNode OldNextSibling);
public readonly record struct MovedNode(MutableNode Node, MutableNode OldParent, MutableNode OldPreviousSibling, MutableNode OldNextSibling,
                                        MutableNode NewParent, MutableNode NewPreviousSibling, MutableNode NewNextSibling);
public readonly record struct AttributeDelta(AttributeNamespace Namespace, string LocalName, string? Old, string? New); // null = absent
public readonly record struct AttributeChange(MutableNode Element, IReadOnlyList<AttributeDelta> Deltas);
public readonly record struct ClassChange(MutableNode Element, IReadOnlyList<string> Added, IReadOnlyList<string> Removed);
/// <summary>One inline-style property of one element: the declared value before and after (null = not declared), lower-cased property name, with its priority.</summary>
public readonly record struct InlineStyleChange(MutableNode Element, string Property, string? Old, string? New);
public readonly record struct TextChange(MutableNode Node, string Old, string New);

[Flags] public enum StyleImpact
{
    None = 0,
    Attributes = 1,   // an element attribute changed
    Structure = 2,    // a subtree was inserted, removed or moved
    Text = 4,         // character data changed
    StyleSheets = 8,  // a style or base element, the doctype or a style sheet link was inserted, removed, moved or edited, or sheets were adopted (see below)
}
```

### Field semantics

- **Sibling anchors, not indexes.** `PreviousSibling`/`NextSibling` in `Inserted`/`Moved` are the node's neighbours **at commit** (the final tree); in `Removed`/`Moved` the `Old*` ones are its neighbours **at the start of the transaction**. They are `MutableNode` identities and may themselves be inserted, removed or moved in the same commit; the null node means "none". This is the information a DOM mutation record carries and it costs O(1) to produce; an integer index would need an O(children) walk per node on a long list. A consumer that wants an index reads it from the snapshot.
- **Order.** Every list is in the order the nodes were **first changed** in the transaction (deterministic for a given call sequence), not document order. This keeps commit O(k). Document order is available after the fact: sort by `snapshot.ToNode(n).Index`. `Deltas` within an element are in the order each attribute was first changed. `Added`/`Removed` class tokens are in order of first appearance in the new/old attribute value.
- **Net effect and coalescing** (the rules; every pair below is a test case):
  - *Created and inserted, then changed:* one `Inserted` entry for the subtree root; later attribute, text and class edits to nodes inside it are not listed (a consumer reads the node's current state).
  - *Inserted then removed (or created, inserted, removed):* nothing. The node was never in a committed tree.
  - *Changed then removed:* one `Removed` entry; the attribute/text/class changes are dropped (the node's old state is not reconstructed; `Old` values are not kept for removed nodes).
  - *Removed then inserted back at the same place:* nothing structural (and it is not in `Moved`). If its attributes changed in between, they are listed.
  - *Inserted then moved (inside the same transaction):* one `Inserted` entry with the final place.
  - *Moved twice:* one `Moved` entry, old place from the start, new place from the end. Moving back to the starting place cancels.
  - *Removed from A and inserted into B:* `Moved` (old parent A, new parent B), because the node is attached at both ends. Removed in one commit and inserted in a later commit is `Removed` then `Inserted`, not `Moved`: a commit sees the detached state.
  - *Reorder within one parent:* a survivor whose relative order among the parent's surviving children is unchanged is not moved; the minimal set that is (longest increasing subsequence over old order, earliest on ties) is listed as `Moved`. Appending or removing in a long list therefore never reports its untouched neighbours.
  - *Attribute set then restored:* no entry. *Several sets:* one delta with the first old and the last new value. `class` changes appear both in `Attributes` (strings) and `Classes` (tokens); in the same way a change made with `SetStyleProperty`/`RemoveStyleProperty` appears in `Attributes` (the whole `style` string) and in `InlineStyles` (the property). *Inline styles:* one entry per (element, property) with the first old and last new value; setting a property back to its original value cancels; a whole-attribute write to `style` after property edits discards that element's `InlineStyles` entries (the restyle then treats `style` as any-property); `ClearedContexts` is not here, see section 6.
  - *Text node data changed twice:* one `TextChange` with the first old and last new data. A text node replaced by another is `Removed` + `Inserted`.
  - *Subtree roots only:* descendants of an inserted or removed root are not listed; a node moved with its subtree is one `MovedNode`. A node inside a moved subtree that is also moved *relative to its parent* is listed separately.
- **`ChildListChanged`** lists each parent once; it exists because `:empty`, `:first-child`, `:nth-*`, sibling combinators and the accessibility tree's required-owned-elements checks depend on child lists, and so the restyle can seed those parents.
- **`Impact`** says which of the consumers' work lists is non-empty; `StyleSheets` is what turns on `StyleChange.SheetsChanged`.
- **`ChangesSince(earlier)`** merges the retained per-commit changes with the same net-effect rules (first old, last new). Slots released in between are never named. The history is bounded by number (`JournalCommits`) and by size (`JournalBytes`, about the memory of the kept records and the values they hold): the oldest commits go first, and the latest commit is kept whatever it weighs. If `earlier` is older than what is kept, the result has `IsApproximate = true` and empty per-node lists: restyle then treats every surviving element as changed (correct, slower), and the id map for `OldToNew` is still exact because every snapshot records (slot, generation) per index.
- **Observers** receive the `DocumentCommit` after the version has been bumped.

## 5. The commit model

**State.** One *pending transaction* is always open. Each edit validates, applies to the live tree, and appends O(1) baseline information for the nodes it touches (parent and neighbours at first touch, original attribute values, original text; only for nodes attached at the start of the transaction). Cost is proportional to touched nodes; untouched nodes cost nothing.

**Reads.** `MutableNode` reads see pending edits. `Snapshot`/`ToNode` see the last commit. `HasPendingChanges` tells you which you are looking at. Nothing is visible to other threads until committed (and only through immutable commit objects).

**What fails a commit.** Nothing about the edits: each one is checked when made, and an edit that throws `DomException` (hierarchy, wrong document, stale handle, invalid name, any limit) has changed nothing, so the transaction holds only valid edits. There is no rollback (section 12). `Commit()` itself throws only `DomException(LimitExceeded)` when observers nest past `MaxObserverNesting` (the commit is still complete). Building a snapshot can throw `OperationCanceledException`; the commit stands and the next access retries the snapshot. Node limits are enforced at edit time, so the snapshot build cannot exceed them.

**Thread safety.** `MutableDocument` and `MutableNode` reads/writes: one thread at a time (external synchronization, or one owner thread). `MutableNode` equality, `Key`, and `IsNull` need no synchronization. `DocumentCommit`, `DocumentChanges`, `WorkingSnapshot`, `Document` are immutable and may be read from any thread while the writer keeps editing; building a snapshot lazily is itself synchronized (first use takes an internal lock; the writer must not mutate while a lazy build runs on another thread. To avoid that, call `commit.Snapshot` from the writer thread before handing the commit over, or use `doc.Snapshot()` there).

**Cancellation.** Edits are O(1) and take no token. `Snapshot(ct)`, `Restyle`, the live-styles rebase and the tree `Update` take tokens; cancelling them leaves the commit, the document and every previous result intact.

### Early commit

`doc.Commit()` is the hook a layout query calls. Semantics:

- **Nothing pending (guarantee):** O(1), **allocates nothing** (it returns one cached empty commit per version), returns the **same `Snapshot` reference** as the last commit, has empty `Changes` and the current `Version`, and runs no observer. Safe to call as often as wanted.
- **Pending edits:** commits them exactly as at a checkpoint. A caller that only needs layout up to date still has to restyle: `commit.Snapshot` + `styles.Restyle(commit)` (section 6) or the incremental pieces from the last styled version via `ChangesSince`.
- **Re-entrant call from an observer:** allowed. Edits an observer makes belong to the *next* transaction. If it calls `Commit()`, those edits commit immediately, the new commit is returned to it, and its observer notifications are **queued** and delivered after the current delivery finishes, in commit order, so observers never see commits out of order and the stack never grows with commit count. An empty re-entrant `Commit()` returns the empty commit (nothing queued). Observers that keep committing are cut off after `MaxObserverNesting` commits in one delivery (`DomException.LimitExceeded`, thrown to the observer).
- **Observer exceptions** stop that delivery, leave the document and the commit consistent, and propagate to whoever called `Commit()` that started the delivery; later observers for that commit do not run.
- **Writer-only:** `Commit()` from another thread is a usage error with undefined result unless synchronized by the caller.

## 6. How it composes with what exists

| Existing | Use |
|---|---|
| `Document`, `Node`, selectors | Snapshots are ordinary `Document`s. `QuerySelectorAll` etc. run on the snapshot. Live reads use `MutableNode`; selector matching and element queries on the live tree are in `live-queries.md`. |
| `Apply`, `EditResult`, `ChangeSet` | Unchanged and independent. `commit.ToChangeSet(previous)` builds a `ChangeSet` (Added, Removed, Changed with `NodeChanges.Attributes/Data/Children/Parent`, `MapToNew`, empty `Ranges`) from a commit, for consumers written against that type. Calling `Apply` on a post-mutation snapshot is not supported (it has no source); an edit made by the saved-edit format goes to the original document or to a re-created one. |
| `DocumentStyles.Restyle(Document, StyleChange)` | **Reused, with a seeded path.** New extensions `styles.Restyle(DocumentCommit commit)` and `Restyle(DocumentChanges, WorkingSnapshot from, WorkingSnapshot to)` build a `StyleChange` with `OldToNew = from.MapTo(to)`, `Elements` from `Attributes` (with attribute names; for an `InlineStyles` entry the restyle may narrow to that property), `Classes`, `ChildListChanged` and `Text` parents, and `SheetsChanged = Impact.HasFlag(StyleSheets)`. **When `IsApproximate` is false the restyle is seeded from the change set and skips the full tree comparison:** an inserted root means its whole subtree; a removed or moved entry means its old and new parents and its old and new following siblings (all following siblings when a rule uses `~` or `:nth-*`, so sibling combinators and structural pseudo-classes are re-matched); `ChildListChanged` parents cover `:empty`, `:first-/last-/only-child` and `:has()` ancestors. When `IsApproximate` is true the existing tree comparison is the fallback. **Requirement (a test): the result equals a fresh `DocumentStyles.Create` on the new snapshot, for the same context and options.** A new internal seed input to the existing restyle carries this; `StyleChange` and `Restyle(Document, StyleChange)` do not change. Returns the existing `RestyleResult` (`RestyledElements` are indexes in the new snapshot; map back with `ToMutable`), which gains one additive property, `InteractionContexts ClearedContexts` (below). |
| `LiveDocumentStyles` | Fixed to one `Document`, so a commit needs a new instance. **`LiveDocumentStyles.Rebase` is part of this build.** `public static RebaseResult Rebase(LiveDocumentStyles previous, RestyleResult restyle, WorkingSnapshot from, WorkingSnapshot to, CancellationToken ct = default)`. **Contract: the new live styles equal `LiveDocumentStyles.Create(restyle.Styles)` plus the previous interaction state re-applied through the node map; form-state overrides of removed nodes are dropped.** It carries unchanged style objects over by the index map instead of re-running the cascade, so its cost is O(n) array carry-over plus the restyled elements. `RebaseResult` holds `LiveDocumentStyles Styles` and `[Flags] InteractionContexts ClearedContexts`. `[Flags] enum InteractionContexts { None = 0, Focus = 1, Hover = 2, Active = 4, Target = 8 }` lists which of the four contexts pointed at a node that was removed and so was cleared. **Where it is reported:** by `Rebase`, and by `RestyleResult.ClearedContexts` for `Restyle(commit)`, because the contexts live in the styles (`StyleContext`), not in the document; `DocumentChanges` is document-only and cannot hold it. The library only clears; blur/focus events, focus fix-up and choosing a new focus are the engine's. **Form state stays out of the layer:** the engine owns it keyed by `MutableNode` and re-applies it with `ApplyFormState`/`ApplyState` on the new instance after `Rebase`, using `to.ToNode(mutableNode)`. |
| `AccessibilityTree` | New overloads `Update(DocumentCommit commit, RestyleResult restyle, CancellationToken)` and `Update(DocumentChanges, WorkingSnapshot from, WorkingSnapshot to, RestyleResult, …)`. The second works over a **multi-commit `ChangesSince`** (exact within the journal; `IsApproximate` makes it a full build or a conservative recompute, reported in `UpdateInfo`) as well as over one commit, with `from` the snapshot the tree was built for. They call the existing `UpdateCore` with a `ChangeSet` built from the changes and the restyle's `RestyledElements` and `PseudoElementsMayDiffer` as seeds, so they inherit its rules: names and descriptions are carried over for elements whose inputs (ID references, labels, contents, hidden, role, parent, style) did not change; roles, hidden status, `aria-owns`, states, relations and diagnostics are linear passes recomputed; a full restyle, a reached limit, CSS counters in a name or rendered facts cause a full build, reported in `UpdateInfo`. **The tree update is never automatic:** `Commit`, `Snapshot`, `Restyle` and `Rebase` do no accessibility work, so a consumer that never calls `Update` pays nothing per commit. **Accepted cost:** linear passes plus incremental names (a fraction of a `Build`; the 1.6.0 build is 280 µs on an 8 KB page), not O(k). `AxNode.Node` points into the snapshot; map to identity with `ToMutable`. |
| `RenderedFacts` | Describe one snapshot; a commit makes them stale, as `Apply` does. Unchanged rules from `Update` apply. |
| `PageOutline`, checker | Run on the snapshot. `Checker.Recheck` takes an `EditResult`-based change set today; a `ChangeSet` from `ToChangeSet` may be passed where it takes one, otherwise run a fresh check. |

## 7. Limits and hostile callers

Every limit is checked **before** the allocation or work it guards, and throws `DomException(LimitExceeded)` with nothing changed.

- **Nodes:** `MaxNodes` counts live slots including detached ones, so creating millions of nodes and never attaching them fails at the limit. `Release` returns slots.
- **Attributes:** per element and total, as `ParseLimits` has them.
- **Values:** one attribute value or text node ≤ `MaxValueLength`; all live values ≤ `MaxValueStoreChars`. The pool also holds dead characters; when dead exceeds live it is compacted (O(live), amortized O(1) per character written), so a loop that rewrites one attribute forever uses bounded memory. Per-call cost of class edits and attribute rewrites is linear in the current value length (a 1 MiB class string edited a million times is a million megabyte-scans; the default per-value cap bounds one call, not a loop; callers rate-limit scripts).
- **Depth:** insertion validates that the tree depth stays ≤ `MaxDepth` (walk up from the parent, at most `MaxDepth` steps; a per-node height upper bound for the inserted subtree, refreshed at each commit's walk). No operation recurses on tree depth: insertion, removal, clone, import, serialization and snapshot building use explicit stacks.
- **Cycles:** the "inserted node is a host-including inclusive ancestor of the parent" check (DOM 4.2.3 step 2) is an ancestor walk, O(depth) ≤ `MaxDepth`. It steps from a shadow root to its host and from a template's contents to the template element, so a template, or anything that contains it, cannot be inserted into its own contents, however many template boundaries lie between (`HierarchyRequestError`).
- **Quadratic hazards:** `AppendChild`/`RemoveChild` are O(1) on linked children, never O(siblings). No operation computes a child index. `ChildListChanged`, net-effect bookkeeping and observers are O(touched). A same-parent reorder is O(c log c) in that parent's touched survivor count. `SetInnerHtml` is O(markup + old subtree). Observer nesting is bounded by `MaxObserverNesting`. The journal keeps at most `JournalCommits` commits and about `JournalBytes` of records (the latest commit always), each O(its own k).
- **Fragment markup** is subject to `FragmentLimits` (default `ParseLimits.Default`).

## 8. Serialization and lossless behaviour

- **The working layer is not lossless and does not claim to be.** Version 0 is the parsed `Document`, with its source and `ToLosslessBytes()` unchanged. After the first non-empty commit, snapshots have no source bytes: `Node.Source` ranges are empty and `NodeSource.IsDisplaced` is true for every node, `Document.Source` is empty, `WriteLossless`/`ToLosslessBytes` give the plain serialization (the same fallback documents with no source use).
- **`MutableDocument.SerializeNode/SerializeChildren`** and `Document.SerializeNode` on a snapshot use the HTML fragment serialization algorithm (13.3): double-quoted attributes, `&`, `<`, `>` and NBSP escaped, void elements without end tags, raw-text elements verbatim. Output is deterministic and equal for the live tree and its latest snapshot; parsing it again can give a different tree for trees markup cannot express (section 1), exactly as in the DOM.
- **Preserving untouched markup** after mutations (so a runtime could write back a patched page) is a different feature: it needs to track source ranges through mutation. It is not in v1; for a lossless patch of a parsed page use `Apply` on the original document.

## 9. Costs at a glance (*estimates*) and the phase-2 benchmark

| Step | Cost for k edits on n nodes |
|---|---|
| One edit | O(1) (+ O(name) for attributes, + O(MaxDepth) worst case for insert checks); allocation: baseline entry (~48 B) per first touch, plus the node's slot columns (~70 B) and pool chars for created nodes |
| `Commit()` | O(k) time and allocation (change records); no tree walk |
| Snapshot | O(n + attributes) time, ~70 B/node + ~30 B/attribute allocated; text and values shared |
| `ChangesSince` over c commits | O(total touched) |
| `styles.Restyle(commit)` | seeded: affected-rule matching and cascades for the seeded elements; no tree comparison unless `IsApproximate` (which costs O(n), about 2 ms on 6.6k elements in the 1.6.0 notes) |
| `LiveDocumentStyles.Create` (the contract's reference) | ≈ `ComputeAll`, O(n) cascades |
| `LiveDocumentStyles.Rebase` | O(n) array carry-over + restyled elements' styles; no cascade for unchanged elements |
| `AccessibilityTree.Update` | linear passes O(n) + names for the dirty set; fraction of a `Build` |
| Empty `Commit()` | O(1), no allocation |
| Memory | live document ≈ column width per slot + pool; each retained snapshot ≈ columns |

**Benchmark.** Measure snapshot + seeded restyle + `Rebase` end to end (the engine's flush: `ChangesSince`, then those three) on a 1,000-row list (about 3k nodes) and on 10k nodes, for k = 1, 10 and 100 typical edits of each kind: append, remove, move, attribute toggle, class toggle, text change, single style property. **Target: at most about 0.5 ms for a typical single change on 3k nodes.** It is a target to report against, not a gate. Report the AX `Update` cost separately, and `Commit()` alone (O(k)) and the empty commit. If the O(n) terms dominate, the first optimizations are, in order: patch-copy of columns for non-structural commits, then chunked columns (only if the numbers say so).

## 10. Tests

- **Transaction/change-set correctness:** random call sequences on random documents, comparing `Changes` against a diff of two snapshots (net inserted/removed/moved/attributes/classes/text recomputed from the trees by brute force), including every coalescing rule above, and `ChangesSince` equal to the diff of the two snapshots.
- **Handle stability:** random sequences with commits between; every surviving `MutableNode` maps to the node with the same kind/name/attributes/text in the new snapshot; stale handles throw; released slots are never confused with their old occupants.
- **Snapshot equals re-parse where markup can express the tree:** serialize, parse, compare tree shapes with the existing tree comparer.
- **Styles/AX after edits:** `Restyle` equals `DocumentStyles.Create` on the new snapshot; `Update` equals `Build`; the same for `Rebase` vs `Create`.
- **Limits:** crafted input for node count, depth (including moving a deep subtree under a deep node), attribute rewrites, observer nesting.
- **Seeded restyle and `Rebase`:** `Restyle(commit)` with `IsApproximate` false equals `DocumentStyles.Create` on the new snapshot, over random edit sequences on documents with sibling combinators, `:nth-*`, `:empty`, `:has()`, inline styles and `<style>` edits; `Rebase` equals `Create` plus re-applied state; `ClearedContexts` is right for each of the four contexts.
- **Maps:** the span `MapTo` equals the array `MapTo`; `ToNode`, `ToMutable`, `Contains` allocate nothing (allocation-counting test); the empty `Commit()` allocates nothing and returns the same snapshot reference.
- **Inline style:** `InlineStyles` coalescing (set twice, set and restore, whole-attribute write after property edits) against a brute-force diff.
- A SharpFuzz target for the call-sequence reader (untrusted: the sequences come from script).

## 12. Decisions

These were open in the first draft and are settled.

- **Snapshots on demand**, typically one per flush: the engine commits as often as it must, then takes `ChangesSince(lastStyledSnapshot)` and one snapshot.
- **Change lists are in first-touch order**; document order comes from the snapshot index.
- **Adjacent text nodes are kept** as the DOM has them; a commit never merges them (`Normalize` does when called).
- **Focus fix-up and events belong to the engine.** The library clears a removed focus, hover, active or target node and reports which (`ClearedContexts`).
- **Detached nodes are freed only by `Release`**; no weak handles or finalizers.
- **No rollback.** Edits are validated when made, and the only commit-time failure is observer nesting.
- **Net effect only**; there is no raw mutation log.
- **Form state is not in the layer.** The engine keeps it keyed by `MutableNode` and re-applies it after `Rebase`.
- **No shadow trees, slots or custom elements** (`template` content only).
- **Single writer**, with immutable commit and snapshot objects readable from any thread.
- **Accessibility cost** is linear passes plus incremental names, and the update is explicit, never automatic.
- **Limits:** the defaults in section 2 (4M nodes, depth 4096, 256 journal commits) stand.
- **`Import(Node)`** copies a subtree of a snapshot in; **`CloneNode`** copies within one document. Nodes of another `MutableDocument` are adopted or imported with `AdoptNode`, `ImportNode` and by insertion (`dom-node-model.md` section 6).

## 13. Open items

None. A source-less snapshot serializes through the plain serialization as `WriteLossless` does for documents with no source (section 8); the depth bookkeeping is described in section 14.

## 14. As built: differences and measurements

**Differences from the text above (these win).**

- `ChangesSince` and `Snapshot()` throw `InvalidOperationException` while edits are pending (commit first). A `DocumentCommit` can build its snapshot only while it is the latest version or after it has been built (`IsSnapshotAvailable`). `PreviousSnapshot` is null when the version before was never materialized; then pass both snapshots to `Restyle(changes, from, to)` and to the tree `Update`.
- A commit with any pending edit raises the version even when its net change set is empty (edits inside `template` content are not in change sets but are part of snapshots). `DocumentCommit.IsEmpty` means "no pending edits"; `DocumentChanges.IsEmpty` means "nothing listed".
- Lists are in first-touch order; within an element, attribute deltas follow the element's current attribute order, then removed attributes.
- `InlineStyles` is derived from the difference of the `style` attribute before and after, so a whole-attribute write is covered and lists the properties whose declared value changed (the "discard on whole write" rule is gone). A value carries ` !important` when important. Inline-style edits on inserted, removed or character-data nodes are not listed.
- Baselines also record the neighbours of a touched node, so `Old*` siblings are exact. A same-parent reorder uses a weighted longest increasing subsequence (untouched nodes are forced into it). The parent's child order is copied the first time a pre-existing child of it is removed or moved in a transaction, so a commit is O(k + children of parents that lost or moved a pre-existing child), not strictly O(k); appends and attribute, class, text and style edits are O(k).
- Slots are reused only after the next `Commit()`. Released and removed nodes appear in change records under the key they had when first touched. `Release` does not mark the transaction pending. Released nodes count against `MaxNodes` until the next commit.
- `WorkingSnapshot.Contains` is true for template content nodes; they are in snapshots but not in change sets.
- `StyleImpact.StyleSheets` covers `style` and `base` elements, the doctype, adopted sheets and style sheet links. A style sheet link is an HTML `link` whose `rel` has the token `stylesheet` and not `alternate` (ASCII case-insensitive), before the change or after it; this is the test the rule gather applies. Inserting, removing, moving or editing any other link (`preload`, `modulepreload`, `icon`, no `rel`, ...) is an ordinary tree or attribute change. A link's `href`, `media`, `type` and `disabled` do not enter the test: any change to a style sheet link counts.
- `MutableDocumentOptions.MaxNames` caps distinct names. `ReplaceChildren` on a document throws `HierarchyRequest`. The depth check uses a per-node height upper bound and falls back to an exact walk (bounded) before refusing, so a refusal can be conservative for a subtree whose bound is stale.
- Snapshot nodes have no source; the quote style of attributes is double. A template's content follows the template in snapshot order.
- `InteractionContexts` is in `RecursiveAI.OneHtml.Mutation`; `RebaseResult` is in `RecursiveAI.OneHtml.Css`. `RestyleResult.ClearedContexts` is set by every restyle (also `WithContext`).
- `AccessibilityTree.Update(DocumentCommit, RestyleResult)` returns the same tree for an empty commit, and throws `ArgumentException` when the commit does not lead from the tree's document. The `Update(DocumentChanges, from, to, restyle)` overload accepts any pair of snapshots with their merged changes; approximate changes make every surviving element count as changed.
- What a flush allocates. A snapshot's columns are numbered in document order, so a change that adds or removes nodes writes them anew (about 50 bytes a node and 13 an attribute, and 12 a node for the identity of each); columns that are the same in every snapshot (source places) are shared, and a change of values copies only the columns it writes. Tables that styles keep by node (computed styles, depths, matched rules, parsed style attributes, form state) are held in pieces of 256 nodes: a piece is made when it is first written, `Rebase` takes over the pieces of the styles before that hold the same values, and a shared piece is copied before either writes to it. Old snapshots and styles are never written to. Content inserted before other nodes shifts their indices, so the pieces after it are made anew.
- `DocumentStyles.RestyleCore` now checks the parent of a node that keeps its index but moves (found while building the seeded restyle).

**Measured costs** (indicative; AMD Ryzen 9 7950X3D, 32 logical cores, load under 1 during the runs, .NET SDK 10.0.403, in-process BenchmarkDotNet, one invocation per iteration with a fresh document, 15 iterations, Release). Page: a `ul` of rows, each `li.item > a > text`, with a stylesheet of nth-child, last-child, adjacent-sibling, descendant, `:hover`, `:focus-visible`, `:empty` and `:has()` rules. 1,000 rows are about 3,000 nodes. Times are means for k = 1 / k = 100 edits of a kind spread over the list.

| Step, 1,000 rows | append | remove | move | attribute | class | text | style property |
|---|---|---|---|---|---|---|---|
| `Commit()` | 3.5 / 23 µs | 53 / 74 µs | 50 / 78 µs | 3.0 / 18 µs | 5.1 / 36 µs | 3.5 / 18 µs | 5.9 / 65 µs |
| Snapshot | 82 / 91 µs | 81 / 81 µs | 82 / 84 µs | 81 / 82 µs | 83 / 80 µs | 83 / 91 µs | 83 / 82 µs |
| Flush: commit + snapshot + seeded restyle + `Rebase` | 1.58 / 1.87 ms | 1.66 / 1.50 ms | 1.65 / 1.70 ms | 0.51 / 0.59 ms | 0.44 / 0.66 ms | 0.14 / 0.21 ms | 0.52 / 0.71 ms |
| `AccessibilityTree.Update` | 3.2 / 2.8 ms | 2.6 / 2.3 ms | 2.7 / 2.6 ms | 1.8 / 1.8 ms | 1.8 / 1.9 ms | 1.7 / 1.8 ms | 1.8 / 1.9 ms |

With 3,333 rows (about 10,000 nodes) the flush is 5.2–5.5 ms for append, remove and move, 1.6–1.8 ms for attribute, class and style, and 0.44–0.50 ms for text. The tree `Update` is 5.9–9.5 ms there, against a full `Build` of 7.4–9.9 ms. The empty `Commit()` takes 1.9 ns and allocates 0 B; `WorkingSnapshot.ToNode` takes 1.0 ns and allocates 0 B.

Reading the numbers: the cost of a flush does not grow with k up to 100, but it does grow with the list, because the snapshot is a full pre-order rebuild (about 27 ns per node) and the seeded restyle re-matches what the stylesheet's sibling and structural selectors reach (`.item + .item`, `:nth-child(odd)` and `:last-child` reach every following sibling of an inserted or removed row). For a single text, attribute, class or style change on 3,000 nodes a flush takes 0.14–0.52 ms. A structural change takes 1.6 ms on this deliberately sibling-heavy stylesheet. The tree `Update` is not faster than a `Build` at this size: 1.7–3.2 ms against 2.2–2.4 ms for a full `Build` of the same snapshot at 3,000 nodes (the update also converts the change set and carries names over, which costs about what the skipped name computations save, and its restyled-element list is long after structural edits). Treat it as correct and cheap on memory, not as a speed-up, until it is optimized. Optimizations the numbers point at, in order: patch-copying the previous snapshot's columns for commits with no structural edit (snapshot 82 µs → a few µs), narrowing the restyle of following siblings to the rules that read sibling position, and a tree update that avoids the full change-set conversion.

## 15. Form control state on the node

The `MutableDocument` keeps the state of form controls apart from the content attributes, as the HTML Standard does (4.10.5.4 checkedness and the dirty checkedness flag, 4.10.7 selectedness). Activation behaviour changes this state, not the markup, so toggling a checkbox is not an edit and appears in no change set.

- **Checkedness and its dirty flag.** `MutableNode.Checked` is `input.checked` for an `input` and `option.selected` for an `option`. While the dirty flag is false it follows the content attribute: adding `checked` checks the control and removing it unchecks it (writing the attribute again with the same value is not an addition and changes nothing). Setting `Checked`, and a click, set the flag; after that the attribute is ignored. `CheckednessIsDirty` reads the flag, `ResetFormState()` clears it (on a `form`: for every control it owns, including those that name it with the `form` attribute; on a `select`: for its options) and also clears the user-interacted flag below. Dispatching `reset` from a reset button calls it before `EventHostHooks.ResetForm`.
- **Form owner.** `MutableNode.FormOwner` (HTML 4.10.18.3) is the form a `button`, `fieldset`, `input`, `object`, `output`, `select` or `textarea` belongs to: the form its `form` attribute names by id in the control's own tree scope (a shadow host found there stands for the form its root's reference target resolves to, through nested hosts), else the nearest `form` ancestor; a `form` attribute counts only while the control is connected, and an unconnected control with one uses its nearest ancestor form. Null for the null result and for any other element. `Node.FormOwner` is the snapshot twin.
- **Groups.** Checking a radio button (by `Checked`, by a click, or by adding its `checked` attribute while clean) unchecks the other members of its group: same tree, same form owner, same non-empty name (4.10.5.1.16). Those members' dirty flags stay as they were. Selecting an option of a `select` without `multiple` deselects the others; with `multiple` it does not.
- **Click.** Legacy-pre-activation sets the new checkedness and the flag; a canceled click restores both (the value and the flag, and the previously checked radio of the group).
- **Disabled controls have no activation behaviour** (4.10.18.5). A disabled `button`, `input`, `select` or `textarea` (own `disabled` attribute, a disabled ancestor `fieldset` outside its first `legend`, or `SetDisabledOverride`) is not an activation target: it does not toggle, fire `input`/`change`, submit or reset, and a `label` does not forward a click to it. A click event that is dispatched at it still reaches listeners (dispatch is DOM's; only the behaviour is HTML's); `Click()` does nothing, as before. The disabled override also decides focusability by markup.
- **Lower level.** `SetCheckedOverride(node, value)` sets exactly one element's checkedness and sets the flag (`null` clears both); `SetFormState(node, kind, value)` / `GetFormState` read and write any `FormStateKind` literally. `ClearFormStateOverrides` drops all of it.
- **Values and the dirty value flag** (HTML 4.10.5.4, 4.10.11). `MutableNode.Value` is `input.value` and `textarea.value`; `ValueIsDirty` reads the flag. By the type's value mode: **value** (text, search, tel, url, email, password, date, month, week, time, datetime-local, number, range, color): reading gives the set value while the flag is up, else the `value` attribute, through the type's sanitization algorithm; setting sanitizes, stores and raises the flag, after which the attribute no longer drives it. **default** (hidden, submit, image, reset, button): the attribute or `""`; setting writes the attribute. **default/on** (checkbox, radio): the attribute or `on`; setting writes the attribute. **filename** (file): `""` (the library holds no files); setting a non-empty string throws `DomException` (InvalidStateError). A `textarea` gives its set value, else its text with CR and CRLF turned into LF; its setter normalizes the same way. `ResetFormState()` clears the flag (and the stored value) of every input and textarea it resets. Any other element reads `""`, and setting throws `ArgumentException`. Sanitization on set: text, search, tel, password drop line breaks; url and email drop them and strip surrounding ASCII white space (a `multiple` email splits at commas, strips each part and joins them with `,`); number keeps a valid floating-point number and gives `""` otherwise; date, month, week, time give `""` unless valid; datetime-local gives the normalized `YYYY-MM-DDThh:mm[:ss[.f]]` form or `""`; color gives the lowercase `#rrggbb` or `#000000`; range uses the attributes' minimum (default 0), maximum (default 100, never below the minimum), `step` (default 1, `any` for none) and gives the default (the middle) for a non-number, clamps, and moves to the nearest step (ties upward, never above the maximum).
- **Value in the form state.** A raised flag is a `FormStateKind.Value` state of the element (`GetFormState` reports true; its text is in `GetFormStateOverrides(snapshot).GetValue(node)` and in `TakeFormStateChanges` as `FormStateChange.InputValue`; `SetFormState(node, Value, null)` clears it, a non-null bool throws). The cascade (`:placeholder-shown`, `:in-range`, `:out-of-range`, `:valid`, `:invalid`, `:user-valid`, `:user-invalid`), live queries, the accessibility tree and the checker read it from there. `:default`, `:required` and `:optional` keep reading attributes.

### Handing the state to the cascade and the tree

- `GetFormStateOverrides(snapshot)` returns the state in terms of a snapshot's nodes. Put it in `StyleContext.FormState` and `:checked`, `:disabled`, `:indeterminate`, `:valid`, `:invalid`, `:user-valid`, `:user-invalid`, `:popover-open` and `:modal` read it; `AccessibilityTree.Build` with that context reads checkedness, selectedness, disabled state and values instead of the attributes, and `tree.WithFormState(overrides)` moves an existing tree to new state (`accessibility-tree.md`, "Updating after a form-state change").
- **Same instance until something changes.** For one snapshot, `GetFormStateOverrides` returns the same instance, without allocating, until the form state changes: a `SetFormState` call, a state the document changes itself (a radio group, a reset, a removal from the top layer, `ElementInternals` validity), a typed value, or the release of an element that has state. So a host may compare the instance by reference to learn that nothing changed. A change that does not concern that snapshot may still give a new instance. An instance never changes once returned. Each snapshot keeps the last instance made for it, so alternating between snapshots does not rebuild, and nothing outlives its snapshot on this account.
- `TakeFormStateChanges(snapshot, list)` appends one `FormStateChange` per state of every element whose state changed since the last call (its current value; `null` when unset). `LiveDocumentStyles.ApplyFormState(changes)` then restyles only what the state reaches (the narrow path in `cascade.md`). An element not yet in the snapshot stays pending. A detached one is set aside until it is inserted, so it adds nothing to the cost of later calls, and a call with nothing new to report allocates nothing. `Release` drops the state of what it frees. `AdoptNode` (and an insertion that adopts) moves a control's state to its node in the new document, which reports it once the node is inserted there.
- `DataLength` and `IsDataWhitespace`, on `MutableNode` and `Node`, read character data without making a string. Whitespace is ASCII whitespace (TAB, LF, FF, CR, SPACE; not U+00A0); empty data counts as whitespace, and a node that is not character data has length 0 and is not whitespace.
- A flush with no change: `ChangesSince` of the current snapshot, `Restyle(changes, from, from)` and `LiveDocumentStyles.Rebase` of its result allocate nothing and give back what there was.
- **Order of the changes.** Elements come in the order of their last change, whether a call or the document itself made it (a radio button giving way, a reset). The top layer states, `PopoverOpen`, `Modal` and `Fullscreen`, decide by their order which element is on top, so those set since the last call come after all other changes, each as `true`, in the order they were set. Setting a state that is already set is not a change and moves nothing. A state cleared and set again since the last call (a popover closed, then shown over another) appears twice: as `null` among its element's other states, then as `true` in its new place. A host that keeps a list, removes on `null` or `false` and appends on `true` what the list lacks therefore ends with the elements in the order they were last set. While an element that is in the document is missing from the snapshot (inserted after it was made), the states set after its own are reported at once and again when it is reported, as `null` then `true`, so that they end up above it.
- A live query on the mutable tree (`Matches`, `QuerySelector`) sees the same state without a snapshot.

### State the host feeds

The library performs no constraint validation and has no top layer; the host reports the results with `SetFormState`:

| `FormStateKind` | Meaning | Selectors |
|---|---|---|
| `Valid` | `true` valid, `false` invalid, unset: the library's attribute-based approximation (required, pattern, type, ranges) | `:valid`, `:invalid` (a `form` or `fieldset` with no value of its own is invalid when a control it contains is) |
| `UserInteracted` | the user edited the control or tried to submit its form (Selectors 4 section 6.3) | `:user-valid`, `:user-invalid`: candidate controls only, never without the flag |
| `PopoverOpen` | the popover showing state | `:popover-open` |
| `Modal` | in the top layer as a modal (`showModal()`) | `:modal` |
| `Fullscreen` | the fullscreen flag (Fullscreen Standard) | `:fullscreen`, `:-webkit-full-screen`, `:modal` |
| `Playing`, `Paused`, `Seeking`, `Buffering`, `Stalled`, `Muted`, `VolumeLocked` | the media element is in that resource state (the host owns the media clock and sets each flag; none is derived from another) | `:playing`, `:paused`, `:seeking`, `:buffering`, `:stalled`, `:muted`, `:volume-locked` |
| `Open` | the picker or popup of a `select` or an `input` is showing; when set it replaces the `open` attribute for `details` and `dialog` too | `:open` (without a host value: `details[open]` and `dialog[open]`) |

**Fullscreen.** The library keeps no list of fullscreen elements: the host orders them, runs the requests and events, and tells the library which
elements have the flag, any number of them.

```csharp
document.SetFormState(video, FormStateKind.Fullscreen, true);   // entering
document.SetFormState(video, FormStateKind.Fullscreen, null);   // leaving (false is the same)
bool isFullscreen = document.GetFormState(video, FormStateKind.Fullscreen) is true;
```

The state reaches styles as other form state does (`GetFormStateOverrides`, or `TakeFormStateChanges` and `LiveDocumentStyles.ApplyFormState`).

**Removal ends the top layer states.** `Fullscreen`, `Modal` and `PopoverOpen` end when the element or an ancestor is removed (the removing steps of
the Fullscreen Standard, of `dialog` and of the popover attribute), a removal that is part of a move by `AppendChild` or `InsertBefore` included;
`MoveBefore` keeps them. `GetFormState` and queries say so at once, `TakeFormStateChanges` reports it once, as `null`, and `Restyle(commit)` and
`LiveDocumentStyles.Rebase` drop it from the styles they carry over, also for an element removed and put back within the commit. A host that then
sets such a state to `false` or `null` itself changes nothing. All of that happens only for state set with `SetFormState`: a host that sets it on
styles alone must clear it there. When the removed element was the one the host treats as topmost, choosing the next is the host's.

Before this, `:popover-open`, `:modal`, `:user-valid` and `:user-invalid` parsed but never matched; the user-agent sheet's `[popover]:not(:popover-open)` therefore hid every popover. Now a popover is hidden until the host sets `PopoverOpen`. These selectors are state-dependent rules (`SelectorDependencies.ScriptFormState`), so a change restyles the element and its dependents only. The media and `Open` selectors report `SelectorDependencies.HostState`; they read the same overrides, so `LiveDocumentStyles.ApplyFormState` and `StyleContext.FormState` carry them like the others. A `Valid` change on a control also restyles its fieldsets and form owner.

### Hooks

- `EventHostHooks.BeforeSubmit(form, submitter)` runs when a submit button is activated, before the `submit` event: the host's interactive validation. Returning `false` ends it: no `submit` event, no `SubmitForm`. Default `true`.
- `EventHostHooks.FocusLabeledControl(label, control)` runs before a label forwards its click to an enabled control; a host calls `Focus.FocusElement(control)` there. Default nothing.
- `EventHostHooks.FocusChanged(oldFocus, newFocus)` runs inside the focus update steps after each change of the focused element: `(old, null)` when the old element stops being focused (before `blur`), then `(null, new)` when the new one is designated (before `focus`/`focusin`). Only one call is made when one side is the null node.

### Focus state

`Focus.UpdateWithSource` and `Focus.FocusElementWithSource` record how focus arrived in `MutableDocument.FocusSource` (`Keyboard`, the default, or `PointingDevice`), and `FocusVisible` follows (keyboard: yes; pointer: only text-entry controls and editing hosts, as `LiveDocumentStyles` does). `GetElementStateChange(snapshot)` returns hover, active, target and focus with that source for the snapshot, and `LiveDocumentStyles.ApplyState` restyles `:focus`, `:focus-within`, `:focus-visible`, `:hover`, `:active` and `:target`. `FocusElement` and `Update` without a source leave `FocusSource` as it was.

`:target` and `:target-within` are host-fed the same way: the host sets `MutableDocument.TargetElement` (from the URL fragment) and applies `GetElementStateChange(snapshot)` with `LiveDocumentStyles.ApplyState`, which restyles the element, its ancestors and dependents only. Live queries read `TargetElement` directly. `:target-current` is fed the same way from `MutableDocument.TargetCurrentElement`, carried by `GetElementStateChange` as `ElementStateChange.WithTargetCurrent`. A page with several scroll marker groups keeps one current target per group in a set: `SetTargetCurrent(node, current)`, `TargetCurrentElements`, `ClearTargetCurrent()`, carried as `ElementStateChange.WithTargetCurrentSet`; released nodes drop out of it.

### Decisions the specs leave open

- Dirty flag and override are stored together: a stored checkedness exists exactly when it can differ from the attribute. A radio unchecked by its group while clean keeps a stored `false` until its own attribute changes.
- A canceled radio click restores the clicked radio to what it was before (so a radio that was already checked stays checked), then the previously checked radio. Earlier builds unchecked it.
- Setting `Checked` on an element that is neither `input` nor `option` throws `ArgumentException`; reading gives `false`.
- User-valid and user-invalid never match a `form` or `fieldset`.

## 16. Ignoring a style attribute

Content Security Policy can forbid inline `style` attributes (`style-src-attr`, CSP 3 section 6.1). Whether one is forbidden is the host's
decision, made for each element; the library reads no policy and only carries the decision out.

`MutableDocument.SetStyleAttributeIgnored(element, ignored)` marks an element, `IsStyleAttributeIgnored(element)` and, on snapshots,
`Node.IsStyleAttributeIgnored` read the mark.

- **What it changes.** The cascade takes no declaration from the attribute: normal, `!important` and custom properties. So computed styles,
  `WithContext`, restyles, the accessibility tree and the checker (whose text spacing rule reads the attribute itself) behave as if the element had no
  `style` attribute. Presentational hints (`width`, `bgcolor`) and style sheets apply as before.
- **What it does not change.** The attribute itself: `getAttribute`, attribute selectors (`[style]`, `:has([style])`), `attr(style)`,
  serialization, and edits through `SetStyleProperty` read and write it as before.
- **Commits.** A change of the mark is part of the transaction. It is listed in `DocumentChanges.StyleAttributeIgnoredChanged` (not in `Attributes`),
  sets `StyleImpact.Attributes`, and a restyle from the changes recomputes that element and what inherits from it. Setting the value the element
  has already does nothing. No mutation record is made and no hook runs. A consumer that replays changes onto another tree has to read this list
  and call `SetStyleAttributeIgnored` there.
- **Lifetime.** The mark stays until it is cleared: when the attribute changes, or is removed and set again; when the element moves, or is removed
  and put back; and when it is adopted into another document. Adoption moves the same element, and dropping the mark would apply a refused
  attribute before the host had looked at it again. Copies start without it (`cloneNode`, `importNode`, `Import`, `CloneDocument`, the copies a
  `select` puts into `selectedcontent`), so the host decides again when they are inserted; so does a `Document` parsed from the markup, and a
  `MutableDocument` made from a snapshot.
- **When to mark.** Markup the parser or `innerHTML` inserts carries its attribute from the start, so mark before the styles of that commit are
  read: in the same transaction, or in a commit that precedes the restyle.
- **Cost.** One flag bit of the node: no memory for unmarked pages and no work for elements without a `style` attribute. A commit that changes a mark
  builds its snapshot whole rather than from the one before.
