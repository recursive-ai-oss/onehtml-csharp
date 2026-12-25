using System;
using System.Collections.Generic;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// For each element of one immutable snapshot, a 256-bit set of hashes of the ids, classes and type names of its ancestors
/// (a shadow root's host counts as an ancestor of the tree inside it). A selector such as <c>.menu a</c> needs <c>menu</c>
/// on some ancestor of its subject, so an element whose set lacks the bit cannot match and no ancestor is visited. The set can
/// only claim too much (hashes collide, names are folded to lower case), so it rejects and never accepts.
/// </summary>
/// <remarks>
/// Built on first use, in blocks of <see cref="BlockSize"/> nodes, so that restyling a few elements of a large document pays for
/// those elements and their ancestors only. Safe to use from any number of threads: two that race compute the same bits.
/// </remarks>
internal sealed class AncestorFilter
{
    private const int BlockShift = 6;
    private const int BlockSize = 1 << BlockShift;
    private const int Words = 4;

    private const uint IdSalt = 0x9E3779B9;
    private const uint ClassSalt = 0x85EBCA6B;
    private const uint TagSalt = 0xC2B2AE35;

    /// <summary>The most names asked of one selector.</summary>
    private const int MaxHashes = 4;

    private sealed class Block
    {
        public long Done;
        public readonly ulong[] Bits = new ulong[BlockSize * Words];
    }

    private readonly Document _doc;
    private readonly Block?[] _blocks;

    public AncestorFilter(Document doc)
    {
        _doc = doc;
        _blocks = new Block?[(doc.Arena.Count >> BlockShift) + 1];
    }

    /// <summary>The hashes a selector requires of its subject's ancestors; empty when it requires none.</summary>
    public static uint[] RequiredOf(ComplexSelector selector)
    {
        Span<uint> found = stackalloc uint[MaxHashes];
        int count = 0;

        // Ids first, then classes, then types: the rarer the name, the more elements it rules out.
        for (int pass = 0; pass < 3 && count < MaxHashes; pass++)
        {
            SimpleKind kind = pass == 0 ? SimpleKind.Id : pass == 1 ? SimpleKind.Class : SimpleKind.Type;

            // A compound followed by a child or descendant combinator matches a strict ancestor of the subject, whatever
            // sibling steps lie between: siblings have the same ancestors.
            for (int k = selector.Combs.Length - 1; k >= 0 && count < MaxHashes; k--)
            {
                if (selector.Combs[k] is not (Combinator.Child or Combinator.Descendant))
                {
                    continue;
                }

                foreach (Simple part in selector.Compounds[k].Parts)
                {
                    if (part.Kind != kind || count >= MaxHashes || (kind == SimpleKind.Type && part.Name == "*"))
                    {
                        continue;
                    }

                    // Each name once: a repeated one would leave no room for another that rules out more.
                    uint hash = Hash(part.Name, kind == SimpleKind.Id ? IdSalt : kind == SimpleKind.Class ? ClassSalt : TagSalt);
                    if (!found[..count].Contains(hash))
                    {
                        found[count++] = hash;
                    }
                }
            }
        }

        return count == 0 ? [] : found[..count].ToArray();
    }

    /// <summary>False when some required name is on no ancestor of the element.</summary>
    public bool MayMatch(int element, uint[] required)
    {
        Block block = Ensure(element);
        int at = (element & (BlockSize - 1)) * Words;
        foreach (uint hash in required)
        {
            if ((block.Bits[at + (int)((hash >> 6) & (Words - 1))] & (1UL << (int)(hash & 63))) == 0)
            {
                return false;
            }
        }

        return true;
    }

    // FNV-1a over the ASCII-lowered name; the salt keeps a class apart from a type or an id of the same spelling.
    private static uint Hash(ReadOnlySpan<char> name, uint salt)
    {
        uint h = 2166136261 ^ salt;
        foreach (char c in name)
        {
            h = (h ^ (char.IsAsciiLetterUpper(c) ? (uint)(c | 0x20) : c)) * 16777619;
        }

        return h ^ (h >> 15);
    }

    private Block BlockOf(int node)
    {
        ref Block? slot = ref _blocks[node >> BlockShift];
        return Volatile.Read(ref slot) ?? Interlocked.CompareExchange(ref slot, new Block(), null) ?? slot!;
    }

