using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>A form-associated custom element is labelable (HTML 4.10.2), so a wrapping or <c>for</c> label names it; a plain custom element is not.</summary>
public sealed class FormAssociatedLabelTests
{
    private const string Page = "<!doctype html><body>" +
        "<label id=l1><x-face id=a></x-face> Wrapped</label>" +
        "<label id=l2 for=b>Referenced</label><x-face id=b></x-face>" +
        "<label id=l3><x-plain id=c></x-plain> Plain</label>" +
        "</body>";

    private sealed class Def(string name, bool face) : CustomElementDefinition(name)
    {
        public override bool FormAssociated => face;

        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    private static Node Find(Document d, string id)
    {
        foreach (Node n in d.DocumentElement.DescendantElements)
        {
            if (n.GetAttribute("id") == id)
            {
                return n;
            }
        }

        return default;
    }

    private static void Check(Document d)
    {
        AccessibilityTree tree = AccessibilityTree.Build(d, DocumentStyles.Create(d));
        Node a = Find(d, "a");
        Node b = Find(d, "b");
        Node c = Find(d, "c");
        Assert.True(d.IsFormAssociatedCustomElement(a));
        Assert.False(d.IsFormAssociatedCustomElement(c));
        Assert.False(d.IsFormAssociatedCustomElement(Find(d, "l1")));

        Assert.Equal(Find(d, "l1"), Assert.Single(a.Labels));
        Assert.Equal(Find(d, "l2"), Assert.Single(b.Labels));
        Assert.Equal(a, Find(d, "l1").Control);
        Assert.Equal(b, Find(d, "l2").Control);
        Assert.Empty(c.Labels);
        Assert.True(Find(d, "l3").Control.IsNull);

        Assert.Equal("Wrapped", tree.Find(a)!.Name.Value);
        Assert.Equal("Referenced", tree.Find(b)!.Name.Value);
        Assert.Equal("", tree.Find(c)?.Name.Value ?? "");
    }

    [Fact]
    public void Static_document_uses_the_declared_names()
    {
        Check(Document.Parse(Page, new ParseOptions { FormAssociatedCustomElement = n => n == "x-face" }));
    }

    [Fact]
    public void Static_document_declares_none_by_default()
    {
        Document d = Document.Parse(Page);
        Assert.False(d.IsFormAssociatedCustomElement(Find(d, "a")));
        Assert.Empty(Find(d, "a").Labels);
    }

    [Fact]
    public void Mutable_document_uses_the_definition()
    {
        MutableDocument m = MutableDocument.Parse(Page);
        m.CustomElements.Define(new Def("x-face", true));
        m.CustomElements.Define(new Def("x-plain", false));
        m.Commit();
        Check(m.Snapshot().Document);
    }
}
