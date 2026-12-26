using System;
using System.Numerics;

namespace RecursiveAI.OneHtml.Dom;

/// <summary>
/// Runs of consecutive indices. Maps between the node numberings of two versions of a document are made of long ones, so they are read and
/// written a vector at a time.
/// </summary>
internal static class IndexRuns
{
    /// <summary>How many of the entries are first, first + 1 and so on.</summary>
    public static int Length(ReadOnlySpan<int> map, int first)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated && map.Length >= Vector<int>.Count)
        {
            Vector<int> expected = new Vector<int>(first) + Vector<int>.Indices, step = new(Vector<int>.Count);
            for (; i <= map.Length - Vector<int>.Count && Vector.EqualsAll(new Vector<int>(map[i..]), expected); i += Vector<int>.Count)
            {
                expected += step;
            }
        }

        while (i < map.Length && map[i] == first + i)
        {
            i++;
        }

        return i;
    }

    /// <summary>
    /// Moves indices to the numbering after changes: each index from a cut on moves by that cut's delta, the deltas of all cuts it reaches
    /// added up. The cuts are ascending and not negative, so -1 stays. An index of what was removed comes out as any value.
    /// </summary>
    public static void Shift(Span<int> indices, ReadOnlySpan<int> cuts, ReadOnlySpan<int> deltas)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated && indices.Length >= Vector<int>.Count)
        {
            for (; i <= indices.Length - Vector<int>.Count; i += Vector<int>.Count)
            {
                var v = new Vector<int>(indices[i..]);
                Vector<int> moved = v;
                for (int k = 0; k < cuts.Length; k++)
                {
                    moved += Vector.GreaterThanOrEqual(v, new Vector<int>(cuts[k])) & new Vector<int>(deltas[k]);
                }

                moved.CopyTo(indices[i..]);
            }
        }

        for (; i < indices.Length; i++)
        {
            int v = indices[i], moved = v;
            for (int k = 0; k < cuts.Length && v >= cuts[k]; k++)
            {
                moved += deltas[k];
            }

            indices[i] = moved;
        }
    }

    /// <summary>Writes first, first + 1 and so on.</summary>
    public static void Fill(Span<int> into, int first)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated && into.Length >= Vector<int>.Count)
        {
            Vector<int> value = new Vector<int>(first) + Vector<int>.Indices, step = new(Vector<int>.Count);
            for (; i <= into.Length - Vector<int>.Count; i += Vector<int>.Count, value += step)
            {
                value.CopyTo(into[i..]);
            }
        }

        for (; i < into.Length; i++)
        {
            into[i] = first + i;
        }
    }
}
