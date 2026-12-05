using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Editing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

public class ShadowEditTests
{
    private const string Page = "<body><div id=h><template shadowrootmode=open><p id=a class=c>one</p><slot></slot></template><span id=l>light</span></div></body>";

    private static string Apply(string html, Func<Document, Edit[]> edits, bool expectFallback = false)
    {
        Document d = ShadowDomModelTests.Parse(html);
        EditResult r = d.Apply(edits(d));
        Assert.True(r.Succeeded, r.Failure);
        if (!expectFallback)
        {
            Assert.Empty(r.Fallbacks);
        }

        return r.Document!.Source.Text;
    }

    private static Node Id(Document d, string id) => ShadowDomModelTests.ById(d, id);

    [Fact]
    public void An_attribute_edit_inside_a_root_changes_only_that_value()
    {
        Assert.Equal(
            Page.Replace("class=c", "class=z", StringComparison.Ordinal),
            Apply(Page, d => [Edit.SetAttribute(Id(d, "a"), "class", "z")]));
        Assert.Equal(
            Page.Replace(" class=c", string.Empty, StringComparison.Ordinal),
            Apply(Page, d => [Edit.RemoveAttribute(Id(d, "a"), "class")]));
        Assert.Equal(
            Page.Replace("one", "1 &amp; 2", StringComparison.Ordinal),
            Apply(Page, d => [Edit.ReplaceText(Id(d, "a").FirstChild, "1 & 2")]));
    }

