using System;
using System.Collections;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml;

public readonly partial struct Node
{
    /// <summary>
    /// On a shadow host, its shadow root in either mode (the library is the user agent; "open only" rules belong to
    /// the script runtime). The null node for every other node, and for a host that has none.
    /// </summary>
    public Node ShadowRoot
    {
        get
        {
            if (IsNull || A.Kind[Index] != (byte)NodeKind.Element)
            {
                return default;
            }

            int r = A.Aux[Index];
            return r >= 0 && A.Kind[r] == (byte)NodeKind.ShadowRoot ? new Node(Document!, r) : default;
        }
    }

    /// <summary>True for an element that has a shadow root.</summary>
    public bool IsShadowHost => !ShadowRoot.IsNull;

    /// <summary>True for an HTML <c>slot</c> element, wherever it is. Only a slot inside a shadow tree takes assigned nodes.</summary>
    public bool IsSlot
    {
        get
        {
            if (!IsElement || A.Ns[Index] != (byte)ElementNamespace.Html)
            {
                return false;
            }

            int slot = Document!.Names.Find("slot");
            return slot >= 0 && A.Name[Index] == slot;
        }
    }

    /// <summary>True for a <see cref="NodeKind.ShadowRoot"/> node.</summary>
    public bool IsShadowRoot => !IsNull && A.Kind[Index] == (byte)NodeKind.ShadowRoot;

    /// <summary>For a shadow root, its host; the null node otherwise. A root keeps its host for the life of the snapshot.</summary>
    public Node Host => IsShadowRoot ? Make(A.Aux[Index]) : default;

    /// <summary>For a shadow root, its mode (DOM 4.8 <c>ShadowRoot.mode</c>). <see cref="ShadowRootMode.Open"/> for other nodes.</summary>
    public ShadowRootMode ShadowRootMode => RootBit(ShadowBits.Closed) ? ShadowRootMode.Closed : ShadowRootMode.Open;

    /// <summary>For a shadow root, its delegates focus flag (<c>delegatesFocus</c>). False for other nodes.</summary>
    public bool DelegatesFocus => RootBit(ShadowBits.DelegatesFocus);

    /// <summary>For a shadow root, its slot assignment mode (<c>slotAssignment</c>). <see cref="SlotAssignmentMode.Named"/> for other nodes.</summary>
    public SlotAssignmentMode SlotAssignment => RootBit(ShadowBits.Manual) ? SlotAssignmentMode.Manual : SlotAssignmentMode.Named;

    /// <summary>For a shadow root, its clonable flag (<c>clonable</c>). False for other nodes.</summary>
    public bool Clonable => RootBit(ShadowBits.Clonable);

    /// <summary>For a shadow root, its serializable flag (<c>serializable</c>). False for other nodes.</summary>
    public bool Serializable => RootBit(ShadowBits.Serializable);

    /// <summary>
    /// For a shadow root, whether the parser made it from a <c>&lt;template shadowrootmode&gt;</c> (the spec's "declarative"
    /// flag). False for other nodes.
    /// </summary>
    public bool IsDeclarativeShadowRoot => RootBit(ShadowBits.Declarative);

    private bool RootBit(int bit) => !IsNull && A.Kind[Index] == (byte)NodeKind.ShadowRoot && (A.DataOff[Index] & bit) != 0;

    /// <summary>
    /// The shadow root whose tree this node is in (DOM "shadow-including root" step), or the null node for a node in
    /// the document tree, a fragment or template content. A shadow root is in its own tree.
    /// </summary>
    public Node ContainingShadowRoot
    {
        get
        {
            if (IsNull)
            {
                return default;
            }

            Arena a = A;
            int r = RootIndex(a, Index);
            return a.Kind[r] == (byte)NodeKind.ShadowRoot ? new Node(Document!, r) : default;
        }
    }

    /// <summary>True when the node is in a shadow tree (its root is a shadow root), including the root itself.</summary>
    public bool IsInShadowTree => !ContainingShadowRoot.IsNull;

    /// <summary>
    /// DOM 4.4 <c>getRootNode({ composed })</c>. With <paramref name="composed"/> true, a shadow root is followed to its
    /// host and the walk continues, ending at the document (or the root of a detached tree).
    /// </summary>
    /// <param name="composed">Whether to cross shadow boundaries.</param>
    public Node GetRootNode(bool composed)
    {
        if (IsNull)
        {
            return default;
        }

        Arena a = A;
        int i = RootIndex(a, Index);
        while (composed && a.Kind[i] == (byte)NodeKind.ShadowRoot && a.Aux[i] >= 0)
        {
            i = RootIndex(a, a.Aux[i]);
        }

        return new Node(Document!, i);
    }

    // ---- Slotting (DOM 4.2.2) ----

    /// <summary>
    /// For an element or text node that is a child of a shadow host, the slot it is assigned to (DOM "find a slot" with
    /// the open flag unset, as the user agent sees it); the null node when it has none.
    /// </summary>
    public Node AssignedSlot
    {
        get
        {
            if (IsNull)
            {
                return default;
            }

            return Make(Document!.Shadow.AssignedSlot(Index));
        }
    }

    /// <summary>
    /// The <c>assignedSlot</c> getter of script (DOM "find a slot" with the open flag set): <see cref="AssignedSlot"/>, except that a slot in a
    /// closed shadow root is not given out, so the null node is returned for it.
    /// </summary>
    /// <param name="openOnly">True for the script view; false is <see cref="AssignedSlot"/>.</param>
    public Node GetAssignedSlot(bool openOnly)
    {
        Node slot = AssignedSlot;
        if (!openOnly || slot.IsNull)
        {
            return slot;
        }

        return slot.ContainingShadowRoot.ShadowRootMode == ShadowRootMode.Open ? slot : default;
    }

    /// <summary>
    /// <c>HTMLSlotElement.assignedNodes</c>: the nodes assigned to this slot, in tree order. With <paramref name="flatten"/>
    /// the slot's own fallback content stands in when nothing is assigned, and an assigned slot is replaced by what it
    /// holds in turn (DOM "find flattened slottables"). Empty for anything that is not a slot in a shadow tree. Allocation-free.
    /// </summary>
    /// <param name="flatten">Whether to flatten nested slots and use fallback content.</param>
    public SlotNodes AssignedNodes(bool flatten = false) => new(this, flatten, elementsOnly: false);

    /// <summary><c>HTMLSlotElement.assignedElements</c>: <see cref="AssignedNodes"/> without the text nodes.</summary>
    /// <param name="flatten">Whether to flatten nested slots and use fallback content.</param>
    public SlotNodes AssignedElements(bool flatten = false) => new(this, flatten, elementsOnly: true);

    // ---- The flat tree (CSS Scoping 2.2) ----

    /// <summary>
    /// The parent in the flat tree: the assigned slot for a slotted node, the host for a child of a shadow root, the
    /// parent otherwise. The null node for a light child of a host that no slot took, for fallback content of a slot that
    /// has assigned nodes, and for roots. A shadow root itself is not in the flat tree.
    /// </summary>
    public Node FlatParent => IsNull ? default : Make(Document!.Shadow.FlatParent(A, Index));

    /// <summary>The first child in the flat tree: a host's root's first child, a slot's first assigned node (or its own first child when none), else the first child.</summary>
    public Node FlatFirstChild => IsNull ? default : Make(Document!.Shadow.FlatFirstChild(A, Index));

    /// <summary>The last child in the flat tree; see <see cref="FlatFirstChild"/>.</summary>
    public Node FlatLastChild => IsNull ? default : Make(Document!.Shadow.FlatLastChild(A, Index));

    /// <summary>The next sibling in the flat tree, or the null node. Siblings of a slotted node are the other nodes assigned to its slot.</summary>
    public Node FlatNextSibling => IsNull ? default : Make(Document!.Shadow.FlatNextSibling(A, Index));

    /// <summary>The previous sibling in the flat tree, or the null node.</summary>
    public Node FlatPreviousSibling => IsNull ? default : Make(Document!.Shadow.FlatPreviousSibling(A, Index));

    /// <summary>The children in the flat tree. Allocation-free.</summary>
    public FlatChildren FlatChildren => new(this);

    /// <summary>The descendants in the flat tree, in preorder, not including this node. Iterative and allocation-free.</summary>
    public FlatDescendants FlatDescendants => new(this);
}

