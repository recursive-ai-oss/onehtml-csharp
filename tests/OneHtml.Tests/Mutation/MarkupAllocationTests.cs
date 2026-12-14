using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Steady-state allocation of the text and markup setters and of serialization: what a call costs once the scratch buffers have grown.</summary>
[Collection(SerialRun.Name)]
public class MarkupAllocationTests
{
    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private const int Calls = 1000;

    // Each pass is measured in a fully optimized method so that tier-up of the loop does not count.
    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static long SetTextPass(MutableDocument d, MutableNode p, string a, string b, bool commit)
    {
        long total = 0;
        for (int i = 0; i < Calls; i++)
        {
            MutableNode old = p.FirstChild;
            long before = GC.GetAllocatedBytesForCurrentThread();
            p.SetTextContent((i & 1) == 0 ? a : b);
            total += GC.GetAllocatedBytesForCurrentThread() - before;

            // The replaced text node is a new node and the old one is detached; a host that is done with it releases it.
            d.Release(old);
            if (commit)
            {
                before = GC.GetAllocatedBytesForCurrentThread();
                d.Commit();
                total += GC.GetAllocatedBytesForCurrentThread() - before;
            }
            else
            {
                d.Commit();
            }
        }

        return total / Calls;
    }

    private static long Steady(Func<long> pass)
    {
        for (int i = 0; i < 3; i++)
        {
            pass();
        }

        // The bounds below are small but not zero, so the smallest of a few passes drops a one-off runtime allocation that is not the library's.
        long best = long.MaxValue;
        for (int i = 0; i < 3; i++)
        {
            best = Math.Min(best, pass());
        }

        return best;
    }

    [Fact]
    public void Replacing_the_text_of_an_element_allocates_little_per_call()
    {
        MutableDocument d = Doc("<p id=p>x</p>");
        MutableNode p = Find(d, "p");
        long set = Steady(() => SetTextPass(d, p, "hello", "world", false));
        
        // What is left is the pool compaction, which makes one array for every few hundred calls.
        Assert.True(set <= 16, "bytes per call: " + set);
    }

    [Fact]
    public void Replacing_the_text_and_committing_allocates_little_per_call()
    {
        MutableDocument d = Doc("<p id=p>x</p>");
        MutableNode p = Find(d, "p");
        long both = Steady(() => SetTextPass(d, p, "hello", "world", true));
        
        // The commit returns its result, which is kept by the journal and by observers: the change set with its inserted and removed records,
        // the commit object and the candidate keys. That is all that is left of it.
        Assert.True(both <= 640, "bytes per call: " + both);
    }

    [Fact]
    public void Setting_inner_html_allocates_little_per_call()
    {
        MutableDocument d = Doc("<div id=p><b>x</b></div>");
        MutableNode p = Find(d, "p");
        long bytes = Steady(() => InnerPass(d, p, "<b>hello</b> and <i>there</i>", "<b>world</b> and <i>here</i>"));
        
        // The fragment parse is most of this: it builds a document of its own, which is then copied into the working tree.
        Assert.True(bytes <= 7500, "bytes per call: " + bytes);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static long InnerPass(MutableDocument d, MutableNode p, string a, string b)
    {
        long total = 0;
        for (int i = 0; i < Calls; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            p.SetInnerHtml((i & 1) == 0 ? a : b);
            d.Commit();
            total += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        return total / Calls;
    }

    [Fact]
    public void Serializing_the_children_allocates_little_per_call()
    {
        MutableDocument d = Doc("<div id=p><b>hello</b> and <i>there</i></div>");
        MutableNode p = Find(d, "p");
        long bytes = Steady(() => SerializePass(d, p));
        
        // The result string is 29 characters: 80 bytes.
        Assert.True(bytes <= 96, "bytes per call: " + bytes);
    }

    [MethodImpl(MethodImplOptions.AggressiveOptimization)]
    private static long SerializePass(MutableDocument d, MutableNode p)
    {
        long total = 0;
        int len = 0;
        for (int i = 0; i < Calls; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            len += d.SerializeChildren(p).Length;
            total += GC.GetAllocatedBytesForCurrentThread() - before;
        }

        return len == 0 ? -1 : total / Calls;
    }

    private static void Walk(MutableNode root, List<MutableNode> into)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            into.Add(n);
            var kids = n.Children.ToList();
            for (int i = kids.Count - 1; i >= 0; i--)
            {
                stack.Push(kids[i]);
            }
        }
    }

    [Fact]
    public void Serializing_the_working_tree_gives_what_serializing_its_snapshot_gives()
    {
        MutableDocument d = Doc(
            "<div id=a class='x y' data-k=\"a&amp;b &quot;q&quot;\">text &amp; more\u00A0nbsp <!-- c --><b>bold</b><br><img src=x alt='&lt;'></div>" +
            "<pre>\nline</pre><style>a > b { color: red }</style><script>if (a < b && c) {}</script><noscript><p>ns</p></noscript>" +
            "<table><tr><td>cell</table><template id=t><p>in template</p><span>x</span></template>" +
            "<svg viewBox='0 0 1 1' xlink:href='#q'><a xlink:href='#z'><text>t</text></a></svg><math><mi>x</mi></math>" +
            "<div id=host><template shadowrootmode=open><slot></slot><p>shadow</p></template><i>light</i></div><textarea>area &lt;</textarea><select><option>o</select>");
        MutableNode extra = d.CreateElementNS("urn:example", "ex:thing");
        extra.SetAttribute("plain", "1");
        Find(d, "a").AppendChild(extra);
        Find(d, "a").AppendChild(d.CreateTextNode("tail"));
        Find(d, "a").SetTextContent("replaced <&> text");
        Find(d, "host").SetInnerHtml("<u>one</u><u>two</u>");
        WorkingSnapshot snap = d.Commit().Snapshot;
        var all = new List<MutableNode>();
        Walk(d.Root, all);
        Assert.True(all.Count > 20);
        foreach (MutableNode n in all)
        {
            Node node = snap.ToNode(n);
            Assert.False(node.IsNull);
            foreach (bool scripting in new[] { false, true })
            {
                Assert.Equal(snap.Document.SerializeChildren(node, scripting), d.SerializeChildren(n, scripting));
                if (n.Kind != NodeKind.Document)
                {
                    Assert.Equal(snap.Document.SerializeNode(node, scripting), d.SerializeNode(n, scripting));
                }
            }
        }
    }

    [Fact]
    public void Replacing_the_text_makes_a_new_text_node_and_detaches_the_old_one()
    {
        MutableDocument d = Doc("<p id=p>x</p>");
        MutableNode p = Find(d, "p");
        MutableNode old = p.FirstChild;
        p.SetTextContent("y");
        MutableNode now = p.FirstChild;
        Assert.NotEqual(old.Key, now.Key);
        Assert.True(old.Parent.IsNull);
        Assert.Equal("y", now.NodeValue);
        Assert.Equal("x", old.NodeValue);
        DocumentChanges ch = d.Commit().Changes;
        Assert.Single(ch.Inserted);
        Assert.Single(ch.Removed);
    }
}