    private bool IsDone(int node, out Block block)
    {
        block = BlockOf(node);
        return (Volatile.Read(ref block.Done) & (1L << (node & (BlockSize - 1)))) != 0;
    }

    // The element that stands above a node for matching: its parent element, or the host of the shadow root that is its parent.
    private static int Above(Arena a, int node)
    {
        int p = a.Parent[node];
        if (p < 0)
        {
            return -1;
        }

        return a.Kind[p] == (byte)NodeKind.Element ? p : a.Kind[p] == (byte)NodeKind.ShadowRoot ? a.Aux[p] : -1;
    }

    private Block Ensure(int element)
    {
        if (IsDone(element, out Block block))
        {
            return block;
        }

        // A cascade walks the tree from the top, so the element above has its bits already and nothing need be listed.
        Arena a = _doc.Arena;
        int above = Above(a, element);
        if (above < 0 || IsDone(above, out _))
        {
            return Fill(a, element, above);
        }

        // Up to the nearest element already computed, then down again: a loop, so depth never reaches the call stack.
        var pending = new List<int> { element };
        for (int p = above; p >= 0 && !IsDone(p, out _); p = Above(a, p))
        {
            pending.Add(p);
        }

        for (int i = pending.Count - 1; i >= 0; i--)
        {
            block = Fill(a, pending[i], Above(a, pending[i]));
        }

        return block;
    }

    // Sets one element's bits from those of the element above, which has its own already.
    private Block Fill(Arena a, int node, int parent)
    {
        Span<ulong> bits = stackalloc ulong[Words];
        bits.Clear();
        if (parent >= 0)
        {
            Block from = BlockOf(parent);
            from.Bits.AsSpan((parent & (BlockSize - 1)) * Words, Words).CopyTo(bits);
            var into = new IntoBits(bits);
            Visit(new Node(_doc, parent), ref into);
        }

        Block block = BlockOf(node);
        bits.CopyTo(block.Bits.AsSpan((node & (BlockSize - 1)) * Words, Words));
        Interlocked.Or(ref block.Done, 1L << (node & (BlockSize - 1)));
        return block;
    }

    /// <summary>
    /// Those of <paramref name="names"/> (hashes selectors require of an ancestor) that are on no element of the document, shadow trees
    /// included. Allocates for the names asked about, not for those of the document.
    /// </summary>
    public static HashSet<uint> Missing(Document doc, HashSet<uint> names)
    {
        var missing = new HashSet<uint>(names);
        var into = new OutOfSet(missing);
        Arena a = doc.Arena;
        for (int i = 0; i < a.Count && missing.Count > 0; i++)
        {
            if (a.Kind[i] == (byte)NodeKind.Element)
            {
                Visit(new Node(doc, i), ref into);
            }
        }

        return missing;
    }

    private interface INames
    {
        void Add(uint hash);
    }

    private readonly struct OutOfSet(HashSet<uint> names) : INames
    {
        public void Add(uint hash) => names.Remove(hash);
    }

    private ref struct IntoBits(Span<ulong> bits) : INames
    {
        private readonly Span<ulong> _bits = bits;

        public readonly void Add(uint hash) => Set(_bits, hash);
    }

    private static void Visit<T>(Node node, ref T into)
        where T : INames, allows ref struct
    {
        into.Add(Hash(node.LocalName, TagSalt));
        int at = node.FindAttr(N.Id);
        if (at >= 0)
        {
            into.Add(Hash(node.AttrValue(at), IdSalt));
        }

        at = node.FindAttr(N.Class);
        if (at < 0)
        {
            return;
        }

        ReadOnlySpan<char> value = node.AttrValue(at);
        int i = 0;
        while (i < value.Length)
        {
            while (i < value.Length && value[i] is ' ' or '\t' or '\n' or '\f' or '\r')
            {
                i++;
            }

            int start = i;
            while (i < value.Length && value[i] is not (' ' or '\t' or '\n' or '\f' or '\r'))
            {
                i++;
            }

            if (i > start)
            {
                into.Add(Hash(value[start..i], ClassSalt));
            }
        }
    }

    private static void Set(Span<ulong> bits, uint hash) => bits[(int)((hash >> 6) & (Words - 1))] |= 1UL << (int)(hash & 63);
}
