using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Xunit;
using RecursiveAI.OneHtml.Mutation;
using RecursiveAI.OneHtml.Tests.Html5lib;

namespace RecursiveAI.OneHtml.Tests.Mutation;

// Markup written into the working document goes from the parser's columns into the document's. It has to give what parsing into a snapshot
// document and importing its nodes gives: that path is kept behind a switch and the two are compared on random documents and writes.
public sealed class FragmentWriteTests
{
    private static readonly string[] s_contexts =
    [
        "div", "table", "tbody", "tr", "td", "select", "template", "svg", "g", "foreignObject", "math", "mi", "annotation-xml",
        "textarea", "title", "script", "style", "ul", "form", "p", "html", "body", "head", "x-a", "noscript", "plaintext",
    ];

    private static readonly string[] s_pieces =
    [
        "<div>", "</div>", "<p>", "</p>", "<table>", "<tr>", "<td>", "</table>", "<tbody>", "<caption>", "<col>", "<select>", "<option selected>",
        "<optgroup>", "</select>", "<selectedcontent></selectedcontent>", "<button>", "<template>", "</template>", "<svg>", "</svg>",
        "<math>", "</math>", "<mi>", "<annotation-xml encoding=text/html>", "<foreignObject>", "<a xlink:href='#x' xml:lang=en xmlns:xlink='http://www.w3.org/1999/xlink'>",
        "<b>", "<i>", "</b>", "</i>", "<a>", "</a>", "<form>", "</form>", "<input type=checkbox checked name=n>", "<input value='&amp;x'>",
        "<x-a>", "<x-a one=1 two='2'>", "</x-a>", "<x-b>", "<button is=x-c>", "<div is=x-none customelementregistry>", "<p customelementregistry>",
        "<li class=\"\" data-id=\"id1\" data-priority=4 a b c d e f>", "<div a=1 a=2 b>", "text", " ", "\r\n", "&amp;&#x41;&notin;", "\0", "<!--c-->",
        "<?pi d?>", "<!doctype html>", "<script>s<b></script>", "<style>p{}</style>", "<textarea>\n<b>", "</textarea>", "<pre>\n\n", "<image>",
        "<template shadowrootmode=open>", "<template shadowrootmode=closed shadowrootclonable shadowrootreferencetarget=r>", "<slot name=s>",
        "<frameset>", "<body class=b>", "<html lang=en>", "<head>", "<plaintext>",
    ];

    private sealed class Log : MutationHooks
    {
        public List<string> Entries { get; } = [];

        private static string Name(MutableNode n) => n.IsNull ? "-" : n.Kind + ":" + n.RawSlot + "." + n.Generation;

        public override void InsertionSteps(MutableNode inserted) => Entries.Add("insert " + Name(inserted) + " in " + Name(inserted.Parent));
        public override void PostConnectionSteps(MutableNode connected) => Entries.Add("connected " + Name(connected));
        public override void RemovingSteps(MutableNode removed, MutableNode oldParent) => Entries.Add("remove " + Name(removed) + " from " + Name(oldParent));
        public override void ChildrenChangedSteps(MutableNode parent) => Entries.Add("children " + Name(parent));
        public override void AttributeChangeSteps(MutableNode element, string localName, AttributeNamespace ns, string? oldValue, string? value) =>
            Entries.Add($"attribute {Name(element)} in {Name(element.Parent)} {ns} {localName} {oldValue} {value}");
        public override void SlotChangeSteps(MutableNode slot) => Entries.Add("slot " + Name(slot));
        public override void CustomElementStateChangeSteps(MutableNode element, CustomElementState state) => Entries.Add("state " + Name(element) + " " + state);
    }

    private sealed class World
    {
        public MutableDocument Document { get; }
        public Log Hooks { get; } = new();
        public Log ByName { get; } = new();
        public List<CustomElementTests.Def> Definitions { get; } = [];
        public List<string> Records { get; } = [];
        public MutableNode Target { get; }

        private readonly MutationObserver? _observer;

