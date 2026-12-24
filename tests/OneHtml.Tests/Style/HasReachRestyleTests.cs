using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Restyles under <c>:has()</c> rules, whose anchors are looked for by depth and by what the anchor must be, equal fresh styles.</summary>
public class HasReachRestyleTests
{
    private const string Page = "<head><style>"
        + ".row:has(> .on) span{color:red} .deep:has(> div > .on) p{color:blue} #box:has(.on) em{color:green} li:has(+ .x > .on) b{color:teal}"
        + ".row:not(:has(> .on)) i{color:navy} .w:has(:is(> .on, .far .on)) u{color:olive} .row:has(> .on) ~ .after{color:maroon}"
        + ".A:has(> .B:has-slotted, > .on:empty) s{color:purple} section:has(> input:checked) s{color:lime} .k .row:has(> .on) > span{font-style:italic}"
        + "</style></head><body><div id=box class=w><div class='row deep k' id=r><span>s</span><i>i</i><em>e</em><u>u</u><div><a id=t>t</a><p>p</p></div><a id=c>c</a></div>"
        + "<p class=after>after</p><ul><li><b>b</b></li><li class=x><a id=s>s</a></li></ul><section id=sec class=A><a id=e class=B></a><input id=in type=checkbox><s>s</s></section></div>";

    private static readonly string[] s_properties = ["color", "font-style"];

    private static string Describe(DocumentStyles styles) =>
        string.Join("\n", styles.Document.DocumentElement.DescendantElements.Select(e => e.LocalName + "#" + e.Index + " " + string.Join(' ', s_properties.Select(p => styles.GetStyle(e).GetComputedValue(p)))));

    [Theory]
    [InlineData("t", "class", "on")]
    [InlineData("c", "class", "on")]
    [InlineData("s", "class", "on")]
    [InlineData("e", "class", "B on")]
    [InlineData("in", "checked", "")]
    [InlineData("r", "class", "deep")]
    public void A_change_below_an_anchor_equals_fresh_styles(string id, string name, string value)
    {
        MutableDocument m = MutableDocument.Parse(Page);
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        MutableNode element = m.GetElementById(id);
        string? before = element.GetAttribute(name);
        foreach (string? set in new[] { value, before })
        {
            if (set is null)
            {
                element.RemoveAttribute(name);
            }
            else
            {
                element.SetAttribute(name, set);
            }

            styles = styles.Restyle(m.Commit()).Styles;
            DocumentStyles fresh = DocumentStyles.Create(styles.Document, styles.Context, m.CreateStyleSourceOptions(m.Commit().Snapshot));
            Assert.Equal(Describe(fresh), Describe(styles));
        }
    }
}
