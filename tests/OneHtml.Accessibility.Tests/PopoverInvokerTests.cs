using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>A button that invokes a popover states whether it is showing, and points at it while it is (as Chromium's tree does).</summary>
public sealed class PopoverInvokerTests
{
    private const string Page =
        "<button id=pt popovertarget=p>pt</button><button id=cs command=show-popover commandfor=p>s</button><button id=ct command=TOGGLE-popover commandfor=p>t</button>" +
        "<button id=cu command=--custom commandfor=p>u</button><button id=cm command=show-modal commandfor=dlg>m</button><button id=cx command=toggle-popover commandfor=none>x</button>" +
        "<button id=cn command=toggle-popover commandfor=plain>n</button><button id=cd command=toggle-popover commandfor=p disabled>d</button>" +
        "<button id=ca command=toggle-popover commandfor=p aria-expanded=true>a</button>" +
        "<div id=p popover>pop</div><div id=plain>plain</div><dialog id=dlg>d</dialog>";

    private static (AccessibilityTree Tree, WorkingSnapshot Snap, MutableDocument Doc) Build(bool open)
    {
        MutableDocument d = MutableDocument.Parse(Page);
        if (open)
        {
            d.SetFormState(d.Root.QuerySelector("#p"), FormStateKind.PopoverOpen, true);
        }

        WorkingSnapshot snap = d.Snapshot();
        var context = new StyleContext { FormState = d.GetFormStateOverrides(snap) };
        return (AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document, context), context), snap, d);
    }

    private static AxNode Ax((AccessibilityTree Tree, WorkingSnapshot Snap, MutableDocument Doc) t, string id) => t.Tree.Find(t.Snap.ToNode(t.Doc.Root.QuerySelector("#" + id)))!;

    [Theory]
    [InlineData("pt")]
    [InlineData("cs")]
    [InlineData("ct")]
    [InlineData("cn")]
    [InlineData("ca")]
    public void Invokers_state_expanded_from_the_popover(string id)
    {
        var closed = Build(false);
        Assert.Equal(false, Ax(closed, id).States.Expanded);
        var open = Build(true);
        Assert.Equal(id == "cn" ? false : true, Ax(open, id).States.Expanded);
    }

    [Theory]
    [InlineData("cu")]
    [InlineData("cm")]
    [InlineData("cx")]
    [InlineData("cd")]
    public void Other_buttons_state_nothing(string id)
    {
        Assert.Null(Ax(Build(true), id).States.Expanded);
    }

    [Fact]
    public void An_open_popover_is_the_details_of_its_invoker()
    {
        var open = Build(true);
        AxRelation r = Assert.Single(Ax(open, "cs").Relations, x => x.Kind == AxRelationKind.Details);
        Assert.Equal("p", r.Elements[0].GetAttribute("id"));
        Assert.DoesNotContain(Ax(Build(false), "cs").Relations, x => x.Kind == AxRelationKind.Details);
        Assert.DoesNotContain(Ax(open, "cn").Relations, x => x.Kind == AxRelationKind.Details);
    }
}
