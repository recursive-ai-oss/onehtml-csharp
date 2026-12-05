using System.IO;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>WPT <c>dom/nodes/Document-createElement-namespace.html</c>: the XML files it loads, parsed by their extension's type, and the documents it makes in script.</summary>
public sealed class WptXmlNamespaceTests
{
    private const string Xhtml = "http://www.w3.org/1999/xhtml";

    private static string Dir => Path.Combine(TestPaths.TestData, "wpt", "domparsing", "createElement-namespace", "Document-createElement-namespace-tests");

    private static void TestDoc(MutableDocument d, string contentType)
    {
        Assert.Equal(contentType, d.ContentType);
        string? expected = contentType is "text/html" or "application/xhtml+xml" ? Xhtml : null;
        Assert.Equal(expected, d.CreateElementDom("x").NamespaceUri);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("minimal_html")]
    [InlineData("xhtml")]
    [InlineData("svg")]
    [InlineData("mathml")]
    [InlineData("bare_xhtml")]
    [InlineData("bare_svg")]
    [InlineData("bare_mathml")]
    [InlineData("xhtml_ns_removed")]
    [InlineData("xhtml_ns_changed")]
    public void Loaded_files(string name)
    {
        foreach ((string ext, string type) in new[] { ("xhtml", "application/xhtml+xml"), ("xml", "application/xml"), ("svg", "image/svg+xml") })
        {
            string path = Path.Combine(Dir, name + "." + ext);
            // The file is served as the type its extension gives, and a browser shows an error document for one that is not well-formed; both are XML documents.
            MutableDocument d = MutableDocument.ParseXml(File.ReadAllText(path), type);
            TestDoc(d, type);
        }
    }

    [Fact]
    public void Documents_made_in_script()
    {
        TestDoc(MutableDocument.CreateHtmlDocument(string.Empty), "text/html");
        TestDoc(MutableDocument.ImplementationCreateDocument(null, string.Empty), "application/xml");
        TestDoc(MutableDocument.ImplementationCreateDocument(Xhtml, "html"), "application/xhtml+xml");
        TestDoc(MutableDocument.ImplementationCreateDocument("http://www.w3.org/2000/svg", "svg"), "image/svg+xml");
        TestDoc(MutableDocument.ImplementationCreateDocument("http://www.w3.org/1998/Math/MathML", "math"), "application/xml");
        TestDoc(MutableDocument.ParseFromString(string.Empty, "text/html"), "text/html");
        TestDoc(MutableDocument.ParseFromString("<root/>", "text/xml"), "text/xml");
        TestDoc(MutableDocument.ParseFromString("<root/>", "application/xml"), "application/xml");
        TestDoc(MutableDocument.ParseFromString("<html/>", "application/xhtml+xml"), "application/xhtml+xml");
        TestDoc(MutableDocument.ParseFromString("<math/>", "image/svg+xml"), "image/svg+xml");
    }
}
