using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>The role and ARIA defaults a custom element's class sets through <c>ElementInternals</c> reach the accessibility tree; attributes of the page win.</summary>
public sealed class ElementInternalsAriaTests
{
    private sealed class Def(string name) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    private static MutableNode Find(MutableDocument d, string id)
    {
        var stack = new Stack<MutableNode>();
        stack.Push(d.Root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        return default;
    }

    private static AxNode Ax(AccessibilityTree tree, MutableDocument d, string id, WorkingSnapshot snap) => tree.Find(snap.ToNode(Find(d, id)))!;

    [Fact]
    public void Internals_role_and_aria_defaults_are_the_default_semantics()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><x-btn id=a>text</x-btn><x-btn id=b aria-label=Page aria-pressed=false>text</x-btn><x-btn id=c role=link>text</x-btn></body>");
        d.CustomElements.Define(new Def("x-btn"));
        foreach (string id in new[] { "a", "b", "c" })
        {
            ElementInternals i = d.CustomElements.AttachInternals(Find(d, id));
            i.SetAriaDefault("role", "button");
            i.SetAriaDefault("aria-label", "Go");
            i.SetAriaDefault("aria-pressed", "true");
        }

        d.Commit();
        WorkingSnapshot snap = d.Snapshot();
        AccessibilityTree tree = AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document));
        AxNode a = Ax(tree, d, "a", snap);
        Assert.Equal("button", a.Role);
        Assert.Equal("Go", a.Name.Value);
        Assert.Equal(AxTristate.True, a.States.Pressed);
        // Attributes win: aria-label and aria-pressed of the page, and a role attribute.
        AxNode b = Ax(tree, d, "b", snap);
        Assert.Equal("button", b.Role);
        Assert.Equal("Page", b.Name.Value);
        Assert.Equal(AxTristate.False, b.States.Pressed);
        Assert.Equal("link", Ax(tree, d, "c", snap).Role);
    }

    [Fact]
    public void Without_defaults_a_custom_element_is_generic()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><x-btn id=a>text</x-btn></body>");
        d.CustomElements.Define(new Def("x-btn"));
        d.Commit();
        WorkingSnapshot snap = d.Snapshot();
        AccessibilityTree tree = AccessibilityTree.Build(snap.Document, DocumentStyles.Create(snap.Document));
        Assert.NotEqual("button", Ax(tree, d, "a", snap).Role);
    }

    [Fact]
    public void An_update_after_a_default_changes_equals_a_build()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><x-btn id=a>text</x-btn><p>after</p></body>");
        d.CustomElements.Define(new Def("x-btn"));
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "a"));
        d.Commit();
        WorkingSnapshot s0 = d.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(s0.Document);
        AccessibilityTree tree = AccessibilityTree.Build(s0.Document, styles);
        i.SetAriaDefault("role", "checkbox");
        i.SetAriaDefault("aria-checked", "true");
        DocumentCommit c = d.Commit();
        RestyleResult rr = styles.Restyle(c);
        AccessibilityTree updated = tree.Update(c, rr);
        AccessibilityTree built = AccessibilityTree.Build(c.Snapshot.Document, rr.Styles);
        Assert.Equal(TreeDump.Of(built), TreeDump.Of(updated));
        Assert.Equal("checkbox", Ax(updated, d, "a", c.Snapshot).Role);
        Assert.Contains("checkbox", TreeDump.Of(updated));
    }
}
