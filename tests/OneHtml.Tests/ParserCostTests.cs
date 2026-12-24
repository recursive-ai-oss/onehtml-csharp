using System;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>Small inputs that must cost memory and work in proportion to their size, bounded by what is allocated or counted, not by time.</summary>
public class ParserCostTests
{
    private static string Times(string unit, int count) => string.Concat(Enumerable.Repeat(unit, count));

    private static long Allocated(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    // Each tag adds one attribute to html or body in turn, so the two keep taking the end of the attribute table from each other.
    private static string Alternating(int count)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            sb.Append("<html a").Append(i).Append("><body b").Append(i).Append('>');
        }

        return sb.ToString();
    }

    [Fact]
    public void Attributes_merged_in_turn_into_html_and_body_take_memory_in_proportion()
    {
        string html = Alternating(4000);
        Document? doc = null;
        long allocated = Allocated(() => doc = Document.Parse(html));

        // Moving all of an element's rows for every tag took over 700 MB.
        Assert.True(allocated < 20_000_000, $"{allocated} bytes");
        foreach ((Node element, string prefix) in new[] { (doc!.DocumentElement, "a"), (doc.DocumentElement.LastChild, "b") })
        {
            var names = new System.Collections.Generic.List<string>();
            foreach (var a in element.Attributes)
            {
                names.Add(a.LocalName);
            }

            Assert.Equal(Enumerable.Range(0, 4000).Select(i => prefix + i), names);
        }
    }

    [Fact]
    public void Rows_kept_free_for_merged_attributes_do_not_count_against_the_limit()
    {
        string html = Alternating(300) + "<p z>";
        Document doc = Document.Parse(html, new ParseOptions { Limits = new ParseLimits { MaxTotalAttributes = 601 } });
        Assert.Equal(300, doc.DocumentElement.LastChild.Attributes.Count);
        var error = Assert.Throws<HtmlLimitExceededException>(
            () => Document.Parse(html, new ParseOptions { Limits = new ParseLimits { MaxTotalAttributes = 600 } }));
        Assert.Equal(nameof(ParseLimits.MaxTotalAttributes), error.LimitName);

        // The copy a mutable document makes counts the same rows.
        MutableDocument.Create(doc, new MutableDocumentOptions { MaxTotalAttributes = 601 });
    }

    private static readonly string ManyCopies =
        "<select>" + Times("<selectedcontent></selectedcontent>", 1000) + "<option>" + Times("<a></a>", 5000) + "</option>";

    [Fact]
    public void Selectedcontent_copies_over_the_node_limit_are_refused_before_they_are_made()
    {
        long allocated = Allocated(() =>
        {
            var error = Assert.Throws<HtmlLimitExceededException>(() => Document.Parse(ManyCopies));
            Assert.Equal(nameof(ParseLimits.MaxNodes), error.LimitName);
        });
        Assert.True(allocated < 20_000_000, $"{allocated} bytes");
    }

    [Fact]
    public void Selectedcontent_copies_over_the_node_limit_are_refused_by_the_incremental_parser_before_they_are_made()
    {
        var parser = new IncrementalParser();
        long allocated = Allocated(() => Assert.Throws<DomException>(() =>
        {
            parser.Feed(ManyCopies);
            parser.End();
        }));
        Assert.True(allocated < 40_000_000, $"{allocated} bytes");
    }

    [Fact]
    public void Selectedcontent_copies_over_the_node_limit_are_refused_when_a_script_changes_the_selection()
    {
        string html = "<select>" + Times("<selectedcontent></selectedcontent>", 1000) + "<option></option><option>" + Times("<a></a>", 5000);
        MutableDocument document = MutableDocument.Create(Document.Parse(html));
        var options = document.Root.QuerySelectorAll("option");
        long allocated = Allocated(() => Assert.Throws<DomException>(() => options[1].SetAttribute("selected", "")));
        Assert.True(allocated < 10_000_000, $"{allocated} bytes");
    }

    [Fact]
    public void The_incremental_parser_fills_each_appended_selectedcontent_once()
    {
        // Updating all of them for each one made two million copies of the option and ran past MaxNodes.
        string html = "<select><option><a></a></option>" + Times("<selectedcontent></selectedcontent>", 2000) + "</select>";
        var parser = new IncrementalParser(new IncrementalParserOptions { DocumentOptions = new MutableDocumentOptions { MaxNodes = 20_000 } });
        long allocated = Allocated(() =>
        {
            parser.Feed(html);
            parser.End();
        });
        Assert.True(allocated < 20_000_000, $"{allocated} bytes");
        parser.Document.Commit();
        Document parsed = parser.Document.Snapshot().Document;
        Assert.Equal(2001, parsed.DocumentElement.QuerySelectorAll("a").Count);
        Assert.Equal(2000, parsed.DocumentElement.QuerySelectorAll("selectedcontent > a").Count);
    }

    [Fact]
    public void A_long_host_name_is_read_once_however_many_templates_ask()
    {
        string name = "x-" + new string('a', 20_000) + "!";
        Document doc = Document.Parse("<" + name + ">" + Times("<template shadowrootmode=open></template>", 1000));
        Assert.Equal(1000, doc.DocumentElement.QuerySelectorAll("template").Count);
        Assert.Equal(name.Length + 0L, TreeBuilder.LastHostNameChars);
    }

    [Theory]
    [InlineData("", "</h1>")]
    [InlineData("<button>", "</body>")]
    [InlineData("<p><button>", "<div></div>")]
    [InlineData("<p><button>", "</p></p>")]
    [InlineData("<li><ul>", "</li>")]
    [InlineData("", "<li></li>")]
    [InlineData("", "<dd></dd>")]
    [InlineData("<select><marquee>", "<input>")]
    [InlineData("<ruby><marquee>", "<rt></rt>")]
    [InlineData("", "<table></table>")]
    public void Tags_under_a_deep_stack_do_not_walk_it_each_time(string prefix, string repeated)
    {
        Document.Parse(prefix + Times("<span>", 2000) + Times(repeated, 2000));

        // A walk down the stack for each of them passes four million elements.
        Assert.True(TreeBuilder.LastStackSteps < 400_000, $"{TreeBuilder.LastStackSteps} elements passed");
    }

    [Fact]
    public void A_changing_stack_does_not_build_the_index_again_and_again()
    {
        // Each repetition moves elements in the middle of the stack and then asks for an end tag that matches nothing.
        string html = Times("<span>", 2000) + Times("<b><div></b></div></x>", 2000);
        long allocated = Allocated(() => Document.Parse(html));
        Assert.True(allocated < 20_000_000, $"{allocated} bytes");
    }

    [Theory]
    [InlineData("<h2>", "</h1>")]
    [InlineData("<p><button>", "<div></div>")]
    [InlineData("<p>", "<div></div>")]
    [InlineData("<ul><li>", "<ol></li></ol>")]
    [InlineData("<li>", "<li></li>")]
    [InlineData("<li><div>", "<li></li>")]
    [InlineData("<dt><ul>", "<dd></dd>")]
    [InlineData("<table><tr><td>", "<table></table>")]
    public void The_index_puts_the_text_where_the_walk_does(string prefix, string repeated)
    {
        // The same shape below the depth of the index and far above it ends in the same element.
        string Ends(int depth)
        {
            string outer = prefix.StartsWith("<li><div>", StringComparison.Ordinal) ? "<ul>" : string.Empty;
            Node node = Document.Parse(outer + prefix + Times("<span>", depth) + Times(repeated, 100) + "mark").Root;
            while (!(node.Kind == NodeKind.Text && node.TextContent == "mark"))
            {
                node = node.LastChild;
            }

            return node.Parent.LocalName;
        }

        Assert.Equal(Ends(3), Ends(500));
    }
}
