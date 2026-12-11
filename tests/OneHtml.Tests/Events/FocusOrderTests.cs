using System.Collections.Generic;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Events;

/// <summary>Focus event order and listener-driven focus moves, matching released Chrome (observed; see the comments in Focus.cs).</summary>
public class FocusOrderTests
{
    private static List<string> Record(MutableDocument d)
    {
        var log = new List<string>();
        foreach (string type in new[] { "blur", "focusout", "focus", "focusin" })
        {
            string t = type;
            d.Root.AddEventListener(t, e =>
            {
                MutableNode active = Focus.ActiveElement(d.Root);
                log.Add(t + ":" + EV.Name(e.Target) + ">" + (e.RelatedTarget.IsNull ? "null" : EV.Name(e.RelatedTarget)) + ":" + (active.IsNull ? "none" : active.GetAttribute("id")));
            }, ListenerOptions.ForCapture(true));
        }

        return log;
    }

    [Fact] // a form method=dialog close returns focus as blur, focus, focusout, focusin in Chrome
    public void FocusInOutAfter_orders_blur_focus_focusout_focusin()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b>");
        List<string> log = Record(d);
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        Assert.True(Focus.FocusElementInOrder(EV.In(d, "b"), FocusEventOrder.FocusInOutAfter));
        EV.Is(log, "blur:a>b:none", "focus:b>a:b", "focusout:a>b:b", "focusin:b>a:b");
        Assert.Equal("b", Focus.FocusedElement(d).GetAttribute("id"));
    }

    [Fact]
    public void FocusInOutAfter_with_nothing_focused_before_or_after_is_the_plain_sequence()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b>");
        List<string> log = Record(d);
        Assert.True(Focus.FocusElementInOrder(EV.In(d, "a"), FocusEventOrder.FocusInOutAfter));
        Focus.UpdateInOrder(d, EV.In(d, "a"), default, FocusEventOrder.FocusInOutAfter);
        EV.Is(log, "focus:a>null:a", "focusin:a>null:a", "blur:a>null:none", "focusout:a>null:none");
    }

    [Fact] // Chrome: a blur listener that moves focus does not stop focusout at the old element, which then has no related target
    public void Blur_that_moves_focus_still_fires_focusout_without_related_target()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b><input id=c>");
        List<string> log = Record(d);
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        d.Root.AddEventListener("blur", e => Focus.FocusElement(EV.In(d, "c")), ListenerOptions.ForCapture(true));
        Focus.FocusElement(EV.In(d, "b"));
        EV.Is(log, "blur:a>b:none", "focus:c>null:c", "focusin:c>null:c", "focusout:a>null:c");
        Assert.Equal("c", Focus.FocusedElement(d).GetAttribute("id"));
    }

    [Fact] // Chrome: a focus listener that moves focus away means focusin is not fired at the element that lost it again
    public void Focus_that_moves_focus_skips_focusin_at_the_first_element()
    {
        MutableDocument d = EV.Doc("<input id=a><input id=b><input id=c>");
        List<string> log = Record(d);
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        bool moved = false;
        d.Root.AddEventListener("focus", e =>
        {
            if (!moved && EV.Name(e.Target) == "b")
            {
                moved = true;
                Focus.FocusElement(EV.In(d, "c"));
            }
        }, ListenerOptions.ForCapture(true));
        Focus.FocusElement(EV.In(d, "b"));
        EV.Is(log, "blur:a>b:none", "focusout:a>b:none", "focus:b>a:b", "blur:b>c:none", "focusout:b>c:none", "focus:c>b:c", "focusin:c>b:c");
        Assert.Equal("c", Focus.FocusedElement(d).GetAttribute("id"));
    }

    [Fact] // Chrome blurs the focused element when it is taken out of the tree, before it leaves
    public void Removing_the_focused_element_blurs_it_first()
    {
        MutableDocument d = EV.Doc("<div id=w><input id=a></div><input id=b>");
        List<string> log = Record(d);
        MutableNode a = EV.In(d, "a");
        Assert.True(Focus.FocusElement(a));
        log.Clear();
        bool connectedDuringBlur = false;
        d.Root.AddEventListener("blur", e => connectedDuringBlur = a.IsConnected, ListenerOptions.ForCapture(true));
        a.Remove();
        EV.Is(log, "blur:a>null:none", "focusout:a>null:none");
        Assert.True(connectedDuringBlur);
        Assert.True(Focus.FocusedElement(d).IsNull);
        Assert.False(a.IsConnected);
    }

    [Fact]
    public void Removing_an_ancestor_of_the_focused_element_blurs_it()
    {
        MutableDocument d = EV.Doc("<div id=w><input id=a></div><input id=b>");
        List<string> log = Record(d);
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        EV.In(d, "w").Remove();
        EV.Is(log, "blur:a>null:none", "focusout:a>null:none");
    }

    [Fact]
    public void Removing_something_else_leaves_focus_alone()
    {
        MutableDocument d = EV.Doc("<div id=w></div><input id=a>");
        List<string> log = Record(d);
        Assert.True(Focus.FocusElement(EV.In(d, "a")));
        log.Clear();
        EV.In(d, "w").Remove();
        EV.Is(log);
        Assert.Equal("a", Focus.FocusedElement(d).GetAttribute("id"));
    }
}
