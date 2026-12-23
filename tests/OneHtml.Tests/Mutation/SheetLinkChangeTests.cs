using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>Which changes to <c>link</c> elements count as style sheet changes: those a gather of the rules could tell apart.</summary>
public class SheetLinkChangeTests
{
    private const string Page = "<!doctype html><html><head id=h></head><body><div id=w><p>x</p></div><div id=o></div></body></html>";

    private int _resolved;
    private MutableDocument _doc = null!;
    private WorkingSnapshot _snapshot = null!;
    private DocumentStyles _styles = null!;

    private StyleSourceOptions Options => new()
    {
        BaseUrl = "https://example.test/",
        Resolver = url =>
        {
            _resolved++;
            int n = url[url.LastIndexOf('/') + 1] - '0';
            return new StylesheetResource("p{margin-left:" + (n + 1) + "px} div{padding-top:" + (n + 1) + "px}");
        },
    };

    private void Start(string page = Page)
    {
        _doc = MutableDocument.Create(Document.Parse(page), new MutableDocumentOptions { JournalCommits = 64 });
        _snapshot = _doc.Snapshot();
        _styles = DocumentStyles.Create(_snapshot.Document, options: Options);
        _styles.ComputeAll();
    }

    private MutableNode Link(string? rel, string href = "0.css")
    {
        MutableNode link = _doc.CreateElement("link");
        if (rel is not null)
        {
            link.SetAttribute("rel", rel);
        }

        link.SetAttribute("href", href);
        return link;
    }

    private MutableNode Find(string id) => MutableDocumentTests.Find(_doc, id);

    // Commits, restyles, checks the result against styles made from nothing, and answers whether the commit was marked.
    private bool Commit()
    {
        DocumentCommit c = _doc.Commit();
        RestyleResult r = _styles.Restyle(c);
        _styles = r.Styles;
        _snapshot = c.Snapshot;
        AssertFresh();
        return (c.Changes.Impact & StyleImpact.StyleSheets) != 0;
    }

    private void AssertFresh()
    {
        int before = _resolved;
        DocumentStyles fresh = DocumentStyles.Create(_snapshot.Document, options: _doc.CreateStyleSourceOptions(_snapshot, Options));
        foreach (Node e in _snapshot.Document.Root.DescendantElements)
        {
            Assert.True(_styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null, "<" + e.LocalName + "> #" + e.Index);
        }

        _resolved = before;
    }

    [Theory]
    [InlineData("modulepreload")]
    [InlineData("preload")]
    [InlineData("icon")]
    [InlineData("shortcut icon")]
    [InlineData("canonical")]
    [InlineData("alternate stylesheet")]
    [InlineData("")]
    [InlineData(null)]
    public void A_link_that_supplies_no_sheet_is_not_a_style_sheet_change(string? rel)
    {
        Start("<!doctype html><head id=h><link rel=stylesheet href=1.css></head><body><div id=w><p>x</p></div><div id=o></div>");
        _resolved = 0;

        MutableNode link = Link(rel);
        Find("h").AppendChild(link);
        Assert.False(Commit(), "insert");
        link.SetAttribute("href", "2.css");
        Assert.False(Commit(), "attribute");
        Find("o").AppendChild(link);
        Assert.False(Commit(), "move");
        link.Remove();
        Assert.False(Commit(), "remove");

        MutableNode holder = _doc.CreateElement("section");
        holder.AppendChild(link);
        Find("w").AppendChild(holder);
        Assert.False(Commit(), "insert subtree");
        Find("o").AppendChild(holder);
        Assert.False(Commit(), "move subtree");
        holder.Remove();
        _doc.Release(holder);
        Assert.False(Commit(), "released subtree");
        Assert.Equal(0, _resolved);
    }

