using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Mutation;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

/// <summary>Inserting, removing and replacing one rule: the sheet is what a parse of its text gives, and only the rule is parsed.</summary>
public class StylesheetRulesTests
{
    private static readonly string[] Rules =
    [
        "a{color:red}", "b > c, d:hover { margin: 0 1px; padding: var(--x, {}) }", ".e::before{content:\"}\"}", "f{--g:{a:b};h:i!important}",
        "@media screen and (min-width: 1px){a{b:c}}", "@supports (display: grid){ .x{y:z} @media print{ q{r:s} } }", "@layer base{p{q:r}}",
        "@layer a, b;", "@container (width > 1px){i{j:k}}", "@font-face{font-family:x;unicode-range:U+0025-00FF, U+4??}",
        "@keyframes k{from{a:b}to{a:c}}", "i { j : url( foo.png ) ; k: calc((1px + 2px) * 3) }", "&.x{a:b}", "[data-a='}{']{a:b}",
        "/*c*/ x { /*d*/ y : z /*e*/ }", "--a b{c:d}", "@media screen{}", "p{a:b;& q{c:d}}",
        // At-rules with a place of their own, and texts that are refused.
        "@import url(x)", "@namespace s url(n);", "a{} b{}", "@nope{}", "d",
        // Left open: inserting them closes them.
        "o{p:q", "o{p:\"q", "o{p:url(q", "o{p:url(\"q\"", "o{p:q /* r", "o{p:q\\", "o{p:\"q\\", "@media print{ o{p:(q[", "@layer z", "o{p:url(q\\",
    ];

    // Sheet text around the rules: what a parsed sheet may hold besides them.
    private static readonly string[] Bits =
    [
        "", " ", "\n", "\t\n ", "/* c */", "<!-- ", " -->", "a{b:c}", "@charset \"utf-8\";", "@media screen{ x:y; a{b:c} zzz; }",
        "@media print { a{b:c} @foo bar }", "@media print { color: red }", "@media print { a{b:c} junk }", "@supports (a:b){}", "--x: {a}",
        "@font-face{unicode-range:U+1-2}",
    ];

    private static readonly string[] Tails =
    [
        "", " junk", "@foo bar", "@import url(x) ", "a{b:c", "a{b:\"c", "a{b:c} /* open", "a{b:c /* open", "@media print{a{b:c", "a{}\n  ", "}", "a{b:c}--y:{",
        "@media print{ @bar x", "a{b:url(x", "a{b:c\\", "@charset \"x\"", "@media print{ @charset \"x\"",
    ];

    [Fact]
    public void Random_insertions_and_removals_give_the_tree_a_parse_of_the_text_gives()
    {
        int applied = 0, refused = 0, nested = 0;
        for (int seed = 0; seed < 1500; seed++)
        {
            var random = new Random(seed);
            var text = new StringBuilder();
            for (int i = random.Next(8); i > 0; i--)
            {
                text.Append(Bits[random.Next(Bits.Length)]);
            }

            if (random.Next(2) == 0)
            {
                text.Append(Tails[random.Next(Tails.Length)]);
            }

            Stylesheet sheet = Stylesheet.Parse(text.ToString());
            var history = new List<(Stylesheet Sheet, string Dump)>();
            for (int step = 0; step < 14; step++)
            {
                var path = new List<int>();
                while (path.Count < 3 && random.Next(3) == 0)
                {
                    List<CssNode> here = RulesAt(sheet, path);
                    int[] groups = [.. Enumerable.Range(0, here.Count).Where(i => IsGroup(here[i]))];
                    if (groups.Length == 0)
                    {
                        break;
                    }

                    path.Add(groups[random.Next(groups.Length)]);
                }

                int[] at = [.. path];
                List<string> before = [.. RulesAt(sheet, path).Select(Canonical)];
                Assert.Equal(before.Count, sheet.CountRules(at));
                int index = random.Next(before.Count + 1);
                if (random.Next(3) == 0)
                {
                    index = before.Count;
                }

                string rule = Rules[random.Next(Rules.Length)];
                int kind = random.Next(4);
                if (before.Count == 0 || kind < 2)
                {
                    kind = 0;
                }
                else
                {
                    index = Math.Min(index, before.Count - 1);
                }

                Stylesheet next;
                try
                {
                    next = kind switch
                    {
                        0 => sheet.InsertRule(rule, index, at),
                        2 => sheet.DeleteRule(index, at),
                        _ => sheet.ReplaceRule(rule, index, at),
                    };
                }
                catch (DomException)
                {
                    refused++;
                    continue;
                }

                applied++;
                nested += at.Length > 0 ? 1 : 0;

                // Not every time: a chain of mutations must work without the tree having been built in between.
                if (random.Next(3) == 0 && step < 13)
                {
                    history.Add((next, null!));
                    sheet = next;
                    continue;
                }

                string context = $"seed {seed} step {step} kind {kind} rule {rule} index {index} in [{string.Join(',', at)}]\nbefore: {sheet.Text}\nafter: {next.Text}";
                AssertSameAsParse(next, context);

                List<string> expected = before;
                if (kind != 0)
                {
                    expected.RemoveAt(index);
                }

                if (kind != 2)
                {
                    expected.Insert(index, Canonical(Assert.Single(Stylesheet.Parse(rule).Rules)));
                }

                Assert.True(expected.SequenceEqual(RulesAt(next, path).Select(Canonical)), context);
                history.Add((next, Dump(next.Tree)));
                sheet = next;
            }

            foreach ((Stylesheet earlier, string dump) in history)
            {
                if (dump is not null)
                {
                    Assert.Equal(dump, Dump(earlier.Tree));
                }
                else
                {
                    AssertSameAsParse(earlier, "seed " + seed + " built late: " + earlier.Text);
                }
            }
        }

        Assert.InRange(applied, 8000, int.MaxValue);
        Assert.InRange(nested, 500, int.MaxValue);
        Assert.InRange(refused, 50, int.MaxValue);
    }

