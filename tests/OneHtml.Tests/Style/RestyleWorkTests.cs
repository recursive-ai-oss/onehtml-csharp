using System;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A restyle after one list item comes or goes matches and cascades as many elements in a long list as in a short one, under the page
/// rules that read positions.
/// </summary>
public class RestyleWorkTests
{
    private static (int Compared, int Cascaded) Work(string css, int items, Action<MutableDocument, MutableNode> edit, bool userAgent = false)
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>" + css + "</style><ul></ul>");
        MutableNode list = document.Root.QuerySelector("ul");
        for (int i = 0; i < items; i++)
        {
            list.AppendChild(Item(document));
        }

        document.Commit();
        DocumentStyles styles = DocumentStyles.Create(document.Snapshot().Document, null, new StyleSourceOptions { IncludeUserAgentSheet = userAgent });
        styles.ComputeAll();
        edit(document, list);
        DocumentCommit commit = document.Commit();
        (RestyleWork.Compared, RestyleWork.Cascaded) = (0, 0);
        RestyleResult result = styles.Restyle(commit);
        Assert.False(result.FullRecompute);
        return (RestyleWork.Compared, RestyleWork.Cascaded);
    }

    [Fact]
    public void Styles_of_nodes_that_kept_their_places_are_taken_over_without_being_looked_at()
    {
        MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><style>p{color:red}</style><body></body>");
        MutableNode body = document.Root.QuerySelector("body");
        for (int i = 0; i < 5000; i++)
        {
            MutableNode p = document.CreateElement("p");
            p.SetTextContent("item");
            body.AppendChild(p);
        }

        document.Commit();
        WorkingSnapshot before = document.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(before.Document);
        styles.ComputeAll();
        for (int step = 0; step < 4; step++)
        {
            // A text in the middle, then an element at the end, then one in the middle.
            if (step < 2)
            {
                body.FirstChild.SetTextContent("step " + step);
            }
            else
            {
                body.InsertBefore(document.CreateElement("p"), step == 2 ? default : body.LastChild);
            }

            document.Commit();
            WorkingSnapshot after = document.Snapshot();
            RestyleWork.Carried = 0;
            styles = styles.Restyle(document.ChangesSince(before), before, after).Styles;
            before = after;

            // The first change fills a table anew; after it only the pieces the change is in are filled.
            if (step > 0)
            {
                Assert.InRange(RestyleWork.Carried, 1, 2 * 256);
            }

            DocumentStyles fresh = DocumentStyles.Create(after.Document);
            for (int i = 0; i < after.Document.NodeCount; i++)
            {
                Node node = after.Document.GetNode(i);
                if (node.Kind == NodeKind.Element)
                {
                    Assert.Equal(fresh.GetStyle(node).GetComputedValue("color"), styles.GetStyle(node).GetComputedValue("color"));
                }
            }
        }
    }

    private static MutableNode Item(MutableDocument document)
    {
        MutableNode item = document.CreateElement("li");
        item.SetInnerHtml("<input type=checkbox><label>item</label><button>x</button>");
        return item;
    }

    private static void Append(MutableDocument document, MutableNode list) => list.AppendChild(Item(document));

    private static void Insert(MutableDocument document, MutableNode list) => list.InsertBefore(Item(document), list.FirstChild.NextSibling.NextSibling);

    private static void Remove(MutableDocument document, MutableNode list) => list.RemoveChild(list.FirstChild.NextSibling.NextSibling);

    [Theory]
    [InlineData("li:last-child{color:red}")]
    [InlineData("li:last-child label{color:red}")]
    [InlineData("li+li{margin-top:1px}")]
    [InlineData("li+li label{margin-top:1px}")]
    [InlineData("li:first-child{color:red}")]
    [InlineData("li:only-child{color:red}")]
    public void The_work_of_one_item_does_not_grow_with_the_list(string css)
    {
        foreach (Action<MutableDocument, MutableNode> edit in new Action<MutableDocument, MutableNode>[] { Append, Insert, Remove })
        {
            (int Compared, int Cascaded) few = Work(css, 20, edit), many = Work(css, 2000, edit);
            Assert.Equal(few, many);
            Assert.InRange(many.Compared, 0, 8);
            Assert.InRange(many.Cascaded, 0, 16);
        }
    }

    // The rules of the user-agent sheet that read the state of form controls are followed from the controls that came or went.
    [Fact]
    public void Form_controls_under_the_user_agent_sheet_do_not_make_the_work_grow()
    {
        foreach (Action<MutableDocument, MutableNode> edit in new Action<MutableDocument, MutableNode>[] { Append, Insert, Remove })
        {
            (int Compared, int Cascaded) few = Work("li+li{margin-top:1px}", 20, edit, userAgent: true), many = Work("li+li{margin-top:1px}", 2000, edit, userAgent: true);
            Assert.Equal(few, many);
        }
    }

    // Each item is a component with its own shadow root and the same sheet: a new one brings its own elements to look at and no other.
    [Theory]
    [InlineData(":host{display:flex} label{flex:1}")]
    [InlineData(":host(.a){color:red} ::slotted(p){color:red} x-i::part(t){color:red}")]
    public void A_new_component_does_not_make_the_others_be_looked_at(string css)
    {
        static (int Compared, int Cascaded) Components(string css, int items)
        {
            MutableDocument document = MutableDocument.Parse("<!DOCTYPE html><ul></ul>");
            MutableNode list = document.Root.QuerySelector("ul");
            void Add()
            {
                MutableNode item = document.CreateElement("x-i");
                list.AppendChild(item);
                item.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<style>" + css + "</style><label part=t>item</label>");
            }

            for (int i = 0; i < items; i++)
            {
                Add();
            }

            document.Commit();
            WorkingSnapshot snapshot = document.Snapshot();
            DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, document.CreateStyleSourceOptions(snapshot));
            styles.ComputeAll();
            Add();
            DocumentCommit commit = document.Commit();
            (RestyleWork.Compared, RestyleWork.Cascaded) = (0, 0);
            Assert.False(styles.Restyle(commit).FullRecompute);
            return (RestyleWork.Compared, RestyleWork.Cascaded);
        }

        (int Compared, int Cascaded) few = Components(css, 20), many = Components(css, 2000);
        Assert.Equal(few, many);
        Assert.InRange(many.Compared, 0, 8);
    }

    // Every item after the new one changes colour; those before it are left alone.
    [Fact]
    public void Odd_items_are_looked_at_from_the_change_on()
    {
        const string Css = "li:nth-child(odd){color:blue}";
        Assert.Equal(Work(Css, 20, Append), Work(Css, 2000, Append));

        static void NearTheEnd(MutableDocument document, MutableNode list) => list.InsertBefore(Item(document), list.LastChild);
        (int Compared, int Cascaded) few = Work(Css, 20, NearTheEnd), many = Work(Css, 2000, NearTheEnd);
        Assert.Equal(few, many);
        Assert.InRange(many.Cascaded, 1, 12);
    }
}