/// <summary>The nodes assigned to a slot, for <c>foreach</c>; see <see cref="Node.AssignedNodes"/>.</summary>
public readonly struct SlotNodes : IEnumerable<Node>
{
    private readonly Node _slot;
    private readonly bool _flatten;
    private readonly bool _elementsOnly;

    internal SlotNodes(Node slot, bool flatten, bool elementsOnly)
    {
        _slot = slot;
        _flatten = flatten;
        _elementsOnly = elementsOnly;
    }

    /// <summary>Gets the enumerator.</summary>
    public Enumerator GetEnumerator() => new(_slot, _flatten, _elementsOnly);

    /// <summary>The number of nodes; walks the list.</summary>
    public int Count
    {
        get
        {
            int n = 0;
            Enumerator e = GetEnumerator();
            while (e.MoveNext())
            {
                n++;
            }

            return n;
        }
    }

    IEnumerator<Node> IEnumerable<Node>.GetEnumerator()
    {
        Enumerator e = GetEnumerator();
        while (e.MoveNext())
        {
            yield return e.Current;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<Node>)this).GetEnumerator();

    /// <summary>Enumerates assigned nodes by following the assignment list, or walking the flat tree under the slot when flattening.</summary>
    public struct Enumerator
    {
        private readonly Document? _document;
        private readonly int _slot;
        private readonly bool _flatten;
        private readonly bool _elementsOnly;
        private int _current;
        private bool _started;

        internal Enumerator(Node slot, bool flatten, bool elementsOnly)
        {
            _document = slot.Document;
            _slot = slot.IsNull ? -1 : slot.Index;
            _flatten = flatten;
            _elementsOnly = elementsOnly;
            _current = -1;
            _started = false;
        }

        /// <summary>The current node.</summary>
        public readonly Node Current => new(_document!, _current);

        /// <summary>Moves to the next node.</summary>
        public bool MoveNext()
        {
            if (_document is null || _slot < 0)
            {
                return false;
            }

            ShadowData s = _document.Shadow;
            Arena a = _document.Arena;
            if (!s.IsActiveSlot(_slot))
            {
                return false;
            }

            if (!_flatten)
            {
                int next = !_started ? s.FirstAssigned(_slot) : (_current >= 0 ? s.NextAssigned(_current) : -1);
                _started = true;
                while (next >= 0 && _elementsOnly && a.Kind[next] != (byte)NodeKind.Element)
                {
                    next = s.NextAssigned(next);
                }

                _current = next;
                return next >= 0;
            }

            // DOM "find flattened slottables", walked as a preorder over the flat tree: an assigned slot is replaced by its
            // own content, every other element or text node is a result, and its subtree is not entered.
            int cur;
            if (!_started)
            {
                _started = true;
                cur = s.FlatFirstChild(a, _slot);
            }
            else
            {
                cur = _current < 0 ? -1 : s.FlatNextInOrder(a, _current, _slot, descend: false);
            }

            while (cur >= 0)
            {
                if (s.IsActiveSlot(cur))
                {
                    cur = s.FlatNextInOrder(a, cur, _slot, descend: true);
                    continue;
                }

                byte kind = a.Kind[cur];
                if (kind == (byte)NodeKind.Element || (kind == (byte)NodeKind.Text && !_elementsOnly))
                {
                    _current = cur;
                    return true;
                }

                cur = s.FlatNextInOrder(a, cur, _slot, descend: false);
            }

            _current = -1;
            return false;
        }
    }
}

