using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>currentcolor</c> computes to itself, so it is computationally independent and may be, or be part of, a registered property's initial
/// value (CSS Properties and Values API 1; WPT registered-property-computation-color-006).
/// </summary>
public class RegisteredCurrentColorTests
{
    [Theory]
    [InlineData("currentcolor")]
    [InlineData("currentColor")]
    [InlineData("color-mix(in srgb, currentcolor, red)")]
    [InlineData("rgb(from currentcolor r g b)")]
    [InlineData("light-dark(currentcolor, red)")]
    [InlineData("contrast-color(currentcolor)")]
    public void An_initial_value_with_currentcolor_registers_and_is_resolved_where_it_is_used(string initial)
    {
        Assert.True(RegisteredProperty.TryCreate("--x", "<color>", true, initial, out _, out string? error), error);

        const string Elements = "div{color:green}p{color:blue}";
        const string Body = "<div id=a><p id=b></p></div>";
        Document direct = Document.Parse($"<!doctype html><style>{Elements} div,p{{background-color:{initial}}}</style>{Body}");
        Document byRule = Document.Parse(
            $"<!doctype html><style>@property --x{{syntax:'<color>';inherits:true;initial-value:{initial}}}{Elements} div,p{{background-color:var(--x,gray)}}</style>{Body}");
        Document byApi = Document.Parse($"<!doctype html><style>{Elements} div,p{{background-color:var(--x,gray)}}</style>{Body}");
        DocumentStyles expected = DocumentStyles.Create(direct);
        DocumentStyles rule = DocumentStyles.Create(byRule);
        DocumentStyles api = DocumentStyles.Create(byApi, new StyleContext().WithRegisteredProperties([("--x", "<color>", true, initial)]));
        foreach (string id in new[] { "a", "b" })
        {
            string value = expected.GetStyle(direct.GetElementById(id)).GetComputedValue("background-color");
            Assert.Equal(value, rule.GetStyle(byRule.GetElementById(id)).GetComputedValue("background-color"));
            Assert.Equal(value, api.GetStyle(byApi.GetElementById(id)).GetComputedValue("background-color"));
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_keyword_itself_is_the_computed_initial_value(bool inherits)
    {
        Document doc = Document.Parse(
            $"<!doctype html><style>@property --x{{syntax:'<color>';inherits:{(inherits ? "true" : "false")};initial-value:currentcolor}}p{{color:blue}}</style><div><p id=t></p></div>");
        Assert.True(DocumentStyles.Create(doc).GetStyle(doc.GetElementById("t")).TryGetCustomProperty("--x", out string? value));
        Assert.Equal("currentcolor", value);
    }
}
