using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// The custom element registry of a document (DOM 4.5 Document, HTML 4.13.4): null for a document made without a browsing context, the global
/// registry for a window's document, a scoped registry after <c>initialize(document)</c>. Translated from <c>scoped-registry-initialize.html</c>,
/// <c>Document-customElementRegistry.html</c> and the null and scoped target halves of <c>adoption.window.js</c> and
/// <c>Document-importNode-cross-document.window.js</c> (pin ffc4686d).
/// </summary>
public class ScopedRegistryDocumentTests
{
    public enum Target { Global, Null, Scoped }

    public enum Made { Empty, Html, Xhtml, Parsed }

    private static MutableDocument Window() => MutableDocument.Parse("<!doctype html><html><head></head><body></body></html>");

    private static MutableDocument MakeDocument(Made kind) => kind switch
    {
        Made.Empty => MutableDocument.CreateEmpty(),
        Made.Html => MutableDocument.CreateHtmlDocument(),
        Made.Xhtml => MutableDocument.ImplementationCreateDocument("http://www.w3.org/1999/xhtml", "html"),
        _ => MutableDocument.ParseFromString("<!doctype html><title>t</title><p>x", "text/html"),
    };

    private static MutableDocument MakeTarget(Target t, out CustomElementRegistry? documentRegistry)
    {
        documentRegistry = null;
        if (t == Target.Global)
        {
            return Window();
        }

        MutableDocument d = MutableDocument.CreateHtmlDocument();
        if (t == Target.Scoped)
        {
            documentRegistry = d.CreateScopedCustomElementRegistry();
            documentRegistry.Initialize(d.Root);
        }

        return d;
    }

    private static MutableNode Body(MutableDocument d) => d.DocumentElement.IsNull ? default : d.DocumentElement.LastChild;

    // ---- Document-customElementRegistry.html ----

    [Fact]
    public void A_windows_document_has_the_global_registry_and_a_document_made_without_a_context_has_none()
    {
        MutableDocument w = Window();
        Assert.Same(w.CustomElements, w.Root.CustomElementRegistry);
        Assert.Null(MutableDocument.CreateHtmlDocument("foo").Root.CustomElementRegistry);
        foreach (Made kind in Enum.GetValues<Made>())
        {
            Assert.Null(MakeDocument(kind).Root.CustomElementRegistry);
        }
    }

    [Fact]
    public void A_clone_of_a_document_has_a_null_registry_and_keeps_scoped_ones_of_its_elements()
    {
        MutableDocument w = Window();
        CustomElementRegistry scoped = w.CreateScopedCustomElementRegistry();
        Body(w).AppendChild(w.CreateElement("div", ElementNamespace.Html, null, scoped));
        Body(w).AppendChild(w.CreateElement("p"));
        MutableDocument copy = w.CloneDocument(true);
        Assert.Null(copy.Root.CustomElementRegistry);
        MutableNode body = Body(copy);
        Assert.Same(scoped, body.FirstChild.CustomElementRegistry);
        Assert.Null(body.LastChild.CustomElementRegistry);
    }

    // ---- scoped-registry-initialize.html ----

    private static MutableNode AddElement(MutableDocument d)
    {
        MutableNode e = d.CreateElement("b-c");
        MutableNode parent = Body(d);
        if (parent.IsNull)
        {
            parent = d.DocumentElement;
        }

        if (parent.IsNull)
        {
            parent = d.Root;
        }

        return parent.AppendChild(e);
    }

