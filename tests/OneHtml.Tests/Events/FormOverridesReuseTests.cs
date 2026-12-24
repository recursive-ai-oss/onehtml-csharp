using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary><see cref="MutableDocument.GetFormStateOverrides"/> hands out the same instance until the form state or the snapshot changes.</summary>
public class FormOverridesReuseTests
{
    private const string Page =
        "<form id=f><input type=radio name=r id=a checked><input type=radio name=r id=b><input type=checkbox id=c><input id=t value=v>" +
        "<select id=s><option id=o1>1</option><option id=o2>2</option></select></form><div id=box><input id=d></div><dialog id=m></dialog>";

    [Fact]
    public void The_same_instance_comes_back_without_allocating()
    {
        MutableDocument d = EV.Doc(Page);
        d.SetFormState(EV.In(d, "c"), FormStateKind.Valid, true);
        WorkingSnapshot s = d.Snapshot();
        FormStateOverrides first = d.GetFormStateOverrides(s);
        _ = d.GetFormStateOverrides(s);

        long before = GC.GetAllocatedBytesForCurrentThread();
        FormStateOverrides again = d.GetFormStateOverrides(s);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.Same(first, again);

        // Setting what is already set changes nothing.
        d.SetFormState(EV.In(d, "c"), FormStateKind.Valid, true);
        Assert.Same(first, d.GetFormStateOverrides(s));
    }

    [Fact]
    public void Each_change_ends_the_instance_and_leaves_it_as_it_was()
    {
        MutableDocument d = EV.Doc(Page);
        WorkingSnapshot s = d.Snapshot();
        d.SetFormState(EV.In(d, "c"), FormStateKind.Valid, true);
        FormStateOverrides last = d.GetFormStateOverrides(s);

        FormStateOverrides Changed(WorkingSnapshot at)
        {
            string before = Describe(last);
            FormStateOverrides next = d.GetFormStateOverrides(at);
            Assert.NotSame(last, next);
            Assert.Equal(before, Describe(last));
            return last = next;
        }

        EV.In(d, "t").Value = "one";
        Changed(s);
        EV.In(d, "t").Value = "two"; // the flag stays, the text changes
        Assert.Equal("two", Changed(s).TextOf(s.ToNode(EV.In(d, "t")).Index));
        EV.In(d, "b").Checked = true; // the group changes with it
        Assert.False(Changed(s).GetChecked(s.ToNode(EV.In(d, "a"))));
        EV.In(d, "f").ResetFormState();
        Changed(s);

        // A release leaves the element out of an older snapshot too.
        MutableNode box = EV.In(d, "box");
        MutableNode inner = EV.In(d, "d");
        d.SetFormState(inner, FormStateKind.Valid, false);
        Changed(s);
        box.Remove();
        d.Release(box);
        Assert.Equal(d.BuildFormOverrides(s.Document, s).Count, Changed(s).Count);

        d.Commit();
        Changed(d.Snapshot());
    }

    [Fact]
    public void Alternating_between_two_snapshots_keeps_both()
    {
        MutableDocument d = EV.Doc(Page);
        d.SetFormState(EV.In(d, "c"), FormStateKind.Valid, true);
        WorkingSnapshot s0 = d.Snapshot();
        EV.In(d, "box").Remove();
        d.Commit();
        WorkingSnapshot s1 = d.Snapshot();

        FormStateOverrides a = d.GetFormStateOverrides(s0);
        FormStateOverrides b = d.GetFormStateOverrides(s1);
        Assert.Same(a, d.GetFormStateOverrides(s0));
        Assert.Same(b, d.GetFormStateOverrides(s1));
    }

