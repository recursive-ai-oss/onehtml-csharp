using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>The <c>:has-slotted</c> selectors of a rule database are found once and reused by every later restyle.</summary>
public class HasSlottedRestyleTests
{
    private const string Page = "<!doctype html><style>b{color:rgb(9,9,9)}</style><div id=host><template shadowrootmode=open><style>"
        + "slot{color:rgb(0,0,1)} slot:has-slotted{color:rgb(0,0,2)} slot:has-slotted(i)+p{color:rgb(0,0,3)} slot:not(:has-slotted)~span{color:rgb(0,0,4)}"
        + "</style><slot></slot><p>p</p><slot name=n></slot><p>q</p><span>s</span></template></div>";

    [Fact]
    public void Repeated_restyles_of_random_light_children_equal_a_fresh_computation()
    {
        var random = new Random(3);
        MutableDocument d = MutableDocument.Parse(Page);
        WorkingSnapshot from = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(from.Document, null, d.CreateStyleSourceOptions(from));
        styles.ComputeAll();
        MutableNode host = d.DocumentElement.GetElementById("host");
        for (int step = 0; step < 300; step++)
        {
            var children = new List<MutableNode>();
            for (MutableNode c = host.FirstChild; !c.IsNull; c = c.NextSibling)
            {
                children.Add(c);
            }

            if (children.Count > 0 && (children.Count > 4 || random.Next(2) == 0))
            {
                MutableNode child = children[random.Next(children.Count)];
                if (child.Kind == NodeKind.Element && random.Next(2) == 0)
                {
                    child.SetAttribute("slot", child.GetAttribute("slot") == "n" ? "" : "n");
                }
                else
                {
                    child.Remove();
                }
            }
            else
            {
                host.AppendChild(d.CreateElement(random.Next(2) == 0 ? "i" : "b"));
            }

            DocumentCommit commit = d.Commit();
            styles = styles.Restyle(commit).Styles;
            from = commit.Snapshot;
            DocumentStyles fresh = DocumentStyles.Create(from.Document, null, d.CreateStyleSourceOptions(from));
            Assert.Equal(Colors(fresh, from.Document), Colors(styles, from.Document));
        }
    }

    private static string Colors(DocumentStyles styles, Document document) =>
        string.Join(';', document.GetElementById("host").ShadowRoot.Children.Select(e => styles.GetStyle(e).GetPropertyValue("color")));
}
