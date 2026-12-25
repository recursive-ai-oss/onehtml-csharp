using System;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Renderers read durations of every element: the initial one must not be parsed as CSS at each read.</summary>
public class DurationReadCostTests
{
    [Theory]
    [InlineData("transition-duration")]
    [InlineData("transition-delay")]
    [InlineData("animation-delay")]
    public void ReadingTheInitialDurationCostsNoParse(string property)
    {
        Document document = Document.Parse("<!doctype html><p>x</p>");
        ComputedStyle style = DocumentStyles.Create(document).GetStyle(document.DocumentElement);
        Assert.Equal("0s", style.GetComputedValue(property));
        const int reads = 1000;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < reads; i++)
        {
            style.GetComputedValue(property);
        }

        long each = (GC.GetAllocatedBytesForCurrentThread() - before) / reads;
        Assert.True(each < 100, $"{each} bytes a read");
    }
}
