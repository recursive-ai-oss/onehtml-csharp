using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility.Aria;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Editing;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// The patch: an edit that changes only attributes and text, on a page whose nodes do not reach each other by reference, gives a tree in which
/// every node the edit did not touch is the earlier tree's node, carried over, and only the touched nodes (with their ancestors, whose names read
/// their contents) are computed again with the code that builds a whole tree. Anything the patch cannot prove local is declined, and the caller
/// builds the tree in the usual way; <see cref="TreeUpdateInfo.PatchDeclined"/> says why.
/// </summary>
internal sealed partial class TreeBuilder
{
    // True for a builder that patches a tree: other nodes are looked up in the tree, whose slots are shared with the earlier one.
    private bool _patching;

    // The most nodes (touched ones with their ancestors) a patch computes; a bigger edit is cheaper to rebuild around.
    private const int MaxPatchNodes = 4096;

    // A patched tree keeps pointing at the trees it was patched from until its nodes are wrapped; after this many patches it wraps them all.
    private const int MaxPatchDepth = 32;

    // Elements whose behaviour reaches other elements through the document (siblings, descendants, ids, forms) in ways the patch does not follow.
    private static readonly HashSet<string> PatchForbiddenTags = new(StringComparer.Ordinal)
    {
        "table", "caption", "colgroup", "col", "thead", "tbody", "tfoot", "tr", "td", "th", "details", "summary", "fieldset", "legend",
        "select", "option", "optgroup", "datalist", "textarea", "figure", "figcaption", "slot", "template", "iframe", "frame",
        "frameset", "object", "embed", "area", "map", "video", "audio", "track", "dialog", "noscript", "style", "script", "base", "link",
        "output", "meter", "progress", "canvas",
    };

    // Roles that count their siblings, read their containers, or depend on a name that is computed after the roles.
    private static readonly HashSet<string> PatchForbiddenRoles = new(StringComparer.Ordinal)
    {
        "listbox", "option", "tab", "tablist", "tabpanel", "tree", "treeitem", "treegrid", "menu", "menubar", "menuitem", "menuitemcheckbox",
        "menuitemradio", "radiogroup", "radio", "combobox", "table", "grid", "row", "rowgroup", "cell", "gridcell", "columnheader",
        "rowheader", "feed", "group", "toolbar", "slider", "spinbutton", "scrollbar", "searchbox", "checkbox", "switch",
    };

    // Attributes whose change touches only the element itself (and its style, which the restyle reports).
    private static readonly HashSet<string> PatchAllowedAttributes = new(StringComparer.Ordinal)
    {
        "id", "for", "aria-labelledby", "aria-describedby", "aria-controls", "aria-details", "aria-errormessage", "aria-flowto", "aria-activedescendant", "list",
        "class", "style", "title", "href", "alt", "src", "placeholder", "value", "aria-label", "aria-description", "aria-expanded", "aria-pressed",
        "aria-current", "aria-busy", "aria-live", "aria-atomic", "aria-relevant", "aria-haspopup", "aria-invalid", "aria-required",
        "aria-readonly", "aria-valuenow", "aria-valuemin", "aria-valuemax", "aria-valuetext", "aria-level", "aria-roledescription",
        "aria-keyshortcuts", "aria-autocomplete", "aria-multiline", "aria-orientation", "aria-modal", "width", "height", "target", "rel",
    };

