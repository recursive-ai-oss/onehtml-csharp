using System;
using RecursiveAI.OneHtml.Selectors;
using Xunit;

namespace RecursiveAI.OneHtml.Tests.Selectors;

public class PatternTimeLimitTests
{
    // A match that needs far more time than the first limit allows, as a short one does when its thread is preempted.
    [Fact]
    public void A_match_that_overruns_the_first_time_limit_still_decides()
    {
        const string pattern = "(a|a)*b";
        Assert.False(ElementState.PatternMatches(pattern, new string('a', 16), TimeSpan.FromTicks(1)));
        Assert.True(ElementState.PatternMatches(pattern, new string('a', 16) + "b", TimeSpan.FromTicks(1)));
    }
}
