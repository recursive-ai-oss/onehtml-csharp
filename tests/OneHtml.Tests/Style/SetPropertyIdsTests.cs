using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Style;

/// <summary><see cref="ComputedStyle.CopySetPropertyIds"/> against <see cref="ComputedStyle.GetValue(int)"/> over every id.</summary>
public class SetPropertyIdsTests
{
    private const string Inheritance = """
        <!doctype html><style>
        html{color:red;font-size:20px;border-spacing:2px 3px}
        div{margin-top:0;color:initial;--x:4px}
        div p{color:inherit;line-height:unset;margin:var(--x);padding:var(--gone)}
        span{all:initial}
        b{all:unset}
        i{color:revert;display:revert}
        @layer a{em{width:10px;text-indent:1em}}
        @layer b{em{width:revert-layer;cursor:revert-layer}}
        table{border-spacing:initial}
        td{-webkit-border-horizontal-spacing:5px}
        p::before{content:'x';color:blue}
        p::after{content:'y'}
        li::marker{color:green}
        p::first-line{letter-spacing:1px}
        p::first-letter{float:left}
        ::selection{background:yellow}
        input::placeholder{opacity:.5}
        dialog::backdrop{background:black}
        </style><div><p>one <span>two <u>under</u></span> <b>three</b> <i>four</i> <em>five</em></p></div>
        <table><tr><td><table></table></td></tr></table><ul><li>item</ul><input placeholder=a><dialog open>d</dialog>
        """;

    private const string Logical = """
        <!doctype html><style>
        div{margin-inline-start:1px;padding-block:2px;inset-inline-end:3px;border-start-start-radius:4px;inline-size:50px;
            corner-start-end-shape:bevel;border-inline:1px solid;overflow-block:hidden}
        .v{writing-mode:vertical-rl;direction:rtl}
        .l{writing-mode:sideways-lr}
        </style><div>a<div class=v>b<div>c</div></div><div class=l>d</div><div dir=rtl>e</div></div>
        """;

    private const string UserAgent = """
        <!doctype html><h1>h</h1><h6>h</h6><a href=#>a</a><ol><li>x<ul><li>y</ul></ol><form><fieldset><legend>l</legend><input><input type=checkbox>
        <input type=range><input type=file><input type=color><textarea></textarea><select multiple><option>o</select><button disabled>b</button>
        <progress></progress><meter></meter></fieldset></form><details open><summary>s</summary>d</details><pre>p</pre><hr><iframe></iframe>
        <table border=1 cellspacing=4 bgcolor=red><caption>c</caption><tr align=right><th>t<td nowrap>d</table><img width=10 hspace=2 alt=i>
        <svg width=8 height=8><path d="M0 0h8" fill=red /></svg><math><mi>x</mi></math><ruby>a<rt>b</ruby><video controls></video><div popover>p</div>
        <font size=5 face=serif color=green>f</font><center>c</center><marquee>m</marquee>
        """;

    private const string Shadow = """
        <!doctype html><style>body{color:red;font-family:serif}#h{letter-spacing:2px}#h::part(p){width:3px}</style>
        <div id=h><template shadowrootmode=open><style>:host{display:block;cursor:pointer}p{margin:0}::slotted(b){text-indent:2px}
        slot{font-style:italic}</style><p part=p>inside <slot></slot><slot name=none><i>fallback</i></slot></p></template><b>slotted</b> text</div>
        """;

