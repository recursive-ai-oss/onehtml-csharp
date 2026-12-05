using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>The tree reads the checkedness and selectedness a user or script set (HTML 4.10.5.4, 4.10.7), not the content attributes.</summary>
public sealed class FormStateTreeTests
{
    [Fact]
    public void Checkedness_and_selectedness_come_from_the_form_state()
    {
        MutableDocument d = MutableDocument.Parse(
            "<input id=c type=checkbox checked><input id=r1 type=radio name=g checked><input id=r2 type=radio name=g required>" +
            "<select id=s><option id=o1 selected>A<option id=o2>B</select>");
        MutableNode Find(string id) => d.Root.QuerySelector("#" + id);
        Find("c").Checked = false;
        Find("r2").Checked = true;
        Find("o2").Checked = true;

        WorkingSnapshot snap = d.Snapshot();
        var context = new StyleContext { FormState = d.GetFormStateOverrides(snap) };
        AccessibilityTree tree = AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document, context), context);
        AxNode Ax(string id) => tree.Find(snap.ToNode(Find(id))) ?? throw new System.InvalidOperationException(id);

        Assert.Equal(AxTristate.False, Ax("c").States.Checked);
        Assert.Equal(AxTristate.False, Ax("r1").States.Checked);
        Assert.Equal(AxTristate.True, Ax("r2").States.Checked);
        Assert.NotEqual(true, Ax("o1").States.Selected);
        Assert.Equal(true, Ax("o2").States.Selected);

        // Without the form state the attributes answer, as before.
        AccessibilityTree plain = AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document));
        Assert.Equal(AxTristate.True, plain.Find(snap.ToNode(Find("c")))!.States.Checked);
    }
}
