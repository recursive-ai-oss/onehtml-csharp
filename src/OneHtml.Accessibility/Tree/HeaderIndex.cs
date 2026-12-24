using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// The header cells of one direction of a table, found by the stretch of columns (for column headers) or rows (for row headers)
/// a data cell covers. A segment tree over the places where headers begin and end: one header may span a thousand columns or
/// every row, so a list for every column or row of the headers over it grows far faster than the table.
/// </summary>
internal sealed class HeaderIndex
{
    /// <summary>
    /// A header cell over the places from <c>Start</c> to before <c>End</c>. It applies to a cell only when its <c>Before</c>, its
    /// row (column headers) or column (row headers), is lower than the cell's.
    /// </summary>
    internal readonly record struct Header(int Start, int End, int Before);

    private readonly List<Header> _headers;
    private readonly int _most;
    private readonly bool _stopAtFirst;
    private readonly int[] _bounds = [];
    private readonly int _leaves;

    // For each node of the tree, the headers that span all of its places, in grid order; whether a node below it has any.
    private readonly List<int>?[] _held = [];
    private readonly bool[] _below = [];

    // For each node, the lowest Before values among its headers, at most _most of them, ascending; when the index stops at the
    // first header that does not apply, the headers that have a higher Before than every one in front of them here.
    private readonly List<int>?[] _lowest = [];

    /// <param name="headers">The headers in grid order.</param>
    /// <param name="most">The most headers <see cref="Find"/> gives.</param>
    /// <param name="stopAtFirst">True when the first header over a place that does not apply ends the ones over that place; false when it is only passed over.</param>
    public HeaderIndex(List<Header> headers, int most, bool stopAtFirst = false)
    {
        _headers = headers;
        _most = most;
        _stopAtFirst = stopAtFirst;
        if (headers.Count == 0)
        {
            return;
        }

        var bounds = new int[headers.Count * 2];
        for (int i = 0; i < headers.Count; i++)
        {
            bounds[2 * i] = headers[i].Start;
            bounds[(2 * i) + 1] = headers[i].End;
        }

        Array.Sort(bounds);
        int n = 1;
        for (int i = 1; i < bounds.Length; i++)
        {
            if (bounds[i] != bounds[n - 1])
            {
                bounds[n++] = bounds[i];
            }
        }

        _bounds = bounds[..n];
        _leaves = 1;
        while (_leaves < n)
        {
            _leaves *= 2;
        }

        _held = new List<int>?[2 * _leaves];
        _lowest = new List<int>?[2 * _leaves];
        _below = new bool[2 * _leaves];
        for (int i = 0; i < headers.Count; i++)
        {
            int low = Array.BinarySearch(_bounds, headers[i].Start) + _leaves;
            int high = Array.BinarySearch(_bounds, headers[i].End) + _leaves;
            for (; low < high; low >>= 1, high >>= 1)
            {
                if ((low & 1) != 0)
                {
                    Hold(low++, i);
                }

                if ((high & 1) != 0)
                {
                    Hold(--high, i);
                }
            }
        }
    }

    // A header with _most headers before it here, none higher in Before, can never be among the first _most: it is left out.
    private void Hold(int node, int header)
    {
        int before = _headers[header].Before;
        List<int> lowest = _lowest[node] ??= [];
        if (_stopAtFirst)
        {
            // Headers are added in grid order: the first _most, and each that raises the highest Before.
            List<int> first = _held[node] ??= [];
            if (first.Count < _most)
            {
                first.Add(header);
            }

            if (lowest.Count == 0 || before > _headers[lowest[^1]].Before)
            {
                lowest.Add(header);
            }

            MarkAbove(node);
            return;
        }

        if (lowest.Count == _most)
        {
            if (before >= lowest[^1])
            {
                return;
            }

            lowest.RemoveAt(lowest.Count - 1);
        }

        int at = lowest.BinarySearch(before);
        lowest.Insert(at < 0 ? ~at : at, before);
        (_held[node] ??= []).Add(header);
        MarkAbove(node);
    }

    private void MarkAbove(int node)
    {
        for (int above = node >> 1; above > 0 && !_below[above]; above >>= 1)
        {
            _below[above] = true;
        }
    }

    /// <summary>
    /// Adds the positions in the list of the headers over the places from <paramref name="start"/> to before <paramref name="end"/> whose Before is lower than
    /// <paramref name="before"/>, up to the most the index was made for: by the first of the places they are over, then in grid order.
    /// </summary>
    public void Find(int start, int end, int before, List<int> found)
    {
        if (_headers.Count == 0)
        {
            return;
        }

        var seen = new HashSet<int>();
        var here = new List<int>();
        var stack = new Stack<(int Node, int From, int To)>();
        stack.Push((1, 0, _leaves));
        while (stack.Count > 0 && found.Count < _most)
        {
            (int node, int from, int to) = stack.Pop();

            // Node covers the places from the bound at From to the bound at To; the last bound starts nothing.
            if (from >= _bounds.Length - 1 || _bounds[from] >= end || (to < _bounds.Length && _bounds[to] <= start))
            {
                continue;
            }

            if (_below[node])
            {
                int middle = (from + to) >>> 1;
                stack.Push(((2 * node) + 1, middle, to));
                stack.Push((2 * node, from, middle));
                continue;
            }

            here.Clear();
            int cut = _stopAtFirst ? FirstNotBefore(node, before) : int.MaxValue;
            for (int n = node; n > 0; n >>= 1)
            {
                if (_held[n] is { } held)
                {
                    foreach (int h in held)
                    {
                        if (h < cut && (_stopAtFirst || _headers[h].Before < before))
                        {
                            here.Add(h);
                        }
                    }
                }
            }

            here.Sort();
            foreach (int h in here)
            {
                if (found.Count < _most && seen.Add(h))
                {
                    found.Add(h);
                }
            }
        }
    }

    // The position of the first header over the node's places that does not apply.
    private int FirstNotBefore(int node, int before)
    {
        int cut = int.MaxValue;
        for (int n = node; n > 0; n >>= 1)
        {
            if (_lowest[n] is not { } raising)
            {
                continue;
            }

            int low = 0;
            int high = raising.Count;
            while (low < high)
            {
                int middle = (low + high) >>> 1;
                if (_headers[raising[middle]].Before < before)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            if (low < raising.Count)
            {
                cut = Math.Min(cut, raising[low]);
            }
        }

        return cut;
    }
}
