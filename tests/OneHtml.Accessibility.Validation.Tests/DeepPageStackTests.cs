using System;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility.Validation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

// Nothing may recurse on the depth of a page. An overflowing stack ends the test process, so a failure here is a crashed run.
public sealed class DeepPageStackTests
{
    [Fact]
    public void Checking_and_exporting_a_deep_page()
    {
        string html = "<!doctype html><title>t</title><body>" + string.Concat(Enumerable.Repeat("<div>", 2_000)) + "<img src=a><input>";
        Exception? failure = null;
        var thread = new Thread(
            () => failure = Record.Exception(() =>
            {
                CheckReport report = new Checker().Check(Document.Parse(html));
                _ = report.ToNativeJson();
                _ = report.ToAxeJson();
                _ = report.ToSarifJson();
            }),
            256 * 1024);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }
}
