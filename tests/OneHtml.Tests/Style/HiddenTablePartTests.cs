using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The <c>hidden</c> attribute on table parts, as measured in Chrome 156 (docs/cascade.md).</summary>
public class HiddenTablePartTests
{
    private static readonly (string Name, string Display)[] Parts =
    [
        ("colgroup", "table-column-group"), ("col", "table-column"), ("thead", "table-header-group"),
        ("tbody", "table-row-group"), ("tfoot", "table-footer-group"), ("tr", "table-row"),
        ("caption", "table-caption"), ("td", "table-cell"),
    ];

    public static TheoryData<string, string, string, string, string, string> Cases()
    {
        var data = new TheoryData<string, string, string, string, string, string>();
        foreach ((string name, string display) in Parts)
        {
            data.Add(name, "", "", display, "visible", "visible");
            data.Add(name, "hidden", "", "none", "visible", "visible");
            data.Add(name, "hidden=x", "", "none", "visible", "visible");
            data.Add(name, "hidden=until-found", "", display, "visible", "hidden");
            data.Add(name, "hidden=Until-FOUND", "", display, "visible", "hidden");
            data.Add(name, "hidden", name + " { display: " + display + " }", display, "visible", "visible");
            data.Add(name, "hidden", "table { visibility: hidden }", "none", "hidden", "visible");
            data.Add(name, "hidden", name + " { visibility: collapse }", "none", "collapse", "visible");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Cases))]
    public void Hidden_table_parts_compute_as_in_chrome(string name, string attribute, string css, string display, string visibility, string contentVisibility)
    {
        string open = "<" + name + " " + attribute + ">";
        string inner = name switch
        {
            "colgroup" or "caption" => open,
            "col" => "<colgroup>" + open,
            "thead" or "tbody" or "tfoot" => open + "<tr><td>c",
            "tr" => "<tbody>" + open + "<td>c",
            _ => "<tbody><tr>" + open + "c",
        };
        foreach (string doctype in new[] { "<!doctype html>", "" })
        {
            Document doc = Document.Parse(doctype + "<style>" + css + "</style><table>" + inner + "</table>");
            ComputedStyle style = DocumentStyles.Create(doc).GetStyle(doc.Root.QuerySelector(name));
            Assert.Equal(display, style.GetPropertyValue("display"));
            Assert.Equal(visibility, style.GetPropertyValue("visibility"));
            Assert.Equal(contentVisibility, style.GetPropertyValue("content-visibility"));
        }
    }
}
