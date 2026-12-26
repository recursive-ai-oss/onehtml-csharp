using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

// A computed value that is the cascaded text is answered without being written out; it has to be the text writing it out gives.
public class UnchangedValueTests
{
    private static readonly string[] Values =
    [
        "auto", "none", "normal", "inherit", "initial", "unset", "revert", "revert-layer", "bold", "thin", "thick", "medium", "large", "hidden", "inset",
        "baseline", "inline-axis", "start", "ease", "step-start", "red", "currentcolor", "canvastext", "transparent", "-webkit-box", "NONE", "Auto",
        "row nowrap", "row  wrap", "block flow", "inline-block", "no-such-keyword", "-", "0", "1", "1.50", "0.1234567891", "-3", "50%", "1px",
        "-0px", "2em", "1.5rem", "10vw", "2lh", "1in", "1s", "200ms", "45deg", "calc(1px + 2px)", "calc(1em + 5%)", "min(2px, 3px)", "calc(2 * 3)",
        "#ff0000", "rgb(1 2 3 / 50%)", "light-dark(red, blue)", "1px 2px", "0 0", "0% 0%", "a, b", "none, auto", "\"a b\"", "url(a.png)",
        "var(--keyword)", "var(--length)", "var(--missing)", "var(--missing, auto)", "attr(title)", "env(safe-area-inset-top)",
        "1px solid red", "drop-shadow(1px 1px red)", "linear-gradient(red, blue)",
    ];

    private const string Around =
        "<style>.v { writing-mode: vertical-rl; direction: rtl; color: blue; font-size: 20px; --keyword: auto; --length: 2em; display: flex }" +
        " .p { --keyword: auto; --length: 2em }</style>";

    private static void Same(ComputedStyle style, int id, string about)
    {
        string name = PropertyIds.Info[id].Name;

        // A legacy alias is read as its standard property.
        id = PropertyIds.Get(name);
        foreach (bool concrete in (ReadOnlySpan<bool>)[true, false])
        {
            string written = style.WriteComputedValue(id, name, concrete);
            string read = style.GetComputedValue(name, concrete);
            if (written != read)
            {
                Assert.Fail($"{about}: {name} reads '{read}', written out '{written}'");
            }
        }
    }

    [Fact]
    public void Every_property_reads_as_it_is_written_out_whatever_it_is_set_to()
    {
        var html = new StringBuilder(Around);
        var cases = new List<(int Property, string Value)>();
        foreach (string wrapper in (string[])["p", "v"])
        {
            html.Append("<section class=").Append(wrapper).Append('>');
            for (int id = 0; id < PropertyIds.Count; id++)
            {
                foreach (string value in Values)
                {
                    html.Append("<b title=t style='").Append(PropertyIds.Info[id].Name).Append(':').Append(value).Append("'></b>");
                    cases.Add((id, value));
                }
            }

            html.Append("</section>");
        }

        DocumentStyles styles = DocumentStyles.Create(Document.Parse(html.ToString()));
        int i = 0;
        foreach (Node e in styles.Document.DocumentElement.QuerySelectorAll("b"))
        {
            (int id, string value) = cases[i++ % cases.Count];
            Same(styles.GetStyle(e), id, value);
        }

        Assert.Equal(cases.Count, i);
    }

    [Theory]
    [InlineData("")]
    [InlineData("writing-mode:vertical-lr;direction:rtl")]
    [InlineData("display:none;color:red")]
    [InlineData("display:flex;position:absolute;float:left;font-size:0")]
    [InlineData("all:initial")]
    [InlineData("all:unset")]
    [InlineData("all:inherit")]
    [InlineData("margin:1em;border:thick double;background:red;font:italic bold 2em/3 serif;animation:2s ease-in x;transition:all 1s;container:c / size")]
    public void Every_property_of_an_element_reads_as_it_is_written_out(string declarations)
    {
        foreach (string tag in (string[])["div", "span", "input", "table", "a href=x", "select", "button", "img", "ol"])
        {
            DocumentStyles styles = DocumentStyles.Create(Document.Parse($"<section style='color:green;font-size:30px'><{tag} id=x style='{declarations}'>"));
            ComputedStyle style = styles.GetStyle(styles.Document.GetElementById("x"));
            for (int id = 0; id < PropertyIds.Count; id++)
            {
                Same(style, id, tag + " " + declarations);
            }
        }
    }

    [Fact]
    public void A_keyword_or_an_initial_value_is_not_written_out_and_reading_it_again_allocates_nothing()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse("<div id=x style='container-type:inline-size;box-sizing:border-box'>"));
        ComputedStyle style = styles.GetStyle(styles.Document.GetElementById("x"));
        string[] names = ["container-type", "box-sizing", "float", "clear", "direction", "text-transform", "white-space-collapse", "pointer-events",
            "margin-top", "padding-inline-start", "flex-grow", "flex-shrink", "order", "z-index", "max-width"];
        foreach (string name in names)
        {
            style.GetComputedValue(name);
        }

        RestyleWork.ValuesWritten = 0;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            foreach (string name in names)
            {
                style.GetComputedValue(name);
            }
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Equal(0, RestyleWork.ValuesWritten);
        Assert.Equal("inline-size", style.GetComputedValue("container-type"));
        Assert.Equal("0px", style.GetComputedValue("margin-top"));
    }
}
