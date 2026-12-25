using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Parsing;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Mutation;

/// <summary>
/// A host that keeps a copy of the tree from the mutation hooks alone, compared with the real tree after every edit: what a script
/// runtime's live lists depend on. Also the steps that individual operations owe.
/// </summary>
public class HookModelTests
{
    /// <summary>The model: children and attributes per node from the steps; character data is read when a step says it may have changed.</summary>
    private sealed class Model : MutationHooks
    {
        private readonly Dictionary<ulong, List<ulong>> _children = [];
        private readonly Dictionary<ulong, ulong> _parent = [];
        private readonly Dictionary<ulong, Dictionary<(string?, string), string>> _attributes = [];
        private readonly Dictionary<ulong, string> _data = [];
        private bool _adopted;

        private List<ulong> Children(ulong key) => _children.TryGetValue(key, out List<ulong>? list) ? list : _children[key] = [];

        private Dictionary<(string?, string), string> Attributes(ulong key) =>
            _attributes.TryGetValue(key, out Dictionary<(string?, string), string>? map) ? map : _attributes[key] = [];

        private static bool IsData(MutableNode n) => n.Kind is NodeKind.Text or NodeKind.Comment or NodeKind.ProcessingInstruction;

        private void Detach(ulong key)
        {
            if (_parent.Remove(key, out ulong parent))
            {
                Children(parent).Remove(key);
            }
        }

        private void Attach(MutableNode node)
        {
            Detach(node.Key);
            List<ulong> list = Children(node.Parent.Key);
            int at = list.Count;
            for (MutableNode next = node.NextSibling; !next.IsNull; next = next.NextSibling)
            {
                int found = list.IndexOf(next.Key);
                if (found >= 0)
                {
                    at = found;
                    break;
                }
            }

            list.Insert(at, node.Key);
            _parent[node.Key] = node.Parent.Key;
        }

        // A tree nothing has announced: the document as it was at the start, or the contents of a template as it arrives.
        public void Learn(MutableNode node, bool attributes)
        {
            if (attributes && node.Kind == NodeKind.Element)
            {
                foreach (MutableAttr a in node.Attributes)
                {
                    Attributes(node.Key)[(a.NamespaceUri, a.LocalName)] = a.Value;
                }
            }

            if (IsData(node))
            {
                _data[node.Key] = node.Data;
            }

            foreach (MutableNode child in node.Children)
            {
                Attach(child);
                Learn(child, attributes);
            }

            if (node.Kind == NodeKind.Element)
            {
                if (!node.ShadowRoot.IsNull)
                {
                    Learn(node.ShadowRoot, attributes);
                }

                if (!node.TemplateContent.IsNull)
                {
                    Learn(node.TemplateContent, attributes);
                }
            }
        }

        public override void InsertionSteps(MutableNode inserted)
        {
            // Every node of an inserted tree is announced, in tree order, so what was known below this one is dropped.
            foreach (ulong child in Children(inserted.Key).ToArray())
            {
                Detach(child);
            }

            if (inserted.Kind == NodeKind.ShadowRoot)
            {
                return;
            }

            Attach(inserted);
            if (IsData(inserted))
            {
                _data[inserted.Key] = inserted.Data;
            }

            if (inserted.Kind == NodeKind.Element && !inserted.TemplateContent.IsNull)
            {
                // Insertion steps do not enter a template's contents.
                Learn(inserted.TemplateContent, attributes: false);
            }
        }

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent)
        {
            if (!oldParent.IsNull)
            {
                Detach(removed.Key);
            }
        }

        public override void MovingSteps(MutableNode moved, MutableNode oldParent)
        {
            if (_parent.TryGetValue(moved.Key, out ulong p) && p == oldParent.Key)
            {
                Attach(moved);
            }
        }

        public override void ChildrenChangedSteps(MutableNode parent)
        {
            foreach (MutableNode child in parent.Children)
            {
                if (IsData(child))
                {
                    _data[child.Key] = child.Data;
                }
            }
        }