    /// <summary>
    /// Makes the tree of the edited document from <paramref name="old"/> by carrying every untouched node over; null, with the reason in
    /// <paramref name="declined"/>, when the edit is not one the patch can prove local. On success <paramref name="pairs"/> lists each node that was computed
    /// again with the node it replaces, in tree order.
    /// </summary>
    internal static AccessibilityTree? TryPatch(AccessibilityTree old, Document doc, ChangeSet cs, RestyleResult restyle, CancellationToken ct, out string? declined, out List<(AxNode Before, AxNode After)>? pairs)
    {
        pairs = null;
        PatchProfile? profile = old.Profile;
        if (profile is null || !profile.Patchable)
        {
            declined = "the page has aria-owns, a shadow tree, a positive tabindex, a base URL or a name that used counters";
            return null;
        }

        Document oldDoc = old.Document;
        if (cs.Added.Count != 0 || cs.Removed.Count != 0 || oldDoc.NodeCount != doc.NodeCount)
        {
            declined = "the edit added or removed nodes";
            return null;
        }

        var touched = new SortedSet<int>();
        var attributeChanged = new HashSet<int>();
        foreach (NodeChange c in cs.Changed)
        {
            if ((c.Changes & ~(NodeChanges.Attributes | NodeChanges.Data)) != 0 || c.Node.Index != c.Old.Index)
            {
                declined = "the edit changed the children or the parent of a node";
                return null;
            }

            touched.Add(c.Node.Index);
            if ((c.Changes & NodeChanges.Attributes) != 0)
            {
                attributeChanged.Add(c.Node.Index);
            }
        }

        foreach (int r in restyle.RestyledElements)
        {
            touched.Add(r);
        }

        if (touched.Count > MaxPatchNodes)
        {
            declined = "the edit touched too many nodes";
            return null;
        }

        // A text node takes its text transform from its parent, so the text children of a restyled element are computed again too.
        foreach (int r in restyle.RestyledElements)
        {
            int kids = 0;
            for (Node c = doc.GetNode(r).FlatFirstChild; !c.IsNull; c = c.FlatNextSibling)
            {
                if (++kids > 512)
                {
                    declined = "a restyled element has too many children";
                    return null;
                }

                if (c.Kind == NodeKind.Text)
                {
                    touched.Add(c.Index);
                }
            }
        }

        // Who refers to what: the earlier index, and this edit's changes to the references an element makes.
        DependencyIndex oldRefs = old.PatchRefs(ct);
        var edits = new List<(string Id, int Element, bool Add)>();
        foreach (int d in attributeChanged)
        {
            Node n = doc.GetNode(d);
            Node o = oldDoc.GetNode(d);
            foreach (string attribute in oldRefs.FollowedAttributes)
            {
                string? ov = o.GetAttribute(attribute);
                string? nv = n.GetAttribute(attribute);
                if (string.Equals(ov, nv, StringComparison.Ordinal))
                {
                    continue;
                }

                if (attribute == "aria-owns")
                {
                    declined = "aria-owns changed";
                    return null;
                }

                List<string> ot = oldRefs.Tokens(ov);
                List<string> nt = oldRefs.Tokens(nv);
                foreach (string t in ot)
                {
                    if (!nt.Contains(t))
                    {
                        edits.Add((t, d, false));
                    }
                }

                foreach (string t in nt)
                {
                    if (!ot.Contains(t))
                    {
                        edits.Add((t, d, true));
                    }
                }
            }
        }

        DependencyIndex refs = oldRefs.Derive(edits);

        // Everything that reads a touched node, and what reads that: the parents (a name reads contents), the elements that refer to its
        // ID before and after, a label's control and the controls in a label.
        var dirty = new HashSet<int>();
        var queue = new Queue<int>();
        var deps = new List<int>();
        long work = 0;
        long budget = 200_000;
        void Mark(int i)
        {
            if (i > 0 && i < doc.NodeCount && dirty.Add(i))
            {
                queue.Enqueue(i);
            }
        }

        foreach (int t in touched)
        {
            Mark(t);
            deps.Clear();
            oldRefs.Dependents(oldDoc, t, deps, ref work);
            foreach (int x in deps)
            {
                Mark(x);
            }
        }

        foreach (int d in attributeChanged)
        {
            Node n = doc.GetNode(d);
            Node o = oldDoc.GetNode(d);
            if (!string.Equals(n.Id, o.Id, StringComparison.Ordinal))
            {
                // An ID names the first element that carries it, so the element that held it and the one that holds it now are both read differently.
                foreach (string id in new[] { n.Id ?? string.Empty, o.Id ?? string.Empty })
                {
                    if (id.Length > 0)
                    {
                        Node holder = doc.GetElementById(id);
                        if (!holder.IsNull)
                        {
                            Mark(holder.Index);
                        }

                        Node before = oldDoc.GetElementById(id);
                        if (!before.IsNull)
                        {
                            Mark(before.Index);
                        }
                    }
                }
            }
        }

        while (queue.Count > 0)
        {
            ct.ThrowIfCancellationRequested();
            if (work > budget || dirty.Count > MaxPatchNodes)
            {
                declined = "the nodes that read the edit are too many to follow";
                return null;
            }

            deps.Clear();
            refs.Dependents(doc, queue.Dequeue(), deps, ref work);
            foreach (int x in deps)
            {
                Mark(x);
            }
        }

        // A pseudo-element's generated text can be part of a name; one that may differ on an element that was not read again is not followed.
        if (restyle.PseudoElementsMayDiffer is { } pseudo)
        {
            foreach (int p in pseudo)
            {
                if (!dirty.Contains(p))
                {
                    declined = "a pseudo-element style may differ on an element the edit did not reach";
                    return null;
                }
            }
        }

        var all = new SortedSet<int>(dirty);
        var ids = new List<int>(all.Count);
        var elements = new List<int>();
        foreach (int d in all)
        {
            Node n = doc.GetNode(d);
            Node o = oldDoc.GetNode(d);
            if (n.Kind != o.Kind)
            {
                declined = "a node changed its kind";
                return null;
            }

            if (!n.IsElement && n.Kind != NodeKind.Text)
            {
                continue;
            }

            if (n.IsElement)
            {
                if (n.Namespace != ElementNamespace.Html || PatchForbiddenTags.Contains(n.LocalName))
                {
                    declined = "the edit reaches a <" + n.LocalName + "> element, which the patch leaves to a rebuild";
                    return null;
                }

                if (n.LocalName == "input" && HtmlSemantics.GetInputType(n) is HtmlInputType.Radio or HtmlInputType.Checkbox)
                {
                    declined = "the edit reaches a check box or radio button";
                    return null;
                }

                if (n.HasAttribute("autofocus") || o.HasAttribute("autofocus"))
                {
                    declined = "the edit reaches an element with autofocus";
                    return null;
                }

                if (attributeChanged.Contains(d) && !OnlyAllowedAttributesDiffer(o, n))
                {
                    declined = "an attribute the patch does not follow changed on <" + n.LocalName + ">";
                    return null;
                }

                elements.Add(d);
            }

            ids.Add(d);
        }

        // The maps of the new document: those of the old one, with the nodes that were read again worked out again.
        HiddenMap hidden = old.HiddenMap.CloneFor(doc);
        foreach (int d in ids)
        {
            if (hidden.Revisit(doc.GetNode(d), restyle.Styles))
            {
                declined = "the hidden status of a node changed";
                return null;
            }
        }

        Selectors.FormStateOverrides? formState = restyle.Styles.Context.HasFormState ? restyle.Styles.Context.FormState : null;
        // The roles that depend on a name (a section, a form) ask for one: answered from the names of this document under the earlier roles,
        // as the first pass of a whole build answers from roles that do not yet depend on a name.
        NameComputer? probe = null;
        RoleMap? roles = RoleComputer.Reprocess(old.Roles, doc, formState, elements, n =>
        {
            probe ??= new NameComputer(doc, restyle.Styles, hidden, old.Roles.WithDocument(doc), old.OwnsMap, old.Options, new CounterResolver(doc, restyle.Styles, hidden), ct, c => PatchLabels(doc, refs, c));
            return !probe.ComputeName(n).IsEmpty;
        }, ct);
        if (roles is null)
        {
            declined = "the number of findings about an element's role changed";
            return null;
        }

        foreach (int d in elements)
        {
            if (roles[doc.GetNode(d)].Role is { } r && PatchForbiddenRoles.Contains(r.Name))
            {
                declined = "the edit reaches a node with the role " + r.Name + ", which the patch leaves to a rebuild";
                return null;
            }
        }

        Chunked<AxNode?> slots = old.ShareSlots();
        var tree = new AccessibilityTree(doc, restyle.Styles, old.Options, hidden, roles, old.OwnsMap, slots);
        tree.SetPrevious(old, null);
        var b = new TreeBuilder(doc, restyle.Styles, old.Options, null, ct)
        {
            _hidden = hidden,
            _owns = old.OwnsMap,
            _roles = roles,
            _tree = tree,
            _patching = true,
        };
        b._counters = new CounterResolver(doc, restyle.Styles, hidden);
        b._names = new NameComputer(doc, restyle.Styles, hidden, roles, old.OwnsMap, old.Options, b._counters, ct, c => PatchLabels(doc, refs, c));

        var fresh = new List<(AxNode Before, AxNode After)>(ids.Count + 1);
        AxNode root = new(tree, 0, AxNodeKind.Document, doc.Root) { LazyChildren = true };
        tree.Register(doc.Root, root);
        tree.Root = root;
        b.ComputeDocument(root);
        fresh.Add((old.Root, root));

        // Every node that is read again gets its object first, so the nodes that name each other find the new ones.
        var created = new List<(AxNode Old, AxNode New)>(ids.Count);
        foreach (int d in ids)
        {
            Node n = doc.GetNode(d);
            AxNode? o = old.FindByIndex(d);
            bool exists = !hidden.NotRendered(d) && (n.IsElement || b.KeepText(n));
            if (exists != (o is not null))
            {
                declined = "a node appeared or disappeared";
                return null;
            }

            if (o is null)
            {
                continue;
            }

            var a = new AxNode(tree, o.Id, o.Kind, n) { LazyChildren = true, LazyParent = true };
            tree.Register(n, a);
            created.Add((o, a));
        }

        // Parents come before their children, so a node reads its parent's computed values.
        foreach ((AxNode o, AxNode a) in created)
        {
            if (a.Kind == AxNodeKind.Element)
            {
                b.ComputeElement(a);
            }
            else
            {
                b.ComputeText(a);
            }

            if (!PatchHolds(o, a, out declined))
            {
                return null;
            }
        }

        if (b._counters.Walked || b._names.LimitReached)
        {
            declined = "a name used counters or reached its work limit";
            return null;
        }

        // What reads the neighbours is worked out once every node that is read again is in place.
        foreach ((AxNode _, AxNode a) in created)
        {
            b.FinishPatched(a);
        }

        fresh.AddRange(created);
        pairs = fresh;
        int depth = profile.Depth + 1;
        tree.Profile = new PatchProfile { Patchable = true, HasLabels = profile.HasLabels, ElementCount = profile.ElementCount, Depth = depth >= MaxPatchDepth ? 0 : depth, Refs = refs };
        if (depth >= MaxPatchDepth)
        {
            tree.Flatten();
        }

        tree.UpdateInfo = new TreeUpdateInfo(true, null, profile.ElementCount, fresh.Count, Math.Max(0, profile.ElementCount - fresh.Count)) { Patched = true };
        declined = null;
        return tree;
    }

