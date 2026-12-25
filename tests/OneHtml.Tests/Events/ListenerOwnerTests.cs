using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Listeners that a host's node objects own (<see cref="IEventListenerOwner"/>).</summary>
public class ListenerOwnerTests
{
    private sealed class NodeObject : IEventListenerOwner
    {
        public EventListenerList? Listeners { get; set; }
    }

    // The host's table holds its objects weakly; what keeps one alive is the test (a connected node's object) or the object's users.
    private sealed class Host : EventHostHooks
    {
        private readonly Dictionary<MutableNode, WeakReference<NodeObject>> _objects = [];

        public bool Refuses { get; set; }

        // Objects made while this is set stay alive, as a connected node's object does.
        public List<NodeObject>? Keeps { get; set; }

        public NodeObject? Find(MutableNode n) => _objects.TryGetValue(n, out WeakReference<NodeObject>? w) && w.TryGetTarget(out NodeObject? o) ? o : null;

        public NodeObject Wrap(MutableNode n)
        {
            NodeObject? o = Find(n);
            if (o is null)
            {
                _objects[n] = new WeakReference<NodeObject>(o = new NodeObject());
                Keeps?.Add(o);
            }

            return o;
        }

        // What a host does when a node is adopted: the same object answers for the new node.
        public void Move(MutableNode from, MutableNode to, Host target)
        {
            if (_objects.Remove(from, out WeakReference<NodeObject>? w))
            {
                target._objects[to] = w;
            }
        }

        public override IEventListenerOwner? GetListenerOwner(MutableNode node, bool create) => create ? (Refuses ? null : Wrap(node)) : Find(node);

        public override void ReportException(Exception exception, DomEvent e, EventTargetRef currentTarget) => throw new InvalidOperationException("listener failed", exception);
    }

    private static (MutableDocument Doc, Host Host) Hosted(string body)
    {
        MutableDocument d = EV.Doc(body);
        var host = new Host();
        d.EventHooks = host;
        return (d, host);
    }

    private static MutableNode Find(MutableDocument d, string id) => Mutation.MutableDocumentTests.Find(d, id);

    private static void Collect()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (MutableNode Div, WeakReference Object) SelfReferring(MutableDocument d, Host host, CancellationToken signal)
    {
        MutableNode div = d.CreateElement("div");
        NodeObject wrapper = host.Wrap(div);
        div.AddEventListener("click", _ =>
        {
            GC.KeepAlive(wrapper);
            div.Remove();
        });
        div.AddEventListener("keydown", _ => GC.KeepAlive(wrapper), new ListenerOptions { Signal = signal });
        div.SetEventHandler("input", _ => GC.KeepAlive(wrapper));
        Mutation.MutableDocumentTests.Find(d, "w").AppendChild(div);
        div.DispatchEvent(new DomEvent("click"));
        d.Commit();
        return (div, new WeakReference(wrapper));
    }

    [Fact]
    public void A_listener_that_refers_to_its_node_does_not_keep_the_hosts_object()
    {
        var (d, host) = Hosted("<div id=w></div>");
        using var signal = new CancellationTokenSource();
        var (div, wrapper) = SelfReferring(d, host, signal.Token);
        Assert.True(EventDispatcher.HasListeners(d.Root, "click"));

        Collect();
        Assert.False(wrapper.IsAlive);

        // Not released yet: the node still counts as one with listeners, as it would without the host.
        Assert.True(EventDispatcher.HasListeners(d.Root, "click"));
        d.Release(div);
        Assert.False(EventDispatcher.HasListeners(d.Root, "click"));
        Assert.False(EventDispatcher.HasListeners(d.Root, "keydown"));
        Assert.False(EventDispatcher.HasListeners(d.Root, "input"));
        signal.Cancel();
    }