        public override void AttributeChangeStepsNs(MutableNode element, string localName, string? namespaceUri, string? oldValue, string? value)
        {
            Dictionary<(string?, string), string> map = Attributes(element.Key);
            Assert.Equal(map.GetValueOrDefault((namespaceUri, localName)), oldValue);
            if (value is null)
            {
                map.Remove((namespaceUri, localName));
            }
            else
            {
                map[(namespaceUri, localName)] = value;
            }
        }

        public override void NodeAdopted(MutableNode oldNode, MutableNode newNode) => _adopted = true;

        public override void AdoptingSteps(MutableNode node, MutableDocument oldDocument)
        {
            // A node from another document arrives with its attributes; one that leaves a template's contents keeps its handle and is known.
            if (_adopted)
            {
                _adopted = false;
                foreach (MutableAttr a in node.Attributes)
                {
                    Attributes(node.Key)[(a.NamespaceUri, a.LocalName)] = a.Value;
                }
            }
        }

        internal static List<MutableNode> Kids(MutableNode n)
        {
            var list = new List<MutableNode>();
            foreach (MutableNode c in n.Children)
            {
                list.Add(c);
            }

            return list;
        }

        public void Check(MutableNode node, string what)
        {
            var stack = new Stack<MutableNode>();
            stack.Push(node);
            while (stack.Count > 0)
            {
                MutableNode n = stack.Pop();
                var real = Kids(n);
                List<ulong> known = _children.GetValueOrDefault(n.Key) ?? [];
                Assert.True(real.Select(c => c.Key).SequenceEqual(known), $"{what}: children of {Describe(n)} are {real.Count}, the hooks say {known.Count}");
                if (n.Kind == NodeKind.Element)
                {
                    var attributes = n.Attributes.ToDictionary(a => (a.NamespaceUri, a.LocalName), a => a.Value);
                    Dictionary<(string?, string), string> model = Attributes(n.Key);
                    Assert.True(
                        attributes.Count == model.Count && attributes.All(a => model.GetValueOrDefault(a.Key) == a.Value),
                        $"{what}: attributes of {Describe(n)} are [{string.Join(' ', attributes)}], the hooks say [{string.Join(' ', model)}]");
                    if (!n.ShadowRoot.IsNull)
                    {
                        stack.Push(n.ShadowRoot);
                    }

                    if (!n.TemplateContent.IsNull)
                    {
                        stack.Push(n.TemplateContent);
                    }
                }

                if (IsData(n) && n != node)
                {
                    Assert.True(_data.GetValueOrDefault(n.Key) == n.Data, $"{what}: data '{n.Data}', the hooks say '{_data.GetValueOrDefault(n.Key)}'");
                }

                real.ForEach(stack.Push);
            }
        }

