using System;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>
/// Measures allocation of code that must allocate nothing once warm. A pass on a loaded or cold host can pick up a one-off allocation made by
/// the runtime itself on this thread (tiering, on-stack replacement, a diagnostic callback, a reflection invoker) that no library code made.
/// Such a pass is never below the library's own cost, so a real per-call allocation shows in every pass and still fails the zero check.
/// </summary>
internal static class AllocationProbe
{
    /// <summary>Runs <paramref name="pass"/> once to warm up, then up to <paramref name="passes"/> measured times, and returns the smallest result; stops at the first 0.</summary>
    internal static long Smallest(Func<long> pass, int passes = 8)
    {
        pass();
        long best = long.MaxValue;
        for (int i = 0; i < passes && best != 0; i++)
        {
            best = Math.Min(best, pass());
        }

        return best;
    }
}