    [Theory]
    [InlineData(Made.Empty)]
    [InlineData(Made.Html)]
    [InlineData(Made.Xhtml)]
    public void Elements_of_a_document_without_a_context_have_a_null_registry_until_initialized(Made kind)
    {
        foreach (string name in new[] { "a-b", "foo" })
        {
            Assert.Null(MakeDocument(kind).CreateElement(name).CustomElementRegistry);
        }

        // initialize(element) gives it the registry
        foreach (string name in new[] { "a-b", "foo" })
        {
            MutableDocument d = MakeDocument(kind);
            CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
            MutableNode e = d.CreateElement(name);
            registry.Initialize(e);
            Assert.Same(registry, e.CustomElementRegistry);
        }

        // an explicit scoped registry
        {
            MutableDocument d = MakeDocument(kind);
            CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
            MutableNode e = d.CreateElement("a-b", ElementNamespace.Html, null, registry);
            registry.Initialize(e);
            Assert.Same(registry, e.CustomElementRegistry);
            Assert.Same(registry, d.CreateElement("foo", ElementNamespace.Html, null, registry).CustomElementRegistry);
        }

        // connected to the document
        Assert.Null(AddElement(MakeDocument(kind)).CustomElementRegistry);

        // initialize(document)
        {
            MutableDocument d = MakeDocument(kind);
            MutableNode e = AddElement(d);
            MutableNode detached = d.CreateElement("x-y");
            CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
            registry.Initialize(d.Root);
            Assert.Same(registry, d.Root.CustomElementRegistry);
            Assert.Same(registry, e.CustomElementRegistry);
            Assert.Null(detached.CustomElementRegistry); // not a descendant of the document: initialize does not reach it
            Assert.Same(registry, d.CreateElement("p").CustomElementRegistry);
            e.SetInnerHtml("<a-b></a-b>");
            Assert.Same(registry, e.FirstChild.CustomElementRegistry);
        }
    }

