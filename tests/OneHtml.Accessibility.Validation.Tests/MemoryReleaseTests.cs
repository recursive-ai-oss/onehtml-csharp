using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneHtml.Accessibility;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Validation.Tests;

/// <summary>
/// A process that opens and closes pages keeps nothing of the closed ones: no cache shared by the process (the user-agent rules, sheets
/// the caller gives to many documents) may hold on to a document's objects. Asked with weak references, so the answer does not depend on
/// memory sizes.
/// </summary>
public class MemoryReleaseTests
{
    private const string Css = "p{display:revert;color:revert-layer;margin:revert} @layer x{p{margin-left:revert-layer}} span{all:revert} "
        + "div{--c:revert;color:var(--c,red);width:revert-rule} b::before{content:attr(data-k);display:revert} :hover{display:revert} "
        + "div p{color:red} @keyframes k{from{color:revert}} p{animation:k 1s} @property --l{syntax:'<length>';inherits:true;initial-value:1px}";

    private const string Markup = "<!doctype html><style>" + Css + "</style><div class=a style='display:revert'><p style='all:revert'>x</p><span>s</span><b data-k=v>b</b>"
        + "<input><select size=3><option>o</option></select><a href='#'>l</a></div>"
        + "<section><template shadowrootmode=open><style>:host{display:revert} ::slotted(i){color:revert} p{all:revert}</style><p>in</p><slot></slot></template><i>i</i></section>";

    // Sheets a host keeps for as long as it lives and gives to every document.
    private static readonly ConstructedStyleSheet Adopted = ConstructedStyleSheet.Create("p{display:revert;font-weight:revert-layer} a{all:revert}");
    private static readonly Stylesheet User = Stylesheet.Parse("p{margin-top:revert} div{display:revert}");

    [Fact]
    public void ADroppedDocumentIsCollected()
    {
        var dropped = new List<(string What, WeakReference Reference)>();
        Exception? failed = null;

        // On a thread of its own, which ends: what a thread keeps for its next call (scratch buffers) is not what is asked about here.
        var thread = new Thread(() =>
        {
            try
            {
                for (int i = 0; i < 5; i++)
                {
                    Use(dropped);
                }
            }
            catch (Exception e)
            {
                failed = e;
            }
        });
        thread.Start();
        thread.Join();
        Assert.Null(failed);
        Assert.Contains(dropped, d => d.What.StartsWith("rolled back", StringComparison.Ordinal));
        AssertCollected(dropped);
    }

    [Fact]
    public void AThreadsEventPathBuffersKeepNoNodes()
    {
        var dropped = new List<(string What, WeakReference Reference)>();
        Dispatch(dropped);
        AssertCollected(dropped);
    }

    private static void AssertCollected(List<(string What, WeakReference Reference)> dropped)
    {
        Assert.NotEmpty(dropped);
        for (int k = 0; k < 4; k++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        string kept = string.Join("; ", dropped.Where(d => d.Reference.IsAlive).Select(d => d.What).Distinct());
        Assert.True(kept.Length == 0, "Still reachable: " + kept);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Dispatch(List<(string What, WeakReference Reference)> dropped)
    {
        var d = MutableDocument.Parse("<!doctype html><div><p>x</p></div>");
        MutableNode p = d.DocumentElement.LastChild.FirstChild.FirstChild;
        p.DispatchEvent(new DomEvent("click", bubbles: true));
        Document doc = d.Commit().Snapshot.Document;
        Span<EventPathItem> path = new EventPathItem[16];
        ShadowDom.ComposedPath(doc.Root.QuerySelector("p"), true, path);
        dropped.Add(("mutable document", new WeakReference(d)));
        dropped.Add(("document", new WeakReference(doc)));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Use(List<(string What, WeakReference Reference)> dropped)
    {
        var d = MutableDocument.Parse(Markup);

        var options = new StyleSourceOptions { UserSheets = [User], DocumentAdoptedStyleSheets = [Adopted] };
        WorkingSnapshot snapshot = d.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(snapshot.Document, null, d.CreateStyleSourceOptions(snapshot, options));
        AccessibilityTree tree = AccessibilityTree.Build(snapshot.Document, styles);
        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        Note(styles, tree);
        _ = new Checker().Check(tree);

        MutableNode body = d.DocumentElement.LastChild;
        Action[] changes =
        [
            () => body.FirstChild.SetAttribute("class", "b"),
            () => body.FirstChild.SetAttribute("style", "color:revert"),
            () => d.DocumentElement.FirstChild.FirstChild.SetTextContent(Css + " p{font-style:revert}"),
            () => body.AppendChild(body.FirstChild.FirstChild),
        ];
        foreach (Action change in changes)
        {
            Node hovered = styles.Document.Root.QuerySelector("span");
            styles = styles.WithContext(styles.Context.WithHover(hovered));
            live.ApplyState(ElementStateChange.Hover(live.Document.Root.QuerySelector("p")));
            Note(styles, tree);
            change();
            DocumentCommit commit = d.Commit();
            RestyleResult result = styles.Restyle(commit);
            live = LiveDocumentStyles.Rebase(live, result, snapshot, commit.Snapshot).Styles;
            tree = tree.Update(commit, result);
            snapshot = commit.Snapshot;
            styles = result.Styles;
            Note(styles, tree);
            foreach (Node e in styles.Document.Root.DescendantElements)
            {
                _ = live.GetStyle(e);
                _ = styles.GetPseudoStyle(e, PseudoElementKind.Before);
            }
        }

        dropped.Add(("mutable document", new WeakReference(d)));
        dropped.Add(("live styles", new WeakReference(live)));

        void Note(DocumentStyles s, AccessibilityTree t)
        {
            dropped.Add(("document", new WeakReference(s.Document)));
            dropped.Add(("styles", new WeakReference(s)));
            dropped.Add(("tree", new WeakReference(t)));
            IEnumerable<Node> all = s.Document.Root.DescendantElements.ToList();
            Node root = s.Document.Root.QuerySelector("section").ShadowRoot;
            if (!root.IsNull)
            {
                all = all.Concat(root.QuerySelectorAll("*"));
            }

            foreach (Node e in all)
            {
                ComputedStyle style = s.GetStyle(e);
                dropped.Add(("computed style", new WeakReference(style)));

                // p and div have user-agent declarations for these, so what the sheets revert to is a value of the process-wide rules.
                if (e.LocalName is "p" or "div")
                {
                    foreach (string property in e.LocalName == "p" ? ["display", "margin-top"] : new[] { "display" })
                    {
                        if (style.GetValue(property) is { } held && style.GetSpecified(property) is { Keyword: CssWideKeyword.Revert or CssWideKeyword.RevertLayer or CssWideKeyword.RevertRule })
                        {
                            dropped.Add(("rolled back " + property + " on " + e.LocalName, new WeakReference(held)));
                        }
                    }
                }
            }
        }
    }
}
