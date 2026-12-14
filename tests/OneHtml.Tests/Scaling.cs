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
    /// <summary>Runs the work at <paramref name="n"/> and <c>factor * n</c> and fails if the larger (typically) takes far more than <c>factor</c> times as long.</summary>
    /// <param name="what">Names the case in the failure message.</param>
    /// <param name="n">The small input size.</param>
    /// <param name="prepare">Builds the input for a size, outside the timing, and returns the timed work. Called afresh for every round.</param>
    /// <param name="factor">How much bigger the large input is.</param>
    /// <param name="rounds">How many alternating rounds to run.</param>
    public static void AssertNearLinear(string what, int n, Func<int, Action> prepare, int factor = 4, int rounds = 7)
    {
        prepare(Math.Max(n / 8, 1))(); // warm up, so JIT time is not counted
        var small = new double[rounds];
        var large = new double[rounds];
        for (int i = 0; i < rounds; i++)
        {
            small[i] = Time(prepare(n));
            large[i] = Time(prepare(n * factor));
        }

        // The median of each size, not the fastest: on a busy host a run is sometimes several times faster than the usual one (a quiet heap, a
        // warm cache), and the fastest small run set against the usual large run reads as super-linear growth that is not there. A real
        // quadratic cost is 16x for 4x the input in the typical run as well, so the median still fails it.
        double smallTime = Median(small);
        double largeTime = Median(large);

        // The constant absorbs timer and scheduler noise on small inputs; the multiplier sits between linear (factor) and quadratic (factor squared).
        double allowed = 100 + 2.5 * factor * smallTime;
        Assert.True(largeTime < allowed, $"{what}: size {n} took {smallTime:F1} ms, size {n * factor} took {largeTime:F1} ms (allowed {allowed:F0} ms)");
    }

    private static double Median(double[] values)
    {
        Array.Sort(values);
        return values[values.Length / 2];
    }

    private static double Time(Action run)
    {
        var sw = Stopwatch.StartNew();
        run();
        return sw.Elapsed.TotalMilliseconds;
    }
}
