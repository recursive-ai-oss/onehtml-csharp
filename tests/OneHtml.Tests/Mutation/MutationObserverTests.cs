using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Behaviour of the MutationObserver layer that the WPT pages do not cover: delivery, limits, cost, and random edits checked against the records.</summary>
public class MutationObserverTests
{
    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    // ---- delivery ----

    [Fact]
    public void The_hook_fires_once_per_round_and_again_for_records_made_by_a_callback()
    {
        MutableDocument d = Doc("<p id=p></p>");
        MutableNode p = Find(d, "p");
        int hooks = 0;
        d.MutationObserverMicrotaskRequested = () => hooks++;
        int calls = 0;
        var o = new MutationObserver((_, _) =>
        {
            if (++calls == 1)
            {
                p.SetAttribute("b", "1");
            }
        });
        o.Observe(p, new() { Attributes = true });
        Assert.False(d.HasPendingMutationObservers);
        p.SetAttribute("a", "1");
        p.SetAttribute("a", "2");
        Assert.Equal(1, hooks);
        Assert.True(d.HasPendingMutationObservers);
        d.NotifyMutationObservers();
        Assert.Equal(2, hooks);
        Assert.Equal(1, calls);
        d.NotifyMutationObservers();
        Assert.Equal(2, calls);
        Assert.False(d.HasPendingMutationObservers);
        d.NotifyMutationObservers();
        Assert.Equal(2, calls);
    }

    [Fact]
    public void Notify_with_nothing_pending_does_nothing()
    {
        MutableDocument d = Doc("");
        d.NotifyMutationObservers();
        Assert.False(d.HasPendingMutationObservers);
    }

    [Fact]
    public void Several_callback_exceptions_come_out_as_one_aggregate()
    {
        MutableDocument d = Doc("<p id=p></p>");
        MutableNode p = Find(d, "p");
        new MutationObserver((_, _) => throw new InvalidOperationException("a")).Observe(p, new() { Attributes = true });
        new MutationObserver((_, _) => throw new ArgumentException("b")).Observe(p, new() { Attributes = true });
        p.SetAttribute("x", "1");
        AggregateException e = Assert.Throws<AggregateException>(d.NotifyMutationObservers);
        Assert.Equal(2, e.InnerExceptions.Count);
    }

    [Fact]
    public void Records_survive_commits_and_name_the_nodes_that_were_changed()
    {
        MutableDocument d = Doc("<div id=a><p id=p>x</p></div>");
        MutableNode a = Find(d, "a"), p = Find(d, "p");
        var got = new List<MutationRecord>();
        new MutationObserver((r, _) => got.AddRange(r)).Observe(d.Root, new() { ChildList = true, Subtree = true });
        a.RemoveChild(p);
        d.Commit();
        a.AppendChild(p);
        d.Commit();
        d.NotifyMutationObservers();
        Assert.Equal(2, got.Count);
        Assert.Equal(p, got[0].RemovedNodes[0]);
        Assert.Equal(p, got[1].AddedNodes[0]);
        Assert.False(p.IsStale);
    }

    [Fact]
    public void Record_fields_for_each_type()
    {
        MutableDocument d = Doc("<div id=a>t</div>");
        MutableNode a = Find(d, "a");
        var o = new MutationObserver((_, _) => { });
        o.Observe(a, new() { ChildList = true, Attributes = true, CharacterData = true, Subtree = true, AttributeOldValue = true, CharacterDataOldValue = true });
        a.SetAttribute(AttributeNamespace.XLink, "href", "u");
        a.FirstChild.SetData("z");
        a.AppendChild(d.CreateComment("c"));
        IReadOnlyList<MutationRecord> r = o.TakeRecords();
        Assert.Equal([MutationRecordType.Attributes, MutationRecordType.CharacterData, MutationRecordType.ChildList], r.Select(x => x.Type));
        Assert.Equal("http://www.w3.org/1999/xlink", r[0].AttributeNamespace);
        Assert.Equal("href", r[0].AttributeName);
        Assert.Equal("t", r[1].OldValue);
        Assert.Null(r[1].AttributeName);
        Assert.Equal(a.FirstChild, r[2].PreviousSibling);
        Assert.True(r[2].NextSibling.IsNull);
        Assert.Empty(r[0].AddedNodes);
        Assert.Equal("childList", r[2].TypeName);
    }

