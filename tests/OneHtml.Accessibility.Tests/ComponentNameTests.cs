using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace RecursiveAI.OneHtml.Accessibility.Tests;

/// <summary>
/// Accessible names on the markup that component libraries produce, each page one of the pages Chrome for Testing 156.0.8078.47 gave the names listed
/// (profile entries name-descendant-roles, name-hidden-slot-text and name-labelledby-root-content in <c>docs/accessibility-chromium-profile.md</c>).
/// </summary>
public sealed class ComponentNameTests
{
    private static List<string> Names(string html, string role)
    {
        (_, AccessibilityTree tree) = ShadowTreeTests.Build(html);
        var names = new List<string>();
        void Walk(AxNode n)
        {
            if (!n.IsIgnored && n.Role == role)
            {
                names.Add(n.Name.Value ?? string.Empty);
            }

            foreach (AxNode c in n.Children)
            {
                Walk(c);
            }
        }

        Walk(tree.Root);
        return names;
    }

    [Fact]
    public void A_tree_item_is_not_named_from_the_items_of_its_nested_group_but_is_from_a_plain_wrapper()
    {
        const string html = "<div role=tree>"
            + "<div role=treeitem>Root<div role=group><div role=treeitem>LeafA</div></div></div>"
            + "<div role=treeitem>Root<div><div role=treeitem>LeafB</div></div></div>"
            + "<div role=treeitem>Root<div role=group><span>plain</span></div></div>"
            + "<div role=treeitem>Root<div role=list><div role=listitem>li</div></div></div></div>";
        Assert.Equal(["Root", "LeafA", "Root LeafB", "LeafB", "Root", "Root li"], Names(html, "treeitem"));
    }

    [Theory]
    [InlineData("<div role=group>G</div>", "B")]
    [InlineData("<div role=toolbar>T</div>", "B")]
    [InlineData("<div role=banner>Ban</div>", "B")]
    [InlineData("<div role=table>Tab</div>", "B")]
    [InlineData("<div role=heading aria-level=2>H</div>", "B H")]
    [InlineData("<div role=list>L</div>", "B L")]
    [InlineData("<div role=img aria-label=y></div>", "B y")]
    [InlineData("<div role=progressbar aria-label=P></div>", "B P")]
    public void A_button_reads_the_children_of_only_some_descendant_roles(string child, string expected)
    {
        Assert.Equal([expected], Names("<div role=button>B" + child + "</div>", "button"));
    }

    [Fact]
    public void A_label_reference_reads_every_descendant()
    {
        const string html = "<div id=x>X<div role=group>G</div><div role=toolbar>TB</div></div><div role=button aria-labelledby=x>lb</div>";
        Assert.Equal(["X G TB"], Names(html, "button"));
    }

    [Theory]
    [InlineData("<slot style=\"visibility:hidden\"></slot>", "L")]
    [InlineData("<slot style=\"visibility:hidden\"></slot>X", "LX")]
    [InlineData("<span style=\"visibility:hidden\"><slot></slot></span>X", "X")]
    [InlineData("<span><slot style=\"display:block;visibility:hidden\"></slot></span>", "L")]
    public void Slotted_text_is_read_when_the_slot_inside_the_button_is_visibility_hidden(string shadowContent, string expected)
    {
        Assert.Equal([expected], Names("<div><template shadowrootmode=open><div role=button>" + shadowContent + "</div></template>L</div>", "button"));
    }

    [Fact]
    public void A_hidden_slot_that_is_a_direct_child_of_the_shadow_root_of_the_host_button_hides_its_text()
    {
        Assert.Equal([string.Empty], Names("<div role=button><template shadowrootmode=open><slot style=\"visibility:hidden\"></slot></template>L</div>", "button"));
    }

    [Fact]
    public void A_hidden_slot_does_not_show_a_slotted_element()
    {
        Assert.Equal([string.Empty], Names("<div><template shadowrootmode=open><div role=button><slot style=\"visibility:hidden\"></slot></div></template><b>L</b></div>", "button"));
    }

    [Fact]
    public void A_loading_button_names_itself_from_its_hidden_label_and_its_spinner()
    {
        const string html = "<div><template shadowrootmode=open><button type=button><slot name=prefix></slot><slot style=\"visibility:hidden\"></slot><slot name=suffix></slot>"
            + "<span><template shadowrootmode=open><svg role=progressbar aria-label=Loading><circle r=2></circle></svg></template></span></button></template>Loading</div>";
        Assert.Equal(["Loading Loading"], Names(html, "button"));
    }

    [Fact]
    public void A_popup_labelled_by_the_component_that_holds_it_is_named_with_the_content_it_holds()
    {
        const string html = "<div id=host><template shadowrootmode=open><div id=pop><template shadowrootmode=open><slot name=anchor></slot><div id=inner><slot></slot></div></template>"
            + "<button slot=anchor>Menu</button>"
            + "<div id=panel aria-labelledby=pop><span>Panel text</span><div role=menu><div role=menuitem>Cut</div><div role=menuitem>Copy</div></div></div></div></template></div>";
        Assert.Equal(["Menu Panel text Cut Copy"], Names(html, "generic").Where(n => n.Length > 0).ToList());
    }
}
