using System;
using System.Linq;
using System.Runtime.ExceptionServices;
using System.Text;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Css;

// Text nested thousands deep costs what it is long. The bounds are on allocated bytes and on tokens read, so that a slow
// machine cannot fail them; a walk that recurses on the depth ends the test process on the small stack.
public sealed class NestingCostTests
{
    private static readonly CssParseOptions AnyDepth = new() { MaxNestingDepth = int.MaxValue };

    private static string Nest(string open, string middle, string close, int depth)
    {
        var text = new StringBuilder((open.Length + close.Length) * depth + middle.Length);
        for (int i = 0; i < depth; i++)
        {
            text.Append(open);
        }

        text.Append(middle);
        for (int i = 0; i < depth; i++)
        {
            text.Append(close);
        }

        return text.ToString();
    }

    private static string Condition(string shape, int depth) => shape switch
    {
        "parentheses" => Nest("(", "color:red", ")", depth),
        "not" => Nest("not (not (", "(color:red)", "))", depth / 2),
        "functions" => Nest("(selector(", "a", "))", depth),
        "mixed" => Nest("((color:red) and ((x:y) or ", "(color:red)", "))", depth / 2),
        "unknown" => Nest("(", "x y", ")", depth),
        "unclosed" => Nest("(", "color:red", "", depth),
        _ => throw new ArgumentOutOfRangeException(nameof(shape)),
    };

