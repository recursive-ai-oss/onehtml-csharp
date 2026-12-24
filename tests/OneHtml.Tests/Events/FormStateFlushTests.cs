using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>
/// Form state of controls that are not in the tree waits without cost until they are inserted, and a flush that changes nothing allocates
/// nothing.
/// </summary>
[Collection(SerialRun.Name)]
public class FormStateFlushTests
{
    private static List<FormStateChange> Take(MutableDocument d)
    {
        d.Commit();
        var changes = new List<FormStateChange>();
        int taken = d.TakeFormStateChanges(d.Snapshot(), changes);
        Assert.Equal(changes.Count, taken);
        return changes;
    }

    private static MutableNode Box(MutableDocument d, string id)
    {
        MutableNode box = d.CreateElement("input");
        box.SetAttribute("type", "checkbox");
        box.SetAttribute("id", id);
        box.Checked = true;
        return box;
    }

    private static MutableNode Body(MutableDocument d) => d.DocumentElement.LastChild;

    private static List<string?> Checked(List<FormStateChange> changes) =>
        [.. changes.Where(c => c.Kind == FormStateKind.Checked).Select(c => c.Element.GetAttribute("id") + "=" + (c.Value is { } v ? v.ToString() : "null"))];

    [Fact]
    public void A_detached_control_waits_aside_and_is_reported_once_when_inserted()
    {
        MutableDocument d = EV.Doc("<p></p>");
        MutableNode a = Box(d, "a"), b = Box(d, "b");
        Assert.Empty(Take(d));
        Assert.Equal((0, 2), d.FormChangeCounts);

        // In the order of their last change, whatever the order of insertion.
        Body(d).AppendChild(b);
        Body(d).AppendChild(a);
        Assert.Equal(["a=True", "b=True"], Checked(Take(d)));
        Assert.Empty(Take(d));
        Assert.Equal((0, 0), d.FormChangeCounts);
    }

    [Fact]
    public void A_control_inserted_and_removed_between_two_calls_is_reported_when_it_is_back()
    {
        MutableDocument d = EV.Doc("<p></p>");
        MutableNode a = Box(d, "a");
        Assert.Empty(Take(d));
        Body(d).AppendChild(a);
        Body(d).RemoveChild(a);
        Assert.Empty(Take(d));
        Assert.Equal((0, 1), d.FormChangeCounts);
        Body(d).AppendChild(a);
        Assert.Equal(["a=True"], Checked(Take(d)));
    }

    [Fact]
    public void A_control_inserted_after_the_snapshot_stays_pending_for_the_next()
    {
        MutableDocument d = EV.Doc("<p></p>");
        WorkingSnapshot before = d.Commit().Snapshot;
        MutableNode a = Box(d, "a");
        Body(d).AppendChild(a);
        Assert.Equal(0, d.TakeFormStateChanges(before, []));
        Assert.Equal((1, 0), d.FormChangeCounts);
        Assert.Equal(["a=True"], Checked(Take(d)));
    }

    [Fact]
    public void A_control_cleared_while_detached_is_reported_as_unset()
    {
        MutableDocument d = EV.Doc("<p></p>");
        MutableNode a = Box(d, "a");
        Assert.Empty(Take(d));
        d.ClearFormStateOverrides();
        Assert.Empty(Take(d));
        Body(d).AppendChild(a);
        Assert.Equal(["a=null"], Checked(Take(d)));
        Assert.Empty(Take(d));
    }

    [Fact]
    public void Controls_deep_in_what_is_inserted_are_found()
    {
        MutableDocument d = EV.Doc("<p></p>");
        MutableNode outer = d.CreateElement("div"), host = d.CreateElement("div"), template = d.CreateElement("template");
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        root.AppendChild(Box(d, "shadow"));
        template.TemplateContent.AppendChild(Box(d, "template"));
        outer.AppendChild(host);
        Assert.Empty(Take(d));
        outer.AppendChild(template);
        Assert.Empty(Take(d));
        Assert.Equal((0, 2), d.FormChangeCounts);
        Body(d).AppendChild(outer);
        Assert.Equal(["shadow=True", "template=True"], Checked(Take(d)));
        Assert.Equal((0, 0), d.FormChangeCounts);
    }