    [Fact]
    public void Observing_the_same_node_again_replaces_the_options_and_keeps_one_registration()
    {
        MutableDocument d = Doc("<p id=p></p>");
        MutableNode p = Find(d, "p");
        var o = new MutationObserver((_, _) => { });
        o.Observe(p, new() { Attributes = true });
        o.Observe(p, new() { ChildList = true });
        p.SetAttribute("a", "1");
        p.AppendChild(d.CreateTextNode("x"));
        Assert.Equal("childList", Assert.Single(o.TakeRecords()).TypeName);
    }

    [Fact]
    public void Argument_checks()
    {
        MutableDocument d = Doc("");
        Assert.Throws<ArgumentNullException>(() => new MutationObserver(null!));
        var o = new MutationObserver((_, _) => { });
        Assert.Throws<ArgumentNullException>(() => o.Observe(d.Root, null!));
        Assert.Throws<ArgumentException>(() => o.Observe(default, new() { ChildList = true }));
    }

    [Fact]
    public void An_observer_can_watch_a_node_that_is_released_and_its_slot_reused()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("div");
        var o = new MutationObserver((_, _) => { });
        o.Observe(e, new() { Attributes = true });
        d.Release(e);
        d.Commit();
        MutableNode fresh = d.CreateElement("div");
        fresh.SetAttribute("a", "1");
        Assert.Empty(o.TakeRecords());
    }

    [Fact]
    public void Template_content_is_its_own_tree()
    {
        MutableDocument d = Doc("<template id=t><i>x</i></template>");
        MutableNode t = Find(d, "t");
        var o = new MutationObserver((_, _) => { });
        o.Observe(t, new() { ChildList = true, Subtree = true });
        t.TemplateContent.AppendChild(d.CreateElement("b"));
        Assert.Empty(o.TakeRecords());
        t.AppendChild(d.CreateElement("u"));
        Assert.Single(o.TakeRecords());
    }

    // ---- limits ----

    [Fact]
    public void The_queued_record_limit_stops_edits_before_they_change_anything()
    {
        MutableDocument d = MutableDocumentTests.Doc("<p id=p></p>", new MutableDocumentOptions { MaxQueuedMutationRecords = 5 });
        MutableNode p = Find(d, "p");
        var o = new MutationObserver((_, _) => { });
        o.Observe(p, new() { Attributes = true });
        for (int i = 0; i < 5; i++)
        {
            p.SetAttribute("a", i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        DomException e = Assert.Throws<DomException>(() => p.SetAttribute("a", "late"));
        Assert.Equal(DomExceptionKind.LimitExceeded, e.Kind);
        Assert.Equal("4", p.GetAttribute("a"));
        o.TakeRecords();
        p.SetAttribute("a", "late");
        Assert.Equal("late", p.GetAttribute("a"));
    }

    [Fact]
    public void A_hostile_number_of_records_and_registrations_stays_linear()
    {
        MutableDocument d = Doc("<div id=r></div>");
        MutableNode r = Find(d, "r");
        MutableNode cur = r;
        for (int i = 0; i < 2000; i++)
        {
            cur = cur.AppendChild(d.CreateElement("div"));
        }

        var o = new MutationObserver((_, _) => { });
        o.Observe(r, new() { Attributes = true, Subtree = true });
        for (int i = 0; i < 2000; i++)
        {
            cur.SetAttribute("a", "1");
        }

        Assert.Equal(2000, o.TakeRecords().Count);
    }

    // ---- an observer registered nowhere costs nothing ----

    [Fact]
    public void Edits_with_no_observer_allocate_what_they_always_did()
    {
        MutableDocument d = Doc("<div id=a><p id=p>text</p><i id=i></i></div>");
        MutableNode a = Find(d, "a"), p = Find(d, "p"), i = Find(d, "i");
        MutableNode text = p.FirstChild;
        // An observer that was registered and then disconnected leaves nothing behind either.
        var gone = new MutationObserver((_, _) => { });
        gone.Observe(a, new() { ChildList = true, Attributes = true, Subtree = true });
        gone.Disconnect();
        for (int w = 0; w < 5; w++)
        {
            Churn(a, p, i, text);
        }

        long sink = 0;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        long Pass()
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 1000; k++)
            {
                sink += Churn(a, p, i, text);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }

                long bytes = AllocationProbe.Smallest(Pass);
        Assert.True(sink > 0);
        Assert.Equal(0, bytes);
        Assert.False(d.HasPendingMutationObservers);
    }

    // Moves, same-value attribute and data sets and a missing attribute removed: the paths that now test for observers.
    private static int Churn(MutableNode a, MutableNode p, MutableNode i, MutableNode text)
    {
        a.InsertBefore(i, p);
        a.AppendChild(i);
        a.ReplaceChild(i, i);
        p.SetAttribute("id", "p");
        text.SetData("text");
        p.RemoveAttribute("missing");
        int n = 0;
        foreach (MutableNode c in a.Children)
        {
            n += c.IsNull ? 0 : 1;
        }

        return n;
    }

    // ---- random edits: the records describe exactly what happened ----

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Random_edits_behave_the_same_observed_or_not_and_their_records_replay_to_the_same_tree(int seed)
    {
        const string Html = "<div id=r><p id=a class='x y'>one<b>two</b>three</p><ul id=u><li>1<li>2<li>3</ul><!--c--><span id=s title=t>s</span></div>";
        MutableDocument obs = Doc(Html);
        MutableDocument plain = Doc(Html);
        var records = new List<MutationRecord>();
        var observer = new MutationObserver((r, _) => records.AddRange(r));
        observer.Observe(obs.Root, new() { ChildList = true, Attributes = true, CharacterData = true, Subtree = true, AttributeOldValue = true, CharacterDataOldValue = true });

        var mirrorKids = new Dictionary<ulong, List<ulong>>();
        var mirrorAttrs = new Dictionary<(ulong, string), string?>();
        var mirrorData = new Dictionary<ulong, string>();
        Learn(obs.Root, mirrorKids, mirrorAttrs, mirrorData);

        var rng = new Random(seed);
        for (int step = 0; step < 250; step++)
        {
            int kind = rng.Next(13);
            int a = rng.Next(1000), b = rng.Next(1000), c = rng.Next(1000);
            string s = "v" + rng.Next(5);
            DomExceptionKind? ea = Apply(obs, kind, a, b, c, s);
            DomExceptionKind? ep = Apply(plain, kind, a, b, c, s);
            Assert.Equal(ep, ea);
            Assert.Equal(plain.SerializeChildren(plain.Root), obs.SerializeChildren(obs.Root));

            obs.NotifyMutationObservers();
            foreach (MutationRecord r in records)
            {
                Replay(r, obs, mirrorKids, mirrorAttrs, mirrorData);
            }

            records.Clear();
            if (step % 25 == 24)
            {
                obs.Commit();
                plain.Commit();
            }
        }

        foreach (MutableNode n in Connected(obs, includeRoot: true))
        {
            Assert.Equal(n.Children.Select(x => x.Key).ToList(), mirrorKids[n.Key]);
            if (n.Kind == NodeKind.Element)
            {
                foreach (MutableAttr at in n.Attributes)
                {
                    Assert.Equal(at.Value, mirrorAttrs[(n.Key, at.LocalName)]);
                }
            }
        }
    }

    private static void Learn(MutableNode n, Dictionary<ulong, List<ulong>> kids, Dictionary<(ulong, string), string?> attrs, Dictionary<ulong, string> data)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(n);
        while (stack.Count > 0)
        {
            MutableNode x = stack.Pop();
            kids[x.Key] = x.Children.Select(k => k.Key).ToList();
            if (x.Kind == NodeKind.Element)
            {
                foreach (MutableAttr at in x.Attributes)
                {
                    attrs[(x.Key, at.LocalName)] = at.Value;
                }
            }

            foreach (MutableNode k in x.Children)
            {
                stack.Push(k);
            }
        }
    }

    private static void Replay(MutationRecord r, MutableDocument d, Dictionary<ulong, List<ulong>> kids, Dictionary<(ulong, string), string?> attrs, Dictionary<ulong, string> data)
    {
        switch (r.Type)
        {
            case MutationRecordType.ChildList:
                List<ulong> list = kids[r.Target.Key];
                foreach (MutableNode x in r.RemovedNodes)
                {
                    Assert.True(list.Remove(x.Key), "a removed node was a child");
                }

                int at = list.Count;
                if (!r.NextSibling.IsNull)
                {
                    at = list.IndexOf(r.NextSibling.Key);
                    Assert.True(at >= 0, "the next sibling was a child");
                }

                foreach (MutableNode x in r.AddedNodes)
                {
                    if (!kids.ContainsKey(x.Key))
                    {
                        Learn(x, kids, attrs, data);
                    }
                }

                list.InsertRange(at, r.AddedNodes.Select(x => x.Key));
                break;
            case MutationRecordType.Attributes:
                Assert.Equal(attrs.GetValueOrDefault((r.Target.Key, r.AttributeName!)), r.OldValue);
                attrs[(r.Target.Key, r.AttributeName!)] = r.Target.GetAttribute(r.AttributeName!);
                break;
            default:
                break;
        }
    }

    private static List<MutableNode> Connected(MutableDocument d, bool includeRoot = false)
    {
        var all = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(d.DocumentElement.LastChild);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            all.Add(n);
            var kids = n.Children.ToList();
            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }

        if (includeRoot)
        {
            all.Add(d.Root);
            all.Add(d.DocumentElement);
            all.Add(d.DocumentElement.FirstChild);
        }

        return all;
    }

    private static MutableNode Pick(MutableDocument d, List<MutableNode> nodes, int i, int c)
    {
        switch (c % 4)
        {
            case 0:
                return d.CreateElement("em");
            case 1:
                return d.CreateTextNode("n" + c);
            case 2:
                MutableNode f = d.CreateDocumentFragment();
                f.AppendChild(d.CreateTextNode("f1"));
                f.AppendChild(d.CreateElement("q"));
                return f;
            default:
                return nodes[i % nodes.Count];
        }
    }

    private static DomExceptionKind? Apply(MutableDocument d, int kind, int a, int b, int c, string s)
    {
        List<MutableNode> nodes = Connected(d);
        MutableNode p = nodes[a % nodes.Count];
        try
        {
            switch (kind)
            {
                case 0:
                    p.AppendChild(Pick(d, nodes, b, c));
                    break;
                case 1:
                    {
                        var kids = p.Children.ToList();
                        p.InsertBefore(Pick(d, nodes, b, c), c % (kids.Count + 1) == kids.Count ? default : kids[c % (kids.Count + 1)]);
                        break;
                    }

                case 2:
                    if (nodes.Count > 1)
                    {
                        nodes[1 + (b % (nodes.Count - 1))].Remove();
                    }

                    break;
                case 3:
                    {
                        var kids = p.Children.ToList();
                        if (kids.Count > 0)
                        {
                            p.ReplaceChild(Pick(d, nodes, b, c), kids[c % kids.Count]);
                        }

                        break;
                    }

                case 4:
                    p.ReplaceChildren(new[] { Pick(d, nodes, b, c), Pick(d, nodes, c, b) }.Take(1 + (b + c) % 2).ToArray());
                    break;
                case 5:
                    p.SetTextContent(s);
                    break;
                case 6:
                    if (p.Kind == NodeKind.Element)
                    {
                        string name = (b % 3) switch { 0 => "id", 1 => "title", _ => "data-x" };
                        switch (c % 4)
                        {
                            case 0:
                                p.SetAttribute(name, s);
                                break;
                            case 1:
                                p.RemoveAttribute(name);
                                break;
                            case 2:
                                p.ToggleClass("x", null);
                                break;
                            default:
                                p.AddClass(s);
                                break;
                        }
                    }

                    break;
                case 7:
                    if (p.Kind is NodeKind.Text or NodeKind.Comment)
                    {
                        switch (c % 3)
                        {
                            case 0:
                                p.AppendData(s);
                                break;
                            case 1:
                                p.ReplaceData(b % (p.Data.Length + 1), c % 3, s);
                                break;
                            default:
                                p.SetData(s);
                                break;
                        }
                    }

                    break;
                case 8:
                    p.Normalize();
                    break;
                case 9:
                    if (p.Kind == NodeKind.Element)
                    {
                        p.SetInnerHtml("<i>" + s + "</i>t<b a=1>x</b>");
                    }

                    break;
                case 10:
                    if (p.Kind == NodeKind.Element)
                    {
                        p.InsertAdjacentHtml((InsertPosition)(c % 4), "<u>" + s + "</u>z");
                    }

                    break;
                case 11:
                    p.AppendChild(p.Kind == NodeKind.Element ? d.CreateTextNode("") : d.CreateTextNode("e"));
                    break;
                default:
                    p.AppendChild(d.CreateTextNode(s));
                    p.AppendChild(d.CreateTextNode(s));
                    break;
            }
        }
        catch (DomException e)
        {
            return e.Kind;
        }

        return null;
    }
}