    private static void OnSmallStack(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(action), 256 * 1024);
        thread.Start();
        thread.Join();
        if (failure is not null)
        {
            ExceptionDispatchInfo.Throw(failure);
        }
    }

    private static long Allocated(Action action)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        action();
        return GC.GetAllocatedBytesForCurrentThread() - before;
    }

    [Theory]
    [InlineData("parentheses", true)]
    [InlineData("not", true)]
    [InlineData("functions", true)]
    [InlineData("mixed", true)]
    [InlineData("unknown", false)]
    [InlineData("unclosed", true)]
    public void A_deep_supports_condition_costs_what_it_is_long(string shape, bool supported)
    {
        foreach (int depth in new[] { 8_000, 32_000, 100_000 })
        {
            string text = Condition(shape, depth);
            OnSmallStack(() =>
            {
                bool result = !supported;
                long bytes = Allocated(() => result = SupportsCondition.Parse(text).Evaluate());
                Assert.Equal(supported, result);
                Assert.InRange(bytes, 0, 400L * text.Length + 1_000_000);
            });
        }
    }

    [Theory]
    [InlineData("parentheses")]
    [InlineData("not")]
    [InlineData("mixed")]
    [InlineData("unknown")]
    public void A_deep_supports_rule_costs_what_it_is_long(string shape)
    {
        string condition = Condition(shape, 100_000);
        if (!condition.StartsWith('(') && !condition.StartsWith("not", StringComparison.Ordinal))
        {
            condition = "(" + condition + ")";
        }

        string rule = "<!doctype html><style>@supports " + condition + "{p{color:rgb(1, 2, 3)}}</style><p>x</p>";
        string import = "<!doctype html><style>@import url(a.css) supports(" + condition + ");</style><p>x</p>";
        foreach (string html in new[] { rule, import })
        {
            foreach (CssParseOptions? options in new[] { null, AnyDepth })
            {
                Document document = Document.Parse(Encoding.UTF8.GetBytes(html));
                var sources = new StyleSourceOptions { ParseOptions = options, BaseUrl = "https://example.test/", Resolver = _ => new StylesheetResource("p{color:rgb(1, 2, 3)}") };
                OnSmallStack(() =>
                {
                    string color = string.Empty;
                    long bytes = Allocated(() => color = DocumentStyles.Create(document, options: sources).GetStyle(document.DocumentElement.QuerySelector("p")).GetPropertyValue("color"));

                    // Past the parse options' nesting limit the blocks are never closed, so the rule has no body.
                    bool applies = options is not null && shape != "unknown";
                    Assert.Equal(applies, color == "rgb(1, 2, 3)");
                    Assert.InRange(bytes, 0, 1_000L * html.Length + 20_000_000);
                });
            }
        }
    }

    [Theory]
    [InlineData("var(--a,", ")")]
    [InlineData("env(a,", ")")]
    [InlineData("attr(a,", ")")]
    [InlineData("attr(", " var(--z))")]
    [InlineData("attr(var(--z) ", ")")]
    [InlineData("var({", "})")]
    [InlineData("calc(", ")")]
    public void Checking_nested_functions_reads_each_token_a_few_times(string open, string close)
    {
        foreach (int depth in new[] { 8_000, 32_000, 100_000 })
        {
            CssTree tree = CssTree.ParseComponentValueList(Nest(open, "1px", close, depth), AnyDepth);
            foreach (string property in new[] { "--x", "width", "margin", "content" })
            {
                OnSmallStack(() =>
                {
                    long before = VarSubstitution.SyntaxSteps;
                    long bytes = Allocated(() => DeclarationSupport.IsSupported(property, tree.Values));
                    Assert.InRange(VarSubstitution.SyntaxSteps - before, 0, 4L * tree.TokenCount);
                    Assert.InRange(bytes, 0, 200L * tree.TokenCount + 1_000_000);
                });
            }
        }
    }

    [Theory]
    [InlineData("var(--a,", ")")]
    [InlineData("env(a,", ")")]
    [InlineData("attr(a,", ")")]
    [InlineData("attr(", " var(--z))")]
    [InlineData("attr(var(--z) ", ")")]
    public void Computing_nested_functions_reads_each_token_a_few_times(string open, string close)
    {
        string value = Nest(open, "1px", close, 32_000);
        foreach (string property in new[] { "--x", "width", "margin" })
        {
            Document document = Document.Parse(Encoding.UTF8.GetBytes($"<!doctype html><p style=\"{property}: {value}\">x</p>"));
            OnSmallStack(() =>
            {
                long before = VarSubstitution.SyntaxSteps;
                DocumentStyles.Create(document, options: new StyleSourceOptions { ParseOptions = AnyDepth })
                    .GetStyle(document.DocumentElement.QuerySelector("p")).GetPropertyValue(property);

                // The value has six tokens a level at most, and is checked a few times over on its way to the computed value.
                Assert.InRange(VarSubstitution.SyntaxSteps - before, 0, 1_000_000);
            });
        }
    }

    [Theory]
    [InlineData("calc(1px * ", ")")]
    [InlineData("calc(1px * (", "))")]
    [InlineData("calc(min(1px, 1em) + ", ")")]
    [InlineData("calc(min(1px, 1em) - (", "))")]
    public void A_chain_of_nested_math_functions_is_too_complex_before_it_costs_the_square_of_its_length(string open, string close)
    {
        foreach (int depth in new[] { 4_000, 32_000 })
        {
            CssTree tree = CssTree.ParseComponentValueList(Nest(open, "1px", close, depth), AnyDepth);
            OnSmallStack(() => Assert.InRange(Allocated(() => DeclarationSupport.IsSupported("width", tree.Values)), 0, 1_000L * tree.TokenCount + 20_000_000));
        }
    }

    [Fact]
    public void A_var_fallback_inside_an_attr_fallback_is_still_read_only_when_taken()
    {
        Document document = Document.Parse(Encoding.UTF8.GetBytes(
            "<!doctype html><p data-a=\"1\" style=\"--x: attr(data-a, attr(data-b, var(--x))) var(--z, 2); --y: var(--x)\">x</p>"));
        ComputedStyle style = DocumentStyles.Create(document).GetStyle(document.DocumentElement.QuerySelector("p"));
        Assert.Equal("\"1\" 2", style.GetPropertyValue("--x"));
        Assert.Equal("\"1\" 2", style.GetPropertyValue("--y"));
    }

    [Fact]
    public void A_bad_string_is_found_at_any_depth_after_the_name_of_a_var()
    {
        foreach ((string value, bool supported) in new[]
        {
            ("var(--a, var(--b, calc(\"x\n)))", false),
            ("var(--a, (var(--b)) \"x\n)", false),
            ("var({var(--a, \"x\n)})", false),
            ("var(--a, var(--b)) \"x\"", true),
            ("attr(a, var(--b, \"x\n))", false),
        })
        {
            Assert.Equal(supported, DeclarationSupport.IsSupported("--x", CssTree.ParseComponentValueList(value).Values));
        }
    }
}
