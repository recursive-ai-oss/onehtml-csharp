using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

/// <summary>An item a forgiving list keeps only as text, where the cascade looks into the list.</summary>
public sealed class InvalidItemTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(40)]
    public void An_invalid_item_of_is_does_not_break_a_generated_box(int items)
    {
        string list = string.Join(",", Enumerable.Range(0, items).Select(i => ".n" + i));
        Document doc = Document.Parse("<!DOCTYPE html><style>div:hover:is(" + list + ", ::nope)::before{content:'x'}</style><div>");
        Assert.Null(DocumentStyles.Create(doc).GetPseudoStyle(doc.DocumentElement.QuerySelector("div"), PseudoElementKind.Before));
    }
}
