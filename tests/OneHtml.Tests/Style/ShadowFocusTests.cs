using System;
using System.Collections.Generic;
using System.Text;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary>A focus move on a page with shadow roots restyles through the focus anchors along the flat tree and equals a full recompute.</summary>
public class ShadowFocusTests
{
    private const string DocumentSheet =
        "x-a:focus-within{outline-style:solid} x-a:focus{color:red} .o:focus-within x-a{margin-top:3px} x-a:focus-within::part(p){color:blue} " +
        "x-a:has(:focus){opacity:.5} i:focus{background-color:yellow} .o:focus-within > x-a > i{width:4px}";

    private static readonly string[] ShadowSheets =
    [
        ":host(:focus) b{color:teal} :host(:focus-within){height:2px} ::slotted(i:focus){background-color:green} span:focus-within{height:4px} button:focus-visible{color:red} slot:focus-within ~ span{width:5px}",
        ":host(:focus){outline-style:solid} :host-context(.o:focus-within) b{margin-left:2px} :host(:has(:focus)) span{color:navy} b:focus{color:orange}",
        ":host{color:green} span:focus{color:red} ::slotted(:focus-within){opacity:.4} :host(:focus-visible) slot{display:block}",
    ];

    private static string Build(Random r, int hosts, out string[] unused)
    {
        var sb = new StringBuilder("<!doctype html><style>" + DocumentSheet + "</style><body><div class=o>");
        for (int h = 0; h < hosts; h++)
        {
            string sheet = ShadowSheets[r.Next(ShadowSheets.Length)];
            string delegates = r.Next(3) == 0 ? " shadowrootdelegatesfocus" : string.Empty;
            sb.Append("<x-a id=h").Append(h).Append(r.Next(2) == 0 ? " tabindex=0" : string.Empty).Append("><template shadowrootmode=open").Append(delegates).Append("><style>").Append(sheet).Append("</style>");
            sb.Append("<span id=s").Append(h).Append(" part=p tabindex=0>x</span><b id=b").Append(h).Append(" tabindex=0>b</b><button id=bt").Append(h).Append(">go</button>");
            if (r.Next(2) == 0)
            {
                sb.Append("<x-a id=n").Append(h).Append("><template shadowrootmode=open><style>:host(:focus-within) i{color:red} i:focus{width:1px}</style><i id=d").Append(h).Append(" part=p tabindex=0>d</i></template></x-a>");
            }

            sb.Append("<slot id=sl").Append(h).Append("></slot></template><i id=l").Append(h).Append(" tabindex=0>l</i><u id=u").Append(h).Append(" tabindex=0>u</u></x-a>");
            for (int f = r.Next(40); f > 0; f--)
            {
                sb.Append("<div class=a><p>t</p></div>");
            }
        }

        sb.Append("</div></body>");
        unused = [];
        return sb.ToString();
    }

    [Theory]
    [InlineData("")]
    [InlineData(" shadowrootdelegatesfocus")]
    public void A_host_of_the_focused_element_matches_focus_and_not_focus_visible(string delegates)
    {
        // Each tree has its own sheet: the outer host is in the document, the inner one in its tree, the editor in the innermost.
        const string Rules = "div:focus{color:red} div:focus-visible{width:1px}";
        Document doc = Document.Parse(
            "<!doctype html><style>" + Rules + "</style><body><div id=o><template shadowrootmode=open><style>" + Rules
            + "</style><div id=h><template shadowrootmode=open" + delegates + "><style>" + Rules
            + " p{color:blue} :host(:focus-visible) p{color:red}</style><div id=e contenteditable>x</div><p>p</p></template></div></template></div>");
        Node outer = doc.GetElementById("o");
        Node inner = outer.ShadowRoot.QuerySelector("#h");
        Node editor = inner.ShadowRoot.QuerySelector("#e");
        DocumentStyles before = DocumentStyles.Create(doc);
        before.ComputeAll();

        var context = StyleContext.Default with { Focus = editor };
        DocumentStyles styles = before.WithContext(context);
        DocumentStyles fresh = DocumentStyles.Create(doc, context);

        foreach (DocumentStyles s in new[] { styles, fresh })
        {
            Assert.Equal("1px", s.GetStyle(editor).GetComputedValue("width"));
            foreach (Node host in new[] { outer, inner })
            {
                Assert.Equal("rgb(255, 0, 0)", s.GetStyle(host).GetComputedValue("color"));
                Assert.Equal("auto", s.GetStyle(host).GetComputedValue("width"));
                Assert.Equal("none", s.GetStyle(host).GetComputedValue("outline-style"));
            }

            Assert.Equal("rgb(0, 0, 255)", s.GetStyle(inner.ShadowRoot.QuerySelector("p")).GetComputedValue("color"));
        }
    }

