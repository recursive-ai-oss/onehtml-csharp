using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>
/// A relative URL is read against the style sheet of the declaration that uses it (CSS Values 4 section 4.5.1), so a restyle
/// after which the same text wins from a sheet at another address names that sheet, however the URL gets into the value.
/// </summary>
public class SheetAddressRestyleTests
{
    private static readonly string[] s_properties = ["list-style-image", "background-image", "cursor", "content", "--own"];

    [Theory]
    [InlineData("#p{list-style-image:url(i.png)}")]
    [InlineData("#p{--u:url(i.png);list-style-image:var(--u)}")]
    [InlineData("#p{list-style-image:var(--u,none)}")]
    [InlineData("#p{list-style-image:var(--missing,url(i.png))}")]
    [InlineData("#d{list-style-image:var(--u,none)}")]
    [InlineData("#p{list-style:var(--u) inside}")]
    [InlineData("#p{background:var(--u,none)}")]
    [InlineData("#p{--v:var(--u);background-image:var(--v)}")]
    [InlineData("#p{list-style-image:env(missing,url(i.png))}")]
    [InlineData("#p{cursor:var(--u,auto),auto}")]
    [InlineData("#p::before{content:var(--u,'x')}")]
    [InlineData("#p{--own:url(i.png)}")]
    [InlineData("@property --own{syntax:'<url>';inherits:false;initial-value:url(a.png)}#p{--own:url(i.png)}")]
    [InlineData("#p{list-style-image:if(style(--u): var(--u); else: none)}")]
    [InlineData("#d{list-style-image:url(i.png)}")]
    [InlineData("#d{--own:url(i.png)}")]
    [InlineData("@property --own{syntax:'<url>';inherits:true;initial-value:url(a.png)}#d{--own:url(i.png)}")]
    public void The_sheet_of_the_winning_declaration_is_named(string rules)
    {
        var options = new StyleSourceOptions { BaseUrl = "https://t.test/p", Resolver = _ => new StylesheetResource(rules) };
        var m = MutableDocument.Parse("<head><link rel=stylesheet href=a/s.css></head><body><div id=d style='--u:url(i.png)'><p id=p>x</p></div>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first, options));
        Describe(styles);
        MutableNode head = m.DocumentElement.FirstChild;
        MutableNode second = m.CreateElement("link");
        second.SetAttribute("rel", "stylesheet");
        second.SetAttribute("href", "b/s.css");

        head.AppendChild(second);
        Check();
        head.InsertBefore(second, head.FirstChild);
        Check();
        second.SetAttribute("href", "c/s.css");
        head.AppendChild(second);
        Check();
        head.FirstChild.Remove();
        Check();
        second.SetAttribute("href", "d/s.css");
        Check();

        void Check()
        {
            styles = styles.Restyle(m.Commit()).Styles;
            DocumentStyles fresh = DocumentStyles.Create(styles.Document, styles.Context, m.CreateStyleSourceOptions(m.Commit().Snapshot, options));
            Assert.Equal(Describe(fresh), Describe(styles));
        }
    }

    // A state or a media query that hands the same text to a declaration of another sheet: the overlay names that sheet too.
    [Theory]
    [InlineData("#p:hover{list-style-image:var(--u,none)}")]
    [InlineData("#d:hover{--u:url(i.png);list-style-image:var(--u)}")]
    [InlineData("@media (max-width:500px){#p{list-style-image:var(--u,none)}}")]
    public void An_overlay_names_the_sheet_of_the_winning_declaration(string winner)
    {
        var options = new StyleSourceOptions
        {
            BaseUrl = "https://t.test/p",
            Resolver = url => new StylesheetResource(url.EndsWith("a.css", System.StringComparison.Ordinal) ? "#p,#d{list-style-image:var(--u,none)}" : winner),
        };
        var m = MutableDocument.Parse("<head><link rel=stylesheet href=a.css><link rel=stylesheet href=b.css></head><body><div id=d style='--u:url(i.png)'><p id=p>x</p></div>");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first, options));
        Describe(styles);
        Node target = first.Document.GetElementById(winner.StartsWith("#d", System.StringComparison.Ordinal) ? "d" : "p");
        StyleContext context = winner.StartsWith('@')
            ? styles.Context.WithMedia(MediaFeatures.Default with { Width = 400 })
            : styles.Context.WithHover(target);

        DocumentStyles overlay = styles.WithContext(context);

        Assert.Equal(Describe(DocumentStyles.Create(first.Document, context, m.CreateStyleSourceOptions(first, options))), Describe(overlay));
    }

    // Another rule, in a sheet at another address, takes over with the same text while the sheets are gathered again.
    [Theory]
    [InlineData("p", "--own", "url(i.png)")]
    [InlineData("body", "--own", "url(i.png)")]
    [InlineData("body", "--own", "var(--none,url(i.png))")]
    [InlineData("p", "background-image", "var(--none,url(i.png))")]
    [InlineData("p", "background-image", "image-set('i.png' 1x)")]
    public void The_sheet_of_a_new_winner_with_the_same_text_is_named(string on, string property, string value)
    {
        var options = new StyleSourceOptions
        {
            BaseUrl = "https://t.test/p",
            Resolver = url => new StylesheetResource((url.EndsWith("a/s.css", System.StringComparison.Ordinal) ? ".x{" : ".y{") + property + ":" + value + "}"),
        };
        var m = MutableDocument.Parse("<head><link rel=stylesheet href=a/s.css><link rel=stylesheet href=b/s.css></head><body><p id=p>x</p>");
        MutableNode body = m.DocumentElement.LastChild;
        MutableNode winner = on == "body" ? body : body.FirstChild;
        winner.SetAttribute("class", "x");
        WorkingSnapshot first = m.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, m.CreateStyleSourceOptions(first, options));
        Assert.Equal("https://t.test/a/s.css", styles.GetStyle(first.Document.GetElementById("p")).GetSource(property)!.SheetUrl);

        m.DocumentElement.FirstChild.AppendChild(m.CreateElement("style"));
        winner.SetAttribute("class", "y");
        RestyleResult r = styles.Restyle(m.Commit());

        Assert.Equal("https://t.test/b/s.css", r.Styles.GetStyle(r.Styles.Document.GetElementById("p")).GetSource(property)!.SheetUrl);
    }

    private static string Describe(DocumentStyles styles)
    {
        var text = new StringBuilder();
        foreach (var e in styles.Document.DocumentElement.DescendantElements.Where(e => e.LocalName is "div" or "p"))
        {
            foreach (ComputedStyle? style in new[] { styles.GetStyle(e), styles.GetPseudoStyle(e, PseudoElementKind.Before) })
            {
                foreach (string property in s_properties)
                {
                    StyleValue? value = style?.GetValue(property);
                    text.Append(e.LocalName).Append(' ').Append(property).Append(' ').Append(value?.Text).Append(' ').AppendLine(value?.Source?.SheetUrl);
                }
            }
        }

        return text.ToString();
    }
}
