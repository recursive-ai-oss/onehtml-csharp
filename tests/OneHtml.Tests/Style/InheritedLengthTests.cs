using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A child inherits its parent's computed value (CSS Cascade 5 section 7.1), so a relative length is finished where it is declared and not read again
/// against the child's font size.
/// </summary>
public class InheritedLengthTests
{
    private static ComputedStyle Style(DocumentStyles s, string id) => s.GetStyle(s.Document.GetElementById(id));

    [Theory]
    [InlineData("letter-spacing:1em", "letter-spacing", "10px", "10px")]
    [InlineData("word-spacing:1em", "word-spacing", "10px", "10px")]
    [InlineData("text-indent:2em", "text-indent", "20px", "20px")]
    [InlineData("text-indent:calc(1em + 2px)", "text-indent", "12px", "calc(10px + 2px)")]
    [InlineData("text-indent:10%", "text-indent", "10%", "10%")]
    [InlineData("line-height:1.5em", "line-height", "15px", "15px")]
    [InlineData("line-height:150%", "line-height", "15px", "15px")]
    [InlineData("line-height:calc(150% + 1px)", "line-height", "16px", "calc(15px + 1px)")]
    [InlineData("line-height:1.5", "line-height", "60px", "1.5")]
    [InlineData("letter-spacing:2rem", "letter-spacing", "32px", "32px")]
    [InlineData("letter-spacing:1lh", "letter-spacing", "12px", "12px")]
    [InlineData("letter-spacing:10vw", "letter-spacing", null, null)]
    [InlineData("border-spacing:1em", "border-spacing", "10px", "10px")]
    [InlineData("border-spacing:1em 2em", "border-spacing", "10px 20px", "10px 20px")]
    [InlineData("text-shadow:1em 2em red", "text-shadow", null, "10px 20px red")]
    [InlineData("--l:2em;letter-spacing:var(--l)", "letter-spacing", "20px", "20px")]
    [InlineData("letter-spacing:1ex", "letter-spacing", null, "1ex")]
    public void A_child_has_the_length_its_parent_computed(string declaration, string property, string? computed, string? tokens)
    {
        foreach (string keyword in new[] { "", "unset", "revert", "revert-layer", "inherit" })
        {
            // ex is the renderer's to measure, so only the default way of inheriting keeps it as written.
            if (keyword == "inherit" && declaration.EndsWith("ex", System.StringComparison.Ordinal))
            {
                continue;
            }

            string own = keyword.Length == 0 ? string.Empty : ";" + property + ":" + keyword;
            DocumentStyles s = CascadeTests.Styles("<div id=o style=\"font-size:10px;" + declaration + "\"><b><p id=t style=\"font-size:40px" + own + "\">");
            ComputedStyle parent = Style(s, "o"), child = Style(s, "t");
            if (computed is not null)
            {
                Assert.Equal(computed, child.GetComputedValue(property));
            }
            else if (tokens != "1ex")
            {
                Assert.Equal(parent.GetComputedValue(property), child.GetComputedValue(property));
            }

            if (tokens is not null)
            {
                Assert.Equal(tokens, child.GetValue(property)!.Text);
            }

            if (property == "border-spacing")
            {
                // Its two halves are what cascades; neither question is answered for the shorthand.
                continue;
            }

            Assert.Equal(keyword == "inherit", child.IsExplicitInherit(property));
            Assert.Equal(keyword == "inherit", child.GetValue(property)!.IsInherited);
        }
    }

    [Theory]
    [InlineData("2em", "32px")]
    [InlineData("150%", "24px")]
    [InlineData("2rem", "32px")]
    [InlineData("calc(1em + 4px)", "20px")]
    [InlineData("medium", "medium")]
    public void The_font_size_a_child_reads_is_finished(string declared, string tokens)
    {
        DocumentStyles s = CascadeTests.Styles("<div id=o style=\"font-size:" + declared + "\"><div><p id=t>");
        Assert.Equal(tokens, Style(s, "t").GetValue("font-size")!.Text);
        Assert.Equal(Style(s, "o").FontSizePx, Style(s, "t").FontSizePx);
        Assert.Equal(declared, Style(s, "o").GetValue("font-size")!.Text);
    }

