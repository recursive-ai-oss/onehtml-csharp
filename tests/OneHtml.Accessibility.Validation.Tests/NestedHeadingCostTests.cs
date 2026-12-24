using System.Collections.Generic;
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
        Assert.All(report.Results, r => Assert.Equal(65536, Assert.Single(r.Findings).Value!.Length));

        // One string for those with a name and one for those without, not one each.
        Assert.InRange(report.Results.Select(r => r.Findings[0].Value).Distinct(ReferenceEqualityComparer.Instance).Count(), 1, 2);
    }
}