        public World(bool imports, string context, int shape, bool scripting)
        {
            Document = MutableDocument.Parse("<!doctype html><body><div id=host></div></body>", new ParseOptions { ScriptingEnabled = scripting });
            Document.ImportsFragments = imports;
            MutableNode body = Document.Root.QuerySelector("body");
            if ((shape & 1) != 0)
            {
                foreach (CustomElementTests.Def d in new CustomElementTests.Def[] { new("x-a", observed: ["one", "class"]), new("x-b", face: true), new("x-c", "button") })
                {
                    Document.CustomElements.Define(d);
                    Definitions.Add(d);
                }
            }

            ElementNamespace ns = context is "svg" or "g" or "foreignObject" ? ElementNamespace.Svg : context is "math" or "mi" or "annotation-xml" ? ElementNamespace.MathMl : ElementNamespace.Html;
            MutableNode element = Document.CreateElement(context, ns);
            if ((shape & 2) != 0)
            {
                // Detached.
            }
            else if ((shape & 4) != 0)
            {
                MutableNode form = Document.CreateElement("form");
                body.AppendChild(form);
                form.AppendChild(element);
            }
            else
            {
                body.AppendChild(element);
            }

            Target = element;
            if ((shape & 8) != 0 && context is "div" or "p")
            {
                Target = element.AttachShadow(new ShadowRootInit(ShadowRootMode.Open));
            }

            Target.SetInnerHtml("<i>old</i><x-a></x-a>tail");
            if ((shape & 16) != 0)
            {
                Document.AddMutationHooks(Hooks);
                Document.AddMutationHooks(ByName, "input");
                Document.AddMutationHooks(ByName, "a", ElementNamespace.Svg);
            }

            if ((shape & 32) != 0)
            {
                _observer = new MutationObserver((records, _) => Records.AddRange(records.Select(r =>
                    $"{r.TypeName} {Key(r.Target)} +{string.Join(',', r.AddedNodes.Select(Key))} -{string.Join(',', r.RemovedNodes.Select(Key))} {Key(r.PreviousSibling)} {Key(r.NextSibling)}")));
                _observer.Observe(Document.Root, new MutationObserverInit { ChildList = true, Subtree = true, Attributes = true });
                if (Target.Kind == NodeKind.ShadowRoot || (shape & 2) != 0)
                {
                    _observer.Observe(Target, new MutationObserverInit { ChildList = true, Subtree = true });
                }
            }
        }

        private static string Key(MutableNode n) => n.IsNull ? "-" : n.RawSlot + "." + n.Generation;

        public string Observed()
        {
            Document.NotifyMutationObservers();
            var s = new StringBuilder();
            Dump(s, Document.Root);
            Dump(s, Target.Kind == NodeKind.ShadowRoot ? Target.Host : Target);
            s.Append("\nrecords\n").AppendJoin('\n', Records);
            s.Append("\nhooks\n").AppendJoin('\n', Hooks.Entries);
            s.Append("\nby name\n").AppendJoin('\n', ByName.Entries);
            foreach (CustomElementTests.Def d in Definitions)
            {
                s.Append('\n').Append(d.Name).Append(": ").AppendJoin(',', d.Types);
            }

            Node root = Document.Commit().Snapshot.Document.Root;
            s.Append('\n').Append(root.Document!.SerializeChildren(root));
            return s.ToString();
        }

        private void Dump(StringBuilder s, MutableNode root)
        {
            var open = new Stack<(MutableNode Node, int Depth)>();
            open.Push((root, 0));
            while (open.Count > 0)
            {
                (MutableNode n, int depth) = open.Pop();
                s.Append('\n').Append(' ', depth).Append(Key(n)).Append(' ').Append(n.Kind);
                if (n.Kind == NodeKind.Element)
                {
                    s.Append(' ').Append(n.NamespaceUri).Append(' ').Append(n.Prefix).Append(':').Append(n.LocalName);
                    for (int i = 0; i < n.AttributeCount; i++)
                    {
                        MutableAttr a = Document.AttrAt(n.RawSlot, i);
                        s.Append(' ').Append(a.NamespaceUri).Append('|').Append(a.LocalName).Append('=').Append(a.Value);
                    }

                    s.Append(' ').Append(Document.CustomElements.GetState(n)).Append(' ').Append(Document.CustomElements.GetIsValue(n));
                }
                else if (n.Kind == NodeKind.ProcessingInstruction)
                {
                    s.Append(' ').Append(n.LocalName).Append(' ').Append(n.Data);
                }
                else
                {
                    s.Append(' ').Append(n.Data);
                }

                var next = new List<MutableNode>();
                if (n.Kind == NodeKind.Element)
                {
                    if (!n.ShadowRoot.IsNull)
                    {
                        next.Add(n.ShadowRoot);
                    }

                    if (!n.TemplateContent.IsNull)
                    {
                        next.Add(n.TemplateContent);
                    }
                }

                for (MutableNode c = n.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    next.Add(c);
                }

                for (int i = next.Count - 1; i >= 0; i--)
                {
                    open.Push((next[i], depth + 1));
                }
            }
        }
    }

