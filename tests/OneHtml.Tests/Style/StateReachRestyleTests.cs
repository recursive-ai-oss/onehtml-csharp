using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Restyles after changes that form-state pseudo-classes, :lang() and :dir() may or may not read equal styles built from nothing.</summary>
public class StateReachRestyleTests
{
    private const string Sheet = """
        input:disabled, button:disabled { color: red }
        input:invalid + span { color: green }
        form:invalid { border-top-style: solid }
        fieldset:disabled legend ~ p { color: blue }
        input:placeholder-shown ~ i, textarea:placeholder-shown ~ i { color: teal }
        :lang(fr) { font-style: italic }
        :dir(rtl) { color: purple }
        button:default { color: navy }
        p:has(input:checked) b { color: olive }
        """;

    private const string Page = "<head><meta id=m http-equiv=content-language content=en><style>" + Sheet + "</style></head><body>"
        + "<form id=f><p id=p><input id=a required placeholder=x><span id=s>s</span><i id=i>i</i><b id=b>b</b></p>"
        + "<fieldset id=fs><legend>l</legend><p id=q><input id=c type=checkbox><b>b</b></p><textarea id=t placeholder=y></textarea><i>i</i></fieldset></form>"
        + "<div id=h><template shadowrootmode=open><style>" + Sheet + "</style><span id=in>in</span><input id=ins><slot></slot></template><span id=light>light</span></div>"
        + "<div id=plain busy><span>s</span></div>";

    private static readonly string[] s_properties = ["color", "font-style", "border-top-style"];

    private static string Describe(DocumentStyles styles) =>
        string.Join("\n", Every(styles.Document).Select(e => e.LocalName + "#" + e.Index + " " + string.Join(' ', s_properties.Select(p => styles.GetStyle(e).GetComputedValue(p)))));

    private static List<Node> Every(Document d)
    {
        var all = new List<Node>();
        var stack = new Stack<Node>();
        stack.Push(d.DocumentElement);
        while (stack.TryPop(out Node n))
        {
            all.Add(n);
            if (!n.ShadowRoot.IsNull)
            {
                foreach (Node c in n.ShadowRoot.Children)
                {
                    stack.Push(c);
                }
            }

            foreach (Node c in n.Children)
            {
                stack.Push(c);
            }
        }

        return all;
    }

    [Theory]
    [InlineData("plain", "busy", "1")]
    [InlineData("plain", "complete", "")]
    [InlineData("plain", "lang", "fr")]
    [InlineData("h", "lang", "fr")]
    [InlineData("h", "dir", "rtl")]
    [InlineData("a", "value", "v")]
    [InlineData("a", "disabled", "")]
    [InlineData("a", "popover", "auto")]
    [InlineData("fs", "disabled", "")]
    [InlineData("c", "checked", "")]
    [InlineData("a", "required", null)]
    [InlineData("m", "content", "fr")]
    [InlineData("m", "http-equiv", null)]
    public void An_attribute_change_equals_fresh_styles(string id, string name, string? value)
    {
        MutableDocument m = MutableDocument.Parse(Page);
        Check(m, () =>
        {
            MutableNode e = m.GetElementById(id);
            if (value is null)
            {
                e.RemoveAttribute(name);
            }
            else
            {
                e.SetAttribute(name, value);
            }
        });
    }

    [Theory]
    [InlineData("insert button")]
    [InlineData("insert input")]
    [InlineData("remove input")]
    [InlineData("type text")]
    public void A_control_that_comes_goes_or_changes_equals_fresh_styles(string what)
    {
        MutableDocument m = MutableDocument.Parse(Page);
        Check(m, () =>
        {
            switch (what)
            {
                case "insert button":
                    m.GetElementById("f").AppendChild(m.CreateElement("button"));
                    break;
                case "insert input":
                    MutableNode input = m.CreateElement("input");
                    input.SetAttribute("required", "");
                    m.GetElementById("p").AppendChild(input);
                    break;
                case "remove input":
                    m.GetElementById("a").Remove();
                    break;
                default:
                    m.GetElementById("t").SetTextContent("typed");
                    break;
            }
        });
    }

    private static void Check(MutableDocument m, Action change)
    {
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        change();
        styles = styles.Restyle(m.Commit()).Styles;
        DocumentStyles fresh = DocumentStyles.Create(styles.Document, styles.Context, m.CreateStyleSourceOptions(m.Commit().Snapshot));
        Assert.Equal(Describe(fresh), Describe(styles));
    }
}
