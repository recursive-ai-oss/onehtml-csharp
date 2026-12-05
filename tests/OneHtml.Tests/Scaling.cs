using System;
using System.Diagnostics;
using Xunit;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>
/// Tells linear cost from quadratic without a fixed time limit, which a loaded machine breaks. The same work runs on a small and on a
/// larger input, in alternating rounds so that a burst of load slows both sides; the best round of each is compared. Linear work grows by
/// the size factor, quadratic work by its square, and the check accepts up to two and a half times the factor, so a quadratic regression
/// fails at any size where the work is not lost in the constant allowance.
/// </summary>
internal static class Scaling
{
    /// <summary>Runs the work at <paramref name="n"/> and <c>factor * n</c> and fails if the larger takes far more than <c>factor</c> times as long.</summary>
    /// <param name="what">Names the case in the failure message.</param>
    /// <param name="n">The small input size.</param>
    /// <param name="prepare">Builds the input for a size, outside the timing, and returns the timed work. Called afresh for every round.</param>
    /// <param name="factor">How much bigger the large input is.</param>
    /// <param name="rounds">How many alternating rounds to run.</param>
    public static void AssertNearLinear(string what, int n, Func<int, Action> prepare, int factor = 4, int rounds = 7)
    {
        prepare(Math.Max(n / 8, 1))(); // warm up, so JIT time is not counted
        double small = double.MaxValue;
        double large = double.MaxValue;
        for (int i = 0; i < rounds; i++)
        {
            small = Math.Min(small, Time(prepare(n)));
            large = Math.Min(large, Time(prepare(n * factor)));
        }

        // The constant absorbs timer and scheduler noise on small inputs; the multiplier sits between linear (factor) and quadratic (factor squared).
        double allowed = 100 + 2.5 * factor * small;
        Assert.True(large < allowed, $"{what}: size {n} took {small:F1} ms, size {n * factor} took {large:F1} ms (allowed {allowed:F0} ms)");
    }

    private static double Time(Action run)
    {
        var sw = Stopwatch.StartNew();
        run();
        return sw.Elapsed.TotalMilliseconds;
    }
}
