using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>@media (scripting)</c> (Media Queries 5), which a host that runs scripts answers through <see cref="MediaFeatures.Scripting"/>.</summary>
public class ScriptingMediaFeatureTests
{
    private static StyleContext With(string scripting) => StyleContext.Default.WithMedia(MediaFeatures.Default with { Scripting = scripting });

    private static string Display(DocumentStyles styles, Document doc, string id) => styles.GetStyle(doc.GetElementById(id)).GetPropertyValue("display");

    [Theory]
    [InlineData("none", "(scripting: none)", "not (scripting)")]
    [InlineData("initial-only", "(scripting: initial-only)", "(scripting)")]
    [InlineData("enabled", "(scripting: enabled)", "(scripting)")]
    public void Each_value_answers_its_queries_and_no_other(string value, string keyword, string boolean)
    {
        MediaFeatures features = MediaFeatures.Default with { Scripting = value };
        foreach (string query in new[] { "(scripting: none)", "(scripting: initial-only)", "(scripting: enabled)", "(scripting)", "not (scripting)" })
        {
            Assert.Equal(query == keyword || query == boolean, MediaQueryList.Parse(query).Matches(features));
        }
    }

    [Theory]
    [InlineData("ENABLED", "enabled")]
    [InlineData("Initial-Only", "initial-only")]
    [InlineData("yes", "none")]
    [InlineData("", "none")]
    [InlineData(null, "none")]
    public void Other_values_read_as_none(string? set, string read)
    {
        Assert.Equal(read, (MediaFeatures.Default with { Scripting = set! }).Scripting);
        Assert.Equal("none", MediaFeatures.Default.Scripting);
    }

    [Theory]
    [InlineData("<!doctype html>")]
    [InlineData("")]
    public void Documents_of_one_process_get_the_rules_of_their_own_value_in_any_order(string doctype)
    {
        Document doc = Document.Parse(doctype + "<style>@media (scripting:none){#a{display:none}}</style><div id=a>x</div><noscript id=n>y</noscript>");
        foreach (string value in new[] { "enabled", "none", "initial-only", "none", "enabled" })
        {
            DocumentStyles styles = DocumentStyles.Create(doc, With(value));
            bool runs = value != "none";
            Assert.Equal(runs ? "block" : "none", Display(styles, doc, "a"));
            Assert.Equal(runs ? "none" : "inline", Display(styles, doc, "n"));
        }

        DocumentStyles plain = DocumentStyles.Create(doc);
        Assert.Equal(("none", "inline"), (Display(plain, doc, "a"), Display(plain, doc, "n")));

        // Forced colors makes a document gather the user-agent rules itself; the answer must be the same.
        StyleContext forced = StyleContext.Default.WithMedia(MediaFeatures.Default with { Scripting = "enabled", ForcedColors = true });
        DocumentStyles own = DocumentStyles.Create(doc, forced);
        Assert.Equal(("block", "none"), (Display(own, doc, "a"), Display(own, doc, "n")));
    }

    [Fact]
    public void Changing_the_value_of_a_view_restyles_both_ways()
    {
        Document doc = Document.Parse("<!doctype html><style>@media (scripting:none){#a{display:none}}</style><div id=a>x</div><noscript id=n>y</noscript>");
        DocumentStyles off = DocumentStyles.Create(doc);
        Assert.Equal(("none", "inline"), (Display(off, doc, "a"), Display(off, doc, "n")));

        DocumentStyles on = off.WithContext(With("enabled"));
        Assert.Equal(("block", "none"), (Display(on, doc, "a"), Display(on, doc, "n")));

        DocumentStyles again = on.WithContext(With("none"));
        Assert.Equal(("none", "inline"), (Display(again, doc, "a"), Display(again, doc, "n")));
        Assert.Equal(("none", "inline"), (Display(off, doc, "a"), Display(off, doc, "n")));
    }
}
