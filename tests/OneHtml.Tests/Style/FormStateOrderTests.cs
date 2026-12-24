using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using RecursiveAI.OneHtml.Tests.Events;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>The order of <see cref="MutableDocument.TakeFormStateChanges"/>: a host that keeps its top layer by applying the changes ends with the right list.</summary>
public class FormStateOrderTests
{
    // A host's top layer: null or false removes, true appends what is not listed.
    private sealed class Host
    {
        public readonly List<(MutableNode Element, FormStateKind Kind)> TopLayer = [];

        public List<FormStateChange> Take(MutableDocument d, WorkingSnapshot s)
        {
            var changes = new List<FormStateChange>();
            int taken = d.TakeFormStateChanges(s, changes);
            Assert.Equal(changes.Count, taken);
            foreach (FormStateChange c in changes)
            {
                if (c.Kind is not (FormStateKind.PopoverOpen or FormStateKind.Modal or FormStateKind.Fullscreen))
                {
                    continue;
                }

                var entry = (s.ToMutable(c.Element), c.Kind);
                if (c.Value is not true)
                {
                    TopLayer.Remove(entry);
                }
                else if (!TopLayer.Contains(entry))
                {
                    TopLayer.Add(entry);
                }
            }

            return changes;
        }

        public string Ids => string.Join(' ', TopLayer.Select(e => e.Element.GetAttribute("id")));
    }

    private static void Show(MutableDocument d, string id, bool? open = true) => d.SetFormState(EV.In(d, id), FormStateKind.PopoverOpen, open);

    [Fact]
    public void States_come_in_the_order_they_were_set_not_in_document_order()
    {
        MutableDocument d = EV.Doc("<div id=a popover></div><div id=b popover></div><dialog id=c></dialog>");
        WorkingSnapshot s = d.Commit().Snapshot;
        var h = new Host();
        d.SetFormState(EV.In(d, "c"), FormStateKind.Modal, true);
        Show(d, "b");
        Show(d, "a");
        List<FormStateChange> changes = h.Take(d, s);
        Assert.Equal("c b a", h.Ids);
        // One change per state: what was newly set is not also listed among the element's other states.
        Assert.Equal(3, changes.Count(x => x.Value is true));
        Assert.Equal(changes.Count, changes.Select(x => (x.Element, x.Kind)).Distinct().Count());
    }

    [Fact]
    public void Closing_one_popover_then_showing_two_nested_ones()
    {
        MutableDocument d = EV.Doc("<div id=inner popover></div><div id=old popover></div><div id=outer popover></div>");
        WorkingSnapshot s = d.Commit().Snapshot;
        var h = new Host();
        Show(d, "old");
        h.Take(d, s);
        Show(d, "old", false);
        Show(d, "outer");
        Show(d, "inner");
        h.Take(d, s);
        Assert.Equal("outer inner", h.Ids);
    }

    [Fact]
    public void An_element_cleared_and_set_again_is_last()
    {
        MutableDocument d = EV.Doc("<div id=a popover></div><div id=b popover></div>");
        WorkingSnapshot s = d.Commit().Snapshot;
        var h = new Host();
        Show(d, "a");
        Show(d, "b");
        h.Take(d, s);
        Show(d, "a", null);
        Show(d, "a");
        List<FormStateChange> changes = h.Take(d, s);
        Assert.Equal("b a", h.Ids);
        Assert.Equal([null, true], changes.Where(x => x.Kind == FormStateKind.PopoverOpen).Select(x => x.Value));

        // Setting what is set already is not a change, and changing another state does not move it.
        Show(d, "b");
        d.SetFormState(EV.In(d, "b"), FormStateKind.Checked, true);
        h.Take(d, s);
        Assert.Equal("b a", h.Ids);

        d.ClearFormStateOverrides();
        Show(d, "b");
        Show(d, "a");
        h.Take(d, s);
        Assert.Equal("b a", h.Ids);
    }

    [Fact]
    public void An_element_missing_from_the_snapshot_keeps_its_place()
    {
        MutableDocument d = EV.Doc("<div id=a popover></div>");
        WorkingSnapshot old = d.Snapshot();
        var h = new Host();
        MutableNode late = d.CreateElement("div");
        late.SetAttribute("id", "late");
        d.Root.QuerySelector("body").AppendChild(late);
        d.SetFormState(late, FormStateKind.PopoverOpen, true);
        Show(d, "a");
        h.Take(d, old);
        Assert.Equal("a", h.Ids);
        h.Take(d, old);
        h.Take(d, d.Commit().Snapshot);
        Assert.Equal("late a", h.Ids);
        Assert.Equal(0, d.TakeFormStateChanges(d.Commit().Snapshot, []));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void A_host_list_matches_the_order_of_the_calls(int seed)
    {
        var r = new Random(seed);
        MutableDocument d = EV.Doc("<div id=e0></div><div id=e1></div><div id=e2></div><div id=e3></div>");
        List<MutableNode> elements = Enumerable.Range(0, 4).Select(i => EV.In(d, "e" + i)).ToList();
        var expected = new List<(MutableNode, FormStateKind)>();
        var h = new Host();
        WorkingSnapshot s = d.Commit().Snapshot;
        FormStateKind[] kinds = [FormStateKind.PopoverOpen, FormStateKind.Modal, FormStateKind.Fullscreen, FormStateKind.Checked];
        for (int step = 0; step < 2000; step++)
        {
            switch (r.Next(20))
            {
                case 0:
                case 1:
                case 2:
                    h.Take(d, s);
                    break;
                case 3:
                    s = d.Commit().Snapshot;
                    h.Take(d, s);
                    Assert.Equal(expected, h.TopLayer);
                    break;
                case 4 when elements.Count < 40:
                    MutableNode added = d.CreateElement("div");
                    d.Root.QuerySelector("body").AppendChild(added);
                    elements.Add(added);
                    break;
                case 5 when r.Next(10) == 0:
                    d.ClearFormStateOverrides();
                    expected.Clear();
                    break;
                default:
                    MutableNode element = elements[r.Next(Math.Max(0, elements.Count - 6), elements.Count)];
                    FormStateKind kind = kinds[r.Next(kinds.Length)];
                    bool? value = r.Next(3) switch { 0 => null, 1 => false, _ => true };
                    d.SetFormState(element, kind, value);
                    if (kind != FormStateKind.Checked)
                    {
                        if (value is not true)
                        {
                            expected.Remove((element, kind));
                        }
                        else if (!expected.Contains((element, kind)))
                        {
                            expected.Add((element, kind));
                        }
                    }

                    break;
            }
        }

        h.Take(d, d.Commit().Snapshot);
        Assert.Equal(expected, h.TopLayer);
    }
}