    [Fact]
    public void The_declaring_element_keeps_the_written_value_and_unchanged_tables_stay_shared()
    {
        DocumentStyles s = CascadeTests.Styles("<div id=o style=\"font-size:10px;letter-spacing:1em\"><p id=a><p id=b></div><div id=c style=\"letter-spacing:3px\"><p id=d>");
        Assert.Equal("1em", Style(s, "o").GetValue("letter-spacing")!.Text);
        Assert.Equal("1em", Style(s, "o").GetPropertyValue("letter-spacing"));
        Assert.Same(Style(s, "a").GetValue("letter-spacing"), Style(s, "b").GetValue("letter-spacing"));
        Assert.Same(Style(s, "c").GetValue("letter-spacing"), Style(s, "d").GetValue("letter-spacing"));
        Assert.False(Style(s, "a").IsDeclared("letter-spacing"));
    }

    [Fact]
    public void Pseudo_elements_highlights_and_shadow_trees_inherit_the_same()
    {
        DocumentStyles s = CascadeTests.Styles("<style>#o{font-size:10px;letter-spacing:1em}#o::before,#t::before{content:'x';font-size:40px}" +
            "#o::first-line{font-size:30px}#o::selection{text-decoration:underline .2em;text-shadow:1em 1em red}#t{font-size:40px}</style>" +
            "<div id=o><p id=t></p></div><div id=h style=\"font-size:10px;letter-spacing:1em\"><template shadowrootmode=open>" +
            "<p style=font-size:40px part=p><slot style=font-size:50px></slot></p></template><i id=l style=font-size:60px></i></div>");
        Node o = s.Document.GetElementById("o"), t = s.Document.GetElementById("t");
        Assert.Equal("10px", s.GetPseudoStyle(o, PseudoElementKind.Before)!.GetComputedValue("letter-spacing"));
        Assert.Equal("10px", s.GetPseudoStyle(t, PseudoElementKind.Before)!.GetComputedValue("letter-spacing"));
        Assert.Equal("10px", s.GetPseudoStyle(o, PseudoElementKind.FirstLine)!.GetComputedValue("letter-spacing"));
        ComputedStyle selection = s.GetPseudoStyle(t, PseudoElementKind.Selection)!;
        Assert.Equal("2px", selection.GetValue("text-decoration-thickness")!.Text);
        Assert.Equal("10px 10px red", selection.GetValue("text-shadow")!.Text);

        Node host = s.Document.GetElementById("h");
        foreach (Node inner in host.ShadowRoot.DescendantElements)
        {
            Assert.Equal("10px", s.GetStyle(inner).GetComputedValue("letter-spacing"));
        }

        Assert.Equal("10px", Style(s, "l").GetComputedValue("letter-spacing"));
    }

    [Fact]
    public void A_new_viewport_or_container_size_reaches_the_children()
    {
        Document d = Document.Parse("<!doctype html><div id=c style=container-type:inline-size><div id=o style=\"font-size:2vw;letter-spacing:1em;word-spacing:10cqw\"><p id=t style=font-size:40px>");
        DocumentStyles first = DocumentStyles.Create(d, StyleContext.Default
            .WithMedia(MediaFeatures.Default with { Width = 500 })
            .WithContainerSizes(ContainerSizes.Create([new KeyValuePair<Node, ContainerSize>(d.GetElementById("c"), new ContainerSize(100, 100))])));
        Assert.Equal("10px", Style(first, "t").GetValue("letter-spacing")!.Text);
        Assert.Equal("10px", Style(first, "t").GetValue("word-spacing")!.Text);
        DocumentStyles second = first.WithContext(first.Context
            .WithMedia(MediaFeatures.Default with { Width = 1000 })
            .WithContainerSizes(ContainerSizes.Create([new KeyValuePair<Node, ContainerSize>(d.GetElementById("c"), new ContainerSize(300, 100))])));
        Assert.Equal("20px", Style(second, "t").GetValue("letter-spacing")!.Text);
        Assert.Equal("30px", Style(second, "t").GetValue("word-spacing")!.Text);
    }
}
