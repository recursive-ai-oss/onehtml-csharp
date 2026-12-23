using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Tests.Events;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Shadow;

/// <summary>
/// Shadow DOM and custom element conformance: trusted slotchange, customized built-ins made by their own constructor, namespaced
/// attributeChanged, host-including ancestor checks across template contents, :focus on shadow hosts and cleared targets after dispatch.
/// </summary>
public class ConformanceAskTests
{
    // ---- 1. UA-fired events are trusted (DOM 2.2 "fire an event", 4.2.2.5 "signal a slot change") ----

    [Fact]
    public void Slotchange_is_trusted_and_the_other_events_the_library_fires_follow_their_cause()
    {
        MutableDocument d = EV.Doc("<div id=h><template shadowrootmode=open><slot id=s></slot></template></div>");
        MutableNode host = EV.In(d, "h"), slot = EV.In(d, "s");
        var trusted = new List<bool>();
        slot.AddEventListener("slotchange", e => trusted.Add(e.IsTrusted));
        host.AppendChild(d.CreateElement("span"));
        d.NotifyMutationObservers();
        Assert.Equal([true], trusted);

        // Focus events are made by the user agent.
        MutableDocument f = EV.Doc("<input id=a><input id=b>");
        var seen = new List<string>();
        foreach (string t in new[] { "focus", "blur", "focusin", "focusout" })
        {
            EV.In(f, "a").AddEventListener(t, e => seen.Add(t + ":" + e.IsTrusted));
        }

        Focus.FocusElement(EV.In(f, "a"));
        Focus.FocusElement(EV.In(f, "b"));
        Assert.Equal(["focus:True", "focusin:True", "blur:True", "focusout:True"], seen);

        // Click() is a script's call: untrusted, as the activation tests say.
        var click = new List<bool>();
        EV.In(f, "a").AddEventListener("click", e => click.Add(e.IsTrusted));
        EV.In(f, "a").Click();
        Assert.Equal([false], click);
    }

    // ---- 2. customized built-ins: custom-elements/builtin-coverage.html ----

    private sealed class BuiltinDef(string name, string extends) : CustomElementDefinition(name, extends)
    {
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    private static readonly string[] OptionalTags = ["datalist", "dialog", "slot"];

    public static IEnumerable<object[]> BuiltinTags()
    {
        string file = Path.Combine(TestPaths.TestData, "wpt", "custom-elements", "custom-elements", "builtin-coverage.html");
        foreach (Match m in Regex.Matches(File.ReadAllText(file), @"\{tag: '(\w+)', interface: '\w+'(?:, parsing: '(\w+)')?\}"))
        {
            yield return [m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : string.Empty];
        }

        foreach (string t in OptionalTags)
        {
            yield return [t, string.Empty];
        }
    }

