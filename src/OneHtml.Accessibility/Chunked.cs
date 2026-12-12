using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Accessibility;

/// <summary>
/// An array held in chunks, so a copy for the next version of a document shares the chunks nobody writes: <see cref="Share"/> costs one
/// reference per chunk, and a write copies only the chunk it lands in. The version a copy was made from must not be written again.
/// </summary>
internal sealed class Chunked<T>
{
    private const int Shift = 10;
    private const int Size = 1 << Shift;
    private const int Mask = Size - 1;

    private readonly T[][] _chunks;
    private readonly bool[] _owned;

    /// <summary>An array of <paramref name="length"/> default values, every chunk its own.</summary>
    public Chunked(int length)
    {
        Length = length;
        int count = (length + Mask) >> Shift;
        _chunks = new T[count][];
        _owned = new bool[count];
        for (int c = 0; c < count; c++)
        {
            _chunks[c] = new T[Size];
            _owned[c] = true;
        }
    }

    private Chunked(T[][] chunks, int length)
    {
        _chunks = chunks;
        Length = length;
        _owned = new bool[chunks.Length];
    }

    /// <summary>The number of elements.</summary>
    public int Length { get; }

    /// <summary>The element at an index; a write copies the chunk first if it is shared.</summary>
    public T this[int i]
    {
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        get => _chunks[i >> Shift][i & Mask];
        set => Own(i >> Shift)[i & Mask] = value;
    }

    /// <summary>A copy that shares every chunk with this one until it writes to it.</summary>
    public Chunked<T> Share() => new((T[][])_chunks.Clone(), Length);

    /// <summary>
    /// A new array of <paramref name="newLength"/> elements whose element <c>i</c> is this array's element <c>newToOld[i]</c> (through
    /// <paramref name="map"/> when given), and the default where that is negative: the array of a document whose nodes were renumbered.
    /// </summary>
    public Chunked<T> Remap(int[] newToOld, int newLength, System.Func<T, T>? map = null)
    {
        var r = new Chunked<T>(newLength);
        for (int i = 0; i < newLength;)
        {
            int o = newToOld[i];
            if (o < 0)
            {
                i++;
                continue;
            }

            if (map is null)
            {
                // Edits move whole runs of nodes by the same distance, so most of the array is copied a piece of a chunk at a time.
                int run = 1;
                while (i + run < newLength && newToOld[i + run] == o + run && o + run < Length)
                {
                    run++;
                }

                int done = 0;
                while (done < run)
                {
                    int di = i + done;
                    int si = o + done;
                    int n = System.Math.Min(run - done, System.Math.Min(Size - (di & Mask), Size - (si & Mask)));
                    System.Array.Copy(_chunks[si >> Shift], si & Mask, r._chunks[di >> Shift], di & Mask, n);
                    done += n;
                }

                i += run;
                continue;
            }

            r._chunks[i >> Shift][i & Mask] = map(this[o]);
            i++;
        }

        return r;
    }

    /// <summary>A copy that shares nothing, for a version that outlives the ones it was made from.</summary>
    public Chunked<T> Copy()
    {
        var chunks = new T[_chunks.Length][];
        for (int c = 0; c < chunks.Length; c++)
        {
            chunks[c] = (T[])_chunks[c].Clone();
        }

        var copy = new Chunked<T>(chunks, Length);
        System.Array.Fill(copy._owned, true);
        return copy;
    }

    private T[] Own(int c)
    {
        if (!_owned[c])
        {
            _chunks[c] = (T[])_chunks[c].Clone();
            _owned[c] = true;
        }

        return _chunks[c];
    }
}