    [Fact]
    public void Inserting_next_to_nodes_in_a_root_keeps_the_rest_of_the_bytes()
    {
        Assert.Equal(
            Page.Replace("<p id=a class=c>one</p>", "<b>x</b><p id=a class=c>one</p>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.InsertBefore(Id(d, "a"), "<b>x</b>")]));
        Assert.Equal(
            Page.Replace("</p>", "</p><b>x</b>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.InsertAfter(Id(d, "a"), "<b>x</b>")]));
        Assert.Equal(
            Page.Replace("one", "one<b>x</b>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Append(Id(d, "a"), "<b>x</b>")]));
        Assert.Equal(
            Page.Replace("c>one", "c><b>x</b>one", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Prepend(Id(d, "a"), "<b>x</b>")]));
    }

    [Fact]
    public void Appending_to_and_prepending_into_the_root_itself_land_inside_the_template()
    {
        Assert.Equal(
            Page.Replace("</template>", "<b>x</b></template>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Append(Id(d, "h").ShadowRoot, "<b>x</b>")]));
        Assert.Equal(
            Page.Replace("shadowrootmode=open>", "shadowrootmode=open><b>x</b>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Prepend(Id(d, "h").ShadowRoot, "<b>x</b>")]));
    }

    [Fact]
    public void Removing_replacing_wrapping_and_unwrapping_inside_a_root()
    {
        Assert.Equal(
            Page.Replace("<p id=a class=c>one</p>", string.Empty, StringComparison.Ordinal),
            Apply(Page, d => [Edit.Remove(Id(d, "a"))]));
        Assert.Equal(
            Page.Replace("<p id=a class=c>one</p>", "<i>new</i>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Replace(Id(d, "a"), "<i>new</i>")]));
        Assert.Equal(
            Page.Replace("<p id=a class=c>one</p>", "<section><p id=a class=c>one</p></section>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Wrap(Id(d, "a"), "<section></section>")]));
        Assert.Equal(
            Page.Replace("<p id=a class=c>one</p>", "one", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Unwrap(Id(d, "a"))]));
    }

    [Fact]
    public void Edits_to_the_light_children_and_the_host_leave_the_root_alone()
    {
        Assert.Equal(
            Page.Replace("id=l>", "id=l title=\"t\">", StringComparison.Ordinal),
            Apply(Page, d => [Edit.SetAttribute(Id(d, "l"), "title", "t")]));
        Assert.Equal(
            Page.Replace("<span id=l>light</span>", string.Empty, StringComparison.Ordinal),
            Apply(Page, d => [Edit.Remove(Id(d, "l"))]));
        Assert.Equal(
            Page.Replace("</div>", "<b>x</b></div>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Append(Id(d, "h"), "<b>x</b>")]));
        Assert.Equal(
            Page.Replace("<div id=h>", "<div id=h><b>x</b>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Prepend(Id(d, "h"), "<b>x</b>")]));
        Assert.Equal(
            Page.Replace("<div id=h>", "<main><div id=h>", StringComparison.Ordinal).Replace("</div></body>", "</div></main></body>", StringComparison.Ordinal),
            Apply(Page, d => [Edit.Wrap(Id(d, "h"), "<main></main>")]));
        Assert.Equal(
            "<body></body>",
            Apply(Page, d => [Edit.Remove(Id(d, "h"))]));
    }

    [Fact]
    public void Edits_in_nested_roots_and_a_host_without_an_end_tag()
    {
        const string nested = "<body><a-b id=o><template shadowrootmode=open><c-d id=i><template shadowrootmode=closed><p id=deep>x</p></template><u id=lt>t</u></c-d></template></a-b></body>";
        Assert.Equal(
            nested.Replace("<p id=deep>", "<p id=deep title=\"q\">", StringComparison.Ordinal),
            Apply(nested, d => [Edit.SetAttribute(Id(d, "deep"), "title", "q")]));
        Assert.Equal(
            nested.Replace("<u id=lt>t</u>", string.Empty, StringComparison.Ordinal),
            Apply(nested, d => [Edit.Remove(Id(d, "lt"))]));

        // The paragraph is closed by the next paragraph, so the host has no end tag; the template sits inside its bytes.
        const string open = "<body><p id=h><template shadowrootmode=open><b id=in>x</b></template>a<p id=n>next";
        Assert.Equal(
            open.Replace("<b id=in>", "<b id=in title=\"t\">", StringComparison.Ordinal),
            Apply(open, d => [Edit.SetAttribute(Id(d, "in"), "title", "t")]));
        Assert.Equal(
            open.Replace("<p id=h>", string.Empty, StringComparison.Ordinal).Replace("<template shadowrootmode=open><b id=in>x</b></template>a", string.Empty, StringComparison.Ordinal),
            Apply(open, d => [Edit.Remove(Id(d, "h"))]));
    }

    [Fact]
    public void Several_edits_in_one_transaction_across_the_boundary()
    {
        Assert.Equal(
            "<body><div id=h><template shadowrootmode=open><p id=a class=z>one</p><slot></slot><i>y</i></template><span id=l title=\"t\">light</span></div></body>",
            Apply(Page, d => [Edit.SetAttribute(Id(d, "a"), "class", "z"), Edit.SetAttribute(Id(d, "l"), "title", "t"), Edit.Append(Id(d, "h").ShadowRoot, "<i>y</i>")]));
    }

    [Fact]
    public void Inserted_markup_with_a_declarative_root_attaches_it_and_the_edit_verifies()
    {
        string html = Apply(Page, d => [Edit.InsertAfter(Id(d, "h"), "<my-x id=n><template shadowrootmode=closed shadowrootclonable><i id=ni>a</i></template>b</my-x>")]);
        Document d2 = ShadowDomModelTests.Parse(html);
        Node n = ShadowDomModelTests.ById(d2, "n");
        Assert.True(n.IsShadowHost);
        Assert.Equal(ShadowRootMode.Closed, n.ShadowRoot.ShadowRootMode);
        Assert.True(n.ShadowRoot.Clonable);
        Assert.Equal("a", n.ShadowRoot.TextContent);
        Assert.StartsWith(Page[..Page.IndexOf("</div>", StringComparison.Ordinal)], html, StringComparison.Ordinal);
    }

    [Fact]
    public void Replacing_a_host_with_a_root_by_markup_and_by_a_wrapper_round_trips()
    {
        string html = Apply(Page, d => [Edit.Replace(Id(d, "h"), "<section id=h><template shadowrootmode=open><b>new</b></template></section>")]);
        Assert.Equal("new", ShadowDomModelTests.ById(ShadowDomModelTests.Parse(html), "h").ShadowRoot.TextContent);
        string wrapped = Apply(Page, d => [Edit.Wrap(Id(d, "a"), "<my-w><template shadowrootmode=open><slot></slot></template></my-w>")]);
        Document d3 = ShadowDomModelTests.Parse(wrapped);
        Node a = ShadowDomModelTests.ById(d3, "a");
        Assert.Equal("my-w", a.Parent.LocalName);
        Assert.True(a.Parent.IsShadowHost);
    }
}
