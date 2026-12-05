using RecursiveAI.OneHtml.Parsing;
using RecursiveAI.OneHtml.Tests.Html5lib;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Incremental;

public class IncrementalParserBasicTests
{
    [Fact]
    public void Builds_a_document_as_the_batch_parser_does()
    {
        const string Html = "<!DOCTYPE html><title>t</title><p>a<b>c<p>d &amp; e<table><tr><td>x</table><script>1</script>";
        IncrementalParser p = ParserDriver.Parse(Html, "three", 1);
        string expected = RecursiveAI.OneHtml.Tests.Html5lib.TreeConstructionSuite.Dump(Document.Parse(Html, new ParseOptions { ScriptingEnabled = true }).Root);
        string actual = ParserDriver.Dump(p);
        Assert.Contains("<table>", actual);
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData("<b><x1><x2><x3><aside></b>")]
    [InlineData("<b><em><dcell><x1><x2><x3><x4><x5><hkern><aside></b></em>")]
    public void Adoption_agency_moves_the_furthest_block_out_of_the_elements_it_leaves(string html)
    {
        // Deep chains of ordinary elements between a formatting element and a block make the algorithm unlink the block from each of them.
        Document batch = Document.Parse(html);
        Assert.Null(DocumentInvariants.Check(batch));
        Assert.Equal(TreeConstructionSuite.Dump(batch.Root), ParserDriver.Dump(ParserDriver.Parse(html, "three", 2)));
    }
}
