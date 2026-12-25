using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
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

    [Fact]
    public void A_sheet_that_arrives_or_goes_is_read_for_the_map_only_when_something_is_asked_of_it()
    {
        MutableDocument page = MutableDocument.Parse(
            "<!doctype html><style>" + string.Concat(Enumerable.Range(0, 1000).Select(i => $".r{i} > p {{ color: red }}")) + "</style><body><div><p>x");
        WorkingSnapshot snapshot = page.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, page.CreateStyleSourceOptions(snapshot));
        styles.ComputeAll();
        MutableNode root = page.DocumentElement;
        MutableNode head = root.FirstChild;

        // Rules read by the restyles so far, on the databases they made.
        int Restyle()
        {
            RuleDatabase old = styles.Database;
            int before = old.RulesMapped;
            styles = styles.Restyle(page.Commit()).Styles;
            return old.RulesMapped - before + (ReferenceEquals(old, styles.Database) ? 0 : styles.Database.RulesMapped);
        }

        // The first change of a class reads the sheets there are.
        root.SetAttribute("class", "r1");
        Restyle();

        MutableNode style = page.CreateElement("style");
        style.SetTextContent(".new > p { color: blue }");
        head.AppendChild(style);
        Assert.Equal(0, Restyle());

        // The sheet that came is read, once for each half of the map, when a change of a class first asks.
        root.SetAttribute("class", "r2");
        Assert.Equal(2, Restyle());
        root.SetAttribute("class", "r3");
        Assert.Equal(0, Restyle());
        style.Remove();
        Assert.Equal(0, Restyle());
        root.SetAttribute("class", "r4");
        Assert.Equal(0, Restyle());
    }
}
