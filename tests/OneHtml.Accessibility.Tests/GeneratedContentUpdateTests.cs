using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// A change that only gives a <c>::before</c> or <c>::after</c> other content, on an element the edit itself did not reach, renames what reads
/// it: an updated tree equals a fresh build.
/// </summary>
public sealed class GeneratedContentUpdateTests
{
    [Theory]
    [InlineData("content:'a'", "content:'b'")]
    [InlineData("content:attr(data-a)", "content:attr(data-b)")]
    [InlineData("content:attr(data-none,'a')", "content:attr(data-none,'b')")]
    [InlineData("content:'a'", "content:counter(n)")]
    [InlineData("content:counter(n)", "content:counter(m)")]
    [InlineData("content:'x' / 'one'", "content:'x' / 'two'")]
    [InlineData("content:'a'", "content:'a' / 'two'")]
    [InlineData("content:'a'", "content:'a';display:block")]
    [InlineData("content:'a'", "content:none")]
    public void AnUpdatedTreeHasTheNewText(string before, string after)
    {
        foreach (string box in new[] { "before", "after" })
        {
            string rules = "body{counter-reset:n 3 m 7}.g::" + box + "{" + before + "}";
            string changed = ".on .g::" + box + "{" + after + "}";
            string body = "<div id=d><h2><span class=g data-a=one data-b=two>Title</span></h2><button><span class=g data-a=one data-b=two>Go</span></button></div>";

            // By an ancestor's class, on and off again.
            var run = PatchedUpdateTests.Run.Start("<!DOCTYPE html><style>" + rules + changed + "</style>" + body);
            MutableNode div = run.Doc.DocumentElement.LastChild.FirstChild;
            div.SetAttribute("class", "on");
            run.Step(box + " class on");
            div.RemoveAttribute("class");
            run.Step(box + " class off");

            // By the style sheet.
            run = PatchedUpdateTests.Run.Start("<!DOCTYPE html><style>" + rules + "</style>" + body);
            run.Doc.DocumentElement.FirstChild.FirstChild.SetTextContent(rules + ".g::" + box + "{" + after + "}");
            run.Step(box + " sheet");
        }
    }
}
