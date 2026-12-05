using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// <c>AccessibilityTree.Update</c> over commits that attach shadow roots, assign slots, move nodes between hosts and slots, and edit
/// inside roots equals <c>Build</c> on the new snapshot.
/// </summary>
public sealed class ShadowMutableUpdateTests
{
    private static readonly string[] AttrNames = ["aria-label", "aria-labelledby", "role", "hidden", "id", "slot", "name", "aria-hidden", "inert", "title"];
    private static readonly string[] AttrValues = ["a", "b", "x1", "button", "heading", "true", "", "s1", "s2"];
    private static readonly string[] Tags = ["div", "span", "a", "button", "p", "li", "h2", "slot", "section", "x-w", "label", "input"];

    private static List<MutableNode> All(MutableDocument d)
    {
        var list = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind is NodeKind.Element or NodeKind.Text or NodeKind.ShadowRoot && n.Slot != d.Root.Slot)
            {
                list.Add(n);
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }

            if (n.Kind == NodeKind.Element && !n.ShadowRoot.IsNull)
            {
                stack.Push(n.ShadowRoot);
            }
        }

        return list;
    }

    private static void Edit(MutableDocument d, Random r)
    {
        List<MutableNode> all = All(d);
        List<MutableNode> els = [.. all.Where(n => n.Kind == NodeKind.Element && n.LocalName is not ("html" or "head" or "body"))];
        List<MutableNode> roots = [.. all.Where(n => n.Kind == NodeKind.ShadowRoot)];
        if (els.Count == 0)
        {
            return;
        }

        MutableNode e = els[r.Next(els.Count)];
        try
        {
            switch (r.Next(14))
            {
                case 0:
                case 1:
                    e.SetAttribute(AttrNames[r.Next(AttrNames.Length)], AttrValues[r.Next(AttrValues.Length)]);
                    break;
                case 2:
                    e.RemoveAttribute(AttrNames[r.Next(AttrNames.Length)]);
                    break;
                case 3:
                    if (e.IsShadowHost || e.IsShadowRoot)
                    {
                        break;
                    }

                    ShadowRootMode mode = r.Next(2) == 0 ? ShadowRootMode.Open : ShadowRootMode.Closed;
                    MutableNode root = e.AttachShadow(new ShadowRootInit(mode) { SlotAssignment = r.Next(3) == 0 ? SlotAssignmentMode.Manual : SlotAssignmentMode.Named, DelegatesFocus = r.Next(4) == 0 });
                    root.AppendChild(d.CreateElement("slot"));
                    MutableNode named = d.CreateElement("slot");
                    named.SetAttribute("name", "s1");
                    root.AppendChild(named);
                    break;
                case 4:
                {
                    MutableNode n = d.CreateElement(Tags[r.Next(Tags.Length)]);
                    n.AppendChild(d.CreateTextNode("t" + r.Next(9)));
                    (roots.Count > 0 && r.Next(2) == 0 ? roots[r.Next(roots.Count)] : els[r.Next(els.Count)]).AppendChild(n);
                    break;
                }

                case 5:
                    e.Remove();
                    break;
                case 6:
                {
                    MutableNode target = els[r.Next(els.Count)];
                    target.AppendChild(e);
                    break;
                }

                case 7:
                    if (roots.Count > 0)
                    {
                        MutableNode rt = roots[r.Next(roots.Count)];
                        if (rt.SlotAssignment == SlotAssignmentMode.Manual)
                        {
                            MutableNode slot = All(d).FirstOrDefault(n => n.Kind == NodeKind.Element && n.IsSlot && n.ContainingShadowRoot == rt);
                            MutableNode host = rt.Host;
                            if (!slot.IsNull && !host.IsNull && !host.FirstChild.IsNull)
                            {
                                slot.Assign(host.FirstChild);
                            }
                        }
                    }

                    break;
                case 8:
                    e.SetStyleProperty("display", r.Next(2) == 0 ? "none" : "block");
                    break;
                case 9:
                {
                    List<MutableNode> texts = [.. all.Where(n => n.Kind == NodeKind.Text)];
                    if (texts.Count > 0)
                    {
                        texts[r.Next(texts.Count)].SetData("w" + r.Next(50));
                    }

                    break;
                }

                case 10:
                    e.SetAttribute("slot", r.Next(2) == 0 ? "s1" : "");
                    break;
                case 11:
                    if (!e.IsShadowRoot)
                    {
                        e.SetInnerHtml("<b slot=s1>x</b><i>y</i>");
                    }

                    break;
                default:
                    e.SetAttribute("aria-labelledby", "x1");
                    break;
            }
        }
        catch (DomException)
        {
            // A hierarchy or state error changes nothing.
        }
    }

    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 8)];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Update_over_commits_with_roots_and_slots_equals_Build(int seed)
    {
        int steps = 0, incremental = 0, run = 0;
        foreach ((string name, string html) in ShadowTreeTests.ShadowPages().Concat([("plain", "<body><div id=x1>one</div><p>two</p><ul><li>a</li></ul></body>")]))
        {
            run++;
            var r = new Random((seed * 131) + run);
            MutableDocument d = MutableDocument.Parse(html);
            DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
            AccessibilityTree tree = AccessibilityTree.Build(d.Snapshot().Document, styles);
            for (int commit = 0; commit < 20; commit++)
            {
                for (int i = r.Next(1, 5); i > 0; i--)
                {
                    Edit(d, r);
                }

                DocumentCommit c = d.Commit();
                if (c.IsEmpty)
                {
                    continue;
                }

                RestyleResult rr = styles.Restyle(c);
                AccessibilityTree updated = tree.Update(c, rr);
                steps++;
                incremental += updated.UpdateInfo?.Incremental == true ? 1 : 0;
                // The reference is a build over the same styles the update used. Whether the live restyle of a root's stylesheet equals a fresh
                // cascade is the scoped cascade's own check (a <style> inside a root that changes under a commit is not restyled yet).
                AccessibilityTree built = AccessibilityTree.Build(c.Snapshot.Document, rr.Styles);
                string a = TreeDump.Of(updated), b = TreeDump.Of(built);
                Assert.True(a == b, $"{name} seed {seed} commit {commit}: {TreeDump.FirstDifference(a, b)}");
                tree = updated;
                styles = rr.Styles;
            }
        }

        Assert.True(steps > 20 && incremental > 0, incremental + " incremental of " + steps);
    }
}
