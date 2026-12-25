using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

public class MutableShadowTests
{
    private static MutableDocument Doc(string html = "<!doctype html><body><div id=h><p id=a slot=x>a</p><b id=b>b</b>t</div>") => MutableDocument.Parse(html);

    private static MutableNode Q(MutableDocument d, string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            var kids = n.Children.ToList();
            if (n.IsShadowHost)
            {
                kids.Insert(0, n.ShadowRoot);
            }

            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        return default;
    }

    private static MutableNode El(MutableDocument d, string tag, params (string, string)[] attrs)
    {
        MutableNode e = d.CreateElement(tag);
        foreach ((string n, string v) in attrs)
        {
            e.SetAttribute(n, v);
        }

        return e;
    }

    private static string Ids(IEnumerable<MutableNode> nodes) => string.Join(" ", nodes.Select(n => n.Kind == NodeKind.Element ? (n.GetAttribute("id") ?? n.LocalName) : "#" + n.Data));

    [Fact]
    public void AttachShadow_makes_an_empty_root_and_slots_take_the_light_children()
    {
        MutableDocument d = Doc();
        MutableNode h = Q(d, "h");
        MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { DelegatesFocus = true, Clonable = true });
        Assert.True(root.IsShadowRoot);
        Assert.Equal(h, root.Host);
        Assert.Equal(root, h.ShadowRoot);
        Assert.Equal(ShadowRootMode.Closed, root.ShadowRootMode);
        Assert.True(root.DelegatesFocus && root.Clonable && !root.Serializable && !root.IsDeclarativeShadowRoot);
        Assert.True(root.Parent.IsNull);
        Assert.True(h.IsConnected && root.IsConnected);

        MutableNode named = El(d, "slot", ("id", "sx"), ("name", "x"));
        MutableNode dflt = El(d, "slot", ("id", "sd"));
        root.AppendChild(named);
        root.AppendChild(dflt);
        Assert.Equal("a", Ids(named.GetAssignedNodes()));
        Assert.Equal("b #t", Ids(dflt.GetAssignedNodes()));
        Assert.Equal(named, Q(d, "a").AssignedSlot);
        Assert.Equal(root, named.ContainingShadowRoot);
        Assert.Equal(d.Root, named.GetRootNode(true));
        Assert.Equal(root, named.GetRootNode());

