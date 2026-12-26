using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A context that differs only in its registered properties: the view restyles in place and equals a fresh one.</summary>
public class RegisteredContextRestyleTests
{
    private const string Sheet = "html{font-size:10px}body{--v:4px}"
        + "#direct{width:var(--x)}"
        + "#short{margin:var(--x) 3px;border:var(--x) solid black}"
        + "#chain{--y:var(--x);--z:calc(var(--y) + 1px);height:var(--z)}"
        + "#declared{--x:2em;font-size:20px;width:var(--x)}"
        + "#declared span{width:var(--x)}"
        + "#mixed{--x:10px}#mixed{--x:red;width:var(--x,7px);color:var(--x,green)}"
        + "#pseudo::before{content:'a';width:var(--x)}#pseudo::marker{color:var(--x)}"
        + "#key{animation:k 1s}@keyframes k{from{width:var(--x)}to{--x:30px}}"
        + "#plain{color:red}";

    private const string Body = "<!doctype html><style>" + Sheet + "</style><body id=body><div id=direct><i>i</i></div><div id=short></div>"
        + "<div id=chain><b>b</b></div><div id=declared><span>s</span></div><div id=mixed></div><li id=pseudo>p</li><div id=key></div>"
        + "<div id=inline style='--x: 3px; width: var(--x)'></div><p id=plain>t<input></p>"
        + "<div id=host><template shadowrootmode=open><style>:host{--x:5px}div{width:var(--x);height:var(--x,9px)}::slotted(*){margin-left:var(--x)}</style>"
        + "<div></div><slot></slot></template><em>e</em></div>";

    private static StyleContext With(params (string Name, string Syntax, bool Inherits, string? Initial)[] properties) =>
        StyleContext.Default.WithRegisteredProperties(properties);

    private static IEnumerable<Node> Elements(Document doc) => DocumentStyles.AllElements(doc);

    private static string Describe(ComputedStyle? style)
    {
        if (style is null)
        {
            return "none";
        }

        var text = new StringBuilder();
        for (int id = 0; id < PropertyIds.Count; id++)
        {
            text.Append(style.Get(id).Text).Append(';');
        }

        foreach (KeyValuePair<string, string> p in style.CustomProperties.OrderBy(static p => p.Key, System.StringComparer.Ordinal))
        {
            text.Append(p.Key).Append('=').Append(p.Value).Append(';');
        }

        return text.ToString();
    }

    private static string Standard(ComputedStyle style) => Describe(style).Split("--")[0];

    private static string DescribeAll(DocumentStyles styles, Node e)
    {
        ComputedStyle style = styles.GetStyle(e);
        var text = new StringBuilder(Describe(style));
        foreach (PseudoElementKind kind in new[] { PseudoElementKind.Before, PseudoElementKind.After, PseudoElementKind.Marker, PseudoElementKind.Placeholder })
        {
            text.Append('|').Append(Describe(styles.GetPseudoStyle(e, kind)));
        }

        foreach (ResolvedKeyframes? frames in styles.GetAnimationKeyframes(style))
        {
            foreach (ResolvedKeyframe frame in frames?.Keyframes ?? [])
            {
                text.Append('|').Append(frame.Offset).Append(':').Append(string.Join(',', frame.Values.Select(static v => v.ToString())))
                    .Append(string.Join(',', frame.CustomValues.Select(static v => v.ToString())));
            }
        }

        return text.ToString();
    }

    private static DocumentStyles Check(DocumentStyles before, StyleContext context)
    {
        Document doc = before.Document;
        DocumentStyles view = before.WithContext(context);
        DocumentStyles fresh = DocumentStyles.Create(doc, context);
        var changed = view.ChangedElements.ToHashSet();
        var customOnly = view.CustomPropertiesOnly;
        Assert.Equal(customOnly.Order(), customOnly);
        Assert.Subset(changed, customOnly.ToHashSet());
        foreach (Node e in Elements(doc))
        {
            Assert.True(DescribeAll(fresh, e) == DescribeAll(view, e), $"<{e.LocalName} id={e.GetAttribute("id")}> is not as in a fresh view");
            if (!changed.Contains(e.Index))
            {
                Assert.Equal(DescribeAll(before, e), DescribeAll(view, e));
            }

            if (customOnly.Contains(e.Index))
            {
                Assert.Equal(Standard(before.GetStyle(e)), Standard(view.GetStyle(e)));
            }
        }

        return view;
    }

