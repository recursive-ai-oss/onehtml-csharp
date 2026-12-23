using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The old <c>-webkit-</c> value forms, the legacy <c>text-align</c> keywords and <c>page-break-*</c> against what Chrome for Testing 156.0.8078.47
/// did with each value (<c>testdata/css/legacy-values.json</c>, recorded by <c>tools/chrome-supports/legacy-values.mjs</c>). Where the library
/// follows a specification instead, the value is listed below with what the library does (docs/cascade.md).
/// </summary>
public class LegacyValueTests
{
    private static readonly JsonDocument Recorded = JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPaths.TestData, "css", "legacy-values.json")));

    // Accepted here and rejected by Chrome: the property's value in CSS Text 3, CSS Fragmentation 3 and CSS Masking 1.
    private static bool AcceptedBySpecification(string property, string value) => property switch
    {
        "text-align" => value is "match-parent" or "justify-all" or "\".\"",
        "text-align-last" => value == "match-parent",
        "break-before" or "break-after" => value is "always" or "all",
        "-webkit-mask-clip" => value is "no-clip" or "fill-box" or "view-box",
        _ => false,
    };

    public static TheoryData<string> Properties()
    {
        var data = new TheoryData<string>();
        foreach (string p in Recorded.RootElement.GetProperty("cases").EnumerateArray().Select(c => c.GetProperty("property").GetString()!).Distinct())
        {
            data.Add(p);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void Support_check_takes_what_Chrome_takes(string property)
    {
        var failures = new StringBuilder();
        foreach (JsonElement c in Cases(property))
        {
            string value = c.GetProperty("value").GetString()!;
            bool expected = c.GetProperty("supports").GetBoolean() || AcceptedBySpecification(property, value);
            ComponentValueList list = CssTree.ParseComponentValueList(value).Values;
            if (DeclarationSupport.IsSupported(property, list) != expected)
            {
                failures.Append(value).Append(": supported should be ").Append(expected).Append('\n');
            }

            // Style assignment splits a shorthand; an accepted value must not come back as invalid, nor a rejected one as expanded.
            ShorthandStatus status = Shorthands.Expand(property, list).Status;
            if (Shorthands.HasGrammar(property) && (status == ShorthandStatus.Expanded) != expected)
            {
                failures.Append(value).Append(": expansion gave ").Append(status).Append('\n');
            }
        }

        Assert.True(failures.Length == 0, property + "\n" + failures);
    }

    [Theory]
    [MemberData(nameof(Properties))]
    public void Computed_values_are_Chrome_s_from_a_sheet_and_from_a_style_attribute(string property)
    {
        var failures = new StringBuilder();
        foreach (JsonElement c in Cases(property))
        {
            string value = c.GetProperty("value").GetString()!;
            if (AcceptedBySpecification(property, value))
            {
                continue;
            }

            string parent = c.GetProperty("parent").GetString()!;
            string own = c.GetProperty("own").GetString()!;
            string declaration = property + ": " + value;
            string attribute = (own.Length > 0 ? own + "; " : string.Empty) + declaration;
            string[] pages =
            [
                "<!doctype html><div style='" + parent + "'><div id=x style='" + attribute + "'></div></div>",
                "<!doctype html><style>#x { " + attribute + " }</style><div style='" + parent + "'><div id=x></div></div>",
            ];
            foreach (string page in pages)
            {
                DocumentStyles styles = CascadeTests.Styles(page);
                ComputedStyle style = styles.GetStyle(styles.Document.GetElementById("x"));
                foreach (JsonProperty read in c.GetProperty("computed").EnumerateObject())
                {
                    // Chrome's own legacy shorthand reads its keywords back; here the name is an alias of the standard property.
                    if (read.Name.StartsWith("-webkit-column-break-", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    string expected = read.Value.GetString()!;
                    string actual = style.GetComputedValue(read.Name).Trim();

                    // Chrome cuts a list to the number of background or mask layers; here the list is read as written.
                    if (value.Contains(',', StringComparison.Ordinal) && actual.Split(',')[0] == expected.Split(',')[0])
                    {
                        continue;
                    }

                    // The library keeps a mask-size with one value as written.
                    if (read.Name == "mask-size" && actual + " auto" == expected)
                    {
                        continue;
                    }

                    // Keywords keep the author's case here.
                    if (!string.Equals(Normalize(actual), Normalize(expected), StringComparison.OrdinalIgnoreCase))
                    {
                        failures.Append(declaration).Append(" (parent: ").Append(parent).Append("): ").Append(read.Name).Append(" expected '").Append(expected)
                            .Append("', got '").Append(actual).Append(page.Contains("<style>", StringComparison.Ordinal) ? "' from a sheet\n" : "' from the attribute\n");
                    }
                }
            }
        }

        Assert.True(failures.Length == 0, property + "\n" + failures);
    }

    [Fact]
    public void List_items_inherit_text_align()
    {
        var failures = new StringBuilder();
        foreach (JsonElement c in Recorded.RootElement.GetProperty("listItems").EnumerateArray())
        {
            string parent = c.GetProperty("parent").GetString()!;
            string own = c.GetProperty("own").GetString()!;
            DocumentStyles styles = CascadeTests.Styles("<!doctype html><ul style='" + parent + "'><li id=x style='" + own + "'>a</li></ul>");
            string actual = styles.GetStyle(styles.Document.GetElementById("x")).GetComputedValue("text-align");
            if (actual != c.GetProperty("textAlign").GetString())
            {
                failures.Append(parent).Append(" | ").Append(own).Append(": ").Append(actual).Append('\n');
            }
        }

        Assert.True(failures.Length == 0, failures.ToString());
    }

    [Fact]
    public void The_root_element_computes_the_parent_relative_keywords_to_start()
    {
        foreach (JsonElement c in Recorded.RootElement.GetProperty("rootValues").EnumerateArray())
        {
            string style = "direction: " + c.GetProperty("direction").GetString() + "; text-align: " + c.GetProperty("value").GetString();
            DocumentStyles styles = CascadeTests.Styles("<!doctype html><html style='" + style + "'></html>");
            Assert.Equal(c.GetProperty("textAlign").GetString(), styles.GetStyle(styles.Document.DocumentElement).GetComputedValue("text-align"));
        }
    }

    // CSS Text 3 section 6.1: the unprefixed spelling computes as the -webkit- one, and its result is what a child inherits.
    [Theory]
    [InlineData("match-parent", "direction: rtl", "right")]
    [InlineData("match-parent", "direction: rtl; text-align: end", "left")]
    [InlineData("match-parent", "text-align: center", "center")]
    [InlineData("var(--a)", "--a: -webkit-match-parent; direction: rtl", "right")]
    [InlineData("var(--a)", "--a: -webkit-auto; text-align: center", "start")]
    public void Parent_relative_keywords_compute_before_children_inherit(string value, string parent, string expected)
    {
        DocumentStyles styles = CascadeTests.Styles("<!doctype html><div style='" + parent + "'><div style='direction: ltr; text-align: " + value + "'><p id=x></p></div></div>");
        Assert.Equal(expected, styles.GetStyle(styles.Document.GetElementById("x")).GetComputedValue("text-align"));
    }

    // A host's own sheet may use keywords authors cannot; only author declarations are held to the list.
    [Fact]
    public void A_user_sheet_keeps_its_own_text_align_keywords()
    {
        var options = new StyleSourceOptions { UserSheets = [Stylesheet.Parse("th { text-align: -internal-center }")] };
        DocumentStyles styles = CascadeTests.Styles("<!doctype html><style>td { text-align: -internal-center }</style><table><tr><th id=h>a</th><td id=d>b</td></tr></table>", null, options);
        Document document = styles.Document;
        Assert.Equal("-internal-center", styles.GetStyle(document.GetElementById("h")).GetComputedValue("text-align"));
        Assert.Equal("start", styles.GetStyle(document.GetElementById("d")).GetComputedValue("text-align"));
    }

    [Theory]
    [InlineData("page-break-before: always", "break-before", "page", "always")]
    [InlineData("break-before: left; page-break-before: page", "break-before", "left", "left")]
    [InlineData("page-break-after: always; break-after: avoid", "break-after", "avoid", "avoid")]
    [InlineData("break-after: avoid !important; page-break-after: always", "break-after", "avoid", "avoid")]
    [InlineData("page-break-inside: var(--v); --v: avoid", "break-inside", "avoid", "avoid")]
    [InlineData("page-break-before: var(--v); --v: always", "break-before", "page", "always")]
    [InlineData("page-break-before: always; all: initial", "break-before", "auto", "auto")]
    [InlineData("-webkit-mask: var(--v) text; --v: none", "mask-clip", "text", null)]
    [InlineData("-webkit-border-radius: var(--v); --v: 10px 20px", "border-top-right-radius", "10px 20px", null)]
    public void Legacy_declarations_cascade_as_the_standard_ones(string declarations, string property, string computed, string? legacy)
    {
        DocumentStyles styles = CascadeTests.Styles("<!doctype html><div id=x style='" + declarations + "'></div>");
        ComputedStyle style = styles.GetStyle(styles.Document.GetElementById("x"));
        Assert.Equal(computed, style.GetComputedValue(property));
        if (legacy is not null)
        {
            Assert.Equal(legacy, style.GetPropertyValue("page-" + property));
            Assert.Equal(legacy, style.GetComputedValue("page-" + property));
        }
    }

    private static IEnumerable<JsonElement> Cases(string property) =>
        Recorded.RootElement.GetProperty("cases").EnumerateArray().Where(c => c.GetProperty("property").GetString() == property);

    // An initial length is kept as the property table writes it, without a unit.
    private static string Normalize(string value) => string.Join(' ', value.Split(' ').Select(part => part == "0" ? "0px" : part)) is var v && v == "0px 0px" ? "0px" : v;
}
