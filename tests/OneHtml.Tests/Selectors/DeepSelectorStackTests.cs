using System;
using System.Linq;
using System.Threading;
using RecursiveAI.OneHtml.Css;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

// An overflowing stack ends the test process, so a failure here is a crashed run rather than a failed assertion.
public sealed class DeepSelectorStackTests
{
    private static void OnStack(int kilobytes, Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() => failure = Record.Exception(action), kilobytes * 1024);
        thread.Start();
        thread.Join();
        Assert.Null(failure);
    }

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    [Theory]
    [InlineData(":is(")]
    [InlineData(":not(")]
    [InlineData(":nth-child(1 of ")]
    [InlineData(":host(:is(")]
    public void Parsing_nesting_the_stack_cannot_hold_is_a_limit(string open)
    {
        var options = new SelectorParseOptions { Limits = new SelectorLimits { MaxNesting = int.MaxValue } };
        int parentheses = open.Count(c => c == '(');
        string text = Repeat(open, 250 / parentheses) + "a" + new string(')', 250 / parentheses * parentheses);
        OnStack(128, () =>
        {
            Exception? e = Record.Exception(() => SelectorList.Parse(text, options).ToString());
            Assert.True(e is null or SelectorLimitExceededException or InsufficientExecutionStackException, e?.ToString());
        });
    }

    [Theory]
    [InlineData(" ")]
    [InlineData(" > ")]
    [InlineData(" + ")]
    [InlineData(" ~ ")]
    public void Matching_nested_rules_on_a_small_stack_answers_or_throws(string combinator)
    {
        // Seventeen rules of 127 compounds each, all within the default limits: over two thousand compounds in one match.
        const int Rules = 17, Compounds = 127;
        string chain = string.Join(combinator, Enumerable.Repeat("i", Compounds));
        string css = chain + "{" + Repeat("&" + combinator + chain + "{", Rules - 1) + "color:red" + new string('}', Rules);
        bool siblings = combinator is " + " or " ~ ";
        string body = Repeat(siblings ? "<i></i>" : "<i>", (Rules * Compounds) + 1) + "<i id=t></i>";
        Document document = Document.Parse("<!doctype html><style>" + css + "</style><body>" + body);
        Node target = document.DocumentElement.QuerySelector("#t");

        OnStack(192, () =>
        {
            Exception? e = Record.Exception(() => DocumentStyles.Create(document).GetStyle(target).GetComputedValue("color"));
            Assert.True(e is null or InsufficientExecutionStackException, e?.ToString());
        });
        OnStack(1024, () => Assert.Equal("rgb(255, 0, 0)", DocumentStyles.Create(document).GetStyle(target).GetComputedValue("color")));
    }

    [Fact]
    public void Matching_past_a_raised_compound_limit_throws()
    {
        var options = new SelectorParseOptions { Limits = new SelectorLimits { MaxCompounds = int.MaxValue, MaxLength = int.MaxValue, MaxSimpleSelectors = int.MaxValue } };
        SelectorList list = SelectorList.Parse(Repeat("i > ", 20_000) + "b", options);
        var parse = new ParseOptions { Limits = new ParseLimits { MaxOpenElements = 30_000 } };
        Document document = Document.Parse("<body>" + Repeat("<i>", 20_001) + "<b></b>", parse);
        Node target = document.DocumentElement.QuerySelector("b");

        OnStack(256, () => Assert.Throws<InsufficientExecutionStackException>(() => target.Matches(list)));
    }
}