    /// <summary>
    /// The labels of a control, found through the index of references instead of an index of every label: the labels whose <c>for</c> names the
    /// control, and the labels around it that name nothing and whose first labelable descendant it is (HTML section 4.10.4), in tree order.
    /// </summary>
    private static List<Node> PatchLabels(Document doc, DependencyIndex refs, Node control)
    {
        var found = new List<Node>();
        if (!LabelIndex.IsLabelable(control))
        {
            return found;
        }

        if (control.Id is { Length: > 0 } id)
        {
            foreach (int li in refs.Referrers(id))
            {
                Node l = doc.GetNode(li);
                if (l.IsElement && l.Namespace == ElementNamespace.Html && l.LocalName == "label" && l.GetAttribute("for") is { Length: > 0 } f && l.GetReferencedElement(f) == control)
                {
                    found.Add(l);
                }
            }
        }

        for (Node a = control.FlatParent; a.IsElement; a = a.FlatParent)
        {
            if (a.Namespace != ElementNamespace.Html || a.LocalName != "label" || a.HasAttribute("for"))
            {
                continue;
            }

            int budget = 100_000;
            for (Node d = a.NextInDocumentOrder(a); !d.IsNull && budget-- > 0; d = d.NextInDocumentOrder(a))
            {
                if (d.IsElement && LabelIndex.IsLabelable(d))
                {
                    if (d == control)
                    {
                        found.Add(a);
                    }

                    break;
                }
            }
        }

        found.Sort((x, y) => x.Index.CompareTo(y.Index));
        return found;
    }