    [Fact]
    public void A_detached_open_popover_keeps_its_place_until_inserted()
    {
        MutableDocument d = EV.Doc("<p></p>");
        MutableNode a = d.CreateElement("div");
        d.SetFormState(a, FormStateKind.PopoverOpen, true);
        Assert.Empty(Take(d));
        Assert.Equal((0, 1), d.FormChangeCounts);
        Body(d).AppendChild(a);
        Assert.Contains(Take(d), c => c.Kind == FormStateKind.PopoverOpen && c.Value == true);
        Assert.Empty(Take(d));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Adoption_keeps_the_state_and_reports_it_on_insertion(bool attached)
    {
        MutableDocument from = EV.Doc("<p></p>"), to = EV.Doc("<p></p>");
        MutableNode box = Box(from, "a"), text = from.CreateElement("input"), wrap = from.CreateElement("div");
        text.SetAttribute("id", "t");
        text.Value = "typed";
        wrap.AppendChild(box);
        wrap.AppendChild(text);
        if (attached)
        {
            Body(from).AppendChild(wrap);
            Take(from);
        }

        MutableNode moved = to.AdoptNode(wrap);
        Assert.Empty(Take(from));
        Assert.Equal((0, 0), from.FormChangeCounts);
        Assert.Empty(Take(to));
        Body(to).AppendChild(moved);
        List<FormStateChange> changes = Take(to);
        Assert.Contains("a=True", Checked(changes));
        Assert.Contains(changes, c => c.Kind == FormStateKind.Value && c.Element.GetAttribute("id") == "t" && c.Text == "typed");
        Assert.True(moved.FirstChild.Checked);
        Assert.True(moved.FirstChild.CheckednessIsDirty);
        Assert.Equal("typed", moved.LastChild.Value);
    }

    [Fact]
    public void A_released_control_leaves_nothing_behind()
    {
        MutableDocument d = EV.Doc("<p></p>");
        WeakReference value = SetAndRelease(d);
        Assert.Equal((0, 0), d.FormChangeCounts);
        GC.Collect();
        Assert.False(value.IsAlive);
        Assert.Same(FormStateOverrides.Empty, d.GetFormStateOverrides(d.Commit().Snapshot));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference SetAndRelease(MutableDocument d)
    {
        MutableNode input = d.CreateElement("input");
        string typed = new('x', 100);
        input.Value = typed;
        Assert.Empty(Take(d));
        d.Release(input);
        return new WeakReference(typed);
    }

    [Theory]
    [InlineData(33)]
    [InlineData(8000)]
    public void A_flush_with_no_change_allocates_nothing(int rows)
    {
        var html = new StringBuilder("<!doctype html><style>.row{margin:1px} :checked{color:red}</style><body><input type=checkbox id=c>");
        for (int i = 0; i < rows; i++)
        {
            html.Append("<div class=row><span>row</span> <a href=#>link</a></div>");
        }

        MutableDocument d = MutableDocument.Parse(html.ToString());
        d.Commit();
        d.GetElementById("c").Checked = true;
        for (int i = 0; i < 100; i++)
        {
            Box(d, "d" + i);
        }

        d.Commit();
        WorkingSnapshot from = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(from.Document, null, d.CreateStyleSourceOptions(from)));
        var changes = new List<FormStateChange>();
        int restyled = 0;
        void Flush()
        {
            d.Commit();
            changes.Clear();
            d.TakeFormStateChanges(from, changes);
            live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
            d.GetFormStateOverrides(from);
            live.ApplyState(d.GetElementStateChange(from));
            WorkingSnapshot to = d.Snapshot();
            RestyleResult restyle = live.ToSnapshot().Restyle(d.ChangesSince(from), from, to);
            // Not an assertion: those allocate.
            restyled += restyle.RestyledElements.Count;
            live = LiveDocumentStyles.Rebase(live, restyle, from, to).Styles;
            live.ToSnapshot();
            from = to;
        }

        Flush();
        Flush();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            Flush();
        }

        Assert.Equal(0, restyled);
        // Under one small object a flush.
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 1000);
        Assert.Equal((0, 100), d.FormChangeCounts);
    }
}
