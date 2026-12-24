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

    [Theory]
    [InlineData(1024, "", 1024, false)]
    [InlineData(1025, "", 1024, true)]
    [InlineData(1023, "\U0001F600z", 1023, true)]
    public void A_long_name_is_cut_in_findings_and_whole_in_the_tree(int letters, string tail, int kept, bool cut)
    {
        string name = new string('v', letters) + tail;
        Document document = Document.Parse("<!doctype html><p id=l>" + name + "</p><a href=x aria-labelledby=l></a>");
        CheckReport report = new Checker().Check(document, new CheckOptions { RuleIds = ["link-descriptive"] });
        string expected = name[..kept] + (cut ? "\u2026" : string.Empty);
        Assert.Equal(expected, Assert.Single(Assert.Single(report.Results).Findings).Value);
        Assert.Equal(name, report.Tree.Find(document.Root.QuerySelector("a"))!.Name.Value);
        foreach (string output in new[] { report.ToNativeJson(), report.ToSarifJson() })
        {
            Assert.Equal(!cut, output.Contains(name, StringComparison.Ordinal));
        }
    }

    [Fact]
    public void A_long_name_shared_by_links_and_frames_is_cut_in_the_messages()
    {
        string name = new('v', 3000);
        CheckReport report = new Checker().Check(Document.Parse(
            "<!doctype html><p id=l>" + name + "</p><p><a href=a aria-labelledby=l></a><a href=b aria-labelledby=l></a></p><iframe src=a aria-labelledby=l></iframe><iframe src=b aria-labelledby=l></iframe>"));
        RuleResult[] quoting = [.. report.Results.Where(r => r.Message.Contains(" named \"v", StringComparison.Ordinal))];
        Assert.Equal(3, quoting.Select(r => r.RuleId).Distinct().Count());
        Assert.All(quoting, r => Assert.Contains("\"" + name[..1024] + "\u2026\"", r.Message, StringComparison.Ordinal));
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