    [Fact]
    public void A_global_registry_cannot_be_used_with_a_document_that_has_none()
    {
        MutableDocument w = Window();
        MutableDocument d = MutableDocument.CreateHtmlDocument();
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => d.CustomElements.Initialize(d.DocumentElement)).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => d.CreateElement("a-b", ElementNamespace.Html, null, d.CustomElements)).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => d.ImportNode(d.CreateElement("p"), false, d.CustomElements)).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => d.DocumentElement.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { CustomElementRegistry = d.CustomElements, CustomElementRegistryIsSet = true })).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => w.CustomElements.Initialize(w.Root)).Kind);
        w.CustomElements.Initialize(w.DocumentElement);
    }

    [Fact]
    public void Definitions_in_the_global_registry_do_not_reach_a_document_without_a_registry()
    {
        MutableDocument d = MutableDocument.CreateHtmlDocument();
        MutableNode e = Body(d).AppendChild(d.CreateElement("a-b"));
        d.CustomElements.Define(new Def("a-b"));
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(e));
        Assert.Null(e.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(d.CreateElement("a-b")));
    }

    private sealed class Def(string name) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    [Fact]
    public void A_document_registry_defined_after_initialize_upgrades_its_elements()
    {
        MutableDocument d = MutableDocument.CreateHtmlDocument();
        MutableNode e = Body(d).AppendChild(d.CreateElement("a-b"));
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Initialize(d.Root);
        registry.Define(new Def("a-b"));
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(e));
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(d.CreateElement("a-b")));
    }

    [Fact]
    public void Parsed_markup_in_a_document_without_a_registry_has_null_registries()
    {
        MutableDocument d = MutableDocument.ParseFromString("<body><a-b id=x><p id=y></p></a-b><div id=h><template shadowrootmode=open><i id=z></i></template></div>", "text/html", true);
        Assert.Null(d.Root.CustomElementRegistry);
        Assert.Null(d.Root.GetElementById("x").CustomElementRegistry);
        Assert.Null(d.Root.GetElementById("y").CustomElementRegistry);
        MutableNode root = d.Root.GetElementById("h").ShadowRoot;
        Assert.Null(root.CustomElementRegistry);
        Assert.Null(root.FirstChild.CustomElementRegistry);
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Initialize(d.Root);
        Assert.Same(registry, d.Root.GetElementById("x").CustomElementRegistry);
        Assert.Null(root.CustomElementRegistry); // a shadow root is not a descendant of the document
        registry.Initialize(root);
        Assert.Same(registry, root.FirstChild.CustomElementRegistry);
    }

    // ---- pseudo-class-defined.window.js (the tests that use new Document()) ----

    [Fact]
    public void Defined_in_a_document_without_a_registry_follows_initialize()
    {
        MutableDocument other = MutableDocument.CreateEmpty();
        MutableNode blah = other.CreateElement("blah");
        Assert.True(other.CustomElements.IsDefined(blah)); // "uncustomized" :defined does not care about the registry
        CustomElementRegistry registry = other.CreateScopedCustomElementRegistry();
        registry.Initialize(blah);
        Assert.Same(registry, blah.CustomElementRegistry);
        Assert.True(other.CustomElements.IsDefined(blah));

        MutableDocument second = MutableDocument.CreateEmpty();
        MutableNode custom = second.CreateElementNS("http://www.w3.org/1999/xhtml", "sw-r2d2");
        Assert.False(second.CustomElements.IsDefined(custom));
        CustomElementRegistry scoped = second.CreateScopedCustomElementRegistry();
        scoped.Define(new Def("sw-r2d2"));
        scoped.Initialize(custom);
        Assert.True(second.CustomElements.IsDefined(custom));
        Assert.Equal(CustomElementState.Custom, second.CustomElements.GetState(custom));
    }

    // ---- CustomElementRegistry-initialize.html (the tests with new Document()) ----

    [Fact]
    public void Initialize_works_on_a_document_without_a_registry_and_a_global_registry_cannot()
    {
        MutableDocument window = Window();
        MutableDocument doc = MutableDocument.CreateEmpty();
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => window.CustomElements.Initialize(doc.Root)).Kind);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => doc.CustomElements.Initialize(doc.Root)).Kind);
        Assert.Null(doc.Root.CustomElementRegistry);
        CustomElementRegistry registry = doc.CreateScopedCustomElementRegistry();
        registry.Initialize(doc.Root);
        Assert.Same(registry, doc.Root.CustomElementRegistry);
        Assert.Equal(DomExceptionKind.NotSupportedError, Assert.Throws<DomException>(() => doc.CustomElements.Initialize(doc.Root)).Kind);
        // A second registry changes nothing: the document's registry is set once.
        CustomElementRegistry other = doc.CreateScopedCustomElementRegistry();
        other.Initialize(doc.Root);
        Assert.Same(registry, doc.Root.CustomElementRegistry);
    }

    [Fact]
    public void Initialize_works_on_a_fragment_of_a_document_without_a_registry()
    {
        MutableDocument doc = MutableDocument.CreateEmpty();
        MutableNode df = doc.CreateDocumentFragment();
        MutableNode dummy = df.AppendChild(doc.CreateElement("dummy"));
        Assert.Null(dummy.CustomElementRegistry);
        Assert.Null(df.CustomElementRegistry);
        CustomElementRegistry registry = doc.CreateScopedCustomElementRegistry();
        registry.Initialize(df);
        Assert.Same(registry, dummy.CustomElementRegistry);
        Assert.Null(df.CustomElementRegistry);
        Assert.Null(doc.Root.CustomElementRegistry);
    }

    // ---- Document-createElement.html: a non-HTML document ----

    [Fact]
    public void CreateElement_in_a_non_HTML_document_handles_registries()
    {
        MutableDocument doc = MutableDocument.CreateEmpty();
        CustomElementRegistry scoped = doc.CreateScopedCustomElementRegistry();
        scoped.Define(new Def("a-b"));
        MutableNode time = doc.CreateElement("time", ElementNamespace.Html, null, scoped);
        Assert.Same(scoped, time.CustomElementRegistry);
        MutableNode ab = doc.CreateElement("a-b", ElementNamespace.Html, null, scoped);
        Assert.Same(scoped, ab.CustomElementRegistry);
    }

    // ---- Document-importNode.html ----

    [Fact]
    public void ImportNode_uses_the_given_registry_when_the_elements_has_a_null_one()
    {
        MutableDocument main = Window();
        CustomElementRegistry scoped = main.CreateScopedCustomElementRegistry();
        scoped.Define(new Def("some-element"));
        MutableNode fromNull = MutableDocument.CreateHtmlDocument().CreateElement("some-element");
        Assert.Null(fromNull.CustomElementRegistry);
        MutableNode clone = main.ImportNode(fromNull, false, scoped);
        Assert.Same(scoped, clone.CustomElementRegistry);
        main.CustomElements.ProcessBackupElementQueue();
        Assert.Equal(CustomElementState.Custom, main.CustomElements.GetState(clone));
    }

    // ---- scoped-registry-append.html ----

    [Fact]
    public void A_node_from_a_document_without_a_registry_gets_the_global_registry_and_is_upgraded_in_a_window_document()
    {
        MutableDocument main = Window();
        main.CustomElements.Define(new Def("a-b"));
        MutableNode e = MutableDocument.CreateHtmlDocument().CreateElement("a-b");
        Assert.Null(e.CustomElementRegistry);
        e = Body(main).AppendChild(e);
        Assert.Same(main.CustomElements, e.CustomElementRegistry);
        Assert.Equal(CustomElementState.Custom, main.CustomElements.GetState(e));
    }

    [Fact]
    public void Elements_made_in_each_kind_of_document_without_a_browsing_context_have_a_null_registry()
    {
        foreach (Made kind in Enum.GetValues<Made>())
        {
            Assert.Null(MakeDocument(kind).CreateElement("a-b").CustomElementRegistry);
        }
    }

    // ---- template.window.js: serializing roots in documents with a null or scoped registry ----

    private const string SerializableRoot = "<span><template shadowrootmode=open shadowrootcustomelementregistry shadowrootserializable></template></span>";

    [Fact]
    public void Serializing_roots_in_a_document_without_a_registry()
    {
        MutableDocument d = MutableDocument.CreateHtmlDocument();
        MutableNode div = d.CreateElement("div");
        Assert.Null(div.CustomElementRegistry);
        div.SetHtmlUnsafe(SerializableRoot);
        Assert.Null(div.FirstChild.ShadowRoot.CustomElementRegistry);
        Assert.Equal("<span><template shadowrootmode=\"open\" shadowrootserializable=\"\"></template></span>", div.GetHtml(true));

        MutableDocument d2 = MutableDocument.CreateHtmlDocument();
        MutableNode div2 = d2.CreateElement("div");
        div2.SetHtmlUnsafe(SerializableRoot);
        CustomElementRegistry registry = d2.CreateScopedCustomElementRegistry();
        registry.Initialize(div2.FirstChild.ShadowRoot);
        Assert.Same(registry, div2.FirstChild.ShadowRoot.CustomElementRegistry);
        Assert.Equal("<span><template shadowrootmode=\"open\" shadowrootserializable=\"\" shadowrootcustomelementregistry=\"\"></template></span>", div2.GetHtml(true));
    }

    [Fact]
    public void Serializing_roots_in_a_document_with_a_scoped_registry()
    {
        foreach (bool nullRoot in new[] { true, false })
        {
            MutableDocument d = MutableDocument.CreateHtmlDocument();
            CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
            registry.Initialize(d.Root);
            MutableNode host = d.CreateElement("div");
            Assert.Same(registry, host.CustomElementRegistry);
            MutableNode shadow = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { Serializable = true, CustomElementRegistry = nullRoot ? null : registry, CustomElementRegistryIsSet = true });
            Assert.True(ReferenceEquals(nullRoot ? null : registry, shadow.CustomElementRegistry));
            Assert.Equal("<template shadowrootmode=\"closed\" shadowrootserializable=\"\" shadowrootcustomelementregistry=\"\"></template>", host.GetHtml(true));
        }

        // A root with the document's default registry in a scoped document: neither null nor global, so the attribute is written.
        MutableDocument d3 = MutableDocument.CreateHtmlDocument();
        d3.CreateScopedCustomElementRegistry().Initialize(d3.Root);
        MutableNode host3 = d3.CreateElement("div");
        host3.AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { Serializable = true });
        Assert.Equal("<template shadowrootmode=\"open\" shadowrootserializable=\"\" shadowrootcustomelementregistry=\"\"></template>", host3.GetHtml(true));
    }

    // ---- scoped-registry-initialize-upgrades.html: the three document variants ----

    [Theory]
    [InlineData(Made.Empty)]
    [InlineData(Made.Html)]
    [InlineData(Made.Xhtml)]
    public void Initialize_upgrades_in_every_kind_of_document_without_a_registry(Made kind)
    {
        const string Html = "http://www.w3.org/1999/xhtml";

        // the element given
        MutableDocument d1 = MakeDocument(kind);
        MutableNode single = d1.CreateElement("a-b");
        CustomElementRegistry r1 = d1.CreateScopedCustomElementRegistry();
        r1.Define(new Def("a-b"));
        Assert.Null(single.CustomElementRegistry);
        r1.Initialize(single);
        Assert.Same(r1, single.CustomElementRegistry);
        Assert.Equal(CustomElementState.Custom, d1.CustomElements.GetState(single));

        // elements in tree order
        MutableDocument d2 = MakeDocument(kind);
        MutableNode container = d2.CreateElementNS(Html, "div");
        container.SetInnerHtml("<a-b id=ab1></a-b><a-b id=ab2></a-b>");
        MutableNode first = container.FirstChild;
        MutableNode second = first.NextSibling;
        Assert.Null(first.CustomElementRegistry);
        Assert.Null(second.CustomElementRegistry);
        var order = new System.Collections.Generic.List<string>();
        CustomElementRegistry r2 = d2.CreateScopedCustomElementRegistry();
        r2.Define(new OrderDef("a-b", order));
        Assert.Empty(order);
        r2.Initialize(container);
        Assert.Same(r2, first.CustomElementRegistry);
        Assert.Same(r2, second.CustomElementRegistry);
        Assert.Equal(["ab1", "ab2"], order);

        // only elements that belong to the registry
        MutableDocument d3 = MakeDocument(kind);
        MutableNode undefined1 = d3.CreateElementNS(Html, "a-b");
        CustomElementRegistry r3 = d3.CreateScopedCustomElementRegistry();
        r3.Define(new Def("a-b"));
        CustomElementRegistry r4 = d3.CreateScopedCustomElementRegistry();
        MutableNode undefined2 = d3.CreateElementNS(Html, "a-b", null);
        undefined2 = d3.CreateElement("a-b", ElementNamespace.Html, null, r4);
        undefined1.AppendChild(undefined2);
        Assert.Null(undefined1.CustomElementRegistry);
        r3.Initialize(undefined1);
        Assert.Same(r3, undefined1.CustomElementRegistry);
        Assert.Equal(CustomElementState.Custom, d3.CustomElements.GetState(undefined1));
        Assert.Same(r4, undefined2.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d3.CustomElements.GetState(undefined2));
    }

    private sealed class OrderDef(string name, System.Collections.Generic.List<string> log) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            log.Add(e.GetAttribute("id") ?? "?");
            return e;
        }
    }

    // ---- adoption.window.js and Document-importNode-cross-document.window.js: every target document ----

    private enum Kind { Global, ExplicitGlobal, Scoped }

    private static MutableNode MakeElement(MutableDocument d, Kind kind, out CustomElementRegistry? scoped)
    {
        scoped = kind == Kind.Scoped ? d.CreateScopedCustomElementRegistry() : null;
        return kind switch
        {
            Kind.Global => d.CreateElement("div"),
            Kind.ExplicitGlobal => d.CreateElement("div", ElementNamespace.Html, null, d.CustomElements),
            _ => d.CreateElement("div", ElementNamespace.Html, null, scoped),
        };
    }

    private static CustomElementRegistry? Expected(Target target, MutableDocument content, Kind kind, CustomElementRegistry? scoped) =>
        kind == Kind.Scoped ? scoped : target == Target.Global ? content.CustomElements : null;

    [Theory]
    [InlineData(Target.Global)]
    [InlineData(Target.Null)]
    [InlineData(Target.Scoped)]
    public void Appending_into_another_document_applies_the_effective_global_registry(Target target)
    {
        foreach (Kind kind in Enum.GetValues<Kind>())
        {
            foreach (bool intoScoped in new[] { false, true })
            {
                MutableDocument main = Window();
                MutableDocument content = MakeTarget(target, out CustomElementRegistry? documentRegistry);
                MutableNode element = MakeElement(main, kind, out CustomElementRegistry? scoped);
                MutableNode parent = Body(content);
                if (intoScoped)
                {
                    parent = parent.AppendChild(content.CreateElement("div", ElementNamespace.Html, null, content.CreateScopedCustomElementRegistry()));
                }

                element = parent.AppendChild(element);
                Assert.True(ReferenceEquals(Expected(target, content, kind, scoped), element.CustomElementRegistry), $"{target} {kind} intoScoped={intoScoped}");
                _ = documentRegistry;
            }
        }
    }

    [Theory]
    [InlineData(Target.Global)]
    [InlineData(Target.Null)]
    [InlineData(Target.Scoped)]
    public void A_shadow_root_follows_its_host_into_any_document(Target target)
    {
        foreach (Kind kind in Enum.GetValues<Kind>())
        {
            foreach (bool intoScoped in new[] { false, true })
            {
                MutableDocument main = Window();
                MutableDocument content = MakeTarget(target, out _);
                MutableNode element = main.CreateElement("div");
                CustomElementRegistry? scoped = kind == Kind.Scoped ? main.CreateScopedCustomElementRegistry() : null;
                element.AttachShadow(kind switch
                {
                    Kind.Global => new ShadowRootInit(ShadowRootMode.Closed),
                    Kind.ExplicitGlobal => new ShadowRootInit(ShadowRootMode.Closed) { CustomElementRegistry = main.CustomElements, CustomElementRegistryIsSet = true },
                    _ => new ShadowRootInit(ShadowRootMode.Closed) { CustomElementRegistry = scoped, CustomElementRegistryIsSet = true },
                });
                MutableNode parent = Body(content);
                if (intoScoped)
                {
                    parent = parent.AppendChild(content.CreateElement("div", ElementNamespace.Html, null, content.CreateScopedCustomElementRegistry()));
                }

                element = parent.AppendChild(element);
                Assert.True(ReferenceEquals(Expected(target, content, kind, scoped), element.ShadowRoot.CustomElementRegistry), $"{target} {kind} intoScoped={intoScoped}");
            }
        }
    }

    [Theory]
    [InlineData(Target.Global)]
    [InlineData(Target.Null)]
    [InlineData(Target.Scoped)]
    public void Importing_into_any_document_applies_the_effective_global_registry(Target target)
    {
        foreach (Kind kind in Enum.GetValues<Kind>())
        {
            MutableDocument main = Window();
            MutableDocument content = MakeTarget(target, out _);
            MutableNode element = MakeElement(main, kind, out CustomElementRegistry? scoped);
            MutableNode clone = content.ImportNode(element);
            Assert.True(ReferenceEquals(Expected(target, content, kind, scoped), clone.CustomElementRegistry), $"{target} {kind}");

            MutableNode host = main.CreateElement("div");
            CustomElementRegistry? shadowScoped = kind == Kind.Scoped ? main.CreateScopedCustomElementRegistry() : null;
            host.AttachShadow(kind switch
            {
                Kind.Global => new ShadowRootInit(ShadowRootMode.Open) { Clonable = true },
                Kind.ExplicitGlobal => new ShadowRootInit(ShadowRootMode.Open) { Clonable = true, CustomElementRegistry = main.CustomElements, CustomElementRegistryIsSet = true },
                _ => new ShadowRootInit(ShadowRootMode.Open) { Clonable = true, CustomElementRegistry = shadowScoped, CustomElementRegistryIsSet = true },
            });
            MutableNode shadowClone = content.ImportNode(host);
            Assert.True(ReferenceEquals(Expected(target, content, kind, shadowScoped), shadowClone.ShadowRoot.CustomElementRegistry), $"shadow {target} {kind}");
        }
    }

    [Theory]
    [InlineData(Target.Null)]
    [InlineData(Target.Scoped)]
    public void The_effective_global_registry_matrix_holds_for_null_and_scoped_documents(Target target)
    {
        // scoped-registry-effective-global-registry.html over a target document without a global registry: every global registry becomes null.
        foreach (bool adoptNode in new[] { false, true })
        {
            foreach (Kind child in Enum.GetValues<Kind>())
            {
                MutableDocument main = Window();
                MutableDocument content = MakeTarget(target, out _);
                CustomElementRegistry scoped = main.CreateScopedCustomElementRegistry();
                MutableNode host = main.CreateElement("div");
                host.AppendChild(main.CreateElement("div", ElementNamespace.Html, null, scoped));
                MutableNode a = main.CreateElement("a-b", ElementNamespace.Html, null, child switch
                {
                    Kind.Global => null,
                    Kind.ExplicitGlobal => main.CustomElements,
                    _ => scoped,
                });
                host.FirstChild.AppendChild(a);
                host = adoptNode ? content.AdoptNode(host) : Body(content).AppendChild(host);
                Assert.Same(content, host.Document);
                Assert.Null(host.CustomElementRegistry);
                Assert.Same(scoped, host.FirstChild.CustomElementRegistry);
                Assert.True(ReferenceEquals(child == Kind.Scoped ? scoped : null, host.FirstChild.FirstChild.CustomElementRegistry), $"{target} {child} adopt={adoptNode} got {(host.FirstChild.FirstChild.CustomElementRegistry is null ? "null" : host.FirstChild.FirstChild.CustomElementRegistry.IsScoped ? "scoped" : "global")}");
            }
        }
    }
}