    [Theory]
    [InlineData(Inheritance)]
    [InlineData(Logical)]
    [InlineData(UserAgent)]
    [InlineData(Shadow)]
    public void Lists_what_is_not_initial(string html)
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(html));
        Assert.True(CheckAll(styles.Document, styles.GetStyle, styles.GetPseudoStyle) > 8);
    }

    [Theory]
    [InlineData("", "margin-inline-start", "margin-left")]
    [InlineData("direction:rtl", "margin-inline-start", "margin-right")]
    [InlineData("writing-mode:vertical-rl", "margin-inline-start", "margin-top")]
    [InlineData("writing-mode:sideways-lr", "margin-block-start", "margin-left")]
    public void A_logical_property_is_listed_with_its_physical_partner(string mode, string logical, string physical)
    {
        // Declared under either name, both read it, so both are listed.
        foreach (string declared in new[] { logical, physical })
        {
            DocumentStyles styles = DocumentStyles.Create(Document.Parse($"<div style='{mode};{declared}:7px'></div>"));
            var ids = new int[PropertyTable.Count];
            int count = styles.GetStyle(styles.Document.DocumentElement.QuerySelector("div")).CopySetPropertyIds(ids);
            Assert.Contains(PropertyTable.IdOf(logical), ids[..count]);
            Assert.Contains(PropertyTable.IdOf(physical), ids[..count]);
        }
    }

    [Theory]
    [InlineData("color:initial", "color")]
    [InlineData("all:initial", "letter-spacing")]
    [InlineData("all:initial", "border-spacing")]
    [InlineData("border-spacing:initial", "border-spacing")]
    public void A_declared_inherited_property_is_listed_although_initial(string declaration, string property)
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse($"<div style='color:red;letter-spacing:1px;border-spacing:2px'><p style='{declaration}'></p></div>"));
        ComputedStyle style = styles.GetStyle(styles.Document.DocumentElement.QuerySelector("p"));
        var ids = new int[PropertyTable.Count];
        int count = style.CopySetPropertyIds(ids);
        int id = PropertyTable.IdOf(property);
        Assert.True(style.GetValue(id)!.IsInitial);
        Assert.Contains(id, ids[..count]);
    }

    [Fact]
    public void Follows_restyles_and_live_documents()
    {
        var doc = MutableDocument.Parse(Inheritance);
        WorkingSnapshot first = doc.Commit().Snapshot;
        DocumentStyles styles = DocumentStyles.Create(first.Document, null, doc.CreateStyleSourceOptions(first, new StyleSourceOptions()));
        styles.ComputeAll();

        doc.DocumentElement.SetAttribute("style", "color:green;letter-spacing:3px;width:4px");
        DocumentCommit commit = doc.Commit();
        WorkingSnapshot before = commit.Snapshot;
        styles = styles.Restyle(commit).Styles;
        CheckAll(styles.Document, styles.GetStyle, styles.GetPseudoStyle);

        LiveDocumentStyles live = LiveDocumentStyles.Create(styles);
        CheckAll(styles.Document, live.GetStyle, live.GetPseudoStyle);

        doc.DocumentElement.SetAttribute("style", "color:initial");
        commit = doc.Commit();
        live = LiveDocumentStyles.Rebase(live, styles.Restyle(commit), before, commit.Snapshot).Styles;
        CheckAll(commit.Snapshot.Document, live.GetStyle, live.GetPseudoStyle);
    }

    [Fact]
    public void A_short_destination_gets_the_first_ids_and_the_count()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(Inheritance));
        foreach (Node element in Elements(styles.Document))
        {
            ComputedStyle style = styles.GetStyle(element);
            var all = new int[PropertyTable.Count];
            int count = style.CopySetPropertyIds(all);
            for (int length = 0; length <= count; length++)
            {
                var part = new int[length + 2];
                Array.Fill(part, -1);
                Assert.Equal(count, style.CopySetPropertyIds(part.AsSpan(0, length)));
                Assert.Equal(all[..length], part[..length]);
                Assert.Equal([-1, -1], part[length..]);
            }
        }
    }

    [Fact]
    public void Allocates_nothing()
    {
        DocumentStyles styles = DocumentStyles.Create(Document.Parse(Inheritance));
        ComputedStyle style = styles.GetStyle(styles.Document.DocumentElement.QuerySelector("u"));
        ComputedStyle declared = styles.GetStyle(styles.Document.DocumentElement.QuerySelector("em"));
        var ids = new int[PropertyTable.Count];
        Assert.Equal(0, AllocationProbe.Smallest(() =>
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++)
            {
                style.CopySetPropertyIds(ids);
                declared.CopySetPropertyIds(ids);
                declared.CopySetPropertyIds([]);
            }

            return GC.GetAllocatedBytesForCurrentThread() - before;
        }));
    }

    // Every element, those in shadow trees included.
    private static IEnumerable<Node> Elements(Document document)
    {
        var stack = new Stack<Node>();
        stack.Push(document.DocumentElement);
        while (stack.TryPop(out Node node))
        {
            if (!node.IsElement)
            {
                continue;
            }

            yield return node;
            if (node.ShadowRoot is { } root)
            {
                foreach (Node child in root.ChildNodes)
                {
                    stack.Push(child);
                }
            }

            foreach (Node child in node.ChildNodes)
            {
                stack.Push(child);
            }
        }
    }

    private static int CheckAll(Document document, Func<Node, ComputedStyle> style, Func<Node, PseudoElementKind, ComputedStyle?> pseudo)
    {
        int checkedStyles = 0;
        foreach (Node element in Elements(document))
        {
            Check(style(element), element.LocalName);
            checkedStyles++;
            foreach (PseudoElementKind kind in Enum.GetValues<PseudoElementKind>())
            {
                if (pseudo(element, kind) is { } s)
                {
                    Check(s, element.LocalName + " " + kind);
                    checkedStyles++;
                }
            }
        }

        return checkedStyles;
    }

    private static void Check(ComputedStyle style, string what)
    {
        var buffer = new int[PropertyTable.Count];
        int count = style.CopySetPropertyIds(buffer);
        var listed = new HashSet<int>();
        for (int i = 0; i < count; i++)
        {
            Assert.True(i == 0 || buffer[i - 1] < buffer[i], what + ": not ascending");
            listed.Add(buffer[i]);
        }

        // Over every id of the table: what is not listed is initial with no source, and an inherited property is also listed when declared.
        for (int id = 0; id < PropertyTable.Count; id++)
        {
            StyleValue value = style.GetValue(id)!;
            bool set = !value.IsInitial || value.Source is not null;
            set |= PropertyTable.All[id].Inherited == PropertyInheritance.Yes && style.IsDeclared(id);
            Assert.True(set == listed.Contains(id), $"{what}: {PropertyTable.All[id].Name} set {set}, listed {listed.Contains(id)}");
        }
    }
}
