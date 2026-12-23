using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Viewport lengths in media queries: resolved against the viewport of each evaluation (Media Queries 4 section 1.3).</summary>
public class MediaViewportUnitTests
{
    private static MediaFeatures Size(double width, double height) => MediaFeatures.Default with { Width = width, Height = height };

    [Theory]
    [InlineData("(min-width: 101vw)", false)]
    [InlineData("(min-width: 100vw)", true)]
    [InlineData("(min-width: 200vh)", false)]
    [InlineData("(width: 160vh)", true)]
    [InlineData("(width: 100svw)", true)]
    [InlineData("(width: 100lvw)", true)]
    [InlineData("(width: 100dvw)", true)]
    [InlineData("(width: 100vi)", true)]
    [InlineData("(height: 100vb)", true)]
    [InlineData("(width: 160vmin)", true)]
    [InlineData("(width: 100vmax)", true)]
    [InlineData("(width: 100cqw)", true)]
    [InlineData("(min-width: 101cqw)", false)]
    [InlineData("(max-width: calc(100vh + 480px))", true)]
    [InlineData("(min-width: calc(100vh + 481px))", false)]
    [InlineData("(width > 99vw)", true)]
    [InlineData("(101vw > width)", true)]
    [InlineData("(99vw <= width <= 160vh)", true)]
    [InlineData("(101vw <= width <= 2000px)", false)]
    [InlineData("(1000px <= width <= 159vh)", false)]
    [InlineData("not (min-width: 101vw)", true)]
    [InlineData("(width: 80em)", true)]
    [InlineData("(width: 80rem)", true)]
    public void Resolves_against_the_viewport_asked_about(string query, bool at1280x800)
    {
        MediaQueryList list = MediaQueryList.Parse(query);
        Assert.Equal(at1280x800, list.Matches(Size(1280, 800)));
        // The text stays as written; a math function is written in its canonical order.
        Assert.Equal(query.Replace("100vh + 480px", "480px + 100vh").Replace("100vh + 481px", "481px + 100vh"), list.ToCss());
    }

    [Fact]
    public void One_parsed_list_answers_for_every_viewport()
    {
        MediaQueryList list = MediaQueryList.Parse("(min-width: 150vh)");
        Assert.True(list.Matches(Size(1280, 800)));
        Assert.False(list.Matches(Size(1280, 900)));
        Assert.False(list.Matches(Size(800, 800)));
        Assert.True(list.Matches(Size(1500, 900)));
    }

    [Fact]
    public void A_change_of_viewport_evaluates_them_again_wherever_they_are_written()
    {
        Document doc = Document.Parse(
            "<!doctype html><style>@import url(i.css) (min-width: 150vh); @media (min-width: 150vh){#a{display:none}}</style>" +
            "<style media=\"(min-width: 150vh)\">#b{display:none}</style><div id=a></div><div id=b></div><div id=c></div>");
        var options = new StyleSourceOptions { BaseUrl = "https://example.test/", Resolver = _ => new StylesheetResource("#c{display:none}") };
        DocumentStyles styles = DocumentStyles.Create(doc, StyleContext.Default.WithMedia(Size(1280, 800)), options);
        foreach ((double width, double height, string display) in new[] { (1280.0, 800.0, "none"), (1280.0, 900.0, "block"), (1500.0, 900.0, "none"), (1400.0, 1000.0, "block") })
        {
            styles = styles.WithContext(StyleContext.Default.WithMedia(Size(width, height)));
            foreach (string id in new[] { "a", "b", "c" })
            {
                Assert.Equal((id, display), (id, styles.GetStyle(doc.GetElementById(id)).GetPropertyValue("display")));
            }
        }
    }
}