    [Fact]
    public void The_document_does_not_keep_an_old_snapshot_alive()
    {
        MutableDocument d = EV.Doc(Page);
        d.SetFormState(EV.In(d, "c"), FormStateKind.Valid, true);
        List<WeakReference> old = TakeAndDrop(d);
        for (int i = 0; i < 3; i++)
        {
            EV.In(d, "f").AppendChild(d.CreateElement("input"));
            d.Commit();
            _ = d.GetFormStateOverrides(d.Snapshot());
        }

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.All(old, w => Assert.False(w.IsAlive));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> TakeAndDrop(MutableDocument d)
    {
        EV.In(d, "f").AppendChild(d.CreateElement("input"));
        d.Commit();
        WorkingSnapshot s = d.Snapshot();
        return [new(s), new(s.Document), new(d.GetFormStateOverrides(s))];
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void After_any_changes_the_result_equals_one_built_anew(int seed)
    {
        var random = new Random(seed);
        MutableDocument d = EV.Doc(Page);
        var nodes = new List<MutableNode>("a b c t s o1 o2 box d m".Split(' ').Select(id => EV.In(d, id)));
        MutableNode form = EV.In(d, "f");
        var snapshots = new List<WorkingSnapshot> { d.Snapshot() };
        var handedOut = new List<(FormStateOverrides Overrides, string Content)>();

        for (int step = 0; step < 1500; step++)
        {
            MutableNode n = nodes[random.Next(nodes.Count)];
            bool? value = random.Next(3) switch { 0 => null, 1 => false, _ => true };
            var kind = (FormStateKind)random.Next((int)FormStateKind.Fullscreen + 1);
            switch (random.Next(12))
            {
                case 0:
                    d.SetFormState(n, kind, kind == FormStateKind.Value ? null : value);
                    break;
                case 1 when n.LocalName == "input":
                    if (n.GetAttribute("type") is "radio" or "checkbox")
                    {
                        n.Checked = value is true;
                    }
                    else
                    {
                        n.Value = "v" + random.Next(3);
                    }

                    break;
                case 2 when n.LocalName == "option":
                    n.Checked = value is true;
                    break;
                case 3:
                    form.ResetFormState();
                    break;
                case 4 when random.Next(10) == 0:
                    d.ClearFormStateOverrides();
                    break;
                case 5:
                    (random.Next(2) == 0 ? form : d.DocumentElement.LastChild).AppendChild(n);
                    break;
                case 6 when n.IsConnected:
                    form.MoveBefore(n, default);
                    break;
                case 7:
                    if (random.Next(3) == 0)
                    {
                        n.ToggleAttribute(random.Next(2) == 0 ? "checked" : "disabled");
                    }

                    break;
                case 8 when random.Next(8) == 0:
                    // Remove for good and put a new radio button in its place.
                    n.Remove();
                    d.Release(n);
                    MutableNode added = d.CreateElement("input");
                    added.SetAttribute("type", "radio");
                    added.SetAttribute("name", "r");
                    form.AppendChild(added);
                    nodes.RemoveAll(x => !d.Alive(x.Key));
                    nodes.Add(added);
                    break;
                case 9:
                    d.Commit();
                    snapshots.Add(d.Snapshot());
                    if (snapshots.Count > 3)
                    {
                        snapshots.RemoveAt(0);
                    }

                    break;
                default:
                    break;
            }

            WorkingSnapshot s = snapshots[random.Next(snapshots.Count)];
            FormStateOverrides kept = d.GetFormStateOverrides(s);
            FormStateOverrides anew = d.HasFormStates ? d.BuildFormOverrides(s.Document, s) : FormStateOverrides.Empty;
            Assert.Equal(Describe(anew), Describe(kept));
            Assert.Same(kept, d.GetFormStateOverrides(s));
            if (step % 50 == 0)
            {
                handedOut.Add((kept, Describe(kept)));
            }
        }

        Assert.All(handedOut, h => Assert.Equal(h.Content, Describe(h.Overrides)));
    }

    private static string Describe(FormStateOverrides o) =>
        o.Count + ":" + string.Join(",", o.Entries().OrderBy(e => e.Index).Select(e => $"{e.Index}={e.Flags:x}/{o.TextOf(e.Index)}"));
}