    private static void AssertCustomizedClone(MutableDocument d, CustomElementDefinition def, MutableNode customized)
    {
        Assert.Same(def, d.CustomElements.GetDefinition(customized));
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(customized));
        MutableNode clone = customized.CloneNode();
        Assert.Same(def, d.CustomElements.GetDefinition(clone));
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(clone));
        Assert.Equal(def.Name, d.CustomElements.GetIsValue(clone));
    }

    [Theory, MemberData(nameof(BuiltinTags))] // builtin-coverage.html, every tag of the table (the page's three test() calls per tag)
    public void Customized_built_ins_keep_their_definition_through_new_create_element_parsing_and_clone(string tag, string parsing)
    {
        MutableDocument d = MutableDocument.Parse("<!DOCTYPE html><html is=\"my-html\"><head></head><body is=\"my-body\"><div id=\"container\"></div></body></html>");
        string name = "my-" + tag;
        var def = new BuiltinDef(name, tag);
        d.CustomElements.Define(def);

        // Operator 'new': the HTML element constructor with an empty construction stack.
        MutableNode made = d.CustomElements.ConstructHtmlElement(def);
        Assert.Equal(tag, made.LocalName);
        Assert.Equal(name, d.CustomElements.GetIsValue(made));
        AssertCustomizedClone(d, def, made);

        // document.createElement(tag, { is: name })
        AssertCustomizedClone(d, def, d.CreateElement(tag, ElementNamespace.Html, name));

        if (parsing == "document")
        {
            // The page's own <html is> and <body is>, upgraded when the definition arrived.
            MutableNode el = tag == "html" ? d.DocumentElement : d.DocumentElement.LastChild;
            Assert.Equal(tag, el.LocalName);
            AssertCustomizedClone(d, def, el);
            return;
        }

        MutableNode container = EV.In(d, "container");
        container.SetInnerHtml(parsing == "table" ? $"<table><{tag} is=\"{name}\" id=\"{name}\">" : $"<{tag} is=\"{name}\" id=\"{name}\">");
        d.Commit();
        AssertCustomizedClone(d, def, EV.In(d, name));
    }

    // ---- 3. attributeChanged carries the namespace URI ----

    private sealed class NsDef : CustomElementDefinition
    {
        public NsDef()
            : base("ns-el")
        {
        }

        public List<(string Local, string? Old, string? New, string? Uri)> Log { get; } = [];
        public List<(string Local, AttributeNamespace Ns)> Legacy { get; } = [];
        public override IReadOnlyCollection<string> ObservedAttributes => ["foo", "href"];
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.AttributeChanged;
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

        public override void AttributeChangedNs(MutableNode element, string localName, string? oldValue, string? newValue, string? namespaceUri)
        {
            Log.Add((localName, oldValue, newValue, namespaceUri));
            base.AttributeChangedNs(element, localName, oldValue, newValue, namespaceUri);
        }

        public override void AttributeChanged(MutableNode element, string localName, string? oldValue, string? newValue, AttributeNamespace ns) =>
            Legacy.Add((localName, ns));
    }

    [Fact]
    public void Attribute_changed_gets_any_namespace_as_a_string_and_the_enum_still_works()
    {
        MutableDocument d = EV.Doc(string.Empty);
        var def = new NsDef();
        d.CustomElements.Define(def);
        MutableNode el = d.CreateElement("ns-el");
        d.DocumentElement.LastChild.AppendChild(el);
        el.SetAttribute("foo", "plain");
        el.SetAttributeNS("urn:example:other", "x:foo", "one");
        el.SetAttributeNS("http://www.w3.org/1999/xlink", "xlink:href", "u");
        el.SetAttributeNS("urn:example:other", "x:foo", "two");
        el.RemoveAttributeNS("urn:example:other", "foo");
        Assert.Equal(
            [
                ("foo", null, "plain", null),
                ("foo", null, "one", "urn:example:other"),
                ("href", null, "u", "http://www.w3.org/1999/xlink"),
                ("foo", "one", "two", "urn:example:other"),
                ("foo", "two", null, "urn:example:other"),
            ],
            def.Log);
        Assert.Equal(
            [("foo", AttributeNamespace.None), ("foo", AttributeNamespace.Other), ("href", AttributeNamespace.XLink), ("foo", AttributeNamespace.Other), ("foo", AttributeNamespace.Other)],
            def.Legacy);
    }

    [Fact]
    public void Attribute_changed_for_parser_made_namespaced_attributes_and_upgrades_carries_the_uri()
    {
        MutableDocument d = EV.Doc("<svg><a id=l xlink:href=\"#a\"></a></svg><ns-el id=e foo=1></ns-el>");
        var def = new NsDef();
        d.CustomElements.Define(def);
        Assert.Equal([("foo", null, "1", null)], def.Log);
    }

    // ---- 4. host-including ancestors across template contents: template-content-hierarcy.html ----

    private static void Throws(Action a) => Assert.Equal(DomExceptionKind.HierarchyRequest, Assert.Throws<DomException>(a).Kind);

    [Fact]
    public void Template_content_refuses_its_host_and_the_hosts_ancestors()
    {
        MutableDocument d = EV.Doc("<div id=parent>\n<template id=tmpl><span>Happy Templating!</span></template>\n</div>");
        MutableNode parent = EV.In(d, "parent"), tmpl = EV.In(d, "tmpl");
        MutableNode content = tmpl.TemplateContent;
        MutableNode span = content.FirstChild;
        Throws(() => content.AppendChild(parent));
        Throws(() => content.AppendChild(tmpl));
        Throws(() => span.AppendChild(parent));
        Throws(() => span.AppendChild(tmpl));
        Throws(() => content.InsertBefore(tmpl, span));
        Throws(() => content.ReplaceChildren([parent]));
        Throws(() => content.ReplaceChild(tmpl, span));
        Assert.Equal("Happy Templating!", span.TextContent);
    }

    [Fact]
    public void Template_content_refuses_an_ancestor_across_two_template_boundaries()
    {
        MutableDocument d = EV.Doc(string.Empty);
        MutableNode outer = d.CreateElement("template"), inner = d.CreateElement("template");
        MutableNode div = d.CreateElement("div"), span = d.CreateElement("span");
        outer.TemplateContent.AppendChild(inner);
        inner.TemplateContent.AppendChild(div);
        div.AppendChild(span);
        Throws(() => inner.TemplateContent.AppendChild(outer));
        Throws(() => span.AppendChild(outer));
        Throws(() => span.AppendChild(inner));
        MutableNode p = d.CreateElement("p");
        inner.TemplateContent.AppendChild(p);
        Assert.Equal("p", inner.TemplateContent.LastChild.LocalName);
    }

    // ---- 5. :focus on a shadow host: shadow-dom/focus/focus-pseudo-matches-on-shadow-host.html and the host pages ----

    [Theory, InlineData(false), InlineData(true)]
    public void A_host_matches_focus_while_something_in_its_shadow_tree_is_focused(bool delegatesFocus)
    {
        string dsd = "<template shadowrootmode=open" + (delegatesFocus ? " shadowrootdelegatesfocus" : string.Empty) + ">";
        MutableDocument d = EV.Doc("<input id=outside><div id=h>" + dsd + "<input id=in></template></div>");
        MutableNode host = EV.In(d, "h"), inner = EV.In(d, "in"), outside = EV.In(d, "outside");
        Assert.False(host.Matches(":focus"));
        Assert.True(Focus.FocusElement(inner));
        Assert.True(inner.Matches(":focus"));
        Assert.True(host.Matches(":focus"));
        Assert.True(Focus.FocusElement(outside));
        Assert.False(host.Matches(":focus"));
        Assert.False(inner.Matches(":focus"));
    }

    [Theory, InlineData(false), InlineData(true)]
    public void A_host_does_not_match_focus_for_a_slotted_element(bool delegatesFocus)
    {
        string dsd = "<template shadowrootmode=open" + (delegatesFocus ? " shadowrootdelegatesfocus" : string.Empty) + "><slot></slot></template>";
        MutableDocument d = EV.Doc("<div id=h>" + dsd + "<input id=slotted></div>");
        MutableNode host = EV.In(d, "h"), slotted = EV.In(d, "slotted");
        Assert.True(Focus.FocusElement(slotted));
        Assert.True(slotted.Matches(":focus"));
        Assert.False(host.Matches(":focus"));
    }

    [Theory, InlineData(false, false), InlineData(false, true), InlineData(true, false), InlineData(true, true)] // focus-selector-delegatesFocus.html, nested hosts
    public void Nested_hosts_all_match_focus_and_lose_it_together(bool outerDelegates, bool innerDelegates)
    {
        string inner = "<div id=nested><template shadowrootmode=open" + (innerDelegates ? " shadowrootdelegatesfocus" : string.Empty) + "><input id=in></template></div>";
        string outer = "<div id=h><template shadowrootmode=open" + (outerDelegates ? " shadowrootdelegatesfocus" : string.Empty) + ">" + inner + "</template></div>";
        MutableDocument d = EV.Doc("<input id=outside>" + outer);
        MutableNode host = EV.In(d, "h"), nested = EV.In(d, "nested"), leaf = EV.In(d, "in"), outside = EV.In(d, "outside");
        Assert.True(Focus.FocusElement(leaf));
        Assert.True(leaf.Matches(":focus") && nested.Matches(":focus") && host.Matches(":focus"));
        Assert.True(Focus.FocusElement(outside));
        Assert.False(leaf.Matches(":focus") || nested.Matches(":focus") || host.Matches(":focus"));
        Assert.True(outside.Matches(":focus"));
    }

    [Fact]
    public void Focus_rules_on_a_host_restyle_when_focus_moves_in_and_out()
    {
        const string html = "<style>#h { color: rgb(1, 2, 3) } #h:focus { color: rgb(4, 5, 6) } #h:focus-within { background-color: rgb(7, 8, 9) }</style><input id=outside><div id=h><template shadowrootmode=open><input id=in></template></div>";
        Document doc = Document.Parse(html);
        Node host = doc.GetElementById("h");
        Node leaf = host.ShadowRoot.FirstElementChild;
        Node outside = doc.GetElementById("outside");
        DocumentStyles start = DocumentStyles.Create(doc);
        Assert.Equal("rgb(1, 2, 3)", start.GetStyle(host).GetPropertyValue("color"));

        StyleContext inside = StyleContext.Default.WithFocus(leaf);
        DocumentStyles overlay = start.WithContext(inside);
        DocumentStyles full = DocumentStyles.Create(doc, inside);
        Assert.Equal("rgb(4, 5, 6)", overlay.GetStyle(host).GetPropertyValue("color"));
        Assert.Equal("rgb(7, 8, 9)", overlay.GetStyle(host).GetPropertyValue("background-color"));
        foreach (Node e in doc.Root.DescendantElements)
        {
            Assert.Null(overlay.GetStyle(e).FirstComputedDifference(full.GetStyle(e)));
        }

        // The live styles follow focus into the shadow tree, to another element and out again, and stay equal to a fresh computation.
        LiveDocumentStyles live = LiveDocumentStyles.Create(start);
        foreach (Node focus in new[] { leaf, outside, leaf, default })
        {
            live.ApplyState(ElementStateChange.Focus(focus));
            DocumentStyles fresh = DocumentStyles.Create(doc, live.GetContext());
            foreach (Node e in doc.Root.DescendantElements)
            {
                Assert.Null(live.GetStyle(e).FirstComputedDifference(fresh.GetStyle(e)));
            }

            Assert.Equal(focus.Equals(leaf) ? "rgb(4, 5, 6)" : "rgb(1, 2, 3)", live.GetStyle(host).GetPropertyValue("color"));
        }
    }


    // ---- 6. clear targets after dispatch (DOM 2.9) ----

    // "clearTargets" looks at the last path item that has a shadow-adjusted target, which is the target as the outermost listener sees it.
    // A composed event ends in the light tree as the host, so nothing is cleared; an event that stays inside a shadow tree is cleared.
    [Fact]
    public void Targets_are_cleared_after_dispatch_when_the_event_ends_in_a_shadow_tree()
    {
        MutableDocument d = EV.Doc("<div id=outside></div><div id=h><template shadowrootmode=open><b id=in></b><i id=in3></i></template></div><div id=h2><template shadowrootmode=open><i id=in2></i></template></div>");
        MutableNode outside = EV.In(d, "outside"), inner = EV.In(d, "in"), sibling = EV.In(d, "in3"), inner2 = EV.In(d, "in2"), host = EV.In(d, "h");

        var e1 = new MouseEvent("x", bubbles: true) { RelatedTarget = outside };
        inner.DispatchEvent(e1);
        Assert.True(e1.Target.IsNull);
        Assert.True(e1.RelatedTarget.IsNull);

        var e2 = new FocusEvent("x", bubbles: true) { RelatedTarget = sibling };
        inner.DispatchEvent(e2);
        Assert.True(e2.Target.IsNull);
        Assert.True(e2.RelatedTarget.IsNull);

        // Composed: the target is the host after dispatch, and the related target keeps its retargeted value.
        var e3 = new MouseEvent("x", bubbles: true, composed: true) { RelatedTarget = outside };
        inner.DispatchEvent(e3);
        Assert.Equal(host, e3.Target.Node);
        Assert.Equal(outside, e3.RelatedTarget.Node);

        // Touch targets: all are cleared when one of them is still in a shadow tree, none otherwise.
        var inside = new TouchEvent("x", bubbles: true)
        {
            Touches = [new TouchPoint { Identifier = 1, Target = sibling }],
            TargetTouches = [new TouchPoint { Identifier = 2, Target = outside }],
            ChangedTouches = [new TouchPoint { Identifier = 3, Target = inner }],
        };
        inner.DispatchEvent(inside);
        Assert.True(inside.Target.IsNull);
        Assert.True(inside.Touches[0].Target.IsNull);
        Assert.True(inside.TargetTouches[0].Target.IsNull);
        Assert.True(inside.ChangedTouches[0].Target.IsNull);

        var composed = new TouchEvent("x", bubbles: true, composed: true)
        {
            Touches = [new TouchPoint { Identifier = 1, Target = inner2 }],
            TargetTouches = [new TouchPoint { Identifier = 2, Target = outside }],
        };
        inner.DispatchEvent(composed);
        Assert.Equal(host, composed.Target.Node);
        Assert.Equal(EV.In(d, "h2"), composed.Touches[0].Target.Node);
        Assert.Equal(outside, composed.TargetTouches[0].Target.Node);
    }

    [Fact]
    public void A_listener_sees_the_targets_during_dispatch_and_a_reset_event_starts_clean()
    {
        MutableDocument d = EV.Doc("<div id=outside></div><div id=h><template shadowrootmode=open><b id=in></b></template></div>");
        MutableNode outside = EV.In(d, "outside"), inner = EV.In(d, "in");
        var seen = new List<string>();
        EV.RootOf(d, "h").AddEventListener("x", e => seen.Add(EV.Name(e.Target) + ">" + EV.Name(e.RelatedTarget)));
        var e = new MouseEvent("x", bubbles: true) { RelatedTarget = outside };
        inner.DispatchEvent(e);
        Assert.Equal(["in>outside"], seen);
        Assert.True(e.Target.IsNull && e.RelatedTarget.IsNull);

        e.Reset("x", bubbles: true, cancelable: false, composed: true);
        outside.DispatchEvent(e);
        Assert.Equal(outside, e.Target.Node);
    }
}
