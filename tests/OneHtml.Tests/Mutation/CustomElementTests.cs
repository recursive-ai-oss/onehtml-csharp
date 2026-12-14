using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// Custom elements at the DOM level: the registry, upgrades, the reactions stack, customized built-ins, form-associated callbacks and
/// <c>ElementInternals</c>. Each test names the web-platform-tests file (pin ffc4686d) whose DOM-level assertions it translates; the
/// JavaScript-language parts of those files (class and prototype semantics, <c>new.target</c>, realms, Proxy traps) are not translated.
/// </summary>
public class CustomElementTests
{
    internal sealed record Entry(string Type, string? Name = null, string? Old = null, string? New = null, AttributeNamespace Ns = AttributeNamespace.None, string? Extra = null);

    // A definition that records what the host would see.
    internal sealed class Def : CustomElementDefinition
    {
        private readonly string[] _observed;
        private readonly bool _face;

        public Def(string name, string? extends = null, string[]? observed = null, bool face = false)
            : base(name, extends)
        {
            _observed = observed ?? [];
            _face = face;
        }

        public List<Entry> Log { get; } = [];
        public Action<MutableNode>? OnConstruct { get; set; }
        public Action<MutableNode>? OnConnected { get; set; }
        public Func<MutableDocument, MutableNode>? Override { get; set; }
        public bool NoInternals { get; set; }
        public bool NoShadow { get; set; }

        public override IReadOnlyCollection<string> ObservedAttributes => _observed;
        public override CustomElementCallbacks Callbacks => (CustomElementCallbacks)255;
        public override bool FormAssociated => _face;
        public override bool DisableInternals => NoInternals;
        public override bool DisableShadow => NoShadow;

        public IEnumerable<string> Types => Log.Select(e => e.Type);

        public List<string> Take()
        {
            List<string> t = [.. Types];
            Log.Clear();
            return t;
        }

        public override MutableNode Construct(MutableDocument document)
        {
            if (Override is { } o)
            {
                return o(document);
            }

            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            Log.Add(new Entry("constructed"));
            OnConstruct?.Invoke(e);
            return e;
        }

        public override void Connected(MutableNode element)
        {
            Log.Add(new Entry("connected"));
            OnConnected?.Invoke(element);
        }
        public override void Disconnected(MutableNode element) => Log.Add(new Entry("disconnected"));

        public override void Adopted(MutableNode element, MutableDocument oldDocument, MutableDocument newDocument) => Log.Add(new Entry("adopted"));

        public override void AttributeChanged(MutableNode element, string localName, string? oldValue, string? newValue, AttributeNamespace ns) =>
            Log.Add(new Entry("attributeChanged", localName, oldValue, newValue, ns));

        public override void FormAssociatedCallback(MutableNode element, MutableNode form) =>
            Log.Add(new Entry("formAssociated", Extra: form.IsNull ? null : form.GetAttribute("id")));

        public override void FormReset(MutableNode element) => Log.Add(new Entry("formReset"));
        public override void FormDisabled(MutableNode element, bool disabled) => Log.Add(new Entry("formDisabled", Extra: disabled ? "true" : "false"));
        public override void FormStateRestore(MutableNode element, object? state, string mode) => Log.Add(new Entry("formStateRestore", Extra: mode + ":" + state));
    }

    private static int s_counter;

    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    // define_new_custom_element of the WPT helpers.
    private static Def DefineNew(MutableDocument d, params string[] observed)
    {
        var def = new Def("x-w" + Interlocked.Increment(ref s_counter), observed: observed);
        d.CustomElements.Define(def);
        return def;
    }

    private static MutableNode Body(MutableDocument d)
    {
        MutableNode n = d.DocumentElement.FirstChild;
        while (n.LocalName != "body")
        {
            n = n.NextSibling;
        }

        return n;
    }

    private static MutableNode Container(MutableDocument d)
    {
        MutableNode c = d.CreateElement("div");
        c.AppendChild(d.CreateElement("div"));
        Body(d).AppendChild(c);
        return c;
    }

    private static void ThrowsKind(DomExceptionKind kind, Action a)
    {
        DomException e = Assert.Throws<DomException>(a);
        Assert.Equal(kind, e.Kind);
    }

