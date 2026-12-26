using System.Globalization;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A page that keeps replacing its rules keeps no name in the rule index that no rule is filed under any more.</summary>
public class RuleIndexGrowthTests
{
    private static string Sheet(int i)
    {
        string n = i.ToString(CultureInfo.InvariantCulture);
        return ".c" + n + "{color:red} #i" + n + "{color:red} t" + n + "-x{color:red} [data-a" + n + "]{color:red}"
            + " .h" + n + ":hover{color:red} .b" + n + "::before{content:'x'}";
    }

    private static (int All, int Dynamic, int Before) Keys(DocumentStyles styles) =>
        (styles.Engine.Db.Index.KeyCount, styles.Engine.Db.DynamicIndex.KeyCount, styles.Engine.Db.PseudoIndex.Values.Sum(x => x.KeyCount));

    [Fact]
    public void ReplacingRulesLeavesNoKeys()
    {
        // Enough rules that stay, so that a change derives the indexes from the ones before.
        var kept = new StringBuilder();
        for (int i = 0; i < 100; i++)
        {
            kept.Append(".k").Append(i.ToString(CultureInfo.InvariantCulture)).Append("{margin-left:1px}");
        }

        var document = MutableDocument.Parse("<!DOCTYPE html><style>" + kept + "</style><style id=s>" + Sheet(0) + "</style><p id=p class=k1>x</p>");
        document.Commit();
        WorkingSnapshot snapshot = document.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot, new StyleSourceOptions()));
        MutableNode style = document.DocumentElement.FirstChild.LastChild;
        (int All, int Dynamic, int Before) first = default;

        for (int i = 1; i <= 50; i++)
        {
            style.RemoveChild(style.FirstChild);
            style.AppendChild(document.CreateTextNode(Sheet(i)));
            document.Commit();
            WorkingSnapshot next = document.Snapshot();
            styles = styles.Restyle(document.ChangesSince(snapshot), snapshot, next).Styles;
            snapshot = next;
            if (i == 1)
            {
                first = Keys(styles);
            }
        }

        Assert.Equal(first, Keys(styles));
        Assert.True(first.All >= 104 && first.Dynamic > 0 && first.Before > 0, first.ToString());
    }
}