    private static DocumentStyles Start(StyleContext context, string html = Body)
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(html), context);
        foreach (Node e in Elements(styles.Document))
        {
            styles.GetStyle(e);
        }

        return styles;
    }

    [Theory]
    [InlineData("<length>", "1px", "2em")]
    [InlineData("<number>", "1", "2")]
    [InlineData("<percentage>", "10%", "20%")]
    [InlineData("<length-percentage>", "calc(1px + 1%)", "3%")]
    [InlineData("<color>", "blue", "currentcolor")]
    [InlineData("<image>", "url(a.png)", "linear-gradient(red, blue)")]
    [InlineData("<url>", "url(a.png)", "url(b.png)")]
    [InlineData("<integer>", "3", "4")]
    [InlineData("<angle>", "1turn", "90deg")]
    [InlineData("<time>", "1s", "200ms")]
    [InlineData("<resolution>", "2x", "96dpi")]
    [InlineData("<transform-function>", "scale(2)", "rotate(1deg)")]
    [InlineData("<transform-list>", "scale(2) rotate(1deg)", "rotate(2deg)")]
    [InlineData("<custom-ident>", "abc", "def")]
    [InlineData("<string>", "'a'", "'b'")]
    [InlineData("<length>+", "1px 2px", "3px")]
    [InlineData("<color>#", "red, blue", "green")]
    [InlineData("small | large", "small", "large")]
    [InlineData("*", "1px", "red")]
    [InlineData("*", null, "2px")]
    public void Added_replaced_and_removed_registrations_equal_a_fresh_view(string syntax, string? initial, string other)
    {
        foreach (bool inherits in new[] { false, true })
        {
            DocumentStyles styles = Start(StyleContext.Default);
            styles = Check(styles, With(("--x", syntax, inherits, initial)));
            styles = Check(styles, With(("--x", syntax, !inherits, initial)));
            styles = Check(styles, With(("--x", syntax, inherits, initial), ("--unused", "<length>", false, "1px")));
            styles = Check(styles, With(("--x", syntax == "*" ? "*" : syntax, inherits, syntax == "*" || syntax == "<url>" || syntax == "<image>" ? other : initial)));
            Check(styles, StyleContext.Default);
        }
    }

    [Theory]
    [InlineData("<length>", "1px")]
    [InlineData("<color>", "blue")]
    public void A_registration_of_a_name_the_rules_declare_drops_and_restores_declarations(string syntax, string initial)
    {
        DocumentStyles styles = Start(StyleContext.Default);
        styles = Check(styles, With(("--x", syntax, false, initial)));
        Check(styles, StyleContext.Default);
    }

    [Theory]
    [InlineData("<length>", "1px", "<color>", "red")]
    [InlineData("<length>", "1px", "<length>", "8px")]
    [InlineData("*", null, "<length>", "8px")]
    public void A_registration_in_the_context_hides_a_property_rule_of_the_same_name(string ruleSyntax, string? ruleInitial, string syntax, string initial)
    {
        string rule = "@property --x{syntax:'" + ruleSyntax + "';inherits:false" + (ruleInitial is null ? "" : ";initial-value:" + ruleInitial) + "}";
        DocumentStyles styles = Start(StyleContext.Default, Body.Replace("<style>html", "<style>" + rule + "html"));
        styles = Check(styles, With(("--x", syntax, true, initial)));
        Check(styles, StyleContext.Default);
    }

    [Theory]
    [InlineData("@container style(--x: 1px){i{color:green}}")]
    [InlineData("@container style(--x){i{color:green}}")]
    [InlineData("#direct{container-type:inline-size}@container (min-width: var(--x)){i{color:green}}")]
    [InlineData("#direct{container-name:var(--x, none)}@container c (min-width:0px){i{color:green}}")]
    public void Container_queries_that_read_the_property_answer_anew(string rules)
    {
        DocumentStyles styles = Start(StyleContext.Default, Body.Replace("<style>html", "<style>" + rules + "html"));
        styles = Check(styles, With(("--x", "<length>", true, "1px")));
        styles = Check(styles, With(("--x", "<length>", true, "2px")));
        Check(styles, StyleContext.Default);
    }

    [Fact]
    public void Elements_are_not_cascaded_again_and_all_are_listed()
    {
        var body = new StringBuilder("<!doctype html><style>div{width:var(--x);color:red}span{margin:2px}</style><body>");
        for (int i = 0; i < 200; i++)
        {
            body.Append("<div><span>x</span></div>");
        }

        DocumentStyles styles = Start(StyleContext.Default, body.ToString());
        int count = Elements(styles.Document).Count();
        RestyleWork.Computed = 0;
        RestyleWork.FromNothing = 0;
        DocumentStyles view = styles.WithContext(With(("--x", "<length>", false, "5px")));
        foreach (Node e in Elements(view.Document))
        {
            view.GetStyle(e);
        }

        // Only the root, which has no parent to hang its old declarations below.
        Assert.Equal(1, RestyleWork.Computed + RestyleWork.FromNothing);
        Assert.Equal(count, view.ChangedElements.Count);

        // All but the divs, whose width reads the property.
        Assert.Equal(count - 200, view.CustomPropertiesOnly.Count);
    }

    // Queries name other properties than the one registered: elements are not matched again, unless what a query reads changed with it.
    [Theory]
    [InlineData("@container style(--level: 1){span{color:green}}", 1)]
    [InlineData("@container style(--level: 2){span{color:green}}#top{--level:2}", 1)]
    [InlineData("@container style(--level: 5px){span{color:green}}#top{--level:var(--x,9px)}", 0)]
    [InlineData("@container style(--level: 2em){span{color:green}}#top{--level:20px;font-size:var(--x,3px)}", 0)]
    [InlineData("#top{container-type:inline-size;font-size:var(--x,3px)}@container (min-width: var(--none, 5em)){span{color:green}}", 0)]
    public void Container_queries_that_read_other_properties(string rules, int fromNothing)
    {
        var body = new StringBuilder("<!doctype html><style>" + rules + "</style><body><div id=top>");
        for (int i = 0; i < 50; i++)
        {
            body.Append("<div><span>x</span></div>");
        }

        foreach (bool inherits in new[] { false, true })
        {
            DocumentStyles styles = Start(StyleContext.Default.WithMedia(StyleContext.Default.Media), body.ToString());
            RestyleWork.FromNothing = 0;
            DocumentStyles view = styles.WithContext(With(("--x", "<length>", inherits, "5px")));
            int matched = RestyleWork.FromNothing;
            Check(styles, view.Context);
            Check(view, StyleContext.Default);
            if (fromNothing != 0)
            {
                Assert.Equal(fromNothing, matched);
            }
        }
    }

    [Fact]
    public void The_same_registrations_again_keep_every_style()
    {
        StyleContext context = With(("--x", "<length>", false, "1px"));
        DocumentStyles styles = Start(context);
        DocumentStyles view = styles.WithContext(With(("--x", "<length>", false, "1px")));

        Assert.Empty(view.ChangedElements);
        Assert.Empty(view.CustomPropertiesOnly);
        foreach (Node e in Elements(view.Document))
        {
            Assert.Same(styles.GetStyle(e), view.GetStyle(e));
        }
    }

    [Fact]
    public void Attr_is_read_from_its_own_element()
    {
        DocumentStyles styles = Start(StyleContext.Default,
            "<!doctype html><style>p{--y:attr(data-w type(<length>), 1px);width:var(--y);content:attr(data-w)}</style><body><p data-w=2px>a</p><p data-w=3px>b</p><p>c</p>");
        styles = Check(styles, With(("--y", "<length>", false, "9px")));
        Check(styles, StyleContext.Default);
    }

    [Fact]
    public void Other_views_have_no_list()
    {
        DocumentStyles styles = Start(StyleContext.Default);
        Assert.Empty(styles.CustomPropertiesOnly);
        Assert.Empty(styles.WithContext(StyleContext.Default.WithMedia(StyleContext.Default.Media with { Width = 500 })).CustomPropertiesOnly);
    }
}