    private static bool IsGroup(CssNode n) =>
        n.HasBlock && n.AtRuleKind is AtRuleKind.Media or AtRuleKind.Supports or AtRuleKind.Layer or AtRuleKind.Container;

    private static List<CssNode> RulesAt(Stylesheet sheet, List<int> path)
    {
        List<CssNode> rules = Counted(sheet.Rules);
        foreach (int i in path)
        {
            rules = Counted(rules[i].Children);
        }

        return rules;

        static List<CssNode> Counted(CssNodeList nodes) =>
            [.. nodes.Where(n => n.Kind == CssNodeKind.QualifiedRule || (n.Kind == CssNodeKind.AtRule && n.AtRuleKind != AtRuleKind.Charset))];
    }

    // What a rule says, whatever had to be added to end it.
    private static string Canonical(CssNode node)
    {
        var sb = new StringBuilder();
        var work = new Stack<CssNode>([node]);
        while (work.TryPop(out CssNode n))
        {
            if (n.Kind == CssNodeKind.Declaration)
            {
                sb.Append(n.Name).Append(':').Append(Values(n.Value)).Append(n.IsImportant ? "!" : "").Append(';');
                continue;
            }

            if (n.Kind == CssNodeKind.Invalid)
            {
                continue;
            }

            sb.Append(n.Kind).Append(' ').Append(n.Name).Append(' ').Append(Values(n.Prelude.Trimmed())).Append(n.HasBlock ? "{" : ";");
            foreach (CssNode child in n.Children.Reverse())
            {
                work.Push(child);
            }
        }

        return sb.ToString();

        static string Values(ComponentValueList values)
        {
            var sb = new StringBuilder();
            var work = new Stack<ComponentValueList>([values]);
            while (work.TryPop(out ComponentValueList list))
            {
                foreach (ComponentValue v in list)
                {
                    if (v.Kind == ComponentValueKind.Token)
                    {
                        sb.Append(v.Token.Kind).Append(v.Token.Value).Append('|');
                    }
                    else
                    {
                        sb.Append(v.Kind).Append('(');
                        work.Push(v.Children);
                    }
                }
            }

            return sb.ToString();
        }
    }

    private static void AssertSameAsParse(Stylesheet sheet, string context)
    {
        CssTree parsed = CssTree.ParseStylesheet(sheet.Text);
        Assert.True(Dump(parsed) == Dump(sheet.Tree), context + "\n--- parse\n" + Dump(parsed) + "--- built\n" + Dump(sheet.Tree));
        Assert.Equal(sheet.Text, sheet.ToSourceText());
    }

