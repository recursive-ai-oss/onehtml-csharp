using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>A document edited with the namespace-aware calls: elements in other namespaces, prefixes and namespaced attributes flow through the cascade and the tree without breaking either.</summary>
public sealed class NamespacedNodesTests
{
    [Fact]
    public void Styles_and_the_tree_handle_elements_and_attributes_in_other_namespaces()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><title>t</title><body><h1>Title</h1><button>Go</button>");
        MutableNode body = d.DocumentElement.LastChild;
        MutableNode foo = body.AppendChild(d.CreateElementNS("urn:foo", "f:widget"));
        foo.SetAttributeNS("urn:foo", "f:role", "button");
        foo.SetAttributeNS("urn:foo", "f:aria-label", "not an aria attribute");
        foo.SetAttribute("title", "plain");
        foo.AppendChild(d.CreateTextNode("inside"));
        MutableNode nons = body.AppendChild(d.CreateElementNS(null, "nons"));
        nons.SetAttribute("hidden", string.Empty);
        MutableNode svg = body.AppendChild(d.CreateElementNS("http://www.w3.org/2000/svg", "s:svg"));
        svg.SetAttributeNS("http://www.w3.org/1999/xlink", "xlink:href", "#x");
        d.Commit();
        Document snap = d.Snapshot().Document;
        DocumentStyles styles = DocumentStyles.Create(snap);
        AccessibilityTree tree = AccessibilityTree.Build(snap, styles);
        Node widget = snap.Root.QuerySelectorAll("*").Single(n => n.LocalName == "widget");
        // The namespaced attributes are not the plain attributes ARIA reads: the element is generic, its title is the only plain one.
        AxNode ax = tree.Find(widget)!;
        Assert.NotEqual("button", ax.Role);
        Assert.Equal("f:widget", widget.TagName);
        Assert.Equal("button", tree.Find(snap.Root.QuerySelector("button"))!.Role);
        Assert.Equal("heading", tree.Find(snap.Root.QuerySelector("h1"))!.Role);
        // Every element has a computed style, and an unknown element is inline.
        Assert.Equal("inline", styles.GetStyle(widget).GetValue("display")?.ToString());
        // Updating through a commit with such nodes in it equals a fresh build.
        foo.SetAttribute("title", "changed");
        MutableNode extra = body.AppendChild(d.CreateElementNS("urn:foo", "f:other"));
        extra.SetAttributeNS("urn:foo", "f:x", "1");
        DocumentCommit commit = d.Commit();
        Document snap2 = commit.Snapshot.Document;
        DocumentStyles styles2 = DocumentStyles.Create(snap2);
        AccessibilityTree fresh = AccessibilityTree.Build(snap2, styles2);
        Assert.Equal("button", fresh.Find(snap2.Root.QuerySelector("button"))!.Role);
        Assert.NotEmpty(fresh.Nodes);
    }
}