    /// <summary>True when every attribute that differs between the two versions of an element is one the patch follows.</summary>
    private static bool OnlyAllowedAttributesDiffer(Node oldNode, Node newNode)
    {
        AttributeList na = newNode.Attributes;
        AttributeList oa = oldNode.Attributes;
        for (int i = 0; i < na.Count; i++)
        {
            Attr x = na[i];
            bool same = false;
            for (int j = 0; j < oa.Count && !same; j++)
            {
                Attr y = oa[j];
                same = x.Namespace == y.Namespace && x.LocalName == y.LocalName && x.Value.SequenceEqual(y.Value);
            }

            if (!same && !AllowedAttribute(x))
            {
                return false;
            }
        }

        for (int j = 0; j < oa.Count; j++)
        {
            Attr y = oa[j];
            bool found = false;
            for (int i = 0; i < na.Count && !found; i++)
            {
                found = na[i].Namespace == y.Namespace && na[i].LocalName == y.LocalName;
            }

            if (!found && !AllowedAttribute(y))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AllowedAttribute(Attr a) =>
        a.Namespace == AttributeNamespace.None && (PatchAllowedAttributes.Contains(a.LocalName) || a.LocalName.StartsWith("data-", StringComparison.Ordinal));

    /// <summary>
    /// Checks a node that was computed again against the node it replaces: what the rest of the tree reads from it (kind, role, whether it is
    /// ignored, whether it takes part in the focus order, what it refers to) must be what it was, and the values the whole-tree passes would
    /// have given it that depend on other nodes are carried over, since nothing they depend on changed.
    /// </summary>
    private static bool PatchHolds(AxNode o, AxNode a, out string? declined)
    {
        declined = null;
        if (a.Kind == AxNodeKind.Element)
        {
            if (a.Focus.TabIndex is > 0 || o.Focus.TabIndex is > 0)
            {
                declined = "a node has a positive tabindex";
                return false;
            }

            bool inOrder = a.Focus.IsFocusable && a.Focus.TabIndex is null or 0;
            if (inOrder != o.Focus.SequentialIndex >= 0)
            {
                declined = "the sequential focus order changed";
                return false;
            }

            a.Focus = a.Focus with { SequentialIndex = o.Focus.SequentialIndex };
            a.IsAutofocus = o.IsAutofocus;
            if (a.IsIgnored == false && SetFamily(a.Role) is not null)
            {
                // The position among siblings counts the members of a set, which the edit did not change; a given value is the node's own.
                if (o.States.PosInSetComputed)
                {
                    a.States.PosInSet = o.States.PosInSet;
                    a.States.PosInSetComputed = true;
                }

                if (o.States.SetSizeComputed)
                {
                    a.States.SetSize = o.States.SetSize;
                    a.States.SetSizeComputed = true;
                }

                if (a.States.SetSize == -1)
                {
                    a.States.SetSize = null;
                }
            }
        }

        if (a.Role != o.Role || a.InternalRole != o.InternalRole || a.IsIgnored != o.IsIgnored || !ReferenceEquals(a.AriaRole, o.AriaRole) || a.RoleOrigin != o.RoleOrigin
            || a.Hidden.Reasons != o.Hidden.Reasons)
        {
            declined = "the role or the ignored status of a node changed";
            return false;
        }

        return true;
    }

    /// <summary>The passes of a whole build that read neighbours, for one node: the level in lists, and the findings about context, owned elements and names.</summary>
    private void FinishPatched(AxNode n)
    {
        if (n.Kind != AxNodeKind.Element)
        {
            return;
        }

        if (n.Role == "treeitem" && n.States.Level is null)
        {
            int groups = 0;
            for (AxNode? p = n.Parent; p is not null; p = p.Parent)
            {
                if (p.Role == "group")
                {
                    groups++;
                }
            }

            n.States.Level = groups + 1;
        }
        else if ((n.Role == "listitem" || n.InternalRole == "listitem") && n.States.Level is null)
        {
            int depth = 0;
            for (AxNode? p = n.Parent; p is not null; p = p.Parent)
            {
                if (p.Role == "list" && p.InternalRole is null)
                {
                    depth++;
                }
            }

            n.States.Level = Math.Max(1, depth);
        }

        if (n.AriaRole is { } role && !n.IsIgnored)
        {
            CheckContextOf(n, role);
            CheckOwnedOf(n, role);
        }

        HiddenReasons r = n.Hidden.Reasons;
        NodeRole nr = _roles[n.DomNode];
        if ((r & HiddenReasons.AriaHidden) != 0 && nr.IsFocusable && !nr.IsDisabled && (r & (HiddenMap.NotRenderedMask | HiddenReasons.VisibilityHidden | HiddenReasons.Inert)) == 0)
        {
            AddDiagnostic(n, new AxDiagnostic(AxDiagnosticKind.FocusableUnderAriaHidden, n.DomNode, "aria-hidden", null, "A focusable element is hidden from assistive technology by aria-hidden, so a keyboard user can reach something that is not announced."));
        }

        if (!n.IsIgnored && n.Name.IsEmpty && n.AriaRole is { } named)
        {
            if (IsInteractive(named.Name))
            {
                AddDiagnostic(n, new AxDiagnostic(AxDiagnosticKind.NamelessInteractive, n.DomNode, null, named.Name, "This " + named.Name + " has no accessible name."));
            }
            else if (named.NameRequired)
            {
                AddDiagnostic(n, new AxDiagnostic(AxDiagnosticKind.EmptyNameRequired, n.DomNode, null, named.Name, "The role " + named.Name + " requires an accessible name."));
            }
        }

        if (_nodeDiags.TryGetValue(n, out List<AxDiagnostic>? l))
        {
            n.Diagnostics = l;
        }
    }

    private void CheckContextOf(AxNode node, AriaRole role)
    {
        if (role.RequiredContext.Count == 0)
        {
            return;
        }

        foreach (string ctx in role.RequiredContext)
        {
            for (AxNode? p = node.Parent; p is not null; p = p.Parent)
            {
                if (p.AriaRole is { } pr && pr.Name == ctx)
                {
                    return;
                }
            }
        }

        AddDiagnostic(node, new AxDiagnostic(AxDiagnosticKind.MissingRequiredContext, node.DomNode, null, role.Name, "The role " + role.Name + " requires a parent with the role " + string.Join(" or ", role.RequiredContext) + "."));
    }

    /// <summary>
    /// True when a node below <paramref name="node"/> has one of the roles. Walks the document in order and asks the tree for each node as it
    /// goes, so a list whose first item has the role is answered without looking at the others.
    /// </summary>
    private bool HasDescendantWithRole(AxNode node, HashSet<string> roles)
    {
        var path = new Stack<Node>();
        Node cur = node.DomNode.FlatFirstChild;
        while (true)
        {
            while (cur.IsNull)
            {
                if (path.Count == 0)
                {
                    return false;
                }

                cur = path.Pop().FlatNextSibling;
            }

            if (_tree.FindByIndex(cur.Index) is { } a)
            {
                if (a.AriaRole is { } r && roles.Contains(r.Name))
                {
                    return true;
                }

                if (!cur.FlatFirstChild.IsNull)
                {
                    path.Push(cur);
                    cur = cur.FlatFirstChild;
                    continue;
                }
            }

            cur = cur.FlatNextSibling;
        }
    }

    private void CheckOwnedOf(AxNode node, AriaRole role)
    {
        if (role.RequiredOwned.Count == 0 || role.Name == "combobox" || node.States.Busy)
        {
            return;
        }

        var wanted = new List<string>();
        var known = new HashSet<string>(StringComparer.Ordinal);
        foreach (IReadOnlyList<string> chain in role.RequiredOwned)
        {
            if (chain.Count == 0)
            {
                continue;
            }

            wanted.Add(chain[^1]);
            if (RoleIds.ContainsKey(chain[^1]))
            {
                known.Add(chain[^1]);
            }
        }

        if (known.Count > 0 && HasDescendantWithRole(node, known))
        {
            return;
        }

        AddDiagnostic(node, new AxDiagnostic(AxDiagnosticKind.MissingRequiredOwnedElements, node.DomNode, null, role.Name, "The role " + role.Name + " requires owned elements with the role " + string.Join(" or ", wanted) + "."));
    }
}
