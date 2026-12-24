using System;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// A value per node index, held in pieces of <see cref="PieceSize"/> (the last as long as what is left). A piece is made when something is first written to it, and a new table takes
/// over the pieces of an earlier one that hold the same values, so what a change to a document costs follows what it changes and not the size of
/// the document. A piece that two tables hold is copied before the indexer writes to it.
/// </summary>
internal sealed class NodeSlots<T>
{
    public const int PieceSize = 256;
    private const int Shift = 8;
    private const int Mask = PieceSize - 1;

    private readonly T[]?[] _pieces;

    // Bit per piece: another table may hold it, so it is copied before a write. Made with the first piece that is shared.
    private long[]? _shared;

    public NodeSlots(int length)
    {
        Length = length;
        _pieces = new T[]?[(length + Mask) >> Shift];
    }

    public int Length { get; }

    public int PieceCount => _pieces.Length;

    public T this[int index]
    {
        get
        {
            // No check of its own: an index outside the table fails in the arrays, as one outside an array does. This is the read path.
            T[]? piece = _pieces[index >> Shift];
            return piece is null ? default! : piece[index & Mask];
        }

        set
        {
            int p = index >> Shift;
            if (_pieces[p] is null && EqualityComparer<T>.Default.Equals(value, default))
            {
                return;
            }

            T[] piece = Piece(p);
            if (_shared is { } shared && (shared[p >> 6] & (1L << p)) != 0)
            {
                piece = (T[])piece.Clone();
                Volatile.Write(ref _pieces[p], piece);
                shared[p >> 6] &= ~(1L << p);
            }

            piece[index & Mask] = value;
        }
    }

    /// <summary>
    /// The place of a value, for <see cref="Interlocked"/> and <see cref="Volatile"/> operations. It does not copy a shared piece: a table that
    /// shares pieces writes through here only where the value is still the default, and only pieces with no such place are shared.
    /// </summary>
    public ref T Slot(int index)
    {
        return ref Piece(index >> Shift)[index & Mask];
    }

    /// <summary>
    /// Fills piece <paramref name="p"/> of a new table with <paramref name="values"/>. With <paramref name="mayShare"/>, the piece of
    /// <paramref name="prior"/> is taken instead when it holds the same values (the same objects, for references).
    /// </summary>
    public void Fill(int p, T[] values, NodeSlots<T>? prior, bool mayShare)
    {
        int length = PieceLength(p);
        if (mayShare && prior is not null && p < prior._pieces.Length && prior._pieces[p] is { } theirs && theirs.Length == length && Same(theirs, values))
        {
            _pieces[p] = theirs;
            MarkShared(p);
            prior.MarkShared(p);
            return;
        }

        foreach (T value in values.AsSpan(0, length))
        {
            if (!EqualityComparer<T>.Default.Equals(value, default))
            {
                _pieces[p] = values.AsSpan(0, length).ToArray();
                return;
            }
        }
    }

    /// <summary>Sets every value to the default.</summary>
    public void Clear()
    {
        Array.Clear(_pieces);
        _shared = null;
    }

    private static bool Same(T[] a, T[] b)
    {
        for (int i = 0; i < a.Length; i++)
        {
            if (typeof(T).IsValueType ? !EqualityComparer<T>.Default.Equals(a[i], b[i]) : !ReferenceEquals(a[i], b[i]))
            {
                return false;
            }
        }

        return true;
    }

    private void MarkShared(int p)
    {
        long[] shared = _shared ?? Interlocked.CompareExchange(ref _shared, new long[(_pieces.Length + 63) >> 6], null) ?? _shared;
        Interlocked.Or(ref shared[p >> 6], 1L << p);
    }

    private T[] Piece(int p)
    {
        T[]? piece = Volatile.Read(ref _pieces[p]);
        if (piece is null)
        {
            var made = new T[PieceLength(p)];
            piece = Interlocked.CompareExchange(ref _pieces[p], made, null) ?? made;
        }

        return piece;
    }

    private int PieceLength(int p) => Math.Min(PieceSize, Length - (p << Shift));
}
