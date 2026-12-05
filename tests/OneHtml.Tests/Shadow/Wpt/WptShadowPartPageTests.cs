using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>
/// The web-platform tests of <c>css/css-shadow/part/</c> that make their shadow hosts with <c>customElements.define</c> through
/// <c>support/shadow-helper.js</c> (<c>installCustomElement</c>), translated file by file. A page is loaded from the vendored copy: its markup is
/// parsed (scripts stay text), every <c>installCustomElement(name, template)</c> call becomes a custom element definition whose constructor does
/// what the helper's class does (attach an open root and append a clone of the template's content), and the <c>test()</c> bodies of the page are the
/// C# methods below, named in the order they appear in the file.
/// </summary>
public class WptShadowPartPageTests
{
    private const string Green = "rgb(0, 128, 0)";
    private const string Red = "rgb(255, 0, 0)";
    private const string Blue = "rgb(0, 0, 255)";

    private sealed class HelperDef(string name, string templateId, PartPage page) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode self = document.CustomElements.ConstructHtmlElement(this);
            MutableNode template = page.ById(templateId);
            MutableNode root = self.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.AppendChild(document.CloneNode(template.TemplateContent, true));
            return self;
        }
    }

    private sealed class PartPage
    {
        private DocumentStyles _styles;
        private WorkingSnapshot _snap;

        private PartPage(MutableDocument doc, string text)
        {
            Doc = doc;
            foreach (Match m in Regex.Matches(text, "installCustomElement\\(\"([^\"]+)\",\\s*\"([^\"]+)\"\\)"))
            {
                doc.CustomElements.Define(new HelperDef(m.Groups[1].Value, m.Groups[2].Value, this));
            }

            doc.Commit();
            _snap = doc.Snapshot();
            _styles = DocumentStyles.Create(_snap.Document);
        }

        public MutableDocument Doc { get; }

        public static PartPage Load(string file)
        {
            string path = Path.Combine(TestPaths.TestData, "wpt", "shadow", "css", "css-shadow", "part", file);
            string text = File.ReadAllText(path);
            return new PartPage(MutableDocument.Parse(text), text);
        }

        public MutableNode ById(string id) => Doc.Root.GetElementById(id);

        // support/shadow-helper.js getElementByShadowIds
        public MutableNode ByShadowIds(params string[] ids)
        {
            MutableNode root = Doc.Root;
            for (int i = 0; ; i++)
            {
                MutableNode host = root.GetElementById(ids[i]);
                Assert.False(host.IsNull, "No element found: i=" + i + " id=" + ids[i]);
                if (i == ids.Length - 1)
                {
                    return host;
                }

                root = host.ShadowRoot;
                Assert.False(root.IsNull, "No shadowRoot found: i=" + i + " id=" + ids[i]);
            }
        }

        public string Color(MutableNode n, PseudoElementKind? pseudo = null)
        {
            Node node = _snap.ToNode(n);
            ComputedStyle? s = pseudo is { } k ? _styles.GetPseudoStyle(node, k) : _styles.GetStyle(node);
            Assert.NotNull(s);
            return s.Color.ToCss();
        }

        // An edit, then the commit's restyle; the live result must equal a fresh computation of every element, shadow trees included.
        public void Mutate(Action edit)
        {
            edit();
            DocumentCommit c = Doc.Commit();
            _styles = _styles.Restyle(c).Styles;
            _snap = c.Snapshot;
            DocumentStyles full = DocumentStyles.Create(_snap.Document);
            for (int i = 0; i < _snap.Document.NodeCount; i++)
            {
                Node e = _snap.Document.GetNode(i);
                if (e.Kind == NodeKind.Element)
                {
                    string? diff = _styles.GetStyle(e).FirstDifference(full.GetStyle(e));
                    Assert.True(diff is null, "live restyle differs from a fresh one for <" + e.LocalName + "> #" + i + " in " + diff);
                }
            }
        }
    }

    [Fact]
    [WptShadow("css/css-shadow/part/simple.html")]
    public void Simple()
    {
        PartPage p = PartPage.Load("simple.html");
        // Part in selected host is styled
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part")));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/all-hosts.html")]
    public void All_hosts()
    {
        PartPage p = PartPage.Load("all-hosts.html");
        // ::part with host selector styles in first host / in second host
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-1", "part")));
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-2", "part")));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/chaining-invalid-selector.html")]
    public void Chaining_invalid_selector()
    {
        PartPage p = PartPage.Load("chaining-invalid-selector.html");
        // ::part cannot be chained to reach elements in the inner host
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-outer", "c-e-inner", "part")));
        // Chained ::part selectors are dropped
        Assert.Null(p.Doc.DocumentElement.LastChild.GetAttribute("style"));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/complex-matching.html")]
    public void Complex_matching()
    {
        PartPage p = PartPage.Load("complex-matching.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part"))); // Complex selector for host works
    }

    [Fact]
    [WptShadow("css/css-shadow/part/complex-non-matching.html")]
    public void Complex_non_matching()
    {
        PartPage p = PartPage.Load("complex-non-matching.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part"))); // Non-matching complex selector for host does not style
    }

    [Fact]
    [WptShadow("css/css-shadow/part/different-host.html")]
    public void Different_host()
    {
        PartPage p = PartPage.Load("different-host.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part"))); // Part is not styled when host is not selected
    }

    [Fact]
    [WptShadow("css/css-shadow/part/double-forward.html")]
    public void Double_forward()
    {
        PartPage p = PartPage.Load("double-forward.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-outer", "c-e-middle", "c-e-inner", "green_part")));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/host-stylesheet.html")]
    public void Host_stylesheet()
    {
        PartPage p = PartPage.Load("host-stylesheet.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part"))); // not styled by ::part in a stylesheet inside the host
    }

    [Fact]
    [WptShadow("css/css-shadow/part/inner-host.html")]
    public void Inner_host()
    {
        PartPage p = PartPage.Load("inner-host.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-outer", "green_part"))); // Part in outer host is styled by document style sheet
        Assert.Equal(Blue, p.Color(p.ByShadowIds("c-e-outer", "c-e-inner", "blue_part"))); // Part in inner host is not styled by document style sheet
    }

    // See docs/wpt-custom-elements.md: a pseudo-element after ::part() is not supported by the scoped cascade yet.
    private static readonly string[] KnownPseudoElementFailures = [];

    [Fact]
    [WptShadow("css/css-shadow/part/interaction-with-pseudo-elements.html")]
    public void Interaction_with_pseudo_elements()
    {
        PartPage p = PartPage.Load("interaction-with-pseudo-elements.html");
        var bad = new List<string>();
        void Check(string id, PseudoElementKind kind)
        {
            string got = p.Color(p.ByShadowIds("c-e", id), kind);
            if (got != Green)
            {
                bad.Add("::" + kind.ToString().ToLowerInvariant() + " is " + got);
            }
        }

        Check("before-i", PseudoElementKind.Before); // ::before in selected host is styled
        Check("after-i", PseudoElementKind.After);
        Check("placeholder-i", PseudoElementKind.Placeholder);
        Check("selection-i", PseudoElementKind.Selection);
        Assert.Equal(KnownPseudoElementFailures, bad);
        // ::first-line and ::first-letter in selected host is styled: DocumentStyles.GetPseudoStyle has no kind for them (see the expectations file).
    }

    [Fact]
    [WptShadow("css/css-shadow/part/invalidation-change-exportparts-forward.html")]
    public void Invalidation_change_exportparts_forward()
    {
        PartPage p = PartPage.Load("invalidation-change-exportparts-forward.html");
        MutableNode part = p.ByShadowIds("c-e-outer", "c-e-inner", "part");
        string before = p.Color(part);
        p.Mutate(() => p.ByShadowIds("c-e-outer", "c-e-inner").SetAttribute("exportparts", "new-exportparts"));
        Assert.NotEqual(before, p.Color(part)); // Part in selected host changed color
    }

    [Fact]
    [WptShadow("css/css-shadow/part/invalidation-change-part-name-forward.html")]
    public void Invalidation_change_part_name_forward()
    {
        PartPage p = PartPage.Load("invalidation-change-part-name-forward.html");
        MutableNode part = p.ByShadowIds("c-e-outer", "c-e-inner", "part");
        string before = p.Color(part);
        p.Mutate(() => part.SetAttribute("part", "new-partp"));
        Assert.NotEqual(before, p.Color(part));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/invalidation-change-part-name-idl-domtokenlist.html")]
    public void Invalidation_change_part_name_idl_domtokenlist()
    {
        PartPage p = PartPage.Load("invalidation-change-part-name-idl-domtokenlist.html");
        MutableNode el = p.ByShadowIds("c-e", "part");
        // el.part.remove("partp"); el.part.add("new-partp"): the part attribute's token list is edited through the attribute.
        p.Mutate(() =>
        {
            el.SetAttribute("part", "");
            el.SetAttribute("part", "new-partp");
        });
        Assert.Equal(Green, p.Color(el));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/invalidation-change-part-name-idl-setter.html")]
    public void Invalidation_change_part_name_idl_setter()
    {
        PartPage p = PartPage.Load("invalidation-change-part-name-idl-setter.html");
        MutableNode el = p.ByShadowIds("c-e", "part");
        p.Mutate(() => el.SetAttribute("part", "new-partp")); // el.part = "new-partp" sets the attribute
        Assert.Equal(Green, p.Color(el));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/invalidation-change-part-name.html")]
    public void Invalidation_change_part_name()
    {
        PartPage p = PartPage.Load("invalidation-change-part-name.html");
        MutableNode part = p.ByShadowIds("c-e", "part");
        string before = p.Color(part);
        p.Mutate(() => part.SetAttribute("part", "new-partp"));
        Assert.NotEqual(before, p.Color(part));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/invalidation-complex-selector-forward.html")]
    public void Invalidation_complex_selector_forward()
    {
        PartPage p = PartPage.Load("invalidation-complex-selector-forward.html");
        MutableNode part = p.ByShadowIds("c-e-outer", "c-e-inner", "part");
        string before = p.Color(part);
        p.Mutate(() => p.ById("elem").SetAttribute("id", "new-elem"));
        Assert.NotEqual(before, p.Color(part));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/invalidation-complex-selector.html")]
    public void Invalidation_complex_selector()
    {
        PartPage p = PartPage.Load("invalidation-complex-selector.html");
        MutableNode part = p.ByShadowIds("c-e", "part");
        string before = p.Color(part);
        p.Mutate(() => p.ById("elem").SetAttribute("id", "new-elem"));
        Assert.NotEqual(before, p.Color(part));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/multiple-parts.html")]
    public void Multiple_parts()
    {
        PartPage p = PartPage.Load("multiple-parts.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "greenpart"))); // Double-part in selected host is styled
        Assert.Equal(Blue, p.Color(p.ByShadowIds("c-e", "bluepart1"))); // Single-part-1 is not styled
        Assert.Equal(Blue, p.Color(p.ByShadowIds("c-e", "bluepart2"))); // Single-part-2 is not styled
    }

    [Fact]
    [WptShadow("css/css-shadow/part/part-mutation-pseudo.html")]
    public void Part_mutation_pseudo()
    {
        PartPage p = PartPage.Load("part-mutation-pseudo.html");
        MutableNode part = p.ByShadowIds("c-e", "part");
        string before = p.Color(part, PseudoElementKind.Before);
        p.Mutate(() => part.SetAttribute("part", "somethingelse"));
        Assert.NotEqual(before, p.Color(part, PseudoElementKind.Before)); // Part in selected host changed color
    }

    [Fact]
    [WptShadow("css/css-shadow/part/precedence-part-vs-part.html")]
    public void Precedence_part_vs_part()
    {
        PartPage p = PartPage.Load("precedence-part-vs-part.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-outer", "c-e-inner", "green_part"))); // Style from document overrides style from outer CE
    }

    [Fact]
    [WptShadow("css/css-shadow/part/simple-forward-shorthand.html")]
    public void Simple_forward_shorthand()
    {
        PartPage p = PartPage.Load("simple-forward-shorthand.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-outer", "c-e-inner", "green_part")));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/simple-forward.html")]
    public void Simple_forward()
    {
        PartPage p = PartPage.Load("simple-forward.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e-outer", "c-e-inner", "green_part")));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/simple-important-important.html")]
    public void Simple_important_important()
    {
        PartPage p = PartPage.Load("simple-important-important.html");
        Assert.Equal(Red, p.Color(p.ByShadowIds("c-e", "part"))); // the shadow tree's important declaration wins
    }

    [Fact]
    [WptShadow("css/css-shadow/part/simple-important-inline.html")]
    public void Simple_important_inline()
    {
        PartPage p = PartPage.Load("simple-important-inline.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part")));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/simple-important.html")]
    public void Simple_important()
    {
        PartPage p = PartPage.Load("simple-important.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part")));
    }

    [Fact]
    [WptShadow("css/css-shadow/part/simple-inline.html")]
    public void Simple_inline()
    {
        PartPage p = PartPage.Load("simple-inline.html");
        Assert.Equal(Green, p.Color(p.ByShadowIds("c-e", "part")));
    }

    // ---- shadow-dom/ ----

    [Fact]
    [WptShadow("shadow-dom/Element-interface-attachShadow-custom-element.html")]
    public void AttachShadow_custom_element()
    {
        // The five tests of the page: see CustomElementTests (Wpt_attachShadow_*); this method runs the page's own definitions.
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>");
        d.CustomElements.Define(new Plain("my-custom"));
        Assert.True(d.CreateElement("my-custom").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).IsShadowRoot);
        Assert.True(d.CreateElement("undefined-custom").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).IsShadowRoot);
        d.CustomElements.Define(new Plain("capital-shadow-disabled-element")); // disabledFeatures=["SHADOW"] is not the keyword
        d.CreateElement("capital-shadow-disabled-element").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        d.CustomElements.Define(new Plain("my-input", "input"));
        DomException e = Assert.Throws<DomException>(() => d.CreateElement("input", ElementNamespace.Html, "my-input").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)));
        Assert.Equal(DomExceptionKind.NotSupportedError, e.Kind);
    }

    private sealed class Plain(string name, string? extends = null) : CustomElementDefinition(name, extends)
    {
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    [Fact]
    [WptShadow("shadow-dom/slotchange-customelements.html")]
    public void Slotchange_customelements()
    {
        // The page parses four elements: two upgraded by a later definition, two constructed by the parser. Both kinds make a root with a slot
        // (in the constructor, or in connectedCallback) and the slot is signalled.
        MutableDocument d = MutableDocument.Parse(
            "<!doctype html><body><slots-in-constructor id=constructor-upgrade><div></div></slots-in-constructor><slots-in-callback id=callback-upgrade><div></div></slots-in-callback>");
        d.TakeSlotChanges();
        d.CustomElements.Define(new SlotDef("slots-in-constructor", inConstructor: true));
        d.CustomElements.Define(new SlotDef("slots-in-callback", inConstructor: false));
        var seen = d.PendingSlotChanges.Select(s => s.Parent.Host.GetAttribute("id")).ToList();
        Assert.Contains("constructor-upgrade", seen);
        Assert.Contains("callback-upgrade", seen);
        d.TakeSlotChanges();
        MutableNode body = d.DocumentElement.LastChild;
        foreach ((string tag, string id) in new[] { ("slots-in-constructor", "constructor-parser"), ("slots-in-callback", "callback-parser") })
        {
            MutableNode el = d.CustomElements.CreateElementForToken(tag, ElementNamespace.Html, [new MutableAttr(AttributeNamespace.None, "id", id)]);
            el.AppendChild(d.CreateElement("div"));
            body.AppendChild(el);
        }

        var seen2 = d.PendingSlotChanges.Select(s => s.Parent.Host.GetAttribute("id")).ToList();
        Assert.Contains("constructor-parser", seen2);
        Assert.Contains("callback-parser", seen2);
    }

    private sealed class SlotDef(string name, bool inConstructor) : CustomElementDefinition(name)
    {
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Connected;

        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode self = document.CustomElements.ConstructHtmlElement(this);
            if (inConstructor)
            {
                Attach(self);
            }

            return self;
        }

        public override void Connected(MutableNode element)
        {
            if (!inConstructor)
            {
                Attach(element);
            }
        }

        private static void Attach(MutableNode e) => e.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<slot></slot>");
    }

    // The two rows that are not page translations here.

    /// <summary><c>css/css-shadow/part/pseudo-classes-after-part.html</c> is a selector parsing page: <see cref="Selectors.WptSelectorTests.Css_scoping_and_shadow_parts_parsing"/> runs it from the page.</summary>
    [Fact]
    [WptShadow("css/css-shadow/part/pseudo-classes-after-part.html")]
    public void Pseudo_classes_after_part_is_run_by_the_selector_parsing_test()
    {
        Assert.True(File.Exists(Path.Combine(TestPaths.TestData, "wpt", "scoping", "css", "css-shadow", "part", "pseudo-classes-after-part.html")));
    }

    /// <summary>Waits for the reference-target work: <c>shadow-dom/reference-target/tentative/gethtml-serialization.html</c> tests the tentative <c>shadowrootreferencetarget</c> attribute, which the library does not have yet.</summary>
    internal static readonly string[] WaitsForReferenceTarget = ["shadow-dom/reference-target/tentative/gethtml-serialization.html"];

    [Fact]
    public void Every_custom_elements_row_of_the_inventory_is_translated_or_waits()
    {
        string inventory = Path.Combine(TestPaths.TestData, "wpt", "shadow", "inventory.tsv");
        var rows = File.ReadAllLines(inventory).Skip(1).Select(l => l.Split('\t')).Where(c => c[2] == "custom-elements").Select(c => c[0]).ToList();
        Assert.Equal(30, rows.Count);
        var named = typeof(WptShadowPartPageTests).GetMethods().SelectMany(m => m.GetCustomAttributes(typeof(WptShadowAttribute), false).Cast<WptShadowAttribute>()).Select(a => a.Path).ToHashSet();
        foreach (string row in rows)
        {
            Assert.True(named.Contains(row) || WaitsForReferenceTarget.Contains(row), row + " is neither translated nor waiting");
        }

        Assert.Equal(29, rows.Count(named.Contains));
    }
}
