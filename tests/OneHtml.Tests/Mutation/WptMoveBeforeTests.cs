using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// web-platform-tests <c>dom/nodes/moveBefore</c> (pin 4ba49e13), translated: one method per source test, grouped by source file. The files and
/// tests that are not translated, and the ones known to fail, are listed with their reasons in <c>docs/wpt-move-before.md</c>.
/// </summary>
public static class WptMoveBeforeTests
{
    private static MutableDocument Doc(string body) => MutableDocumentTests.Doc(body);

    private static MutableNode Find(MutableDocument d, string id) => MutableDocumentTests.Find(d, id);

    private static MutableNode Body(MutableDocument d) => d.DocumentElement.LastChild;

    private static MutableNode Append(MutableNode parent, string localName)
    {
        MutableNode e = parent.Document!.CreateElement(localName);
        parent.AppendChild(e);
        return e;
    }

    private static MutableNode Shadow(MutableNode host) => host.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));

    private static void Hierarchy(Action move) => Assert.Equal(DomExceptionKind.HierarchyRequestError, Assert.Throws<DomException>(move).Kind);

    private static void NotFound(Action move) => Assert.Equal(DomExceptionKind.NotFoundError, Assert.Throws<DomException>(move).Kind);

    private static string Color(MutableDocument d, MutableNode n)
    {
        d.Commit();
        WorkingSnapshot s = d.Snapshot();
        return DocumentStyles.Create(s.Document).GetStyle(s.ToNode(n)).GetComputedValue("color") ?? string.Empty;
    }

    private const string Green = "rgb(0, 128, 0)";

    // Node-moveBefore.html, with pre-insertion-validation-hierarchy.js
    public class NodeMoveBefore
    {
        [Fact]
        public void Hierarchy_check_comes_before_the_reference_child_check()
        {
            MutableDocument d = Doc("<div></div><p id=p></p>");
            MutableNode p = Find(d, "p");
            Hierarchy(() => Body(d).MoveBefore(d.DocumentElement, p.Parent));
            Hierarchy(() => Body(d).MoveBefore(Body(d), p));
        }

        [Fact]
        public void A_parent_that_cannot_have_children_is_refused_before_anything_else()
        {
            MutableDocument d = Doc("<!--c-->text");
            foreach (MutableNode parent in (MutableNode[])[d.Root.FirstChild, Body(d).FirstChild, Body(d).LastChild])
            {
                Hierarchy(() => parent.MoveBefore(d.CreateTextNode("x"), d.CreateTextNode("y")));
            }
        }

        [Fact]
        public void A_disconnected_parent_or_node_is_refused()
        {
            MutableDocument d = Doc("<div id=t></div>");
            Hierarchy(() => d.CreateElement("div").MoveBefore(Find(d, "t"), default));
            Hierarchy(() => Find(d, "t").MoveBefore(d.CreateElement("div"), default));
        }

        [Fact]
        public void A_node_of_another_document_is_refused()
        {
            MutableDocument d = Doc("<div id=t></div>");
            Hierarchy(() => Find(d, "t").MoveBefore(Doc(string.Empty).CreateElement("div"), default));
        }

        [Fact]
        public void A_second_element_cannot_move_into_a_document()
        {
            MutableDocument d = Doc(string.Empty);
            Hierarchy(() => d.Root.MoveBefore(Body(d), default));
            Hierarchy(() => d.Root.MoveBefore(d.CreateTextNode("x"), default));
            Hierarchy(() => d.Root.MoveBefore(Append(Body(d), "p"), default));
        }

        [Fact]
        public void A_fragment_or_a_doctype_cannot_move_into_a_document()
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode fragment = d.CreateDocumentFragment();
            Append(fragment, "a");
            Append(fragment, "b");
            Hierarchy(() => d.Root.MoveBefore(fragment, default));
            Hierarchy(() => d.Root.MoveBefore(d.Root.FirstChild, default));
            Hierarchy(() => d.Root.MoveBefore(Doc(string.Empty).Root.FirstChild, default));
        }

        [Fact]
        public void Character_data_can_move_into_a_document()
        {
            MutableDocument d = Doc("<!--c-->");
            MutableNode comment = Body(d).FirstChild;
            d.Root.MoveBefore(comment, default);
            Assert.Equal(d.Root, comment.Parent);
        }

        [Fact]
        public void An_inclusive_ancestor_of_the_parent_is_refused()
        {
            MutableDocument d = Doc("<div id=p><div id=c></div></div>");
            MutableNode p = Find(d, "p"), c = Find(d, "c");
            Hierarchy(() => p.MoveBefore(p, default));
            Hierarchy(() => c.MoveBefore(p, default));
            Hierarchy(() => c.MoveBefore(Body(d), default));
            Hierarchy(() => Body(d).MoveBefore(d.DocumentElement, c));
        }

        [Fact]
        public void Only_an_element_or_character_data_can_move()
        {
            MutableDocument d = Doc(string.Empty);
            Hierarchy(() => Body(d).MoveBefore(d.Root.FirstChild, default));
            Hierarchy(() => Body(d).MoveBefore(d.CreateDocumentFragment(), default));
            Hierarchy(() => Body(d).MoveBefore(Doc(string.Empty).Root, default));
        }

        [Fact]
        public void An_element_or_character_data_moves()
        {
            MutableDocument d = Doc("<!--c--><p></p>child text");
            MutableNode body = Body(d), comment = body.FirstChild, p = comment.NextSibling, text = p.NextSibling;
            foreach (MutableNode n in (MutableNode[])[text, p, text, comment])
            {
                body.MoveBefore(n, default);
                Assert.Equal(n, body.LastChild);
            }
        }

        [Fact]
        public void A_paragraphs_text_node_child_moves()
        {
            MutableDocument d = Doc("<p id=p>text</p><div id=t></div>");
            MutableNode text = Find(d, "p").FirstChild;
            Find(d, "t").MoveBefore(text, default);
            Assert.Equal(Find(d, "t"), text.Parent);
        }

        [Fact]
        public void Moving_a_node_before_itself_does_not_move_it()
        {
            MutableDocument d = Doc("<div id=p><a></a><b></b></div>");
            MutableNode p = Find(d, "p"), a = p.FirstChild;
            p.MoveBefore(a, a);
            Assert.Equal(a, p.FirstChild);
            Assert.Equal("b", a.NextSibling.LocalName);
        }

        [Fact]
        public void Between_disconnected_containers_of_one_tree()
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode root = d.CreateElement("div"), origin = Append(root, "div"), destination = Append(root, "div"), p = Append(origin, "p");
            destination.MoveBefore(p, default);
            Assert.Equal(p, destination.FirstChild);
        }

        [Fact]
        public void A_reference_child_that_is_not_a_child_is_refused()
        {
            MutableDocument d = Doc("<div id=a></div><div id=b></div><div id=c></div>");
            NotFound(() => Find(d, "a").MoveBefore(Find(d, "b"), Find(d, "c")));
        }

        [Fact]
        public void A_disconnected_tree_can_move_within_itself_and_across_shadow_roots()
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode origin = d.CreateElement("div"), host = Append(origin, "div"), destination = Append(Shadow(host), "div"), p = Append(origin, "p");
            destination.MoveBefore(p, default);
            Assert.Equal(p, destination.FirstChild);
        }

        [Fact]
        public void Disconnected_to_connected_is_refused()
        {
            MutableDocument d = Doc("<div id=t></div>");
            MutableNode p = Append(d.CreateElement("div"), "p");
            Hierarchy(() => Find(d, "t").MoveBefore(p, default));
        }

        [Fact]
        public void Connected_to_disconnected_is_refused()
        {
            MutableDocument d = Doc("<div><p id=p></p></div>");
            Hierarchy(() => d.CreateElement("div").MoveBefore(Find(d, "p"), default));
        }

        [Fact]
        public void No_custom_element_callbacks_run_in_a_disconnected_tree()
        {
            MutableDocument d = Doc(string.Empty);
            var log = new List<string>();
            MutableNode old = d.CreateElement("div"), destination = Append(old, "div");
            d.CustomElements.Define(new Ce("x-a", log, "connectedMove", "connected", "disconnected"));
            MutableNode e = Append(old, "x-a");
            destination.MoveBefore(e, default);
            Assert.Empty(log);
        }

        [Fact]
        public void An_invalid_hierarchy_with_no_old_parent_is_refused()
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode outer = d.CreateElement("div"), inner = Append(outer, "div");
            Hierarchy(() => inner.MoveBefore(outer, default));
        }

        [Fact]
        public void A_disconnected_iframe_moves()
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode outer = d.CreateElement("div"), frame = Append(Append(outer, "div"), "iframe");
            outer.MoveBefore(frame, default);
            Assert.Equal(outer, frame.Parent);
        }
    }

    // throws-exception.html
    public class CrossDocumentThrows
    {
        [Fact]
        public void A_cross_document_node_is_refused()
        {
            MutableDocument d = Doc("<div id=t></div>");
            Hierarchy(() => Find(d, "t").MoveBefore(Doc(string.Empty).CreateElement("div"), default));
        }
    }

    // mutation-observer.html, mutation-observer-moved-subtree.window.js
    public class MutationObservers
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void A_move_queues_a_removal_and_an_insertion_record(bool connected)
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode root = connected ? Body(d) : d.CreateElement("div");
            MutableNode oldParent = Append(root, "div"), target = Append(oldParent, "p"), newParent = Append(root, "div");
            int deliveries = 0;
            var records = new List<MutationRecord>();
            var observer = new MutationObserver((r, _) =>
            {
                deliveries++;
                records.AddRange(r);
            });
            foreach (MutableNode n in (MutableNode[])[oldParent, target, newParent])
            {
                observer.Observe(n, new() { ChildList = true });
            }

            newParent.MoveBefore(target, default);
            d.NotifyMutationObservers();
            Assert.Equal(1, deliveries);
            Assert.Equal(2, records.Count);
            Assert.Equal(oldParent, records[0].Target);
            Assert.Equal(target, records[0].RemovedNodes[0]);
            Assert.Equal(newParent, records[1].Target);
            Assert.Equal(target, records[1].AddedNodes[0]);
        }

        [Fact]
        public void A_subtree_moved_out_is_observed_until_observers_are_notified()
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode root = d.CreateElement("div"), oldParent = Append(root, "div"), newParent = Append(root, "div"), target = Append(oldParent, "div");
            var observer = new MutationObserver((_, _) => { });
            observer.Observe(oldParent, new() { ChildList = true, Subtree = true });
            newParent.MoveBefore(target, default);
            MutableNode before = Append(target, "span");
            IReadOnlyList<MutationRecord> records = observer.TakeRecords();
            Assert.Equal(2, records.Count);
            Assert.Equal(oldParent, records[0].Target);
            Assert.Equal([target], records[0].RemovedNodes);
            Assert.Equal(target, records[1].Target);
            Assert.Equal([before], records[1].AddedNodes);
            d.NotifyMutationObservers();
            Append(target, "span");
            Assert.Empty(observer.TakeRecords());
        }
    }

    // live-range-updates.html
    public class LiveRangeUpdates
    {
        private static (MutableDocument D, LiveRange R) Range(string body)
        {
            MutableDocument d = Doc(body);
            return (d, d.LiveRanges.Register(new BoundaryPoint(Find(d, "start"), 0), new BoundaryPoint(Find(d, "end"), 0)));
        }

        [Fact]
        public void A_moved_start_container_snaps_to_the_old_parent()
        {
            (MutableDocument d, LiveRange r) = Range("<div id=old><span id=start>a</span><span id=middle>b</span><span id=end>c</span></div>");
            Find(d, "old").MoveBefore(Find(d, "start"), default);
            Assert.Equal(Find(d, "old"), r.Start.Node);
            Assert.Equal(Find(d, "end"), r.End.Node);
        }

        [Fact]
        public void A_moved_ancestor_of_the_start_container_snaps_it_to_the_old_parent()
        {
            (MutableDocument d, LiveRange r) = Range("<div id=old><div id=m><span id=start>a</span><span id=middle>b</span></div><span id=end>c</span></div><div id=new></div>");
            Find(d, "new").MoveBefore(Find(d, "m"), default);
            Assert.Equal(Find(d, "old"), r.Start.Node);
            Assert.Equal(Find(d, "end"), r.End.Node);
        }

        [Fact]
        public void A_moved_ancestor_of_the_end_container_snaps_it_to_the_old_parent()
        {
            (MutableDocument d, LiveRange r) = Range("<div id=old><span id=start>a</span><div id=m><span id=end>c</span></div></div><div id=new><span id=middle>b</span></div>");
            Find(d, "new").MoveBefore(Find(d, "m"), default);
            Assert.Equal(Find(d, "start"), r.Start.Node);
            Assert.Equal(Find(d, "old"), r.End.Node);
        }
    }

    // moveBefore-nodeiterator.html (the iterator has walked to #inner)
    public class NodeIterators
    {
        [Fact]
        public void The_pre_remove_steps_run()
        {
            MutableDocument d = Doc("<div id=old><div id=a></div><div id=target><div id=inner></div></div><div id=b></div></div><div id=new></div>");
            LiveNodeIterator it = d.LiveRanges.RegisterIterator(Find(d, "old"), Find(d, "inner"), false);
            Find(d, "new").MoveBefore(Find(d, "target"), default);
            Assert.Equal(Find(d, "a"), it.Reference);
            Assert.False(it.PointerBeforeReference);
        }
    }

    private sealed class Ce(string name, List<string> log, params string[] has) : CustomElementDefinition(name)
    {
        public Func<MutableNode, string, string>? Text { get; init; }

        public override CustomElementCallbacks Callbacks =>
            (has.Contains("connected") ? CustomElementCallbacks.Connected : 0)
            | (has.Contains("disconnected") ? CustomElementCallbacks.Disconnected : 0)
            | (has.Contains("connectedMove") ? CustomElementCallbacks.ConnectedMove : 0);

        public override MutableNode Construct(MutableDocument document) => document.CustomElements.ConstructHtmlElement(this);

        public override void Connected(MutableNode element) => log.Add(Text?.Invoke(element, "connected") ?? "connected");

        public override void Disconnected(MutableNode element) => log.Add(Text?.Invoke(element, "disconnected") ?? "disconnected");

        public override void ConnectedMove(MutableNode element) => log.Add("connectedMove");
    }

    // custom-element-move-reactions.html
    public class CustomElementMoveReactions
    {
        private static List<string> Run(params string[] has)
        {
            MutableDocument d = Doc("<section id=s></section>");
            var log = new List<string>();
            d.CustomElements.Define(new Ce("x-a", log, has));
            MutableNode e = Append(Body(d), "x-a");
            log.Clear();
            Find(d, "s").MoveBefore(e, default);
            return log;
        }

        [Fact]
        public void Disconnected_and_connected_run_without_a_move_callback() => Assert.Equal(["disconnected", "connected"], Run("connected", "disconnected"));

        [Fact]
        public void The_element_stays_connected_during_the_callbacks()
        {
            MutableDocument d = Doc("<section id=s></section>");
            var log = new List<string>();
            d.CustomElements.Define(new Ce("x-a", log, "connected", "disconnected") { Text = (e, _) => e.IsConnected ? "true" : "false" });
            MutableNode e = Append(Body(d), "x-a");
            log.Clear();
            Find(d, "s").MoveBefore(e, default);
            Assert.Equal(["true", "true"], log);
        }

        [Fact]
        public void Connected_move_replaces_them() => Assert.Equal(["connectedMove"], Run("connectedMove", "connected", "disconnected"));

        [Fact]
        public void Reactions_run_in_element_order()
        {
            MutableDocument d = Doc("<section id=s></section>");
            var log = new List<string>();
            d.CustomElements.Define(new Ce("x-outer", log, "connected", "disconnected") { Text = (_, c) => "outer " + c });
            d.CustomElements.Define(new Ce("x-inner", log, "connected", "disconnected") { Text = (_, c) => "inner " + c });
            MutableNode outer = d.CreateElement("x-outer");
            Append(outer, "x-inner");
            Body(d).AppendChild(outer);
            log.Clear();
            Find(d, "s").MoveBefore(outer, default);
            Assert.Equal(["outer disconnected", "outer connected", "inner disconnected", "inner connected"], log);
        }

        [Fact]
        public void No_connected_callback() => Assert.Equal(["disconnected"], Run("disconnected"));

        [Fact]
        public void No_disconnected_callback() => Assert.Equal(["connected"], Run("connected"));

        [Fact]
        public void Connected_move_runs_inside_a_shadow_tree()
        {
            MutableDocument d = Doc("<section id=s></section><x-custom id=c></x-custom>");
            var log = new List<string>();
            MutableNode custom = Find(d, "c");
            MutableNode root = Shadow(custom);
            d.CustomElements.Define(new Ce("x-a", log, "connectedMove", "connected", "disconnected"));
            Append(root, "x-a");
            log.Clear();
            Find(d, "s").MoveBefore(custom, default);
            Assert.Equal(["connectedMove"], log);
        }
    }

    // moveBefore-custom-element-registry.html
    public class CustomElementRegistries
    {
        [Fact]
        public void The_global_registry_is_kept_in_a_scoped_shadow_root_and_back()
        {
            MutableDocument d = Doc("<div id=h></div><div id=w><div id=e></div></div>");
            MutableNode wrapper = Find(d, "w"), e = Find(d, "e");
            MutableNode root = Find(d, "h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { CustomElementRegistry = d.CreateScopedCustomElementRegistry() });
            CustomElementRegistry global = d.CustomElements;
            root.MoveBefore(wrapper, default);
            Assert.Same(global, d.GetCustomElementRegistry(wrapper));
            Assert.Same(global, d.GetCustomElementRegistry(e));
            Body(d).MoveBefore(wrapper, default);
            Assert.Same(global, d.GetCustomElementRegistry(e));
        }

        [Fact]
        public void A_scoped_registry_is_kept_in_another_scoped_shadow_root()
        {
            MutableDocument d = Doc("<div id=a></div><div id=b></div>");
            CustomElementRegistry one = d.CreateScopedCustomElementRegistry();
            MutableNode first = Find(d, "a").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { CustomElementRegistry = one });
            MutableNode second = Find(d, "b").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { CustomElementRegistry = d.CreateScopedCustomElementRegistry() });
            MutableNode e = d.CreateElement("div", ElementNamespace.Html, null, one);
            first.AppendChild(e);
            second.MoveBefore(e, default);
            Assert.Same(one, d.GetCustomElementRegistry(e));
        }

        [Fact]
        public void A_scoped_registry_does_not_upgrade_a_moved_element()
        {
            MutableDocument d = Doc("<div id=h></div>");
            CustomElementRegistry scoped = d.CreateScopedCustomElementRegistry();
            scoped.Define(new Ce("x-scoped", [], "connected"));
            MutableNode root = Find(d, "h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { CustomElementRegistry = scoped });
            MutableNode e = Append(Body(d), "x-scoped");
            root.MoveBefore(e, default);
            Assert.Same(d.CustomElements, d.GetCustomElementRegistry(e));
            Assert.False(e.Matches(":defined"));
        }

        [Fact]
        public void A_scoped_registry_is_kept_in_the_document_and_back()
        {
            MutableDocument d = Doc("<div id=h></div>");
            CustomElementRegistry scoped = d.CreateScopedCustomElementRegistry();
            MutableNode root = Find(d, "h").AttachShadow(new ShadowRootInit(ShadowRootMode.Open) { CustomElementRegistry = scoped });
            MutableNode e = d.CreateElement("div", ElementNamespace.Html, null, scoped);
            root.AppendChild(e);
            Assert.Same(scoped, d.GetCustomElementRegistry(e));
            Body(d).MoveBefore(e, default);
            Assert.Same(scoped, d.GetCustomElementRegistry(e));
            root.MoveBefore(e, default);
            Assert.Same(scoped, d.GetCustomElementRegistry(e));
        }
    }

    // moveBefore-radio-groups.html
    public class RadioGroups
    {
        private static (MutableDocument D, MutableNode Container, MutableNode Root) Setup()
        {
            MutableDocument d = Doc("<div id=c><div id=h></div></div>");
            return (d, Find(d, "c"), Shadow(Find(d, "h")));
        }

        private static MutableNode Radio(MutableNode parent, string name, bool isChecked = false, bool required = false)
        {
            MutableNode input = parent.Document!.CreateElement("input");
            input.SetAttribute("type", "radio");
            input.SetAttribute("name", name);
            if (required)
            {
                input.SetAttribute("required", string.Empty);
            }

            if (isChecked)
            {
                input.Checked = true;
            }

            parent.AppendChild(input);
            return input;
        }

        [Fact]
        public void Moving_into_a_shadow_root_leaves_the_document_group()
        {
            (_, MutableNode c, MutableNode root) = Setup();
            MutableNode a = Radio(c, "n", isChecked: true), b = Radio(c, "n");
            root.MoveBefore(a, default);
            b.Checked = true;
            Assert.True(b.Checked);
            Assert.True(a.Checked);
        }

        [Fact]
        public void Moving_into_a_shadow_root_joins_its_group()
        {
            (_, MutableNode c, MutableNode root) = Setup();
            MutableNode inShadow = Radio(root, "n", isChecked: true), moved = Radio(c, "n");
            root.MoveBefore(moved, default);
            moved.Checked = true;
            Assert.False(inShadow.Checked);
            inShadow.Checked = true;
            Assert.False(moved.Checked);
        }

        [Fact]
        public void Moving_out_of_a_shadow_root_joins_the_document_group()
        {
            (_, MutableNode c, MutableNode root) = Setup();
            MutableNode inShadow = Radio(root, "n"), light = Radio(c, "n", isChecked: true);
            c.MoveBefore(inShadow, default);
            inShadow.Checked = true;
            Assert.False(light.Checked);
        }

        [Fact]
        public void Required_group_validity_follows_the_checked_radio()
        {
            (_, MutableNode c, MutableNode root) = Setup();
            MutableNode checkedRadio = Radio(c, "n", isChecked: true, required: true), other = Radio(c, "n", required: true);
            Assert.True(other.Matches(":valid"));
            root.MoveBefore(checkedRadio, default);
            Assert.True(other.Matches(":invalid"));
            Assert.True(checkedRadio.Matches(":valid"));
        }

        [Fact]
        public void A_required_radio_joining_a_checked_group_is_valid()
        {
            (_, MutableNode c, MutableNode root) = Setup();
            MutableNode moved = Radio(c, "n", required: true), other = Radio(c, "n", required: true);
            Radio(root, "n", isChecked: true);
            Assert.True(moved.Matches(":invalid"));
            root.MoveBefore(moved, default);
            Assert.True(moved.Matches(":valid"));
            Assert.True(other.Matches(":invalid"));
        }

        [Fact]
        public void A_required_radio_joining_an_unchecked_group_is_invalid()
        {
            (_, MutableNode c, MutableNode root) = Setup();
            MutableNode moved = Radio(c, "n", required: true), checkedRadio = Radio(c, "n", isChecked: true, required: true), inShadow = Radio(root, "n", required: true);
            Assert.True(moved.Matches(":valid"));
            root.MoveBefore(moved, default);
            Assert.True(moved.Matches(":invalid"));
            Assert.True(inShadow.Matches(":invalid"));
            Assert.True(checkedRadio.Matches(":valid"));
        }

        [Fact]
        public void Radios_with_a_form_owner_stay_in_the_forms_group()
        {
            (MutableDocument d, MutableNode c, MutableNode root) = Setup();
            MutableNode form = Append(c, "form"), inForm = Radio(form, "n", isChecked: true), otherInForm = Radio(form, "n");
            MutableNode formless = Radio(root, "n", isChecked: true);
            root.MoveBefore(form, default);
            Assert.Equal(form, otherInForm.FormOwner);
            otherInForm.Checked = true;
            Assert.False(inForm.Checked);
            Assert.True(formless.Checked);
        }

        [Fact]
        public void Moving_within_a_tree_keeps_the_group()
        {
            (_, MutableNode c, _) = Setup();
            MutableNode a = Radio(c, "n", isChecked: true), other = Append(c, "div"), b = Radio(c, "n");
            other.MoveBefore(a, default);
            b.Checked = true;
            Assert.False(a.Checked);
        }
    }

    // form-owner-after-move.html: the tests that do not depend on the parser's form element pointer
    public class FormOwnerAfterMove
    {
        [Fact]
        public void Into_a_form()
        {
            MutableDocument d = Doc("<form id=f></form><input id=i>");
            Find(d, "f").MoveBefore(Find(d, "i"), default);
            Assert.Equal(Find(d, "f"), Find(d, "i").FormOwner);
        }

        [Fact]
        public void Out_of_a_form()
        {
            MutableDocument d = Doc("<form><input id=i></form><div id=t></div>");
            Find(d, "t").MoveBefore(Find(d, "i"), default);
            Assert.True(Find(d, "i").FormOwner.IsNull);
        }

        [Fact]
        public void From_one_form_to_another()
        {
            MutableDocument d = Doc("<form><input id=i></form><form id=g></form>");
            Find(d, "g").MoveBefore(Find(d, "i"), default);
            Assert.Equal(Find(d, "g"), Find(d, "i").FormOwner);
        }

        [Fact]
        public void An_ancestor_of_an_input_into_a_form()
        {
            MutableDocument d = Doc("<form id=f></form><div id=w><input id=i></div>");
            Find(d, "f").MoveBefore(Find(d, "w"), default);
            Assert.Equal(Find(d, "f"), Find(d, "i").FormOwner);
        }
    }

    // listed-form-element-reset.html
    public class ListedFormElementReset
    {
        [Fact]
        public void A_form_moved_closer_takes_over()
        {
            MutableDocument d = Doc("<form id=f></form><button id=b form=f></button>");
            MutableNode form = Find(d, "f"), button = Find(d, "b");
            MutableNode second = Append(Body(d), "form");
            Assert.Equal(form, button.FormOwner);
            second.SetAttribute("id", "f");
            Body(d).MoveBefore(second, form);
            Assert.Equal(second, button.FormOwner);
        }

        [Fact]
        public void An_ancestor_of_an_id_match_crossing_a_shadow_boundary_updates_both_trees()
        {
            MutableDocument d = Doc("<div id=c><div><span id=owner></span></div><form id=owner></form><input id=i form=owner></div>");
            MutableNode container = Find(d, "c"), subtree = container.FirstChild, documentForm = subtree.NextSibling, input = Find(d, "i");
            MutableNode root = Shadow(Append(container, "div"));
            root.SetInnerHtml("<form id=owner></form><input form=owner>");
            MutableNode shadowForm = root.FirstChild, shadowInput = root.LastChild;
            Assert.True(input.FormOwner.IsNull);
            Assert.Equal(shadowForm, shadowInput.FormOwner);
            root.MoveBefore(subtree, shadowForm);
            Assert.Equal(documentForm, input.FormOwner);
            Assert.True(shadowInput.FormOwner.IsNull);
            container.MoveBefore(subtree, documentForm);
            Assert.True(input.FormOwner.IsNull);
            Assert.Equal(shadowForm, shadowInput.FormOwner);
        }

        [Theory]
        [InlineData("<input id=i form=owner>")]
        [InlineData("<div><input id=i form=owner></div>")]
        public void Crossing_a_shadow_boundary_resets_the_owner(string markup)
        {
            MutableDocument d = Doc("<div id=c><form id=owner></form><div id=h></div></div>");
            MutableNode container = Find(d, "c"), root = Shadow(Find(d, "h"));
            root.SetInnerHtml(markup);
            MutableNode subtree = root.FirstChild, input = subtree.LocalName == "input" ? subtree : subtree.FirstChild;
            Assert.True(input.FormOwner.IsNull);
            container.MoveBefore(subtree, default);
            Assert.Equal(container.FirstChild, input.FormOwner);
            root.MoveBefore(subtree, default);
            Assert.True(input.FormOwner.IsNull);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Moving_a_non_form_id_match_updates_the_owner(bool shadow)
        {
            MutableDocument d = Doc("<div id=h></div>");
            MutableNode root = shadow ? Shadow(Find(d, "h")) : Find(d, "h");
            root.SetInnerHtml("<div id=c><input id=i form=x><div id=x></div></div><form id=x></form>");
            MutableNode container = root.FirstChild, input = container.FirstChild, blocker = input.NextSibling, form = container.NextSibling;
            container.MoveBefore(form, default);
            container.MoveBefore(blocker, input);
            Assert.True(input.FormOwner.IsNull);
            container.MoveBefore(blocker, default);
            Assert.Equal(form, input.FormOwner);
            container.MoveBefore(blocker, form);
            Assert.True(input.FormOwner.IsNull);
        }
    }

    // form-associated-custom-element-reset.html
    public class FormAssociatedCustomElementReset
    {
        private static ElementInternals Control(MutableDocument d, MutableNode root) => d.CustomElements.AttachInternals(root.QuerySelector("form-control"));

        private static MutableDocument Setup()
        {
            MutableDocument d = Doc("<div id=c></div>");
            d.CustomElements.Define(new CustomElementTests.Def("form-control", face: true));
            return d;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Moving_a_non_form_id_match_updates_the_owner(bool shadow)
        {
            MutableDocument d = Setup();
            MutableNode root = shadow ? Shadow(Find(d, "c")) : Find(d, "c");
            root.SetInnerHtml("<span id=owner></span><form id=owner></form><form-control form=owner></form-control>");
            MutableNode blocker = root.QuerySelector("span"), form = root.QuerySelector("form");
            d.CustomElements.Upgrade(root);
            ElementInternals internals = Control(d, root);
            Assert.True(internals.Form.IsNull);
            root.MoveBefore(blocker, default);
            Assert.Equal(form, internals.Form);
            root.MoveBefore(blocker, form);
            Assert.True(internals.Form.IsNull);
        }

        [Fact]
        public void An_ancestor_of_an_id_match_crossing_a_shadow_boundary_updates_both_trees()
        {
            MutableDocument d = Setup();
            MutableNode container = Find(d, "c");
            container.SetInnerHtml("<div><span id=owner></span></div><form id=owner></form><form-control form=owner></form-control>");
            MutableNode subtree = container.FirstChild, documentForm = subtree.NextSibling, root = Shadow(Append(container, "div"));
            root.SetInnerHtml("<form id=owner></form><form-control form=owner></form-control>");
            MutableNode shadowForm = root.FirstChild;
            d.CustomElements.Upgrade(container);
            d.CustomElements.Upgrade(root);
            ElementInternals inDocument = Control(d, container), inShadow = Control(d, root);
            Assert.True(inDocument.Form.IsNull);
            Assert.Equal(shadowForm, inShadow.Form);
            root.MoveBefore(subtree, shadowForm);
            Assert.Equal(documentForm, inDocument.Form);
            Assert.True(inShadow.Form.IsNull);
            container.MoveBefore(subtree, documentForm);
            Assert.True(inDocument.Form.IsNull);
            Assert.Equal(shadowForm, inShadow.Form);
        }

        [Fact]
        public void A_control_crossing_a_shadow_boundary_resets_its_owner()
        {
            MutableDocument d = Setup();
            MutableNode container = Find(d, "c");
            container.SetInnerHtml("<form id=owner></form><div></div>");
            MutableNode form = container.FirstChild, root = Shadow(container.LastChild);
            root.SetInnerHtml("<form-control form=owner></form-control>");
            MutableNode control = root.FirstChild;
            d.CustomElements.Upgrade(root);
            ElementInternals internals = d.CustomElements.AttachInternals(control);
            Assert.True(internals.Form.IsNull);
            container.MoveBefore(control, default);
            Assert.Equal(form, internals.Form);
            root.MoveBefore(control, default);
            Assert.True(internals.Form.IsNull);
        }
    }

    // select-option-optgroup.html, moveBefore-optgroup.html
    public class SelectedOptions
    {
        [Fact(Skip = "Known failure: the default selectedness of an option is computed from its select, not stored, so it is not kept outside one.")]
        public void Selectedness_updates_as_options_move_out_and_back()
        {
            MutableDocument d = Doc("<select id=s><option id=a>A</option><option id=b>B</option><option id=c>C</option></select>");
            MutableNode a = Find(d, "a"), b = Find(d, "b"), c = Find(d, "c"), s = Find(d, "s");
            Assert.True(a.Checked);
            Body(d).MoveBefore(a, default);
            Assert.True(a.Checked);
            Assert.True(b.Checked);
            Assert.False(c.Checked);
            Body(d).MoveBefore(b, default);
            Assert.True(a.Checked);
            Assert.True(b.Checked);
            Assert.True(c.Checked);
            s.MoveBefore(a, c);
            Assert.True(a.Checked);
            Assert.True(b.Checked);
            Assert.False(c.Checked);
        }

        [Fact]
        public void Selected_index_follows_an_option_moved_within_its_select()
        {
            MutableDocument d = Doc("<select id=s><option id=a>A</option><option id=b>B</option><option id=c selected>C</option></select>");
            MutableNode a = Find(d, "a"), b = Find(d, "b"), c = Find(d, "c"), s = Find(d, "s");
            s.MoveBefore(c, a);
            Assert.True(c.Checked);
            Assert.Equal(c, s.FirstChild);
            s.MoveBefore(b, default);
            Assert.True(c.Checked);
            Assert.False(b.Checked);
        }

        private const string TwoSelects = "<select id=first><optgroup id=m label=g><option id=a>a</option></optgroup><option>b</option></select><select id=second><option>c</option></select><div id=destination></div>";

        private static string Options(MutableNode select) => string.Concat(select.QuerySelectorAll("option").Select(o => o.TextContent));

        [Fact]
        public void An_optgroup_moves_between_selects_with_its_options()
        {
            MutableDocument d = Doc(TwoSelects);
            Find(d, "second").MoveBefore(Find(d, "m"), default);
            Assert.Equal("b", Options(Find(d, "first")));
            Assert.Equal("ca", Options(Find(d, "second")));
        }

        [Fact]
        public void An_optgroup_moved_out_can_join_another_select()
        {
            MutableDocument d = Doc(TwoSelects);
            Find(d, "destination").MoveBefore(Find(d, "m"), default);
            Assert.Equal("b", Options(Find(d, "first")));
            Find(d, "second").AppendChild(Find(d, "m"));
            Assert.Equal("ca", Options(Find(d, "second")));
        }
    }

    // moveBefore-id-map.html, moveBefore-shadow-boundary-id-change.html, moveBefore-disconnected-id-map.html, moveBefore-shadow-host-id-map.html
    public class IdMaps
    {
        [Fact]
        public void Into_a_shadow_root()
        {
            MutableDocument d = Doc("<div id=c></div><div id=target data-a></div><span id=target></span>");
            MutableNode root = Shadow(Find(d, "c")), div = Append(root, "div"), target = d.Root.GetElementById("target");
            Assert.True(root.GetElementById("target").IsNull);
            div.MoveBefore(target, default);
            Assert.Equal("span", d.Root.GetElementById("target").LocalName);
            Assert.Equal(target, root.GetElementById("target"));
        }

        [Fact]
        public void Between_shadow_roots()
        {
            MutableDocument d = Doc("<div id=h1></div><div id=h2></div>");
            MutableNode r1 = Shadow(Find(d, "h1")), r2 = Shadow(Find(d, "h2"));
            MutableNode c1 = Append(r1, "div"), c2 = Append(r2, "div"), div = Append(c1, "div");
            div.SetAttribute("id", "a");
            Assert.Equal(div, r1.GetElementById("a"));
            Assert.True(r2.GetElementById("a").IsNull);
            c2.MoveBefore(div, default);
            Assert.True(r1.GetElementById("a").IsNull);
            Assert.Equal(div, r2.GetElementById("a"));
        }

        [Fact]
        public void Swapping_duplicate_ids()
        {
            MutableDocument d = Doc("<div id=p><div id=duplicate data-a></div><div id=duplicate data-b></div></div>");
            MutableNode p = Find(d, "p"), a = p.FirstChild, b = a.NextSibling;
            Assert.Equal(a, d.Root.GetElementById("duplicate"));
            p.MoveBefore(b, a);
            Assert.Equal(b, d.Root.GetElementById("duplicate"));
            p.MoveBefore(a, b);
            Assert.Equal(a, d.Root.GetElementById("duplicate"));
        }

        [Fact]
        public void Changing_the_id_after_moving_into_a_shadow_root()
        {
            MutableDocument d = Doc("<div id=h></div><div id=moved></div>");
            MutableNode root = Shadow(Find(d, "h")), e = Find(d, "moved");
            root.MoveBefore(e, default);
            e.SetAttribute("id", "renamed");
            Assert.Equal(e, root.GetElementById("renamed"));
            Assert.True(d.Root.GetElementById("renamed").IsNull);
        }

        [Fact]
        public void Changing_the_id_after_moving_out_of_a_shadow_root()
        {
            MutableDocument d = Doc("<div id=h></div>");
            MutableNode root = Shadow(Find(d, "h")), e = Append(root, "div");
            e.SetAttribute("id", "out");
            Body(d).MoveBefore(e, default);
            Assert.Equal(e, d.Root.GetElementById("out"));
            e.SetAttribute("id", "renamed");
            Assert.Equal(e, d.Root.GetElementById("renamed"));
            Assert.True(d.Root.GetElementById("out").IsNull);
            Assert.True(root.GetElementById("renamed").IsNull);
        }

        [Fact]
        public void A_move_in_a_disconnected_tree_leaves_the_documents_ids_alone()
        {
            MutableDocument d = Doc("<div id=shared></div>");
            MutableNode documentElement = d.Root.GetElementById("shared");
            MutableNode root = d.CreateElement("div"), e = Append(root, "div"), newParent = Append(root, "div");
            e.SetAttribute("id", "shared");
            newParent.MoveBefore(e, default);
            Assert.Equal(documentElement, d.Root.GetElementById("shared"));
            Body(d).AppendChild(root);
            Assert.Equal(documentElement, d.Root.GetElementById("shared"));
            documentElement.Remove();
            Assert.Equal(e, d.Root.GetElementById("shared"));
        }

        [Fact]
        public void Into_a_shadow_tree_inside_a_disconnected_tree()
        {
            MutableDocument d = Doc("<div id=shared></div>");
            MutableNode documentElement = d.Root.GetElementById("shared");
            MutableNode root = d.CreateElement("div"), host = Append(root, "div"), e = Append(root, "div");
            e.SetAttribute("id", "shared");
            MutableNode shadow = Shadow(host);
            shadow.MoveBefore(e, default);
            Assert.Equal(e, shadow.GetElementById("shared"));
            Assert.Equal(documentElement, d.Root.GetElementById("shared"));
            e.Remove();
            Assert.True(shadow.GetElementById("shared").IsNull);
        }

        [Fact]
        public void Out_of_a_shadow_tree_inside_a_disconnected_tree()
        {
            MutableDocument d = Doc(string.Empty);
            MutableNode root = d.CreateElement("div"), host = Append(root, "div"), shadow = Shadow(host), e = Append(shadow, "div");
            e.SetAttribute("id", "x");
            root.MoveBefore(e, default);
            Assert.True(shadow.GetElementById("x").IsNull);
            Assert.Equal(root, e.Parent);
        }

        [Fact]
        public void Moving_an_ancestor_of_a_host_leaves_the_ids_of_its_shadow_tree_alone()
        {
            MutableDocument d = Doc("<div id=old><div id=w><div id=h></div></div></div><div id=new></div>");
            MutableNode root = Shadow(Find(d, "h")), inner = Append(root, "div");
            inner.SetAttribute("id", "inner");
            Find(d, "new").MoveBefore(Find(d, "w"), default);
            Assert.Equal(inner, root.GetElementById("inner"));
            Assert.True(d.Root.GetElementById("inner").IsNull);
        }

        [Theory]
        [InlineData("select")]
        [InlineData("details")]
        public void Moving_a_select_or_details_leaves_the_ids_alone(string localName)
        {
            MutableDocument d = Doc("<div id=old></div><div id=new></div>");
            MutableNode e = Append(Find(d, "old"), localName);
            e.SetAttribute("id", "e");
            Find(d, "new").MoveBefore(e, default);
            Assert.Equal(e, d.Root.GetElementById("e"));
        }

        [Fact]
        public void Moving_a_host_leaves_the_ids_of_its_shadow_tree_alone()
        {
            MutableDocument d = Doc("<div id=old></div><div id=new></div><div id=shared></div>");
            MutableNode documentElement = d.Root.GetElementById("shared");
            MutableNode host = Append(Find(d, "old"), "div"), root = Shadow(host), inner = Append(root, "div");
            inner.SetAttribute("id", "shared");
            Find(d, "new").MoveBefore(host, default);
            Assert.Equal(inner, root.GetElementById("shared"));
            Assert.Equal(documentElement, d.Root.GetElementById("shared"));
        }
    }

    // focus-preserve.html, focus-within.html, dialog-moveBefore-shadow-root.html, fire-focusin-focusout.html, fieldset-child-blur-event.html
    public class FocusState
    {
        private static MutableNode Focused(MutableDocument d, string id)
        {
            MutableNode n = Find(d, id);
            Assert.True(Focus.FocusElement(n));
            return n;
        }

        private static List<string> Events(MutableDocument d)
        {
            var events = new List<string>();
            foreach (string type in (string[])["blur", "focusout", "focus", "focusin"])
            {
                d.Root.AddEventListener(type, e => events.Add(e.Type), new ListenerOptions { Capture = true });
            }

            return events;
        }

        private static void Within(MutableDocument d, params MutableNode[] expected) => Assert.Equal(expected, d.Root.QuerySelectorAll(":focus-within"));

        [Fact]
        public void A_focusable_element_keeps_focus()
        {
            MutableDocument d = Doc("<div><button id=b></button></div><div id=t></div>");
            MutableNode b = Focused(d, "b");
            Find(d, "t").MoveBefore(b, default);
            Assert.Equal(b, Focus.ActiveElement(d.Root));
        }

        [Fact]
        public void A_text_input_keeps_focus_and_its_value()
        {
            MutableDocument d = Doc("<div><input id=i></div><div id=t></div>");
            MutableNode i = Focused(d, "i");
            i.Value = "0123456789";
            Find(d, "t").MoveBefore(i, default);
            Assert.Equal(i, Focus.ActiveElement(d.Root));
            Assert.Equal("0123456789", i.Value);
        }

        private const string Sections = "<section id=old><button id=button></button><section id=new></section></section>";

        [Fact]
        public void Focus_within_follows_the_focused_element()
        {
            MutableDocument d = Doc(Sections);
            MutableNode b = Focused(d, "button");
            Within(d, d.DocumentElement, Body(d), Find(d, "old"), b);
            Find(d, "new").MoveBefore(b, default);
            Within(d, d.DocumentElement, Body(d), Find(d, "old"), Find(d, "new"), b);
        }

        [Fact]
        public void Focus_within_follows_an_ancestor_of_the_focused_element()
        {
            MutableDocument d = Doc("<section id=old><button id=button></button></section><section id=new></section>");
            MutableNode b = Focused(d, "button");
            Find(d, "new").MoveBefore(Find(d, "old"), default);
            Within(d, d.DocumentElement, Body(d), Find(d, "new"), Find(d, "old"), b);
        }

        [Fact]
        public void Focus_within_is_unchanged_under_the_same_parent()
        {
            MutableDocument d = Doc(Sections);
            MutableNode b = Focused(d, "button");
            Find(d, "old").MoveBefore(b, default);
            Within(d, d.DocumentElement, Body(d), Find(d, "old"), b);
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(false, true)]
        [InlineData(true, false)]
        public void An_open_dialog_moved_into_a_shadow_root_keeps_focus(bool modal, bool moveContainer)
        {
            MutableDocument d = Doc("<div id=old><dialog open id=dlg><button id=b></button></dialog></div><div id=h></div>");
            MutableNode dialog = Find(d, "dlg"), old = Find(d, "old"), host = Find(d, "h");
            if (modal)
            {
                d.SetFormState(dialog, FormStateKind.Modal, true);
            }

            MutableNode b = Focused(d, "b");
            MutableNode root = Shadow(host);
            root.MoveBefore(moveContainer ? old : dialog, default);
            Assert.True(dialog.HasAttribute("open"));
            Assert.Equal(modal, dialog.Matches(":modal"));
            Assert.Equal(b, Focus.ActiveElement(root));
            Assert.True(host.Matches(":focus-within"));
            if (!moveContainer)
            {
                Assert.False(old.Matches(":focus-within"));
            }
        }

        private const string Dialog = "<dialog open id=dlg><button id=b></button></dialog>";

        [Fact]
        public void A_dialog_moved_out_of_a_shadow_root_takes_focus_within_with_it()
        {
            MutableDocument d = Doc("<div id=h></div><div id=t></div>");
            MutableNode host = Find(d, "h"), target = Find(d, "t"), root = Shadow(host);
            root.SetInnerHtml(Dialog);
            MutableNode b = root.GetElementById("b");
            Assert.True(Focus.FocusElement(b));
            target.MoveBefore(root.FirstChild, default);
            Assert.Equal(b, Focus.ActiveElement(d.Root));
            Assert.False(host.Matches(":focus-within"));
            Assert.True(target.Matches(":focus-within"));
        }

        [Fact]
        public void A_slotted_dialog_moved_into_the_shadow_root_leaves_the_slot()
        {
            MutableDocument d = Doc("<div id=h>" + Dialog + "</div>");
            MutableNode host = Find(d, "h"), root = Shadow(host), slot = Append(root, "slot");
            MutableNode b = Find(d, "b");
            Assert.True(Focus.FocusElement(b));
            Assert.True(slot.Matches(":focus-within"));
            root.MoveBefore(Find(d, "dlg"), default);
            Assert.Equal(b, Focus.ActiveElement(root));
            Assert.True(host.Matches(":focus-within"));
            Assert.False(slot.Matches(":focus-within"));
        }

        [Fact]
        public void A_dialog_moved_into_a_slotted_position_gives_the_slot_focus_within()
        {
            MutableDocument d = Doc("<div id=old>" + Dialog + "</div><div id=h></div>");
            MutableNode old = Find(d, "old"), host = Find(d, "h"), slot = Append(Shadow(host), "slot");
            MutableNode b = Find(d, "b");
            Assert.True(Focus.FocusElement(b));
            host.MoveBefore(Find(d, "dlg"), default);
            Assert.Equal(b, Focus.ActiveElement(d.Root));
            Assert.False(old.Matches(":focus-within"));
            Assert.True(slot.Matches(":focus-within"));
            Assert.True(host.Matches(":focus-within"));
        }

        [Fact]
        public void A_dialog_moved_to_a_host_with_no_slot_clears_focus_within_on_old_ancestors()
        {
            MutableDocument d = Doc("<div id=old>" + Dialog + "</div><div id=h></div>");
            MutableNode old = Find(d, "old"), host = Find(d, "h");
            Shadow(host);
            Assert.True(Focus.FocusElement(Find(d, "b")));
            host.MoveBefore(Find(d, "dlg"), default);
            Assert.False(old.Matches(":focus-within"));
            Assert.False(Body(d).Matches(":focus-within"));
            Assert.False(d.DocumentElement.Matches(":focus-within"));
        }

        [Fact]
        public void A_moved_host_of_a_focused_dialog_takes_focus_within_with_it()
        {
            MutableDocument d = Doc("<div id=old><div id=h></div></div><div id=new></div>");
            MutableNode old = Find(d, "old"), now = Find(d, "new"), root = Shadow(Find(d, "h"));
            root.SetInnerHtml(Dialog);
            MutableNode b = root.GetElementById("b");
            Assert.True(Focus.FocusElement(b));
            now.MoveBefore(Find(d, "h"), default);
            Assert.Equal(b, Focus.ActiveElement(root));
            Assert.False(old.Matches(":focus-within"));
            Assert.True(now.Matches(":focus-within"));
        }

        [Theory]
        [InlineData("button")]
        [InlineData("fieldset")]
        [InlineData("same")]
        public void No_focus_events_fire(string moved)
        {
            MutableDocument d = Doc("<div><fieldset id=fieldset><button id=button></button></fieldset></div><div id=t></div>");
            Focused(d, "button");
            List<string> events = Events(d);
            if (moved == "same")
            {
                Find(d, "fieldset").MoveBefore(Find(d, "button"), default);
            }
            else
            {
                Find(d, "t").MoveBefore(Find(d, moved), default);
            }

            Assert.Empty(events);
            Assert.Equal(Find(d, "button"), Focus.FocusedElement(d));
        }
    }

    // popover-preserve.html, modal-dialog.html (the host reports the showing and modal states)
    public class TopLayerStates
    {
        [Theory]
        [InlineData(FormStateKind.PopoverOpen, ":popover-open")]
        [InlineData(FormStateKind.Modal, ":modal")]
        public void The_state_is_kept(FormStateKind kind, string selector)
        {
            MutableDocument d = Doc("<section><dialog popover id=e></dialog></section><section id=t></section>");
            MutableNode e = Find(d, "e");
            d.SetFormState(e, kind, true);
            Find(d, "t").MoveBefore(e, default);
            Assert.True(e.Matches(selector));
        }
    }

    // slotchange-events.html, moveBefore-slot.html, moveBefore-slotted-*-crash.html, moveBefore-shadow-root.html,
    // moveBefore-from-light-to-shadow.html, moveBefore-dir-auto-shadow-host.html (slot assignment)
    public class Slots
    {
        private static (MutableDocument D, MutableNode Host, MutableNode Root, MutableNode Slot) Setup()
        {
            MutableDocument d = Doc("<div id=host></div>");
            MutableNode host = Find(d, "host"), root = Shadow(host), slot = Append(root, "slot");
            d.TakeSlotChanges();
            return (d, host, root, slot);
        }

        [Fact]
        public void Default_content_moved_into_a_slot_signals()
        {
            (MutableDocument d, _, MutableNode root, MutableNode slot) = Setup();
            MutableNode p = Append(root, "p");
            slot.MoveBefore(p, default);
            Assert.Equal([slot], d.TakeSlotChanges());
        }

        [Fact]
        public void Default_content_moved_out_of_a_slot_signals()
        {
            (MutableDocument d, _, MutableNode root, MutableNode slot) = Setup();
            MutableNode p = Append(slot, "p");
            d.TakeSlotChanges();
            root.MoveBefore(p, default);
            Assert.Equal([slot], d.TakeSlotChanges());
        }

        [Fact]
        public void A_slottable_moved_into_and_out_of_a_host_signals()
        {
            (MutableDocument d, MutableNode host, _, MutableNode slot) = Setup();
            MutableNode p = Append(Body(d), "p");
            host.MoveBefore(p, default);
            Assert.Equal([p], slot.GetAssignedNodes());
            Assert.Equal([slot], d.TakeSlotChanges());
            Body(d).MoveBefore(p, default);
            Assert.Empty(slot.GetAssignedNodes());
            Assert.Equal([slot], d.TakeSlotChanges());
        }

        [Fact]
        public void Moving_a_slot_assigns_slottables()
        {
            (MutableDocument d, MutableNode host, MutableNode root, MutableNode slot) = Setup();
            MutableNode p = Append(host, "p");
            Assert.Equal([p], slot.GetAssignedNodes());
            Body(d).MoveBefore(slot, default);
            Assert.Empty(slot.GetAssignedNodes());
            root.MoveBefore(slot, default);
            Assert.Equal([p], slot.GetAssignedNodes());
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_slotted_child_moved_elsewhere_is_no_longer_assigned(bool text)
        {
            (MutableDocument d, MutableNode host, _, MutableNode slot) = Setup();
            MutableNode child = text ? d.CreateTextNode("x") : d.CreateElement("u");
            host.AppendChild(child);
            Body(d).MoveBefore(child, default);
            Assert.Empty(slot.GetAssignedNodes());
            Assert.True(child.AssignedSlot.IsNull);
        }

        [Fact]
        public void A_slotted_child_moved_to_the_end_of_its_host_stays_assigned()
        {
            (MutableDocument d, MutableNode host, _, MutableNode slot) = Setup();
            MutableNode span = Append(host, "span");
            host.MoveBefore(span, default);
            Assert.Equal([span], slot.GetAssignedNodes());
        }

        [Fact]
        public void Children_of_a_shadow_root_reorder()
        {
            (_, _, MutableNode root, MutableNode slot) = Setup();
            MutableNode second = Append(root, "p");
            root.MoveBefore(second, slot);
            Assert.Equal(second, root.FirstChild);
            Assert.Equal(slot, root.LastChild);
        }

        [Fact]
        public void A_child_moved_into_another_host_is_assigned_there()
        {
            (MutableDocument d, _, _, MutableNode slot) = Setup();
            MutableNode parent = Append(Body(d), "div"), child = Append(parent, "div");
            Find(d, "host").MoveBefore(child, default);
            Assert.Equal(slot, child.AssignedSlot);
        }
    }

    // moveBefore-selector-matching.html, moveBefore-child-list-selector-invalidation.html, moveBefore-lang.html, moveBefore-dir.html,
    // moveBefore-style-roots.html, style-applies.html, stylesheet-cascade-order.html (with style elements)
    public class Styles
    {
        [Fact]
        public void A_descendant_selector_matches_after_the_move()
        {
            MutableDocument d = Doc("<style>#new #target{color:green}</style><div id=new></div><div><div id=mv><div id=target></div></div></div>");
            Find(d, "new").MoveBefore(Find(d, "mv"), default);
            Assert.Equal(Green, Color(d, Find(d, "target")));
        }

        private const string ListRules = "<style>.has:has(>.marked){color:green}.empty:empty{color:green}.first>:first-child{color:green}.last>:last-child{color:green}"
            + ".nth>:nth-child(2){color:green}.nthlast>:nth-last-child(2){color:green}.sib>.a+.b{color:green}</style>";

        [Theory]
        [InlineData("<div id=s class=has><span id=m class=marked></span></div><div id=t class=has></div>", "m", null, "s", "t")]
        [InlineData("<div id=s class=empty><span id=m></span></div><div id=t class=empty></div>", "m", null, "t", "s")]
        [InlineData("<div class=first><span id=m></span><span id=n></span></div><div id=t class=first><span id=e></span></div>", "m", "e", "e", "n")]
        [InlineData("<div class=last><span id=p></span><span id=m></span></div><div id=t class=last><span id=e></span></div>", "m", null, "e", "p")]
        [InlineData("<div class=nth><span id=m></span><span></span><span id=n></span></div><div id=t class=nth><span></span><span id=e></span></div>", "m", "e", "e", "n")]
        [InlineData("<div class=nthlast><span id=p></span><span></span><span id=m></span></div><div id=t class=nthlast><span id=e></span><span></span></div>", "m", null, "e", "p")]
        [InlineData("<div class=sib><span class=a></span><span id=m></span><span id=n class=b></span></div><div id=t class=sib><span class=a></span><span id=e class=b></span></div>", "m", "e", "e", "n")]
        public void Child_list_selectors_are_re_evaluated_on_both_parents(string body, string moved, string? before, string losesColor, string gainsColor)
        {
            MutableDocument d = Doc(ListRules + body);
            MutableNode lose = Find(d, losesColor), gain = Find(d, gainsColor);
            Assert.Equal(Green, Color(d, lose));
            Assert.NotEqual(Green, Color(d, gain));
            Find(d, "t").MoveBefore(Find(d, moved), before is null ? default : Find(d, before));
            Assert.NotEqual(Green, Color(d, lose));
            Assert.Equal(Green, Color(d, gain));
        }

        [Fact]
        public void First_child_follows_a_reorder_within_one_parent()
        {
            MutableDocument d = Doc(ListRules + "<div id=p class=first><span id=a></span><span id=m></span></div>");
            Find(d, "p").MoveBefore(Find(d, "m"), Find(d, "a"));
            Assert.Equal(Green, Color(d, Find(d, "m")));
            Assert.NotEqual(Green, Color(d, Find(d, "a")));
        }

        [Fact]
        public void Empty_follows_a_moved_text_node()
        {
            MutableDocument d = Doc(ListRules + "<div id=s class=empty>text</div><div id=t class=empty></div>");
            Find(d, "t").MoveBefore(Find(d, "s").FirstChild, default);
            Assert.Equal(Green, Color(d, Find(d, "s")));
            Assert.NotEqual(Green, Color(d, Find(d, "t")));
        }

        [Theory]
        [InlineData("lang", "en", "fr", ":lang(en)", ":lang(fr)")]
        [InlineData("dir", "ltr", "rtl", ":dir(ltr)", ":dir(rtl)")]
        public void Inherited_language_and_direction_follow(string attribute, string from, string to, string old, string now)
        {
            MutableDocument d = Doc($"<div {attribute}={from}><span id=target><span id=inner>x</span></span></div><div {attribute}={to} id=dest></div>");
            MutableNode target = Find(d, "target"), inner = Find(d, "inner");
            Assert.True(target.Matches(old) && inner.Matches(old));
            Find(d, "dest").MoveBefore(target, default);
            Assert.False(target.Matches(old) || inner.Matches(old));
            Assert.True(target.Matches(now) && inner.Matches(now));
        }

        [Fact]
        public void The_old_parents_later_class_does_not_reach_the_moved_subtree()
        {
            MutableDocument d = Doc("<style>.red .target{color:red}</style><div id=old><div id=m class=red><span id=t class=target></span></div></div><div id=new></div>");
            Find(d, "new").MoveBefore(Find(d, "m"), default);
            Find(d, "old").SetAttribute("class", "red");
            Assert.Equal("rgb(255, 0, 0)", Color(d, Find(d, "t")));
        }

        [Fact]
        public void A_moved_style_element_still_applies()
        {
            MutableDocument d = Doc("<div id=t></div><style id=s>#t{color:green}</style>");
            d.DocumentElement.FirstChild.MoveBefore(Find(d, "s"), default);
            Assert.Equal(Green, Color(d, Find(d, "t")));
        }

        [Fact]
        public void Moving_a_style_sheet_changes_its_cascade_order()
        {
            MutableDocument d = Doc("<style id=purple>#t{color:purple}</style><style id=blue>#t{color:blue}</style><div id=t></div>");
            MutableNode purple = Find(d, "purple"), blue = Find(d, "blue");
            Assert.Equal("rgb(0, 0, 255)", Color(d, Find(d, "t")));
            Body(d).MoveBefore(blue, purple);
            Assert.Equal("rgb(128, 0, 128)", Color(d, Find(d, "t")));
            Body(d).MoveBefore(purple, blue);
            Assert.Equal("rgb(0, 0, 255)", Color(d, Find(d, "t")));
        }
    }

    // The crash regressions that exercise the DOM: each call must go through.
    public class CrashRegressions
    {
        [Theory]
        [InlineData("<div id=p><span></span><!-- comment --></div>", "#p", "comment", "span")]
        [InlineData("<div id=moved></div><div id=p></div>", "#p", "#moved", null)]
        [InlineData("<input id=moved>", "body", "#moved", null)]
        [InlineData("<details id=d><summary></summary></details><menu id=p></menu>", "#p", "#d", null)]
        [InlineData("<select><option></option><hr id=m><option></option></select><select id=p><option></option></select>", "#p", "#m", null)]
        [InlineData("<select><optgroup id=m><option></option></optgroup></select><div id=p></div>", "#p", "#m", null)]
        public void The_move_goes_through(string body, string parent, string node, string? before)
        {
            MutableDocument d = Doc(body);
            MutableNode p = d.Root.QuerySelector(parent);
            MutableNode n = node == "comment" ? p.LastChild : d.Root.QuerySelector(node);
            MutableNode child = before is null ? default : p.QuerySelector(before);
            p.MoveBefore(n, child);
            Assert.Equal(p, n.Parent);
            n.Remove();
        }
    }
}