    private static string Dump(CssTree tree)
    {
        var sb = new StringBuilder(tree.Text).Append('\n');
        sb.Append(tree.MainCount).Append(' ').Append(tree.TokenTotal).Append(' ').Append(tree.CommentInts).Append(' ').Append(tree.ItemCount).Append('\n');
        for (int i = 0; i < tree.TokenTotal; i++)
        {
            Token t = tree.Tokens[i];
            sb.Append(t.Kind).Append(' ').Append(t.Start).Append(' ').Append(t.End).Append(' ').Append(t.Aux).Append(' ').Append(t.Flags).Append(' ').Append(tree.Match[i]).Append('\n');
        }

        sb.AppendJoin(',', tree.CommentOffsets.Take(tree.CommentInts)).Append('\n');
        for (int i = 0; i < tree.ItemCount; i++)
        {
            Item r = tree.Items[i];
            sb.Append(r.Kind).Append(' ').Append(r.Flags).Append(' ').Append(r.Parent).Append(' ').Append(r.FirstChild).Append(' ').Append(r.NextSibling).Append(' ')
                .Append(r.Start).Append(' ').Append(r.End).Append(' ').Append(r.Name).Append(' ').Append(r.Colon).Append(' ').Append(r.V0).Append(' ').Append(r.V1).Append(' ')
                .Append(r.Open).Append(' ').Append(r.Close).Append(' ').Append(r.Semi).Append('\n');
        }

        return sb.ToString();
    }

    [Theory]
    [InlineData("a{}", "a{}", 2, "IndexSizeError")]
    [InlineData("a{}", "a{}", -1, "IndexSizeError")]
    [InlineData("", "", 0, "SyntaxError")]
    [InlineData("", "a{} b{}", 0, "SyntaxError")]
    [InlineData("", "a{};", 0, "SyntaxError")]
    [InlineData("", "a", 0, "SyntaxError")]
    [InlineData("", "a:nope{}", 0, "SyntaxError")]
    [InlineData("", "> a{}", 0, "SyntaxError")]
    [InlineData("", "x|a{}", 0, "SyntaxError")]
    [InlineData("", "<!-- a{}", 0, "SyntaxError")]
    [InlineData("", "@charset \"utf-8\";", 0, "SyntaxError")]
    [InlineData("", "@nope{}", 0, "SyntaxError")]
    [InlineData("", "@media screen;", 0, "SyntaxError")]
    [InlineData("", "@import;", 0, "SyntaxError")]
    [InlineData("", "@namespace;", 0, "SyntaxError")]
    [InlineData("a{}", "@import url(x);", 1, "HierarchyRequestError")]
    [InlineData("@namespace url(n);", "@import url(x);", 1, "HierarchyRequestError")]
    [InlineData("@import url(x);", "a{}", 0, "HierarchyRequestError")]
    [InlineData("@import url(x);", "@media print{}", 0, "HierarchyRequestError")]
    [InlineData("@namespace url(n);", "a{}", 0, "HierarchyRequestError")]
    [InlineData("@layer a; @import url(x);", "a{}", 1, "HierarchyRequestError")]
    [InlineData("@import url(x);", "@namespace url(n);", 0, "HierarchyRequestError")]
    [InlineData("a{}", "@namespace url(n);", 1, "HierarchyRequestError")]
    [InlineData("a{}", "@namespace url(n);", 0, "InvalidStateError")]
    [InlineData("@layer a;", "@namespace url(n);", 1, "InvalidStateError")]
    public void A_rule_is_refused_as_CSSOM_says(string sheet, string rule, int index, string error)
        => Assert.Equal(error, Assert.Throws<DomException>(() => Stylesheet.Parse(sheet).InsertRule(rule, index)).Name);

    [Theory]
    [InlineData("", "@import url(x)", 0)]
    [InlineData("@layer a;", "@import url(x);", 1)]
    [InlineData("@import url(y);", "@layer a;", 0)]
    [InlineData("@import url(x);", "@namespace s url(n);", 1)]
    [InlineData("@namespace s url(n);", "s|a{}", 1)]
    [InlineData("", "& a{}", 0)]
    [InlineData("a{}", "  b{c:d}  /* e */ ", 1)]
    public void A_rule_CSSOM_allows_is_taken(string sheet, string rule, int index)
        => AssertSameAsParse(Stylesheet.Parse(sheet).InsertRule(rule, index), sheet + " + " + rule);

