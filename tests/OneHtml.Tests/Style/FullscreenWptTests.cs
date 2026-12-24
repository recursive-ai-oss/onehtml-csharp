using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The tests of web-platform-tests <c>fullscreen/rendering/</c> and <c>fullscreen/model/</c> (commit ffc4686d) whose subject is selectors, styles or the
/// removing steps, with the request for fullscreen written as the state a host sets. Each test names its file.
/// </summary>
public class FullscreenWptTests
{
    private static void Request(MutableDocument d, MutableNode e) => d.SetFormState(e, FormStateKind.Fullscreen, true);

    private static MutableNode Query(MutableDocument d, string selector) => d.Root.QuerySelector(selector);

    private static ComputedStyle Style(MutableDocument d, MutableNode e)
    {
        WorkingSnapshot s = d.Snapshot();
        return DocumentStyles.Create(s.Document, new StyleContext { FormState = d.GetFormStateOverrides(s) }).GetStyle(s.ToNode(e));
    }

    [Fact]
    public void Rendering_fullscreen_pseudo_class_support()
    {
        MutableDocument d = MutableDocument.Parse("<body>");
        MutableNode body = Query(d, "body");
        Assert.Throws<DomException>(() => body.Matches(":halfscreen"));
        Assert.False(body.Matches(":fullscreen"));
        Assert.True(Query(d, ":fullscreen").IsNull);
    }

    [Fact]
    public void Rendering_fullscreen_pseudo_class()
    {
        MutableDocument d = MutableDocument.Parse("<div><div></div></div>");
        MutableNode outer = Query(d, "div");
        MutableNode inner = outer.FirstChild;
        Request(d, outer);
        Assert.True(outer.Matches(":fullscreen"));
        Assert.False(inner.Matches(":fullscreen"));
        Request(d, inner);
        Assert.True(inner.Matches(":fullscreen"));
        Assert.True(outer.Matches(":fullscreen"));
    }

    [Fact]
    public void Rendering_fullscreen_ua_stylesheet()
    {
        MutableDocument d = MutableDocument.Parse(
            "<style>#ua-should-win{margin:42px;box-sizing:content-box}#author-important-object-fit:fullscreen{object-fit:cover!important}</style>" +
            "<div id=ua-should-win></div><div id=author-important-object-fit></div>");
        MutableNode win = Query(d, "#ua-should-win");
        MutableNode fit = Query(d, "#author-important-object-fit");
        Request(d, win);
        ComputedStyle cs = Style(d, win);
        foreach (string property in (string[])["margin-top", "margin-right", "margin-bottom", "margin-left"])
        {
            Assert.Equal("0px", cs.GetComputedValue(property));
        }

        Assert.Equal("border-box", cs.GetComputedValue("box-sizing"));
        Assert.Equal("contain", cs.GetComputedValue("object-fit"));
        Request(d, fit);
        Assert.Equal("cover", Style(d, fit).GetComputedValue("object-fit"));
    }

    [Fact]
    public void Rendering_ua_style_iframe()
    {
        MutableDocument d = MutableDocument.Parse("<style>iframe{border:1px solid blue;padding:1px;transform:scale(0.5)}</style><div id=ancestor><iframe></iframe></div>");
        MutableNode frame = Query(d, "iframe");
        ComputedStyle before = Style(d, frame);
        Assert.Equal("1px", before.GetComputedValue("border-left-width"));
        Assert.Equal("rgb(0, 0, 255)", before.GetComputedValue("border-left-color"));
        Request(d, frame);
        ComputedStyle after = Style(d, frame);
        foreach (string side in (string[])["top", "right", "bottom", "left"])
        {
            Assert.Equal("0px", after.GetComputedValue($"border-{side}-width"));
            Assert.Equal("none", after.GetComputedValue($"border-{side}-style"));
            Assert.Equal("rgb(0, 0, 0)", after.GetComputedValue($"border-{side}-color"));
            Assert.Equal("0px", after.GetComputedValue($"padding-{side}"));
        }

        Assert.Equal("none", after.GetComputedValue("transform"));
    }

    [Fact]
    public void Rendering_fullscreen_css_invalidation()
    {
        MutableDocument d = MutableDocument.Parse("<style>#pass{color:red}:root:fullscreen #pass{color:green}</style><div id=pass>Should be green</div>");
        WorkingSnapshot s = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s.Document));
        MutableNode pass = Query(d, "#pass");
        Assert.Equal("rgb(255, 0, 0)", live.GetStyle(s.ToNode(pass)).GetComputedValue("color"));
        live.ApplyFormState([FormStateChange.Fullscreen(s.Document.DocumentElement, true)]);
        Assert.Equal("rgb(0, 128, 0)", live.GetStyle(s.ToNode(pass)).GetComputedValue("color"));
    }

    [Fact]
    public void Rendering_backdrop_inherit()
    {
        MutableDocument d = MutableDocument.Parse("<style>body{--bg:red}div{--bg:green}div::backdrop{background:var(--bg)}</style><div></div>");
        MutableNode div = Query(d, "div");
        Request(d, div);
        WorkingSnapshot s = d.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(s.Document, new StyleContext { FormState = d.GetFormStateOverrides(s) });
        Assert.Equal("rgb(0, 128, 0)", styles.GetPseudoStyle(s.ToNode(div), PseudoElementKind.Backdrop)!.GetComputedValue("background-color"));
    }

    [Theory]
    // model/remove-single.html
    [InlineData("<div id=single></div>", new[] { "#single" }, "#single", "")]
    // model/remove-first.html
    [InlineData("<div id=first><div id=last></div></div>", new[] { "#first", "#last" }, "#first", "")]
    // model/remove-last.html
    [InlineData("<div id=first><div id=last></div></div>", new[] { "#first", "#last" }, "#last", "first")]
    // model/remove-parent.html
    [InlineData("<div id=parent><div id=child></div></div>", new[] { "#child" }, "#parent", "")]
    public void Model_removal(string page, string[] requested, string removed, string left)
    {
        MutableDocument d = MutableDocument.Parse(page);
        MutableNode[] elements = requested.Select(q => Query(d, q)).ToArray();
        foreach (MutableNode e in elements)
        {
            Request(d, e);
        }

        Query(d, removed).Remove();
        Assert.Equal(left, string.Join(' ', elements.Where(e => d.GetFormState(e, FormStateKind.Fullscreen) is true).Select(e => e.GetAttribute("id"))));
    }

    [Fact]
    public void Model_move_fullscreen_element()
    {
        MutableDocument d = MutableDocument.Parse("<div id=fullscreen-element></div><div id=new-parent></div>");
        MutableNode e = Query(d, "#fullscreen-element");
        Request(d, e);
        Assert.True(e.Matches(":fullscreen"));
        Query(d, "#new-parent").AppendChild(e);
        Assert.False(e.Matches(":fullscreen"));
    }
}
