using RecursiveAI.OneHtml.Parsing;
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
}