    [Fact]
    public void Other_refusals()
    {
        Assert.Equal("InvalidStateError", Assert.Throws<DomException>(() => Stylesheet.Parse("@namespace url(n); a{}").DeleteRule(0)).Name);
        Assert.Equal("IndexSizeError", Assert.Throws<DomException>(() => Stylesheet.Parse("a{}").DeleteRule(1)).Name);
        Assert.Equal("HierarchyRequestError", Assert.Throws<DomException>(() => Stylesheet.Parse("@media print{}").InsertRule("@import url(x);", 0, [0])).Name);
        Assert.Equal("SyntaxError", Assert.Throws<DomException>(() => Stylesheet.Parse("@media print{}").InsertRule("a{} }", 0, [0])).Name);
        Assert.Throws<ArgumentException>(() => Stylesheet.Parse("a{}").InsertRule("a{}", 0, [0]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Stylesheet.Parse("a{}").InsertRule("a{}", 0, [1]));
        Assert.Equal("SyntaxError", Assert.Throws<DomException>(() => ConstructedStyleSheet.Create("a{}").InsertRule("@import url(x);", 0)).Name);

        var shallow = new CssParseOptions { MaxNestingDepth = 3 };
        Assert.Throws<CssLimitExceededException>(() => Stylesheet.Parse("@media print{@media screen{}}").InsertRule("a{b:(c)}", 0, [0, 0], shallow));
        Assert.Throws<CssLimitExceededException>(() => Stylesheet.Parse("a{" + new string('(', 300)).InsertRule("b{}", 1));
        Assert.Throws<CssLimitExceededException>(() => Stylesheet.Parse("a{}").InsertRule("bbbbbbbbbb{}", 1, options: new CssParseOptions { MaxInputLength = 10 }));
        Assert.Throws<CssLimitExceededException>(() => Stylesheet.Parse("a{}").InsertRule("b{}", 1, options: new CssParseOptions { MaxTokens = 5 }));
    }

    [Fact]
    public void A_constructed_sheet_keeps_its_media_and_takes_rules()
    {
        ConstructedStyleSheet sheet = ConstructedStyleSheet.Create("a{}", "print").InsertRule("b{}", 1).ReplaceRule("c{}", 0).WithDisabled(true);
        Assert.Equal("c{}b{}\n", sheet.Text);
        Assert.Equal("print", sheet.Media);
        Assert.Equal("b{}\n", sheet.DeleteRule(0).Text);
    }

    // Allocation stands for the work: a parse of the sheet, or a copy of it, would be hundreds of times the bound.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void One_rule_costs_what_the_rule_costs_not_what_the_sheet_costs(bool inGroup)
    {
        string rules = string.Concat(Enumerable.Range(0, 8000).Select(i => $".c{i} > a:hover{{margin:{i}px;color:red}}\n"));
        Stylesheet sheet = Stylesheet.Parse(inGroup ? "@layer all{\n" + rules + "}" : rules);
        int[] at = inGroup ? [0] : [];

        // The first mutation of a parsed sheet lists its rules once.
        sheet = sheet.InsertRule("x{}", 0, at);
        foreach (int index in new[] { 0, 4000, 8001 })
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            Stylesheet next = sheet.InsertRule(".added{color:blue}", index, at);
            next = next.ReplaceRule(".other{color:green}", index, at);
            next = next.DeleteRule(index, at);
            Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, 60_000);
            Assert.Equal(8001, next.CountRules(at));
        }
    }

    [Fact]
    public void A_cascade_takes_the_parsed_sheet_and_restyles_for_the_one_rule()
    {
        var html = new StringBuilder("<!doctype html><style id=s></style><body><p id=a class=r1>x</p>");
        for (int i = 0; i < 200; i++)
        {
            html.Append("<div class=r2><span>t</span></div>");
        }

        MutableDocument document = MutableDocument.Parse(html.ToString());
        MutableNode style = document.GetElementById("s");
        Stylesheet sheet = Stylesheet.Parse(string.Concat(Enumerable.Range(0, 300).Select(i => $".r{i} > em{{margin-left:{i % 7}px}}\n")));
        style.OwnSheet = ElementSheet.FromSheet(sheet);
        DocumentCommit commit = document.Commit();
        DocumentStyles styles = DocumentStyles.Create(commit.Snapshot.Document, null, document.CreateStyleSourceOptions(commit.Snapshot));
        styles.ComputeAll();

        // The first change after the styles are made builds what later ones take over.
        foreach (int step in new[] { 0, 1, 2 })
        {
            sheet = step == 2 ? sheet.InsertRule("p.r1{color:rgb(0, 128, 0)}", 150) : sheet.InsertRule($".warm{step}{{}}", 0);
            style.OwnSheet = ElementSheet.FromSheet(sheet);
            commit = document.Commit();
            RestyleResult result = styles.Restyle(commit);
            styles = result.Styles;
            if (step == 2)
            {
                Assert.False(result.FullRecompute);
                Assert.Equal(1, styles.Database.RulesParsed);
                Assert.Equal(1, styles.Database.RulesIndexed);
            }
        }

        Assert.Same(sheet, styles.Database.Sheets.Single(s => s.Origin == StyleOrigin.Author).Sheet);
        Document snapshot = commit.Snapshot.Document;
        Assert.Equal("rgb(0, 128, 0)", styles.GetStyle(snapshot.GetElementById("a")).GetComputedValue("color"));
    }
}
