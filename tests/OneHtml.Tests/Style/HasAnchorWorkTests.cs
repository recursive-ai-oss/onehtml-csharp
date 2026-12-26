using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The elements above a change are told apart by anchor once, however many <c>:has()</c> rules start from them.</summary>
public class HasAnchorWorkTests
{
    private const int Depth = 100;
    private const int Rules = 50;

    [Fact]
    public void Each_element_above_a_change_is_asked_once_however_many_anchors_there_are()
    {
        string css = string.Concat(Enumerable.Range(0, Rules).Select(i => $".a{i}:has(.x) {{ color: red }}"));
        MutableDocument m = MutableDocument.Parse(
            "<!doctype html><style>" + css + "</style>" + string.Concat(Enumerable.Repeat("<div class=a1>", Depth)) + "<p id=p>t</p>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        m.GetElementById("p").SetAttribute("class", "x");
        DocumentCommit commit = m.Commit();
        RestyleWork.AnchorsAsked = 0;
        styles.Restyle(commit);

        // The elements above the change, once, not once a rule.
        Assert.InRange(RestyleWork.AnchorsAsked, Depth, Depth + 10);
    }

    [Theory]
    [InlineData("<!doctype html>", 1)]
    [InlineData("<!doctype html>", 2)]
    [InlineData("", 3)]
    [InlineData("", 4)]
    public void Anchors_of_every_kind_answer_as_computed_afresh(string doctype, int seed)
    {
        const string Css = "#Top:has(.x) { color: red } #top:has(> .y) { top: 1px } .A:has(.x) { margin-top: 1px } .a:has(.y) { margin-left: 2px }"
            + "section:has(.x) { left: 3px } .b.c:has(~ .y) { right: 4px } div:has(+ .x) p { bottom: 5px } .c:has(.x) ~ .d { width: 6px }";
        MutableDocument m = MutableDocument.Parse(
            doctype + "<style>" + Css + "</style><section id=Top class='a c'><div class='A b c'><p>1</p><div class=a><span>2</span></div></div>"
            + "<div class=d><p class='b c'>3</p></div></section><div id=top class=d><p>4</p></div>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first));
        styles.ComputeAll();
        var random = new Random(seed);
        string[] names = ["x", "y", "x y", "a", "A c", "b c", "d", ""];
        for (int step = 0; step < 150; step++)
        {
            MutableNode[] elements = [.. m.DocumentElement.QuerySelectorAll("body *")];
            MutableNode at = elements[random.Next(elements.Length)];
            string name = names[random.Next(names.Length)];
            if (at.GetAttribute("class") == name)
            {
                continue;
            }

            at.SetAttribute("class", name);
            DocumentCommit commit = m.Commit();
            styles = styles.Restyle(commit).Styles;
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, null, m.CreateStyleSourceOptions(commit.Snapshot));
            foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
            {
                Assert.Null(styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }
        }
    }
}
