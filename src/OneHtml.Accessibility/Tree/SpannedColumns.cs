using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// The columns that row spans hold while the rows of a table are placed (HTML section 4.9.12). Kept as runs of columns, each
/// held up to a row, and not as a count for every column: column spans make a table far wider than it has cells, and a count
/// for every column, gone over for every row, takes a small page minutes.
/// </summary>
internal sealed class SpannedColumns
{
    // Sorted, not overlapping. Until is the first row the columns from Start to before End are free again.
    private readonly List<(int Start, int End, int Until)> _runs = [];
    private readonly List<(int Start, int End, int Until)> _merged = [];

    public void Clear() => _runs.Clear();

    /// <summary>The first column from <paramref name="column"/> on that no cell of a row above holds in <paramref name="row"/>.</summary>
    public int FirstFree(int column, int row)
    {
        int i = FirstEndingAfter(column);
        int expired = 0;
        while (i + expired < _runs.Count)
        {
            (int start, int end, int until) = _runs[i + expired];
            if (until <= row)
            {
                expired++;
                continue;
            }

            if (start > column)
            {
                break;
            }

            _runs.RemoveRange(i, expired);
            expired = 0;
            column = end;
            i++;
        }

        _runs.RemoveRange(i, expired);
        return column;
    }

    /// <summary>Holds the columns from <paramref name="start"/> to before <paramref name="end"/>, in <paramref name="row"/> and the rows below it up to <paramref name="until"/>.</summary>
    public void Hold(int start, int end, int row, int until)
    {
        // The runs that touch the new one, so that equal neighbours become one run.
        int first = FirstEndingAfter(start - 1);
        int last = first;
        _merged.Clear();
        int at = start;
        while (last < _runs.Count && _runs[last].Start <= end)
        {
            (int s, int e, int u) = _runs[last++];
            if (u <= row)
            {
                continue;
            }

            if (s < start)
            {
                Append(s, Math.Min(e, start), u);
            }

            if (s > at && at < end)
            {
                Append(at, Math.Min(s, end), until);
                at = Math.Min(s, end);
            }

            int from = Math.Max(s, start);
            int to = Math.Min(e, end);
            if (from < to)
            {
                Append(from, to, Math.Max(u, until));
                at = to;
            }

            if (e > end)
            {
                if (at < end)
                {
                    Append(at, end, until);
                    at = end;
                }

                Append(Math.Max(s, end), e, u);
            }
        }

        if (at < end)
        {
            Append(at, end, until);
        }

        _runs.RemoveRange(first, last - first);
        _runs.InsertRange(first, _merged);
    }

    private void Append(int start, int end, int until)
    {
        if (start >= end)
        {
            return;
        }

        if (_merged.Count > 0 && _merged[^1] is var previous && previous.End == start && previous.Until == until)
        {
            _merged[^1] = (previous.Start, end, until);
            return;
        }

        _merged.Add((start, end, until));
    }

    private int FirstEndingAfter(int column)
    {
        int low = 0;
        int high = _runs.Count;
        while (low < high)
        {
            int middle = (low + high) >>> 1;
            if (_runs[middle].End > column)
            {
                high = middle;
            }
            else
            {
                low = middle + 1;
            }
        }

        return low;
    }
}
