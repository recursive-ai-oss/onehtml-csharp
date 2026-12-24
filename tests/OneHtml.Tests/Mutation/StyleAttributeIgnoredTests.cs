using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>A marked element's style attribute takes no part in the cascade; everything else reads it as before.</summary>
public class StyleAttributeIgnoredTests
{
    private const string Page =
        "<!doctype html><html><head><style>p{color:blue;--c:navy}p[style] em{font-weight:900}div:has(> [style]) i{color:teal}p::before{content:'x';color:var(--c)}</style></head>"
        + "<body><div id=d><p id=p style=\"color:red!important;--c:green;font-size:20px\"><span id=s>a</span><em id=e>b</em></p><p id=q style=\"color:red!important;--c:green;font-size:20px\">t</p><i id=i>i</i></div></body></html>";

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static string Read(DocumentStyles styles, string id, string property = "color") =>
        styles.GetStyle(styles.Document.GetElementById(id)).GetPropertyValue(property);

    private static (MutableDocument Document, DocumentStyles Styles) Start()
    {
        MutableDocument d = MutableDocument.Parse(Page);
        return (d, DocumentStyles.Create(d.Snapshot().Document));
    }

    // Commits, restyles and compares with a full computation of the new snapshot.
    private static RestyleResult Step(MutableDocument d, ref DocumentStyles styles)
    {
        DocumentCommit commit = d.Commit();
        Assert.False(commit.IsEmpty);
        RestyleResult result = styles.Restyle(commit);
        styles = result.Styles;
        DocumentStyles full = DocumentStyles.Create(commit.Snapshot.Document);
        foreach (var e in full.Document.Root.DescendantElements)
        {
            Assert.Null(styles.GetStyle(e).FirstComputedDifference(full.GetStyle(e)));
        }

        return result;
    }

    [Fact]
    public void The_cascade_skips_the_attribute_and_nothing_else_changes()
    {
        (MutableDocument d, DocumentStyles styles) = Start();
        MutableNode p = Find(d, "p");
        Assert.Equal("red", Read(styles, "s"));
        string html = d.Snapshot().Document.SerializeNode(d.Snapshot().Document.Root);

        d.SetStyleAttributeIgnored(p, true);
        RestyleResult result = Step(d, ref styles);

        Assert.True(d.IsStyleAttributeIgnored(p));
        Assert.False(result.FullRecompute);
        var now = styles.Document;
        Assert.True(now.GetElementById("p").IsStyleAttributeIgnored);
        Assert.False(now.GetElementById("q").IsStyleAttributeIgnored);
        int[] expected = [now.GetElementById("p").Index, now.GetElementById("s").Index, now.GetElementById("e").Index];
        Assert.Equal(expected.Order(), result.RestyledElements.Order());
        Assert.Equal("blue", Read(styles, "p"));
        Assert.Equal("blue", Read(styles, "s"));
        Assert.Equal("navy", Read(styles, "s", "--c"));
        Assert.Equal("medium", Read(styles, "p", "font-size"));
        Assert.Equal("red", Read(styles, "q"));

        // The attribute is still there for scripts, selectors and serialization.
        Assert.StartsWith("color:red", p.GetAttribute("style"), StringComparison.Ordinal);
        Assert.Equal("900", Read(styles, "e", "font-weight"));
        Assert.Equal("teal", Read(styles, "i"));
        Assert.True(now.GetElementById("p").Matches("[style]"));
        Assert.True(now.GetElementById("d").Matches(":has(> [style])"));
        Assert.Equal(html, now.SerializeNode(now.Root));

        d.SetStyleAttributeIgnored(p, true);
        Assert.False(d.HasPendingChanges);
        Assert.True(d.Commit().IsEmpty);

        d.SetStyleAttributeIgnored(p, false);
        Step(d, ref styles);
        Assert.False(d.IsStyleAttributeIgnored(p));
        Assert.Equal("red", Read(styles, "s"));
    }

