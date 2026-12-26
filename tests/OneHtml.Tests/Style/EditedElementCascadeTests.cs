using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// An element whose edit its own cascade does not read is not cascaded again unless a selector answers otherwise for it.
/// Every restyle equals fresh styles.
/// </summary>
public class EditedElementCascadeTests
{
    private const string Body = "<div id=a class=a><p id=p>t</p><ul id=u><li id=l>x</li></ul></div>";

    private sealed class Page
    {
        public readonly MutableDocument Doc;
        private DocumentStyles _styles;

        public Page(string rules, string body = Body)
        {
            Doc = MutableDocument.Parse("<!DOCTYPE html><style>" + rules + "</style><body>" + body);
            WorkingSnapshot first = Doc.Commit().Snapshot;
            _styles = DocumentStyles.Create(first.Document, StyleContext.Default, Doc.CreateStyleSourceOptions(first));
            _styles.ComputeAll();
        }

        public MutableNode Find(string id) => Doc.GetElementById(id);

        /// <summary>Restyles, holds the result to fresh styles and returns how many elements were cascaded.</summary>
        public int Restyle()
        {
            DocumentCommit commit = Doc.Commit();
            RestyleWork.Cascaded = 0;
            RestyleResult result = _styles.Restyle(commit);
            int cascaded = RestyleWork.Cascaded;
            Assert.False(result.FullRecompute);
            DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document, result.Styles.Context, Doc.CreateStyleSourceOptions(commit.Snapshot));
            foreach (Node e in DocumentStyles.AllElements(commit.Snapshot.Document))
            {
                Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }

            _styles = result.Styles;
            return cascaded;
        }
    }

    [Theory]
    [InlineData("data-x")]
    [InlineData("aria-label")]
    [InlineData("tabindex")]
    [InlineData("title")]
    public void AnAttributeNothingReadsCascadesNothing(string name)
    {
        var page = new Page(".a p{color:red} li:first-child{width:1px}");
        foreach (string value in new[] { "1", "2" })
        {
            page.Find("a").SetAttribute(name, value);
            page.Find("l").SetAttribute(name, value);
            Assert.Equal(0, page.Restyle());
        }

        page.Find("a").RemoveAttribute(name);
        Assert.Equal(0, page.Restyle());
    }

    [Theory]
    [InlineData("#p[data-x]{color:red}")]
    [InlineData("[data-x='2'] p{color:red}")]
    [InlineData("#a:has([data-x]) li{color:red}")]
    [InlineData("#p:not([data-x]){color:red}")]
    [InlineData("#p{width:attr(data-x px, 7px)}")]
    [InlineData("#p{--w:attr(data-x px, 7px)} #p{width:var(--w)}")]
    [InlineData("#p{display:attr(data-x type(<custom-ident>), block)}")]
    [InlineData("#p[data-x]::before{content:'y'}")]
    public void AnAttributeThatIsReadStillCounts(string rules)
    {
        var page = new Page(rules);
        foreach (string value in new[] { "1", "2", "inherit", "none" })
        {
            page.Find("p").SetAttribute("data-x", value);
            page.Restyle();
        }

        page.Find("p").RemoveAttribute("data-x");
        page.Restyle();
    }

    [Fact]
    public void AParentOfWhatCameAndWentIsNotCascaded()
    {
        var page = new Page(".a p{color:red} b{width:1px}");
        MutableNode b = page.Doc.CreateElement("b");
        page.Find("a").AppendChild(b);
        Assert.Equal(1, page.Restyle());

        b.Remove();
        Assert.Equal(0, page.Restyle());

        page.Find("p").SetTextContent("u");
        Assert.Equal(0, page.Restyle());
    }

    [Theory]
    [InlineData("#u:empty{color:red}")]
    [InlineData("#u:not(:empty) ~ p, #a:has(> ul:empty){color:red}")]
    [InlineData("#u:has(> li){color:red}")]
    [InlineData("#u:not(:has(> li)){color:red}")]
    [InlineData("#a:has(> ul > li){color:red}")]
    [InlineData("#a:has(> ul > li) > p{color:red}")]
    [InlineData("#u:has(li + li){color:red}")]
    public void AParentThatReadsItsChildrenIsStillSeen(string rules)
    {
        var page = new Page(rules);
        MutableNode li = page.Find("l");
        li.Remove();
        page.Restyle();
        page.Find("u").AppendChild(li);
        page.Restyle();
        page.Find("u").AppendChild(page.Doc.CreateElement("li"));
        page.Restyle();
        page.Find("u").SetTextContent("");
        page.Restyle();
        page.Find("u").SetTextContent("z");
        page.Restyle();
    }

    [Theory]
    [InlineData("textarea:placeholder-shown{color:red} form:invalid{width:1px}", "<form id=f><textarea id=t placeholder=p required></textarea></form>")]
    [InlineData("#t:dir(rtl){color:red}", "<div id=t dir=auto>a</div>")]
    [InlineData("#t{color:red}", "<bdi id=t>a</bdi>")]
    [InlineData("option:default{color:red} select:invalid{width:1px}", "<select required><option id=t value=''>a</option></select>")]
    public void WhatATextCanChangeIsStillSeen(string rules, string body)
    {
        var page = new Page(rules, body);
        foreach (string text in new[] { "\u05d0\u05d1", "", "ab" })
        {
            page.Find("t").SetTextContent(text);
            page.Restyle();
        }
    }
}
