using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A style is kept across a change only when it resolves as before, not merely when its value text reads the same.</summary>
public class KeptStyleTests
{
    [Theory]
    [InlineData("font-size:1.5em", "font-size")]
    [InlineData("font-size:120%", "font-size")]
    [InlineData("font-size:larger", "font-size")]
    [InlineData("font-weight:bolder", "font-weight")]
    [InlineData("font-size:1.5em;line-height:1.5em", "line-height")]
    [InlineData("font-size:1.5em;letter-spacing:1em", "letter-spacing")]
    [InlineData("font-size:1.5em;word-spacing:1em", "word-spacing")]
    [InlineData("font-size:1.5em;text-indent:1em", "text-indent")]
    public void An_element_that_stops_declaring_a_value_it_still_inherits_is_computed_again(string declaration, string property)
    {
        // Every first child has the declaration; a sheet put in front of the first one takes it from that one, which then inherits the same text.
        MutableDocument d = MutableDocument.Parse("<!doctype html><head><style>:first-child{" + declaration + "}</style></head><body><p>x");
        WorkingSnapshot before = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(before.Document, null, d.CreateStyleSourceOptions(before));
        styles.ComputeAll(TestContext.Current.CancellationToken);

        MutableNode head = d.DocumentElement.FirstChild;
        head.InsertBefore(d.CreateElement("style"), head.FirstChild);
        DocumentCommit commit = d.Commit();
        AssertFresh(d, commit, styles.Restyle(commit, TestContext.Current.CancellationToken).Styles, property);
    }

    [Theory]
    [InlineData("font-size:1.5em", "font-size")]
    [InlineData("font-weight:bolder", "font-weight")]
    public void A_media_change_that_makes_an_element_declare_the_value_it_inherited_computes_it_again(string declaration, string property)
    {
        Document document = Document.Parse("<style>div{" + declaration + "}@media (max-width:600px){p{" + declaration + "}}</style><div><p>x");
        DocumentStyles styles = DocumentStyles.Create(document);
        styles.ComputeAll(TestContext.Current.CancellationToken);
        Node p = document.DocumentElement.QuerySelector("p");

        foreach (double width in new[] { 500.0, 1280.0 })
        {
            StyleContext context = styles.Context.WithMedia(styles.Context.Media with { Width = width });
            styles = styles.WithContext(context, TestContext.Current.CancellationToken);
            styles.ComputeAll(TestContext.Current.CancellationToken);
            Assert.Equal(DocumentStyles.Create(document, context).GetStyle(p).GetComputedValue(property), styles.GetStyle(p).GetComputedValue(property));
        }
    }

    [Fact]
    public void Live_styles_rebuild_a_kept_style_from_what_it_declares_now()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><head><style>div{color:red} div:hover{color:blue}</style></head><body><div><p>x");
        WorkingSnapshot before = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(before.Document, null, d.CreateStyleSourceOptions(before));
        styles.ComputeAll(TestContext.Current.CancellationToken);

        // The paragraph now declares the color it inherited.
        MutableNode extra = d.CreateElement("style");
        extra.AppendChild(d.CreateTextNode("p{color:red}"));
        d.DocumentElement.FirstChild.AppendChild(extra);
        DocumentCommit commit = d.Commit();
        DocumentStyles restyled = styles.Restyle(commit, TestContext.Current.CancellationToken).Styles;

        LiveDocumentStyles live = LiveDocumentStyles.Create(restyled);
        Node p = commit.Snapshot.Document.DocumentElement.QuerySelector("p");
        live.ApplyState(ElementStateChange.Hover(p.ParentElement));
        Assert.Equal("rgb(255, 0, 0)", live.GetStyle(p).GetComputedValue("color"));
    }

    private static void AssertFresh(MutableDocument d, DocumentCommit commit, DocumentStyles styles, string property)
    {
        Document document = commit.Snapshot.Document;
        DocumentStyles fresh = DocumentStyles.Create(document, null, d.CreateStyleSourceOptions(commit.Snapshot));
        foreach (Node e in document.DocumentElement.QuerySelectorAll("*"))
        {
            Assert.Equal((e.LocalName, fresh.GetStyle(e).GetComputedValue(property)), (e.LocalName, styles.GetStyle(e).GetComputedValue(property)));
        }
    }
}
