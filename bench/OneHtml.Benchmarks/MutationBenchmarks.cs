using System;
using System.Collections.Generic;
using System.Text;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Engines;
using BenchmarkDotNet.Jobs;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Benchmarks;

/// <summary>
/// The state every mutable-document benchmark starts from: a generated list page with a stylesheet that uses structural,
/// sibling, descendant and state selectors, a styled and live-styled first snapshot, and k edits of one kind made but not
/// committed. The edits are made in the (untimed) iteration setup, so a row measures what happens at commit and after.
/// </summary>
public abstract class MutationBenchBase
{
    private const string Css =
        ".item{display:block;margin:2px}li:nth-child(odd){background-color:#eee}li:last-child{margin-bottom:0}.item.sel a{color:red}" +
        "li:hover a{text-decoration:underline}.item+.item{border-top:1px solid #ccc}a:focus-visible{outline:2px solid blue}.hide{display:none}" +
        "ul:empty{display:none}li:has(.flag){font-weight:bold}";

    private protected MutableDocument Doc = null!;
    private protected WorkingSnapshot From = null!;
    private protected DocumentStyles Styles = null!;
    private protected LiveDocumentStyles Live = null!;
    private protected AccessibilityTree Tree = null!;
    private protected List<MutableNode> Rows = [];
    private protected MutableNode List;
    private protected int Next;

    /// <summary>Rows in the list; three nodes per row, so 1,000 rows are about 3k nodes.</summary>
    [Params(1000, 3333)]
    public int RowCount { get; set; }

    /// <summary>The kind of edit: append, remove, move, attribute, class, text, style.</summary>
    [Params("append", "remove", "move", "attribute", "class", "text", "style")]
    public string Kind { get; set; } = "attribute";

    /// <summary>How many edits go into the transaction.</summary>
    [Params(1, 10, 100)]
    public int K { get; set; }

    protected void Prepare(bool buildTree)
    {
        var sb = new StringBuilder("<!DOCTYPE html><html><head><title>Bench</title><style>").Append(Css).Append("</style></head><body><ul id=\"list\">");
        for (int i = 0; i < RowCount; i++)
        {
            sb.Append("<li class=\"item\" id=\"r").Append(i).Append("\"><a href=\"/p/").Append(i).Append("\">Entry ").Append(i).Append("</a></li>");
        }

        sb.Append("</ul></body></html>");
        Doc = MutableDocument.Parse(sb.ToString());
        From = Doc.Snapshot();
        Styles = DocumentStyles.Create(From.Document);
        Live = LiveDocumentStyles.Create(Styles);
        Tree = buildTree ? AccessibilityTree.Build(From.Document, Styles) : null!;
        List = Doc.DocumentElement.LastChild.FirstChild;
        Rows.Clear();
        for (MutableNode li = List.FirstChild; !li.IsNull; li = li.NextSibling)
        {
            Rows.Add(li);
        }

        Next = RowCount;
    }

    /// <summary>Makes <see cref="K"/> edits of <see cref="Kind"/>, spread over the list, without committing.</summary>
    protected void Edit()
    {
        int step = Math.Max(1, Rows.Count / (K + 1));
        for (int e = 0; e < K; e++)
        {
            int at = Math.Min(Rows.Count - 1, (e + 1) * step);
            MutableNode row = Rows[at];
            switch (Kind)
            {
                case "append":
                {
                    MutableNode li = Doc.CreateElement("li");
                    li.SetAttribute("class", "item");
                    MutableNode a = Doc.CreateElement("a");
                    a.SetAttribute("href", "/p/new" + Next++);
                    a.AppendChild(Doc.CreateTextNode("Entry new"));
                    li.AppendChild(a);
                    List.AppendChild(li);
                    break;
                }

                case "remove":
                    row.Remove();
                    Rows[at] = default;
                    break;
                case "move":
                    List.InsertBefore(row, List.FirstChild);
                    break;
                case "attribute":
                    row.SetAttribute("data-x", "1");
                    break;
                case "class":
                    row.ToggleClass("sel");
                    break;
                case "text":
                    row.FirstChild.FirstChild.SetData("Changed " + e);
                    break;
                default:
                    row.SetStyleProperty("color", "red");
                    break;
            }
        }
    }
}

/// <summary><c>Commit()</c> alone for k edits: the net-effect change set, no snapshot.</summary>
[MemoryDiagnoser]
[SimpleJob(RunStrategy.Monitoring, warmupCount: 3, iterationCount: 15)]
public class CommitBenchmarks : MutationBenchBase
{
    /// <summary>Fresh state and k uncommitted edits.</summary>
    [IterationSetup]
    public void Setup()
    {
        Prepare(false);
        Edit();
    }

