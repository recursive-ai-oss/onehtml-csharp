using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// The change records of an incremental update equal what comparing fresh trees finds, and they are enough: a model kept up to date from the
/// records alone ends equal to the fresh tree after every commit of a random edit run.
/// </summary>
public sealed class AxChangesTests
{
    public static TheoryData<int> Seeds() => [.. Enumerable.Range(1, 12)];

    // A node's identity across snapshots: the stable handle of its DOM node, and for generated nodes the host's with the position among the host's.
    internal static Dictionary<AxNode, string> Keys(AccessibilityTree tree, WorkingSnapshot snap)
    {
        var keys = new Dictionary<AxNode, string>();
        var generated = new Dictionary<string, int>();
        foreach (AxNode n in tree.Nodes)
        {
            if (n.Kind == AxNodeKind.Document)
            {
                keys[n] = "doc";
                continue;
            }

            string host = snap.ToMutable(n.DomNode).Key.ToString();
            if (n.Kind == AxNodeKind.Generated)
            {
                generated.TryGetValue(host, out int at);
                generated[host] = at + 1;
                keys[n] = host + "#g" + at;
            }
            else
            {
                keys[n] = host;
            }
        }

        return keys;
    }

    // Everything the records report about one node, as one line.
    private static string Signature(AxNode n)
    {
        var sb = new StringBuilder();
        sb.Append(n.InternalRole ?? n.Role).Append('|').Append(n.Name.Value).Append('|').Append(n.Description.Value).Append('|').Append(n.IsIgnored)
            .Append('|').Append(n.Hidden.Reasons).Append('|').Append(n.Focus.IsFocusable).Append(n.Focus.IsTabbable).Append('|');
        foreach (AxRelation r in n.Relations)
        {
            sb.Append(r.Kind).Append('=').AppendJoin(' ', r.Elements.Select(e => e.Id)).Append('?').AppendJoin(' ', r.BrokenIds).Append(';');
        }

        sb.Append('|');
        // The records leave out changes of position only, so a consumer that follows them keeps the other states; positions are read live.
        foreach ((string k, string v) in TreeDiff.StateEntries(n.States, false))
        {
            sb.Append(k).Append('=').Append(v).Append(';');
        }

        return sb.ToString();
    }

    // The positions of every node as a read gives them, which must equal a fresh build's.
    private static string Positions(AccessibilityTree tree, Dictionary<AxNode, string> keys) =>
        string.Join('\n', tree.Nodes.Where(n => n.Kind == AxNodeKind.Element).Select(n => keys[n] + " " + string.Join(';', TreeDiff.StateEntries(n.States).Where(e => Array.IndexOf(TreeDiff.PositionNames, e.Name) >= 0).Select(e => e.Name + "=" + e.Value))).OrderBy(x => x, StringComparer.Ordinal));

    internal static string Records(AxChanges c, Dictionary<AxNode, string> before, Dictionary<AxNode, string> after)
    {
        var sb = new StringBuilder();
        sb.Append("added ").AppendJoin(',', c.Added.Select(n => after[n])).AppendLine();
        sb.Append("addedRoots ").AppendJoin(',', c.AddedRoots.Select(n => after[n])).AppendLine();
        sb.Append("removed ").AppendJoin(',', c.Removed.Select(n => before[n])).AppendLine();
        sb.Append("removedRoots ").AppendJoin(',', c.RemovedRoots.Select(n => before[n])).AppendLine();
        foreach (AxMove m in c.Moved)
        {
            sb.Append("moved ").Append(after[m.After]).Append(' ').Append(m.OldParent is null ? "-" : before[m.OldParent]).Append("->").Append(m.NewParent is null ? "-" : after[m.NewParent]).AppendLine();
        }

        foreach (AxChildListChange l in c.ChildLists)
        {
            sb.Append("children ").Append(after[l.After]).Append(" +").AppendJoin(',', l.Added.Select(n => after[n])).Append(" -").AppendJoin(',', l.Removed.Select(n => before[n])).Append(l.Reordered ? " reordered" : "").AppendLine();
        }

        foreach (AxNodeChange ch in c.Changed)
        {
            sb.Append("changed ").Append(after[ch.After]).Append(' ').AppendJoin(',', ch.Properties.Select(p => p.Property + ":" + p.OldValue + ">" + p.NewValue)).AppendLine();
        }

        return sb.ToString();
    }

    // The tree as a consumer that only follows the records keeps it: per node its parent, its children in order and its properties.
    private sealed class Model
    {
        public readonly Dictionary<string, (string? Parent, List<string> Children, string Sig)> Nodes = [];

