using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A document that lives on while its values keep changing keeps nothing of the values it no longer has, and what is in use is still shared.
/// Asked with weak references, so the answer does not depend on memory sizes.
/// </summary>
public class StyleReleaseTests
{
    private const string Markup = "<!doctype html><style>p{height:attr(data-h px, 1px);color:red} span{width:var(--w)} "
        + "@layer a{img{width:revert-layer}}</style><div><p><span>x</span></p></div><img><b></b><b></b>";

    private const int Steps = 40;

    // How much the caches of recent work hold here (4096 by default): styles this recent may still be there.
    private const int Recent = 4;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StylesOfValuesNoLongerHadAreCollected(bool live)
    {
        var dropped = new List<(string What, WeakReference Reference)>();
        Exception? failed = null;
        object? kept = null;

        // On a thread of its own, which ends: what a thread keeps for its next call (scratch buffers) is not what is asked about here.
        var thread = new Thread(() =>
        {
            try
            {
                kept = Run(live, dropped);
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        thread.Start();
        thread.Join();
        Assert.Null(failed);
        for (int k = 0; k < 4; k++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        string still = string.Join("; ", dropped.Where(d => d.Reference.IsAlive).Select(d => d.What).Distinct());
        Assert.True(still.Length == 0, "Still reachable: " + still);
        GC.KeepAlive(kept);
    }

    // Returns the document and its styles, which stay alive while the values it had are asked about. The first edit is left out of the
    // question: the styles may keep the document it made, the one they were gathered from.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object Run(bool live, List<(string What, WeakReference Reference)> dropped)
    {
        var d = MutableDocument.Parse(Markup);
        WorkingSnapshot snapshot = d.Snapshot();
        StyleContext context = StyleContext.Default.WithRegisteredProperties([("--r", "<length>", false, "0px")]);
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, context, new StyleSourceOptions { ValueCacheCapacity = Recent });
        styles.ComputeAll();
        LiveDocumentStyles? alive = live ? LiveDocumentStyles.Create(styles) : null;
        MutableNode body = d.DocumentElement.LastChild;
        MutableNode div = body.FirstChild;
        MutableNode p = div.FirstChild;
        MutableNode img = div.NextSibling;
        for (int i = 1; i <= Steps; i++)
        {
            // div: a new style attribute with a custom property its descendants read; p: a new attr() value; img: a new hint rolled back to.
            div.SetAttribute("style", $"margin-left:{i}px;--w:{i}px;--r:{i}px");
            p.SetAttribute("data-h", $"{i}");
            img.SetAttribute("width", $"{i}");
            DocumentCommit commit = d.Commit();
            RestyleResult result = styles.Restyle(commit);
            styles = result.Styles;
            if (alive is not null)
            {
                alive = LiveDocumentStyles.Rebase(alive, result, snapshot, commit.Snapshot).Styles;
            }

            snapshot = commit.Snapshot;
            foreach (Node e in styles.Document.Root.QuerySelectorAll("div, p, span, img"))
            {
                ComputedStyle style = alive?.GetStyle(e) ?? styles.GetStyle(e);
                string property = e.LocalName switch { "div" => "margin-left", "p" => "height", _ => "width" };
                Assert.Equal(i + "px", style.GetValue(property)!.Text);
                if (i > 1 && i <= Steps - (4 * Recent))
                {
                    dropped.Add(("style of " + e.LocalName, new WeakReference(style)));
                    dropped.Add((property + " of " + e.LocalName + " " + i, new WeakReference(style.GetValue(property))));
                }
            }

            // What is in use is shared: two elements alike, and one given the attribute another has.
            Node[] alike = [.. styles.Document.Root.QuerySelectorAll("b")];
            Assert.Same(styles.GetStyle(alike[0]), styles.GetStyle(alike[1]));
        }

        MutableNode first = img.NextSibling;
        foreach (MutableNode b in new[] { first, first.NextSibling })
        {
            b.SetAttribute("style", "margin-left:7px");
            styles = styles.Restyle(d.Commit()).Styles;
            GC.Collect();
        }

        Node[] both = [.. styles.Document.Root.QuerySelectorAll("b")];
        Assert.Same(styles.GetStyle(both[0]), styles.GetStyle(both[1]));
        return (d, styles, alive);
    }
}
