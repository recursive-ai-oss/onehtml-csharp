using System;
using System.Linq;
using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// Reading styles takes no stack for the depth of the page: a stack overflow ends the process, and callers may raise the depth limits far beyond their
/// defaults. Everything here runs on a thread with a small stack.
/// </summary>
public class DeepStyleStackTests
{
    // Any method that called itself once per level would need several times this stack: a frame is at least 32 bytes.
    private const int Levels = 6_000;
    private const int Stack = 160 * 1024;

    private const string Css =
        "<style>html{font-size:10px} div{font-size:1.000001em;line-height:1.1lh;font-weight:bolder;color:currentcolor;width:2rem;height:1rlh;margin-inline-start:1lh;"
        + "border-color:currentcolor;text-decoration:underline;writing-mode:inherit;direction:inherit;--a:var(--b,1em);padding:inherit;letter-spacing:.1em}"
        + "#top{--b:2px;--c:red;container-type:inline-size;container-name:n}"
        + "b{font-size:2lh;width:5cqw;height:1rem;color:var(--c,blue);background:var(--c);content:var(--a)}"
        + "@container n style(--b){b{outline-color:currentcolor;outline-style:solid}}"
        + "div::selection{color:currentcolor;--s:1} div::highlight(h){background-color:currentcolor} b::before{content:'x';font-size:1lh} b::after{content:'y'}"
        + "b:hover{color:green}</style>";

    private static void OnSmallStack(Action action)
    {
        Exception? failed = null;
        var thread = new Thread(
            () =>
            {
                try
                {
                    action();
                }
                catch (Exception e)
                {
                    failed = e;
                }
            },
            Stack);
        thread.Start();
        thread.Join();
        if (failed is not null)
        {
            ExceptionDispatchInfo.Capture(failed).Throw();
        }
    }

    private static void ReadEverything(ComputedStyle s)
    {
        foreach (System.Reflection.PropertyInfo p in typeof(ComputedStyle).GetProperties(BindingFlags.Instance | BindingFlags.Public))
        {
            if (p.CanRead && p.GetIndexParameters().Length == 0)
            {
                _ = p.GetValue(s);
            }
        }

        foreach (System.Reflection.PropertyInfo p in typeof(ComputedStyle).GetProperties(BindingFlags.Instance | BindingFlags.NonPublic))
        {
            if (p.CanRead && p.GetIndexParameters().Length == 0)
            {
                _ = p.GetValue(s);
            }
        }

        for (int id = 0; id < PropertyIds.Count; id++)
        {
            string name = PropertyIds.Info[id].Name;
            _ = s.GetValue(id);
            _ = s.GetPropertyValue(name);
            _ = s.GetComputedValue(name);
            _ = s.GetSpecified(id);
            _ = s.GetSource(name);
            _ = s.IsDeclared(name);
            _ = s.IsExplicitInherit(name);
        }

        _ = s.GetComputedValue("--a");
        _ = s.TryGetCustomProperty("--c", out _);
        _ = s.ValueEquals(s);
        _ = s.FirstDifference(s);
    }

    private static void ReadEveryBox(Func<PseudoElementKind, ComputedStyle?> pseudo, Func<string, ComputedStyle> highlight)
    {
        foreach (string name in new[] { "h", "::selection", "::spelling-error" })
        {
            ReadEverything(highlight(name));
        }

        foreach (PseudoElementKind kind in Enum.GetValues<PseudoElementKind>())
        {
            if (pseudo(kind) is { } style)
            {
                ReadEverything(style);
            }
        }
    }

    private static void ReadAll(Document d, Node deepest)
    {
        // The deepest element first, so that whatever is worked out from the parent's has the whole page above it still to do.
        DocumentStyles styles = DocumentStyles.Create(d);
        ReadEverything(styles.GetStyle(deepest));
        ReadEveryBox(k => styles.GetPseudoStyle(deepest, k), n => styles.GetHighlightStyle(deepest, n));
        ReadEverything(styles.GetVisitedStyle(deepest));

        var overrides = new CustomPropertyOverrides();
        overrides.Set(d.GetElementById("top"), "--c", "lime");
        ReadEverything(styles.GetStyle(deepest, overrides));
        styles.ResolveInto(deepest, overrides, new StyleScratch());

        DocumentStyles hovered = styles.WithContext(StyleContext.Default.WithHover(deepest));
        ReadEverything(hovered.GetStyle(deepest));

        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        live.ApplyState(ElementStateChange.Hover(deepest));
        ReadEverything(live.GetStyle(deepest));
        ReadEveryBox(k => live.GetPseudoStyle(deepest, k), n => live.GetHighlightStyle(deepest, n));
        ReadEverything(live.GetStyle(deepest, overrides));
        ReadEverything(live.ToSnapshot().GetStyle(deepest));
    }

    [Fact]
    public void A_parsed_page_as_deep_as_the_limits_allow()
    {
        const int Depth = Levels;
        string html = Css + "<div id=top>" + string.Concat(Enumerable.Repeat("<div>", Depth)) + "<b id=x></b>";
        OnSmallStack(() =>
        {
            Document d = Document.Parse(html, new ParseOptions { Limits = new ParseLimits { MaxOpenElements = Depth + 10 } });
            ReadAll(d, d.GetElementById("x"));
        });
    }

    [Fact]
    public void A_mutable_document_as_deep_as_its_options_allow()
    {
        const int Depth = Levels;
        OnSmallStack(() =>
        {
            MutableDocument m = MutableDocument.Parse(Css + "<div id=top></div>", null, new MutableDocumentOptions { MaxDepth = Depth + 10 });
            MutableNode parent = m.GetElementById("top");
            var chain = new System.Collections.Generic.List<MutableNode>();
            for (int i = 0; i < Depth; i++)
            {
                chain.Add(m.CreateElement("div"));
            }

            MutableNode leaf = m.CreateElement("b");
            leaf.SetAttribute("id", "x");

            // Built from the bottom up and put in once, so that the test itself costs the depth only once.
            chain[^1].AppendChild(leaf);
            for (int i = Depth - 1; i > 0; i--)
            {
                chain[i - 1].AppendChild(chain[i]);
            }

            parent.AppendChild(chain[0]);
            Document d = m.Commit().Snapshot.Document;
            ReadAll(d, d.GetElementById("x"));
        });
    }
}