        public static Model Of(AccessibilityTree tree, Dictionary<AxNode, string> keys)
        {
            var m = new Model();
            foreach (AxNode n in tree.Nodes)
            {
                m.Nodes[keys[n]] = (n.Parent is null ? null : keys[n.Parent], [.. n.Children.Select(c => keys[c])], Signature(n));
            }

            return m;
        }

        public void Apply(AxChanges c, Dictionary<AxNode, string> before, Dictionary<AxNode, string> after)
        {
            foreach (AxNode r in c.Removed)
            {
                Nodes.Remove(before[r]);
            }

            foreach (AxNode a in c.Added)
            {
                Nodes[after[a]] = (a.Parent is null ? null : after[a.Parent], [.. a.Children.Select(k => after[k])], Signature(a));
            }

            foreach (AxMove mv in c.Moved)
            {
                (string? _, List<string> kids, string sig) = Nodes[after[mv.After]];
                Nodes[after[mv.After]] = (mv.NewParent is null ? null : after[mv.NewParent], kids, sig);
            }

            foreach (AxChildListChange l in c.ChildLists)
            {
                (string? parent, List<string> _, string sig) = Nodes[after[l.After]];
                Nodes[after[l.After]] = (parent, [.. l.After.Children.Select(k => after[k])], sig);
            }

            foreach (AxNodeChange ch in c.Changed)
            {
                (string? parent, List<string> kids, string _) = Nodes[after[ch.After]];
                Nodes[after[ch.After]] = (parent, kids, Signature(ch.After));
            }
        }

        public string Dump() => string.Join('\n', Nodes.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + " <" + p.Value.Parent + " [" + string.Join(',', p.Value.Children) + "] " + p.Value.Sig));
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Records_of_an_update_equal_the_comparison_of_fresh_trees_and_rebuild_a_model(int seed)
    {
        int commits = 0;
        int nonEmpty = 0;
        int run = 0;
        foreach (string html in MutableUpdateTests.Starts())
        {
            run++;
            var r = new Random(seed * 131 + run);
            MutableDocument d = MutableDocument.Parse(html);
            WorkingSnapshot snap = d.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snap.Document);
            AccessibilityTree tree = AccessibilityTree.Build(snap.Document, styles);
            Dictionary<AxNode, string> keys = Keys(tree, snap);
            Model model = Model.Of(tree, keys);
            for (int commit = 0; commit < 25; commit++)
            {
                for (int i = r.Next(1, 6); i > 0; i--)
                {
                    MutableUpdateTests.Edit(d, r);
                }

                DocumentCommit c = d.Commit();
                if (c.IsEmpty)
                {
                    continue;
                }

                commits++;
                WorkingSnapshot next = c.Snapshot;
                RestyleResult rr = styles.Restyle(c);
                AxUpdate update = tree.UpdateWithChanges(c, rr);
                var nextKeys = Keys(update.Tree, next);

                // Fresh trees of the two snapshots, compared the long way.
                AccessibilityTree freshBefore = AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document));
                AccessibilityTree freshAfter = AccessibilityTree.Build(next.Document, DocumentStyles.Create(next.Document));
                AxChanges expected = AxChanges.Compute(freshBefore, freshAfter, c.Changes.ToChangeSet(snap, next));
                string label = "seed " + seed + " page " + run + " commit " + commit;
                string want = Records(expected, Keys(freshBefore, snap), Keys(freshAfter, next));
                string got = Records(update.Changes, keys, nextKeys);
                if (want != got)
                {
                    System.IO.File.WriteAllText(System.IO.Path.Combine(AppContext.BaseDirectory, "axfail.txt"), snap.Document.SerializeChildren(snap.Document.Root) + "\n=== after\n" + next.Document.SerializeChildren(next.Document.Root) + "\n=== want\n" + want + "\n=== got\n" + got + "\ninfo " + update.Tree.UpdateInfo?.Patched + update.Tree.UpdateInfo?.PatchDeclined);
                }

                Assert.True(want == got, label + ": " + TreeDump.FirstDifference(want, got));
                if (!update.Changes.IsEmpty)
                {
                    nonEmpty++;
                }

                model.Apply(update.Changes, keys, nextKeys);
                string fresh = Model.Of(freshAfter, Keys(freshAfter, next)).Dump();
                string patched = model.Dump();
                Assert.True(fresh == patched, label + ": model " + TreeDump.FirstDifference(fresh, patched));
                string wantPositions = Positions(freshAfter, Keys(freshAfter, next));
                string gotPositions = Positions(update.Tree, nextKeys);
                Assert.True(wantPositions == gotPositions, label + ": positions " + TreeDump.FirstDifference(wantPositions, gotPositions));

                tree = update.Tree;
                styles = rr.Styles;
                snap = next;
                keys = nextKeys;
            }
        }

        Assert.True(commits > 20 && nonEmpty > commits / 3, nonEmpty + " non-empty of " + commits);
    }
}
