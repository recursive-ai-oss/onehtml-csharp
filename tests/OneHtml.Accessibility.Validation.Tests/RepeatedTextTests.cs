using System;
using System.Linq;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

/// <summary>Pages where every result would repeat one long value.</summary>
public sealed class RepeatedTextTests
{
    [Fact]
    public void A_long_id_on_an_ancestor_is_not_repeated_in_every_result()
    {
        string id = new('i', 5000);
        CheckReport report = new Checker().Check(Document.Parse("<!doctype html><div id=" + id + ">" + string.Concat(Enumerable.Repeat("<img>", 200)) + "</div>"));
        var options = new ExportOptions { IncludePassed = true };
        foreach (string output in new[] { report.ToNativeJson(options), report.ToAxeJson(options), report.ToSarifJson(options) })
        {
            // Once at most: the div's own excerpts, not one copy for each image below it.
            Assert.DoesNotContain(id, output, StringComparison.Ordinal);
        }
    }
}
