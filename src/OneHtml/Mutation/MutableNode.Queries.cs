using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

// Selector matching and element queries on the live tree: they read the working tree as it is, with edits pending, and never commit.
public readonly partial struct MutableNode
{
    /// <summary>
    /// <c>Element.matches</c> on the live tree: whether this element matches the selector list, with <c>:scope</c> being this element. Works on
    /// attached and detached elements and on elements inside shadow trees; edits not yet committed are seen, and nothing is committed. False
    /// for anything but an element. The compiled list is cached per document by selector text.
    /// </summary>
    /// <param name="selectors">A selector list.</param>
    /// <exception cref="DomException">The selector is invalid or over a limit (<see cref="DomExceptionKind.SyntaxError"/>), or the node was released.</exception>
    public bool Matches(string selectors) => Matches(D.CompileSelector(selectors));

    /// <summary>
    /// <see cref="Matches(string)"/> with a compiled list. Dynamic pseudo-classes read the document's host-fed state
    /// (<see cref="MutableDocument.HoverElement"/>, the focused element, and the others), <c>:defined</c> and <c>:state()</c> read
    /// <see cref="MutableDocument.CustomElementStates"/>. Called from inside a shadow tree, the shadow root's host is the contextual parent of the
    /// tree's top-level elements, so <c>:host</c>, <c>:host()</c> and <c>:host-context()</c> can match it; <c>::slotted()</c> and <c>::part()</c> never match.
    /// </summary>
    /// <param name="selectors">A compiled selector list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="selectors"/> is null.</exception>
    /// <exception cref="DomException">The node was released.</exception>
    public bool Matches(SelectorList selectors)
    {
        ArgumentNullException.ThrowIfNull(selectors);
        int s = S;
        if (D.KindOf(s) != (byte)NodeKind.Element)
        {
            return false;
        }

        Node n = D.LiveNode(this);
        return SelectorMatcher.Matches(n, selectors, D.LiveOptions(n));
    }

    /// <summary><c>Element.closest</c> on the live tree: this element or its nearest ancestor element (not leaving a shadow tree or a detached subtree) that matches, with <c>:scope</c> being this element; the null node when none does.</summary>
    /// <param name="selectors">A selector list.</param>
    /// <exception cref="DomException">The selector is invalid (<see cref="DomExceptionKind.SyntaxError"/>) or the node was released.</exception>
    public MutableNode Closest(string selectors) => Closest(D.CompileSelector(selectors));

    /// <summary><see cref="Closest(string)"/> with a compiled list; see <see cref="Matches(SelectorList)"/> for the state it reads.</summary>
    /// <param name="selectors">A compiled selector list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="selectors"/> is null.</exception>
    /// <exception cref="DomException">The node was released.</exception>
    public MutableNode Closest(SelectorList selectors)
    {
        ArgumentNullException.ThrowIfNull(selectors);
        int s = S;
        if (D.KindOf(s) != (byte)NodeKind.Element)
        {
            return default;
        }

        Node self = D.LiveNode(this);
        SelectorMatchOptions options = D.LiveOptions(self);
        for (int i = s; i >= 0 && D.KindOf(i) == (byte)NodeKind.Element; i = D.ParentOf(i))
        {
            if (SelectorMatcher.Matches(new Node(self.Document!, i), selectors, options))
            {
                return D.Make(i);
            }
        }

        return default;
    }

    /// <summary>
    /// <c>ParentNode.querySelector</c> on the live tree: the first descendant element, in tree order, that matches. The node may be an element, a
    /// document, a document fragment (a template's content too) or a shadow root, attached or not. <c>:scope</c> is the element itself, the
    /// document element for a document, and nothing for a fragment or shadow root. The null node when nothing matches.
    /// </summary>
    /// <param name="selectors">A selector list.</param>
    /// <exception cref="DomException">The selector is invalid (<see cref="DomExceptionKind.SyntaxError"/>) or the node was released.</exception>
    public MutableNode QuerySelector(string selectors) => QuerySelector(D.CompileSelector(selectors));

    /// <summary><see cref="QuerySelector(string)"/> with a compiled list.</summary>
    /// <param name="selectors">A compiled selector list.</param>
    /// <exception cref="ArgumentNullException"><paramref name="selectors"/> is null.</exception>
    /// <exception cref="DomException">The node was released.</exception>
    public MutableNode QuerySelector(SelectorList selectors)
    {
        ArgumentNullException.ThrowIfNull(selectors);
        S.ToString();
        if (!IsQueryable)
        {
            return default;
        }

        Node n = D.LiveNode(this);
        SelectorMatchOptions options = D.LiveOptions(n);
        if (D.FindByKey(n, selectors, options, first: true) is { } keyed)
        {
            return keyed.Count == 0 ? default : D.Make(keyed[0]);
        }

        Node found = SelectorMatcher.QueryFirst(n, selectors, options);
        return found.IsNull ? default : D.Make(found.Index);
    }

    /// <summary><c>ParentNode.querySelectorAll</c> on the live tree: every matching descendant element in tree order, as a new static list (not live).</summary>
    /// <param name="selectors">A selector list.</param>
    /// <exception cref="DomException">The selector is invalid (<see cref="DomExceptionKind.SyntaxError"/>) or the node was released.</exception>
    public List<MutableNode> QuerySelectorAll(string selectors)
    {
        var result = new List<MutableNode>();
        QuerySelectorAll(D.CompileSelector(selectors), result);
        return result;
    }

    /// <summary>Appends the matches of <see cref="QuerySelectorAll(string)"/> to <paramref name="results"/>; allocates nothing itself for a selector that needs no side tables.</summary>
    /// <param name="selectors">A compiled selector list.</param>
    /// <param name="results">The list to append to.</param>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="DomException">The node was released.</exception>
    public void QuerySelectorAll(SelectorList selectors, List<MutableNode> results)
    {
        ArgumentNullException.ThrowIfNull(selectors);
        ArgumentNullException.ThrowIfNull(results);
        S.ToString();
        if (!IsQueryable)
        {
            return;
        }

        Node n = D.LiveNode(this);
        SelectorMatchOptions options = D.LiveOptions(n);
        if (D.FindByKey(n, selectors, options, first: false) is { } keyed)
        {
            foreach (int found in keyed)
            {
                results.Add(D.Make(found));
            }

            return;
        }

        List<Node> scratch = D.TakeNodeScratch();
        try
        {
            SelectorMatcher.QueryAll(n, selectors, scratch, options);
            foreach (Node r in scratch)
            {
                results.Add(D.Make(r.Index));
            }
        }
        finally
        {
            D.ReturnNodeScratch(scratch);
        }
    }

    private bool IsQueryable => D.KindOf(S) is (byte)NodeKind.Element or (byte)NodeKind.Document or (byte)NodeKind.DocumentFragment or (byte)NodeKind.ShadowRoot;

    /// <summary>
    /// <c>getElementsByTagName</c> as a live collection of the descendant elements whose qualified name is <paramref name="qualifiedName"/>
    /// (<c>*</c> for all). HTML elements of an HTML document compare against the lower-cased name. The collection follows later edits.
    /// </summary>
    /// <param name="qualifiedName">A tag name or <c>*</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="qualifiedName"/> is null.</exception>
    /// <exception cref="DomException">The node was released.</exception>
    public LiveElementCollection GetElementsByTagName(string qualifiedName)
    {
        ArgumentNullException.ThrowIfNull(qualifiedName);
        S.ToString();
        return new LiveElementCollection(this, LiveElementCollection.Filter.TagName, qualifiedName, null);
    }

    /// <summary><c>getElementsByTagNameNS</c> as a live collection: descendant elements with this namespace URI (<c>*</c> for any) and local name (<c>*</c> for any).</summary>
    /// <param name="namespaceUri">A namespace URI, <c>*</c>, or null or empty for elements in no namespace (only elements made with <c>createElementNS</c> are).</param>
    /// <param name="localName">A local name or <c>*</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is null.</exception>
    /// <exception cref="DomException">The node was released.</exception>
    public LiveElementCollection GetElementsByTagNameNS(string? namespaceUri, string localName)
    {
        ArgumentNullException.ThrowIfNull(localName);
        S.ToString();
        return new LiveElementCollection(this, LiveElementCollection.Filter.TagNameNS, localName, string.IsNullOrEmpty(namespaceUri) ? null : namespaceUri);
    }

    /// <summary>
    /// <c>getElementsByClassName</c> as a live collection: descendant elements that have every class of <paramref name="classNames"/> (split on
    /// ASCII white space; ASCII case-insensitive in quirks mode). No classes matches nothing.
    /// </summary>
    /// <param name="classNames">White-space separated class names.</param>
    /// <exception cref="ArgumentNullException"><paramref name="classNames"/> is null.</exception>
    /// <exception cref="DomException">The node was released.</exception>
    public LiveElementCollection GetElementsByClassName(string classNames)
    {
        ArgumentNullException.ThrowIfNull(classNames);
        S.ToString();
        return new LiveElementCollection(this, LiveElementCollection.Filter.ClassName, classNames, null);
    }
}

public sealed partial class MutableDocument
{
    private readonly Stack<List<Node>> _nodeScratch = new();

    internal List<Node> TakeNodeScratch() => _nodeScratch.Count > 0 ? _nodeScratch.Pop() : [];

    internal void ReturnNodeScratch(List<Node> list)
    {
        list.Clear();
        _nodeScratch.Push(list);
    }

    /// <summary>
    /// <c>Document.getElementsByName</c> as a live collection: the HTML elements of the document whose <c>name</c> attribute is exactly
    /// <paramref name="name"/>, in tree order. It follows later edits.
    /// </summary>
    /// <param name="name">The name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public LiveElementCollection GetElementsByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new LiveElementCollection(Root, LiveElementCollection.Filter.Name, name, null);
    }

    /// <summary><c>Document.getElementById</c>: <see cref="MutableNode.GetElementById(string)"/> on the root.</summary>
    /// <param name="id">The id.</param>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null.</exception>
    public MutableNode GetElementById(string id) => Root.GetElementById(id);

    internal long StructVersion => _structVersion;

    internal long AttrVersionOfAtom(int atom) => atom >= 0 && atom < _attributeVersions.Length ? _attributeVersions[atom] : 0;
}