    private static string Markup(Random r)
    {
        var s = new StringBuilder();
        for (int i = r.Next(1, 30); i > 0; i--)
        {
            s.Append(s_pieces[r.Next(s_pieces.Length)]);
        }

        return s.ToString();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void RandomWritesMatchImporting(int part)
    {
        for (int seed = part * 1000; seed < (part + 1) * 1000; seed++)
        {
            var r = new Random(seed);
            string context = s_contexts[r.Next(s_contexts.Length)];
            int shape = r.Next(64);
            bool scripting = r.Next(2) == 0;
            var taken = new World(false, context, shape, scripting);
            var imported = new World(true, context, shape, scripting);
            for (int write = 0; write < 3; write++)
            {
                string markup = Markup(r);
                int how = r.Next(8);
                string? failed = Write(taken, markup, how);
                Assert.Equal(Write(imported, markup, how), failed);
                string expected = imported.Observed();
                string actual = taken.Observed();
                Assert.True(expected == actual, $"seed {seed} write {write} context {context} shape {shape} how {how}: {markup}\n--- imported\n{expected}\n--- taken\n{actual}");
            }
        }
    }

    private static string? Write(World w, string markup, int how)
    {
        try
        {
            switch (how)
            {
                case 0:
                    w.Target.SetHtmlUnsafe(markup);
                    break;
                case 1 or 2 when w.Target.Kind == NodeKind.Element && !w.Target.Parent.IsNull:
                    w.Target.InsertAdjacentHtml(how == 1 ? InsertPosition.BeforeBegin : InsertPosition.AfterBegin, markup);
                    break;
                case 3:
                    MutableNode context = w.Target.Kind == NodeKind.Element ? w.Target : w.Target.Host;
                    w.Target.AppendChild(w.Document.ParseFragment(markup, context));
                    break;
                default:
                    w.Target.SetInnerHtml(markup);
                    break;
            }

            return null;
        }
        catch (DomException e)
        {
            return e.Kind.ToString();
        }
    }

    [Fact]
    public void Html5libFragmentCasesGiveTheSameTreeAsImporting()
    {
        int cases = 0;
        foreach (string file in TreeConstructionSuite.Files())
        {
            foreach (TreeCase c in TreeConstructionSuite.Load(file))
            {
                if (c.FragmentContext is null)
                {
                    continue;
                }

                string[] parts = c.FragmentContext.Split(' ');
                ElementNamespace ns = parts.Length == 1 ? ElementNamespace.Html : parts[0] == "svg" ? ElementNamespace.Svg : ElementNamespace.MathMl;
                string Run(bool imports)
                {
                    MutableDocument d = MutableDocument.Parse("<!doctype html>", new ParseOptions { ScriptingEnabled = c.Scripting ?? false });
                    d.ImportsFragments = imports;
                    MutableNode context = d.CreateElement(parts[^1], ns);
                    context.SetInnerHtml(c.Data);
                    d.Root.QuerySelector("body").AppendChild(context);
                    Node at = d.Commit().Snapshot.ToNode(context);
                    return TreeConstructionSuite.Dump(at);
                }

                Assert.True(Run(true) == Run(false), $"{file} #{c.Index}: {c.Data}");
                cases++;
            }
        }

        Assert.True(cases > 100, "cases: " + cases);
    }

    private static string Written(MutableDocument d)
    {
        Node root = d.Commit().Snapshot.Document.Root;
        return root.Document!.SerializeChildren(root);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void MarkupPastALimitLeavesNothingBehind(int limit)
    {
        var options = limit switch
        {
            1 => new MutableDocumentOptions { MaxNodes = 40 },
            2 => new MutableDocumentOptions { MaxTotalAttributes = 8 },
            3 => new MutableDocumentOptions { MaxValueLength = 10 },
            _ => new MutableDocumentOptions { MaxAttributesPerElement = 3 },
        };
        MutableDocument d = MutableDocument.Parse("<!doctype html><div></div>", null, options);
        MutableNode div = d.Root.QuerySelector("div");
        div.SetInnerHtml("<p a=1>old</p>");
        string before = Written(d);
        string many = string.Concat(Enumerable.Repeat("<b>x</b>", 30)) + "<i a b c d e f g h i>a long run of text</i>";
        for (int i = 0; i < 50; i++)
        {
            Assert.Throws<DomException>(() => div.SetInnerHtml("<u a=1>ok</u><table><template><s>" + many));
        }

        Assert.Equal(before, Written(d));
        div.SetInnerHtml("<p a=2>new</p>");
    }
}
