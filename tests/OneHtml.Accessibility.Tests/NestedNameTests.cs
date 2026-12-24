using System;
using System.Linq;
using RecursiveAI.OneHtml.Accessibility.Tree;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

// A name from contents reads everything below its element, so nested elements named that way read the same text again and again.
public sealed class NestedNameTests
{
    private static string Repeat(string s, int n) => string.Concat(Enumerable.Repeat(s, n));

    // Bytes allocated, not seconds, tell the two apart on any machine: copying the text once for every heading above it took
    // hundreds of megabytes here, and minutes at four times the depth.
    [Theory]
    [InlineData(10_000)]
    [InlineData(200_000)]
    public void Deeply_nested_headings_do_not_copy_their_text_over_and_over(int textLength)
    {
        const int depth = 1000;
        Document doc = Document.Parse(Repeat("<div role=heading>", depth) + new string('x', textLength));
        DocumentStyles styles = DocumentStyles.Create(doc);
        string expected = new('x', Math.Min(textLength, 65536));
        long before = GC.GetAllocatedBytesForCurrentThread();
        AccessibilityTree tree = AccessibilityTree.Build(doc, styles);
        PageOutline outline = PageOutline.Create(doc, styles);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(allocated < 64 << 20, "allocated " + allocated);
        Assert.Equal(depth, outline.Headings.Count);
        Assert.All(outline.Headings, h => Assert.Equal(expected, h.Name));
        Assert.Equal(depth, tree.Nodes.Count(n => n.AriaRole?.Name == "heading" && n.Name.Value == expected));

        // Equal long names are one string, not one copy for each element.
        Assert.Same(outline.Headings[0].Name, outline.Headings[depth - 1].Name);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(1500)]
    [InlineData(3000)]
    public void A_shorter_longest_name_cuts_the_full_name(int longest)
    {
        string page = "<style>.u{text-transform:uppercase}.p::before{content:'" + new string('q', 2000) + "  r '}"
            + ".p::after{content:attr(title) ' z'}</style>"
            + "<div role=heading> one  <span class=u>" + Repeat("two \n ", 600) + "</span><div role=heading><p class=p title='  t '>"
            + new string(' ', 3000) + "three</p><button aria-label='" + Repeat("label  ", 700) + "'></button>"
            + "<a href=x>" + new string('y', 5000) + "</a><span>   </span>four</div></div>"
            + "<div role=heading><span>" + new string(' ', 2000) + "</span></div>"
            + "<div role=heading title=fallback><div>  </div></div>";
        Document doc = Document.Parse(page);
        DocumentStyles styles = DocumentStyles.Create(doc);
        AccessibilityTree full = AccessibilityTree.Build(doc, styles, options: new AccessibilityOptions { MaxNameLength = int.MaxValue });
        AccessibilityTree cut = AccessibilityTree.Build(doc, styles, options: new AccessibilityOptions { MaxNameLength = longest });
        Assert.Contains(full.Nodes, n => n.Name.Value.Length > 10_000);
        Assert.Equal(full.Nodes.Count, cut.Nodes.Count);
        // Text nodes keep their text whole: the longest name is about computed names.
        foreach ((AxNode f, AxNode c) in full.Nodes.Zip(cut.Nodes).Where(p => p.First.DomNode.IsElement))
        {
            Assert.Equal(f.Name.Value.Length <= longest ? f.Name.Value : f.Name.Value[..longest], c.Name.Value);
            Assert.Equal(f.Name.Source, c.Name.Source);
        }
    }
}