    // ---- CustomElementRegistry.html, registries/valid-custom-element-names.html ----

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("a-Bc")]
    [InlineData("annotation-xml")]
    [InlineData("color-profile")]
    [InlineData("font-face")]
    [InlineData("font-face-src")]
    [InlineData("font-face-uri")]
    [InlineData("font-face-format")]
    [InlineData("font-face-name")]
    [InlineData("missing-glyph")]
    [InlineData("1-a")]
    [InlineData("a-b c")]
    public void Define_with_an_invalid_name_throws_SyntaxError(string name)
    {
        MutableDocument d = Doc("");
        ThrowsKind(DomExceptionKind.SyntaxError, () => d.CustomElements.Define(new Def(name)));
        Assert.Equal(0, d.CustomElements.Count);
    }

    [Theory]
    [InlineData("a-b")]
    [InlineData("a-")]
    [InlineData("x-a.b_c")]
    [InlineData("a-\u00e9")]
    [InlineData("a-\U0001F600")]
    [InlineData("math-a")]
    public void Define_accepts_valid_names(string name)
    {
        MutableDocument d = Doc("");
        d.CustomElements.Define(new Def(name));
        Assert.NotNull(d.CustomElements.Get(name));
    }

    [Fact]
    public void Define_twice_and_define_with_a_used_constructor_throw_NotSupportedError()
    {
        MutableDocument d = Doc("");
        CustomElementRegistry r = d.CustomElements;
        object ctor = new();
        r.Define(new IdDef("some-custom-element", ctor));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => r.Define(new IdDef("some-custom-element", new object())));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => r.Define(new IdDef("some-other-element", ctor)));
        Assert.Equal(1, r.Count);
        Assert.Equal("some-custom-element", r.GetName(ctor));
        Assert.Null(r.GetName(new object()));
    }

    private sealed class IdDef(string name, object identity, string? extends = null) : CustomElementDefinition(name, extends)
    {
        public override object ConstructorIdentity => identity;
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
    }

    [Fact]
    public void Define_throws_while_the_definition_running_flag_is_set()
    {
        MutableDocument d = Doc("");
        d.CustomElements.DefinitionRunning = true;
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.Define(new Def("a-b")));
        d.CustomElements.DefinitionRunning = false;
        d.CustomElements.Define(new Def("a-b"));
    }

    [Fact]
    public void Define_a_definition_in_two_registries_is_refused()
    {
        MutableDocument d1 = Doc("");
        MutableDocument d2 = Doc("");
        var def = new Def("a-b");
        d1.CustomElements.Define(def);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d2.CustomElements.Define(def));
    }

    // ---- registries/define-customized-builtins.html, CustomElementRegistry.html (extends) ----

    [Theory]
    [InlineData("my-builtin")]
    [InlineData("bgsound")]
    [InlineData("blink")]
    [InlineData("isindex")]
    [InlineData("foo")]
    public void Define_extends_a_valid_custom_name_or_an_unknown_element_throws(string extends)
    {
        MutableDocument d = Doc("");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.Define(new Def("a-b", extends)));
    }

    [Fact]
    public void Define_extends_a_known_element_works_and_getters_report_it()
    {
        MutableDocument d = Doc("");
        var def = new Def("my-button", "button");
        d.CustomElements.Define(def);
        Assert.Equal("button", def.LocalName);
        Assert.True(def.IsCustomizedBuiltIn);
        Assert.Same(def, d.CustomElements.Get("my-button"));
        Assert.Null(d.CustomElements.Get("button"));
    }

    [Fact]
    public void Define_calls_the_defined_hook_and_reads_the_data_once()
    {
        MutableDocument d = Doc("");
        var seen = new List<string>();
        d.CustomElements.Defined = x => seen.Add(x.Name);
        var def = new Def("a-b", observed: ["id"]);
        d.CustomElements.Define(def);
        Assert.Equal(["a-b"], seen);
        Assert.Contains("id", def.Observed());
    }

    // ---- Document-createElement.html, parser/parser-constructs-custom-elements.html ----

    [Fact]
    public void CreateElement_constructs_a_defined_autonomous_element_synchronously()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d);
        MutableNode e = d.CreateElement(def.Name);
        Assert.Equal(["constructed"], def.Take());
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(e));
        Assert.Same(def, d.CustomElements.GetDefinition(e));
        Assert.Equal(def.Name, e.LocalName);
        Assert.True(d.CustomElements.IsDefined(e));
    }

    [Fact]
    public void CreateElement_of_an_undefined_name_is_undefined_until_defined_and_inserted()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("x-later");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(e));
        Assert.False(d.CustomElements.IsDefined(e));
        var def = new Def("x-later");
        d.CustomElements.Define(def);
        Assert.Empty(def.Log); // not connected, so define does not reach it
        Body(d).AppendChild(e);
        Assert.Equal(["constructed", "connected"], def.Take());
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(e));
    }

    [Fact]
    public void CreateElement_of_a_plain_name_is_uncustomized_and_defined()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("div");
        Assert.Equal(CustomElementState.Uncustomized, d.CustomElements.GetState(e));
        Assert.True(d.CustomElements.IsDefined(e));
        MutableNode s = d.CreateElement("x-svg", ElementNamespace.Svg);
        Assert.Equal(CustomElementState.Uncustomized, d.CustomElements.GetState(s));
    }

    [Fact]
    public void CreateElement_where_the_constructor_throws_gives_a_failed_element_and_reports()
    {
        MutableDocument d = Doc("");
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        Def def = DefineNew(d);
        def.Override = _ => throw new InvalidOperationException("boom");
        MutableNode e = d.CreateElement(def.Name);
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(e));
        Assert.Single(reported);
        Assert.False(d.CustomElements.IsDefined(e));
    }

    [Fact]
    public void CreateElement_without_a_reporter_rethrows_the_constructor_exception()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d);
        def.Override = _ => throw new InvalidOperationException("boom");
        Assert.Throws<InvalidOperationException>(() => d.CreateElement(def.Name));
    }

    [Fact]
    public void CreateElement_checks_what_the_constructor_returned()
    {
        MutableDocument d = Doc("");
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        Def def = DefineNew(d);
        MutableNode withAttr = default;
        def.Override = doc =>
        {
            withAttr = doc.CustomElements.ConstructHtmlElement(def);
            withAttr.SetAttribute("a", "b");
            return withAttr;
        };
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(d.CreateElement(def.Name)));
        def.Override = doc =>
        {
            MutableNode e = doc.CustomElements.ConstructHtmlElement(def);
            e.AppendChild(doc.CreateTextNode("x"));
            return e;
        };
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(d.CreateElement(def.Name)));
        def.Override = doc =>
        {
            MutableNode e = doc.CustomElements.ConstructHtmlElement(def);
            Body(doc).AppendChild(e);
            return e;
        };
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(d.CreateElement(def.Name)));
        def.Override = doc => doc.CreateElement("div");
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(d.CreateElement(def.Name)));
        def.Override = _ => default;
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(d.CreateElement(def.Name)));
        def.Override = _ => Doc("").CreateElement(def.Name);
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(d.CreateElement(def.Name)));
        Assert.Equal(6, reported.Count);
        Assert.All(reported, e => Assert.True(e is DomException));
        Assert.Equal(DomExceptionKind.NotSupportedError, ((DomException)reported[0]).Kind);
    }

    // ---- htmlconstructor: the "already constructed" marker ----

    [Fact]
    public void The_html_element_constructor_returns_the_upgrading_element_once()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("x-up");
        Body(d).AppendChild(e);
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        var def = new Def("x-up");
        MutableNode first = default;
        def.Override = doc =>
        {
            first = doc.CustomElements.ConstructHtmlElement(def);
            doc.CustomElements.ConstructHtmlElement(def); // second super(): already constructed
            return first;
        };
        d.CustomElements.Define(def);
        Assert.Equal(e, first);
        Assert.Single(reported);
        Assert.Equal(DomExceptionKind.TypeError, ((DomException)reported[0]).Kind);
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(e));
    }

    [Fact]
    public void ConstructHtmlElement_for_a_definition_of_another_registry_is_a_TypeError()
    {
        MutableDocument d1 = Doc("");
        MutableDocument d2 = Doc("");
        var def = new Def("a-b");
        d1.CustomElements.Define(def);
        ThrowsKind(DomExceptionKind.TypeError, () => d2.CustomElements.ConstructHtmlElement(def));
        ThrowsKind(DomExceptionKind.TypeError, () => d2.CustomElements.ConstructHtmlElement(new Def("c-d")));
    }

    [Fact]
    public void ConstructHtmlElement_with_an_empty_stack_makes_a_custom_element()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d);
        MutableNode e = d.CustomElements.ConstructHtmlElement(def);
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(e));
        Assert.Equal(def.Name, e.LocalName);
        Assert.True(e.Parent.IsNull);
    }

    // ---- upgrading.html, upgrading/*.html ----

    [Fact]
    public void Define_upgrades_connected_candidates_in_tree_order()
    {
        MutableDocument d = Doc("<x-ord id=a></x-ord><div><x-ord id=b></x-ord></div><x-ord id=c></x-ord>");
        var order = new List<string?>();
        var def = new Def("x-ord");
        def.OnConstruct = e => order.Add(e.GetAttribute("id"));
        d.CustomElements.Define(def);
        Assert.Equal(["a", "b", "c"], order);
        Assert.All(order, id => Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(Find(d, id!))));
    }

    [Fact]
    public void Define_does_not_upgrade_detached_elements_but_Upgrade_does()
    {
        MutableDocument d = Doc("");
        MutableNode host = d.CreateElement("div");
        MutableNode inner = d.CreateElement("x-det");
        host.AppendChild(inner);
        var def = new Def("x-det");
        d.CustomElements.Define(def);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(inner));
        d.CustomElements.Upgrade(host);
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(inner));
        Assert.Equal(["constructed"], def.Take()); // detached: no connected callback
    }

    [Fact]
    public void An_upgrade_queues_attribute_changes_then_connected_after_construction()
    {
        MutableDocument d = Doc("<x-attrs id=e title=t lang=en></x-attrs>");
        var def = new Def("x-attrs", observed: ["title", "id"]);
        d.CustomElements.Define(def);
        Assert.Equal(["constructed", "attributeChanged", "attributeChanged", "connected"], def.Take().ToList());
    }

    [Fact]
    public void Upgrade_log_order_for_attributes_follows_the_attribute_list()
    {
        MutableDocument d = Doc("<x-ord2 id=e title=t></x-ord2>");
        var def = new Def("x-ord2", observed: ["title", "id"]);
        d.CustomElements.Define(def);
        Assert.Equal(["id", "title"], def.Log.Where(l => l.Type == "attributeChanged").Select(l => l.Name));
        Assert.Equal([null, null], def.Log.Where(l => l.Type == "attributeChanged").Select(l => l.Old));
        Assert.Equal(["e", "t"], def.Log.Where(l => l.Type == "attributeChanged").Select(l => l.New));
    }

    [Fact]
    public void A_failing_upgrade_empties_the_queue_and_marks_the_element_failed()
    {
        MutableDocument d = Doc("<x-fail id=e title=t></x-fail>");
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        var def = new Def("x-fail", observed: ["title"]);
        def.Override = _ => throw new InvalidOperationException("no");
        d.CustomElements.Define(def);
        MutableNode e = Find(d, "e");
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(e));
        Assert.Null(d.CustomElements.GetDefinition(e));
        Assert.Single(reported);
        Assert.Empty(def.Log); // the queued attributeChanged and connected were dropped
        e.SetAttribute("title", "x");
        Assert.Empty(def.Log); // a failed element never gets callbacks
    }

    [Fact]
    public void An_upgrade_whose_constructor_returns_another_element_fails()
    {
        MutableDocument d = Doc("<x-ret id=e></x-ret>");
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        var def = new Def("x-ret");
        def.Override = doc =>
        {
            doc.CustomElements.ConstructHtmlElement(def);
            return doc.CreateElement("x-other");
        };
        d.CustomElements.Define(def);
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(Find(d, "e")));
        Assert.Equal(DomExceptionKind.TypeError, ((DomException)reported.Single()).Kind);
    }

    [Fact]
    public void A_constructor_that_creates_elements_of_its_own_name_during_an_upgrade_takes_the_construction_stack()
    {
        // createElement-reentrant-construction.window.js: the inner construction finds the stack non-empty, so it receives the element being upgraded.
        MutableDocument d = Doc("<x-re id=e></x-re>");
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        var def = new Def("x-re");
        int depth = 0;
        def.Override = doc =>
        {
            MutableNode self = doc.CustomElements.ConstructHtmlElement(def);
            if (depth++ == 0)
            {
                doc.CreateElement("x-re"); // a second construction while the first is running
            }

            return self;
        };
        d.CustomElements.Define(def);
        Assert.Single(reported); // the inner createElement returned the same element, which already has no valid state to be reused
    }

    [Fact]
    public void Elements_made_by_fragment_parsing_upgrade_when_inserted_in_a_connected_tree()
    {
        // upgrading/upgrading-parser-created-element.html, reactions testInsertingMarkup
        MutableDocument d = Doc("");
        Container(d);
        Def def = DefineNew(d, "title");
        MutableNode c = Body(d).LastChild;
        c.SetInnerHtml($"<{def.Name} id=hello title=hi></{def.Name}>");
        Assert.Equal(["constructed", "attributeChanged", "connected"], def.Take());
    }

    [Fact]
    public void Elements_parsed_into_a_detached_container_wait_for_a_connected_insertion()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d);
        MutableNode c = d.CreateElement("div");
        c.SetInnerHtml($"<{def.Name}></{def.Name}>");
        Assert.Equal(["constructed"], def.Take()); // fragment parsing queued the upgrade; no connected callback
        Body(d).AppendChild(c);
        Assert.Equal(["connected"], def.Take());
    }

    [Fact]
    public void Elements_in_template_content_are_not_upgraded()
    {
        // connected-callbacks-template.html
        MutableDocument d = Doc("<template id=t></template>");
        Def def = DefineNew(d);
        MutableNode t = Find(d, "t");
        t.TemplateContent.AppendChild(d.ParseFragment($"<{def.Name}></{def.Name}>", t));
        Assert.Empty(def.Log);
        MutableNode inner = t.TemplateContent.FirstChild;
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(inner));
        Body(d).AppendChild(d.CloneNode(inner, true));
        Assert.Equal(["constructed", "connected"], def.Take());
    }

    // ---- reactions/Node.html, ChildNode.html, ParentNode.html, Element.html (testNodeConnector, testNodeDisconnector) ----

    private static void Connector(Action<MutableNode, MutableNode> op)
    {
        MutableDocument d = Doc("");
        MutableNode container = Container(d);
        Def def = DefineNew(d);
        MutableNode instance = d.CreateElement(def.Name);
        Assert.Equal(["constructed"], def.Take());
        op(container, instance);
        Assert.Equal(["connected"], def.Take());
        // And back out: removing it is a disconnected reaction.
        instance.Remove();
        Assert.Equal(["disconnected"], def.Take());
    }

    [Fact]
    public void AppendChild_enqueues_a_connected_reaction() => Connector((c, e) => c.AppendChild(e));

    [Fact]
    public void InsertBefore_enqueues_a_connected_reaction() => Connector((c, e) => c.InsertBefore(e, c.FirstChild));

    [Fact]
    public void PrependChild_enqueues_a_connected_reaction() => Connector((c, e) => c.PrependChild(e));

    [Fact]
    public void ReplaceChild_enqueues_a_connected_reaction() => Connector((c, e) => c.ReplaceChild(e, c.FirstChild));

    [Fact]
    public void ReplaceChildren_enqueues_a_connected_reaction() => Connector((c, e) => c.ReplaceChildren([e]));

    [Fact]
    public void A_fragment_insert_enqueues_connected_in_tree_order()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        MutableNode f = d.CreateDocumentFragment();
        MutableNode a = d.CreateElement(def.Name);
        MutableNode b = d.CreateElement(def.Name);
        a.SetAttribute("id", "a");
        b.SetAttribute("id", "b");
        f.AppendChild(a);
        f.AppendChild(b);
        def.Take();
        var order = new List<string?>();
        def.OnConstruct = null;
        c.AppendChild(f);
        Assert.Equal(["connected", "connected"], def.Take());
    }

    private static readonly int[] s_hows = [0, 1, 2, 3];

    [Fact]
    public void RemoveChild_Remove_and_ReplaceChild_enqueue_disconnected()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        foreach (int how in s_hows)
        {
            MutableNode e = d.CreateElement(def.Name);
            c.AppendChild(e);
            Assert.Equal(["constructed", "connected"], def.Take());
            switch (how)
            {
                case 0:
                    c.RemoveChild(e);
                    break;
                case 1:
                    e.Remove();
                    break;
                case 2:
                    c.ReplaceChild(d.CreateElement("p"), e);
                    break;
                default:
                    c.ReplaceChildren([]);
                    break;
            }

            Assert.Equal(["disconnected"], def.Take());
            c.AppendChild(d.CreateElement("div"));
        }
    }

    [Fact]
    public void A_removed_subtree_disconnects_every_custom_descendant_in_tree_order()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        MutableNode wrap = d.CreateElement("div");
        MutableNode a = d.CreateElement(def.Name);
        MutableNode b = d.CreateElement(def.Name);
        wrap.AppendChild(a);
        a.AppendChild(b);
        c.AppendChild(wrap);
        def.Take();
        wrap.Remove();
        Assert.Equal(["disconnected", "disconnected"], def.Take());
        // Moving it inside a disconnected tree is silent.
        c.AppendChild(wrap);
        def.Take();
        MutableNode other = d.CreateElement("div");
        other.AppendChild(wrap);
        Assert.Equal(["disconnected", "disconnected"], def.Take());
        wrap.Remove();
        Assert.Empty(def.Log);
    }

    [Fact]
    public void Moving_a_custom_element_within_the_document_disconnects_then_connects()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        MutableNode e = d.CreateElement(def.Name);
        c.AppendChild(e);
        def.Take();
        c.AppendChild(e); // moved to the end of the same parent
        Assert.Equal(["disconnected", "connected"], def.Take());
    }

    [Fact]
    public void Insert_into_a_detached_tree_is_silent()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d);
        MutableNode e = d.CreateElement(def.Name);
        def.Take();
        d.CreateElement("div").AppendChild(e);
        Assert.Empty(def.Log);
    }

    // ---- reactions testInsertingMarkup / ParentNode / Element (innerHTML, insertAdjacentHTML) ----

    [Fact]
    public void SetInnerHtml_and_InsertAdjacentHtml_construct_and_connect_new_elements()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        c.SetInnerHtml($"<{def.Name}></{def.Name}>");
        Assert.Equal(["constructed", "connected"], def.Take());
        c.InsertAdjacentHtml(InsertPosition.BeforeEnd, $"<{def.Name}></{def.Name}>");
        Assert.Equal(["constructed", "connected"], def.Take());
        c.InsertAdjacentHtml(InsertPosition.AfterBegin, $"<{def.Name}></{def.Name}>");
        Assert.Equal(["constructed", "connected"], def.Take());
        c.SetInnerHtml("");
        Assert.Equal(["disconnected", "disconnected", "disconnected"], def.Take().Where(t => t == "disconnected").ToList());
    }

    [Fact]
    public void SetTextContent_disconnects_removed_custom_children()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        c.AppendChild(d.CreateElement(def.Name));
        def.Take();
        c.SetTextContent("gone");
        Assert.Equal(["disconnected"], def.Take());
    }

    // ---- reactions testCloner: cloneNode, importNode (upgrading/Node-cloneNode.html) ----

    [Fact]
    public void CloneNode_constructs_the_copy_and_replays_observed_attributes()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d, "id");
        MutableNode e = d.CreateElement(def.Name);
        c.AppendChild(e);
        e.SetAttribute("id", "foo");
        Assert.Equal(["constructed", "connected", "attributeChanged"], def.Take());
        d.CloneNode(e, false);
        List<Entry> log = [.. def.Log];
        Assert.Equal(["constructed", "attributeChanged"], log.Select(l => l.Type));
        Assert.Equal(("id", (string?)null, "foo"), (log[1].Name, log[1].Old, log[1].New));
    }

    [Fact]
    public void CloneNode_ignores_unobserved_attributes()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d, "id");
        MutableNode e = d.CreateElement(def.Name);
        c.AppendChild(e);
        e.SetAttribute("lang", "en");
        Assert.Equal(["constructed", "connected"], def.Take());
        d.CloneNode(e, false);
        Assert.Equal(["constructed"], def.Take());
    }

    [Fact]
    public void A_deep_clone_upgrades_the_custom_descendants_in_tree_order()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d);
        MutableNode p = d.CreateElement("div");
        p.AppendChild(d.CreateElement(def.Name));
        p.AppendChild(d.CreateElement(def.Name));
        def.Take();
        MutableNode copy = d.CloneNode(p, true);
        Assert.Equal(["constructed", "constructed"], def.Take());
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(copy.FirstChild));
    }

    [Fact]
    public void Import_from_a_snapshot_upgrades_a_candidate()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d);
        Document src = Document.Parse($"<{def.Name} id=i></{def.Name}>");
        MutableNode e = d.Import(src.Root.FirstChild.FirstChild.NextSibling.FirstChild);
        Assert.Equal(["constructed"], def.Take());
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(e));
    }

    // ---- attribute-changed-callback.html, reactions testAttributeMutator ----

    [Fact]
    public void Observed_attribute_changes_are_reported_with_old_and_new_values()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d, "title");
        MutableNode e = d.CreateElement(def.Name);
        def.Take();
        e.SetAttribute("title", "a");
        e.SetAttribute("title", "b");
        e.SetAttribute("title", "b"); // same value still reports
        e.RemoveAttribute("title");
        e.RemoveAttribute("title"); // absent: nothing
        e.SetAttribute("lang", "x"); // not observed
        Assert.Equal(
            [("title", (string?)null, (string?)"a"), ("title", "a", "b"), ("title", "b", "b"), ("title", "b", null)],
            def.Log.Select(l => (l.Name!, l.Old, l.New)));
    }

    [Fact]
    public void ToggleAttribute_class_and_style_edits_report_the_attribute()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d, "class", "style", "hidden");
        MutableNode e = d.CreateElement(def.Name);
        def.Take();
        e.AddClass("a");
        e.ToggleAttribute("hidden");
        e.SetStyleProperty("color", "red");
        e.RemoveClass("a");
        Assert.Equal(["class", "hidden", "style", "class"], def.Log.Select(l => l.Name));
        Assert.Contains("color", def.Log[2].New);
    }

    [Fact]
    public void Attribute_namespace_is_passed_to_the_callback()
    {
        MutableDocument d = Doc("");
        Def def = DefineNew(d, "lang");
        MutableNode e = d.CreateElement(def.Name);
        def.Take();
        e.SetAttribute(AttributeNamespace.Xml, "lang", "en");
        Assert.Equal(AttributeNamespace.Xml, def.Log.Single().Ns);
    }

    [Fact]
    public void Attribute_changes_before_the_upgrade_are_replayed_by_it()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("x-late");
        e.SetAttribute("title", "early");
        var def = new Def("x-late", observed: ["title"]);
        d.CustomElements.Define(def);
        Body(d).AppendChild(e);
        Assert.Equal(["constructed", "attributeChanged", "connected"], def.Take());
    }

    // ---- custom-element-reaction-queue.html, reaction-timing.html, CEReactions scope ----

    [Fact]
    public void A_host_scope_defers_reactions_until_it_pops()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d, "title");
        MutableNode e = d.CreateElement(def.Name);
        def.Take();
        using (d.CustomElements.EnterReactionsScope())
        {
            c.AppendChild(e);
            e.SetAttribute("title", "t");
            e.Remove();
            Assert.Empty(def.Log);
        }

        Assert.Equal(["connected", "attributeChanged", "disconnected"], def.Take());
    }

    [Fact]
    public void Scopes_nest_and_each_pop_runs_its_own_queue()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        MutableNode a = d.CreateElement(def.Name);
        MutableNode b = d.CreateElement(def.Name);
        def.Take();
        CustomElementRegistry r = d.CustomElements;
        r.PushElementQueue();
        c.AppendChild(a);
        r.PushElementQueue();
        c.AppendChild(b);
        Assert.Equal(2, r.ReactionsStackDepth);
        r.PopElementQueueAndInvokeReactions();
        Assert.Equal(["connected"], def.Take()); // only b
        Assert.Equal(1, r.ReactionsStackDepth);
        r.PopElementQueueAndInvokeReactions();
        Assert.Equal(["connected"], def.Take());
        Assert.Throws<InvalidOperationException>(r.PopElementQueueAndInvokeReactions);
    }

    [Fact]
    public void Reactions_made_while_reactions_run_go_to_the_enclosing_queue()
    {
        // enqueue-custom-element-callback-reactions-inside-another-callback.html
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d, "title");
        MutableNode a = d.CreateElement(def.Name);
        MutableNode b = d.CreateElement(def.Name);
        def.Take();
        var seen = new List<string>();
        def.OnConstruct = null;
        using (d.CustomElements.EnterReactionsScope())
        {
            c.AppendChild(a);
            c.AppendChild(b);
        }

        Assert.Equal(["connected", "connected"], def.Take());
    }

    [Fact]
    public void Without_a_scope_and_with_automatic_scopes_off_reactions_use_the_backup_queue()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        Def def = DefineNew(d);
        d.CustomElements.AutomaticReactionScopes = false;
        int requested = 0;
        d.CustomElements.BackupQueueMicrotaskRequested = () => requested++;
        MutableNode e = d.CustomElements.ConstructHtmlElement(def);
        c.AppendChild(e);
        c.AppendChild(d.CreateElement("p"));
        Assert.Empty(def.Log);
        Assert.True(d.CustomElements.HasPendingBackupQueue);
        Assert.Equal(1, requested);
        e.Remove(); // second enqueue: no second microtask request
        Assert.Equal(1, requested);
        d.CustomElements.ProcessBackupElementQueue();
        Assert.Equal(["connected", "disconnected"], def.Take());
        Assert.False(d.CustomElements.HasPendingBackupQueue);
        c.AppendChild(e);
        Assert.Equal(2, requested);
    }

    [Fact]
    public void A_callback_that_throws_is_reported_and_the_rest_still_run()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        var def = new ThrowingDef("x-th");
        d.CustomElements.Define(def);
        MutableNode a = d.CreateElement("x-th");
        MutableNode b = d.CreateElement("x-th");
        using (d.CustomElements.EnterReactionsScope())
        {
            c.AppendChild(a);
            c.AppendChild(b);
        }

        Assert.Equal(2, reported.Count);
        Assert.Equal(2, def.Calls);
    }

    private sealed class ThrowingDef(string name) : CustomElementDefinition(name)
    {
        public int Calls;
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Connected;
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

        public override void Connected(MutableNode element)
        {
            Calls++;
            throw new InvalidOperationException("cb");
        }
    }

    [Fact]
    public void Without_a_reporter_callback_exceptions_are_rethrown_after_all_reactions_ran()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        var def = new ThrowingDef("x-th2");
        d.CustomElements.Define(def);
        MutableNode a = d.CreateElement("x-th2");
        MutableNode b = d.CreateElement("x-th2");
        d.CustomElements.PushElementQueue();
        c.AppendChild(a);
        c.AppendChild(b);
        AggregateException ex = Assert.Throws<AggregateException>(d.CustomElements.PopElementQueueAndInvokeReactions);
        Assert.Equal(2, ex.InnerExceptions.Count);
        Assert.Equal(2, def.Calls);
    }

    [Fact]
    public void The_nesting_limit_stops_runaway_scopes_and_constructors()
    {
        MutableDocument d = MutableDocument.Parse("<!doctype html><body>", null, new MutableDocumentOptions { MaxCustomElementNesting = 8 });
        CustomElementRegistry r = d.CustomElements;
        for (int i = 0; i < 8; i++)
        {
            r.PushElementQueue();
        }

        ThrowsKind(DomExceptionKind.LimitExceeded, r.PushElementQueue);
        for (int i = 0; i < 8; i++)
        {
            r.PopElementQueueAndInvokeReactions();
        }

        var def = new Def("x-rec");
        r.Define(def);
        def.Override = doc => doc.CreateElement("x-rec"); // constructs itself forever
        ThrowsKind(DomExceptionKind.LimitExceeded, () => d.CreateElement("x-rec"));
    }

    // ---- shadow-descendant-lifecycle-order.html ----

    [Fact]
    public void Shadow_including_descendants_get_callbacks_in_shadow_including_tree_order()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        var order = new List<string>();
        var def = new OrderDef("x-so", order);
        d.CustomElements.Define(def);
        MutableNode host = d.CreateElement("x-so");
        host.SetAttribute("id", "host");
        MutableNode light = d.CreateElement("x-so");
        light.SetAttribute("id", "light");
        host.AppendChild(light);
        MutableNode root = host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode shadowChild = d.CreateElement("x-so");
        shadowChild.SetAttribute("id", "shadow");
        root.AppendChild(shadowChild);
        order.Clear();
        c.AppendChild(host);
        Assert.Equal(["connected host", "connected shadow", "connected light"], order);
        order.Clear();
        host.Remove();
        Assert.Equal(["disconnected host", "disconnected shadow", "disconnected light"], order);
    }

    private sealed class OrderDef(string name, List<string> order) : CustomElementDefinition(name)
    {
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Connected | CustomElementCallbacks.Disconnected;
        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);
        public override void Connected(MutableNode element) => order.Add("connected " + element.GetAttribute("id"));
        public override void Disconnected(MutableNode element) => order.Add("disconnected " + element.GetAttribute("id"));
    }

    // ---- shadow-dom/Element-interface-attachShadow-custom-element.html, registries disabledFeatures ----

    [Fact]
    public void A_definition_that_disables_shadow_refuses_attachShadow()
    {
        MutableDocument d = Doc("");
        var def = new Def("x-ns") { NoShadow = true };
        d.CustomElements.Define(def);
        MutableNode e = d.CreateElement("x-ns");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => e.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.CheckAttachShadow(e));
        MutableNode other = d.CreateElement("x-other");
        other.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
    }

    [Fact]
    public void A_customized_built_in_that_disables_shadow_refuses_attachShadow()
    {
        MutableDocument d = Doc("");
        d.CustomElements.Define(new Def("x-div", "div") { NoShadow = true });
        MutableNode e = d.CreateElement("div", ElementNamespace.Html, "x-div");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => e.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)));
        d.CreateElement("div").AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
    }

    [Fact]
    public void An_upgrade_of_an_element_that_already_has_a_disabled_shadow_root_fails()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("x-has");
        e.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        Body(d).AppendChild(e);
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        d.CustomElements.Define(new Def("x-has") { NoShadow = true });
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(e));
        Assert.Equal(DomExceptionKind.NotSupportedError, ((DomException)reported.Single()).Kind);
    }


    // ---- shadow-descendant-lifecycle-order.html (both tests; the adoption half of the first needs adoptNode between documents) ----

    private sealed class TraversalDef(string name, List<string> calls, string? failId = null) : CustomElementDefinition(name)
    {
        public override CustomElementCallbacks Callbacks => CustomElementCallbacks.Connected | CustomElementCallbacks.Disconnected;

        public override MutableNode Construct(MutableDocument document)
        {
            MutableNode e = document.CustomElements.ConstructHtmlElement(this);
            calls.Add("upgrade:" + e.GetAttribute("id"));
            if (e.GetAttribute("id") == failId)
            {
                throw new InvalidOperationException("Expected constructor failure");
            }

            return e;
        }

        public override void Connected(MutableNode element) => calls.Add("connect:" + element.GetAttribute("id"));

        public override void Disconnected(MutableNode element) => calls.Add("disconnect:" + element.GetAttribute("id"));
    }

    private static readonly string[] s_traversalOrder = ["root", "shadow", "nested", "light", "leaf"];

    [Fact]
    public void Wpt_shadow_descendant_lifecycle_order_visits_closed_and_nested_shadow_trees_before_light_children()
    {
        MutableDocument d = Doc("");
        MutableNode root = d.CreateElement("x-traversal-order");
        root.SetAttribute("id", "root");
        root.SetInnerHtml("<x-traversal-order id=\"light\"><x-traversal-order id=\"leaf\"></x-traversal-order></x-traversal-order>");
        MutableNode shadow = root.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        shadow.SetInnerHtml("<x-traversal-order id=\"shadow\"></x-traversal-order>");
        shadow.FirstChild.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).SetInnerHtml("<x-traversal-order id=\"nested\"></x-traversal-order>");
        var calls = new List<string>();
        d.CustomElements.Define(new TraversalDef("x-traversal-order", calls));
        d.CustomElements.Upgrade(root);
        Assert.Equal(s_traversalOrder.Select(i => "upgrade:" + i), calls);
        calls.Clear();
        Body(d).AppendChild(root);
        Assert.Equal(s_traversalOrder.Select(i => "connect:" + i), calls);
        calls.Clear();
        root.Remove();
        Assert.Equal(s_traversalOrder.Select(i => "disconnect:" + i), calls);
    }

    [Fact]
    public void Wpt_shadow_descendant_lifecycle_order_a_failed_upgrade_does_not_skip_shadow_descendants_or_siblings()
    {
        MutableDocument d = Doc("");
        MutableNode root = d.CreateElement("div");
        root.SetInnerHtml("<x-traversal-failure id=\"failed\"></x-traversal-failure><x-traversal-failure id=\"sibling\"></x-traversal-failure>");
        MutableNode shadow = root.FirstChild.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        shadow.SetInnerHtml("<x-traversal-failure id=\"shadow\"></x-traversal-failure>");
        var errors = new List<Exception>();
        d.CustomElements.ExceptionReporter = errors.Add;
        var calls = new List<string>();
        d.CustomElements.Define(new TraversalDef("x-traversal-failure", calls, "failed"));
        d.CustomElements.Upgrade(root);
        Assert.Single(errors);
        Assert.Equal(["upgrade:failed", "upgrade:shadow", "upgrade:sibling"], calls);
        calls.Clear();
        Body(d).AppendChild(root);
        Assert.Equal(["connect:shadow", "connect:sibling"], calls);
    }

    // ---- CustomElementRegistry-getName.html (the argument-type checks are JavaScript conversions) ----

    [Fact]
    public void Wpt_getName_returns_the_name_of_the_definition_with_that_constructor()
    {
        MutableDocument d = Doc("");
        object other = new();
        object second = new();
        Assert.Null(d.CustomElements.GetName(new object()));
        d.CustomElements.Define(new IdDef("other-existing-custom-element", other));
        d.CustomElements.Define(new IdDef("second-existing-custom-element", second));
        Assert.Equal("other-existing-custom-element", d.CustomElements.GetName(other));
        Assert.Equal("second-existing-custom-element", d.CustomElements.GetName(second));
        object button = new();
        object input = new();
        d.CustomElements.Define(new IdDef("button-custom-built-in-element", button, "button"));
        d.CustomElements.Define(new IdDef("input-custom-built-in-element", input, "input"));
        Assert.Equal("button-custom-built-in-element", d.CustomElements.GetName(button));
        Assert.Equal("input-custom-built-in-element", d.CustomElements.GetName(input));
        Assert.Throws<ArgumentNullException>(() => d.CustomElements.GetName(null!));
    }

    // ---- element-internals-shadowroot.html ----

    [Fact]
    public void Live_defined_and_state_queries_default_to_the_documents_own_registry_state()
    {
        MutableDocument d = Doc("<x-a id=a></x-a><x-b id=b></x-b><p id=p></p>");
        var def = new Def("x-a");
        def.OnConstruct = e => d.CustomElements.AttachInternals(e).States.Add("open");
        d.CustomElements.Define(def);
        MutableNode a = MutableDocumentTests.Find(d, "a");
        MutableNode b = MutableDocumentTests.Find(d, "b");
        Assert.True(a.Matches(":defined"));
        Assert.False(b.Matches(":defined")); // a valid custom element name with no definition
        Assert.True(MutableDocumentTests.Find(d, "p").Matches(":defined"));
        Assert.True(a.Matches(":state(open)"));
        Assert.False(b.Matches(":state(open)"));

        // The snapshot's facts say the same.
        d.Commit();
        Document snap = d.Snapshot().Document;
        Assert.Equal(["x-a", "p"], snap.Root.QuerySelectorAll("x-a:defined, x-b:defined, p:defined").Select(n => n.LocalName).ToArray());
        Assert.Single(snap.Root.QuerySelectorAll(":state(open)"));
    }

    [Theory]
    [InlineData(ShadowRootMode.Open)]
    [InlineData(ShadowRootMode.Closed)]
    public void ElementInternals_shadowRoot_reveals_the_root_the_element_attached_itself(ShadowRootMode mode)
    {
        MutableDocument d = Doc("");
        bool constructed = false;
        var def = new Def("custom-shadow");
        def.OnConstruct = e =>
        {
            ElementInternals internals = d.CustomElements.AttachInternals(e);
            Assert.True(internals.ShadowRoot.IsNull);
            MutableNode shadow = e.AttachShadow(new ShadowRootInit(mode));
            Assert.Equal(shadow, internals.ShadowRoot); // also when it is closed
            constructed = true;
        };
        d.CustomElements.Define(def);
        d.CreateElement("custom-shadow");
        Assert.True(constructed);
    }

    [Fact]
    public void ElementInternals_attachInternals_timing_and_pre_attached_roots()
    {
        MutableDocument d = Doc("");
        // cannot be called before the definition exists, nor before the constructor ran; may be called from outside afterwards
        MutableNode element = d.CreateElement("x-1");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(element));
        bool constructed = false;
        var def = new Def("x-1") { OnConstruct = e => { Assert.NotNull(d.CustomElements.AttachInternals(e)); constructed = true; } };
        d.CustomElements.Define(def);
        Assert.False(constructed);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(element));
        d.CustomElements.Upgrade(element);
        Assert.True(constructed);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(element)); // already called

        MutableNode late = d.CreateElement("x-2");
        d.CustomElements.Define(new Def("x-2"));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(late));
        d.CustomElements.Upgrade(late);
        Assert.NotNull(d.CustomElements.AttachInternals(late)); // after the constructor: fine

        // A root attached before the upgrade is not revealed to the internals, and a second attachShadow throws.
        MutableNode pre = d.CreateElement("x-6");
        pre.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        ElementInternals? seen = null;
        var preDef = new Def("x-6");
        preDef.OnConstruct = e =>
        {
            ThrowsKind(DomExceptionKind.NotSupportedError, () => e.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)));
            seen = d.CustomElements.AttachInternals(e);
            Assert.True(seen.ShadowRoot.IsNull);
        };
        d.CustomElements.Define(preDef);
        d.CustomElements.Upgrade(pre);
        Assert.NotNull(seen);
        Assert.True(pre.ShadowRoot is { IsNull: false }); // the library is the user agent: ShadowRoot returns closed roots too
    }

    [Fact]
    public void ElementInternals_shadowRoot_reveals_declarative_roots_even_when_closed()
    {
        MutableDocument d = Doc("<x-decl id=h><template shadowrootmode=closed><b></b></template></x-decl>");
        d.CustomElements.Define(new Def("x-decl"));
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "h"));
        Assert.False(i.ShadowRoot.IsNull);
        Assert.Equal(Find(d, "h").ShadowRoot, i.ShadowRoot);
        // A clone of the host has the property too, as the root was made by the parser.
        MutableDocument d2 = Doc("<x-decl id=h><template shadowrootmode=closed shadowrootclonable=true><b></b></template></x-decl>");
        d2.CustomElements.Define(new Def("x-decl"));
        MutableNode clone = d2.CloneNode(Find(d2, "h"), true);
        Body(d2).AppendChild(clone);
        ElementInternals ci = d2.CustomElements.AttachInternals(clone);
        Assert.False(ci.ShadowRoot.IsNull);
    }

    // ---- shadow-dom/Element-interface-attachShadow-custom-element.html ----

    [Fact]
    public void Wpt_attachShadow_for_autonomous_and_undefined_custom_elements_works()
    {
        MutableDocument d = Doc("");
        d.CustomElements.Define(new Def("my-custom"));
        Assert.True(d.CreateElement("my-custom").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).IsShadowRoot);
        Assert.True(d.CreateElement("undefined-custom").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).IsShadowRoot);
    }

    [Fact]
    public void Wpt_attachShadow_with_disabled_shadow_throws_for_hosts_with_and_without_roots()
    {
        MutableDocument d = Doc("");
        MutableNode element = d.CreateElement("shadow-disabled-element");
        element.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)); // no definition yet
        ThrowsKind(DomExceptionKind.NotSupportedError, () => element.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)));
        d.CustomElements.Define(new Def("shadow-disabled-element") { NoShadow = true });
        ThrowsKind(DomExceptionKind.NotSupportedError, () => element.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CreateElement("shadow-disabled-element").AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)));
    }

    [Fact]
    public void Wpt_attachShadow_with_disabled_shadow_on_a_customized_built_in()
    {
        MutableDocument d = Doc("");
        MutableNode element = d.CreateElement("h2", ElementNamespace.Html, "shadow-disabled-heading-element");
        element.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed));
        d.CustomElements.Define(new Def("shadow-disabled-heading-element", "h2") { NoShadow = true });
        ThrowsKind(DomExceptionKind.NotSupportedError, () => element.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)));
        MutableNode h2 = d.CreateElement("h2", ElementNamespace.Html, "shadow-disabled-heading-element");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => h2.AttachShadow(new ShadowRootInit(ShadowRootMode.Closed)));
    }

    [Fact]
    public void Wpt_attachShadow_for_a_customized_built_in_that_cannot_host_a_root_throws()
    {
        MutableDocument d = Doc("");
        d.CustomElements.Define(new Def("my-input", "input"));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CreateElement("input", ElementNamespace.Html, "my-input").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)));
    }

    // ---- shadow-dom/slotchange-customelements.html ----

    [Fact]
    public void Wpt_slotchange_fires_for_roots_made_in_constructors_and_in_connected_callbacks()
    {
        MutableDocument d = Doc("<slots-in-constructor id=ctor><div></div></slots-in-constructor><slots-in-callback id=cb><div></div></slots-in-callback>");
        d.TakeSlotChanges();
        static void Attach(MutableNode e)
        {
            MutableNode root = e.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            root.SetInnerHtml("<slot></slot>");
        }

        d.CustomElements.Define(new Def("slots-in-constructor") { OnConstruct = Attach });
        d.CustomElements.Define(new Def("slots-in-callback") { OnConnected = Attach });
        IReadOnlyList<MutableNode> slots = d.PendingSlotChanges;
        Assert.Equal(2, slots.Count);
        Assert.Equal(["ctor", "cb"], slots.Select(s => s.Parent.Host.GetAttribute("id")));

        // Created after the definitions: constructor and connected callback run as the parser would run them.
        d.TakeSlotChanges();
        MutableNode a = d.CreateElement("slots-in-constructor");
        a.SetAttribute("id", "ctor2");
        a.AppendChild(d.CreateElement("div"));
        Body(d).AppendChild(a);
        Assert.Single(d.PendingSlotChanges);
    }

    // ---- customized built-ins: Document-createElement-customized-builtins.html, upgrading/*-customized-builtins, parser-constructs-custom-elements-with-is ----

    [Fact]
    public void CreateElement_with_an_is_value_upgrades_a_customized_built_in()
    {
        MutableDocument d = Doc("");
        var def = new Def("my-button", "button");
        d.CustomElements.Define(def);
        MutableNode e = d.CreateElement("button", ElementNamespace.Html, "my-button");
        Assert.Equal(["constructed"], def.Take());
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(e));
        Assert.Equal("my-button", d.CustomElements.GetIsValue(e));
        Assert.Equal("button", e.LocalName);
        Assert.Null(e.GetAttribute("is")); // the is value is not an attribute
        Assert.Equal(0, e.Attributes.Count);
    }

    [Fact]
    public void An_is_value_with_no_definition_leaves_the_element_undefined_until_defined()
    {
        MutableDocument d = Doc("");
        MutableNode e = d.CreateElement("button", ElementNamespace.Html, "my-later");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(e));
        Assert.False(d.CustomElements.IsDefined(e));
        Body(d).AppendChild(e);
        var def = new Def("my-later", "button");
        d.CustomElements.Define(def);
        Assert.Equal(["constructed", "connected"], def.Take());
    }

    [Fact]
    public void A_wrong_is_value_or_wrong_local_name_does_not_match_a_definition()
    {
        MutableDocument d = Doc("");
        var def = new Def("my-button", "button");
        d.CustomElements.Define(def);
        MutableNode a = d.CreateElement("div", ElementNamespace.Html, "my-button");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(a));
        MutableNode b = d.CreateElement("button", ElementNamespace.Html, "other-one");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(b));
        Assert.Empty(def.Log);
        // The autonomous name does not construct a customized built-in definition.
        MutableNode c = d.CreateElement("my-button");
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(c));
    }

    [Fact]
    public void Define_upgrades_markup_elements_with_a_matching_is_attribute()
    {
        MutableDocument d = Doc("<button id=b is=my-btn></button><button id=c></button>");
        var def = new Def("my-btn", "button");
        d.CustomElements.Define(def);
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(Find(d, "b")));
        Assert.Equal(CustomElementState.Uncustomized, d.CustomElements.GetState(Find(d, "c")));
        Assert.Equal(["constructed", "connected"], def.Take());
    }

    [Fact]
    public void Fragment_parsed_customized_built_ins_take_their_is_value_from_the_attribute()
    {
        MutableDocument d = Doc("");
        MutableNode c = Container(d);
        var def = new Def("my-b2", "button");
        d.CustomElements.Define(def);
        c.SetInnerHtml("<button is=my-b2 id=e></button>");
        Assert.Equal(["constructed", "connected"], def.Take());
        MutableNode e = Find(d, "e");
        Assert.Equal("my-b2", d.CustomElements.GetIsValue(e));
        // Changing the attribute afterwards does not change the is value.
        e.SetAttribute("is", "other");
        Assert.Equal("my-b2", d.CustomElements.GetIsValue(e));
    }

    [Fact]
    public void A_customized_built_in_failing_to_construct_is_failed()
    {
        MutableDocument d = Doc("");
        var reported = new List<Exception>();
        d.CustomElements.ExceptionReporter = reported.Add;
        var def = new Def("my-bad", "button");
        def.Override = _ => throw new InvalidOperationException();
        d.CustomElements.Define(def);
        MutableNode e = d.CreateElement("button", ElementNamespace.Html, "my-bad");
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(e));
        Assert.Single(reported);
    }

    // ---- parser: create an element for a token (HTML 13.2.6.1) ----

    [Fact]
    public void CreateElementForToken_constructs_synchronously_then_appends_the_attributes()
    {
        MutableDocument d = Doc("");
        var def = new Def("x-tok", observed: ["id"]);
        d.CustomElements.Define(def);
        int checkpoints = 0;
        int counterDuring = -1;
        d.CustomElements.PerformMicrotaskCheckpoint = () => checkpoints++;
        def.OnConstruct = e =>
        {
            counterDuring = d.CustomElements.ThrowOnDynamicMarkupInsertionCounter;
            Assert.Equal(0, e.Attributes.Count); // the constructor sees no attributes
        };
        MutableNode el = d.CustomElements.CreateElementForToken("x-tok", ElementNamespace.Html, [new MutableAttr(AttributeNamespace.None, "id", "hello"), new MutableAttr(AttributeNamespace.None, "class", "foo")]);
        Assert.Equal(1, checkpoints);
        Assert.Equal(1, counterDuring);
        Assert.Equal(0, d.CustomElements.ThrowOnDynamicMarkupInsertionCounter);
        Assert.Equal(["constructed", "attributeChanged"], def.Take());
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(el));
        Assert.Equal("hello", el.GetAttribute("id"));
    }

    [Fact]
    public void CreateElementForToken_for_a_fragment_defers_construction()
    {
        MutableDocument d = Doc("");
        var def = new Def("x-frag");
        d.CustomElements.Define(def);
        MutableNode el = d.CustomElements.CreateElementForToken("x-frag", ElementNamespace.Html, [], forFragment: true);
        // The upgrade reaction waits in the queue (no scope was pushed, so the automatic scope of the next call runs it, or the backup queue).
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(el));
        d.CustomElements.ProcessBackupElementQueue();
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(el));
    }

    [Fact]
    public void CreateElementForToken_with_a_failing_constructor_gives_a_failed_element_and_rebalances()
    {
        MutableDocument d = Doc("");
        var def = new Def("x-tf");
        def.Override = _ => throw new InvalidOperationException();
        d.CustomElements.Define(def);
        d.CustomElements.ExceptionReporter = _ => { };
        MutableNode el = d.CustomElements.CreateElementForToken("x-tf", ElementNamespace.Html, []);
        Assert.Equal(CustomElementState.Failed, d.CustomElements.GetState(el));
        Assert.Equal(0, d.CustomElements.ReactionsStackDepth);
        Assert.Equal(0, d.CustomElements.ThrowOnDynamicMarkupInsertionCounter);
    }

    [Fact]
    public void CreateElementForToken_in_an_undefined_name_just_makes_the_element()
    {
        MutableDocument d = Doc("");
        MutableNode el = d.CustomElements.CreateElementForToken("x-nope", ElementNamespace.Html, []);
        Assert.Equal(CustomElementState.Undefined, d.CustomElements.GetState(el));
        Assert.Equal(0, d.CustomElements.ReactionsStackDepth);
    }

    // ---- pseudo-class-defined.html, state/*.html over snapshots ----

    [Fact]
    public void Defined_follows_the_state_in_snapshots()
    {
        MutableDocument d = Doc("<x-pd id=a></x-pd><div id=b></div><button id=c is=x-bb></button>");
        d.Commit();
        Document before = d.Snapshot().Document;
        Assert.Equal(["b"], before.Root.QuerySelectorAll(":defined").Where(n => n.LocalName is "div").Select(n => n.GetAttribute("id")!));
        d.CustomElements.Define(new Def("x-pd"));
        d.Commit();
        Document after = d.Snapshot().Document;
        Assert.Contains(after.Root.QuerySelectorAll("x-pd:defined"), n => n.GetAttribute("id") == "a");
        Assert.Empty(after.Root.QuerySelectorAll("x-pd:not(:defined)"));
        Assert.Contains(after.Root.QuerySelectorAll("button:not(:defined)"), n => n.GetAttribute("id") == "c");
    }

    [Fact]
    public void Failed_elements_are_not_defined_in_snapshots()
    {
        MutableDocument d = Doc("<x-ff id=a></x-ff>");
        d.CustomElements.ExceptionReporter = _ => { };
        var def = new Def("x-ff") { Override = _ => throw new InvalidOperationException() };
        d.CustomElements.Define(def);
        d.Commit();
        Assert.Single(d.Snapshot().Document.Root.QuerySelectorAll(":not(:defined)"), n => n.LocalName == "x-ff");
    }

    [Fact]
    public void State_selectors_match_the_custom_state_set_in_snapshots()
    {
        MutableDocument d = Doc("<x-st id=a></x-st><x-st id=b></x-st>");
        var def = new Def("x-st");
        d.CustomElements.Define(def);
        ElementInternals ia = d.CustomElements.AttachInternals(Find(d, "a"));
        ia.States.Add("checked");
        ia.States.Add("--two");
        d.Commit();
        Document s1 = d.Snapshot().Document;
        Assert.Equal(["a"], s1.Root.QuerySelectorAll(":state(checked)").Select(n => n.GetAttribute("id")!));
        Assert.Equal(["a"], s1.Root.QuerySelectorAll("x-st:state(--two)").Select(n => n.GetAttribute("id")!));
        Assert.Empty(s1.Root.QuerySelectorAll(":state(other)"));
        Assert.Equal(["b"], s1.Root.QuerySelectorAll("x-st:not(:state(checked))").Select(n => n.GetAttribute("id")!));
        ia.States.Remove("checked");
        d.Commit();
        Assert.Empty(d.Snapshot().Document.Root.QuerySelectorAll(":state(checked)"));
        Assert.True(d.CustomElements.HasCustomState(Find(d, "a"), "--two"));
        Assert.False(d.CustomElements.HasCustomState(Find(d, "b"), "--two"));
    }

    // ---- state/ElementInternals-states.html ----

    [Fact]
    public void CustomStateSet_behaves_as_a_set_in_insertion_order()
    {
        MutableDocument d = Doc("<x-ss id=a></x-ss>");
        d.CustomElements.Define(new Def("x-ss"));
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "a"));
        Assert.True(i.States.Add("one"));
        Assert.False(i.States.Add("one"));
        Assert.True(i.States.Add("two"));
        Assert.Equal(["one", "two"], i.States);
        Assert.True(i.States.Contains("two"));
        Assert.False(i.States.Contains("Two"));
        Assert.True(i.States.Remove("one"));
        Assert.False(i.States.Remove("one"));
        i.States.Clear();
        Assert.Empty(i.States);
    }

    // ---- HTMLElement-attachInternals.html ----

    [Fact]
    public void AttachInternals_checks_state_definition_and_repeats()
    {
        MutableDocument d = Doc("<x-ai id=a></x-ai>");
        MutableNode a = Find(d, "a");
        // Undefined element: NotSupportedError.
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(a));
        MutableNode plain = d.CreateElement("div");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(plain));
        d.CustomElements.Define(new Def("x-ai"));
        ElementInternals i = d.CustomElements.AttachInternals(a);
        Assert.Equal(a, i.Element);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(a));
        var off = new Def("x-off") { NoInternals = true };
        d.CustomElements.Define(off);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(d.CreateElement("x-off")));
    }

    [Fact]
    public void AttachInternals_works_inside_the_constructor_during_an_upgrade()
    {
        MutableDocument d = Doc("<x-ic id=a></x-ic>");
        ElementInternals? got = null;
        var def = new Def("x-ic");
        def.OnConstruct = e => got = d.CustomElements.AttachInternals(e);
        d.CustomElements.Define(def);
        Assert.NotNull(got);
        Assert.Equal(CustomElementState.Custom, d.CustomElements.GetState(Find(d, "a")));
    }

    [Fact]
    public void AttachInternals_refuses_an_element_with_an_is_value()
    {
        MutableDocument d = Doc("");
        d.CustomElements.Define(new Def("my-ib", "button"));
        MutableNode e = d.CreateElement("button", ElementNamespace.Html, "my-ib");
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.AttachInternals(e));
    }

    // ---- form-associated/* ----

    [Fact]
    public void A_form_associated_element_reports_its_form_on_upgrade_and_when_it_moves()
    {
        // form-associated/form-associated-callback.html
        MutableDocument d = Doc("<form id=f1><x-fa id=a></x-fa></form><form id=f2></form>");
        var def = new Def("x-fa", face: true);
        d.CustomElements.Define(def);
        List<Entry> up = [.. def.Log];
        def.Log.Clear();
        Assert.Equal(["connected", "constructed", "formAssociated"], up.Select(x => x.Type).Order());
        Assert.Equal("f1", up.Single(x => x.Type == "formAssociated").Extra);
        MutableNode a = Find(d, "a");
        Find(d, "f2").AppendChild(a);
        Assert.Equal(["connected", "disconnected", "formAssociated", "formAssociated"], def.Take().Order()); // null, then the new form
        a.Remove();
        Assert.Equal(["disconnected", "formAssociated"], def.Take().Order());
        Assert.True(d.CustomElements.GetDefinition(a)!.FormAssociated);
    }

    [Fact]
    public void The_form_attribute_names_an_owner_by_id()
    {
        MutableDocument d = Doc("<form id=f1></form><x-fb id=a form=f1></x-fb>");
        var def = new Def("x-fb", face: true);
        d.CustomElements.Define(def);
        def.Log.Clear();
        MutableNode a = Find(d, "a");
        ElementInternals i = d.CustomElements.AttachInternals(a);
        Assert.Equal("f1", i.Form.GetAttribute("id"));
        a.RemoveAttribute("form");
        Assert.Equal(["formAssociated"], def.Take());
        Assert.True(i.Form.IsNull);
        a.SetAttribute("form", "f1");
        Assert.Equal("formAssociated", def.Log.Single().Type);
        Assert.Equal("f1", def.Log.Single().Extra);
        def.Log.Clear();
        a.SetAttribute("form", "nothing");
        Assert.Equal(["formAssociated"], def.Take());
        Assert.Null(def.Log.FirstOrDefault()?.Extra);
    }

    [Fact]
    public void A_form_inserted_later_becomes_the_owner_of_a_form_attribute_reference()
    {
        MutableDocument d = Doc("<x-fc id=a form=late></x-fc>");
        var def = new Def("x-fc", face: true);
        d.CustomElements.Define(def);
        def.Log.Clear();
        MutableNode f = d.CreateElement("form");
        f.SetAttribute("id", "late");
        def.Log.Clear();
        Body(d).AppendChild(f);
        Assert.Equal(["formAssociated"], def.Take());
    }

    [Fact]
    public void FormDisabled_follows_the_disabled_attribute_and_disabled_fieldsets()
    {
        // form-associated/form-disabled-callback.html, form-disabled-legend.html
        MutableDocument d = Doc("<fieldset id=fs><legend><x-fd id=inleg></x-fd></legend><x-fd id=a></x-fd></fieldset>");
        var def = new Def("x-fd", face: true);
        d.CustomElements.Define(def);
        def.Log.Clear();
        MutableNode fs = Find(d, "fs");
        fs.SetAttribute("disabled", "");
        Assert.Equal(["formDisabled"], def.Take()); // only the one outside the first legend
        fs.RemoveAttribute("disabled");
        Assert.Equal("false", def.Log.Single().Extra);
        def.Log.Clear();
        MutableNode a = Find(d, "a");
        a.SetAttribute("disabled", "");
        Assert.Equal("true", def.Log.Single().Extra);
        a.SetAttribute("disabled", "again"); // still disabled: no callback
        Assert.Single(def.Log);
    }

    [Fact]
    public void FormDisabled_is_queued_on_upgrade_for_a_disabled_element()
    {
        MutableDocument d = Doc("<x-fe id=a disabled></x-fe>");
        var def = new Def("x-fe", face: true);
        d.CustomElements.Define(def);
        Assert.Contains("formDisabled", def.Types);
    }

    [Fact]
    public void FormReset_and_FormStateRestore_are_queued_by_the_host_calls()
    {
        // form-associated/form-reset-callback.html
        MutableDocument d = Doc("<form id=f><x-fr id=a></x-fr><x-fr id=b></x-fr></form><x-fr id=c></x-fr>");
        var def = new Def("x-fr", face: true);
        d.CustomElements.Define(def);
        def.Log.Clear();
        using (d.CustomElements.EnterReactionsScope())
        {
            d.CustomElements.ResetForm(Find(d, "f"));
        }

        Assert.Equal(["formReset", "formReset"], def.Take());
        using (d.CustomElements.EnterReactionsScope())
        {
            d.CustomElements.EnqueueFormStateRestore(Find(d, "c"), "s", "restore");
        }

        Assert.Equal("restore:s", def.Log.Single().Extra);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.EnqueueFormReset(d.CreateElement("div")));
    }

    [Fact]
    public void A_non_form_associated_element_gets_no_form_callbacks()
    {
        MutableDocument d = Doc("<form id=f><x-nf id=a></x-nf></form>");
        var def = new Def("x-nf");
        d.CustomElements.Define(def);
        Assert.DoesNotContain("formAssociated", def.Types);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => d.CustomElements.EnqueueFormReset(Find(d, "a")));
    }

    // ---- form-associated/ElementInternals-setFormValue.html, ElementInternals-validation.html, NotSupportedError.html ----

    [Fact]
    public void Form_internals_throw_NotSupportedError_for_other_elements()
    {
        MutableDocument d = Doc("<x-nsf id=a></x-nsf>");
        d.CustomElements.Define(new Def("x-nsf"));
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "a"));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => i.SetFormValue("x"));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => _ = i.WillValidate);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => _ = i.Validity);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => _ = i.ValidationMessage);
        ThrowsKind(DomExceptionKind.NotSupportedError, () => i.SetValidity(ValidationProblems.None));
        ThrowsKind(DomExceptionKind.NotSupportedError, () => _ = i.Form);
    }

    [Fact]
    public void SetFormValue_keeps_value_and_state()
    {
        MutableDocument d = Doc("<x-sv id=a></x-sv>");
        d.CustomElements.Define(new Def("x-sv", face: true));
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "a"));
        i.SetFormValue("v");
        Assert.Equal(("v", "v"), ((string?)i.FormValue, (string?)i.FormState));
        i.SetFormValue("v2", "s2", stateGiven: true);
        Assert.Equal(("v2", "s2"), ((string?)i.FormValue, (string?)i.FormState));
        i.SetFormValue(null);
        Assert.Null(i.FormValue);
        Assert.Null(i.FormState);
    }

    [Fact]
    public void WillValidate_follows_disabled_readonly_datalist_and_fieldsets()
    {
        MutableDocument d = Doc("");
        d.CustomElements.Define(new Def("x-wv", face: true));
        MutableNode c = d.CreateElement("x-wv");
        ElementInternals i = d.CustomElements.AttachInternals(c);
        Assert.True(i.WillValidate);
        MutableNode dl = d.CreateElement("datalist");
        dl.AppendChild(c);
        Assert.False(i.WillValidate);
        dl.RemoveChild(c);
        MutableNode fs = d.CreateElement("fieldset");
        fs.SetAttribute("disabled", "");
        fs.AppendChild(c);
        Assert.False(i.WillValidate);
        fs.RemoveAttribute("disabled");
        Assert.True(i.WillValidate);
        c.SetAttribute("disabled", "");
        Assert.False(i.WillValidate);
        c.RemoveAttribute("disabled");
        c.SetAttribute("readonly", "");
        Assert.False(i.WillValidate);
    }

    [Fact]
    public void SetValidity_checks_message_anchor_and_clears_with_no_flags()
    {
        MutableDocument d = Doc("<x-sy id=a><b id=child></b></x-sy><p id=out></p>");
        d.CustomElements.Define(new Def("x-sy", face: true));
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "a"));
        Assert.True(i.IsValid);
        ThrowsKind(DomExceptionKind.TypeError, () => i.SetValidity(ValidationProblems.ValueMissing, ""));
        ThrowsKind(DomExceptionKind.TypeError, () => i.SetValidity(ValidationProblems.ValueMissing));
        ThrowsKind(DomExceptionKind.NotFoundError, () => i.SetValidity(ValidationProblems.ValueMissing, "m", Find(d, "out")));
        ThrowsKind(DomExceptionKind.TypeError, () => i.SetValidity(ValidationProblems.ValueMissing, "m", d.CreateElement("g", ElementNamespace.Svg)));
        i.SetValidity(ValidationProblems.ValueMissing | ValidationProblems.CustomError, "line1\r\nline2\rline3", Find(d, "child"));
        Assert.Equal(ValidationProblems.ValueMissing | ValidationProblems.CustomError, i.Validity);
        Assert.Equal("line1\nline2\nline3", i.ValidationMessage);
        Assert.Equal(Find(d, "child"), i.ValidationAnchor);
        Assert.False(i.IsValid);
        i.SetValidity(ValidationProblems.ValueMissing, "self", Find(d, "a"));
        i.SetValidity(ValidationProblems.None, "ignored", Find(d, "child"));
        Assert.True(i.IsValid);
        Assert.Equal(string.Empty, i.ValidationMessage);
        Assert.True(i.ValidationAnchor.IsNull);
    }

    [Fact]
    public void SetValidity_accepts_an_anchor_inside_a_shadow_tree()
    {
        MutableDocument d = Doc("<x-sh id=a></x-sh>");
        d.CustomElements.Define(new Def("x-sh", face: true));
        MutableNode a = Find(d, "a");
        ElementInternals i = d.CustomElements.AttachInternals(a);
        MutableNode root = a.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode inner = d.CreateElement("div");
        root.AppendChild(inner);
        MutableNode deep = d.CreateElement("x-deep");
        inner.AppendChild(deep);
        MutableNode root2 = deep.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
        MutableNode nested = d.CreateElement("span");
        root2.AppendChild(nested);
        i.SetValidity(ValidationProblems.TooLong, "m", inner);
        i.SetValidity(ValidationProblems.TooLong, "m", nested);
    }

    [Fact]
    public void Aria_defaults_are_stored_on_the_internals()
    {
        MutableDocument d = Doc("<x-ar id=a></x-ar>");
        d.CustomElements.Define(new Def("x-ar"));
        ElementInternals i = d.CustomElements.AttachInternals(Find(d, "a"));
        i.SetAriaDefault("role", "button");
        i.SetAriaDefault("aria-label", "x");
        Assert.Equal("button", i.AriaDefaults["role"]);
        i.SetAriaDefault("role", null);
        Assert.False(i.AriaDefaults.ContainsKey("role"));
    }

    // ---- zero cost without definitions ----

    [Collection(SerialRun.Name)]
    public class ZeroCost
    {
        private static long Churn(MutableNode c, MutableNode a, MutableNode b)
        {
            c.AppendChild(a);
            c.InsertBefore(b, a);
            a.SetAttribute("title", "t");
            a.RemoveAttribute("title");
            b.Remove();
            a.Remove();
            return c.Slot;
        }

        [Fact]
        public void A_document_with_no_registry_or_no_definitions_allocates_nothing_per_edit_for_custom_elements()
        {
            foreach (bool touchRegistry in new[] { false, true })
            {
                MutableDocument d = Doc("<div id=c></div>");
                if (touchRegistry)
                {
                    _ = d.CustomElements;
                }

                MutableNode c = Find(d, "c");
                MutableNode a = d.CreateElement("p");
                MutableNode b = d.CreateElement("x-undefined-name");
                long sink = 0;
                for (int w = 0; w < 5; w++)
                {
                    sink += Churn(c, a, b);
                }

                // The same churn on a document that never saw the feature is the baseline: equal allocation.
                MutableDocument d0 = Doc("<div id=c></div>");
                MutableNode c0 = Find(d0, "c");
                MutableNode a0 = d0.CreateElement("p");
                MutableNode b0 = d0.CreateElement("x-undefined-name");
                for (int w = 0; w < 5; w++)
                {
                    sink += Churn(c0, a0, b0);
                }

                long m1 = Measure(c, a, b);
                long m0 = Measure(c0, a0, b0);
                Assert.Equal(m0, m1);
                Assert.True(sink > 0);
            }
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static long Measure(MutableNode c, MutableNode a, MutableNode b)
        {
            return AllocationProbe.Smallest(() => Pass(c, a, b));
        }

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveOptimization)]
        private static long Pass(MutableNode c, MutableNode a, MutableNode b)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 500; k++)
            {
                Churn(c, a, b);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }
    }
}

internal static class DefExtensions
{
    internal static IEnumerable<string> Observed(this CustomElementDefinition def) => def.ObservedAttributes;
}
