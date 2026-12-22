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
