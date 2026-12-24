using System.Linq;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

public sealed class NestedHeadingCostTests
{
    // Past the total length of the names a tree holds, a heading has none, and the finding must not then quote all its text.
    [Fact]
    public void Headings_without_a_name_quote_a_bounded_part_of_their_text()
    {
        string page = string.Concat(Enumerable.Repeat("<div role=heading>", 600)) + new string('x', 200_000);
        CheckReport report = new Checker().Check(Document.Parse(page), new CheckOptions { RuleIds = ["heading-descriptive"] });

        Assert.Equal(600, report.Results.Count);
        Assert.All(report.Results, r => Assert.InRange(Assert.Single(r.Findings).Value!.Length, 1, 65536));
    }
}
