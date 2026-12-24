using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Restyle below a change, where elements only inherit something new and are not matched again: the result equals fresh styles.</summary>
public class InheritedRestyleTests
{
    private const string Body = "<body><div id=w class=w><p id=p class=t>x <span id=s>y</span></p><svg width=8 height=8><path d='M0 0h8'/></svg>"
        + "<div id=o class=own><i>z</i></div><a href=#>k</a></div>"
        + "<div id=h><template shadowrootmode=open><style>:host{--c:var(--v)} div{color:var(--c);margin:var(--m,1px)} ::slotted(b){color:var(--v)}</style>"
        + "<div><slot></slot></div></template><b>slotted</b></div></body>";

    [Theory]
    [InlineData("span{color:var(--v)}")]
    [InlineData("span{margin:var(--m,2px) 3px;border:var(--m) solid var(--v)}")]
    [InlineData("p{font-size:var(--m)} span{font-size:2em;margin-left:1em}")]
    [InlineData("p{--a:var(--v);--b:var(--a)} span{color:var(--b);--c:var(--none,var(--m))}")]
    [InlineData("span{color:var(--none,var(--v,blue));width:var(--none,4px)}")]
    [InlineData("@property --v{syntax:'<color>';inherits:false;initial-value:teal} span{color:var(--v)} p{--v:inherit}")]
    [InlineData("@property --m{syntax:'<length>';inherits:true;initial-value:0px} p{font-size:var(--m)} span{--m:2em;width:var(--m)}")]
    [InlineData("p{--v:green} span{--v:revert;color:var(--v)} i{--v:revert-layer;color:var(--v)}")]
    [InlineData(".w{container-type:inline-size} @container style(--v: red){span{width:1px}}")]
    [InlineData(".w{container-type:inline-size} @container (min-width:100px){span{color:var(--v)}}")]
    [InlineData(".w{container-type:var(--k,normal)} @container (min-width:10px){span{width:2px}}")]
    [InlineData(".w{container-type:inline-size;font-size:var(--m)} @container (min-width:20em){span{width:2px}}")]
    [InlineData(".w{container-type:inline-size} @container (min-width:var(--m)){span{width:2px}}")]
    [InlineData("span{animation:x 1s;color:var(--v)} @keyframes x{to{color:var(--v)}}")]
    [InlineData("p::before{content:'a';color:var(--v)} span::after{content:var(--t,'b')}")]
    [InlineData(".own{--v:blue;--m:1px;color:var(--v)} i{margin:var(--m)}")]
    [InlineData("p{writing-mode:var(--k,horizontal-tb)} span{margin-inline-start:var(--m)}")]
    [InlineData("p{display:var(--k,block)} span{color:var(--v)}")]
    public void A_change_of_a_root_variable_gives_the_fresh_styles(string rules)
    {
        var doc = MutableDocument.Parse("<!doctype html><html data-mode=a><head><style>:root{--v:black;--m:10px}"
            + "[data-mode=b]{--v:red;--m:30px;--k:vertical-rl;--t:'c'}" + rules + "</style></head>" + Body);
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        var options = new StyleSourceOptions();
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, options));
        styles.ComputeAll();

        foreach (string mode in new[] { "b", "a", "b" })
        {
            doc.DocumentElement.SetAttribute("data-mode", mode);
            DocumentCommit commit = doc.Commit();
            DocumentStyles before = styles;
            RestyleResult result = styles.Restyle(commit);
            styles = result.Styles;
            AssertOnlyCustomPropertiesDiffer(before, result);
            snapshot = commit.Snapshot;
            Assert.False(result.FullRecompute);
            AssertFresh(doc, snapshot, styles, options);
        }
    }

    private static void AssertOnlyCustomPropertiesDiffer(DocumentStyles before, RestyleResult result)
    {
        // No element is added or removed here, so the elements pair up in order; their indices need not. (The first snapshot still holds the
        // template of a declarative shadow root.)
        Node[] was = [.. DocumentStyles.AllElements(before.Document).Where(e => e.LocalName != "template")], isNow = [.. DocumentStyles.AllElements(result.Styles.Document)];
        Assert.Equal(was.Length, isNow.Length);
        var listed = result.CustomPropertiesOnly.ToHashSet();
        for (int i = 0; i < isNow.Length; i++)
        {
            if (!listed.Contains(isNow[i].Index))
            {
                continue;
            }

            ComputedStyle old = before.GetStyle(was[i]), now = result.Styles.GetStyle(isNow[i]);
            foreach (PropertyInfo property in PropertyTable.All)
            {
                Assert.True(old.GetComputedValue(property.Name) == now.GetComputedValue(property.Name), "#" + isNow[i].Index + " " + property.Name);
            }
        }
    }

    [Theory]
    [InlineData("link", "red")]
    [InlineData("style", "color:red")]
    public void A_link_below_a_body_with_a_link_colour_is_cascaded_again(string attribute, string value)
    {
        var doc = MutableDocument.Parse("<!doctype html><body link=blue><div><a href=#>k</a></div>");
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        var options = new StyleSourceOptions();
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, options));
        styles.ComputeAll();

        MutableNode body = doc.DocumentElement.LastChild;
        body.SetAttribute(attribute, value);
        body.SetAttribute("style", "color:green");
        DocumentCommit commit = doc.Commit();
        styles = styles.Restyle(commit).Styles;
        AssertFresh(doc, commit.Snapshot, styles, options);
    }

    [Theory]
    [InlineData("blue", "red")]
    [InlineData("blue", null)]
    [InlineData(null, "red")]
    public void A_change_of_the_body_link_colour_reaches_the_links(string? before, string? after)
    {
        var doc = MutableDocument.Parse("<!doctype html><body" + (before is null ? string.Empty : " link=" + before)
            + "><div><a href=#>k<b>x</b></a><a>n</a><map><area href=#></map></div><div id=host><template shadowrootmode=open><a href=#>s</a></template></div>");
        WorkingSnapshot snapshot = doc.Commit().Snapshot;
        var options = new StyleSourceOptions();
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, options));
        styles.ComputeAll();
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);

        MutableNode body = doc.DocumentElement.LastChild;
        if (after is null)
        {
            body.RemoveAttribute("link");
        }
        else
        {
            body.SetAttribute("link", after);
        }

        DocumentCommit commit = doc.Commit();
        RestyleResult result = styles.Restyle(commit);
        live = LiveDocumentStyles.Rebase(live, result, snapshot, commit.Snapshot).Styles;
        AssertFresh(doc, commit.Snapshot, result.Styles, options);

        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, doc.CreateStyleSourceOptions(commit.Snapshot, options));
        foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
        {
            Assert.Equal(fresh.GetStyle(e).GetComputedValue("color"), live.GetStyle(e).GetComputedValue("color"));
        }
    }

    private static void AssertFresh(MutableDocument doc, WorkingSnapshot snapshot, DocumentStyles styles, StyleSourceOptions options)
    {
        DocumentStyles fresh = DocumentStyles.Create(snapshot.Document, null, doc.CreateStyleSourceOptions(snapshot, options));
        foreach (Node e in DocumentStyles.AllElements(snapshot.Document))
        {
            Assert.True(styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)) is null, "<" + e.LocalName + "> #" + e.Index);
            foreach (PseudoElementKind kind in new[] { PseudoElementKind.Before, PseudoElementKind.After })
            {
                ComputedStyle? a = styles.GetPseudoStyle(e, kind), b = fresh.GetPseudoStyle(e, kind);
                Assert.Equal(a is null, b is null);
                Assert.True(a is null || a.FirstComputedDifference(b!) is null, "<" + e.LocalName + ">::" + kind);
            }
        }
    }
}
