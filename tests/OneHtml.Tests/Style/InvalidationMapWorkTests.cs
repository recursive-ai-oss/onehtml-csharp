using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// The invalidation map is made from every rule, and again for the rules a gather brings: what it allocates is what it keeps, not
/// something for each rule it reads.
/// </summary>
public class InvalidationMapWorkTests
{
    private const int Rules = 20_000;

    [Theory]
    [InlineData("p { color: red }", 500_000)]
    [InlineData(".Card p { color: red }", 3_000_000)]
    public void ReadingARuleForTheMapAllocatesNothingItDoesNotKeep(string rule, int most)
    {
        Document doc = Document.Parse("<style>" + string.Concat(Enumerable.Repeat(rule, Rules)) + "</style><p>x");
        RuleDatabase db = DocumentStyles.Create(doc).Database;

        long before = GC.GetAllocatedBytesForCurrentThread();
        db.Invalidation.Get(FeatureKind.Class, "card", pseudo: false);
        db.Invalidation.Get(FeatureKind.Position, string.Empty, pseudo: false);

        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, most);
    }
}