        // The snapshot agrees with the live assignment.
        DocumentCommit c = d.Commit();
        Node sh = c.Snapshot.Document.Root.QuerySelector("#h");
        Assert.True(sh.IsShadowHost);
        Assert.Equal("slot", sh.ShadowRoot.FirstChild.LocalName);
        Node sa = c.Snapshot.ToNode(Q(d, "a"));
        Assert.Equal(c.Snapshot.ToNode(named), sa.AssignedSlot);
        Assert.Equal(ShadowRootMode.Closed, sh.ShadowRoot.ShadowRootMode);
        Assert.Contains(root, c.Changes.ShadowRootsAttached);
        Assert.Contains(h, c.Changes.FlatChildrenChanged);
        Assert.Contains(named, c.Changes.SlotsChanged);
        Assert.Contains(dflt, c.Changes.SlotsChanged);
        Assert.False(c.Changes.IsEmpty);
    }

    [Fact]
    public void AttachShadow_refuses_what_the_dom_refuses()
    {
        MutableDocument d = Doc("<!doctype html><body><a id=a></a><div id=d></div><my-el id=m></my-el><x-dis id=x></x-dis><svg id=s></svg>");
        d.CustomElementDisablesShadow = n => n == "x-dis";
        foreach (string id in new[] { "a", "s", "x" })
        {
            DomException ex = Assert.Throws<DomException>(() => Q(d, id).AttachShadow(new ShadowRootInit(ShadowRootMode.Open)));
            Assert.Equal(DomExceptionKind.NotSupportedError, ex.Kind);
        }

        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => d.Root.AttachShadow(new ShadowRootInit(ShadowRootMode.Open))).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => d.CreateTextNode("x").AttachShadow(new ShadowRootInit(ShadowRootMode.Open))).Kind);
        Assert.True(Q(d, "m").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).IsShadowRoot);
        MutableNode dd = Q(d, "d");
        dd.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => dd.AttachShadow(new ShadowRootInit(ShadowRootMode.Open))).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => dd.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed))).Kind);
    }

    [Fact]
    public void A_declarative_root_is_replaced_when_the_mode_matches_and_refused_when_it_does_not()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h><template shadowrootmode=open><p>old</p></template>light</div><div id=k><template shadowrootmode=open><p>old</p></template></div>");
        MutableNode h = Q(d, "h");
        MutableNode first = h.ShadowRoot;
        Assert.True(first.IsDeclarativeShadowRoot);
        MutableNode again = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { Clonable = true });
        Assert.Equal(first, again);
        Assert.False(again.IsDeclarativeShadowRoot);
        Assert.True(again.FirstChild.IsNull);
        Assert.False(again.Clonable); // the existing root keeps its flags; only its children go
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open))).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => Q(d, "k").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed))).Kind);
    }

    [Fact]
    public void Assigning_a_node_of_another_host_signals_both_slots_and_slots_nothing()
    {
        MutableDocument d = Doc("<!doctype html><body><div id=hx></div><div id=hy></div>");
        MutableNode hx = Q(d, "hx");
        MutableNode hy = Q(d, "hy");
        MutableNode a = El(d, "slot", ("id", "a"));
        MutableNode b = El(d, "slot", ("id", "b"));
        hx.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual }).AppendChild(a);
        hy.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual }).AppendChild(b);
        MutableNode n = El(d, "div", ("id", "n"));
        hx.AppendChild(n);
        a.Assign(n);
        d.Commit();
        d.TakeSlotChanges();

        // n is not a child of hy, so b holds nothing; browsers still signal b (and a, which lost n).
        b.Assign(n);
        Assert.Equal([a, b], d.TakeSlotChanges());
        Assert.Empty(a.GetAssignedNodes());
        Assert.Empty(b.GetAssignedNodes());
        Assert.True(n.AssignedSlot.IsNull);

        // Assigning the same list again changes nothing.
        b.Assign(n);
        Assert.Empty(d.PendingSlotChanges);
    }

    [Fact]
    public void Inserting_and_removing_slottables_reassigns_and_signals()
    {
        MutableDocument d = Doc("<!doctype html><body><div id=h></div>");
        MutableNode h = Q(d, "h");
        MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode sx = El(d, "slot", ("id", "sx"), ("name", "x"));
        MutableNode sd = El(d, "slot", ("id", "sd"));
        root.AppendChild(sx);
        root.AppendChild(sd);
        d.Commit();
        d.TakeSlotChanges();

        MutableNode p = El(d, "p", ("id", "p"), ("slot", "x"));
        h.AppendChild(p);
        Assert.Equal(sx, p.AssignedSlot);
        Assert.Equal([sx], d.PendingSlotChanges);

        // The list holds a slot once however often it changes.
        MutableNode q = El(d, "i", ("id", "q"));
        h.AppendChild(q);
        h.AppendChild(d.CreateTextNode("tx"));
        Assert.Equal([sx, sd], d.TakeSlotChanges());
        Assert.Empty(d.PendingSlotChanges);
        Assert.Equal("q #tx", Ids(sd.GetAssignedNodes()));

        // The slot attribute moves a node between slots.
        q.SetAttribute("slot", "x");
        Assert.Equal(sx, q.AssignedSlot);
        Assert.Equal("p q", Ids(sx.GetAssignedNodes()));
        Assert.Equal("#tx", Ids(sd.GetAssignedNodes()));
        Assert.Equal([sd, sx], d.TakeSlotChanges()); // the slot it left first, then the one it joined
        q.RemoveAttribute("slot");
        Assert.Equal(sd, q.AssignedSlot);

        // A slot's name attribute rebuilds the assignment of the tree; an unchanged name signals nothing.
        d.TakeSlotChanges();
        sx.SetAttribute("name", "x");
        Assert.Empty(d.PendingSlotChanges);
        sx.SetAttribute("name", "zzz");
        Assert.True(p.AssignedSlot.IsNull);
        Assert.Equal([sx], d.TakeSlotChanges());

        // Removing a slottable.
        p.Remove();
        Assert.True(p.AssignedSlot.IsNull);
        h.RemoveChild(q);
        Assert.Equal("#tx", Ids(sd.GetAssignedNodes()));
        Assert.Contains(sd, d.TakeSlotChanges());
    }

    [Fact]
    public void An_empty_slot_signals_when_its_fallback_content_changes()
    {
        MutableDocument d = Doc("<!doctype html><body><div id=h></div>");
        MutableNode h = Q(d, "h");
        MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode s = El(d, "slot");
        root.AppendChild(s);
        d.Commit();
        d.TakeSlotChanges();
        s.AppendChild(El(d, "em"));
        Assert.Equal([s], d.TakeSlotChanges());
        s.FirstChild.Remove();
        Assert.Equal([s], d.TakeSlotChanges());
        DocumentCommit c = d.Commit();
        Assert.Contains(s, c.Changes.SlotsChanged);
        Assert.Contains(s, c.Changes.FlatChildrenChanged);
    }

    [Fact]
    public void An_earlier_slot_of_the_same_name_takes_the_nodes_and_removing_it_gives_them_back()
    {
        MutableDocument d = Doc("<!doctype html><body><div id=h><p id=p></p></div>");
        MutableNode h = Q(d, "h");
        MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode second = El(d, "slot", ("id", "s2"));
        root.AppendChild(second);
        MutableNode p = Q(d, "p");
        Assert.Equal(second, p.AssignedSlot);
        MutableNode wrapper = El(d, "div");
        MutableNode first = El(d, "slot", ("id", "s1"));
        wrapper.AppendChild(first);
        root.PrependChild(wrapper);
        Assert.Equal(first, p.AssignedSlot);
        Assert.Empty(second.GetAssignedNodes());
        wrapper.Remove();
        Assert.Equal(second, p.AssignedSlot);
        Assert.Empty(first.GetAssignedNodes());
        Assert.True(first.AssignedSlot.IsNull);
    }

    [Fact]
    public void Manual_assignment_follows_assign_and_the_parent_of_the_node()
    {
        MutableDocument d = Doc("<!doctype html><body><div id=h><p id=p1></p><p id=p2></p><u id=u></u></div><p id=out></p>");
        MutableNode h = Q(d, "h");
        MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        MutableNode s1 = El(d, "slot", ("id", "s1"));
        MutableNode s2 = El(d, "slot", ("id", "s2"));
        root.AppendChild(s1);
        root.AppendChild(s2);
        MutableNode p1 = Q(d, "p1");
        MutableNode p2 = Q(d, "p2");
        Assert.Empty(s1.GetAssignedNodes());
        s1.Assign(p2, p1, Q(d, "out"));
        Assert.Equal("p2 p1", Ids(s1.GetAssignedNodes()));
        Assert.Equal(s1, p1.AssignedSlot);
        Assert.True(Q(d, "out").AssignedSlot.IsNull);

        // Assigning a node to another slot takes it from the first.
        s2.Assign(p2);
        Assert.Equal("p1", Ids(s1.GetAssignedNodes()));
        Assert.Equal("p2", Ids(s2.GetAssignedNodes()));
        Assert.Equal(s2, p2.AssignedSlot);

        // Moving the node out of the host drops it; putting it back under the host gives it back to the slot that still holds it.
        p1.Remove();
        Assert.Empty(s1.GetAssignedNodes());
        h.AppendChild(p1);
        Assert.Equal("p1", Ids(s1.GetAssignedNodes()));
        s1.Assign();
        Assert.Empty(s1.GetAssignedNodes());
        Assert.True(p1.AssignedSlot.IsNull);

        // The snapshot carries manual assignments.
        s1.Assign(Q(d, "u"));
        DocumentCommit c = d.Commit();
        Node su = c.Snapshot.ToNode(Q(d, "u"));
        Assert.Equal(c.Snapshot.ToNode(s1), su.AssignedSlot);
        Assert.Equal(c.Snapshot.ToNode(s2), c.Snapshot.ToNode(p2).AssignedSlot);
        Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(() => h.Assign(p1)).Kind);
    }

    // A released node's number is used again: no assignment that named the old node may pass to the new one.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_released_node_leaves_no_manual_assignment_behind(bool shadow)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h><p id=p></p></div>");
        MutableNode h = Q(d, "h");
        MutableNode root = shadow ? h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual }) : h;
        MutableNode s1 = El(d, "slot", ("id", "s1"));
        root.AppendChild(s1);
        MutableNode p = Q(d, "p");
        s1.Assign(p);
        int number = p.Slot;
        p.Remove();
        d.Commit();
        d.Release(p);

        MutableNode taken = default;
        for (int i = 0; i < 8 && taken.IsNull; i++)
        {
            MutableNode e = El(d, "i");
            h.AppendChild(e);
            d.Commit();
            taken = e.Slot == number ? e : default;
        }

        Assert.False(taken.IsNull);
        root.AppendChild(El(d, "slot", ("id", "s2")));
        d.Commit();
        Assert.Empty(s1.GetAssignedNodes());
        Assert.True(taken.AssignedSlot.IsNull);
    }

    // The other end: a released slot leaves its nodes free of it.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_released_slot_leaves_no_manual_assignment_behind(bool shadow)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h><p id=p></p></div>");
        MutableNode h = Q(d, "h");
        MutableNode root = shadow ? h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual }) : h;
        MutableNode s1 = El(d, "slot", ("id", "s1"));
        root.AppendChild(s1);
        MutableNode p = Q(d, "p");
        s1.Assign(p);
        int number = s1.Slot;
        s1.Remove();
        d.Commit();
        d.Release(s1);

        MutableNode taken = default;
        for (int i = 0; i < 8 && taken.IsNull; i++)
        {
            MutableNode e = El(d, "slot");
            root.AppendChild(e);
            d.Commit();
            taken = e.Slot == number ? e : default;
        }

        Assert.False(taken.IsNull);
        Assert.Empty(taken.GetAssignedNodes());
        Assert.True(p.AssignedSlot.IsNull);
    }

    [Fact]
    public void Flattened_assigned_nodes_follow_nested_slots_live()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><outer-el id=o><u id=u slot=x></u></outer-el>");
        MutableNode o = Q(d, "o");
        MutableNode oroot = o.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode inner = El(d, "inner-el", ("id", "i"));
        oroot.AppendChild(inner);
        MutableNode iroot = inner.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode islot = El(d, "slot", ("id", "is"), ("name", "y"));
        iroot.AppendChild(islot);
        MutableNode oslot = El(d, "slot", ("id", "os"), ("name", "x"), ("slot", "y"));
        inner.AppendChild(oslot);
        Assert.Equal(islot, oslot.AssignedSlot);
        Assert.Equal("u", Ids(oslot.GetAssignedNodes()));
        Assert.Equal("os", Ids(islot.GetAssignedNodes()));
        Assert.Equal("u", Ids(islot.GetAssignedNodes(flatten: true)));
        Assert.Equal("u", Ids(islot.GetAssignedElements(flatten: true)));
        MutableNode fb = El(d, "b", ("id", "fb"));
        Q(d, "u").Remove();
        oslot.AppendChild(fb);
        Assert.Equal("fb", Ids(islot.GetAssignedNodes(flatten: true)));
    }

    [Fact]
    public void Live_assignment_equals_the_snapshot_after_random_edits()
    {
        var rng = new Random(12345);
        for (int round = 0; round < 40; round++)
        {
            MutableDocument d = Doc("<!doctype html><body><div id=h></div>");
            MutableNode h = Q(d, "h");
            bool manual = round % 5 == 0;
            MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = manual ? SlotAssignmentMode.Manual : SlotAssignmentMode.Named });
            var lights = new List<MutableNode>();
            var slots = new List<MutableNode>();
            var holders = new List<MutableNode> { root };
            string[] names = ["", "a", "b"];
            for (int step = 0; step < 60; step++)
            {
                switch (rng.Next(9))
                {
                    case 0:
                    case 1:
                        {
                            MutableNode n = rng.Next(4) == 0 ? d.CreateTextNode("t" + step) : El(d, "p", ("id", "n" + step), ("slot", names[rng.Next(3)]));
                            h.AppendChild(n);
                            lights.Add(n);
                            break;
                        }

                    case 2:
                        {
                            MutableNode s = El(d, "slot", ("id", "s" + step), ("name", names[rng.Next(3)]));
                            MutableNode into = holders[rng.Next(holders.Count)];
                            MutableNode before = into.FirstChild;
                            if (rng.Next(2) == 0 || before.IsNull)
                            {
                                into.AppendChild(s);
                            }
                            else
                            {
                                into.InsertBefore(s, before);
                            }

                            slots.Add(s);
                            break;
                        }

                    case 3:
                        {
                            MutableNode w = El(d, "div", ("id", "w" + step));
                            holders[rng.Next(holders.Count)].AppendChild(w);
                            holders.Add(w);
                            break;
                        }

                    case 4 when lights.Count > 0:
                        {
                            MutableNode n = lights[rng.Next(lights.Count)];
                            if (n.Kind == NodeKind.Element)
                            {
                                if (rng.Next(3) == 0)
                                {
                                    n.RemoveAttribute("slot");
                                }
                                else
                                {
                                    n.SetAttribute("slot", names[rng.Next(3)]);
                                }
                            }

                            break;
                        }

                    case 5 when slots.Count > 0:
                        {
                            MutableNode s = slots[rng.Next(slots.Count)];
                            if (rng.Next(3) == 0)
                            {
                                s.RemoveAttribute("name");
                            }
                            else
                            {
                                s.SetAttribute("name", names[rng.Next(3)]);
                            }

                            break;
                        }

                    case 6 when lights.Count > 0:
                        {
                            MutableNode n = lights[rng.Next(lights.Count)];
                            if (!n.Parent.IsNull)
                            {
                                n.Remove();
                            }
                            else
                            {
                                h.InsertBefore(n, h.FirstChild);
                            }

                            break;
                        }

                    case 7 when slots.Count > 0:
                        {
                            MutableNode s = slots[rng.Next(slots.Count)];
                            if (!s.Parent.IsNull)
                            {
                                s.Remove();
                            }
                            else
                            {
                                root.AppendChild(s);
                            }

                            break;
                        }

                    case 8 when manual && slots.Count > 0 && lights.Count > 0:
                        slots[rng.Next(slots.Count)].Assign(lights[rng.Next(lights.Count)], lights[rng.Next(lights.Count)]);
                        break;
                    default:
                        break;
                }
            }

            DocumentCommit c = d.Commit();
            WorkingSnapshot snap = c.Snapshot;
            foreach (MutableNode n in lights.Concat(slots))
            {
                Node sn = snap.ToNode(n);
                if (sn.IsNull)
                {
                    continue;
                }

                MutableNode expectedSlot = n.AssignedSlot;
                Assert.Equal(expectedSlot.IsNull ? default : snap.ToNode(expectedSlot), sn.AssignedSlot);
            }

            foreach (MutableNode s in slots)
            {
                Node sn = snap.ToNode(s);
                if (sn.IsNull)
                {
                    continue;
                }

                Assert.Equal(Ids(s.GetAssignedNodes()), string.Join(" ", sn.AssignedNodes().Select(x => x.Kind == NodeKind.Element ? x.GetAttribute("id") ?? x.LocalName : "#" + x.Data.ToString())));
                Assert.Equal(Ids(s.GetAssignedNodes(true)), string.Join(" ", sn.AssignedNodes(true).Select(x => x.Kind == NodeKind.Element ? x.GetAttribute("id") ?? x.LocalName : "#" + x.Data.ToString())));
            }
        }
    }

    [Fact]
    public void GetHtml_and_SetHtmlUnsafe_follow_the_spec_flags()
    {
        MutableDocument d = Doc("<!doctype html><body><div id=h></div>");
        MutableNode h = Q(d, "h");
        h.SetInnerHtml("<section id=s><template shadowrootmode=open shadowrootserializable><b>x</b></template>l</section>");
        Assert.False(Q(d, "s").IsShadowHost);
        Assert.Equal("template", Q(d, "s").FirstChild.LocalName);

        h.SetHtmlUnsafe("<section id=s><template shadowrootmode=open shadowrootserializable><b>x</b></template>l</section><template shadowrootmode=open>top</template>");
        MutableNode s = Q(d, "s");
        Assert.True(s.IsShadowHost);
        Assert.True(s.ShadowRoot.Serializable && s.ShadowRoot.IsDeclarativeShadowRoot);
        Assert.Equal("x", s.ShadowRoot.TextContent);
        Assert.Equal("<section id=\"s\">l</section><template shadowrootmode=\"open\">top</template>", h.GetHtml());
        Assert.Equal("<section id=\"s\"><template shadowrootmode=\"open\" shadowrootserializable=\"\"><b>x</b></template>l</section><template shadowrootmode=\"open\">top</template>", h.GetHtml(serializableShadowRoots: true));
        Assert.Equal("<b>x</b>", s.ShadowRoot.GetHtml());

        // Setting the HTML of a root parses it in its host's context.
        s.ShadowRoot.SetInnerHtml("<slot></slot><i>q</i>");
        Assert.Equal("slot", s.ShadowRoot.FirstChild.LocalName);
        Assert.Equal("l", Ids(s.ShadowRoot.FirstChild.GetAssignedNodes()).TrimStart('#'));
        DocumentCommit c = d.Commit();
        Assert.Equal(s.ShadowRoot.TextContent, c.Snapshot.ToNode(s).ShadowRoot.TextContent);
    }

    [Fact]
    public void Cloning_copies_clonable_roots_only()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=c><template shadowrootmode=open shadowrootclonable><i>in</i><slot></slot></template>light</div><div id=n><template shadowrootmode=open><i>in</i></template></div>");
        MutableNode c = Q(d, "c");
        MutableNode clone = d.CloneNode(c, deep: false);
        Assert.True(clone.IsShadowHost);
        Assert.True(clone.ShadowRoot.Clonable);
        Assert.True(clone.ShadowRoot.IsDeclarativeShadowRoot);
        Assert.Equal("in", clone.ShadowRoot.TextContent);
        Assert.True(clone.FirstChild.IsNull);
        MutableNode deep = d.CloneNode(c, deep: true);
        Assert.Equal("light", deep.TextContent);
        Assert.NotEqual(c.ShadowRoot, deep.ShadowRoot);
        Assert.False(d.CloneNode(Q(d, "n"), deep: true).IsShadowHost);

        // Inserted, the clone's slot takes the clone's light children.
        d.Root.LastChild.AppendChild(deep);
        MutableNode slot = deep.ShadowRoot.LastChild;
        Assert.True(slot.IsSlot);
        Assert.Equal("#light", Ids(slot.GetAssignedNodes()));
    }

    [Fact]
    public void Roots_survive_commits_and_snapshots_and_a_removed_host_takes_its_root_along()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h><template shadowrootmode=open><p id=in>x</p></template></div>");
        MutableNode h = Q(d, "h");
        MutableNode inner = Q(d, "in");
        WorkingSnapshot before = d.Commit().Snapshot;
        inner.SetAttribute("class", "k");
        inner.AppendChild(d.CreateTextNode("more"));
        DocumentCommit c = d.Commit();
        Assert.Contains(inner, c.Changes.Attributes.Select(a => a.Element));
        Assert.Contains(inner, c.Changes.FlatChildrenChanged);
        Assert.Equal("xmore", c.Snapshot.ToNode(h).ShadowRoot.TextContent);
        DocumentChanges since = d.ChangesSince(before);
        Assert.Contains(inner, since.FlatChildrenChanged);

        h.Remove();
        DocumentCommit gone = d.Commit();
        Assert.Contains(h, gone.Changes.Removed.Select(r => r.Node));
        Assert.False(h.IsConnected);
        Assert.False(inner.IsConnected);
        d.Release(h);
        d.Commit();
        Assert.True(h.IsStale);
    }

    private sealed class SlotLog : MutationHooks
    {
        public List<string> Log { get; } = [];

        public override void SlotChangeSteps(MutableNode slot) => Log.Add("slotchange:" + slot.GetAttribute("id"));

        public override void InsertionSteps(MutableNode inserted) => Log.Add("in:" + (inserted.Kind == NodeKind.Element ? inserted.GetAttribute("id") ?? inserted.LocalName : inserted.Kind.ToString()));

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => Log.Add("out:" + (removed.Kind == NodeKind.Element ? removed.GetAttribute("id") ?? removed.LocalName : removed.Kind.ToString()));
    }

    [Fact]
    public void Slot_changes_are_fired_after_the_observers_and_observers_see_root_mutations()
    {
        MutableDocument d = Doc("<!doctype html><body><div id=h></div>");
        var hooks = new SlotLog();
        using IDisposable reg = d.AddMutationHooks(hooks);
        int requested = 0;
        d.MutationObserverMicrotaskRequested = () => requested++;
        MutableNode h = Q(d, "h");
        MutableNode root = h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        var seen = new List<string>();
        var mo = new MutationObserver((records, _) =>
        {
            foreach (MutationRecord r in records)
            {
                seen.Add(r.TypeName + ":" + (r.Target.Kind == NodeKind.ShadowRoot ? "#root" : r.Target.GetAttribute("id")) + ":" + r.AddedNodes.Count);
            }

            hooks.Log.Add("observer");
        });
        mo.Observe(root, new MutationObserverInit { ChildList = true, Subtree = true });
        MutableNode slot = El(d, "slot", ("id", "s"));
        root.AppendChild(slot);
        Assert.Equal(1, requested);
        h.AppendChild(El(d, "p", ("id", "p")));
        d.NotifyMutationObservers();
        Assert.Equal(["childList:#root:1"], seen);
        Assert.Equal(["in:s", "in:p", "observer", "slotchange:s"], hooks.Log);
        Assert.Empty(d.PendingSlotChanges);
        Assert.False(d.HasPendingMutationObservers);

        // Insertion steps visit a host's root before its light children (shadow-including tree order).
        hooks.Log.Clear();
        MutableNode host2 = El(d, "div", ("id", "h2"));
        MutableNode r2 = host2.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        r2.AppendChild(El(d, "i", ("id", "inner")));
        host2.AppendChild(El(d, "b", ("id", "light")));
        hooks.Log.Clear();
        d.Root.LastChild.AppendChild(host2);
        Assert.Equal(["in:h2", "in:ShadowRoot", "in:inner", "in:light"], hooks.Log);
        hooks.Log.Clear();
        host2.Remove();
        Assert.Equal(["out:h2", "out:ShadowRoot", "out:inner", "out:light"], hooks.Log);
    }
}