    /// <summary>Closes the transaction.</summary>
    [Benchmark]
    public DocumentCommit Commit() => Doc.Commit();
}

/// <summary>The flush a layout engine runs: commit, snapshot, seeded restyle and live-styles rebase.</summary>
[MemoryDiagnoser]
[SimpleJob(RunStrategy.Monitoring, warmupCount: 3, iterationCount: 15)]
public class FlushBenchmarks : MutationBenchBase
{
    /// <summary>Fresh state and k uncommitted edits.</summary>
    [IterationSetup]
    public void Setup()
    {
        Prepare(false);
        Edit();
    }

    /// <summary>Commit, snapshot, restyle, rebase.</summary>
    [Benchmark]
    public RebaseResult Flush()
    {
        DocumentCommit c = Doc.Commit();
        RestyleResult rr = Styles.Restyle(c);
        return LiveDocumentStyles.Rebase(Live, rr, From, c.Snapshot);
    }
}

/// <summary>The snapshot and the seeded restyle of the flush, without the rebase, to see where the time goes.</summary>
[MemoryDiagnoser]
[SimpleJob(RunStrategy.Monitoring, warmupCount: 3, iterationCount: 15)]
public class FlushPartsBenchmarks : MutationBenchBase
{
    private DocumentCommit _commit = null!;

    /// <summary>Fresh state and k edits, committed.</summary>
    [IterationSetup(Target = nameof(SnapshotOnly))]
    public void SetupSnapshot()
    {
        Prepare(false);
        Edit();
        _commit = Doc.Commit();
    }

    /// <summary>Fresh state, k edits committed and snapshotted.</summary>
    [IterationSetup(Target = nameof(RestyleOnly))]
    public void SetupRestyle()
    {
        SetupSnapshot();
        _ = _commit.Snapshot;
    }

    /// <summary>Builds the snapshot of the commit.</summary>
    [Benchmark]
    public WorkingSnapshot SnapshotOnly() => _commit.Snapshot;

    /// <summary>The seeded restyle.</summary>
    [Benchmark]
    public RestyleResult RestyleOnly() => Styles.Restyle(_commit);
}

/// <summary><c>AccessibilityTree.Update</c> after the flush's restyle.</summary>
[MemoryDiagnoser]
[SimpleJob(RunStrategy.Monitoring, warmupCount: 3, iterationCount: 15)]
public class AxUpdateBenchmarks : MutationBenchBase
{
    private DocumentCommit _commit = null!;
    private RestyleResult _restyle = null!;

    /// <summary>Fresh state with a tree, k edits committed, snapshotted and restyled.</summary>
    [IterationSetup]
    public void Setup()
    {
        Prepare(true);
        Edit();
        _commit = Doc.Commit();
        _restyle = Styles.Restyle(_commit);
    }

    /// <summary>Updates the tree.</summary>
    [Benchmark]
    public AccessibilityTree Update() => Tree.Update(_commit, _restyle);

    /// <summary>A full build on the new snapshot, for scale.</summary>
    [Benchmark]
    public AccessibilityTree FullBuild() => AccessibilityTree.Build(_commit.Snapshot.Document, _restyle.Styles);
}

/// <summary>The empty commit and the cost of reading the stable-identity maps.</summary>
[MemoryDiagnoser]
public class EmptyCommitBenchmarks
{
    private MutableDocument _doc = null!;
    private WorkingSnapshot _snapshot = null!;
    private MutableNode _node;

    /// <summary>A parsed 3k-node document with nothing pending.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var sb = new StringBuilder("<!DOCTYPE html><html><body><ul>");
        for (int i = 0; i < 1000; i++)
        {
            sb.Append("<li><a href=\"/p/").Append(i).Append("\">Entry</a></li>");
        }

        sb.Append("</ul></body></html>");
        _doc = MutableDocument.Parse(sb.ToString());
        _snapshot = _doc.Snapshot();
        _node = _doc.DocumentElement.LastChild.FirstChild.LastChild;
    }

    /// <summary>Nothing pending: expected 0 B.</summary>
    [Benchmark]
    public DocumentCommit EmptyCommit() => _doc.Commit();

    /// <summary>Handle to snapshot node: expected 0 B.</summary>
    [Benchmark]
    public Node ToNode() => _snapshot.ToNode(_node);
}
