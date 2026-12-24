using System;
using System.Linq;
using System.Text;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

/// <summary>Pages where every result would repeat one long value, or walk one long chain.</summary>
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

    [Fact]
    public void Results_deep_inside_a_form_or_dialog_block_a_task()
    {
        var html = new StringBuilder("<!doctype html><main><img id=out><form aria-label=f>");
        html.Append(string.Concat(Enumerable.Repeat("<div>", 40))).Append("<img id=a><div role=dialog aria-label=d><p><img id=b></p></div><img id=c>");
        CheckReport report = new Checker().Check(Document.Parse(html.ToString()), new CheckOptions { RuleIds = ["image-alt"] });
        Assert.Equal(
            ["out:", "a:form", "b:dialog", "c:form"],
            report.Results.Select(r => r.Target.GetAttribute("id") + ":" + r.TaskImpactReason));
    }
}
