using RecursiveAI.OneHtml.Editing;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

public sealed class AnnotationXmlContextTests
{
    // HTML 13.2.6 "HTML integration point": a MathML annotation-xml element whose encoding attribute is text/html or application/xhtml+xml.
    // As the context of the fragment case, an a element in such an element is an HTML one; in any other annotation-xml it is a MathML one.
    private static ElementNamespace ChildNamespace(MutableNode context)
    {
        context.SetInnerHtml("<a></a>");
        return context.FirstChild.Namespace;
    }

    private static MutableNode Annotation(MutableDocument d) => d.Root.QuerySelector("annotation-xml");

    [Theory]
    [InlineData("text/html")]
    [InlineData("Application/XHTML+xml")]
    public void OneMadeByInnerHtmlIsAnIntegrationPoint(string encoding)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>");
        MutableNode body = d.Root.QuerySelector("body");
        body.SetInnerHtml($"<math><annotation-xml encoding='{encoding}'></annotation-xml></math>");
        Assert.Equal(ElementNamespace.Html, ChildNamespace(Annotation(d)));
    }

    [Fact]
    public void OneMadeByScriptIsDecidedByItsAttribute()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>");
        MutableNode e = d.CreateElement("annotation-xml", ElementNamespace.MathMl);
        Assert.Equal(ElementNamespace.MathMl, ChildNamespace(e));
        e.SetAttribute("encoding", "text/html");
        Assert.Equal(ElementNamespace.Html, ChildNamespace(e));
    }

    [Theory]
    [InlineData("<math><annotation-xml encoding=text/html></annotation-xml></math>", "text/plain", ElementNamespace.MathMl)]
    [InlineData("<math><annotation-xml encoding=text/html></annotation-xml></math>", null, ElementNamespace.MathMl)]
    [InlineData("<math><annotation-xml></annotation-xml></math>", "text/html", ElementNamespace.Html)]
    public void AnAttributeChangedAfterwardsDecides(string markup, string? encoding, ElementNamespace expected)
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>" + markup);
        MutableNode e = Annotation(d);
        if (encoding is null)
        {
            e.RemoveAttribute("encoding");
        }
        else
        {
            e.SetAttribute("encoding", encoding);
        }

        // The snapshot's context, which DocumentEditor and callers of ParseFragment use, agrees.
        Node snapshot = d.Commit().Snapshot.ToNode(e);
        Assert.Equal(expected == ElementNamespace.Html, FragmentContext.FromElement(snapshot).IsHtmlIntegrationPoint);
        Assert.Equal(expected, ChildNamespace(e));
    }

    [Fact]
    public void AnEditAfterTheEncodingChangedParsesByTheNewValue()
    {
        Document d = Document.Parse("<!doctype html><body><math><annotation-xml></annotation-xml></math>");
        var editor = new DocumentEditor(d);
        Node e = d.Root.QuerySelector("annotation-xml");
        editor.SetAttribute(e, "encoding", "text/html");
        editor.Append(e, "<a></a>");
        Document edited = editor.Apply().Document!;
        Assert.Equal(ElementNamespace.Html, edited.Root.QuerySelector("annotation-xml").FirstChild.Namespace);
    }
}