    [Theory]
    [InlineData("preload", "stylesheet")]
    [InlineData("stylesheet", "preload")]
    [InlineData("stylesheet", "alternate stylesheet")]
    [InlineData("alternate stylesheet", "stylesheet")]
    [InlineData(null, "StyleSheet")]
    [InlineData("preload", "next\tSTYLESHEET")]
    [InlineData("other stylesheet", null)]
    public void Changing_rel_to_or_from_a_style_sheet_link_is_one(string? from, string? to)
    {
        Start();
        MutableNode link = Link(from);
        Find("h").AppendChild(link);
        Commit();
        if (to is null)
        {
            link.RemoveAttribute("rel");
        }
        else
        {
            link.SetAttribute("rel", to);
        }

        Assert.True(Commit());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_sheet_link_that_changes_rel_and_leaves_in_one_commit_is_one(bool inSubtree, bool release)
    {
        Start();
        MutableNode link = Link("stylesheet");
        MutableNode holder = _doc.CreateElement("section");
        holder.AppendChild(link);
        Find("w").AppendChild(holder);
        Assert.True(Commit());

        MutableNode gone = inSubtree ? holder : link;
        link.SetAttribute("rel", "preload");
        gone.Remove();
        if (release)
        {
            _doc.Release(gone);
        }

        Assert.True(Commit());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Removing_and_releasing_a_sheet_link_is_one(bool inSubtree)
    {
        Start();
        MutableNode link = Link("stylesheet");
        MutableNode holder = _doc.CreateElement("section");
        holder.AppendChild(link);
        Find("w").AppendChild(holder);
        Commit();
        MutableNode gone = inSubtree ? holder : link;
        gone.Remove();
        _doc.Release(gone);
        Assert.True(Commit());
    }

    [Fact]
    public void ChangesSince_compares_the_ends_when_a_sheet_link_was_changed_and_released_over_several_commits()
    {
        Start();
        MutableNode link = Link("stylesheet");
        Find("w").AppendChild(link);
        Commit();
        WorkingSnapshot s0 = _snapshot;
        link.SetAttribute("rel", "preload");
        Commit();
        link.Remove();
        Assert.False(Commit());
        _doc.Release(link);
        Find("o").SetAttribute("title", "t");
        Commit();
        Assert.NotEqual(0, (int)(_doc.ChangesSince(s0).Impact & StyleImpact.StyleSheets));
    }

    [Fact]
    public void A_link_the_host_holds_a_sheet_for_is_one()
    {
        Start();
        MutableNode link = Link("stylesheet", "missing");
        link.OwnSheet = ElementSheet.FromText("p{margin-left:9px}");
        Find("h").AppendChild(link);
        Assert.True(Commit());
        link.Remove();
        Assert.True(Commit());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void Styles_after_random_link_style_and_rel_changes_equal_fresh_styles(int seed)
    {
        string?[] rels = ["stylesheet", "preload", "modulepreload", "icon", "alternate stylesheet", "STYLESHEET next", "", null];
        var random = new Random(seed);
        Start();
        var nodes = new List<MutableNode>();
        string sheets = SheetList();
        WorkingSnapshot first = _snapshot;
        string firstSheets = sheets;
        for (int commit = 0; commit < 80; commit++)
        {
            for (int step = random.Next(1, 5); step > 0; step--)
            {
                nodes.RemoveAll(n => n.IsStale);
                MutableNode n = nodes.Count == 0 ? default : nodes[random.Next(nodes.Count)];
                MutableNode parent = Find(random.Next(3) switch { 0 => "h", 1 => "w", _ => "o" });
                switch (nodes.Count == 0 ? 0 : random.Next(9))
                {
                    case 0:
                        if (random.Next(4) == 0)
                        {
                            MutableNode style = _doc.CreateElement("style");
                            style.SetTextContent("p{text-indent:" + random.Next(1, 9) + "px}");
                            nodes.Add(style);
                        }
                        else if (random.Next(5) == 0)
                        {
                            nodes.Add(_doc.CreateElement("section"));
                        }
                        else
                        {
                            nodes.Add(Link(rels[random.Next(rels.Length)], random.Next(4) + ".css"));
                        }

                        break;
                    case 1:
                    case 2:
                        // Sometimes into another of the created nodes, so links travel inside subtrees.
                        MutableNode into = random.Next(4) == 0 ? nodes.FirstOrDefault(x => x.LocalName == "section" && x != n) : default;
                        if (n.LocalName != "section" || into.IsNull)
                        {
                            (into.IsNull ? parent : into).AppendChild(n);
                        }

                        break;
                    case 3:
                        n.Remove();
                        break;
                    case 4:
                    case 5:
                        if (n.LocalName == "link")
                        {
                            if (rels[random.Next(rels.Length)] is { } rel)
                            {
                                n.SetAttribute("rel", rel);
                            }
                            else
                            {
                                n.RemoveAttribute("rel");
                            }
                        }

                        break;
                    case 6:
                        if (n.LocalName == "link")
                        {
                            n.SetAttribute("href", random.Next(4) + ".css");
                        }

                        break;
                    case 7:
                        n.Remove();
                        _doc.Release(n);
                        break;
                    default:
                        parent.SetAttribute("title", "t" + random.Next(3));
                        break;
                }
            }

            if (!_doc.HasPendingChanges)
            {
                continue;
            }

            bool marked = Commit();
            string now = SheetList();
            Assert.True(marked || now == sheets, "seed " + seed + " commit " + commit + ": the sheets changed unmarked");
            sheets = now;
            Assert.True(now == firstSheets || (_doc.ChangesSince(first).Impact & StyleImpact.StyleSheets) != 0, "since, commit " + commit);
            if (commit % 7 == 6)
            {
                (first, firstSheets) = (_snapshot, sheets);
            }
        }
    }

    // The elements that supply a sheet, in document order, with what decides which sheet.
    private string SheetList()
    {
        var sb = new StringBuilder();
        foreach (Node e in _snapshot.Document.Root.DescendantElements)
        {
            if (e.LocalName == "style")
            {
                sb.Append(_snapshot.ToMutable(e).Key).Append(':').Append(e.TextContent).Append(';');
            }
            else if (e.LocalName == "link" && MutationOracle.IsSheetRel(e.GetAttribute("rel")))
            {
                sb.Append(_snapshot.ToMutable(e).Key).Append(':').Append(e.GetAttribute("href")).Append(';');
            }
        }

        return sb.ToString();
    }
}
