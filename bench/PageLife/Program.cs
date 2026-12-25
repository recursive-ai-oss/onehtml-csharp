// What a page that lives long keeps, and what listeners cost.
//   PageLife memory <loop>   loop: attached, detached, innerhtml, mixed, listener
//   PageLife cost
// A small host stands in for a script runtime: an object per node it has touched, held weakly (a connected node's strongly), and after
// each round it releases the removed trees whose object was collected.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
if (args is ["memory", var loop])
{
    Memory(loop);
}
else
{
    Cost();
}

static void Memory(string loop)
{
    MutableDocument doc = MutableDocument.Parse("<body></body>");
    var host = new Host();
    doc.EventHooks = host;
    MutableNode body = doc.Root.FirstChild.LastChild;
    var removed = new List<MutableNode>();
    for (int round = 1; round <= 300; round++)
    {
        Round(loop, doc, body, host, removed);
        doc.Commit();
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        host.Sweep(doc, removed);
        doc.Commit();
        if (round is 10 or 40 or 300)
        {
            Console.WriteLine($"{loop} round {round}: {GC.GetTotalMemory(true) / 1048576.0:F1} MB, slots {doc.SlotCapacity}, held roots {removed.Count}");
        }
    }

    GC.KeepAlive(doc);
    GC.KeepAlive(host);
}

static void Round(string loop, MutableDocument doc, MutableNode body, Host host, List<MutableNode> removed)
{
    switch (loop)
    {
        case "attached":
        case "detached":
        case "listener":
            for (int i = 0; i < 2000; i++)
            {
                MutableNode d = doc.CreateElement("div");
                NodeObject o = host.Wrap(d);
                if (loop == "listener")
                {
                    d.AddEventListener("click", _ =>
                    {
                        GC.KeepAlive(o);
                        d.Remove();
                    });
                }
                else
                {
                    d.SetAttribute("class", "row");
                    d.AppendChild(doc.CreateElement("span"));
                    d.AppendChild(doc.CreateTextNode("text " + i));
                }

                if (loop != "detached")
                {
                    body.AppendChild(d);
                    d.Remove();
                }

                removed.Add(d);
            }

            break;
        default:
            for (MutableNode c = body.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                removed.Add(c);
            }

            body.SetInnerHtml(string.Concat(Enumerable.Repeat(
                loop == "innerhtml" ? "<div class=row><span>text</span></div>" : "<div><a href=x>l</a><img><input value=1><style>.a{}</style></div>",
                loop == "innerhtml" ? 2000 : 200)));
            if (loop == "mixed")
            {
                for (MutableNode c = body.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    NodeObject o = host.Wrap(c);
                    c.SetEventHandler("click", _ => GC.KeepAlive(o));
                }
            }

            break;
    }
}

static void Cost()
{
    const int Nodes = 100_000;
    foreach (bool owned in new[] { false, true })
    {
#if !OWNERS
        if (owned)
        {
            break;
        }
#endif
        string with = owned ? "host owns the lists" : "document keeps the lists";
        double first = double.MaxValue, second = double.MaxValue, firstBytes = 0;
        for (int run = 0; run < 15; run++)
        {
            MutableDocument doc = MutableDocument.Parse("<body></body>");
            var host = new Host { Keeps = new(Nodes) };
            if (owned)
            {
                doc.EventHooks = host;
            }

            var nodes = new MutableNode[Nodes];
            for (int i = 0; i < Nodes; i++)
            {
                nodes[i] = doc.CreateElement("div");

                // The host has its object before the first listener, as when a script holds the node.
                host.Wrap(nodes[i]);
            }

            EventCallback a = static _ => { }, b = static _ => { };
            GC.Collect();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            long start = Stopwatch.GetTimestamp();
            foreach (MutableNode n in nodes)
            {
                n.AddEventListener("click", a);
            }

            first = Math.Min(first, Stopwatch.GetElapsedTime(start).TotalNanoseconds / Nodes);
            firstBytes = (GC.GetAllocatedBytesForCurrentThread() - bytes) / (double)Nodes;
            start = Stopwatch.GetTimestamp();
            foreach (MutableNode n in nodes)
            {
                n.AddEventListener("click", b);
            }

            second = Math.Min(second, Stopwatch.GetElapsedTime(start).TotalNanoseconds / Nodes);
            GC.KeepAlive(host);
        }

        Console.WriteLine($"addEventListener, {with}: first on a node {first:F0} ns and {firstBytes:F0} B, second {second:F0} ns");

        foreach ((string name, int every) in new[] { ("no listener", 0), ("one at the top", 20), ("one on each of 20", 1) })
        {
            MutableDocument doc = MutableDocument.Parse("<body></body>");
            var host = new Host { Keeps = [] };
            if (owned)
            {
                doc.EventHooks = host;
            }

            MutableNode at = doc.Root.FirstChild.LastChild;
            var chain = new List<MutableNode>();
            for (int i = 0; i < 20; i++)
            {
                MutableNode next = doc.CreateElement("div");
                at.AppendChild(next);
                chain.Add(at = next);
            }

            for (int i = 0; every > 0 && i < 20; i += every)
            {
                host.Wrap(chain[i]);
                chain[i].AddEventListener("x", static _ => { });
            }

            // Another node listens, so that no short cut applies.
            doc.Root.AddEventListener("y", static _ => { });
            var e = new DomEvent("x", bubbles: true);
            const int Times = 20_000;
            double best = double.MaxValue;
            long allocated = 0;
            for (int run = 0; run < 40; run++)
            {
                long bytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < Times; i++)
                {
                    at.DispatchEvent(e);
                }

                best = Math.Min(best, Stopwatch.GetElapsedTime(start).TotalNanoseconds / Times);
                allocated = (GC.GetAllocatedBytesForCurrentThread() - bytes) / Times;
            }

            Console.WriteLine($"dispatch through 20 ancestors, {with}, {name}: {best:F0} ns, {allocated} B");
            GC.KeepAlive(host);
        }
    }
}

#if OWNERS
internal sealed class NodeObject : IEventListenerOwner
{
    public EventListenerList? Listeners { get; set; }
}
#else
internal sealed class NodeObject;
#endif

internal sealed class Host : EventHostHooks
{
    private readonly Dictionary<MutableNode, WeakReference<NodeObject>> _objects = [];

    // When set, the objects stay alive, as those of connected nodes do.
    public List<NodeObject>? Keeps { get; set; }

    public NodeObject Wrap(MutableNode n)
    {
        if (!_objects.TryGetValue(n, out WeakReference<NodeObject>? w) || !w.TryGetTarget(out NodeObject? o))
        {
            _objects[n] = new WeakReference<NodeObject>(o = new NodeObject());
            Keeps?.Add(o);
        }

        return o;
    }

    public void Sweep(MutableDocument doc, List<MutableNode> removed)
    {
        removed.RemoveAll(n =>
        {
            if (_objects.TryGetValue(n, out WeakReference<NodeObject>? w) && w.TryGetTarget(out _))
            {
                return false;
            }

            _objects.Remove(n);
            doc.Release(n);
            return true;
        });
    }

#if OWNERS
    public override IEventListenerOwner? GetListenerOwner(MutableNode node, bool create) =>
        create ? Wrap(node) : _objects.TryGetValue(node, out WeakReference<NodeObject>? w) && w.TryGetTarget(out NodeObject? o) ? o : null;
#endif
}
