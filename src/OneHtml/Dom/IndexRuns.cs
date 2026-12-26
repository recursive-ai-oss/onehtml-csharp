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
    /// Moves indices to the numbering after a change at <paramref name="from"/>: those of what was removed, from there up to
    /// <paramref name="to"/>, become -1, and those from <paramref name="to"/> on move by <paramref name="shift"/>.
    /// </summary>
    public static void Move(Span<int> indices, int from, int to, int shift)
    {
        int i = 0;
        if (Vector.IsHardwareAccelerated && indices.Length >= Vector<int>.Count)
        {
            Vector<int> low = new(from), high = new(to), by = new(shift), none = new(-1);
            for (; i <= indices.Length - Vector<int>.Count; i += Vector<int>.Count)
            {
                var v = new Vector<int>(indices[i..]);
                Vector<int> after = Vector.GreaterThanOrEqual(v, high);
                Vector<int> removed = Vector.AndNot(Vector.GreaterThanOrEqual(v, low), after);
                Vector.ConditionalSelect(removed, none, v + (after & by)).CopyTo(indices[i..]);
            }
        }

        for (; i < indices.Length; i++)
        {
            int v = indices[i];
            indices[i] = v >= to ? v + shift : v >= from ? -1 : v;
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