        private static string Describe(MutableNode n) => n.Kind == NodeKind.Element ? "<" + n.LocalName + ">" : n.Kind.ToString();
    }

    private const string Page =
        "<!doctype html><body><div id=a class=x>one<span>two</span><!--c--></div>"
        + "<div id=host><template shadowrootmode=open shadowrootclonable><p title=s>in <b>shadow</b></p></template><i>light</i></div>"
        + "<template><section data-t=1>tpl<em>x</em></section><template><u>deep</u></template></template>"
        + "<select><button><selectedcontent></selectedcontent></button><option><b class=o>A</b><script>1</script></option><option><i>B</i></option></select>"
        + "<form><input name=n value=v><textarea>t</textarea></form><svg viewBox='0 0 1 1'><a xlink:href=#x></a></svg><x-a a=1><x-a></x-a></x-a>";

    private static readonly string[] Fragments =
    [
        "<p class=f>frag<b id=q>bold</b></p>", "text", "<template><i k=v>in</i></template>", "<div><template shadowrootmode=open><s d=1>sh</s></template></div>",
        "<option selected><em x=1>C</em></option>", "<table><tr><td a=b>c</table>", "<x-a k=2><em></em></x-a>",
    ];

    private static List<MutableNode> Reachable(MutableNode root)
    {
        var list = new List<MutableNode>();
        var stack = new Stack<MutableNode>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            MutableNode n = stack.Pop();
            list.Add(n);
            foreach (MutableNode c in n.Children)
            {
                stack.Push(c);
            }

            if (n.Kind == NodeKind.Element)
            {
                if (!n.ShadowRoot.IsNull)
                {
                    stack.Push(n.ShadowRoot);
                }

                if (!n.TemplateContent.IsNull)
                {
                    stack.Push(n.TemplateContent);
                }
            }
        }

        return list;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    public void A_tree_kept_from_the_hooks_stays_equal_to_the_tree_under_random_edits(int seed)
    {
        var random = new Random(seed);
        MutableDocument d = MutableDocument.Parse(Page);
        MutableDocument other = MutableDocument.Parse(Page);
        var model = new Model();
        model.Learn(d.Root, attributes: true);
        d.AddMutationHooks(model);
        // Half the runs take the paths an observer takes, and half have a custom element to upgrade.
        var observer = new MutationObserver((_, _) => { });
        if (seed % 2 == 0)
        {
            observer.Observe(d.Root, new MutationObserverInit { ChildList = true, Subtree = true });
        }

        if (seed > 4)
        {
            d.CustomElements.ExceptionReporter = _ => { };
            d.CustomElements.Define(new Def("x-a", fails: false));
        }

        model.Check(d.Root, "start");

        // Detached trees the edits have made or taken out; the taken out ones were announced, so they are compared too.
        var made = new List<MutableNode>();
        var removed = new List<MutableNode>();
        var log = new List<string>();
        for (int step = 0; step < 600; step++)
        {
            List<MutableNode> nodes = Reachable(d.Root);
            removed.RemoveAll(n => n.IsStale || !n.Parent.IsNull);
            made.RemoveAll(n => n.IsStale || !n.Parent.IsNull);
            foreach (MutableNode n in removed)
            {
                nodes.AddRange(Reachable(n));
            }

            MutableNode Pick(Func<MutableNode, bool> wanted)
            {
                var some = nodes.Where(wanted).ToList();
                return some.Count == 0 ? default : some[random.Next(some.Count)];
            }

            MutableNode element = Pick(n => n.Kind == NodeKind.Element);
            MutableNode parent = Pick(n => n.Kind is NodeKind.Element or NodeKind.ShadowRoot || (n.Kind == NodeKind.DocumentFragment && n.Parent.IsNull));
            MutableNode child = Pick(n => !n.Parent.IsNull && n.Parent.Kind != NodeKind.Document && n.LocalNameOrEmpty() is not ("body" or "head" or "html"));
            MutableNode data = Pick(n => n.Kind is NodeKind.Text or NodeKind.Comment);
            if (element.IsNull || parent.IsNull || child.IsNull || data.IsNull)
            {
                continue;
            }

            string fragment = Fragments[random.Next(Fragments.Length)];
            string name = new[] { "id", "class", "title", "selected", "name" }[random.Next(5)];
            MutableNode Source() => made.Count > 0 && random.Next(2) == 0 ? made[random.Next(made.Count)] : child;

            int op = random.Next(30);
            void Out(MutableNode n)
            {
                if (!n.IsNull && !n.IsStale && n.Parent.IsNull)
                {
                    removed.Add(n);
                }
            }

            log.Add($"{step}:{op}");
            try
            {
                switch (op)
                {
                    case 0:
                        parent.AppendChild(Source());
                        break;
                    case 1:
                        child.Parent.InsertBefore(Source(), child);
                        break;
                    case 2:
                        child.Remove();
                        Out(child);
                        break;
                    case 3:
                        MutableNode other3 = Source();
                        MutableNode replacement = random.Next(4) == 0 ? child : other3;
                        child.Parent.ReplaceChild(replacement, child);
                        Out(child);
                        break;
                    case 4:
                        parent.MoveBefore(child, default);
                        break;
                    case 5:
                        element.SetAttribute(name, "v" + random.Next(3));
                        break;
                    case 6:
                        element.RemoveAttribute(name);
                        break;
                    case 7:
                        element.ToggleClass("y");
                        element.SetStyleProperty("color", "red");
                        break;
                    case 8:
                        element.SetAttributeNS("urn:x", "p:" + name, "n");
                        break;
                    case 9:
                        var was = Model.Kids(parent);
                        parent.SetTextContent(random.Next(3) == 0 ? "" : "set");
                        was.ForEach(Out);
                        break;
                    case 10:
                        data.SetData(random.Next(3) == 0 ? data.Data : "d" + step);
                        break;
                    case 11:
                        data.AppendData("+");
                        data.DeleteData(0, 1);
                        break;
                    case 12:
                        data.SplitText(data.Data.Length / 2);
                        break;
                    case 13:
                        element.Normalize();
                        break;
                    case 14:
                        element.SetInnerHtml(fragment);
                        break;
                    case 15:
                        element.SetHtmlUnsafe(fragment);
                        break;
                    case 16:
                        element.InsertAdjacentHtml((InsertPosition)random.Next(4), fragment);
                        break;
                    case 17:
                        parent.ReplaceChildren([Source(), d.CreateTextNode("r")]);
                        break;
                    case 18:
                        made.Add(element.CloneNode(random.Next(3) != 0));
                        break;
                    case 19:
                        parent.AppendChild(d.ImportNode(Reachable(other.Root).Where(n => n.Kind == NodeKind.Element).Skip(random.Next(12)).First(), deep: true));
                        break;
                    case 20:
                        MutableNode foreign = Reachable(other.Root).Where(n => n.Kind == NodeKind.Element && n.LocalName is not ("html" or "head" or "body")).Skip(random.Next(8)).First();
                        parent.AppendChild(random.Next(2) == 0 ? foreign : d.AdoptNode(foreign));
                        other = MutableDocument.Parse(Page);
                        break;
                    case 21:
                        var shadowBefore = element.ShadowRoot.IsNull ? [] : Model.Kids(element.ShadowRoot);
                        element.AttachShadow(new ShadowRootInit(ShadowRootMode.Open)).AppendChild(d.CreateElement("b"));
                        shadowBefore.ForEach(Out);
                        break;
                    case 22:
                        MutableNode template = Pick(n => n.Kind == NodeKind.Element && n.LocalName == "template");
                        if (!template.IsNull && !template.TemplateContent.FirstChild.IsNull)
                        {
                            element.AppendChild(random.Next(2) == 0 ? template.TemplateContent : template.TemplateContent.FirstChild);
                        }

                        break;
                    case 23:
                        MutableNode into = Pick(n => n.Kind == NodeKind.Element && n.LocalName == "template");
                        if (!into.IsNull)
                        {
                            into.TemplateContent.AppendChild(child);
                        }

                        break;
                    case 24:
                        MutableNode from = Pick(n => n.Kind == NodeKind.Element && n.LocalName == "template");
                        if (!from.IsNull)
                        {
                            parent.AppendChild(d.ImportNode(from.TemplateContent, deep: true));
                        }

                        break;
                    case 25:
                        MutableNode option = Pick(n => n.Kind == NodeKind.Element && n.LocalName == "option");
                        if (!option.IsNull)
                        {
                            option.SetAttribute("selected", "");
                        }

                        break;
                    case 26:
                        element.SetAttributeNode(d.CreateAttribute(name));
                        break;
                    case 27:
                        d.AdoptNode(child);
                        Out(child);
                        break;
                    case 28:
                        element.SetTextContent("<" + step);
                        break;
                    default:
                        if (made.Count > 0)
                        {
                            parent.AppendChild(made[random.Next(made.Count)]);
                        }

                        break;
                }
            }
            catch (DomException)
            {
                // An edit the tree refuses changes nothing.
            }
            catch (ArgumentException)
            {
                // There was no node of the kind the edit needs.
            }

            string what = string.Join(' ', log.TakeLast(6));
            model.Check(d.Root, what);
            foreach (MutableNode n in removed.Where(n => !n.IsStale && n.Parent.IsNull && n.Kind != NodeKind.DocumentFragment))
            {
                model.Check(n, what + " (removed)");
            }
        }
    }

    private const string Parsed =
        "<!doctype html><body class=a><table>loose<tr><td>cell</table><b><p x=1>mis</b>nested</p>"
        + "<div><template shadowrootmode=open><slot></slot>s</template><span>l</span></div><template><i q=1>t</i></template>"
        + "<select><button><selectedcontent></selectedcontent></button><option><b>A</b></option><option selected>B<iframe></iframe></option></select>"
        + "<textarea>some text</textarea><body data-late=2 id=late><html lang=en><svg><title>t</title></svg></html>";

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void A_tree_kept_from_the_hooks_stays_equal_to_the_tree_while_it_is_parsed_and_reopened(int seed)
    {
        var random = new Random(seed);
        var parser = new IncrementalParser();
        var model = new Model();
        parser.Document.AddMutationHooks(model);
        for (int at = 0; at < Parsed.Length;)
        {
            int length = Math.Min(Parsed.Length - at, 1 + random.Next(9));
            parser.Feed(Parsed.AsSpan(at, length));
            at += length;
            model.Check(parser.Document.Root, "fed " + at);
        }

        var input = new DocumentInput(parser);
        parser.End();
        model.Check(parser.Document.Root, "ended");
        Assert.Equal("late", parser.Document.GetElementById("late").GetAttribute("id"));

        input.Open();
        model.Check(parser.Document.Root, "opened");
        input.Write("<p n=1>again");
        input.Write(" and more</p>");
        model.Check(parser.Document.Root, "written");
        input.Close();
        model.Check(parser.Document.Root, "closed");
    }

    private sealed class Log : MutationHooks
    {
        public readonly List<string> Calls = [];

        private static string Name(MutableNode n) => n.Kind switch
        {
            NodeKind.Element => n.LocalName,
            NodeKind.Text => "'" + n.Data + "'",
            _ => "#" + n.Kind,
        };

        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => Calls.Add("remove " + Name(removed));

        public override void InsertionSteps(MutableNode inserted) => Calls.Add("insert " + Name(inserted));

        public override void ChildrenChangedSteps(MutableNode parent) => Calls.Add("children " + Name(parent));

        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) =>
            Calls.Add($"attribute {element.LocalName} {localName}={value}");

        public override void CloningSteps(MutableNode copy, MutableNode source, bool subtree) => Calls.Add("clone " + Name(copy));

        public override void AdoptingSteps(MutableNode node, MutableDocument oldDocument) =>
            Calls.Add("adopt " + Name(node) + (oldDocument == node.Document!.TemplateContentsOwnerDocument ? " from a template" : ""));

        public override void CustomElementStateChangeSteps(MutableNode element, CustomElementState state) => Calls.Add($"state {element.LocalName} {state}");
    }

    private static (MutableDocument Document, Log Log) Logged(string html)
    {
        MutableDocument d = MutableDocument.Parse(html);
        var log = new Log();
        d.AddMutationHooks(log);
        return (d, log);
    }

    private static MutableNode One(MutableDocument d, string selector) => d.Root.QuerySelector(selector);

    [Fact]
    public void Attaching_a_shadow_root_over_a_declarative_one_removes_its_children_as_any_removal()
    {
        (MutableDocument d, Log log) = Logged("<div><template shadowrootmode=open><a></a><b></b></template></div>");
        var records = new List<string>();
        var observer = new MutationObserver((list, _) => records.AddRange(list.Select(r => r.RemovedNodes[0].LocalName + " " + r.RemovedNodes.Count)));
        MutableNode root = One(d, "div").ShadowRoot;
        observer.Observe(root, new MutationObserverInit { ChildList = true });

        Assert.Equal(root, One(d, "div").AttachShadow(new ShadowRootInit(ShadowRootMode.Open)));
        d.NotifyMutationObservers();

        Assert.Equal(["remove a", "children #ShadowRoot", "remove b", "children #ShadowRoot"], log.Calls);
        Assert.Equal(["a 1", "b 1"], records);
    }

    [Fact]
    public void Replacing_character_data_runs_the_children_changed_steps_of_the_parent()
    {
        (MutableDocument d, Log log) = Logged("<p>ab</p>");
        MutableNode text = One(d, "p").FirstChild;
        text.SetData("ab");
        text.AppendData("c");
        d.CreateTextNode("loose").SetData("x");
        Assert.Equal(["children p", "children p"], log.Calls);
    }

    [Fact]
    public void Replacing_a_child_with_itself_removes_and_inserts_it()
    {
        (MutableDocument d, Log log) = Logged("<p><a></a><b></b></p>");
        One(d, "p").ReplaceChild(One(d, "a"), One(d, "a"));
        Assert.Equal(["remove a", "children p", "insert a", "children p"], log.Calls);
    }

    [Fact]
    public void Copies_and_parsed_fragments_get_their_attribute_change_steps()
    {
        (MutableDocument d, Log log) = Logged("<div id=d><template><i t=1></i></template></div>");
        One(d, "div").CloneNode(true);
        Assert.Equal(["attribute div id=d", "clone div", "clone template", "attribute i t=1", "clone i"], log.Calls);

        log.Calls.Clear();
        d.ParseFragment("<a href=u></a>", One(d, "div"));
        Assert.Equal(["attribute a href=u"], log.Calls);
    }

    [Fact]
    public void A_shallow_clone_runs_the_cloning_steps_of_the_whole_clonable_shadow_tree()
    {
        (MutableDocument d, Log log) = Logged("<div><template shadowrootmode=open shadowrootclonable><a><b></b></a></template><i></i></div>");
        One(d, "div").CloneNode(false);
        Assert.Equal(["clone div", "clone #ShadowRoot", "clone a", "clone b"], log.Calls);
    }

    [Fact]
    public void A_clone_for_selectedcontent_makes_no_copy_of_what_it_leaves_out()
    {
        (MutableDocument d, Log log) = Logged("<select><button><selectedcontent></selectedcontent></button><option><b></b></option><option id=o><i><script></script></i></option></select>");
        One(d, "#o").SetAttribute("selected", "");
        Assert.DoesNotContain("clone script", log.Calls);
        Assert.Contains("clone i", log.Calls);
        Assert.True(One(d, "selectedcontent i").FirstChild.IsNull);
    }

    [Fact]
    public void A_node_that_leaves_template_contents_is_adopted_and_keeps_its_handle()
    {
        (MutableDocument d, Log log) = Logged("<div></div><template><a><b></b></a><c></c></template>");
        MutableNode content = One(d, "template").TemplateContent;
        MutableNode a = content.FirstChild;
        One(d, "div").AppendChild(a);
        Assert.Equal(["remove a", "remove b", "children #DocumentFragment", "adopt a from a template", "adopt b from a template", "insert a", "insert b", "children div"], log.Calls);

        log.Calls.Clear();
        MutableNode c = content.FirstChild;
        c.Remove();
        d.AdoptNode(c);
        d.AdoptNode(c);
        Assert.Equal(["remove c", "children #DocumentFragment", "adopt c from a template"], log.Calls);

        log.Calls.Clear();
        content.AppendChild(a);
        One(d, "div").AppendChild(d.ImportNode(content, deep: true));
        Assert.DoesNotContain(log.Calls, call => call.StartsWith("adopt", StringComparison.Ordinal));
    }

    [Fact]
    public void A_parser_that_rearranges_template_contents_adopts_nothing()
    {
        var parser = new IncrementalParser();
        var log = new Log();
        parser.Document.AddMutationHooks(log);
        parser.Feed("<template><b><p>x</b>y</p></template><template><table><b>f</table></template>".AsSpan());
        parser.End();
        Assert.Contains("remove p", log.Calls);
        Assert.DoesNotContain(log.Calls, call => call.StartsWith("adopt", StringComparison.Ordinal));
    }

    private sealed class Def(string name, bool fails) : CustomElementDefinition(name)
    {
        public override MutableNode Construct(MutableDocument document) =>
            fails ? throw new InvalidOperationException("no") : document.CustomElements.ConstructHtmlElement(this);
    }

    [Theory]
    [InlineData(false, CustomElementState.Custom)]
    [InlineData(true, CustomElementState.Failed)]
    public void An_upgrade_reports_the_new_custom_element_state(bool fails, CustomElementState state)
    {
        (MutableDocument d, Log log) = Logged("<x-a></x-a><x-b></x-b>");
        d.CustomElements.ExceptionReporter = _ => { };
        d.CustomElements.Define(new Def("x-a", fails));
        Assert.Equal(["state x-a " + state], log.Calls);

        // An element made already defined changes no state.
        log.Calls.Clear();
        d.CreateElement("x-a");
        Assert.Empty(log.Calls);
    }
}

internal static class HookModelNodes
{
    public static string LocalNameOrEmpty(this MutableNode n) => n.Kind == NodeKind.Element ? n.LocalName : "";
}
