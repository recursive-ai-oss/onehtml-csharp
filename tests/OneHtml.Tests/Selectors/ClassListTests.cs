using System;
using System.Linq;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary><c>ClassList.Contains</c> searches the attribute text; it must agree with splitting it into tokens.</summary>
public class ClassListTests
{
    [Fact]
    public void Contains_agrees_with_the_tokens()
    {
        var r = new Random(1);
        const string alphabet = "ab- \t\n";
        string Text(int max) => new([.. Enumerable.Range(0, r.Next(max)).Select(_ => alphabet[r.Next(alphabet.Length)])]);
        for (int i = 0; i < 20000; i++)
        {
            string value = Text(14), token = Text(4);
            Document doc = Document.Parse("<p class=\"" + value + "\">");
            Node p = doc.DocumentElement.LastChild.FirstChild;
            bool expected = token.Length > 0 && value.Split([' ', '\t', '\n'], StringSplitOptions.RemoveEmptyEntries).Contains(token);
            Assert.True(p.ClassList.Contains(token) == expected, $"'{value}' / '{token}'");
        }
    }
}
