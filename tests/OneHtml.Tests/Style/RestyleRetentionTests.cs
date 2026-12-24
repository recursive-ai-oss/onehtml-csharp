using System;
using System.Runtime.CompilerServices;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>Styles kept across a restyle must not keep the rules, and the document, they were first computed with alive.</summary>
public class RestyleRetentionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Kept_styles_do_not_keep_earlier_rules_alive(bool shadow)
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>p{color:red}</style><div id=h></div><div id=d><p>kept</p></div>");
        if (shadow)
        {
            doc.GetElementById("h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<style>b{color:blue}</style><b>x</b>");
            _ = doc.Commit();
        }

        (DocumentStyles styles, WeakReference first) = ChangeSheets(doc);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        Assert.False(first.IsAlive);
        foreach (Node e in styles.Document.Root.DescendantElements)
        {
            _ = styles.GetStyle(e).Color;
        }
    }

    [Fact]
    public void A_tree_change_keeps_the_gathered_rules_until_a_shadow_root_with_a_sheet_comes_or_goes()
    {
        MutableDocument doc = MutableDocument.Parse("<!DOCTYPE html><style>p{color:red}</style><div id=h></div><div id=d></div>");
        doc.GetElementById("h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<style>:host{color:blue} b{color:green}</style><b>x</b>");
        _ = doc.Commit();
        WorkingSnapshot snap = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snap.Document);
        styles.ComputeAll();
        RuleDatabase rules = styles.Engine.Db;

        // Before the host, so that the shadow root moves to another index.
        MutableNode body = doc.GetElementById("h").Parent;
        body.InsertBefore(doc.CreateElement("p"), body.FirstChild);
        styles = Restyled(doc, styles);
        Assert.Same(rules, styles.Engine.Db);
        body.InsertBefore(doc.CreateElement("p"), body.FirstChild);
        styles = Restyled(doc, styles);
        Assert.Same(rules, styles.Engine.Db);

        doc.GetElementById("d").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<i>y</i>");
        styles = Restyled(doc, styles);
        Assert.Same(rules, styles.Engine.Db);

        doc.GetElementById("d").ShadowRoot.SetInnerHtml("<style>i{color:green}</style><i>y</i>");
        styles = Restyled(doc, styles);
        Assert.NotSame(rules, styles.Engine.Db);
    }

    private static DocumentStyles Restyled(MutableDocument doc, DocumentStyles styles)
    {
        DocumentCommit commit = doc.Commit();
        _ = commit.Snapshot;
        RestyleResult result = styles.Restyle(commit);
        Assert.False(result.FullRecompute);
        DocumentStyles fresh = DocumentStyles.Create(commit.Snapshot.Document);
        foreach (Node e in commit.Snapshot.Document.Root.DescendantElements)
        {
            Assert.Null(result.Styles.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
        }

        return result.Styles;
    }

    // Not inlined, so that nothing in the caller's frame holds what was created here.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (DocumentStyles Styles, WeakReference FirstRules) ChangeSheets(MutableDocument doc)
    {
        WorkingSnapshot snap = doc.Snapshot();
        DocumentStyles styles = DocumentStyles.Create(snap.Document);
        styles.ComputeAll();
        var first = new WeakReference(styles.Engine.Db);
        for (int i = 0; i < 3; i++)
        {
            MutableNode style = doc.CreateElement("style");
            style.SetInnerHtml("em{width:" + (i + 1) + "px}");
            doc.DocumentElement.FirstChild.AppendChild(style);
            DocumentCommit commit = doc.Commit();
            _ = commit.Snapshot;
            RestyleResult result = styles.Restyle(commit);
            Assert.False(result.FullRecompute);
            styles = result.Styles;
        }

        return (styles, first);
    }
}
