using System;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>all: revert-layer</c> in many layers makes every property roll back at every layer. Each rollback used to re-read
/// every declaration of every rule (properties times declarations); it now reads only the declarations of its own property.
/// </summary>
public class RollbackCostTests
{
    private static Document Build(int layers)
    {
        var sb = new StringBuilder("<style>@layer a0 { div { color: green; margin-top: 7px } }");
        for (int i = 1; i <= layers; i++)
        {
            sb.Append("@layer a").Append(i).Append(" { div { all: revert-layer } }");
        }

        sb.Append("</style>");
        for (int i = 0; i < 60; i++)
        {
            sb.Append("<div>x</div>");
        }

        return Document.Parse(sb.ToString());
    }

    [Fact]
    public void Many_layers_of_all_revert_layer_are_cheap_and_roll_back_to_the_first_layer()
    {
        // Each rollback used to re-read every rule, which is quadratic in the number of layers: a ratio between two sizes catches it.
        Scaling.AssertNearLinear("revert-layer layers", 48, layers =>
        {
            Document sheet = Build(layers);
            return () => DocumentStyles.Create(sheet).ComputeAll();
        });

        Document last = Build(16);
        DocumentStyles styles = DocumentStyles.Create(last);
        styles.ComputeAll();
        Document doc = last;
        foreach (Node div in doc.Root.QuerySelectorAll("div"))
        {
            Assert.Equal("green", styles.GetStyle(div).GetPropertyValue("color"));
            Assert.Equal("7px", styles.GetStyle(div).GetPropertyValue("margin-top"));
        }
    }
}
