using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Tests.Events;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The modal flag and the popover showing state end when the element leaves the document (HTML, the removing steps of dialog and popover).</summary>
public class TopLayerRemovalTests
{
    private const string Page = "<section id=s><div id=p popover>x</div><dialog id=m>y</dialog></section><div id=o></div>";

    [Theory]
    [InlineData(FormStateKind.PopoverOpen, "p")]
    [InlineData(FormStateKind.Modal, "m")]
    public void Removal_ends_the_state_once_and_a_move_keeps_it(FormStateKind kind, string id)
    {
        MutableDocument d = EV.Doc(Page);
        WorkingSnapshot s = d.Commit().Snapshot;
        MutableNode element = EV.In(d, id), section = EV.In(d, "s"), other = EV.In(d, "o");
        var changes = new List<FormStateChange>();

        d.SetFormState(element, kind, true);
        other.MoveBefore(element, default);
        section.MoveBefore(element, default);
        Assert.True(d.GetFormState(element, kind));
        d.TakeFormStateChanges(s, changes);

        // The element itself, then an ancestor; putting it back does not restore it.
        element.Remove();
        Assert.Null(d.GetFormState(element, kind));
        section.AppendChild(element);
        changes.Clear();
        d.TakeFormStateChanges(d.Commit().Snapshot, changes);
        Assert.Null(Assert.Single(changes, c => c.Kind == kind).Value);

        // A host that ends it itself as well changes nothing.
        d.SetFormState(element, kind, false);
        d.SetFormState(element, kind, null);
        Assert.Null(d.GetFormState(element, kind));
        Assert.Equal(0, d.TakeFormStateChanges(d.Commit().Snapshot, changes));

        d.SetFormState(element, kind, true);
        section.Remove();
        Assert.Null(d.GetFormState(element, kind));
        other.AppendChild(section);
        Assert.Null(d.GetFormState(element, kind));

        // Moving by inserting is a removal first.
        d.SetFormState(element, kind, true);
        other.AppendChild(element);
        Assert.Null(d.GetFormState(element, kind));
    }

    [Fact]
    public void A_commit_and_a_rebase_drop_the_states_of_elements_removed_and_put_back()
    {
        MutableDocument d = EV.Doc(Page);
        WorkingSnapshot s0 = d.Commit().Snapshot;
        MutableNode p = EV.In(d, "p"), m = EV.In(d, "m"), section = EV.In(d, "s");
        d.SetFormState(p, FormStateKind.PopoverOpen, true);
        d.SetFormState(m, FormStateKind.Modal, true);
        d.SetFormState(p, FormStateKind.Checked, true);
        DocumentStyles styles = DocumentStyles.Create(s0.Document, new StyleContext { FormState = d.GetFormStateOverrides(s0) });
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Assert.NotEqual("none", styles.GetStyle(s0.ToNode(p)).GetComputedValue("display"));

        MutableNode parent = section.Parent, next = section.NextSibling;
        section.Remove();
        parent.InsertBefore(section, next);
        DocumentCommit c = d.Commit();
        RestyleResult restyle = styles.Restyle(c);
        DocumentStyles fresh = DocumentStyles.Create(c.Snapshot.Document, new StyleContext { FormState = d.GetFormStateOverrides(c.Snapshot) });
        Assert.True(fresh.Context.FormState.Equals(restyle.Styles.Context.FormState));
        LiveDocumentStyles rebased = LiveDocumentStyles.Rebase(live, restyle, s0, c.Snapshot).Styles;
        foreach (MutableNode n in new[] { p, m })
        {
            Node node = c.Snapshot.ToNode(n);
            Assert.Equal(fresh.GetStyle(node).GetComputedValue("display"), restyle.Styles.GetStyle(node).GetComputedValue("display"));
            Assert.Equal(fresh.GetStyle(node).GetComputedValue("display"), rebased.GetStyle(node).GetPropertyValue("display"));
        }

        Assert.Equal("none", fresh.GetStyle(c.Snapshot.ToNode(p)).GetComputedValue("display"));
    }
}
