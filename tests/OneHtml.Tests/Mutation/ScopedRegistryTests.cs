using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Scoped custom element registries (HTML 4.13.4, 4.13.6; DOM 4.5, 4.9), translated from the web-platform-tests files of
/// <c>custom-elements/registries/</c> (pin ffc4686d). Each region names its file. The library has one document per <see cref="MutableDocument"/> and no
/// browsing contexts, so the parts of those files that need a second document, an iframe, a window or <c>adoptNode</c> are not translated; the ledger
/// (<c>docs/wpt-custom-elements.md</c>) says which.
/// </summary>
public class ScopedRegistryTests
{
    private sealed class Plain(string name) : CustomElementDefinition(name)
    {
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Connected;
        public int Connected1 { get; private set; }
        public Action<MutableNode>? OnConstruct { get; set; }

        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            OnConstruct?.Invoke(e);
            return e;
        }

        public override void Connected(MutableNode element) => Connected1++;
    }

    // A definition whose class is identified by an object, so one "class" can be defined in several registries.
    private sealed class Cls(string name, object ctor) : CustomElementDefinition(name)
    {
        public override object ConstructorIdentity => ctor;

        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    private static MutableDocument Doc(string body = "") => MutableDocument.Parse("<!doctype html><html><head></head><body>" + body + "</body></html>");

    private static MutableDocument Page(string body)
    {
        MutableDocument d = Doc(body);
        _ = d.CustomElements;
        return d;
    }

    private static MutableNode Body(MutableDocument d) => d.DocumentElement.LastChild;

    private static MutableNode Id(MutableDocument d, string id) => d.Root.GetElementById(id);

    // querySelector(name) in one tree: the first element in tree order with that local name, not entering shadow roots.
    private static MutableNode Q(MutableNode root, string localName)
    {
        var stack = new Stack<MutableNode>();
        for (MutableNode c = root.LastChild; !c.IsNull; c = c.PreviousSibling)
        {
            stack.Push(c);
        }

        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            if (n.Kind == NodeKind.Element && n.LocalName == localName)
            {
                return n;
            }

            for (MutableNode c = n.LastChild; !c.IsNull; c = c.PreviousSibling)
            {
                stack.Push(c);
            }
        }

        return default;
    }

    private static void Same(CustomElementRegistry? expected, MutableNode node)
    {
        if (expected is null)
        {
            Assert.Null(node.CustomElementRegistry);
        }
        else
        {
            Assert.Same(expected, node.CustomElementRegistry);
        }
    }

    private static bool IsInstance(MutableDocument d, MutableNode e, CustomElementDefinition def) =>
        d.CustomElements.GetState(e) == CustomElementState.Custom && ReferenceEquals(d.CustomElements.GetDefinition(e), def);

    private static void ThrowsKind(DomExceptionKind kind, Action a) => Assert.Equal(kind, Assert.Throws<DomException>(a).Kind);

    private static ShadowRootInit Open(CustomElementRegistry? registry, bool set = true, ShadowRootMode mode = ShadowRootMode.Open, bool clonable = false) =>
        new(mode) { CustomElementRegistry = registry, CustomElementRegistryIsSet = set, Clonable = clonable };

    // ---- CustomElementRegistry-define.html ----

    [Fact]
    public void Define_a_scoped_registry_is_not_the_global_one_and_definitions_stay_apart()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        Assert.NotSame(registry, d.CustomElements);
        Assert.True(registry.IsScoped);
        Assert.False(d.CustomElements.IsScoped);
        d.CustomElements.Define(new Plain("a-b"));
        Assert.Null(registry.Get("a-b")); // Defining an element in the global registry does not add a definition to a scoped CustomElementRegistry
        registry.Define(new Plain("b-c"));
        Assert.Null(d.CustomElements.Get("b-c")); // ... and the other way round
    }

    // ---- CustomElementRegistry-multi-register.html ----

    [Fact]
    public void The_same_constructor_can_be_registered_in_different_registries_but_not_twice_in_one()
    {
        MutableDocument d = Page("");
        object ctor = new();
        CustomElementRegistry r1 = d.CreateScopedCustomElementRegistry();
        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        d.CustomElements.Define(new Cls("my-custom", ctor));
        r1.Define(new Cls("my-custom", ctor));
        r2.Define(new Cls("my-custom", ctor));
        Assert.NotNull(d.CustomElements.Get("my-custom"));
        Assert.NotNull(r1.Get("my-custom"));
        Assert.Equal("my-custom", r2.GetName(ctor));
        object other = new();
        CustomElementRegistry r3 = d.CreateScopedCustomElementRegistry();
        r3.Define(new Cls("custom-a", other));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => r3.Define(new Cls("custom-b", other)));
    }

    [Fact]
    public void A_scoped_registry_does_not_take_a_customized_built_in()
    {
        // define-customized-builtins.html: extends on a scoped registry is NotSupportedError.
        MutableDocument d = Page("");
        CustomElementRegistry r = d.CreateScopedCustomElementRegistry();
        ThrowsKind(DomExceptionKind.NotSupportedError, () => r.Define(new Plain2("my-button", "button")));
    }

    private sealed class Plain2(string name, string? extends) : CustomElementDefinition(name, extends)
    {
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    // ---- Document-createElement.html (single-document tests) ----

    [Fact]
    public void CreateElement_uses_the_global_registry_by_default_and_the_given_one_when_asked()
    {
        MutableDocument d = Page("");
        CustomElementRegistry scoped = d.CreateScopedCustomElementRegistry();
        CustomElementRegistry other = d.CreateScopedCustomElementRegistry();
        var global = new Plain("a-b");
        var local = new Plain("a-b");
        d.CustomElements.Define(global);
        scoped.Define(local);
        Assert.True(IsInstance(d, d.CreateElement("a-b"), global)); // createElement should use the global registry by default
        Assert.True(IsInstance(d, d.CreateElement("a-b", ElementNamespace.Html, null, scoped), local)); // ... the specified scoped registry
        Assert.True(IsInstance(d, d.CreateElement("a-b", ElementNamespace.Html, null, d.CustomElements), global)); // ... the specified global registry
        foreach (string name in new[] { "div", "form", "span", "table", "unknown" })
        {
            MutableNode a = d.CreateElement(name, ElementNamespace.Html, null, scoped);
            Same(scoped, a);
            MutableNode b = d.CreateElement(name, ElementNamespace.Html, null, d.CustomElements);
            Same(d.CustomElements, b);
            Same(d.CustomElements, d.CreateElement(name));
        }

        MutableNode candidate = d.CreateElement("a-b", ElementNamespace.Html, null, other);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(candidate)); // an upgrade candidate when there is no definition in the registry
        Same(other, candidate);
    }

    [Fact]
    public void CreateElement_with_a_null_registry_makes_elements_that_are_never_upgraded()
    {
        MutableDocument d = Page("");
        d.CustomElements.Define(new Plain("a-b"));
        Assert.Null(d.CreateElement("div", ElementNamespace.Html, null, null).CustomElementRegistry);
        Assert.Null(d.CreateElement("c-d", ElementNamespace.Html, null, null).CustomElementRegistry);
        MutableNode ab = d.CreateElement("a-b", ElementNamespace.Html, null, null);
        Assert.Null(ab.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(ab)); // even though there is a definition of the same name
    }

    [Fact]
    public void CreateElement_candidates_of_a_scoped_registry_upgrade_when_defined_and_connected()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode cd = d.CreateElement("c-d", ElementNamespace.Html, null, registry);
        var def = new Plain("c-d");
        registry.Define(def);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(cd)); // not yet upgraded since it is disconnected
        Body(d).AppendChild(cd);
        Assert.True(IsInstance(d, cd, def));
    }

    [Fact]
    public void CreateElement_options_conflict_and_foreign_registries_are_refused()
    {
        MutableDocument d = Page("");
        MutableDocument other = Page("");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CreateElement("a-b", ElementNamespace.Html, "x-y", d.CustomElements));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CreateElement("a-b", ElementNamespace.Html, null, other.CustomElements));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CreateElement("a-b", ElementNamespace.Html, null, other.CreateScopedCustomElementRegistry()));
    }

    // ---- Element-customElementRegistry.html ----

    private const string HostMarkup =
        "<div id=host-window><template shadowrootmode=open shadowrootclonable=true><a-b></a-b></template></div>" +
        "<div id=host-null><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry=\"\"><a-b></a-b></template></div>";

    [Fact]
    public void Element_registry_defaults_follow_the_document_and_declarative_roots()
    {
        MutableDocument d = Page(HostMarkup);
        Same(d.CustomElements, d.CreateElement("div")); // on a newly constructed element
        MutableNode sr = Id(d, "host-window").ShadowRoot;
        Same(d.CustomElements, sr);
        Same(d.CustomElements, Q(sr, "a-b")); // inside a declarative shadow DOM
        MutableNode nullRoot = Id(d, "host-null").ShadowRoot;
        Assert.Null(nullRoot.CustomElementRegistry); // with shadowrootcustomelementregistry
        Assert.Null(Q(nullRoot, "a-b").CustomElementRegistry);
    }

    [Fact]
    public void A_clone_of_a_null_registry_shadow_tree_stays_null_until_it_is_inserted_or_initialized()
    {
        MutableDocument d = Page(HostMarkup);
        MutableNode clone = d.CloneNode(Id(d, "host-null"), true);
        Assert.Null(clone.ShadowRoot.CustomElementRegistry); // on a clone of a declarative shadow tree with shadowrootcustomelementregistry
        MutableNode ab = Q(clone.ShadowRoot, "a-b");
        Assert.Null(ab.CustomElementRegistry);
        Body(d).AppendChild(ab); // moved within the same document: the registry does not change
        Assert.Null(ab.CustomElementRegistry);

        var registry = d.CreateScopedCustomElementRegistry();
        MutableNode sr = Id(d, "host-null").ShadowRoot;
        registry.Initialize(sr);
        Same(registry, sr);
        Same(registry, Q(sr, "a-b")); // after calling initialize
    }

    [Fact]
    public void Element_registry_of_createElement_results_and_inside_constructors()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        Same(registry, d.CreateElement("div", ElementNamespace.Html, null, registry));
        Same(registry, d.CreateElement("non-existent", ElementNamespace.Html, null, registry));
        Same(registry, d.CreateElement("nonexistent", ElementNamespace.Html, null, registry));
        var def = new Plain("custom-element");
        registry.Define(def);
        MutableNode e = d.CreateElement("custom-element", ElementNamespace.Html, null, registry);
        Same(registry, e);
        Assert.True(IsInstance(d, e, def));

        CustomElementRegistry? inConstructor = null;
        var check = new Plain("check-registry-in-constructor") { OnConstruct = n => inConstructor = n.CustomElementRegistry };
        registry.Define(check);
        MutableNode made = d.CreateElement("check-registry-in-constructor", ElementNamespace.Html, null, registry);
        Assert.Same(registry, inConstructor); // inside a custom element constructor
        Same(registry, made);
    }

    // ---- Element-customElementRegistry-exceptions.html ----

    private sealed class Throws(string name) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document)
        {
            document.CustomElements.ConstructHtmlElement(this);
            throw new InvalidOperationException("TypeError");
        }
    }

    private sealed class ReturnsOther(string name) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document)
        {
            document.CustomElements.ConstructHtmlElement(this);
            return document.CreateElement("span");
        }
    }

    [Fact]
    public void A_failed_element_keeps_its_registry()
    {
        MutableDocument d = Page("");
        d.CustomElements.ExceptionReporter = _ => { };
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Define(new Throws("constructor-throws-exception"));
        registry.Define(new ReturnsOther("constructor-returns-different-element"));
        MutableNode a = d.CreateElement("constructor-throws-exception", ElementNamespace.Html, null, registry);
        MutableNode b = d.CreateElement("constructor-returns-different-element", ElementNamespace.Html, null, registry);
        Same(registry, a);
        Same(registry, b);
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(a));
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(b)); // the constructor returned another element
        // innerHTML of an element of the scoped registry makes failed elements of the same registry.
        MutableNode container = d.CreateElement("div", ElementNamespace.Html, null, registry);
        container.SetInnerHtml("<constructor-throws-exception></constructor-throws-exception><constructor-returns-different-element></constructor-returns-different-element>");
        Same(registry, Q(container, "constructor-throws-exception"));
        Same(registry, Q(container, "constructor-returns-different-element"));
    }

    // ---- ShadowRoot-init-customElementRegistry.html ----

    [Fact]
    public void AttachShadow_registry_defaults_to_the_global_one_and_takes_the_option()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        d.CustomElements.Define(new Plain("a-b"));
        Same(d.CustomElements, d.CreateElement("div").AttachShadow(Open(null, set: false, ShadowRootMode.Closed)));
        MutableNode host = Body(d).AppendChild(d.CreateElement("div"));
        Same(d.CustomElements, host.AttachShadow(Open(null, set: false, ShadowRootMode.Closed)));
        MutableNode customHost = d.CreateElement("div", ElementNamespace.Html, null, registry);
        Same(d.CustomElements, customHost.AttachShadow(Open(null, set: false))); // even if the host uses a custom registry

        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        MutableNode outerHost = Body(d).AppendChild(d.CreateElement("div"));
        MutableNode outerShadow = outerHost.AttachShadow(Open(r2, set: true, ShadowRootMode.Closed));
        outerShadow.SetInnerHtml("<div></div>");
        MutableNode inner = Q(outerShadow, "div");
        Same(r2, inner);
        Same(d.CustomElements, inner.AttachShadow(Open(null, set: false, ShadowRootMode.Closed))); // even if the host is within a tree that uses a custom registry

        Same(registry, d.CreateElement("div").AttachShadow(Open(registry, true, ShadowRootMode.Closed))); // explicitly specified
        Same(registry, Body(d).AppendChild(d.CreateElement("div")).AttachShadow(Open(registry, true, ShadowRootMode.Closed)));
    }

    [Fact]
    public void AttachShadow_with_a_null_registry_gives_a_null_registry_root()
    {
        MutableDocument d = Page("");
        d.CustomElements.Define(new Plain("a-b"));
        CustomElementRegistry custom = d.CreateScopedCustomElementRegistry();
        Assert.Null(Body(d).AppendChild(d.CreateElement("div")).AttachShadow(Open(null)).CustomElementRegistry);
        Assert.Null(Body(d).AppendChild(d.CreateElement("div", ElementNamespace.Html, null, custom)).AttachShadow(Open(null)).CustomElementRegistry);
        Assert.Null(d.CreateElement("div").AttachShadow(Open(null)).CustomElementRegistry); // builtin
        Assert.Null(d.CreateElement("c-d").AttachShadow(Open(null)).CustomElementRegistry); // custom element candidate
        Assert.Null(d.CreateElement("a-b").AttachShadow(Open(null)).CustomElementRegistry); // custom element
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CreateElement("div").AttachShadow(Open(Page("").CreateScopedCustomElementRegistry())));
    }

    [Fact]
    public void AttachShadow_null_registry_on_a_null_registry_host_from_template_content()
    {
        MutableDocument d = Page("<template id=t></template>");
        MutableNode t = Id(d, "t");
        t.SetInnerHtml("<div></div>");
        MutableNode host = d.CloneNode(t.TemplateContent, true).FirstChild;
        Assert.Null(host.CustomElementRegistry); // a clone of template content has a null registry
        MutableNode sr = host.AttachShadow(Open(null, true, ShadowRootMode.Open, clonable: true));
        Assert.Null(sr.CustomElementRegistry);
        sr.SetInnerHtml("<span></span>");
        Assert.Null(Q(sr, "span").CustomElementRegistry);
        MutableNode cloneHost = d.CloneNode(host, true);
        Assert.Null(cloneHost.CustomElementRegistry);
        Assert.Null(cloneHost.ShadowRoot.CustomElementRegistry);
        Assert.Null(Q(cloneHost.ShadowRoot, "span").CustomElementRegistry);
    }

    // ---- ShadowRoot-init-declarative.html ----

    [Fact]
    public void A_null_registry_declarative_root_gives_attachShadow_the_documents_registry()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open shadowrootcustomelementregistry><custom-element></custom-element><div></div></template></div>");
        MutableNode host = Id(d, "host");
        MutableNode customElement = host.ShadowRoot.FirstChild;
        while (customElement.Kind != NodeKind.Element)
        {
            customElement = customElement.NextSibling;
        }

        Assert.Null(customElement.CustomElementRegistry);
        customElement.AttachShadow(Open(null, set: false));
        Assert.Null(customElement.CustomElementRegistry);
        Same(d.CustomElements, customElement.ShadowRoot);
        MutableNode div = Q(host.ShadowRoot, "div");
        Assert.Null(div.CustomElementRegistry);
        div.AttachShadow(Open(null, set: false));
        Assert.Null(div.CustomElementRegistry);
        Same(d.CustomElements, div.ShadowRoot);

        MutableNode container = d.CreateElement("div");
        container.SetHtmlUnsafe("<div><template shadowrootmode=open shadowrootcustomelementregistry><div></div></template></div>");
        Assert.Null(Q(container.FirstChild.ShadowRoot, "div").CustomElementRegistry); // parsed via setHTMLUnsafe
    }

    // ---- CustomElementRegistry-initialize.html (the single-document tests) ----

    private const string InitMarkup =
        "<div id=host><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry>" +
        "<a-b><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry><c-d></c-d></template></a-b><ef></ef></template></div>" +
        "<div id=host-with-registry><template shadowrootmode=open shadowrootclonable=true><a-b></a-b><ef></ef></template></div>";

    [Fact]
    public void Initialize_throws_for_the_global_registry_on_a_document_and_works_on_trees()
    {
        MutableDocument d = Page(InitMarkup);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.Initialize(d.Root));
        Assert.True(d.CustomElements.IsScoped is false && d.CreateScopedCustomElementRegistry().IsScoped);
    }

    [Fact]
    public void Initialize_sets_the_global_registry_on_a_null_registry_tree_but_not_on_nested_roots()
    {
        MutableDocument d = Page(InitMarkup);
        MutableNode clone = d.CloneNode(Id(d, "host"), true);
        MutableNode sr = clone.ShadowRoot;
        Assert.Null(sr.CustomElementRegistry);
        Assert.Null(Q(sr, "a-b").CustomElementRegistry);
        Assert.Null(Q(sr, "ef").CustomElementRegistry);
        d.CustomElements.Initialize(sr);
        Same(d.CustomElements, sr);
        Same(d.CustomElements, Q(sr, "a-b"));
        Same(d.CustomElements, Q(sr, "ef"));
        MutableNode nested = Q(sr, "a-b").ShadowRoot; // a different tree: unchanged
        Assert.Null(nested.CustomElementRegistry);
        Assert.Null(Q(nested, "c-d").CustomElementRegistry);
    }

    [Fact]
    public void Initialize_with_a_scoped_registry_is_permanent_and_skips_elements_that_have_one()
    {
        MutableDocument d = Page(InitMarkup);
        MutableNode clone = d.CloneNode(Id(d, "host"), true);
        MutableNode sr = clone.ShadowRoot;
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Initialize(sr);
        Same(registry, sr);
        Same(registry, Q(sr, "a-b"));
        Same(registry, Q(sr, "ef"));
        Assert.Null(Q(sr, "a-b").ShadowRoot.CustomElementRegistry); // nested shadow tree is not set
        d.CustomElements.Initialize(sr); // does not set descendants whose registry is already another registry
        Same(registry, sr);
        Same(registry, Q(sr, "a-b"));
        Body(d).AppendChild(clone); // permanently
        Same(registry, sr);
        Same(registry, Q(sr, "ef"));
    }

    [Fact]
    public void Initialize_is_a_no_op_on_a_subtree_with_a_non_null_registry()
    {
        MutableDocument d = Page(InitMarkup);
        MutableNode sr = d.CloneNode(Id(d, "host-with-registry"), true).ShadowRoot;
        Same(d.CustomElements, sr);
        d.CreateScopedCustomElementRegistry().Initialize(sr);
        Same(d.CustomElements, sr);
        Same(d.CustomElements, Q(sr, "a-b"));
        Same(d.CustomElements, Q(sr, "ef"));
    }

    [Fact]
    public void Initialize_sets_the_registry_of_shadow_root_descendants_with_no_registry()
    {
        MutableDocument d = Page(InitMarkup);
        MutableNode sr = d.CloneNode(Id(d, "host"), true).ShadowRoot;
        MutableNode ab = Q(sr, "a-b");
        MutableNode ef = Q(sr, "ef");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        ab.SetInnerHtml("<dummy></dummy><div></div>"); // parsed under a null-registry element: null
        registry.Initialize(ab);
        Same(registry, ab);
        Same(registry, ab.FirstChild);
        Same(registry, ab.LastChild);
        ef.SetInnerHtml("<dummy></dummy><div></div>");
        registry.Initialize(ef);
        Same(registry, ef);
        registry.Initialize(sr);
        Same(registry, ab.FirstChild);
        Same(registry, ef.LastChild);
    }

    // ---- CustomElementRegistry-upgrade.html ----

    private const string UpgradeMarkup =
        "<some-host id=host><template shadowrootmode=closed shadowrootclonable=true shadowrootcustomelementregistry>" +
        "<a-b><template shadowrootmode=closed shadowrootclonable=true shadowrootcustomelementregistry>" +
        "<c-d><template shadowrootmode=closed shadowrootclonable=true><a-b></a-b></template></c-d></template></a-b></template></some-host>";

    private sealed class WithInternals(string name) : CustomElementDefinition(name)
    {
        public ElementInternals? Internals { get; private set; }

        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            Internals = document.CustomElements.AttachInternals(e);
            return e;
        }
    }

    [Fact]
    public void Upgrade_only_touches_candidates_of_the_registry_it_is_called_on()
    {
        MutableDocument d = Page(UpgradeMarkup);
        d.CustomElements.Define(new WithInternals("some-host"));
        var globalAb = new Plain("a-b");
        var globalCd = new Plain("c-d");
        d.CustomElements.Define(globalAb);
        d.CustomElements.Define(globalCd);

        // A shadow root with no association: a no-op.
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var scopedAb = new WithInternals("a-b");
        registry.Define(scopedAb);
        MutableNode clone = d.CloneNode(Id(d, "host"), true);
        MutableNode root = d.CustomElements.GetDefinition(clone) is null ? default : clone.ShadowRoot;
        registry.Upgrade(clone.ShadowRoot);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(Q(clone.ShadowRoot, "a-b")));
        Assert.False(root.IsNull);

        // An element associated with a different registry: a no-op, and it is not :defined.
        CustomElementRegistry r1 = d.CreateScopedCustomElementRegistry();
        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        MutableNode element = d.CreateElement("a-b", ElementNamespace.Html, null, r1);
        r1.Define(new Plain("a-b"));
        Assert.False(d.CustomElements.IsDefined(element));
        r2.Upgrade(element);
        Assert.False(d.CustomElements.IsDefined(element));

        // A root with an association: candidates of the registry upgrade, other trees do not.
        MutableNode clone2 = d.CloneNode(Id(d, "host"), true);
        registry.Initialize(clone2.ShadowRoot);
        registry.Upgrade(clone2.ShadowRoot);
        MutableNode ab = Q(clone2.ShadowRoot, "a-b");
        Assert.True(IsInstance(d, ab, scopedAb));
        MutableNode innerRoot = ab.ShadowRoot;
        Assert.Null(innerRoot.CustomElementRegistry);
        MutableNode cd = Q(innerRoot, "c-d");
        Assert.Null(cd.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(cd));
    }

    [Fact]
    public void Upgrade_leaves_candidates_without_a_registry_alone_and_later_definitions_apply()
    {
        MutableDocument d = Page(UpgradeMarkup);
        d.CustomElements.Define(new WithInternals("some-host"));
        d.CustomElements.Define(new Plain("a-b"));
        d.CustomElements.Define(new Plain("c-d"));
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var scopedAb = new WithInternals("a-b");
        registry.Define(scopedAb);
        MutableNode clone = d.CloneNode(Id(d, "host"), true);
        registry.Initialize(clone.ShadowRoot);
        registry.Upgrade(clone.ShadowRoot);
        MutableNode ab = Q(clone.ShadowRoot, "a-b");
        Assert.True(IsInstance(d, ab, scopedAb));
        registry.Initialize(ab.ShadowRoot);
        Same(registry, ab.ShadowRoot);
        MutableNode cd = Q(ab.ShadowRoot, "c-d");
        Same(registry, cd);
        var scopedCd = new WithInternals("c-d");
        registry.Define(scopedCd);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(cd)); // detached from the document: define does not reach it
        registry.Upgrade(ab.ShadowRoot);
        Assert.True(IsInstance(d, cd, scopedCd));
        Same(registry, cd);
        Same(d.CustomElements, scopedCd.Internals!.ShadowRoot); // a root attached by the parser: the document's registry
        MutableNode innerAb = Q(scopedCd.Internals.ShadowRoot, "a-b");
        Same(d.CustomElements, innerAb);
    }

    // ---- Document-importNode.html (the single-document tests) ----

    private sealed class GlobalSome(MutableDocument doc, CustomElementRegistry scoped, string name = "some-element") : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            ElementInternals i = document.CustomElements.AttachInternals(e);
            if (!i.ShadowRoot.IsNull)
            {
                scoped.Initialize(i.ShadowRoot);
            }

            _ = doc;
            return e;
        }
    }

    private const string ImportMarkup =
        "<div id=host><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry>" +
        "<div><some-element></some-element><other-element></other-element></div></template></div>" +
        "<template id=template><some-element><template shadowrootmode=closed shadowrootclonable=true shadowrootcustomelementregistry>" +
        "<div><some-element></some-element><other-element></other-element></div></template></some-element></template>" +
        "<div id=root><span></span></div>";

    private sealed class ImportFixture
    {
        public MutableDocument D { get; } = Page(ImportMarkup);
        public CustomElementRegistry Scoped { get; }
        public CustomElementRegistry Empty { get; }
        public GlobalSome GlobalSomeDef { get; }
        public Plain GlobalOtherDef { get; } = new("other-element");
        public Plain ScopedSomeDef { get; } = new("some-element");

        public ImportFixture()
        {
            Scoped = D.CreateScopedCustomElementRegistry();
            Empty = D.CreateScopedCustomElementRegistry();
            GlobalSomeDef = new GlobalSome(D, Scoped);
            D.CustomElements.Define(GlobalSomeDef);
            D.CustomElements.Define(GlobalOtherDef);
            Scoped.Define(ScopedSomeDef);
        }
    }

    [Fact]
    public void ImportNode_clones_with_the_global_registry_by_default_and_the_targets_registry_if_it_has_one()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        Assert.True(IsInstance(d, d.ImportNode(d.CreateElement("some-element")), f.GlobalSomeDef)); // by default
        Assert.True(IsInstance(d, d.ImportNode(d.CreateElement("some-element"), false, f.Scoped), f.GlobalSomeDef)); // target's registry if non-null
        MutableNode nullRegistry = d.CreateElement("some-element", ElementNamespace.Html, null, null);
        Assert.True(IsInstance(d, d.ImportNode(nullRegistry, false, f.Scoped), f.ScopedSomeDef)); // the specified registry if the target's is null
    }

    [Fact]
    public void ImportNode_preserves_a_null_registry_that_is_kept_null()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        MutableNode clone = d.ImportNode(Id(d, "host"), true, f.Scoped);
        MutableNode some = Q(clone.ShadowRoot, "some-element");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(some)); // plain HTMLElement
        Assert.Null(some.CustomElementRegistry);
        Assert.Null(clone.ShadowRoot.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(Q(clone.ShadowRoot, "other-element")));
    }

    [Fact]
    public void ImportNode_of_a_shadow_host_with_a_declarative_root_uses_the_documents_or_the_given_registry()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        MutableNode div = Q(Id(d, "host").ShadowRoot, "div");
        MutableNode clone = d.ImportNode(div, true);
        Same(d.CustomElements, clone);
        Assert.True(IsInstance(d, Q(clone, "some-element"), f.GlobalSomeDef));
        Assert.True(IsInstance(d, Q(clone, "other-element"), f.GlobalOtherDef));
        MutableNode scopedClone = d.ImportNode(div, true, f.Scoped);
        Same(f.Scoped, scopedClone);
        Assert.True(IsInstance(d, Q(scopedClone, "some-element"), f.ScopedSomeDef));
        Assert.NotEqual(CustomElementState.Custom, d.CustomElements.GetState(Q(scopedClone, "other-element")));
    }

    [Fact]
    public void ImportNode_keeps_the_registry_an_element_has_even_when_it_is_not_the_global_one()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        MutableNode element = d.CreateElement("div", ElementNamespace.Html, null, f.Empty);
        element.SetInnerHtml("<some-element></some-element><other-element></other-element>");
        MutableNode clone = d.ImportNode(element, true, f.Scoped);
        Same(f.Empty, clone);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(Q(clone, "some-element")));
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(Q(clone, "other-element")));
    }

    [Fact]
    public void ImportNode_of_template_content_uses_the_global_or_the_given_registry()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        MutableNode template = d.CreateElement("template");
        template.SetInnerHtml("<div><some-element>hello</some-element><other-element>world</other-element></div>");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(Q(template.TemplateContent, "some-element")));
        MutableNode clone = d.ImportNode(template.TemplateContent, true);
        Same(d.CustomElements, Q(clone, "some-element"));
        Assert.True(IsInstance(d, Q(clone, "some-element"), f.GlobalSomeDef));
        Assert.True(IsInstance(d, Q(clone, "other-element"), f.GlobalOtherDef));
        MutableNode scoped = d.ImportNode(template.TemplateContent, true, f.Scoped);
        Same(f.Scoped, Q(scoped, "some-element"));
        Assert.True(IsInstance(d, Q(scoped, "some-element"), f.ScopedSomeDef));
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(Q(scoped, "other-element")));
    }

    // DOM 4.5 "adopt": a copy of a template's content belongs to the template contents owner document, and adoptNode brings it into this one, where
    // a null custom element registry becomes the global one. HTML 4.13.5: its elements are then upgraded when they are connected.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AdoptNode_of_a_template_clone_gives_its_elements_the_global_registry(bool fromContent)
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        MutableNode template = d.CreateElement("template");
        template.SetInnerHtml("<div><some-element><other-element></other-element></some-element></div>");
        MutableNode source = fromContent ? template.TemplateContent.FirstChild : template.TemplateContent.CloneNode(true);
        MutableNode adopted = d.AdoptNode(source);
        Same(d.CustomElements, Q(adopted, "some-element"));
        Same(d.CustomElements, Q(adopted, "other-element"));
        MutableNode outer = Q(adopted, "some-element");
        MutableNode inner = Q(adopted, "other-element");
        d.Root.LastChild.LastChild.AppendChild(adopted);
        Assert.True(IsInstance(d, outer, f.GlobalSomeDef));
        Assert.True(IsInstance(d, inner, f.GlobalOtherDef));
    }

    [Fact]
    public void ImportNode_of_template_content_leaves_nested_template_content_inert()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        MutableNode template = d.CreateElement("template");
        template.SetInnerHtml("<div><some-element><template><other-element>hello</other-element></template></some-element><other-element>world</other-element></div>");
        MutableNode clone = d.ImportNode(template.TemplateContent, true);
        Same(d.CustomElements, Q(clone, "some-element"));
        Assert.True(IsInstance(d, Q(clone, "some-element"), f.GlobalSomeDef));
        MutableNode inner = Q(Q(clone, "template").TemplateContent, "other-element");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(inner));
        Assert.Null(inner.CustomElementRegistry);
        Assert.True(IsInstance(d, Q(clone, "other-element"), f.GlobalOtherDef) || Q(clone, "other-element").LocalName == "other-element");
    }

    [Fact]
    public void ImportNode_depth_follows_the_deep_flag()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        Assert.False(d.ImportNode(Id(d, "root")).FirstChild is { IsNull: false });
        Assert.False(d.ImportNode(Id(d, "root"), false).FirstChild is { IsNull: false });
        Assert.True(d.ImportNode(Id(d, "root"), true).FirstChild is { IsNull: false });
        Assert.True(d.ImportNode(Id(d, "root"), true, f.Scoped).FirstChild is { IsNull: false });
    }

    [Fact]
    public void ImportNode_fallback_reaches_null_registry_descendants_under_a_non_null_ancestor()
    {
        var f = new ImportFixture();
        MutableDocument d = f.D;
        var fallbackDef = new Plain("some-element");
        CustomElementRegistry fallback = d.CreateScopedCustomElementRegistry();
        fallback.Define(fallbackDef);
        MutableNode container = d.CreateElement("div", ElementNamespace.Html, null, null);
        MutableNode child = d.CreateElement("some-element", ElementNamespace.Html, null, f.Scoped);
        container.AppendChild(child);
        MutableNode grandchild = d.CreateElement("some-element", ElementNamespace.Html, null, null);
        child.AppendChild(grandchild);
        Assert.Null(container.CustomElementRegistry);
        Same(f.Scoped, child);
        Assert.Null(grandchild.CustomElementRegistry);
        MutableNode imported = d.ImportNode(container, true, fallback);
        Same(fallback, imported); // the container with a null registry uses the fallback
        Same(f.Scoped, imported.FirstChild); // a child with a registry keeps it
        Same(fallback, imported.FirstChild.FirstChild); // the fallback, not the ancestor's registry
        Assert.True(IsInstance(d, imported.FirstChild.FirstChild, fallbackDef));
    }

    // ---- element-mutation.html, element-mutation-null-registry-removal.html ----

    private static readonly Action<MutableNode, MutableNode>[] s_mutations =
    [
        (parent, child) => parent.AppendChild(child),
        (parent, child) => parent.PrependChild(child),
        (parent, child) => parent.InsertBefore(child, default),
    ];

    public static TheoryData<int> Mutations() => [0, 1, 2];

    private const string MutationMarkup =
        "<div id=host><div id=shadow-host-1><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry><div id=shadow-host-1-child></div></template></div>" +
        "<div id=shadow-host-2><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry><div id=shadow-host-2-child></div></template></div></div>";

    [Theory]
    [MemberData(nameof(Mutations))]
    public void Mutations_do_not_change_the_registry_of_an_element(int which)
    {
        Action<MutableNode, MutableNode> mutation = s_mutations[which];
        MutableDocument d = Page(MutationMarkup);
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode element = d.CreateElement("new-element");
        Same(d.CustomElements, element);
        mutation(Body(d), element);
        MutableNode shadow = d.CreateElement("div").AttachShadow(Open(registry));
        mutation(shadow, element);
        Assert.NotSame(registry, element.CustomElementRegistry); // a global registry element stays global in a scoped tree
        mutation(Body(d), element);
        Same(d.CustomElements, element);

        // A scoped element does not change registry when moved out of its tree, or into another tree with another registry.
        MutableNode clone = d.CloneNode(Id(d, "host"), true);
        MutableNode root1 = Q(clone, "div").ShadowRoot;
        MutableNode root2 = clone.LastChild.ShadowRoot;
        MutableNode child1 = Q(root1, "div");
        CustomElementRegistry r1 = d.CreateScopedCustomElementRegistry();
        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        r1.Initialize(root1);
        r2.Initialize(root2);
        Same(r1, child1);
        mutation(Id(d, "host"), child1);
        Same(r1, child1);
        mutation(root2, child1);
        Same(r1, child1);

        // A freshly created element keeps the global registry into and out of a scoped root, and between scoped roots.
        MutableNode hostA = d.CreateElement("div");
        MutableNode rootA = hostA.AttachShadow(Open(r1));
        MutableNode hostB = d.CreateElement("div");
        MutableNode rootB = hostB.AttachShadow(Open(r2));
        MutableNode fresh = d.CreateElement("div");
        Same(d.CustomElements, fresh);
        mutation(rootA, fresh);
        Same(d.CustomElements, fresh);
        mutation(rootB, fresh);
        Same(d.CustomElements, fresh);
        fresh.Remove();
        Same(d.CustomElements, fresh);
    }

    [Fact]
    public void A_null_registry_element_keeps_it_after_removal_from_a_null_registry_root()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open shadowrootcustomelementregistry><x-el></x-el></template></div>");
        MutableNode el = Q(Id(d, "host").ShadowRoot, "x-el");
        Assert.Null(el.CustomElementRegistry);
        el.Remove();
        Assert.Null(el.CustomElementRegistry);
    }

    // ---- scoped-registry-define-upgrade-criteria.html (the single-document tests) ----

    private static int s_names;

    private static string NextName() => "test-element-" + System.Threading.Interlocked.Increment(ref s_names);

    private static MutableNode AttachShadowForTest(MutableDocument d, CustomElementRegistry? registry, bool set = true)
    {
        MutableNode host = d.CreateElement("div");
        MutableNode shadow = host.AttachShadow(Open(registry, set));
        Body(d).AppendChild(host);
        return shadow;
    }

    private static MutableNode InsertNewElementIntoShadow(MutableNode shadow, string name)
    {
        shadow.SetInnerHtml("<" + name + "></" + name + ">");
        return Q(shadow, name);
    }

    [Fact]
    public void Defining_in_a_scoped_registry_upgrades_the_nodes_associated_with_it()
    {
        MutableDocument d = Page("");
        string name = NextName();
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode candidate = Body(d).AppendChild(d.CreateElement(name, ElementNamespace.Html, null, registry));
        var def = new Plain(name);
        registry.Define(def);
        Assert.True(IsInstance(d, candidate, def));
    }

    [Fact]
    public void Defining_in_the_global_registry_does_not_touch_roots_that_use_a_scoped_registry()
    {
        MutableDocument d = Page("");
        string name = NextName();
        Body(d).AppendChild(d.CreateElement(name));
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode shadow = AttachShadowForTest(d, registry);
        InsertNewElementIntoShadow(shadow, name);
        var def = new Plain(name);
        d.CustomElements.Define(def);
        Assert.True(IsInstance(d, Q(Body(d), name), def));
        Assert.False(IsInstance(d, Q(shadow, name), def));
    }

    [Fact]
    public void Defining_in_the_global_registry_affects_roots_that_also_use_the_global_registry()
    {
        MutableDocument d = Page("");
        string name = NextName();
        MutableNode shadow1 = AttachShadowForTest(d, d.CustomElements);
        shadow1.AppendChild(d.CreateElement(name));
        MutableNode shadow2 = AttachShadowForTest(d, null, set: false);
        shadow2.AppendChild(d.CreateElement(name));
        var def = new Plain(name);
        d.CustomElements.Define(def);
        Assert.True(IsInstance(d, Q(shadow1, name), def));
        Assert.True(IsInstance(d, Q(shadow2, name), def));
    }

    [Fact]
    public void Defining_in_a_scoped_registry_affects_all_its_roots_and_no_other_tree()
    {
        MutableDocument d = Page("");
        string name = NextName();
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        Body(d).AppendChild(d.CreateElement(name));
        MutableNode shadow1 = AttachShadowForTest(d, registry);
        InsertNewElementIntoShadow(shadow1, name);
        MutableNode shadow2 = AttachShadowForTest(d, registry);
        InsertNewElementIntoShadow(shadow2, name);
        MutableNode shadow3 = AttachShadowForTest(d, d.CreateScopedCustomElementRegistry());
        InsertNewElementIntoShadow(shadow3, name);
        MutableNode shadow4 = AttachShadowForTest(d, null, set: false);
        InsertNewElementIntoShadow(shadow4, name);
        var def = new Plain(name);
        registry.Define(def);
        Assert.True(IsInstance(d, Q(shadow1, name), def));
        Assert.True(IsInstance(d, Q(shadow2, name), def));
        Assert.False(IsInstance(d, Q(shadow3, name), def)); // another registry
        Assert.False(IsInstance(d, Q(shadow4, name), def)); // the global registry
        Assert.False(IsInstance(d, Q(Body(d), name), def)); // not the document tree scope
    }

    [Fact]
    public void Defining_in_a_scoped_registry_upgrades_nodes_moved_to_another_tree()
    {
        MutableDocument d = Page("");
        string name = NextName();
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode node = Body(d).AppendChild(d.CreateElement(name, ElementNamespace.Html, null, registry));
        AttachShadowForTest(d, registry).AppendChild(node);
        var def = new Plain(name);
        registry.Define(def);
        Assert.True(IsInstance(d, node, def)); // moved into a separate shadow tree

        string name2 = NextName();
        CustomElementRegistry r1 = d.CreateScopedCustomElementRegistry();
        MutableNode shadow1 = AttachShadowForTest(d, r1);
        MutableNode node2 = InsertNewElementIntoShadow(shadow1, name2);
        AttachShadowForTest(d, d.CreateScopedCustomElementRegistry()).AppendChild(node2);
        var def2 = new Plain(name2);
        r1.Define(def2);
        Assert.True(IsInstance(d, node2, def2)); // moved to a shadow tree using a different registry
    }

    [Fact]
    public void Defining_in_a_scoped_registry_does_not_upgrade_disconnected_elements()
    {
        MutableDocument d = Page("");
        string name = NextName();
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode shadow = AttachShadowForTest(d, registry);
        MutableNode node = InsertNewElementIntoShadow(shadow, name);
        shadow.Host.Remove();
        var def = new Plain(name);
        registry.Define(def);
        Assert.False(IsInstance(d, node, def));
    }

    // ---- scoped-registry-define-upgrade-order.html (the single-document tests) ----

    private sealed class Logging(string name, List<string?> log) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            log.Add(e.GetAttribute("id"));
            return e;
        }
    }

    [Fact]
    public void Upgrade_order_is_tree_order_in_one_tree_scope_and_shadow_including_across_scopes()
    {
        MutableDocument d = Page("");
        string name = NextName();
        var log = new List<string?>();
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode shadow = AttachShadowForTest(d, registry);
        shadow.SetInnerHtml($"<{name} id=\"a\"></{name}><{name} id=\"b\"></{name}><{name} id=\"c\"></{name}>");
        registry.Define(new Logging(name, log));
        Assert.Equal(["a", "b", "c"], log); // in tree order in the same tree scope

        string name2 = NextName();
        var log2 = new List<string?>();
        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        MutableNode s1 = AttachShadowForTest(d, r2);
        s1.SetInnerHtml($"<{name2} id=\"a\"></{name2}>");
        MutableNode host2 = d.CreateElement("div");
        MutableNode s2 = host2.AttachShadow(Open(r2));
        s1.AppendChild(host2);
        s2.SetInnerHtml($"<{name2} id=\"b\"></{name2}>");
        MutableNode s3 = AttachShadowForTest(d, r2);
        s3.SetInnerHtml($"<{name2} id=\"c\"></{name2}>");
        r2.Define(new Logging(name2, log2));
        Assert.Equal(["a", "b", "c"], log2); // in shadow-including tree order across tree scopes

        string name3 = NextName();
        var log3 = new List<string?>();
        CustomElementRegistry r3 = d.CreateScopedCustomElementRegistry();
        MutableNode t1 = AttachShadowForTest(d, r3);
        t1.SetInnerHtml($"<{name3} id=\"a\"></{name3}>");
        MutableNode t2 = AttachShadowForTest(d, r3);
        t2.SetInnerHtml($"<{name3} id=\"b\"></{name3}>");
        MutableNode host3 = d.CreateElement("div");
        MutableNode t3 = host3.AttachShadow(Open(r3));
        t1.AppendChild(host3);
        t3.SetInnerHtml($"<{name3} id=\"c\"></{name3}>");
        r3.Define(new Logging(name3, log3));
        Assert.Equal(["a", "c", "b"], log3); // the order does not depend on the order the roots were attached
    }

    // ---- scoped-registry-initialize-upgrades.html (elements with a null registry stand for those of a document with no browsing context) ----

    [Fact]
    public void Initialize_upgrades_the_element_it_is_given_and_only_elements_of_the_registry()
    {
        MutableDocument d = Page("");
        MutableNode element = d.CreateElement("a-b", ElementNamespace.Html, null, null);
        Assert.Null(element.CustomElementRegistry);
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var def = new Plain("a-b");
        registry.Define(def);
        Assert.Null(element.CustomElementRegistry);
        registry.Initialize(element);
        Same(registry, element);
        Assert.True(IsInstance(d, element, def));

        // Elements are upgraded in tree order, and the constructor sees the registry.
        MutableNode container = d.CreateElement("div", ElementNamespace.Html, null, null);
        container.SetInnerHtml("<a-b id=\"ab1\"></a-b><a-b id=\"ab2\"></a-b>");
        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        var seen = new List<CustomElementRegistry?>();
        var def2 = new Plain("a-b") { OnConstruct = e => seen.Add(e.CustomElementRegistry) };
        r2.Define(def2);
        Assert.Empty(seen);
        r2.Initialize(container);
        Assert.Equal(2, seen.Count);
        Assert.All(seen, r => Assert.Same(r2, r));

        // Only elements belonging to the registry are upgraded.
        MutableNode undefined1 = d.CreateElement("a-b", ElementNamespace.Html, null, null);
        CustomElementRegistry r3 = d.CreateScopedCustomElementRegistry();
        var def3 = new Plain("a-b");
        r3.Define(def3);
        CustomElementRegistry r4 = d.CreateScopedCustomElementRegistry();
        MutableNode undefined2 = d.CreateElement("a-b", ElementNamespace.Html, null, r4);
        undefined1.AppendChild(undefined2);
        r3.Initialize(undefined1);
        Assert.True(IsInstance(d, undefined1, def3));
        Same(r4, undefined2);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(undefined2));
    }

    [Fact]
    public void Initialize_upgrades_already_initialized_elements_and_declarative_and_imperative_roots()
    {
        MutableDocument d = Page("<div id=declarative-host><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry><a-b></a-b></template></div><div id=imperative-host></div>");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode element = d.CreateElement("a-b", ElementNamespace.Html, null, registry);
        var def = new Plain("a-b");
        registry.Define(def);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(element)); // disconnected: define does not reach it
        registry.Initialize(element);
        Assert.True(IsInstance(d, element, def)); // initialize upgrades an element that already belongs to the registry

        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        MutableNode declarative = Q(Id(d, "declarative-host").ShadowRoot, "a-b");
        Assert.Null(declarative.CustomElementRegistry);
        r2.Initialize(Id(d, "declarative-host").ShadowRoot);
        Same(r2, declarative);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(declarative));
        var def2 = new Plain("a-b");
        r2.Define(def2);
        Assert.True(IsInstance(d, declarative, def2)); // initialize before define

        CustomElementRegistry r3 = d.CreateScopedCustomElementRegistry();
        MutableNode shadow = Id(d, "imperative-host").AttachShadow(Open(r3));
        shadow.SetInnerHtml("<a-b></a-b>");
        MutableNode imperative = Q(shadow, "a-b");
        Same(r3, imperative);
        var def3 = new Plain("a-b");
        r3.Define(def3);
        Assert.True(IsInstance(d, imperative, def3)); // inserted before define
    }

    // ---- scoped-registry-registry-define-get-etc.html (the synchronous tests) ----

    [Fact]
    public void Scoped_registries_do_not_inherit_names_or_classes_and_may_reuse_a_global_name()
    {
        MutableDocument d = Page("");
        object ctor = new();
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Define(new Cls("test-element-a", ctor));
        Assert.Equal("test-element-a", registry.GetName(ctor)); // get and getName in a scoped registry

        object ctor2 = new();
        d.CustomElements.Define(new Cls("test-element-b", ctor2));
        Assert.NotNull(d.CustomElements.Get("test-element-b"));
        Assert.Null(registry.Get("test-element-b"));
        Assert.Null(registry.GetName(ctor2));
        registry.Define(new Cls("test-element-b-scoped", new object()));
        Assert.NotSame(d.CustomElements.Get("test-element-b"), registry.Get("test-element-b-scoped"));

        // A name that exists in the global registry can be registered in a scoped one with another class.
        object ctor3 = new();
        object ctor4 = new();
        d.CustomElements.Define(new Cls("test-element-c", ctor3));
        registry.Define(new Cls("test-element-c", ctor4));
        Assert.Equal("test-element-c", d.CustomElements.GetName(ctor3));
        Assert.Null(d.CustomElements.GetName(ctor4));
        Assert.Equal("test-element-c", registry.GetName(ctor4));
        Assert.Null(registry.GetName(ctor3));
    }

    [Fact]
    public void Scoped_registries_call_the_defined_hook_for_their_own_definitions_only()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var scopedSeen = new List<string>();
        var globalSeen = new List<string>();
        registry.Defined = x => scopedSeen.Add(x.Name);
        d.CustomElements.Defined = x => globalSeen.Add(x.Name);
        registry.Define(new Plain("x-scoped"));
        d.CustomElements.Define(new Plain("x-global"));
        Assert.Equal(["x-scoped"], scopedSeen); // whenDefined of a scoped registry does not resolve for global names
        Assert.Equal(["x-global"], globalSeen);
    }

    // ---- Construct.html, constructor-reentry-*.html, constructor-direct-call-fallback-registry.window.js ----

    // One "class": a constructor identity that can stand for a definition in several registries. Like the base HTMLElement constructor, it finds
    // its definition with ResolveConstructor, so a call made while a registry runs it resolves there, and any other call resolves globally.
    private sealed class SharedClass(string name, object ctor) : CustomElementDefinition(name)
    {
        public Action<MutableDocument>? BeforeSuper { get; set; }
        public Action<MutableDocument, MutableNode>? AfterSuper { get; set; }

        public override object ConstructorIdentity => ctor;

        public override MutableNode Construct(MutableDocument document)
        {
            BeforeSuper?.Invoke(document);
            MutableNode e = Super(document, ctor);
            AfterSuper?.Invoke(document, e);
            return e;
        }

        public static MutableNode Super(MutableDocument document, object ctor)
        {
            CustomElementDefinition? def = document.CustomElements.ResolveConstructor(ctor);
            if (def is null)
            {
                throw new InvalidOperationException("Illegal constructor");
            }

            return document.CustomElements.ConstructHtmlElement(def);
        }
    }

    // `new C()` called by author code.
    private static MutableNode New(MutableDocument d, object ctor) => SharedClass.Super(d, ctor);

    [Fact]
    public void A_constructor_with_only_a_scoped_definition_fails_when_called_directly()
    {
        MutableDocument d = Page("");
        object ab = new();
        d.CreateScopedCustomElementRegistry().Define(new SharedClass("a-b", ab));
        Assert.Throws<InvalidOperationException>(() => New(d, ab));
    }

    [Fact]
    public void A_direct_call_uses_the_global_registry_to_create_an_element()
    {
        MutableDocument d = Page("");
        object c = new();
        d.CreateScopedCustomElementRegistry().Define(new SharedClass("scoped-c", c));
        d.CustomElements.Define(new SharedClass("global-c", c));
        MutableNode e = New(d, c);
        Assert.Equal("global-c", e.LocalName);
        Same(d.CustomElements, e);
    }

    [Fact]
    public void A_constructor_can_create_elements_of_another_registry_before_or_after_super()
    {
        MutableDocument d = Page("");
        CustomElementRegistry r1 = d.CreateScopedCustomElementRegistry();
        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        MutableNode? fg = null;
        MutableNode? hi = null;
        var fgDef = new Plain("f-g");
        var hiDef = new Plain("h-i");
        var de = new SharedClass("d-e", new object())
        {
            BeforeSuper = doc => fg = doc.CreateElement("f-g", ElementNamespace.Html, null, r2),
            AfterSuper = (doc, _) => hi = doc.CreateElement("h-i", ElementNamespace.Html, null, r2),
        };
        r1.Define(de);
        r2.Define(fgDef);
        r2.Define(hiDef);
        MutableNode deElement = d.CreateElement("d-e", ElementNamespace.Html, null, r1);
        Assert.True(IsInstance(d, deElement, de));
        Same(r1, deElement);
        Assert.True(IsInstance(d, fg!.Value, fgDef));
        Same(r2, fg.Value);
        Assert.True(IsInstance(d, hi!.Value, hiDef));
        Same(r2, hi.Value);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Re_entry_via_createElement_with_a_different_registry(bool beforeSuper)
    {
        MutableDocument d = Page("");
        object reentry = new();
        MutableNode nested = default;
        bool needs = true;
        void Nest(MutableDocument doc)
        {
            if (needs)
            {
                needs = false;
                nested = doc.CreateElement("global-reentry");
            }
        }

        var global = new SharedClass("global-reentry", reentry);
        var scoped = new SharedClass("scoped-reentry", reentry);
        foreach (SharedClass c in new[] { global, scoped })
        {
            if (beforeSuper)
            {
                c.BeforeSuper = Nest;
            }
            else
            {
                c.AfterSuper = (doc, _) => Nest(doc);
            }
        }

        d.CustomElements.Define(global);
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Define(scoped);
        MutableNode element = d.CreateElement("scoped-reentry", ElementNamespace.Html, null, registry);
        Assert.True(IsInstance(d, element, scoped));
        Assert.Equal("scoped-reentry", element.LocalName);
        Assert.True(IsInstance(d, nested, global));
        Assert.Equal("global-reentry", nested.LocalName);
        Assert.NotEqual(element, nested);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_global_only_constructor_called_directly_works_during_a_scoped_createElement(bool beforeSuper)
    {
        MutableDocument d = Page("");
        object globalOnly = new();
        d.CustomElements.Define(new SharedClass("global-only-element", globalOnly));
        MutableNode nested = default;
        Exception? nestedError = null;
        void Call(MutableDocument doc)
        {
            try
            {
                nested = New(doc, globalOnly);
            }
            catch (InvalidOperationException e)
            {
                nestedError = e;
            }
        }

        var scopedDef = new SharedClass("scoped-element", new object());
        if (beforeSuper)
        {
            scopedDef.BeforeSuper = Call;
        }
        else
        {
            scopedDef.AfterSuper = (doc, _) => Call(doc);
        }

        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Define(scopedDef);
        MutableNode element = d.CreateElement("scoped-element", ElementNamespace.Html, null, registry);
        Assert.True(IsInstance(d, element, scopedDef));
        Assert.Null(nestedError); // new GlobalOnly() does not throw during a scoped createElement construction
        Assert.Equal("global-only-element", nested.LocalName);
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(nested));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_global_only_constructor_called_directly_works_during_a_scoped_upgrade(bool beforeSuper)
    {
        MutableDocument d = Page("");
        object globalOnly = new();
        d.CustomElements.Define(new SharedClass("global-only-element", globalOnly));
        MutableNode nested = default;
        Exception? nestedError = null;
        void Call(MutableDocument doc)
        {
            try
            {
                nested = New(doc, globalOnly);
            }
            catch (InvalidOperationException e)
            {
                nestedError = e;
            }
        }

        var scopedDef = new SharedClass("scoped-element-1", new object());
        if (beforeSuper)
        {
            scopedDef.BeforeSuper = Call;
        }
        else
        {
            scopedDef.AfterSuper = (doc, _) => Call(doc);
        }

        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Define(scopedDef);
        MutableNode shadow = AttachShadowForTest(d, registry);
        shadow.SetInnerHtml("<scoped-element-1></scoped-element-1>");
        Assert.True(IsInstance(d, shadow.FirstChild, scopedDef));
        Assert.Null(nestedError);
        Assert.Equal("global-only-element", nested.LocalName);
    }

    [Fact]
    public void Re_entry_via_upgrade_in_the_other_registry_before_and_after_super()
    {
        foreach (bool before in new[] { true, false })
        {
            MutableDocument d = Page("<div id=container></div>");
            object ctor = new();
            bool needs = true;
            void Nest(MutableDocument doc)
            {
                if (needs)
                {
                    needs = false;
                    Id(doc, "container").SetInnerHtml("<test-element></test-element>");
                }
            }

            var global = new SharedClass("test-element", ctor);
            var scoped = new SharedClass("shadow-test-element", ctor);
            foreach (SharedClass c in new[] { global, scoped })
            {
                if (before)
                {
                    c.BeforeSuper = Nest;
                }
                else
                {
                    c.AfterSuper = (doc, _) => Nest(doc);
                }
            }

            d.CustomElements.Define(global);
            CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
            registry.Define(scoped);
            MutableNode shadow = AttachShadowForTest(d, registry);
            shadow.SetInnerHtml("<shadow-test-element></shadow-test-element>");
            Assert.True(IsInstance(d, shadow.FirstChild, scoped));
            Assert.Equal("shadow-test-element", shadow.FirstChild.LocalName);
            MutableNode mainElement = Id(d, "container").FirstChild;
            Assert.True(IsInstance(d, mainElement, global));
            Assert.Equal("test-element", mainElement.LocalName);
        }
    }

    [Fact]
    public void Re_entry_via_a_direct_call_before_and_after_super_creates_one_element_or_blocks_the_nested_call()
    {
        // Before super(): the nested call takes the element being upgraded, so the outer super() fails and there is one element.
        MutableDocument d = Page("");
        d.CustomElements.ExceptionReporter = _ => { };
        object ctor = new();
        MutableNode byNestedCall = default;
        bool needs = true;
        var before = new SharedClass("shadow-test-element-3", ctor)
        {
            BeforeSuper = doc =>
            {
                if (needs)
                {
                    needs = false;
                    byNestedCall = SharedClass.Super(doc, ctor);
                }
            },
        };
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Define(before);
        MutableNode shadow = AttachShadowForTest(d, registry);
        shadow.SetInnerHtml("<shadow-test-element-3></shadow-test-element-3>");
        Assert.Equal(shadow.FirstChild, byNestedCall);
        Assert.Equal("shadow-test-element-3", shadow.FirstChild.LocalName);

        // After super(): the nested call is blocked (the element was already constructed), and the upgrade fails with that error.
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        object ctor2 = new();
        bool needs2 = true;
        MutableNode nested2 = default;
        var after = new SharedClass("shadow-test-element-4", ctor2)
        {
            AfterSuper = (doc, _) =>
            {
                if (needs2)
                {
                    needs2 = false;
                    nested2 = SharedClass.Super(doc, ctor2);
                }
            },
        };
        registry.Define(after);
        MutableNode shadow2 = AttachShadowForTest(d, registry);
        shadow2.SetInnerHtml("<shadow-test-element-4></shadow-test-element-4>");
        Assert.True(nested2.IsNull);
        Assert.Contains(reported, e => e is DomException { Kind: DomExceptionKind.TypeError });
    }

    // ---- global.window.js, Document-customElementRegistry.html ----

    [Fact]
    public void The_global_registry_refuses_nodes_and_options_of_another_document()
    {
        MutableDocument d = Page("");
        MutableDocument other = Page("");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.Initialize(other.Root));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.Initialize(other.CreateElement("x")));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => other.CreateElement("div", ElementNamespace.Html, null, d.CustomElements));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => other.CreateElement("div").AttachShadow(Open(d.CustomElements, true, ShadowRootMode.Closed)));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => other.ImportNode(other.CreateElement("div"), false, d.CustomElements));
    }

    [Fact]
    public void The_document_registry_is_the_global_one()
    {
        MutableDocument d = Page("");
        Assert.Same(d.CustomElements, d.Root.CustomElementRegistry);
        Assert.Null(d.CreateTextNode("t").CustomElementRegistry);
        Assert.Null(d.CreateDocumentFragment().CustomElementRegistry);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.Initialize(d.Root)); // the global registry cannot initialize the document
    }

    // ---- upgrade.html ----

    [Fact]
    public void Upgrade_upgrades_an_element_directly_and_the_descendants_of_a_node_including_shadow_trees()
    {
        MutableDocument d = Page("");
        MutableNode el = d.CreateElement("spider-man");
        var spider = new Plain("spider-man");
        d.CustomElements.Define(spider);
        Assert.False(IsInstance(d, el, spider)); // the element must not yet be upgraded
        d.CustomElements.Upgrade(el);
        Assert.True(IsInstance(d, el, spider));

        MutableNode el1 = d.CreateElement("element-a-1");
        MutableNode el2 = d.CreateElement("element-a-2");
        MutableNode container = d.CreateElement("div");
        container.AppendChild(el1);
        container.AppendChild(el2);
        var def1 = new Plain("element-a-1");
        var def2 = new Plain("element-a-2");
        d.CustomElements.Define(def1);
        d.CustomElements.Define(def2);
        Assert.False(IsInstance(d, el1, def1));
        d.CustomElements.Upgrade(container);
        Assert.True(IsInstance(d, el1, def1));
        Assert.True(IsInstance(d, el2, def2));

        // Shadow-including descendants that are not descendants.
        MutableNode e1 = d.CreateElement("element-d-1");
        MutableNode e2 = d.CreateElement("element-d-2");
        MutableNode outer = d.CreateElement("div");
        MutableNode sub = d.CreateElement("span");
        sub.AttachShadow(Open(null, set: false));
        MutableNode subSub = d.CreateElement("span");
        subSub.AttachShadow(Open(null, set: false));
        outer.AppendChild(sub);
        sub.ShadowRoot.AppendChild(e1);
        sub.ShadowRoot.AppendChild(subSub);
        subSub.ShadowRoot.AppendChild(e2);
        var d1 = new Plain("element-d-1");
        var d2 = new Plain("element-d-2");
        d.CustomElements.Define(d1);
        d.CustomElements.Define(d2);
        Assert.False(IsInstance(d, e1, d1));
        d.CustomElements.Upgrade(outer);
        Assert.True(IsInstance(d, e1, d1));
        Assert.True(IsInstance(d, e2, d2));
    }

    [Fact]
    public void Upgrade_does_not_reach_elements_in_template_contents()
    {
        MutableDocument d = Page("");
        MutableNode template = d.CreateElement("template");
        template.SetInnerHtml("<div><element-c-1></element-c-1><element-c-2><element-c-3></element-c-3></element-c-2></div><element-c-5></element-c-5>");
        MutableNode c1 = Q(template.TemplateContent, "element-c-1");
        MutableNode c3 = Q(template.TemplateContent, "element-c-3");
        var defs = new[] { new Plain("element-c-1"), new Plain("element-c-2"), new Plain("element-c-3"), new Plain("element-c-5") };
        foreach (Plain def in defs)
        {
            d.CustomElements.Define(def);
        }

        Assert.False(IsInstance(d, c1, defs[0]));
        d.CustomElements.Upgrade(template); // the template element, not its content
        Assert.False(IsInstance(d, c1, defs[0]));
        d.CustomElements.Upgrade(template.TemplateContent);
        // The content belongs to a document with no registry, so no definition is found.
        Assert.False(IsInstance(d, c1, defs[0]));
        Assert.False(IsInstance(d, c3, defs[2]));
        Assert.Null(c1.CustomElementRegistry);
    }

    // ---- pseudo-class-defined.window.js (a null registry element stands for one of a document with no browsing context) ----

    [Fact]
    public void Defined_does_not_care_about_the_registry_and_follows_initialize()
    {
        MutableDocument d = Page("");
        MutableNode blah = d.CreateElement("blah", ElementNamespace.Html, null, null);
        Assert.True(d.CustomElements.IsDefined(blah));
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Initialize(blah);
        Same(registry, blah);
        Assert.True(d.CustomElements.IsDefined(blah)); // "uncustomized" :defined does not care about the registry

        CustomElementRegistry r2 = d.CreateScopedCustomElementRegistry();
        r2.Define(new Plain("sw-r2d2"));
        MutableNode custom = d.CreateElement("sw-r2d2", ElementNamespace.Html, null, r2);
        Same(r2, custom);
        Assert.True(d.CustomElements.IsDefined(custom)); // "custom" :defined does not care either

        MutableNode candidate = d.CreateElement("sw-r2d2", ElementNamespace.Html, null, null);
        Assert.False(d.CustomElements.IsDefined(candidate));
        r2.Initialize(candidate);
        Assert.True(d.CustomElements.IsDefined(candidate)); // applies after initialize
    }

    // ---- scoped-registry-append.html (the tests that move nodes between a template's content, a shadow root and the document) ----

    [Fact]
    public void Appending_nodes_with_a_null_registry_within_the_document_does_not_set_the_registry()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry><a-b></a-b></template></div>");
        d.CustomElements.Define(new Plain("a-b"));
        MutableNode hostClone = d.CloneNode(Id(d, "host"), true);
        Assert.Null(hostClone.ShadowRoot.CustomElementRegistry);
        MutableNode candidate = Q(hostClone.ShadowRoot, "a-b");
        Assert.Null(candidate.CustomElementRegistry);
        Body(d).AppendChild(candidate); // connecting a candidate with a null registry does not set the registry
        Assert.Null(candidate.CustomElementRegistry);

        // With a scoped registry initialized on the root, the candidate keeps that registry when connected.
        MutableNode clone2 = d.CloneNode(Id(d, "host"), true);
        MutableNode candidate2 = Q(clone2.ShadowRoot, "a-b");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        registry.Initialize(clone2.ShadowRoot);
        Same(registry, candidate2);
        Body(d).AppendChild(candidate2);
        Same(registry, candidate2);

        // Inserting a candidate with a null registry into a root with a registry does not change it.
        MutableNode clone3 = d.CloneNode(Id(d, "host"), true);
        MutableNode clone4 = d.CloneNode(Id(d, "host"), true);
        MutableNode candidate3 = Q(clone3.ShadowRoot, "a-b");
        CustomElementRegistry r4 = d.CreateScopedCustomElementRegistry();
        r4.Initialize(clone4.ShadowRoot);
        clone4.ShadowRoot.AppendChild(candidate3);
        Assert.Null(candidate3.CustomElementRegistry);

        // Inserting the host of a root with a scoped registry does not change the root's registry.
        CustomElementRegistry r5 = d.CreateScopedCustomElementRegistry();
        MutableNode host = d.CreateElement("div");
        MutableNode root = host.AttachShadow(Open(r5, true, ShadowRootMode.Closed));
        Body(d).AppendChild(host);
        Same(r5, root);
    }

    [Fact]
    public void A_node_taken_out_of_template_content_gets_the_global_registry_when_it_is_inserted()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry><a-b></a-b></template></div><template id=t><a-b></a-b></template>");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode hostClone = d.CloneNode(Id(d, "host"), true);
        registry.Initialize(hostClone.ShadowRoot);
        Body(d).AppendChild(hostClone);
        MutableNode cloned = d.CloneNode(Id(d, "t").TemplateContent.FirstChild, true);
        Assert.Null(cloned.CustomElementRegistry); // cloned from a template: a null registry
        hostClone.ShadowRoot.AppendChild(cloned);
        Same(d.CustomElements, cloned); // into a scoped shadow root: set to the global registry

        // Adopted into the document first, then moved into the scoped root: it keeps the global registry.
        MutableNode cloned2 = d.CloneNode(Id(d, "t").TemplateContent.FirstChild, true);
        Body(d).AppendChild(cloned2);
        Same(d.CustomElements, cloned2);
        hostClone.ShadowRoot.AppendChild(cloned2);
        Same(d.CustomElements, cloned2);
    }

    private const string Template1 = "<template id=template-1><div id=template-host-1><template shadowrootmode=open shadowrootclonable><x-foo><x-foo></x-foo></x-foo></template></div></template>";
    private const string Template2 = "<template id=template-2><div id=template-host-2><template shadowrootmode=open shadowrootclonable shadowrootcustomelementregistry><x-foo><x-foo></x-foo></x-foo></template></div></template>";

    [Fact]
    public void Declarative_roots_in_cloned_template_content_gain_or_keep_registries_when_adopted()
    {
        MutableDocument d = Page(Template1 + Template2);
        var xfoo = new Plain("x-foo");
        d.CustomElements.Define(xfoo);

        // Without shadowrootcustomelementregistry: the root and the elements gain the global registry, and are upgraded.
        MutableNode clone1 = d.CloneNode(Id(d, "template-1").TemplateContent, true);
        Body(d).AppendChild(clone1);
        MutableNode host1 = Id(d, "template-host-1");
        MutableNode shadow1 = host1.ShadowRoot;
        Same(d.CustomElements, shadow1);
        MutableNode outer = Q(shadow1, "x-foo");
        Same(d.CustomElements, outer);
        Assert.True(IsInstance(d, outer, xfoo));
        Same(d.CustomElements, outer.FirstChild);
        Assert.True(IsInstance(d, outer.FirstChild, xfoo));

        // With it: the root stays null, and so do the elements, which are not upgraded.
        MutableNode clone2 = d.CloneNode(Id(d, "template-2").TemplateContent, true);
        Body(d).AppendChild(clone2);
        MutableNode shadow2 = Id(d, "template-host-2").ShadowRoot;
        Assert.Null(shadow2.CustomElementRegistry);
        MutableNode outer2 = Q(shadow2, "x-foo");
        Assert.Null(outer2.CustomElementRegistry);
        Assert.False(IsInstance(d, outer2, xfoo));
        Assert.Null(outer2.FirstChild.CustomElementRegistry);
        Assert.False(IsInstance(d, outer2.FirstChild, xfoo));
    }

    [Fact]
    public void Adopted_null_registry_elements_take_the_effective_global_registry_of_their_parent()
    {
        MutableDocument d = Page(Template2);
        MutableNode clone = d.CloneNode(Id(d, "template-2").TemplateContent, true);
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode host = Q(clone, "div");
        registry.Initialize(host.ShadowRoot);
        MutableNode a = d.CreateElement("new-foo", ElementNamespace.Html, null, null);
        host.ShadowRoot.AppendChild(a);
        MutableNode b = d.CreateElement("new-foo", ElementNamespace.Html, null, null);
        Q(host.ShadowRoot, "x-foo").AppendChild(b);
        Body(d).AppendChild(clone);
        Assert.Null(a.CustomElementRegistry); // the effective global registry of a scoped parent is null
        Assert.Null(b.CustomElementRegistry);

        // A global element appended in the same way is global again after adoption.
        MutableNode clone2 = d.CloneNode(Id(d, "template-2").TemplateContent, true);
        MutableNode host2 = Q(clone2, "div");
        registry.Initialize(host2.ShadowRoot);
        MutableNode c = d.CreateElement("new-foo");
        host2.ShadowRoot.AppendChild(c);
        MutableNode e = d.CreateElement("new-foo");
        Q(host2.ShadowRoot, "x-foo").AppendChild(e);
        Body(d).AppendChild(clone2);
        Same(d.CustomElements, c);
        Same(d.CustomElements, e);
    }

    // ---- Element-innerHTML.html (the tests that do not need Range or outerHTML) ----

    private static MutableNode ConnectedShadowTree(MutableDocument d, CustomElementRegistry? registry)
    {
        MutableNode host = d.CreateElement("div");
        MutableNode shadow = host.AttachShadow(Open(registry, true, ShadowRootMode.Closed));
        Body(d).AppendChild(host);
        return shadow;
    }

    [Fact]
    public void InnerHtml_uses_the_registry_of_the_element_it_is_set_on()
    {
        MutableDocument d = Page("");
        d.CustomElements.Define(new Plain("some-element"));
        d.CustomElements.Define(new Plain("other-element"));
        d.CustomElements.Define(new Plain("new-element"));
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var scopedSome = new Plain("some-element");
        var scopedOther = new Plain("other-element");
        registry.Define(scopedSome);
        registry.Define(scopedOther);
        MutableNode someElement = d.CreateElement("some-element", ElementNamespace.Html, null, registry);
        Assert.True(IsInstance(d, someElement, scopedSome));
        someElement.SetInnerHtml("<other-element></other-element>");
        Assert.True(IsInstance(d, Q(someElement, "other-element"), scopedOther)); // on a disconnected element

        someElement.SetInnerHtml("<other-element id=\"foo\"><other-element id=\"bar\"><div id=\"baz\"><other-element id=\"nested-ce\"></other-element></div></other-element></other-element><div id=\"bux\"></div><another-element></another-element>");
        foreach (string name in new[] { "other-element", "div", "another-element" })
        {
            Same(registry, Q(someElement, name));
        }

        Assert.True(IsInstance(d, Q(someElement, "other-element"), scopedOther)); // nested descendants too
        MutableNode div = d.CreateElement("div", ElementNamespace.Html, null, registry);
        div.SetInnerHtml("<span></span>");
        Same(registry, Q(div, "span"));
    }

    [Fact]
    public void InnerHtml_on_an_inserted_element_keeps_using_the_registry_it_was_created_with()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry1 = d.CreateScopedCustomElementRegistry();
        CustomElementRegistry registry2 = d.CreateScopedCustomElementRegistry();
        var some = new Plain("some-element");
        var other1 = new Plain("other-element");
        var other2 = new Plain("other-element");
        registry1.Define(some);
        registry1.Define(other1);
        registry2.Define(other2);
        ConnectedShadowTree(d, registry1);
        MutableNode shadow2 = ConnectedShadowTree(d, registry2);
        MutableNode someElement = d.CreateElement("some-element", ElementNamespace.Html, null, registry1);
        someElement.SetInnerHtml("<other-element></other-element>");
        Assert.True(IsInstance(d, Q(someElement, "other-element"), other1));
        shadow2.AppendChild(someElement);
        someElement.SetInnerHtml("<other-element></other-element>");
        Assert.True(IsInstance(d, Q(someElement, "other-element"), other1));
        someElement.Remove();
        someElement.SetInnerHtml("<other-element></other-element>");
        Assert.True(IsInstance(d, Q(someElement, "other-element"), other1));
    }

    [Fact]
    public void InnerHtml_and_insertAdjacentHTML_in_a_null_registry_tree_make_null_registry_elements()
    {
        MutableDocument d = Page("<div id=host><template shadowrootmode=open shadowrootclonable=true shadowrootcustomelementregistry><new-element></new-element></template></div>");
        d.CustomElements.Define(new Plain("new-element"));
        MutableNode shadow = d.CloneNode(Id(d, "host"), true).ShadowRoot;
        MutableNode container = shadow.LastChild;
        while (container.Kind != NodeKind.Element)
        {
            container = container.PreviousSibling;
        }

        Assert.Null(container.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(container));
        container.SetInnerHtml("<new-element><new-element></new-element></new-element>");
        MutableNode outer = Q(container, "new-element");
        MutableNode inner = Q(outer, "new-element");
        Assert.Null(outer.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(outer));
        Assert.Null(inner.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(inner));

        MutableNode first = shadow.FirstChild;
        while (first.Kind != NodeKind.Element)
        {
            first = first.NextSibling;
        }

        first.InsertAdjacentHtml(InsertPosition.AfterEnd, "<new-element></new-element>");
        MutableNode last = shadow.LastChild;
        while (last.Kind != NodeKind.Element)
        {
            last = last.PreviousSibling;
        }

        Assert.Null(last.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(last));
    }

    [Fact]
    public void InnerHtml_on_a_template_uses_the_content_registry_and_adoption_gives_the_documents()
    {
        MutableDocument d = Page("");
        d.CustomElements.Define(new Plain("new-element"));
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var scoped = new Plain("new-element");
        registry.Define(scoped);
        MutableNode template = d.CreateElement("template", ElementNamespace.Html, null, registry);
        Same(registry, template);
        template.SetInnerHtml("<new-element><new-element></new-element></new-element>");
        MutableNode outer = Q(template.TemplateContent, "new-element");
        MutableNode inner = Q(outer, "new-element");
        Assert.Null(outer.CustomElementRegistry); // the content has no registry
        Body(d).AppendChild(outer);
        Same(d.CustomElements, outer); // adopted into the document
        Same(d.CustomElements, inner);
        Assert.False(IsInstance(d, outer, scoped));
    }

    [Fact]
    public void InsertAdjacentHtml_outside_the_element_uses_the_registry_of_the_containing_scope()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var scoped = new Plain("new-element");
        registry.Define(scoped);
        MutableNode div = Body(d).AppendChild(d.CreateElement("div", ElementNamespace.Html, null, registry));
        Same(registry, div);
        div.InsertAdjacentHtml(InsertPosition.BeforeBegin, "<new-element></new-element>");
        MutableNode before = div.PreviousSibling;
        Same(d.CustomElements, before); // not the element's registry
        Assert.False(IsInstance(d, before, scoped));
        div.InsertAdjacentHtml(InsertPosition.AfterEnd, "<new-element></new-element>");
        MutableNode after = div.NextSibling;
        Same(d.CustomElements, after);
        Assert.False(IsInstance(d, after, scoped));
        // And inside the element, the element's own.
        div.InsertAdjacentHtml(InsertPosition.BeforeEnd, "<new-element></new-element>");
        Same(registry, div.LastChild);
        Assert.True(IsInstance(d, div.LastChild, scoped));
    }

    // ---- ShadowRoot-innerHTML.html ----

    [Fact]
    public void ShadowRoot_innerHTML_uses_the_roots_scoped_registry()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var some = new Plain("some-element");
        var other = new Plain("other-element");
        registry.Define(some);
        registry.Define(other);
        MutableNode shadow = ConnectedShadowTree(d, registry);
        Assert.True(IsInstance(d, d.CreateElement("some-element", ElementNamespace.Html, null, registry), some));
        shadow.SetInnerHtml("<some-element></some-element><other-element></other-element>");
        Assert.True(IsInstance(d, Q(shadow, "some-element"), some));
        Same(registry, Q(shadow, "some-element"));
        Assert.True(IsInstance(d, Q(shadow, "other-element"), other));
        Same(registry, Q(shadow, "other-element"));
    }

    [Fact]
    public void ShadowRoot_innerHTML_prefers_the_scoped_registry_over_the_global_definition_of_the_name()
    {
        MutableDocument d = Page("");
        var global = new Plain("some-element");
        d.CustomElements.Define(global);
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var scoped = new Plain("some-element");
        registry.Define(scoped);
        MutableNode shadow = ConnectedShadowTree(d, registry);
        shadow.SetInnerHtml("<some-element></some-element>");
        Assert.True(IsInstance(d, Q(shadow, "some-element"), scoped));
        Same(registry, Q(shadow, "some-element"));
    }

    [Fact]
    public void ShadowRoot_innerHTML_does_not_upgrade_inside_a_template_and_makes_unknown_elements()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var some = new Plain("some-element");
        registry.Define(some);
        MutableNode shadow = ConnectedShadowTree(d, registry);
        shadow.SetInnerHtml("<some-element></some-element><template><some-element></some-element></template>");
        Assert.True(IsInstance(d, Q(shadow, "some-element"), some));
        Same(registry, Q(shadow, "some-element"));
        MutableNode inTemplate = Q(Q(shadow, "template").TemplateContent, "some-element");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(inTemplate));
        Assert.Null(inTemplate.CustomElementRegistry);

        CustomElementRegistry empty = d.CreateScopedCustomElementRegistry();
        MutableNode shadow2 = ConnectedShadowTree(d, empty);
        shadow2.SetInnerHtml("<someelement></someelement>");
        Assert.Equal(CustomElementState.Uncustomized, d.CustomElements.GetState(Q(shadow2, "someelement")));
        Same(empty, Q(shadow2, "someelement"));
    }

    // ---- template.window.js and the serialization of registries (HTML 13.3) ----

    [Fact]
    public void Serializing_roots_writes_shadowrootcustomelementregistry_when_the_root_differs_from_the_document()
    {
        MutableDocument d = Page("");
        MutableNode div = d.CreateElement("div");
        div.SetHtmlUnsafe("<span><template shadowrootmode=open shadowrootcustomelementregistry shadowrootserializable></template></span>");
        Assert.True(div.FirstChild.FirstChild.IsNull);
        Assert.Equal("<span><template shadowrootmode=\"open\" shadowrootserializable=\"\" shadowrootcustomelementregistry=\"\"></template></span>", div.GetHtml(true)); // a null registry root with a global registry host

        MutableNode plain = d.CreateElement("div");
        plain.SetHtmlUnsafe("<span><template shadowrootmode=open shadowrootserializable></template></span>");
        Same(d.CustomElements, plain.FirstChild.ShadowRoot);
        Assert.Equal("<span><template shadowrootmode=\"open\" shadowrootserializable=\"\"></template></span>", plain.GetHtml(true)); // global with global

        MutableNode third = d.CreateElement("div");
        third.SetHtmlUnsafe("<span><template shadowrootmode=open shadowrootcustomelementregistry shadowrootserializable></template></span>");
        d.CreateScopedCustomElementRegistry().Initialize(third.FirstChild.ShadowRoot);
        Assert.Equal("<span><template shadowrootmode=\"open\" shadowrootserializable=\"\" shadowrootcustomelementregistry=\"\"></template></span>", third.GetHtml(true)); // a scoped registry root with a global registry host

        MutableNode withScoped = d.CreateElement("div");
        MutableNode root = withScoped.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed) { Serializable = true, CustomElementRegistry = d.CreateScopedCustomElementRegistry(), CustomElementRegistryIsSet = true });
        Assert.NotNull(root.CustomElementRegistry);
        Assert.Equal("<template shadowrootmode=\"closed\" shadowrootserializable=\"\" shadowrootcustomelementregistry=\"\"></template>", withScoped.GetHtml(true));
    }

    [Fact]
    public void A_declarative_root_takes_its_default_registry_from_its_node_document_and_upgrades_after_adoption()
    {
        MutableDocument d = Page("");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        MutableNode element = d.CreateElement("a-b", ElementNamespace.Html, null, registry);
        element.SetHtmlUnsafe("<a-b><template shadowrootmode=\"open\"></template></a-b>");
        Same(registry, element.FirstChild); // the parser gives the element the registry of the node it is parsed into
        Same(d.CustomElements, element.FirstChild.ShadowRoot); // the root's default is its node document's registry

        int connected = 0;
        var def = new ConnectedCounter("declarative-shadow-upgrade-el", () => connected++);
        d.CustomElements.Define(def);
        MutableNode template = d.CreateElement("template");
        template.SetHtmlUnsafe("<div><template shadowrootmode=\"open\"><declarative-shadow-upgrade-el></declarative-shadow-upgrade-el></template></div>");
        Body(d).AppendChild(template.TemplateContent); // the content's children move into the document
        MutableNode host = Body(d).LastChild;
        MutableNode el = Q(host.ShadowRoot, "declarative-shadow-upgrade-el");
        Assert.True(IsInstance(d, el, def));
        Assert.Equal(1, connected);
    }

    private sealed class ConnectedCounter(string name, Action onConnected) : CustomElementDefinition(name)
    {
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Connected;

        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

        public override void Connected(MutableNode element) => onConnected();
    }

    // ---- scoped-custom-element-registry-customelementregistry-attribute.html (the single-document tests) ----

    private const string AttributeMarkup =
        "<div id=\"builtin-with-attr\" customelementregistry></div><custom-elem id=\"candidate-with-attr\" customelementregistry></custom-elem>" +
        "<div id=\"parent-with-attr\" customelementregistry><div id=\"child-of-attr\"></div><custom-elem id=\"candidate-child-of-attr\"></custom-elem>" +
        "<div id=\"nested-parent\"><custom-elem id=\"deep-nested-candidate\"></custom-elem></div></div>" +
        "<div id=\"builtin-without-attr\"></div><custom-elem id=\"candidate-without-attr\"></custom-elem>" +
        "<upgrade-elem id=\"upgrade-with-attr\" customelementregistry></upgrade-elem><upgrade-elem id=\"upgrade-without-attr\"></upgrade-elem>";

    [Fact]
    public void The_parser_gives_elements_with_the_customelementregistry_attribute_and_their_descendants_a_null_registry()
    {
        MutableDocument d = Page(AttributeMarkup);
        foreach (string id in new[] { "builtin-with-attr", "candidate-with-attr", "parent-with-attr", "child-of-attr", "candidate-child-of-attr", "nested-parent", "deep-nested-candidate", "upgrade-with-attr" })
        {
            Assert.Null(Id(d, id).CustomElementRegistry);
        }

        foreach (string id in new[] { "builtin-without-attr", "candidate-without-attr", "upgrade-without-attr" })
        {
            Same(d.CustomElements, Id(d, id));
        }

        // Defining in the global registry upgrades only the elements without the attribute.
        var def = new Plain("upgrade-elem");
        d.CustomElements.Define(def);
        Assert.False(IsInstance(d, Id(d, "upgrade-with-attr"), def));
        Assert.True(IsInstance(d, Id(d, "upgrade-without-attr"), def));
    }

    [Fact]
    public void Setting_the_attribute_after_creation_does_not_change_the_registry_and_clones_keep_null()
    {
        foreach (string name in new[] { "div", "a-b" })
        {
            MutableDocument d = Page("");
            MutableNode element = d.CreateElement(name);
            Same(d.CustomElements, element);
            element.SetAttribute("customelementregistry", "");
            Same(d.CustomElements, element); // after parsing finished it does not set a null registry

            MutableNode nullElement = d.CreateElement(name, ElementNamespace.Html, null, null);
            Assert.Null(nullElement.CustomElementRegistry);
            Assert.Null(d.CloneNode(nullElement, false).CustomElementRegistry);
            Body(d).SetHtmlUnsafe($"<{name} customelementregistry></{name}>");
            MutableNode parsed = Q(Body(d), name);
            Assert.Null(parsed.CustomElementRegistry);
            Assert.Null(d.CloneNode(parsed, true).CustomElementRegistry);
        }
    }

    [Fact]
    public void Descendants_of_an_element_with_a_null_registry_use_it_and_the_attribute_in_a_constructor_changes_nothing()
    {
        MutableDocument d = Page("");
        d.CustomElements.Define(new Plain("c-d"));
        MutableNode container = d.CreateElement("div", ElementNamespace.Html, null, null);
        container.SetInnerHtml("<a-b><c-d></c-d><e-f customelementregistry></e-f></a-b>");
        Assert.Null(Q(container, "a-b").CustomElementRegistry);
        Assert.Null(Q(container, "c-d").CustomElementRegistry);
        Assert.Null(Q(container, "e-f").CustomElementRegistry);

        MutableNode candidate = d.CreateElement("a-b");
        Body(d).SetHtmlUnsafe("<a-b></a-b>");
        Same(d.CustomElements, Q(Body(d), "a-b"));
        CustomElementRegistry? during = null;
        var def = new Plain("a-b") { OnConstruct = e => { e.SetAttribute("customelementregistry", ""); during = e.CustomElementRegistry; e.RemoveAttribute("customelementregistry"); } };
        d.CustomElements.Define(def);
        Assert.Same(d.CustomElements, during);
        Same(d.CustomElements, Q(Body(d), "a-b"));
        d.CustomElements.Upgrade(candidate);
        Assert.Same(d.CustomElements, during);
        Same(d.CustomElements, candidate);
    }

    // ---- scoped-custom-element-registry-customelementregistry-attribute-in-xhtml.xhtml ----
    // The file defines c-d from a script before the parser reaches the elements. A document made by ParseXml runs no script, so the same two
    // states are made by defining c-d on the parsed document afterwards: an element with the attribute stays a null-registry candidate.

    [Fact]
    public void The_XML_parser_gives_an_element_with_customelementregistry_a_null_registry()
    {
        // The attribute gives these elements a null registry that stays null, so a definition on the document's global registry never upgrades them.
        MutableDocument d = MutableDocument.ParseXml(
            "<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><div id=\"container\"><a-b customelementregistry=\"\"/><c-d customelementregistry=\"\"/></div></body></html>",
            "application/xhtml+xml");
        var def = new Plain("c-d");
        d.CustomElements.Define(def);
        MutableNode container = Id(d, "container");
        Assert.Null(Q(container, "a-b").CustomElementRegistry);
        MutableNode cd = Q(container, "c-d");
        Assert.Null(cd.CustomElementRegistry);
        Assert.False(IsInstance(d, cd, def));
    }

    [Fact]
    public void The_XML_fragment_parser_gives_an_element_with_customelementregistry_a_null_registry()
    {
        // Only the marked half of the file is translated here.
        MutableDocument d = MutableDocument.ParseXml("<html xmlns=\"http://www.w3.org/1999/xhtml\"><body><div id=\"container\"/></body></html>", "application/xhtml+xml");
        _ = d.CustomElements;
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var def = new Plain("c-d");
        registry.Define(def);
        MutableNode container = Id(d, "container");
        container.SetInnerXml("<a-b customelementregistry=\"\"><c-d/></a-b>");
        Assert.Null(Q(container, "a-b").CustomElementRegistry);
        Assert.Null(Q(container, "c-d").CustomElementRegistry); // inside a marked element
        container.SetInnerXml("<c-d customelementregistry=\"\"/>");
        Assert.Null(Q(container, "c-d").CustomElementRegistry);
        Assert.False(IsInstance(d, Q(container, "c-d"), def));
        registry.Initialize(container); // an explicit initialize still gives a null-registry tree its registry (HTML 4.13.4)
        Same(registry, Q(container, "c-d"));
    }

    // ---- the parser's hook (HTML 13.2.6.1) ----

    [Fact]
    public void CreateElementForToken_gives_the_element_the_registry_of_the_node_it_goes_into()
    {
        MutableDocument d = Page("<div id=host><template id=t></template></div>");
        CustomElementRegistry registry = d.CreateScopedCustomElementRegistry();
        var def = new Plain("x-tok");
        registry.Define(def);
        d.CustomElements.Define(new Plain("x-tok"));
        MutableNode shadow = Id(d, "host").AttachShadow(Open(registry));
        MutableNode inShadow = d.CustomElements.CreateElementForToken("x-tok", ElementNamespace.Html, [], shadow);
        Same(registry, inShadow);
        Assert.True(IsInstance(d, inShadow, def)); // constructed synchronously by the scoped definition
        MutableNode inDocument = d.CustomElements.CreateElementForToken("x-tok", ElementNamespace.Html, [], Body(d));
        Same(d.CustomElements, inDocument);
        MutableNode inTemplate = d.CustomElements.CreateElementForToken("x-tok", ElementNamespace.Html, [], Id(d, "t").TemplateContent);
        Assert.Null(inTemplate.CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(inTemplate));
        MutableNode marked = d.CustomElements.CreateElementForToken("x-tok", ElementNamespace.Html, [new MutableAttr(AttributeNamespace.None, "customelementregistry", "")]);
        Assert.Null(marked.CustomElementRegistry); // the attribute: null, and kept null
        Assert.Null(d.CloneNode(marked, false).CustomElementRegistry);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(marked));
    }
}
