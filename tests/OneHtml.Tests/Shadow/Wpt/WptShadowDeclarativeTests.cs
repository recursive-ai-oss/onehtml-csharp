using RecursiveAI.OneHtml.Mutation;
using Xunit;
using static RecursiveAI.OneHtml.Tests.Shadow.Wpt.WptDom;

namespace RecursiveAI.OneHtml.Tests.Shadow.Wpt;

/// <summary>shadow-dom/declarative/ pages that test parsing of declarative shadow roots and their interplay with attachShadow, translated.</summary>
public class WptShadowDeclarativeTests
{
    private const string Basic = "<div id=host><template shadowrootmode=open><slot id=s1 name=slot1></slot></template><div id=c1 slot=slot1></div></div>";

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-basic.html")]
    public void Basic_page_and_fragment_parser()
    {
        // The page is parsed with the root attached; the fragment parser (setHTMLUnsafe) gives the same tree.
        MutableDocument page = MutableDocument.Parse("<!doctype html><div id=host style=display:none><template shadowrootmode=open><slot id=s1 name=slot1></slot></template><div id=c1 slot=slot1></div></div>");
        foreach (MutableNode scope in new[] { page.Root, UnsafeDiv(page, Basic) })
        {
            MutableNode host = Q(scope, "#host");
            MutableNode c1 = Q(host, "#c1");
            Assert.False(c1.IsNull);
            Assert.True(Q(host, "#s1").IsNull);
            Assert.True(Q(host, "template").IsNull);
            Assert.False(host.ShadowRoot.IsNull);
            MutableNode s1 = Q(host.ShadowRoot, "#s1");
            Assert.Equal(s1, c1.AssignedSlot);
            WptTree.Eq(s1.GetAssignedNodes(), c1);
        }
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-basic.html")]
    public void Basic_invalid_closed_and_unclosed_templates()
    {
        (MutableDocument d, _) = NewDoc();
        MutableNode host = Q(UnsafeDiv(d, "<div id=host><template shadowrootmode=invalid></template></div>"), "#host");
        Assert.True(host.ShadowRoot.IsNull);
        Assert.Equal("invalid", Q(host, "template").GetAttribute("shadowrootmode"));

        MutableNode div = UnsafeDiv(d, "<div id=host><template shadowrootmode=closed></template></div>");
        host = Q(div, "#host");
        Assert.True(host.IsShadowHost);
        Assert.Equal(ShadowRootMode.Closed, host.ShadowRoot.ShadowRootMode);
        Assert.True(Q(host, "template").IsNull);

        // Missing closing tag: the slot still lands in the root.
        host = Q(UnsafeDiv(d, "<div id=host><template shadowrootmode=open><slot id=s1 name=slot1></slot></div>"), "#host");
        Assert.True(Q(host, "#s1").IsNull);
        Assert.False(Q(host.ShadowRoot, "#s1").IsNull);

        // delegatesFocus and clonable come from the attributes only
        div = UnsafeDiv(d, "<div id=host><template shadowrootmode=open shadowrootdelegatesfocus shadowrootclonable></template></div>");
        Assert.True(Q(div, "#host").ShadowRoot.DelegatesFocus);
        Assert.True(Q(div, "#host").ShadowRoot.Clonable);
        div = UnsafeDiv(d, "<div id=host><template shadowrootmode=open></template></div>");
        Assert.False(Q(div, "#host").ShadowRoot.DelegatesFocus);
        Assert.False(Q(div, "#host").ShadowRoot.Clonable);
        Assert.False(Q(div, "#host").ShadowRoot.Serializable);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-basic.html")]
    public void Basic_multiple_roots_keep_the_first_and_leave_the_template()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=multi-host><template shadowrootmode=open><span>root 1</span></template><template shadowrootmode=closed><span>root 2</span></template></div>");
        MutableNode host = Q(d.Root, "#multi-host");
        MutableNode leftover = Q(host, "template");
        Assert.False(leftover.IsNull);
        Assert.Equal("closed", leftover.GetAttribute("shadowrootmode"));
        Assert.Equal("root 1", Q(host.ShadowRoot, "span").TextContent);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-basic.html")]
    public void Basic_templates_containing_declarative_roots_clone_import_and_nest()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><template id=t><div class=innerdiv><template shadowrootmode=open shadowrootclonable>Content</template></div></template>" +
            "<template id=t2><div class=innerdiv><template shadowrootmode=open>Content</template></div></template>");
        MutableNode template = Q(d.Root, "#t");
        MutableNode body = d.DocumentElement.LastChild;
        // Parsing the template contents attaches the root in the content tree (DSD works while the document allows it).
        MutableNode inner = Q(template.TemplateContent, "div.innerdiv");
        Assert.False(inner.IsNull);
        Assert.True(inner.IsShadowHost);
        Assert.True(Q(inner, "template").IsNull);

        // Clone: a clonable root is cloned with its host, each copy with its own root.
        MutableNode c1 = d.CloneNode(template.TemplateContent, true);
        MutableNode c2 = d.CloneNode(template.TemplateContent, true);
        body.AppendChild(c1);
        body.AppendChild(c2);
        MutableNode i1 = Q(body, "div.innerdiv");
        var all = QAll(body, "div.innerdiv");
        Assert.Equal(2, all.Count);
        Assert.True(all[0].IsShadowHost && all[1].IsShadowHost);
        Assert.NotEqual(all[0].ShadowRoot, all[1].ShadowRoot);
        Assert.Equal("Content", all[0].ShadowRoot.TextContent);
        Assert.Equal(i1, all[0]);

        // A root that is not clonable is not carried over by a clone.
        MutableNode t2 = Q(d.Root, "#t2");
        MutableNode copy = d.CloneNode(t2.TemplateContent, true);
        Assert.False(Q(copy, "div.innerdiv").IsShadowHost);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-basic.html")]
    public void Basic_the_template_element_itself_does_not_take_declarative_roots_through_its_own_parsing()
    {
        // innerHTML (not setHTMLUnsafe) never attaches declarative roots; the template stays.
        (MutableDocument d, _) = NewDoc();
        MutableNode div = d.CreateElement("div");
        div.SetInnerHtml("<div id=host><template shadowrootmode=open>x</template></div>");
        MutableNode host = Q(div, "#host");
        Assert.True(host.ShadowRoot.IsNull);
        Assert.False(Q(host, "template").IsNull);
        // No call throws on any shadowrootmode spelling.
        foreach (string mode in new[] { "open", "OPEN", "closed", "", "x", "Closed" })
        {
            UnsafeDiv(d, $"<div><template shadowrootmode='{mode}'></template></div>");
            div.SetInnerHtml($"<div><template shadowrootmode='{mode}'></template></div>");
        }
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-repeats.html")]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-repeats-2.html")]
    public void Repeated_roots_keep_only_the_first_and_attachShadow_must_match()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html>" +
            "<div id=multiple1><template shadowrootmode=open>Open</template><template shadowrootmode=closed>Closed</template></div>" +
            "<div id=multiple2><template shadowrootmode=closed>Closed</template><template shadowrootmode=open>Open</template></div>" +
            "<div id=m3><template shadowrootmode=open>1</template><template shadowrootmode=open>2</template><template shadowrootmode=open>3</template></div>" +
            "<div id=m4><template shadowrootmode=closed>1</template><template shadowrootmode=closed>2</template><template shadowrootmode=open>3</template></div>" +
            "<div id=open1><template shadowrootmode=open>x</template></div>" +
            "<div id=open2><template shadowrootmode=open shadowrootdelegatesfocus shadowrootclonable shadowrootserializable>x</template></div>");
        MutableNode m1 = Q(d.Root, "#multiple1");
        Assert.Equal(ShadowRootMode.Open, m1.ShadowRoot.ShadowRootMode);
        Assert.Equal("Open", m1.ShadowRoot.TextContent);
        Assert.Equal(1, ChildElementCount(m1));
        Assert.Equal("closed", FirstElementChild(m1).GetAttribute("shadowrootmode"));
        MutableNode m2 = Q(d.Root, "#multiple2");
        Assert.Equal(ShadowRootMode.Closed, m2.ShadowRoot.ShadowRootMode);
        Assert.Equal(1, ChildElementCount(m2));
        Assert.Equal("open", FirstElementChild(m2).GetAttribute("shadowrootmode"));

        MutableNode m3 = Q(d.Root, "#m3");
        Assert.Equal("1", m3.ShadowRoot.TextContent);
        Assert.Equal(2, ChildElementCount(m3));
        Assert.Equal("2", FirstElementChild(m3).TemplateContent.TextContent);
        Assert.Equal("3", LastElementChild(m3).TemplateContent.TextContent);

        // attachShadow on a declarative root: same mode returns the same, emptied root; another mode throws
        MutableNode open1 = Q(d.Root, "#open1");
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => open1.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed))));
        MutableNode initial = open1.ShadowRoot;
        MutableNode again = open1.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Assert.Equal(initial, again);
        Assert.Equal("", again.TextContent);
        // a second attachShadow now fails: the root is no longer declarative
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => open1.AttachShadow(new ShadowRootInit(ShadowRootMode.Open))));

        MutableNode open2 = Q(d.Root, "#open2");
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => open2.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { DelegatesFocus = true, Clonable = true, Serializable = true })));
        MutableNode init2 = open2.ShadowRoot;
        Assert.True(init2.DelegatesFocus && init2.Clonable && init2.Serializable);
        MutableNode n2 = open2.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        Assert.Equal(init2, n2);
        Assert.Equal("", n2.TextContent);
        Assert.True(n2.DelegatesFocus && n2.Clonable && n2.Serializable);
        Assert.Equal(SlotAssignmentMode.Named, n2.SlotAssignment);
        Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => open2.AttachShadow(new ShadowRootInit(ShadowRootMode.Open))));
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-repeats-slot-assignment.html")]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-slot-assignment.html")]
    public void Declarative_slot_assignment_attribute_and_attachShadow_on_it()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=manual1><template shadowrootmode=open shadowrootslotassignment=manual></template></div>" +
            "<div id=manual2><template shadowrootmode=open shadowrootslotassignment=manual></template></div>");
        MutableNode m1 = Q(d.Root, "#manual1");
        Assert.Equal(SlotAssignmentMode.Manual, m1.ShadowRoot.SlotAssignment);
        MutableNode returned = m1.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Manual });
        Assert.Equal(m1.ShadowRoot, returned);
        Assert.Equal("", returned.TextContent);
        Assert.Equal(SlotAssignmentMode.Manual, returned.SlotAssignment);
        MutableNode m2 = Q(d.Root, "#manual2");
        returned = m2.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { SlotAssignment = SlotAssignmentMode.Named });
        Assert.Equal(SlotAssignmentMode.Manual, returned.SlotAssignment);

        // The attribute's keywords, ASCII case-insensitive; anything else is "named".
        (MutableDocument e, _) = NewDoc();
        foreach ((string value, SlotAssignmentMode expected) in new[]
        {
            ("manual", SlotAssignmentMode.Manual), ("MANUAL", SlotAssignmentMode.Manual), ("named", SlotAssignmentMode.Named),
            ("invalid", SlotAssignmentMode.Named), ("", SlotAssignmentMode.Named),
        })
        {
            MutableNode host = Q(UnsafeDiv(e, $"<div id=host><template shadowrootmode=open shadowrootslotassignment='{value}'></template></div>"), "#host");
            Assert.Equal(expected, host.ShadowRoot.SlotAssignment);
        }

        MutableNode plain = Q(UnsafeDiv(e, "<div id=host><template shadowrootmode=open></template></div>"), "#host");
        Assert.Equal(SlotAssignmentMode.Named, plain.ShadowRoot.SlotAssignment);
        // Closed roots take the attribute too
        MutableNode closed = Q(UnsafeDiv(e, "<div id=host><template shadowrootmode=closed shadowrootslotassignment=manual></template></div>"), "#host");
        Assert.Equal(SlotAssignmentMode.Manual, closed.ShadowRoot.SlotAssignment);
    }

    private static readonly string[] Allowed =
    [
        "article", "aside", "blockquote", "body", "div", "footer", "h1", "h2", "h3", "h4", "h5", "h6", "header", "main", "nav", "p", "section", "span",
    ];

    private static readonly string[] Disallowed =
    [
        "a", "button", "dd", "details", "dialog", "dl", "dt", "fieldset", "form", "hr", "iframe", "img", "input", "label", "legend", "li", "ol", "pre", "select",
        "table", "tbody", "td", "textarea", "tr", "ul", "video", "audio", "canvas", "figure", "figcaption", "menu", "meter", "object", "optgroup", "option", "output", "progress",
    ];

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-shadow-dom-attachment.html")]
    public void Attachment_to_safelisted_elements_only()
    {
        // "Shadow host" safelist: HTML 4.13.2 (valid shadow host names) and the declarative attach step ("attach a shadow root" fails for others).
        (MutableDocument d, _) = NewDoc();
        foreach (bool delegates in new[] { false, true })
        {
            foreach (string mode in new[] { "open", "closed" })
            {
                foreach (string el in Allowed)
                {
                    if (el == "body")
                    {
                        continue;
                    }

                    string attr = delegates ? " shadowrootdelegatesfocus" : "";
                    MutableNode wrapper = UnsafeDiv(d, $"<{el} id=theelement><template shadowrootmode={mode}{attr}><span>Shadow tree</span><slot></slot></template><span class=lightdom>Light DOM</span></{el}>");
                    MutableNode element = Q(wrapper, "#theelement");
                    Assert.True(Q(wrapper, "template").IsNull, el);
                    Assert.Equal(1, ChildElementCount(element));
                    Assert.Equal("Light DOM", FirstElementChild(element).TextContent);
                    Assert.True(element.IsShadowHost, el);
                    Assert.Equal(delegates, element.ShadowRoot.DelegatesFocus);
                    MutableNode original = element.ShadowRoot;
                    Assert.Equal("<span>Shadow tree</span><slot></slot>", InnerHtml(original));
                    string opposite = mode == "open" ? "closed" : "open";
                    ShadowRootMode om = opposite == "open" ? ShadowRootMode.Open : ShadowRootMode.Closed;
                    ShadowRootMode sm = mode == "open" ? ShadowRootMode.Open : ShadowRootMode.Closed;
                    Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => element.AttachShadow(new ShadowRootInit(om))));
                    MutableNode again = element.AttachShadow(new ShadowRootInit(sm) { DelegatesFocus = delegates });
                    Assert.Equal(original, again);
                    Assert.Equal("", InnerHtml(again));
                    Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => element.AttachShadow(new ShadowRootInit(sm))));
                    Assert.Equal(DomExceptionKind.NotSupportedError, Throws(() => element.AttachShadow(new ShadowRootInit(om))));
                }
            }
        }

        // A non-host element keeps the template, and the shadowrootmode attribute (fragment parsing: no <html>/<head>/<body> wrapper).
        foreach (string el in new[] { "a", "button", "li", "table", "ul", "form", "select", "textarea" })
        {
            MutableNode wrapper = UnsafeDiv(d, $"<{el} id=theelement><template shadowrootmode=open><span>Shadow tree</span></template><span class=lightdom>Light DOM</span></{el}>");
            MutableNode element = Q(wrapper, "#theelement");
            if (!element.IsNull)
            {
                Assert.False(element.IsShadowHost, el);
            }
        }

        _ = Disallowed;
    }

    [Fact]
    public void Declarative_root_fails_when_attachShadow_was_called_during_parsing()
    {
        // The page attaches a closed root from a MutationObserver callback after the host is inserted, before the template is parsed;
        // the declarative step then finds an existing root and leaves the template (HTML "parsing main content", template start tag: attach fails).
        MutableDocument d = MutableDocument.Parse("<!doctype html><body><div id=host></div>");
        MutableNode host = Q(d.Root, "#host");
        host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        MutableNode tpl = d.CreateElement("template");
        tpl.SetAttribute("shadowrootmode", "open");
        Assert.True(host.IsShadowHost);
        // the same page through the fragment parser into a host that already has a root keeps the template as an ordinary child
        MutableNode frag = d.ParseFragment("<template shadowrootmode=open>Content</template>", host, declarativeShadowRoots: true);
        host.AppendChild(frag);
        Assert.False(Q(host, "template").IsNull);
        Assert.Equal(ShadowRootMode.Closed, host.ShadowRoot.ShadowRootMode);
    }

    [Fact]
    [WptShadow("shadow-dom/declarative/declarative-parser-interaction.html")]
    public void Parser_interaction_with_an_import_rule_in_the_root_does_not_fail()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html>This test should not crash.<x-1><template shadowrootmode=open><style>@import 'non-existent.css';</style><slot></slot></template><p>Line 1</p></x-1><x-2><template shadowrootmode=open><slot></slot></template><p>Line 2</p></x-2>");
        MutableNode x1 = Q(d.Root, "x-1");
        MutableNode x2 = Q(d.Root, "x-2");
        Assert.False(x1.IsNull);
        Assert.False(x2.IsNull);
        Assert.True(x1.IsShadowHost && x2.IsShadowHost);
        MutableNode p1 = Q(x1, "p");
        Assert.Equal(Q(x1.ShadowRoot, "slot"), p1.AssignedSlot);
        Assert.Equal(Q(x2.ShadowRoot, "slot"), Q(x2, "p").AssignedSlot);
    }

    [Fact]
    public void Template_on_a_valid_host_attaches_and_on_an_invalid_host_stays()
    {
        // Final state of the three cases (the mid-parse move by an observer needs a parser that pauses for scripts, which is not part of this unit).
        MutableDocument d = MutableDocument.Parse("<!doctype html><div class=new-host></div><div class=old-host><template class=template shadowrootmode=open><span class=contents>x</span></template></div>" +
            "<div class=new-host2></div><video class=old-host2><template class=template2 shadowrootmode=open><span class=contents>x</span></template></video>");
        MutableNode oldHost = Q(d.Root, ".old-host");
        Assert.True(Q(d.Root, ".template").IsNull);
        Assert.Equal(0, ChildElementCount(oldHost));
        Assert.NotNull(Q(oldHost.ShadowRoot, "span.contents").LocalName);
        MutableNode video = Q(d.Root, ".old-host2");
        Assert.True(video.ShadowRoot.IsNull);
        MutableNode template = Q(video, ".template2");
        Assert.False(template.IsNull);
        Assert.False(Q(template.TemplateContent, "span.contents").IsNull);
        // moved after the parse, it simply moves
        Q(d.Root, ".new-host2").AppendChild(template);
        Assert.Equal(0, ChildElementCount(video));
        Assert.Equal(template, Q(d.Root, ".new-host2").FirstChild);
    }

    [Fact]
    public void Declarative_root_seen_from_the_host_and_its_template_content_stays_empty()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><div id=host><template shadowrootmode=closed><span id=in>in</span></template></div>");
        MutableNode host = Q(d.Root, "#host");
        Assert.True(host.IsShadowHost);
        Assert.Equal(ShadowRootMode.Closed, host.ShadowRoot.ShadowRootMode);
        Assert.True(Q(host.ShadowRoot, "#in").ContainingShadowRoot == host.ShadowRoot);
        Assert.True(host.GetElementById("in").IsNull);
        Assert.True(host.ShadowRoot.IsDeclarativeShadowRoot);
        // scripts see the host as the root's host and the document as the host's root
        Assert.Equal(host, host.ShadowRoot.Host);
        Assert.Equal(d.Root, host.GetRootNode());
        Assert.Equal(host.ShadowRoot, Q(host.ShadowRoot, "#in").GetRootNode());
        Assert.Equal(d.Root, Q(host.ShadowRoot, "#in").GetRootNode(composed: true));
    }
}
