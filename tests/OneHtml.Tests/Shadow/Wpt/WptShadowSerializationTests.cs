using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static RecursiveAI.OneHtml.Tests.Shadow.Wpt.WptDom;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>shadow-dom/declarative/ serialization pages and the clone rules, translated.</summary>
public class WptShadowSerializationTests
{
    private static readonly string[] Safelisted =
    [
        "article", "aside", "blockquote", "div", "footer", "h1", "h2", "h3", "h4", "h5", "h6", "header", "main", "nav", "p", "section", "span",
    ];

    private static readonly string[] NotHosts = ["a", "b", "button", "em", "i", "li", "table", "td", "ul", "htmlunknown"];

    private static string Attrs(bool delegates, bool serializable, bool clonable) =>
        (delegates ? " shadowrootdelegatesfocus=\"\"" : "") + (serializable ? " shadowrootserializable=\"\"" : "") + (clonable ? " shadowrootclonable=\"\"" : "");

    [Fact]
    [WptShadow("shadow-dom/declarative/gethtml.html")]
    public void GetHtml_on_hosts_and_non_hosts()
    {
        (MutableDocument d, MutableNode body) = NewDoc();
        foreach (string el in Safelisted)
        {
            foreach (bool onRoot in new[] { false, true })
            {
                foreach (string light in new[] { "", "<span>light</span>" })
                {
                    foreach (bool declarative in new[] { false, true })
                    {
                        foreach (bool delegates in new[] { false, true })
                        {
                            foreach (bool clonable in new[] { false, true })
                            {
                                foreach (ShadowRootMode mode in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
                                {
                                    foreach (bool? serializable in new bool?[] { null, false, true })
                                    {
                                        foreach (bool emptyTree in new[] { false, true })
                                        {
                                            Case(d, body, el, onRoot, light, declarative, mode, delegates, serializable, clonable, emptyTree);
                                        }
                                    }
                                }
                            }
                        }
                    }
                }
            }
        }

        foreach (string el in NotHosts)
        {
            foreach (bool onRoot in new[] { false, true })
            {
                foreach (string light in new[] { "", "<span>light</span>" })
                {
                    MutableNode wrapper = Wrapper(d, body, onRoot);
                    MutableNode element = d.CreateElement(el);
                    wrapper.AppendChild(element);
                    MutableNode temp = d.CreateElement("div");
                    temp.SetInnerHtml(light);
                    while (!temp.FirstChild.IsNull)
                    {
                        element.AppendChild(temp.FirstChild);
                    }

                    Assert.Equal(wrapper.GetHtml(serializableShadowRoots: true), wrapper.GetHtml());
                    Assert.Equal($"<{el}>{light}</{el}>", wrapper.GetHtml());
                }
            }
        }
    }

    private static MutableNode Wrapper(MutableDocument d, MutableNode body, bool onRoot)
    {
        if (onRoot)
        {
            MutableNode host = d.CreateElement("div");
            body.AppendChild(host);
            return host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        }

        MutableNode w = d.CreateElement("div");
        body.AppendChild(w);
        return w;
    }

    private static void Case(MutableDocument d, MutableNode body, string el, bool onRoot, string light, bool declarative, ShadowRootMode mode,
        bool delegates, bool? serializable, bool clonable, bool emptyTree)
    {
        MutableNode wrapper = Wrapper(d, body, onRoot);
        string modeName = mode == ShadowRootMode.Open ? "open" : "closed";
        bool expectedSerializable = serializable == true;
        var init = new ShadowRootInit(mode) { DelegatesFocus = delegates, Clonable = clonable, Serializable = expectedSerializable };
        MutableNode shadow;
        if (declarative)
        {
            string attrs = (delegates ? " shadowrootdelegatesfocus" : "") + (expectedSerializable ? " shadowrootserializable" : "") + (clonable ? " shadowrootclonable" : "");
            wrapper.SetHtmlUnsafe($"<{el}>{light}<template shadowrootmode={modeName}{attrs}>");
            // the host's root is taken back with attachShadow, which returns the declarative root emptied
            shadow = FirstElementChild(wrapper).AttachShadow(init);
        }
        else
        {
            MutableNode element = d.CreateElement(el);
            wrapper.AppendChild(element);
            MutableNode temp = d.CreateElement("div");
            temp.SetInnerHtml(light);
            while (!temp.FirstChild.IsNull)
            {
                element.AppendChild(temp.FirstChild);
            }

            shadow = element.AttachShadow(init);
        }

        string shadowHtml = $"<template shadowrootmode=\"{modeName}\"{Attrs(delegates, expectedSerializable, clonable)}>" + (emptyTree ? "" : "<slot></slot>") + "</template>";
        string correct = $"<{el}>{shadowHtml}{light}</{el}>";
        Assert.Equal(mode, shadow.ShadowRootMode);
        Assert.Equal(delegates, shadow.DelegatesFocus);
        Assert.Equal(expectedSerializable, shadow.Serializable);
        Assert.Equal(clonable, shadow.Clonable);
        if (!emptyTree)
        {
            shadow.AppendChild(d.CreateElement("slot"));
        }

        string empty = $"<{el}>{light}</{el}>";
        string where = $"{el} root={onRoot} decl={declarative} mode={modeName} ser={serializable}";
        if (expectedSerializable)
        {
            Assert.Equal(correct, wrapper.GetHtml(serializableShadowRoots: true));
            Assert.Equal(shadowHtml + light, FirstElementChild(wrapper).GetHtml(serializableShadowRoots: true));
        }
        else
        {
            Assert.Equal(empty, wrapper.GetHtml(serializableShadowRoots: true));
        }

        // A root named in shadowRoots is serialized whatever its flag, and with serializableShadowRoots either way.
        var list = new List<MutableNode> { shadow };
        Assert.Equal(correct, wrapper.GetHtml(serializableShadowRoots: true, shadowRoots: list));
        Assert.Equal(correct, wrapper.GetHtml(serializableShadowRoots: false, shadowRoots: list));
        Assert.Equal(correct, wrapper.GetHtml(shadowRoots: list));
        Assert.True(wrapper.GetHtml() == empty, where);
        // innerHTML is the same as getHTML() with the default
        Assert.Equal(empty, wrapper.GetHtml(serializableShadowRoots: false));
        wrapper.RemoveFromParentOrHost(d);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/gethtml-ordering.html")]
    public void Declarative_serialization_does_not_depend_on_where_the_template_or_its_attributes_were()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=tests>" +
            "<div data-name=base><template shadowrootmode=open shadowrootdelegatesfocus shadowrootserializable shadowrootclonable><slot></slot></template><span class=content>Content 1</span><span class=content>Content 2</span></div>" +
            "<div data-name=pos><span class=content>Content 1</span><template shadowrootmode=open shadowrootdelegatesfocus shadowrootserializable shadowrootclonable><slot></slot></template><span class=content>Content 2</span></div>" +
            "<div data-name=attr><template shadowrootclonable shadowrootserializable shadowrootdelegatesfocus shadowrootmode=open><slot></slot></template><span class=content>Content 1</span><span class=content>Content 2</span></div>" +
            "<div data-name=both><span class=content>Content 1</span><span class=content>Content 2</span><template shadowrootclonable shadowrootserializable shadowrootdelegatesfocus shadowrootmode=open><slot></slot></template></div></div>");
        List<MutableNode> cases = QAll(Q(d.Root, "#tests"), "div");
        Assert.True(cases.Count > 1);
        string Serialize(MutableNode host) => host.GetHtml(shadowRoots: new[] { host.ShadowRoot });
        string correct = Serialize(cases[0]);
        Assert.Equal("<template shadowrootmode=\"open\" shadowrootdelegatesfocus=\"\" shadowrootserializable=\"\" shadowrootclonable=\"\"><slot></slot></template><span class=\"content\">Content 1</span><span class=\"content\">Content 2</span>", correct);
        for (int i = 1; i < cases.Count; i++)
        {
            Assert.Equal(correct, Serialize(cases[i]));
        }
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-serialization.html")]
    public void Serializable_root_contents_are_serialized_inside_the_template()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=a><template shadowrootmode=open shadowrootserializable><p>shadow content</p><slot>fallback</slot></template>light content</div>" +
            "<div id=b><template shadowrootmode=open shadowrootserializable><div><span>nested</span></div><ul><li>item</li></ul></template></div>");
        string a = Q(d.Root, "#a").GetHtml(serializableShadowRoots: true);
        Assert.Contains("<p>shadow content</p>", a);
        Assert.Contains("<slot>fallback</slot>", a);
        Assert.Contains("light content", a);
        string b = Q(d.Root, "#b").GetHtml(serializableShadowRoots: true);
        Assert.Contains("<div><span>nested</span></div>", b);
        Assert.Contains("<ul>", b);
        Assert.Contains("<li>item</li>", b);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-slot-assignment-serialization.html")]
    public void Slot_assignment_serializes_between_serializable_and_clonable_only_when_manual()
    {
        (MutableDocument d, _) = NewDoc();
        string Ser(string attrs)
        {
            MutableNode wrapper = d.CreateElement("div");
            wrapper.SetHtmlUnsafe($"<div id=host><template shadowrootmode=\"open\" {attrs}></template></div>");
            return Q(wrapper, "#host").GetHtml(serializableShadowRoots: true);
        }

        Assert.Equal("<template shadowrootmode=\"open\" shadowrootserializable=\"\" shadowrootslotassignment=\"manual\"></template>", Ser("shadowrootserializable shadowrootslotassignment=manual"));
        Assert.Equal("<template shadowrootmode=\"open\" shadowrootserializable=\"\"></template>", Ser("shadowrootserializable shadowrootslotassignment=named"));
        Assert.Equal("<template shadowrootmode=\"open\" shadowrootdelegatesfocus=\"\" shadowrootserializable=\"\" shadowrootslotassignment=\"manual\" shadowrootclonable=\"\"></template>",
            Ser("shadowrootdelegatesfocus shadowrootserializable shadowrootclonable shadowrootslotassignment=manual"));
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/innerhtml-on-ordinary-template.html")]
    [WptShadow("shadow-dom/declarative/innerhtml-before-closing-tag.html")]
    public void InnerHtml_replaces_root_content_and_leftover_template_content()
    {
        // The streaming parts of these pages (a script running before the template's end tag) need a pausing parser; the final states follow.
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=host><template shadowrootmode=open><span id=toreplace><span id=oldcontent>old</span></span></template></div>");
        MutableNode host = Q(d.Root, "#host");
        MutableNode replace = Q(host.ShadowRoot, "#toreplace");
        replace.SetInnerHtml("<span id=newcontent>This should be in &lt;div>'s shadow root</span>");
        Assert.False(Q(host.ShadowRoot, "#newcontent").IsNull);
        Assert.True(Q(host.ShadowRoot, "#oldcontent").IsNull);
        Assert.Equal(host.ShadowRoot, Q(host.ShadowRoot, "#newcontent").ContainingShadowRoot);

        // A host with an imperative root keeps the template; innerHTML on it fills its content, not its children.
        MutableDocument e = MutableDocument.Parse("<!doctype html><div id=h>");
        MutableNode h = Q(e.Root, "#h");
        h.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        h.SetHtmlUnsafe("<template id=ordinary shadowrootmode=open><span id=toreplace>x</span></template>");
        MutableNode t = Q(h, "#ordinary");
        Assert.False(t.IsNull);
        t.SetInnerHtml("<span id=replaced>This should replace template contents</span>");
        Assert.False(h.ShadowRoot.HasChildren());
        Assert.False(t.FirstChild.IsNull == false);
        Assert.False(Q(t.TemplateContent, "#replaced").IsNull);
        Assert.True(Q(t.TemplateContent, "#toreplace").IsNull);
    }

    [Fact]
    [WptShadow("shadow-dom/Node-prototype-cloneNode.html")]
    public void CloneNode_of_a_shadow_root_throws_and_clones_of_hosts_get_no_root()
    {
        (MutableDocument d, _) = NewDoc();
        foreach (ShadowRootMode mode in new[] { ShadowRootMode.Open, ShadowRootMode.Closed })
        {
            MutableNode element = d.CreateElement("div");
            MutableNode root = element.AttachShadow(new ShadowRootInit(mode));
            Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.CloneNode(root, false)));
            Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => d.CloneNode(root, true)));
            Assert.True(d.CloneNode(element, false).ShadowRoot.IsNull);
            Assert.True(d.CloneNode(element, true).ShadowRoot.IsNull);
            // the clone of a host can take a root of its own
            Assert.True(d.CloneNode(element, true).AttachShadow(new ShadowRootInit(mode)).IsShadowRoot);
        }
    }
}

internal static class WptNodeExtensions
{
    public static bool HasChildren(this MutableNode n) => !n.FirstChild.IsNull;

    public static void RemoveFromParentOrHost(this MutableNode wrapper, MutableDocument d)
    {
        MutableNode top = wrapper.IsShadowRoot ? wrapper.Host : wrapper;
        top.Remove();
    }
}
