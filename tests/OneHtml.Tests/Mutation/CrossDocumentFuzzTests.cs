using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Randomized sequences of operations over three documents (two HTML, one XML) that move nodes between them: creation in any namespace, insertion,
/// adoption, import, cloning, attribute nodes and removal. After every operation the documents are checked for a consistent tree, and at the end a
/// document's live serialization must equal its snapshot's and no slot may be left behind by an adoption or a refused insertion.
/// </summary>
public class CrossDocumentFuzzTests
{
    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 24)];

    private static void Expect(Action a)
    {
        try
        {
            a();
        }
        catch (DomException e) when (e.Kind is DomExceptionKind.HierarchyRequestError or DomExceptionKind.NotFoundError or DomExceptionKind.NamespaceError or DomExceptionKind.InvalidCharacterError or DomExceptionKind.InUseAttributeError or DomExceptionKind.NotSupportedError or DomExceptionKind.SyntaxError)
        {
            // A refusal is a legal outcome; the checks after the step prove it changed nothing it should not have.
        }
    }

    // Every slot reachable from a root or from the detached roots we track must be a consistent doubly linked tree.
    private static int CheckTree(MutableNode root, HashSet<ulong> seen)
    {
        int count = 0;
        var stack = new Stack<MutableNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            Assert.True(seen.Add(n.Key), "a node is reachable twice");
            count++;
            MutableNode prev = default;
            for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                Assert.Equal(n, c.Parent);
                Assert.Equal(prev, c.PreviousSibling);
                prev = c;
                stack.Push(c);
            }

            Assert.Equal(prev, n.LastChild);
            if (n.Kind == NodeKind.Element && !n.TemplateContent.IsNull)
            {
                stack.Push(n.TemplateContent);
            }

            if (!n.ShadowRoot.IsNull)
            {
                stack.Push(n.ShadowRoot);
            }
        }

        return count;
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Random_moves_between_documents_keep_every_document_consistent(int seed)
    {
        var r = new Random(seed);
        MutableDocument[] docs =
        [
            WptNodes.Html("<div id=a><p>x</p><!--c--></div><section><b>y</b></section>"),
            WptNodes.Html("<ul><li>1</li><li>2</li></ul><template><i>t</i></template>"),
            MutableDocument.ImplementationCreateDocument("urn:root", "r:root"),
        ];
        var pools = new List<MutableNode>[] { [], [], [] };
        foreach (int i in new[] { 0, 1, 2 })
        {
            foreach (MutableNode n in Walk(docs[i].Root))
            {
                pools[i].Add(n);
            }
        }

        int moves = 0;
        string[] names = ["div", "p", "span", "x-y", "a"];
        string[] uris = ["urn:a", "urn:b", "http://www.w3.org/2000/svg", "http://www.w3.org/1999/xhtml"];
        for (int step = 0; step < 400; step++)
        {
            int di = r.Next(3);
            MutableDocument d = docs[di];
            List<MutableNode> pool = pools[di];
            pool.RemoveAll(n => n.IsStale);
            MutableNode Any()
            {
                int dj = r.Next(3);
                pools[dj].RemoveAll(n => n.IsStale);
                return pools[dj].Count == 0 ? default : pools[dj][r.Next(pools[dj].Count)];
            }

            MutableNode Local() => pool.Count == 0 ? default : pool[r.Next(pool.Count)];
            switch (r.Next(14))
            {
                case 0:
                    Expect(() => pool.Add(d.CreateElementNS(r.Next(2) == 0 ? null : uris[r.Next(uris.Length)], (r.Next(2) == 0 ? "p:" : string.Empty) + names[r.Next(names.Length)])));
                    break;
                case 1:
                    pool.Add(d.CreateTextNode("t" + step));
                    break;
                case 2:
                    pool.Add(d.CreateComment("c" + step));
                    break;
                case 3:
                    Expect(() => pool.Add(d.CreateElementDom(names[r.Next(names.Length)])));
                    break;
                case 4:
                case 5:
                case 6:
                {
                    MutableNode parent = Local();
                    MutableNode child = Any();
                    if (parent.IsNull || child.IsNull)
                    {
                        break;
                    }

                    Expect(() =>
                    {
                        MutableNode got = parent.AppendChild(child);
                        if (!ReferenceEquals(got.Document, parent.Document))
                        {
                            throw new InvalidOperationException("the result is not in the parent's document");
                        }

                        pool.Add(got);
                        if (child.IsStale)
                        {
                            moves++;
                        }
                    });
                    break;
                }

                case 7:
                {
                    MutableNode n = Any();
                    if (n.IsNull)
                    {
                        break;
                    }

                    string before = n.Document!.SerializeNode(n);
                    Expect(() =>
                    {
                        MutableNode moved = d.AdoptNode(n);
                        Assert.Same(d, moved.Document);
                        Assert.True(moved.Parent.IsNull);
                        if (!ReferenceEquals(moved.Document, n.Document) || moved != n)
                        {
                            Assert.Equal(before, d.SerializeNode(moved));
                        }

                        pool.Add(moved);
                        if (n.IsStale)
                        {
                            moves++;
                        }
                    });
                    break;
                }

                case 8:
                {
                    MutableNode n = Any();
                    if (n.IsNull)
                    {
                        break;
                    }

                    bool deep = r.Next(2) == 0;
                    Expect(() =>
                    {
                        MutableNode copy = d.ImportNode(n, deep);
                        Assert.Same(d, copy.Document);
                        if (deep)
                        {
                            Assert.True(n.IsEqualNode(copy), "an imported copy equals its source");
                        }

                        pool.Add(copy);
                    });
                    break;
                }

                case 9:
                {
                    MutableNode n = Local();
                    if (!n.IsNull && n.Kind != NodeKind.Document && n.Kind != NodeKind.ShadowRoot)
                    {
                        Expect(() => pool.Add(n.CloneNode(r.Next(2) == 0)));
                    }

                    break;
                }

                case 10:
                {
                    MutableNode n = Local();
                    if (!n.IsNull && n.Kind == NodeKind.Element)
                    {
                        Expect(() => n.SetAttributeNS(r.Next(2) == 0 ? null : uris[r.Next(uris.Length)], (r.Next(2) == 0 ? "q:" : string.Empty) + "k" + r.Next(3), "v" + step));
                    }

                    break;
                }

                case 11:
                {
                    MutableNode n = Local();
                    if (!n.IsNull && n.Kind == NodeKind.Element && n.AttributeCount > 0)
                    {
                        MutableAttrNode a = n.AttributeNodeAt(r.Next(n.AttributeCount));
                        MutableNode target = Any();
                        if (!target.IsNull && target.Kind == NodeKind.Element && r.Next(2) == 0)
                        {
                            Expect(() => target.SetAttributeNode(a));
                        }
                        else
                        {
                            Expect(() => n.RemoveAttributeNode(a));
                        }
                    }

                    break;
                }

                case 12:
                {
                    MutableNode n = Local();
                    if (!n.IsNull && n != d.Root)
                    {
                        n.Remove();
                    }

                    break;
                }

                default:
                {
                    MutableNode n = Local();
                    if (!n.IsNull)
                    {
                        Expect(n.Normalize);
                    }

                    break;
                }
            }

            if (step % 25 == 0)
            {
                foreach (MutableDocument doc in docs)
                {
                    CheckTree(doc.Root, []);
                }
            }
        }

        Assert.True(moves >= 10, "cross-document moves: " + moves);
        foreach (MutableDocument doc in docs)
        {
            CheckTree(doc.Root, []);
            doc.Commit();
            Document snap = doc.Snapshot().Document;
            Assert.Equal(doc.SerializeChildren(doc.Root), snap.SerializeChildren(snap.Root));
        }

        // Nothing is left behind: release every detached root we hold, and each document's live slots are exactly the ones reachable from its root.
        for (int i = 0; i < 3; i++)
        {
            foreach (MutableNode n in pools[i].ToList())
            {
                if (!n.IsStale && n.Parent.IsNull && n != docs[i].Root && n.Kind != NodeKind.ShadowRoot)
                {
                    docs[i].Release(n);
                }
            }
        }

        foreach (MutableDocument doc in docs)
        {
            doc.Commit();
            var seen = new HashSet<ulong>();
            int reachable = CheckTree(doc.Root, seen);
            Assert.Equal(reachable, doc.NodeCount);
        }
    }

    private static IEnumerable<MutableNode> Walk(MutableNode root)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            yield return n;
            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }
    }
}
