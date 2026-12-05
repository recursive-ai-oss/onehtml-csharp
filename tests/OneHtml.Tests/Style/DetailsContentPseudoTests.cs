using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><c>::details-content</c> (CSS Pseudo-Elements 4 section 4.3) as a served pseudo-element, plain and through <c>::slotted()</c> and <c>::part()</c>.</summary>
public class DetailsContentPseudoTests
{
    private static ComputedStyle? Of(string html, string id)
    {
        Document d = Document.Parse(html);
        DocumentStyles s = DocumentStyles.Create(d);
        return s.GetPseudoStyle(d.GetElementById(id), PseudoElementKind.DetailsContent);
    }

    [Fact]
    public void A_details_element_has_the_box_and_other_elements_do_not()
    {
        const string Page = "<style>details::details-content { color: green } div::details-content { color: red }</style><details id=d open>t</details><div id=x></div>";
        Assert.Equal("green", Of(Page, "d")!.GetPropertyValue("color"));
        Assert.Null(Of(Page, "x"));
    }

    [Fact]
    public void Slotted_and_part_rules_reach_it()
    {
        const string Slotted = "<div id=h><template shadowrootmode=open><style>::slotted(*)::details-content { color: green }</style><slot></slot></template><details id=d open>t</details></div>";
        Assert.Equal("green", Of(Slotted, "d")!.GetPropertyValue("color"));
        const string Part = "<style>#h::part(p)::details-content { color: green }</style><div id=h><template shadowrootmode=open><details id=in part=p open>t</details></template></div>";
        Document d = Document.Parse(Part);
        DocumentStyles s = DocumentStyles.Create(d);
        Node inner = d.GetElementById("h").ShadowRoot.GetElementById("in");
        Assert.Equal("green", s.GetPseudoStyle(inner, PseudoElementKind.DetailsContent)!.GetPropertyValue("color"));
    }
}
