using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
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

    private static AccessibilityTree Tree(WorkingSnapshot snap, FormStateOverrides form)
    {
        var context = new StyleContext { FormState = form };
        return AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document, context), context);
    }

    [Fact] // a required select is missing its value until an option other than the empty placeholder is selected
    public void Required_select_validity_follows_selectedness()
    {
        MutableDocument d = MutableDocument.Parse("<select id=s required aria-label=S><option value=''>Choose<option id=o value=a>A</select>");
        MutableNode Find(string id) => d.Root.QuerySelector("#" + id);
        WorkingSnapshot plain = d.Snapshot();
        Assert.Contains("\"name\":\"invalid\"", Tree(plain, FormStateOverrides.Empty).ToChromeJson());

        Find("o").Checked = true;
        WorkingSnapshot snap = d.Snapshot();
        AccessibilityTree tree = Tree(snap, d.GetFormStateOverrides(snap));
        AxNode s = tree.Find(snap.ToNode(Find("s")))!;
        Assert.DoesNotContain("\"name\":\"invalid\"", tree.ToChromeJson());
        Assert.Equal("A", s.States.Value);
    }

    [Fact] // a control a script disabled is disabled and not focusable, and a disabled option is not the first enabled one
    public void Disabled_state_comes_from_the_form_state()
    {
        MutableDocument d = MutableDocument.Parse("<fieldset id=f><input id=i aria-label=I required></fieldset><select id=s aria-label=S><option id=o1>One<option id=o2>Two</select>");
        MutableNode Find(string id) => d.Root.QuerySelector("#" + id);
        d.SetDisabledOverride(Find("f"), true);
        d.SetDisabledOverride(Find("o1"), true);
        WorkingSnapshot snap = d.Snapshot();
        AccessibilityTree tree = Tree(snap, d.GetFormStateOverrides(snap));
        AxNode i = tree.Find(snap.ToNode(Find("i")))!;
        Assert.True(i.States.Disabled);
        Assert.False(i.Focus.IsFocusable);
        Assert.DoesNotContain("\"name\":\"invalid\"", tree.ToChromeJson()); // a disabled control is barred from constraint validation
        Assert.Equal("Two", tree.Find(snap.ToNode(Find("s")))!.States.Value);

        d.SetDisabledOverride(Find("f"), false);
        snap = d.Snapshot();
        tree = Tree(snap, d.GetFormStateOverrides(snap));
        Assert.False(tree.Find(snap.ToNode(Find("i")))!.States.Disabled);
    }

    [Fact] // the value a script set is the tree's value, and a number's value now
    public void Value_comes_from_the_form_state()
    {
        MutableDocument d = MutableDocument.Parse("<input id=t aria-label=T value=old><textarea id=a aria-label=A>old</textarea><input id=n type=number aria-label=N value=1>" +
            "<input id=p type=password aria-label=P><div id=g role=group aria-labelledby=l><span id=l>Total <input id=e aria-label=E value=seed></span></div>");
        MutableNode Find(string id) => d.Root.QuerySelector("#" + id);
        Find("t").Value = "typed";
        Find("a").Value = "line1\nline2";
        Find("n").Value = "42";
        Find("p").Value = "abc";
        Find("e").Value = "changed";
        WorkingSnapshot snap = d.Snapshot();
        AccessibilityTree tree = Tree(snap, d.GetFormStateOverrides(snap));
        AxNode Ax(string id) => tree.Find(snap.ToNode(Find(id)))!;
        Assert.Equal("typed", Ax("t").States.Value);
        Assert.Equal("line1\nline2", Ax("a").States.Value);
        Assert.Equal(42, Ax("n").States.ValueNow);
        Assert.Equal("\u2022\u2022\u2022", Ax("p").States.Value);
        Assert.Contains("changed", Ax("g").Name.Value);
        Assert.Equal("old", AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document)).Find(snap.ToNode(Find("t")))!.States.Value);
    }

    private static List<(string Name, string Html)> FormPages()
    {
        var pages = new List<(string, string)>(RandomFormState.Pages);
        foreach ((string name, string html) in IncrementalUpdateTests.Corpus())
        {
            if (html.Contains("<input", StringComparison.OrdinalIgnoreCase) || html.Contains("<select", StringComparison.OrdinalIgnoreCase) || html.Contains("<textarea", StringComparison.OrdinalIgnoreCase))
            {
                pages.Add((name, html));
            }
        }

        return pages;
    }

    [Fact] // a tree moved to other form state equals a tree built under it, in every field
    public void Trees_with_changed_form_state_equal_fresh_builds()
    {
        int seeds = int.TryParse(Environment.GetEnvironmentVariable("ONEHTML_FORMSTATE_SEEDS"), out int sd) ? sd : 3;
        var failures = new List<string>();
        int steps = 0, incremental = 0;
        foreach ((string name, string html) in FormPages())
        {
            for (int seed = 1; seed <= seeds; seed++)
            {
                var rng = new Random(seed * 104729 + name.Length);
                Document doc = Document.Parse(html);
                AccessibilityTree tree = AccessibilityTree.Build(doc, DocumentStyles.Create(doc));
                FormStateOverrides form = FormStateOverrides.Empty;
                for (int step = 0; step < 12; step++)
                {
                    form = rng.Next(7) == 0 ? FormStateOverrides.Empty : RandomFormState.Next(doc, form, rng);
                    AccessibilityTree next = tree.WithFormState(form);
                    var context = new StyleContext { FormState = form };
                    AccessibilityTree fresh = AccessibilityTree.Build(doc, DocumentStyles.Create(doc, context), context);
                    steps++;
                    if (next.UpdateInfo?.Incremental == true)
                    {
                        incremental++;
                    }

                    string a = TreeDump.Of(next) + next.ToChromeJson(), b = TreeDump.Of(fresh) + fresh.ToChromeJson();
                    if (a != b && failures.Count < 6)
                    {
                        failures.Add($"{name} seed={seed} step={step}: {TreeDump.FirstDifference(a, b)}");
                    }

                    tree = next;
                }
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
        Assert.True(incremental * 2 > steps, $"only {incremental} of {steps} updates were incremental");
    }

    [Fact] // the live path: styles restyled by ApplyFormState give the tree the same form state
    public void A_live_form_state_change_reaches_the_tree()
    {
        MutableDocument d = MutableDocument.Parse("<style>input:checked{outline:1px solid} input:disabled{display:none}</style><input id=a type=checkbox aria-label=A><input id=b type=checkbox aria-label=B checked><input id=t aria-label=T>");
        MutableNode Find(string id) => d.Root.QuerySelector("#" + id);
        WorkingSnapshot s0 = d.Snapshot();
        LiveDocumentStyles live = LiveDocumentStyles.Create(DocumentStyles.Create(s0.Document));
        AccessibilityTree tree = AccessibilityTree.Build(s0.Document, live.ToSnapshot());
        Find("a").Checked = true;
        Find("b").SetAttribute("disabled", "");
        Find("t").Value = "hello";
        d.SetDisabledOverride(Find("t"), false);
        var changes = new List<FormStateChange>();
        d.TakeFormStateChanges(s0, changes);
        live.ApplyFormState(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(changes));
        AccessibilityTree next = tree.WithFormState(d.GetFormStateOverrides(s0));
        AccessibilityTree fresh = AccessibilityTree.Build(s0.Document, DocumentStyles.Create(s0.Document, live.GetContext()), live.GetContext());
        Assert.Equal(TreeDump.Of(fresh) + fresh.ToChromeJson(), TreeDump.Of(next) + next.ToChromeJson());
        Assert.Equal(AxTristate.True, next.Find(s0.ToNode(Find("a")))!.States.Checked);
        Assert.Equal("hello", next.Find(s0.ToNode(Find("t")))!.States.Value);
    }
}