    private static List<Node> Focusables(Document doc)
    {
        var list = new List<Node>();
        var stack = new Stack<Node>();
        stack.Push(doc.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            foreach (Node e in n.DescendantElements)
            {
                if (e.HasAttribute("tabindex") || e.LocalName == "button")
                {
                    list.Add(e);
                }

                if (!e.ShadowRoot.IsNull)
                {
                    stack.Push(e.ShadowRoot);
                }
            }
        }

        return list;
    }

    private static void AssertEqual(Document doc, DocumentStyles actual, DocumentStyles expected, string what)
    {
        var stack = new Stack<Node>();
        stack.Push(doc.Root);
        while (stack.Count > 0)
        {
            Node n = stack.Pop();
            foreach (Node e in n.DescendantElements)
            {
                Assert.True(actual.GetStyle(e).FirstComputedDifference(expected.GetStyle(e)) is null, what + " <" + e.LocalName + "> #" + e.Index);
                if (!e.ShadowRoot.IsNull)
                {
                    stack.Push(e.ShadowRoot);
                }
            }
        }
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
    public void Random_focus_moves_on_shadow_pages_equal_a_full_recompute(int seed)
    {
        var r = new Random(seed);
        string html = Build(r, 1 + r.Next(4), out _);
        Document doc = Document.Parse(html);
        DocumentStyles st = DocumentStyles.Create(doc);
        List<Node> targets = Focusables(doc);
        Assert.True(targets.Count > 3);
        int narrow = 0, moves = 0;
        for (int i = 0; i < 30; i++)
        {
            Node a = targets[r.Next(targets.Count)];
            Node b = targets[r.Next(targets.Count)];
            FocusSource src = r.Next(2) == 0 ? FocusSource.Keyboard : FocusSource.PointingDevice;
            StyleContext ca = i % 5 == 0 ? StyleContext.Default : StyleContext.Default.WithFocus(a, src);
            StyleContext cb = StyleContext.Default.WithFocus(b, src);
            DocumentStyles v1 = st.WithContext(ca);
            DocumentStyles v2 = v1.WithContext(cb);
            AssertEqual(doc, v1, DocumentStyles.Create(doc, ca), "seed " + seed + " first move " + i);
            AssertEqual(doc, v2, DocumentStyles.Create(doc, cb), "seed " + seed + " move " + i);
            if (!ca.Focus.Equals(cb.Focus))
            {
                moves++;
                narrow += v2.NarrowFocus ? 1 : 0;
            }
        }

        Assert.True(moves > 5, "moves " + moves);
        // What :host-context() reads can sit off every chain from the focused element to the host, so such a rule takes the full comparison.
        Assert.Equal(html.Contains(":host-context(.o:focus-within)", StringComparison.Ordinal) ? 0 : moves, narrow);
    }

    [Fact]
    public void A_page_with_sideways_focus_reach_takes_the_full_scan_and_still_equals_a_full_recompute()
    {
        Document doc = Document.Parse("<!doctype html><style>x-a:has(:focus ~ b){opacity:.5}</style><x-a><template shadowrootmode=open><span id=s tabindex=0>x</span><b id=b>b</b></template></x-a>");
        DocumentStyles st = DocumentStyles.Create(doc);
        Node s = Focusables(doc)[0];
        StyleContext c = StyleContext.Default.WithFocus(s);
        AssertEqual(doc, st.WithContext(c), DocumentStyles.Create(doc, c), "sideways");
    }

    [Fact]
    public void The_narrow_path_visits_a_fraction_of_a_large_shadow_page()
    {
        var sb = new StringBuilder("<!doctype html><style>x-a:focus-within{outline-style:solid}</style><body>");
        for (int i = 0; i < 400; i++)
        {
            sb.Append("<x-a><template shadowrootmode=open><style>:host(:focus-within) span{color:red}</style><span tabindex=0 id=s").Append(i).Append(">x</span><p>t</p><p>t</p></template></x-a>");
        }

        Document doc = Document.Parse(sb.ToString());
        DocumentStyles st = DocumentStyles.Create(doc);
        st.ComputeAll();
        Node target = default;
        foreach (Node e in doc.Root.DescendantElements)
        {
            if (!e.ShadowRoot.IsNull)
            {
                target = e.ShadowRoot.GetElementById("s0");
                break;
            }
        }

        StyleContext c = StyleContext.Default.WithFocus(target);
        DocumentStyles v = st.WithContext(c);
        Assert.True(v.NarrowFocus);
        AssertEqual(doc, v, DocumentStyles.Create(doc, c), "large");
    }
}