/// <summary>The children of a node in the flat tree, for <c>foreach</c>.</summary>
public readonly struct FlatChildren : IEnumerable<Node>
{
    private readonly Node _parent;

    internal FlatChildren(Node parent) => _parent = parent;

    /// <summary>Gets the enumerator.</summary>
    public Enumerator GetEnumerator() => new(_parent);

    IEnumerator<Node> IEnumerable<Node>.GetEnumerator()
    {
        Enumerator e = GetEnumerator();
        while (e.MoveNext())
        {
            yield return e.Current;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<Node>)this).GetEnumerator();

    /// <summary>Enumerates flat children.</summary>
    public struct Enumerator
    {
        private readonly Document? _document;
        private readonly int _first;
        private int _current;
        private bool _started;

        internal Enumerator(Node parent)
        {
            _document = parent.Document;
            _first = parent.IsNull ? -1 : parent.Document!.Shadow.FlatFirstChild(parent.Document.Arena, parent.Index);
            _current = -1;
            _started = false;
        }

        /// <summary>The current child.</summary>
        public readonly Node Current => new(_document!, _current);

        /// <summary>Moves to the next child.</summary>
        public bool MoveNext()
        {
            if (!_started)
            {
                _started = true;
                _current = _first;
            }
            else if (_current >= 0)
            {
                _current = _document!.Shadow.FlatNextSibling(_document.Arena, _current);
            }

            return _current >= 0;
        }
    }
}

/// <summary>The descendants of a node in the flat tree, in preorder, for <c>foreach</c>.</summary>
public readonly struct FlatDescendants : IEnumerable<Node>
{
    private readonly Node _root;

    internal FlatDescendants(Node root) => _root = root;

    /// <summary>Gets the enumerator.</summary>
    public Enumerator GetEnumerator() => new(_root);

    IEnumerator<Node> IEnumerable<Node>.GetEnumerator()
    {
        Enumerator e = GetEnumerator();
        while (e.MoveNext())
        {
            yield return e.Current;
        }
    }

    IEnumerator IEnumerable.GetEnumerator() => ((IEnumerable<Node>)this).GetEnumerator();

    /// <summary>Walks the flat tree without a stack, climbing with <see cref="Node.FlatParent"/>.</summary>
    public struct Enumerator
    {
        private readonly Document? _document;
        private readonly int _scope;
        private int _current;

        internal Enumerator(Node root)
        {
            _document = root.Document;
            _scope = root.IsNull ? -1 : root.Index;
            _current = _scope;
        }

        /// <summary>The current descendant.</summary>
        public readonly Node Current => new(_document!, _current);

        /// <summary>Moves to the next descendant.</summary>
        public bool MoveNext()
        {
            if (_document is null || _current < 0)
            {
                return false;
            }

            _current = _document.Shadow.FlatNextInOrder(_document.Arena, _current, _scope, descend: true);
            return _current >= 0;
        }
    }
}
