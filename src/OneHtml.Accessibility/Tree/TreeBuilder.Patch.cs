using System;
using System.Collections.Generic;
using System.Linq;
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
        "datalist", "figure", "figcaption", "slot", "template", "iframe", "frame",
        "frameset", "object", "embed", "area", "map", "video", "audio", "track", "dialog", "noscript", "style", "script", "base", "link",
        "canvas",
    };

    // Roles that count their siblings, read their containers, or depend on a name that is computed after the roles.
    private static readonly HashSet<string> PatchForbiddenRoles = new(StringComparer.Ordinal)
    {
        "listbox", "tab", "tablist", "tabpanel", "tree", "treeitem", "treegrid", "menu", "menubar", "menuitem", "menuitemcheckbox",
        "menuitemradio", "feed", "toolbar", "scrollbar",
    };

    // Attributes whose change touches only the element itself (and its style, which the restyle reports).
    private static readonly HashSet<string> PatchAllowedAttributes = new(StringComparer.Ordinal)
    {
        "id", "for", "aria-labelledby", "aria-describedby", "aria-controls", "aria-details", "aria-errormessage", "aria-flowto", "aria-activedescendant", "list",
        "class", "style", "title", "href", "alt", "src", "placeholder", "value", "aria-label", "aria-description", "aria-expanded", "aria-pressed",
        "aria-current", "aria-busy", "aria-live", "aria-atomic", "aria-relevant", "aria-haspopup", "aria-invalid", "aria-required",
        "aria-readonly", "aria-valuenow", "aria-valuemin", "aria-valuemax", "aria-valuetext", "aria-level", "aria-roledescription",
        "aria-keyshortcuts", "aria-autocomplete", "aria-multiline", "aria-orientation", "aria-modal", "width", "height", "target", "rel",
        "hidden", "open", "disabled", "aria-disabled", "checked", "required", "readonly", "aria-checked", "min", "max", "step", "pattern", "maxlength", "minlength",
    };

    /// <summary>
    /// Makes the tree of the edited document from <paramref name="old"/> by carrying every untouched node over; null, with the reason in
    /// <paramref name="declined"/>, when the edit is not one the patch can prove local. On success <paramref name="result"/> says what was computed again.
    /// An edit that adds, removes or moves nodes renumbers the document, so the maps and the slots are copied into the new numbering (one pass over
    /// integers); everything else a patch does follows the nodes the edit reached.
    /// </summary>
    internal static AccessibilityTree? TryPatch(AccessibilityTree old, Document doc, ChangeSet cs, RestyleResult restyle, CancellationToken ct, out string? declined, out PatchResult? result)
    {
        // An edit that shows or hides a subtree makes nodes appear or go: the nodes below the one whose visibility changed are read again too,
        // which is found out while the patch is made, so it is made again with them added.
        HashSet<int>? zone = null;
        for (int round = 0; round < 4; round++)
        {
            AccessibilityTree? tree = TryPatchCore(old, doc, cs, restyle, zone, ct, out declined, out result, out List<int>? flipped);
            if (tree is not null || flipped is null)
            {
                return tree;
            }

            zone ??= [];
            foreach (int root in flipped)
            {
                zone.Add(root);
                Node r = doc.GetNode(root);
                for (Node d = r.NextInDocumentOrder(r); !d.IsNull; d = d.NextInDocumentOrder(r))
                {
                    zone.Add(d.Index);
                    if (zone.Count > MaxPatchNodes)
                    {
                        declined = "the edit shows or hides too many nodes";
                        return null;
                    }
                }
            }
        }

        declined = "the visibility of nodes kept changing";
        result = null;
        return null;
    }

    private static AccessibilityTree? TryPatchCore(AccessibilityTree old, Document doc, ChangeSet cs, RestyleResult restyle, HashSet<int>? zone, CancellationToken ct, out string? declined, out PatchResult? result, out List<int>? flipped)
    {
        result = null;
        flipped = null;
        PatchProfile? profile = old.Profile;
        if (profile is null || !profile.Patchable)
        {
            declined = "the page has aria-owns, a shadow tree, a positive tabindex, a base URL or a name that used counters";
            return null;
        }

        Document oldDoc = old.Document;
        int newCount = doc.NodeCount;

        bool structural = zone is not null || cs.Added.Count != 0 || cs.Removed.Count != 0 || oldDoc.NodeCount != newCount;
        bool domStructural = cs.Added.Count != 0 || cs.Removed.Count != 0 || oldDoc.NodeCount != newCount;
        foreach (NodeChange c in cs.Changed)
        {
            if ((c.Changes & (NodeChanges.Children | NodeChanges.Parent)) != 0 || c.Node.Index != c.Old.Index)
            {
                structural = true;
                domStructural = true;
            }
        }

        if (profile.HasOwns && domStructural)
        {
            declined = "the page has aria-owns and the edit changes its structure";
            return null;
        }

        // How the nodes of the old document became those of the new one.
        int[]? oldToNew = null;
        int[]? newToOld = null;
        if (structural)
        {
            oldToNew = new int[oldDoc.NodeCount];
            newToOld = new int[newCount];
            Array.Fill(newToOld, -1);
            for (int o = 0; o < oldToNew.Length; o++)
            {
                Node m = cs.MapToNew(oldDoc.GetNode(o));
                int n = m.IsNull ? -1 : m.Index;
                oldToNew[o] = n;
                if (n >= 0)
                {
                    if (newToOld[n] >= 0)
                    {
                        declined = "text nodes were merged";
                        return null;
                    }

                    newToOld[n] = o;
                }
            }
        }

        int OldOf(int n) => newToOld is null ? n : newToOld[n];
        int NewOf(int o) => oldToNew is null ? o : oldToNew[o];

        var touched = new SortedSet<int>();
        var attributeChanged = new HashSet<int>();
        var movedRoots = new List<int>();
        foreach (NodeChange c in cs.Changed)
        {
            touched.Add(c.Node.Index);
            if ((c.Changes & NodeChanges.Attributes) != 0)
            {
                attributeChanged.Add(c.Node.Index);
            }

            if ((c.Changes & NodeChanges.Parent) != 0)
            {
                movedRoots.Add(c.Node.Index);
            }
        }

        foreach (int r in restyle.RestyledElements)
        {
            touched.Add(r);
        }

        if (zone is not null)
        {
            touched.UnionWith(zone);
        }

        // An attribute that reaches the descendants (whether they are shown, whether they are disabled) reads them again.
        foreach (int d in attributeChanged)
        {
            Node n = doc.GetNode(d);
            Node o = oldDoc.GetNode(OldOf(d));
            if (n.IsElement && n.Namespace == ElementNamespace.Html
                && (AttributeDiffers(o, n, "open") || AttributeDiffers(o, n, "disabled") || AttributeDiffers(o, n, "aria-disabled") || AttributeDiffers(o, n, "hidden")))
            {
                for (Node x = n.NextInDocumentOrder(n); !x.IsNull; x = x.NextInDocumentOrder(n))
                {
                    touched.Add(x.Index);
                    if (touched.Count > MaxPatchNodes)
                    {
                        declined = "the edit touched too many nodes";
                        return null;
                    }
                }
            }
        }

        // Nodes with no counterpart in the old document are new.
        var added = new List<int>();
        if (structural)
        {
            for (int n = 1; n < newCount; n++)
            {
                if (newToOld![n] < 0)
                {
                    added.Add(n);
                    touched.Add(n);
                }
            }
        }

        if (touched.Count > MaxPatchNodes)
        {
            declined = "the edit touched too many nodes";
            return null;
        }

        if (domStructural)
        {
            // What a child of these elements is depends on its siblings (the first legend of a disabled fieldset, the first summary of a details, which
            // option a select shows, which radio buttons form a group), which the patch does not follow when children come, go or move.
            string? sensitive = null;
            void Check(Document d, int index)
            {
                Node n = d.GetNode(index);
                if (n.IsElement && n.Namespace == ElementNamespace.Html && n.LocalName == "input" && HtmlSemantics.GetInputType(n) == HtmlInputType.Radio)
                {
                    sensitive ??= "a radio button was added, removed or moved";
                }

                Node p = n.Parent;
                if (p.IsElement && p.Namespace == ElementNamespace.Html && p.LocalName is "fieldset" or "details" or "select" or "optgroup" or "datalist")
                {
                    sensitive ??= "a child of <" + p.LocalName + "> was added, removed or moved";
                }
            }

            foreach (int d in added)
            {
                Check(doc, d);
            }

            foreach (int m in movedRoots)
            {
                Check(doc, m);
                Check(oldDoc, OldOf(m));
            }

            for (int o = 1; o < oldToNew!.Length && sensitive is null; o++)
            {
                if (oldToNew[o] < 0)
                {
                    Check(oldDoc, o);
                }
            }

            if (sensitive is not null)
            {
                declined = sensitive;
                return null;
            }
        }

        // A moved subtree is read again whole: what it inherits comes from its new place.
        foreach (int m in movedRoots)
        {
            Node root = doc.GetNode(m);
            for (Node d = root.NextInDocumentOrder(root); !d.IsNull; d = d.NextInDocumentOrder(root))
            {
                touched.Add(d.Index);
                if (touched.Count > MaxPatchNodes)
                {
                    declined = "the edit touched too many nodes";
                    return null;
                }
            }
        }

        // The children of a restyled element are read again: what a child inherits (a text's transform, content-visibility) comes from its parent.
        var restyledKids = new List<int>();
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

                restyledKids.Add(c.Index);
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
            Node o = oldDoc.GetNode(OldOf(d));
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

        foreach (int d in added)
        {
            Node n = doc.GetNode(d);
            if (!n.IsElement)
            {
                continue;
            }

            if (n.HasAttribute("aria-owns"))
            {
                declined = "an added element has aria-owns";
                return null;
            }

            foreach (string attribute in oldRefs.FollowedAttributes)
            {
                foreach (string t in oldRefs.Tokens(n.GetAttribute(attribute)))
                {
                    edits.Add((t, d, true));
                }
            }
        }

        DependencyIndex refs;
        if (structural)
        {
            refs = oldRefs.Remap(oldToNew!);
            refs.ApplyInPlace(edits);
        }
        else
        {
            refs = oldRefs.Derive(edits);
        }

        // Everything that reads a touched node, and what reads that: the parents (a name reads contents), the elements that refer to its
        // ID before and after, a label's control and the controls in a label.
        var dirty = new HashSet<int>();
        var queue = new Queue<int>();
        var deps = new List<int>();
        long work = 0;
        long budget = 200_000;
        void Mark(int i)
        {
            if (i > 0 && i < newCount && dirty.Add(i))
            {
                queue.Enqueue(i);
            }
        }

        foreach (int t in touched)
        {
            Mark(t);
            int o = OldOf(t);
            if (o >= 0)
            {
                deps.Clear();
                oldRefs.Dependents(oldDoc, o, deps, ref work);
                foreach (int x in deps)
                {
                    Mark(NewOf(x));
                }
            }
        }

        if (structural)
        {
            // What read a node that is gone, and the parent it left.
            for (int o = 1; o < oldToNew!.Length; o++)
            {
                if (oldToNew[o] < 0 && oldDoc.GetNode(o).Kind is NodeKind.Element or NodeKind.Text)
                {
                    deps.Clear();
                    oldRefs.Dependents(oldDoc, o, deps, ref work);
                    foreach (int x in deps)
                    {
                        Mark(NewOf(x));
                    }
                }
            }
        }

        if (structural)
        {
            // A text node's name reads whether it has a neighbour (a trailing space is kept only before one), so the neighbours of what came,
            // went or moved are read again.
            void Neighbours(Node x, bool old)
            {
                foreach (Node s in new[] { x.FlatPreviousSibling, x.FlatNextSibling })
                {
                    if (!s.IsNull)
                    {
                        Mark(old ? NewOf(s.Index) : s.Index);
                    }
                }
            }

            foreach (int d in added)
            {
                Neighbours(doc.GetNode(d), false);
            }

            foreach (int d in movedRoots)
            {
                Neighbours(doc.GetNode(d), false);
                Neighbours(oldDoc.GetNode(OldOf(d)), true);
            }

            for (int o = 1; o < oldToNew!.Length; o++)
            {
                if (oldToNew[o] < 0)
                {
                    Neighbours(oldDoc.GetNode(o), true);
                }
            }
        }

        foreach (int d in attributeChanged)
        {
            Node n = doc.GetNode(d);
            Node o = oldDoc.GetNode(OldOf(d));
            if (!string.Equals(n.Id, o.Id, StringComparison.Ordinal))
            {
                if (profile.HasOwns)
                {
                    declined = "the page has aria-owns and an ID changed";
                    return null;
                }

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
                            Mark(NewOf(before.Index));
                        }
                    }
                }
            }
        }

        foreach (int d in added)
        {
            if (doc.GetNode(d) is { IsElement: true } n && n.Id is { Length: > 0 } id)
            {
                // A new element may take over an ID from the one that held it.
                Node holder = doc.GetElementById(id);
                if (!holder.IsNull)
                {
                    Mark(holder.Index);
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
                if (!dirty.Contains(p) && (OldOf(p) < 0 || !SameGeneratedText(old.Styles, oldDoc.GetNode(OldOf(p)), restyle.Styles, doc.GetNode(p))))
                {
                    declined = "a pseudo-element style differs on an element the edit did not reach";
                    return null;
                }
            }
        }

        var all = new SortedSet<int>(dirty);
        var ids = new List<int>(all.Count);
        var elements = new List<int>();
        var fresh = new HashSet<int>(added);
        foreach (int d in all)
        {
            Node n = doc.GetNode(d);
            int od = OldOf(d);
            if (od >= 0 && n.Kind != oldDoc.GetNode(od).Kind)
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

                if (n.HasAttribute("autofocus") || (od >= 0 && oldDoc.GetNode(od).HasAttribute("autofocus")))
                {
                    declined = "the edit reaches an element with autofocus";
                    return null;
                }

                if (od >= 0 && attributeChanged.Contains(d) && !OnlyAllowedAttributesDiffer(oldDoc.GetNode(od), n))
                {
                    declined = "an attribute the patch does not follow changed on <" + n.LocalName + ">";
                    return null;
                }

                if (od >= 0 && attributeChanged.Contains(d) && n.LocalName == "input" && HtmlSemantics.GetInputType(n) == HtmlInputType.Radio
                    && (AttributeDiffers(oldDoc.GetNode(od), n, "checked") || AttributeDiffers(oldDoc.GetNode(od), n, "required")))
                {
                    declined = "a radio button's checked or required changed, which its group reads";
                    return null;
                }

                if (od >= 0 && attributeChanged.Contains(d) && n.LocalName is "fieldset" or "optgroup" && AttributeDiffers(oldDoc.GetNode(od), n, "disabled"))
                {
                    declined = "a group's disabled changed, which its members read";
                    return null;
                }

                elements.Add(d);
            }

            ids.Add(d);
        }

        // The maps of the new document: those of the old one, with the nodes that were read again worked out again.
        HiddenMap hidden = structural ? old.HiddenMap.Remap(doc, newToOld!, oldToNew!) : old.HiddenMap.CloneFor(doc);
        var movedSubtree = new HashSet<int>(movedRoots);
        foreach (int m in movedRoots)
        {
            Node root = doc.GetNode(m);
            for (Node d = root.NextInDocumentOrder(root); !d.IsNull; d = d.NextInDocumentOrder(root))
            {
                movedSubtree.Add(d.Index);
            }
        }

        var flips = new List<int>();
        foreach (int d in ids)
        {
            bool changed = hidden.Revisit(doc.GetNode(d), restyle.Styles);
            if (changed && !fresh.Contains(d) && !movedSubtree.Contains(d) && zone?.Contains(d) != true)
            {
                flips.Add(d);
            }
        }

        foreach (int c in restyledKids)
        {
            if (!dirty.Contains(c) && hidden.Revisit(doc.GetNode(c), restyle.Styles) && zone?.Contains(c) != true)
            {
                flips.Add(c);
            }
        }

        if (flips.Count > 0 && profile.HasOwns)
        {
            declined = "the page has aria-owns and the edit shows or hides nodes";
            return null;
        }

        if (flips.Count > 0)
        {
            flipped = flips;
            declined = "the hidden status of a node changed";
            return null;
        }

        Selectors.FormStateOverrides? formState = restyle.Styles.Context.HasFormState ? restyle.Styles.Context.FormState : null;
        RoleMap seedRoles = structural ? old.Roles.Remap(doc, newToOld!) : old.Roles.WithDocument(doc);
        OwnsMap owns = structural ? OwnsMap.Empty(newCount) : old.OwnsMap;

        // The roles that depend on a name (a section, a form) ask for one: answered from the names of this document under the earlier roles,
        // as the first pass of a whole build answers from roles that do not yet depend on a name.
        NameComputer? probe = null;
        RoleMap roles = RoleComputer.Reprocess(seedRoles, doc, formState, elements, n =>
        {
            probe ??= new NameComputer(doc, restyle.Styles, hidden, seedRoles, owns, old.Options, new CounterResolver(doc, restyle.Styles, hidden), ct, c => PatchLabels(doc, refs, c)) { HoldsNames = false };
            return !probe.ComputeName(n).IsEmpty;
        }, ct);

        foreach (int d in elements)
        {
            if (roles[doc.GetNode(d)].Role is { } r && PatchForbiddenRoles.Contains(r.Name))
            {
                declined = "the edit reaches a node with the role " + r.Name + ", which the patch leaves to a rebuild";
                return null;
            }
        }

        Chunked<AxNode?> slots = structural ? old.RemapSlots(newToOld!, newCount) : old.ShareSlots();
        var tree = new AccessibilityTree(doc, restyle.Styles, old.Options, hidden, roles, owns, slots);
        tree.SetPrevious(old, oldToNew, newToOld);
        tree.OrderStale = old.OrderStale || structural;
        var b = new TreeBuilder(doc, restyle.Styles, old.Options, null, ct)
        {
            _hidden = hidden,
            _owns = owns,
            _roles = roles,
            _tree = tree,
            _patching = true,
        };
        b._counters = new CounterResolver(doc, restyle.Styles, hidden);
        // The names that are replaced stay counted, so a patch reaches the total no later than a whole build, and then one is made.
        b._names = new NameComputer(doc, restyle.Styles, hidden, roles, owns, old.Options, b._counters, ct, c => PatchLabels(doc, refs, c)) { TotalLength = old.NameLength };

        var res = new PatchResult { Old = old, New = tree, OldToNew = oldToNew, NewToOld = newToOld };
        AxNode root0 = new(tree, 0, AxNodeKind.Document, doc.Root) { LazyChildren = true };
        tree.Register(doc.Root, root0);
        tree.Root = root0;
        b.ComputeDocument(root0);
        res.Pairs.Add((old.Root, root0));
        res.Computed.Add(root0);

        // Every node that is read again gets its object first, so the nodes that name each other find the new ones.
        var created = new List<(AxNode? Old, AxNode New)>(ids.Count);
        int createdElements = 0;
        int goneElements = 0;
        foreach (int d in ids)
        {
            Node n = doc.GetNode(d);
            int od = OldOf(d);
            AxNode? o = od >= 0 ? old.FindByIndex(od) : null;
            bool exists = !hidden.NotRendered(d) && !InsideLeafControl(n) && (n.IsElement || b.KeepText(n));
            if (od >= 0 && exists != (o is not null))
            {
                if (zone?.Contains(d) != true)
                {
                    declined = "a node appeared or disappeared";
                    return null;
                }

                if (!exists)
                {
                    // Shown no more: the node is gone from the tree, as if it had been removed.
                    res.Removed.Add(o!);
                    tree.Unregister(d);
                    if (n.IsElement)
                    {
                        goneElements++;
                    }
                }
            }

            if (!exists)
            {
                continue;
            }

            var a = new AxNode(tree, o?.IdRaw ?? 0, n.IsElement ? AxNodeKind.Element : AxNodeKind.Text, n) { LazyChildren = true, LazyParent = true };
            a.OrderStale = tree.OrderStale;
            tree.Register(n, a);
            created.Add((o, a));
            res.Computed.Add(a);
            if (o is not null && movedSubtree.Contains(d) && movedRoots.Contains(d))
            {
                res.MovedRoots.Add(a);
            }
            if (o is null)
            {
                res.Added.Add(a);
            }

            if (o is null && n.IsElement)
            {
                createdElements++;
            }
        }

        bool orderFlipped = false;

        // Parents come before their children, so a node reads its parent's computed values.
        foreach ((AxNode? _, AxNode a) in created)
        {
            if (a.Kind == AxNodeKind.Element)
            {
                b.ComputeElement(a);
            }
            else
            {
                b.ComputeText(a);
            }
        }

        // A label that holds only text and labels a check box or radio button is ignored, as in a whole build; its text is among the nodes read
        // again, because a label's contents are read again with it.
        b.ResolveLabelForPatched(created);
        foreach ((AxNode? o, AxNode a) in created)
        {
            if (!PatchHolds(o, a, ref orderFlipped, out declined))
            {
                return null;
            }
        }

        if (orderFlipped && !tree.OrderStale)
        {
            tree.OrderStale = true;
            foreach ((AxNode? _, AxNode a) in created)
            {
                a.OrderStale = true;
            }
        }

        if (b._counters.Walked || b._names.LimitReached)
        {
            declined = "a name used counters or reached its work limit";
            return null;
        }

        tree.NameLength = b._names.TotalLength;

        // What reads the neighbours is worked out once every node that is read again is in place.
        foreach ((AxNode? _, AxNode a) in created)
        {
            b.FinishPatched(a);
        }

        foreach ((AxNode? o, AxNode a) in created)
        {
            if (o is not null)
            {
                res.Pairs.Add((o, a));
            }
        }

        // The nodes that are gone, from the old tree.
        int removedElements = 0;
        if (structural)
        {
            for (int o = 1; o < oldToNew!.Length; o++)
            {
                if (oldToNew[o] < 0 && old.FindByIndex(o) is { } gone)
                {
                    res.Removed.Add(gone);
                    if (gone.Kind == AxNodeKind.Element)
                    {
                        removedElements++;
                    }
                }
            }

            b.FixSets(res, old);
            FixGrids(res);
        }

        tree.AttachPositions(res.Computed);
        int depth = profile.Depth + 1;
        tree.Profile = new PatchProfile { Patchable = true, HasLabels = profile.HasLabels, HasOwns = profile.HasOwns, ElementCount = profile.ElementCount + createdElements - removedElements - goneElements, Depth = depth >= MaxPatchDepth ? 0 : depth, Refs = refs };
        if (depth >= MaxPatchDepth)
        {
            tree.Flatten();
        }

        res.Structural = structural;
        result = res;
        tree.UpdateInfo = new TreeUpdateInfo(true, null, tree.Profile.ElementCount, res.Pairs.Count + res.Added.Count, Math.Max(0, tree.Profile.ElementCount - res.Pairs.Count - res.Added.Count)) { Patched = true };
        declined = null;
        return tree;
    }

    /// <summary>
    /// After nodes were added, removed or moved: notes every set (list items, options, tabs, articles of a feed) that gained or lost a member. Its
    /// members' positions and sizes are worked out when first read, as a whole build works them out, and an edit that only renumbers them reports
    /// no change for them.
    /// </summary>
    private void FixSets(PatchResult res, AccessibilityTree old)
    {
        var groups = new Dictionary<(int Container, string Family), AxNode?>();
        void Add(AxNode member, AxNode? container)
        {
            if (member.Kind == AxNodeKind.Element && !member.IsIgnored && SetFamily(member.Role) is { } family)
            {
                groups.TryAdd((container?.DomNode.Index ?? -1, family), container);
            }
        }

        foreach (AxNode a in res.Added)
        {
            foreach (string family in SetFamilies)
            {
                Add(a, ContainerOf(a, family));
            }
        }

        foreach ((AxNode? o, AxNode a) in res.Pairs)
        {
            if (o is not null && o.Parent is { } op && a.Parent is { } np && !ReferenceEquals(res.Forward(op), np))
            {
                // Moved: the set it joined and the set it left.
                foreach (string family in SetFamilies)
                {
                    Add(a, ContainerOf(a, family));
                    if (res.Forward(ContainerOfOld(o, family)) is { } left)
                    {
                        Add(a, left);
                    }
                }
            }
        }

        foreach (AxNode m in res.MovedRoots)
        {
            // A move inside one parent still changes the order of the set, and a move between parents changes two sets.
            foreach (string family in SetFamilies)
            {
                Add(m, ContainerOf(m, family));
                if (res.Backward(m) is { } before && res.Forward(ContainerOfOld(before, family)) is { } left)
                {
                    Add(m, left);
                }
            }
        }

        foreach (AxNode g in res.Removed)
        {
            foreach (string family in SetFamilies)
            {
                if (g.Kind == AxNodeKind.Element && !g.IsIgnored && SetFamily(g.Role) == family)
                {
                    AxNode? oldContainer = ContainerOfOld(g, family);
                    AxNode? now = oldContainer is null ? null : res.Forward(oldContainer);
                    if (oldContainer is null || now is not null)
                    {
                        groups.TryAdd((now?.DomNode.Index ?? -1, family), now);
                    }
                }
            }
        }

        // Which sets changed members is all that is worked out here: each member's position and size are worked out the first time one is read
        // (AccessibilityTree.SettlePositions), so renumbering a long list costs nothing until someone asks for a number.
        _tree.TouchedSets = [.. groups.Keys];
    }

    /// <summary>
    /// After nodes were added, removed or moved: notes every table the edit reached, as it was or as it is. The positions of its rows and cells are
    /// worked out over that table only, when first read (<see cref="AccessibilityTree.SettlePositions"/>).
    /// </summary>
    private static void FixGrids(PatchResult res)
    {
        var tables = new HashSet<AxNode>();
        void AddTable(AxNode? from)
        {
            for (AxNode? p = from; p is not null; p = p.Parent)
            {
                if (p.Kind == AxNodeKind.Element && !p.IsIgnored && p.Role is "table" or "grid" or "treegrid")
                {
                    tables.Add(p);
                    return;
                }
            }
        }

        static bool Counts(AxNode n) => n.Kind == AxNodeKind.Element && (GridFamily(n.Role) || n.IsIgnored || n.Role is "generic" or "none");

        foreach (AxNode a in res.Computed)
        {
            if (Counts(a))
            {
                AddTable(a);
            }
        }

        foreach (AxNode g in res.Removed)
        {
            if (Counts(g))
            {
                for (AxNode? p = g.Parent; p is not null; p = p.Parent)
                {
                    if (p.Kind == AxNodeKind.Element && !p.IsIgnored && p.Role is "table" or "grid" or "treegrid")
                    {
                        AddTable(res.Forward(p));
                        break;
                    }
                }
            }
        }

        foreach (AxNode m in res.MovedRoots)
        {
            if (res.Backward(m) is { } before)
            {
                for (AxNode? p = before.Parent; p is not null; p = p.Parent)
                {
                    if (p.Kind == AxNodeKind.Element && !p.IsIgnored && p.Role is "table" or "grid" or "treegrid")
                    {
                        AddTable(res.Forward(p));
                        break;
                    }
                }
            }
        }

        var touched = new HashSet<int>();
        foreach (AxNode table in tables)
        {
            touched.Add(table.DomNode.Index);
        }

        res.New.TouchedTables = touched;
    }

    private static bool AttributeDiffers(Node a, Node b, string name) => !string.Equals(a.GetAttribute(name), b.GetAttribute(name), StringComparison.Ordinal);

    private static readonly string[] SetFamilies = ["listitem", "menuitem", "option", "radio", "tab", "treeitem", "article"];

    /// <summary>True for a node below a <c>textarea</c> or <c>option</c>, whose contents get no nodes of their own.</summary>
    private static bool InsideLeafControl(Node n)
    {
        for (Node a = n.FlatParent; a.IsElement; a = a.FlatParent)
        {
            if (IsLeafControl(a))
            {
                return true;
            }
        }

        return false;
    }

    internal static bool GridFamily(string role) => role is "table" or "grid" or "treegrid" or "row" or "rowgroup" or "cell" or "gridcell" or "columnheader" or "rowheader";

    internal static AxNode? ContainerOf(AxNode n, string family)
    {
        AxNode? p = n.Parent;
        while (p is not null && (p.IsIgnored || p.Role is "generic" or "none" || (p.Role == "group" && family is "treeitem" or "menuitem")))
        {
            p = p.Parent;
        }

        return p;
    }

    private static AxNode? ContainerOfOld(AxNode n, string family) => ContainerOf(n, family);

    /// <summary>The members of one set under a container: the nodes reached through ignored, generic and presentational nodes that carry the family's role.</summary>
    internal static void Members(AxNode container, string family, List<AxNode> into)
    {
        var stack = new Stack<AxNode>();
        IReadOnlyList<AxNode> kids = container.Children;
        for (int i = kids.Count - 1; i >= 0; i--)
        {
            stack.Push(kids[i]);
        }

        while (stack.Count > 0)
        {
            AxNode x = stack.Pop();
            if (x.Kind != AxNodeKind.Element)
            {
                continue;
            }

            if (!x.IsIgnored && SetFamily(x.Role) == family)
            {
                if (!(family == "article" && x.Parent?.Role != "feed"))
                {
                    into.Add(x);
                }

                continue;
            }

            if (x.IsIgnored || x.Role is "generic" or "none" || (x.Role == "group" && family is "treeitem" or "menuitem"))
            {
                IReadOnlyList<AxNode> ch = x.Children;
                for (int i = ch.Count - 1; i >= 0; i--)
                {
                    stack.Push(ch[i]);
                }
            }
        }
    }

    /// <summary>
    /// Whether a name would read the same of an element's <c>::before</c> and <c>::after</c> in both styles: which of them give text, whether
    /// each is set apart by spaces, and the content items read (the alternative text when there is any). What an <c>attr()</c> item gives is
    /// not compared, since an element whose attributes changed is read again anyway.
    /// </summary>
    private static bool SameGeneratedText(DocumentStyles before, Node was, DocumentStyles after, Node now)
    {
        for (PseudoElementKind kind = PseudoElementKind.Before; ; kind = PseudoElementKind.After)
        {
            ComputedStyle? a = NameComputer.TextBox(before, was, kind);
            ComputedStyle? b = NameComputer.TextBox(after, now, kind);
            if (a is null || b is null)
            {
                if (a != b)
                {
                    return false;
                }
            }
            else if (NameComputer.SetsApart(a) != NameComputer.SetsApart(b) || !NameComputer.TextItems(a.Content!).SequenceEqual(NameComputer.TextItems(b.Content!)))
            {
                return false;
            }

            if (kind == PseudoElementKind.After)
            {
                return true;
            }
        }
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
    private static bool PatchHolds(AxNode? o, AxNode a, ref bool orderFlipped, out string? declined)
    {
        declined = null;
        if (a.Kind == AxNodeKind.Element)
        {
            if (a.FocusRaw.TabIndex is > 0 || o?.FocusRaw.TabIndex is > 0)
            {
                declined = "a node has a positive tabindex";
                return false;
            }

            bool inOrder = a.FocusRaw.IsFocusable && a.FocusRaw.TabIndex is null or 0;
            if (o is null)
            {
                // A new node: its place in the order is worked out when the order is first read; until then only whether it has one is kept.
                a.Focus = a.FocusRaw with { SequentialIndex = inOrder ? 0 : -1 };
                return true;
            }

            if (inOrder != o.FocusRaw.SequentialIndex >= 0)
            {
                // The node joined or left the sequential focus order: the numbers of those after it are worked out when the order is first read.
                orderFlipped = true;
                a.Focus = a.FocusRaw with { SequentialIndex = inOrder ? 0 : -1 };
            }
            else
            {
                a.Focus = a.FocusRaw with { SequentialIndex = o.FocusRaw.SequentialIndex };
            }

            a.IsAutofocus = o.IsAutofocus;
            if (GridFamily(a.Role) || GridFamily(o.Role) || (a.IsIgnored == false && SetFamily(a.Role) is not null))
            {
                // Positions are counted over the rows, cells and members of a set or table, which an edit that changed no structure left as they
                // were; a value an author gave is the node's own and was read again. Carried as they stand, with the earlier node's pending state.
                a.States.CarryPositions(o.States);
            }
        }

        if (o is null)
        {
            return true;
        }

        if (a.Role != o.Role || a.InternalRole != o.InternalRole || a.IsIgnored != o.IsIgnored || !ReferenceEquals(a.AriaRole, o.AriaRole) || a.RoleOrigin != o.RoleOrigin
            || a.Hidden.Reasons != o.Hidden.Reasons)
        {
            declined = "the role or the ignored status of a node changed";
            return false;
        }

        return true;
    }

    /// <summary>The label pass of a whole build (<see cref="ResolveLabelFor"/>) for the nodes a patch computed again.</summary>
    private void ResolveLabelForPatched(List<(AxNode? Old, AxNode New)> created)
    {
        foreach ((AxNode? _, AxNode n) in created)
        {
            if (n.Kind != AxNodeKind.Element || n.IsIgnored || n.Role is not ("checkbox" or "radio") || n.NativeLabels.Count == 0 || n.DomNode.LocalName != "input")
            {
                continue;
            }

            foreach (Node label in n.NativeLabels)
            {
                if (_tree.FindByIndex(label.Index) is not { } l || !ReferenceEquals(l.Tree, _tree) || l.IsIgnored || l.InternalRole != "LabelText" || !HoldsOnlyText(l, n))
                {
                    continue;
                }

                l.IsIgnored = true;
                l.IgnoredReasons = ["labelFor"];
                foreach (AxNode c in l.Children)
                {
                    if (c == n)
                    {
                        continue;
                    }

                    c.IsIgnored = true;
                    c.IgnoredReasons = ["presentationalRole"];
                }
            }
        }
    }

    /// <summary>The passes of a whole build that read neighbours, for one node: the level in lists, and the findings about context, owned elements and names.</summary>
    private void FinishPatched(AxNode n)
    {
        if (n.Kind != AxNodeKind.Element)
        {
            return;
        }

        if (!n.FocusRaw.IsFocusable && n.Role == "option" && n.DomNode.Namespace == ElementNamespace.Html && n.DomNode.LocalName == "option"
            && !FormReads.Disabled(n.DomNode, _stateHelpers.Form) && !n.IsIgnored && n.Parent is { } optionParent && optionParent.Role is "combobox" or "listbox" or "group" or "MenuListPopup")
        {
            // Chromium reports the options of a select as focusable although they are not stops in the sequential order.
            n.Focus = n.FocusRaw with { IsFocusable = true };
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
        var stack = new Stack<Node>();
        PushChildrenOf(stack, node.DomNode);
        while (stack.Count > 0)
        {
            Node cur = stack.Pop();
            if (_tree.FindByIndex(cur.Index) is { } a)
            {
                if (a.AriaRole is { } r && roles.Contains(r.Name))
                {
                    return true;
                }

                PushChildrenOf(stack, cur);
            }
        }

        return false;
    }

    // The children of a node as the tree has them: the DOM children that no other element owns, and the elements it owns.
    private void PushChildrenOf(Stack<Node> stack, Node parent)
    {
        for (Node c = parent.FlatLastChild; !c.IsNull; c = c.FlatPreviousSibling)
        {
            if (!c.IsElement || _owns.OwnerOf(c.Index) < 0)
            {
                stack.Push(c);
            }
        }

        if (parent.IsElement && _owns.OwnedBy(parent.Index) is { } owned)
        {
            foreach (int i in owned)
            {
                stack.Push(_doc.GetNode(i));
            }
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