    [Fact]
    public void The_mark_stays_through_attribute_changes_and_moves()
    {
        (MutableDocument d, DocumentStyles styles) = Start();
        MutableNode p = Find(d, "p");
        d.SetStyleAttributeIgnored(p, true);
        Step(d, ref styles);

        // Attribute values only, so the snapshot is made from the one before.
        p.SetAttribute("style", "color:lime");
        Step(d, ref styles);
        Assert.Equal("blue", Read(styles, "p"));

        p.RemoveAttribute("style");
        p.SetAttribute("style", "color:lime");
        Step(d, ref styles);
        Assert.Equal("blue", Read(styles, "p"));

        MutableNode i = Find(d, "i");
        i.AppendChild(p);
        Step(d, ref styles);
        Assert.Equal("blue", Read(styles, "p"));

        p.Remove();
        Step(d, ref styles);
        i.AppendChild(p);
        Step(d, ref styles);
        Assert.True(d.IsStyleAttributeIgnored(p));
        Assert.Equal("blue", Read(styles, "p"));
    }

    [Fact]
    public void An_element_marked_before_it_is_inserted_never_gets_the_attribute_applied()
    {
        (MutableDocument d, DocumentStyles styles) = Start();
        MutableNode n = d.CreateElement("b");
        n.SetAttribute("id", "n");
        n.SetAttribute("style", "color:red");
        d.SetStyleAttributeIgnored(n, true);
        d.Commit();
        styles = DocumentStyles.Create(d.Snapshot().Document);
        Find(d, "d").AppendChild(n);
        Step(d, ref styles);
        Assert.Equal("CanvasText", Read(styles, "n"));
    }

    [Fact]
    public void Copies_start_without_the_mark_and_adoption_keeps_it()
    {
        (MutableDocument d, _) = Start();
        MutableNode p = Find(d, "p");
        d.SetStyleAttributeIgnored(p, true);
        d.Commit();

        Assert.False(d.IsStyleAttributeIgnored(p.CloneNode(deep: true)));
        Assert.False(d.IsStyleAttributeIgnored(d.Import(d.Snapshot().ToNode(p))));
        MutableDocument other = MutableDocument.Parse("<!doctype html><body>");
        Assert.False(other.IsStyleAttributeIgnored(other.ImportNode(p, deep: true)));
        MutableDocument copy = d.CloneDocument();
        Assert.False(copy.IsStyleAttributeIgnored(Find(copy, "p")));
        MutableDocument again = MutableDocument.Create(d.Snapshot().Document);
        Assert.False(again.IsStyleAttributeIgnored(Find(again, "p")));

        MutableNode adopted = other.AdoptNode(p);
        Assert.True(other.IsStyleAttributeIgnored(adopted));
        MutableNode moved = d.DocumentElement.LastChild.AppendChild(adopted);
        Assert.True(d.IsStyleAttributeIgnored(moved));
    }

    [Fact]
    public void Changes_over_several_commits_and_another_context_keep_skipping_the_attribute()
    {
        (MutableDocument d, DocumentStyles styles) = Start();
        WorkingSnapshot from = d.Snapshot();
        d.SetStyleAttributeIgnored(Find(d, "p"), true);
        d.Commit().GetSnapshot(default);
        Find(d, "i").SetAttribute("class", "x");
        d.Commit();
        DocumentChanges changes = d.ChangesSince(from);
        Assert.Equal([Find(d, "p")], changes.StyleAttributeIgnoredChanged);
        styles = styles.Restyle(changes, from, d.Snapshot()).Styles;
        Assert.Equal("blue", Read(styles, "p"));

        DocumentStyles hovered = styles.WithContext(styles.Context with { Hover = styles.Document.GetElementById("s") });
        Assert.Equal("blue", Read(hovered, "s"));
    }

    [Fact]
    public void Elements_in_shadow_trees_can_be_marked_and_other_nodes_cannot()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=h><template shadowrootmode=open><b style=color:red>x</b></template></div>t");
        DocumentStyles styles = DocumentStyles.Create(d.Snapshot().Document);
        MutableNode b = Find(d, "h").ShadowRoot.FirstChild;
        d.SetStyleAttributeIgnored(b, true);
        DocumentCommit commit = d.Commit();
        styles = styles.Restyle(commit).Styles;
        Assert.Equal("CanvasText", styles.GetStyle(commit.Snapshot.ToNode(b)).GetPropertyValue("color"));

        Assert.Throws<ArgumentException>(() => d.SetStyleAttributeIgnored(d.DocumentElement.LastChild.LastChild, true));
        Assert.Throws<ArgumentException>(() => d.SetStyleAttributeIgnored(default, true));
        Assert.Throws<DomException>(() => MutableDocument.Parse("x").SetStyleAttributeIgnored(b, true));
    }
}
