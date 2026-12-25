using System;
using System.Linq;
using System.Reflection;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Looking for the twin of a removed rule writes out no selector but those of the rules written like it.</summary>
public class NeutralRulesWorkTests
{
    [Fact]
    public void A_sheet_that_goes_writes_out_no_selector_of_the_rules_that_stay()
    {
        MutableDocument page = MutableDocument.Parse(
            "<!doctype html><style>" + string.Concat(Enumerable.Range(0, 100).Select(i => $".r{i} > b {{ color: red }}"))
            + ".twin { color: blue }</style><style>.twin { color: blue }</style><body><p class=twin>x");
        WorkingSnapshot snapshot = page.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, page.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();

        page.DocumentElement.FirstChild.LastChild.Remove();
        RestyleResult result = styles.Restyle(page.Commit());

        Assert.False(result.FullRecompute);
        Assert.Empty(result.RestyledElements);
        FieldInfo text = typeof(SelectorList).GetField("_text", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.DoesNotContain(
            styles.Database.Rules.Where(r => r.Origin == StyleOrigin.Author && r.RuleNode.Prelude.Trimmed().Raw is ['.', 'r', ..]),
            r => text.GetValue(r.Selectors) is not null);
    }
}