    [Fact]
    public void A_renderers_listener_and_the_pages_share_one_list_in_the_order_added()
    {
        var (d, host) = Hosted("<div id=a></div>");
        MutableNode a = Find(d, "a");
        var log = new List<string>();

        // Added while the host has no object for the node and makes none.
        host.Refuses = true;
        a.AddEventListener("x", _ => log.Add("renderer"), key: "r");
        a.AddEventListener("x", _ => log.Add("renderer once"), new ListenerOptions { Once = true });
        Assert.Null(host.Find(a));

        host.Refuses = false;
        NodeObject wrapper = host.Wrap(a);
        a.AddEventListener("x", _ => log.Add("page"), key: "p");
        Assert.NotNull(wrapper.Listeners);
        ListenerToken second = a.AddEventListener("x", _ => log.Add("page 2"), key: "p2");
        a.DispatchEvent(new DomEvent("x"));
        Assert.Equal(["renderer", "renderer once", "page", "page 2"], log);

        Assert.False(a.AddEventListener("x", _ => { }, key: "r").IsValid);
        Assert.True(a.RemoveEventListener("x", "r"));
        Assert.True(a.RemoveEventListener("x", "p"));
        log.Clear();
        a.DispatchEvent(new DomEvent("x"));
        Assert.Equal(["page 2"], log);
        Assert.True(a.RemoveEventListener("x", "p2"));
        Assert.False(second.IsActive);
        Assert.False(EventDispatcher.HasListeners(d.Root, "x"));
        GC.KeepAlive(wrapper);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Listeners_go_with_an_adopted_node(bool owned)
    {
        var (from, host) = Hosted("<div id=a><b id=b></b></div>");
        var (to, target) = Hosted("<div id=w></div>");
        host.Refuses = !owned;
        target.Refuses = !owned;
        MutableNode a = Find(from, "a"), b = Find(from, "b");
        object? keep = owned ? (host.Wrap(a), host.Wrap(b)) : null;
        using var signal = new CancellationTokenSource();
        var log = new List<string>();
        a.AddEventListener("x", e => log.Add("capture"), new ListenerOptions { Capture = true });
        a.AddEventListener("x", e =>
        {
            e.PreventDefault();
            log.Add("passive " + e.DefaultPrevented);
        }, new ListenerOptions { Passive = true });
        ListenerToken once = a.AddEventListener("x", _ => log.Add("once"), new ListenerOptions { Once = true });
        a.AddEventListener("x", _ => log.Add("signal"), new ListenerOptions { Signal = signal.Token });
        b.SetEventHandler("click", _ => log.Add("onclick"));

        MutableNode moved = to.AdoptNode(a);
        MutableNode movedB = moved.FirstChild;
        host.Move(a, moved, target);
        host.Move(b, movedB, target);
        Find(to, "w").AppendChild(moved);

        Assert.False(EventDispatcher.HasListeners(from.Root, "x"));
        Assert.False(EventDispatcher.HasListeners(from.Root, "click"));
        Assert.True(EventDispatcher.HasListeners(to.Root, "x"));

        movedB.DispatchEvent(new DomEvent("x", bubbles: true, cancelable: true));
        movedB.Click();
        Assert.Equal(["capture", "passive False", "once", "signal", "onclick"], log);
        Assert.False(once.IsActive);

        log.Clear();
        signal.Cancel();
        moved.DispatchEvent(new DomEvent("x", cancelable: true));
        Assert.Equal(["capture", "passive False"], log);
        Assert.NotNull(movedB.GetEventHandler("click"));

        moved.Remove();
        to.Release(moved);
        Assert.False(EventDispatcher.HasListeners(to.Root, "x"));
        Assert.False(EventDispatcher.HasListeners(to.Root, "click"));
        GC.KeepAlive(keep);
    }

    [Fact]
    public void A_dispatch_with_owned_lists_allocates_nothing()
    {
        var (d, host) = Hosted("<div id=a><b id=b></b></div>");
        MutableNode a = Find(d, "a"), b = Find(d, "b");
        NodeObject[] keep = [host.Wrap(a), host.Wrap(b)];
        a.AddEventListener("x", static _ => { });
        b.AddEventListener("x", static _ => { });
        var e = new DomEvent("x", bubbles: true);
        for (int i = 0; i < 100; i++)
        {
            b.DispatchEvent(e);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            b.DispatchEvent(e);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        GC.KeepAlive(keep);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> Arm(MutableDocument d, Host host, List<string> log)
    {
        host.Keeps = [];
        MutableNode a = Find(d, "a"), b = Find(d, "b"), c = Find(d, "c");
        b.AddEventListener("x", _ =>
        {
            // From here on only the dispatch holds the objects.
            host.Keeps!.Clear();
            host.Keeps = null;
            Collect();
            log.Add("b");
            c.RemoveEventListener("x", "gone");
            c.AddEventListener("x", _ => log.Add("c added"));
            a.AddEventListener("x", _ => log.Add("a added"));
            Collect();
        });
        a.AddEventListener("x", _ => log.Add("a"), key: "a");
        c.AddEventListener("x", _ => log.Add("c removed"), key: "gone");
        c.AddEventListener("x", _ => log.Add("c"), key: "c");
        return host.Keeps.ConvertAll(o => new WeakReference(o));
    }

    [Fact]
    public void A_dispatch_keeps_the_lists_of_its_path_while_nothing_else_holds_the_objects()
    {
        var (d, host) = Hosted("<div id=c><div id=a><b id=b></b></div></div>");
        var log = new List<string>();
        List<WeakReference> objects = Arm(d, host, log);
        Assert.Equal(3, objects.Count);

        Find(d, "b").DispatchEvent(new DomEvent("x", bubbles: true));

        Assert.Equal(["b", "a", "a added", "c", "c added"], log);
        Collect();
        Assert.All(objects, w => Assert.False(w.IsAlive));
    }

    [Fact]
    public void A_listener_may_adopt_a_node_of_the_path_away()
    {
        var (from, host) = Hosted("<div id=a><b id=b></b></div>");
        var (to, target) = Hosted("<div id=w></div>");
        MutableNode a = Find(from, "a"), b = Find(from, "b");
        NodeObject[] keep = [host.Wrap(a), host.Wrap(b)];
        var log = new List<string>();
        a.AddEventListener("x", _ => log.Add("a"));
        ListenerToken first = default;
        first = b.AddEventListener("x", _ =>
        {
            first.Remove();
            log.Add("b");
            MutableNode moved = to.AdoptNode(a);
            host.Move(a, moved, target);
            host.Move(b, moved.FirstChild, target);
            Find(to, "w").AppendChild(moved);
        });

        b.DispatchEvent(new DomEvent("x", bubbles: true));

        Assert.Equal(["b", "a"], log);
        Assert.True(EventDispatcher.HasListeners(to.Root, "x"));
        Assert.False(EventDispatcher.HasListeners(from.Root, "x"));
        log.Clear();
        Find(to, "b").DispatchEvent(new DomEvent("x", bubbles: true));
        Assert.Equal(["a"], log);
        GC.KeepAlive(keep);
    }

    // The same random calls against a document whose host owns the lists and one without: same calls in the same order, same answers.
    [Fact]
    public void Random_dispatches_behave_the_same_with_and_without_owners()
    {
        for (int seed = 1; seed <= 60; seed++)
        {
            List<string> plain = Run(seed, hosted: false), owned = Run(seed, hosted: true);
            Assert.True(plain.SequenceEqual(owned), "seed " + seed + ": " + string.Join(",", plain.Zip(owned).SkipWhile(p => p.First == p.Second).Take(3)));
        }
    }

    private static List<string> Run(int seed, bool hosted)
    {
        var (d, host) = Hosted("<div id=r></div>");
        if (!hosted)
        {
            d.EventHooks = null;
        }

        var random = new Random(seed);
        var log = new List<string>();
        host.Keeps = [];
        var nodes = new List<MutableNode> { Find(d, "r") };
        var tokens = new List<ListenerToken>();
        var signals = new List<CancellationTokenSource>();
        string[] types = ["x", "y", "click", "wheel"];
        int next = 0;

        MutableNode Make()
        {
            MutableNode e = d.CreateElement("div");
            nodes[random.Next(nodes.Count)].AppendChild(e);
            nodes.Add(e);
            return e;
        }

        for (int i = 0; i < 6; i++)
        {
            Make();
        }

        MutableNode Pick() => nodes[random.Next(nodes.Count)];

        void Act(bool inside)
        {
            MutableNode n = Pick();
            string type = types[random.Next(types.Length)];
            switch (random.Next(inside ? 10 : 13))
            {
                case 0:
                case 1:
                case 2:
                    int id = next++;
                    var signal = new CancellationTokenSource();
                    signals.Add(signal);
                    var options = new ListenerOptions
                    {
                        Capture = random.Next(3) == 0,
                        Once = random.Next(4) == 0,
                        Passive = random.Next(4) == 0 ? true : null,
                        Signal = random.Next(3) == 0 ? signal.Token : default,
                    };
                    tokens.Add(n.AddEventListener(type, e =>
                    {
                        log.Add(id.ToString(CultureInfo.InvariantCulture));
                        if (random.Next(3) == 0)
                        {
                            Act(inside: true);
                        }
                    }, options, key: random.Next(5) == 0 ? "shared" : null));
                    break;
                case 3:
                    log.Add("removed " + n.RemoveEventListener(type, "shared"));
                    break;
                case 4:
                    if (tokens.Count > 0)
                    {
                        tokens[random.Next(tokens.Count)].Remove();
                    }

                    break;
                case 5:
                    if (signals.Count > 0)
                    {
                        signals[random.Next(signals.Count)].Cancel();
                    }

                    break;
                case 6:
                    int handler = next++;
                    n.SetEventHandler(type, random.Next(3) == 0 ? null : _ => log.Add("on " + handler.ToString(CultureInfo.InvariantCulture)));
                    break;
                case 7:
                    log.Add("has " + n.HasEventListeners(type) + EventDispatcher.HasListeners(d.Root, type));
                    break;
                case 8:
                    if (random.Next(4) == 0)
                    {
                        n.RemoveAllEventListeners();
                    }

                    break;
                case 9:
                    if (random.Next(2) == 0)
                    {
                        host.Wrap(n);
                    }

                    host.Refuses = random.Next(4) == 0;

                    break;
                case 10:
                    Make();
                    break;
                case 11:
                    if (nodes.Count > 4)
                    {
                        MutableNode gone = nodes[1 + random.Next(nodes.Count - 1)];
                        gone.Remove();
                        nodes.RemoveAll(x => Within(x, gone));
                        d.Release(gone);
                        d.Commit();
                    }

                    break;
                default:
                    var ev = new DomEvent(type, bubbles: random.Next(3) != 0, cancelable: true);
                    log.Add("dispatch " + type + " " + n.DispatchEvent(ev));
                    break;
            }
        }

        for (int step = 0; step < 400; step++)
        {
            Act(inside: false);
        }

        foreach (string type in types)
        {
            log.Add("left " + EventDispatcher.HasListeners(d.Root, type));
        }

        GC.KeepAlive(host.Keeps);
        return log;
    }

    private static bool Within(MutableNode n, MutableNode root)
    {
        for (; !n.IsNull; n = n.Parent)
        {
            if (n == root)
            {
                return true;
            }
        }

        return false;
    }
}
