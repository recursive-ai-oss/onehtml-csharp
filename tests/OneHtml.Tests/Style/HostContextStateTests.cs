using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// <c>:host-context()</c> is evaluated at the host, but the state its argument reads can sit anywhere the argument reaches, outside every
/// chain from the changed element to the host. Live styles and views under another context equal freshly computed ones.
/// </summary>
public class HostContextStateTests
{
    public static TheoryData<string> Selectors =>
    [
        ":host-context(div:has(S)) p",
        ":host-context(div:has(> S + input)) p",
        ":host-context(:is(div:has(S))) p",
        ":host-context(div:has(S)) p + p",
        ":is(:host-context(div:has(S))) p",
        ":not(:host-context(div:has(S))) p",
        ":host-context(S) p",
    ];

    [Theory]
    [MemberData(nameof(Selectors))]
    public void Form_state(string shape)
    {
        foreach ((string pseudo, FormStateKind kind, string at) in new[] { (":checked", FormStateKind.Checked, "c"), (":disabled", FormStateKind.Disabled, "f"), (":disabled", FormStateKind.Disabled, "c") })
        {
            (Document doc, Node x) = Page(shape, pseudo, at);
            DocumentStyles view = DocumentStyles.Create(doc);
            LiveDocumentStyles live = LiveDocumentStyles.Create(view);
            foreach (bool? value in new bool?[] { true, false, true, null })
            {
                var change = new FormStateChange(x, kind, value);
                live.ApplyFormState([change]);
                view = view.WithContext(view.Context with { FormState = view.Context.FormState.With(change) });
                Same(doc, live, view);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Selectors))]
    public void Interaction_state(string shape)
    {
        foreach (string pseudo in new[] { ":hover", ":active", ":target", ":focus", ":focus-within", ":focus-visible" })
        {
            foreach (string at in new[] { "c", "o" })
            {
                (Document doc, Node x) = Page(shape, pseudo, at);
                DocumentStyles view = DocumentStyles.Create(doc);
                LiveDocumentStyles live = LiveDocumentStyles.Create(view);
                foreach (Node e in new[] { x, default, x })
                {
                    (StyleContext next, ElementStateChange change) = pseudo switch
                    {
                        ":hover" => (view.Context.WithHover(e), ElementStateChange.Hover(e)),
                        ":active" => (view.Context with { Active = e }, ElementStateChange.Active(e)),
                        ":target" => (view.Context with { Target = e }, ElementStateChange.Target(e)),
                        _ => (view.Context.WithFocus(e, FocusSource.Keyboard), ElementStateChange.Focus(e, FocusSource.Keyboard)),
                    };
                    live.ApplyState(change);
                    view = view.WithContext(next);
                    Same(doc, live, view);
                }
            }
        }
    }

    private static (Document Doc, Node At) Page(string shape, string pseudo, string at)
    {
        string rule = shape.Replace("S", pseudo, System.StringComparison.Ordinal) + "{--d:on;color:red}";
        Document doc = MutableDocument.Parse(
            "<!doctype html><body><fieldset id=f><div id=o tabindex=0><input type=checkbox id=c><input>" +
            "<div><template shadowrootmode=open><style>" + rule + "</style><p>n<span>s</span></p><p>m</p></template></div></div></fieldset>").Commit().Snapshot.Document;
        Node found = default;
        foreach (Node e in doc.Root.DescendantElements)
        {
            if (e.GetAttribute("id") == at)
            {
                found = e;
            }
        }

        return (doc, found);
    }

    private static void Same(Document doc, LiveDocumentStyles live, DocumentStyles view)
    {
        DocumentStyles fresh = DocumentStyles.Create(doc, view.Context);
        var elements = new Stack<Node>([doc.DocumentElement]);
        while (elements.TryPop(out Node e))
        {
            foreach (Node c in e.Children)
            {
                elements.Push(c);
            }

            if (!e.ShadowRoot.IsNull)
            {
                foreach (Node c in e.ShadowRoot.Children)
                {
                    elements.Push(c);
                }
            }

            foreach (string property in new[] { "--d", "color" })
            {
                string want = fresh.GetStyle(e).GetComputedValue(property);
                Assert.Equal(want, live.GetStyle(e).GetComputedValue(property));
                Assert.Equal(want, view.GetStyle(e).GetComputedValue(property));
            }
        }
    }
}
