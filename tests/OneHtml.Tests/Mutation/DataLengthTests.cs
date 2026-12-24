using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The length of character data, and whether it is only ASCII whitespace, without its string.</summary>
[Collection(SerialRun.Name)]
public class DataLengthTests
{
    [Theory]
    [InlineData("", true)]
    [InlineData(" \t\n\f\r ", true)]
    [InlineData(" a ", false)]
    [InlineData("\u00a0", false)]
    [InlineData("\u000b", false)]
    [InlineData("\u2003", false)]
    public void Character_data_of_every_kind_agrees_with_Data(string data, bool white)
    {
        MutableDocument xml = MutableDocument.ParseXml("<r/>");
        MutableNode root = xml.DocumentElement;
        MutableNode[] nodes = [xml.CreateTextNode(data), xml.CreateCDataSection(data), xml.CreateComment(data), xml.CreateProcessingInstruction("t", data)];
        foreach (MutableNode n in nodes)
        {
            root.AppendChild(n);
            Assert.Equal(n.Data.Length, n.DataLength);
            Assert.Equal(white, n.IsDataWhitespace);
        }

        xml.Commit();
        Document doc = xml.Snapshot().Document;
        foreach (Node n in doc.DocumentElement.ChildNodes)
        {
            Assert.Equal(n.Data.Length, n.DataLength);
            Assert.Equal(white, n.IsDataWhitespace);
        }
    }

    [Fact]
    public void Other_nodes_have_no_data()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><p>x</p>");
        foreach (MutableNode n in new[] { d.Root, d.DocumentElement, d.Root.FirstChild, d.CreateDocumentFragment() })
        {
            Assert.Equal(0, n.DataLength);
            Assert.False(n.IsDataWhitespace);
        }

        d.Commit();
        Node element = d.Snapshot().Document.DocumentElement;
        Assert.Equal(0, element.DataLength);
        Assert.False(element.IsDataWhitespace);
    }

    [Fact]
    public void Reading_them_allocates_nothing()
    {
        MutableDocument d = MutableDocument.Parse("<p>" + new string(' ', 10000) + "x</p>");
        MutableNode text = d.DocumentElement.LastChild.FirstChild.FirstChild;
        Assert.Equal(10001, text.DataLength);
        Assert.False(text.IsDataWhitespace);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            _ = text.DataLength;
            _ = text.IsDataWhitespace;
        }

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 100);
    }
}
