using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Tests.Events;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>The form tables of a tree take a walk over all of it, so only a question about a radio group or a default button builds them.</summary>
public class FormTablesWorkTests
{
    private const string Controls = "<form><input id=c type=checkbox><input id=a type=radio name=g><input id=b type=radio name=g></form><p id=p></p>";

    [Fact]
    public void Queries_over_a_ticked_checkbox_build_no_form_tables()
    {
        MutableDocument d = EV.Doc(Controls);
        MutableNode c = EV.In(d, "c");
        c.Checked = true;
        for (int i = 0; i < 3; i++)
        {
            EV.In(d, "p").AppendChild(d.CreateElement("span"));
            Assert.Equal(c, d.DocumentElement.QuerySelector("input:checked"));
            Assert.False(d.LiveDocument().Index.HasForms);
        }
    }

    [Fact]
    public void Queries_over_a_ticked_radio_build_them_only_for_indeterminate_and_follow_the_tree()
    {
        MutableDocument d = EV.Doc(Controls);
        MutableNode a = EV.In(d, "a");
        MutableNode b = EV.In(d, "b");
        a.Checked = true;
        EV.In(d, "p").AppendChild(d.CreateElement("span"));
        Assert.Equal(a, d.DocumentElement.QuerySelector("input:checked"));
        Assert.False(d.LiveDocument().Index.HasForms);

        Assert.False(b.Matches(":indeterminate"));
        a.SetAttribute("name", "other"); // b is now alone in its group, with nothing checked
        Assert.True(b.Matches(":indeterminate"));
        a.SetAttribute("name", "g");
        Assert.False(b.Matches(":indeterminate"));
        a.Checked = false;
        Assert.True(b.Matches(":indeterminate"));
    }

    [Fact]
    public void Ticking_a_box_builds_no_form_tables()
    {
        MutableDocument d = EV.Doc("<style>input:checked ~ p { color: red }</style>" + Controls);
        MutableNode c = EV.In(d, "c");
        WorkingSnapshot snapshot = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(snapshot.Document));
        var changes = new System.Collections.Generic.List<FormStateChange>();
        for (int i = 0; i < 3; i++)
        {
            c.Checked = i % 2 == 0;
            changes.Clear();
            d.TakeFormStateChanges(snapshot, changes);
            live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
            Assert.False(snapshot.Document.Index.HasForms);
        }
    }
}
