using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// For each element of one immutable snapshot, a 1,024-bit set of hashes of the ids, classes and type names of its ancestors
/// (a shadow root's host counts as an ancestor of the tree inside it). A selector such as <c>.menu a</c> needs <c>menu</c>
/// on some ancestor of its subject, so an element whose set lacks the bit cannot match and no ancestor is visited. The set can
/// only claim too much (hashes collide, names are folded to lower case), so it rejects and never accepts.
/// </summary>
/// <remarks>
/// The set is the same for all the children of an element, so it is kept once per parent; an element that adds no new bit shares
/// its parent's. Built on first use, so that restyling a few elements of a large document pays for those elements and their
/// ancestors only. Safe to use from any number of threads: two that race compute the same bits.
/// </remarks>
internal sealed class AncestorFilter
{
    private const int BlockShift = 6;
    private const int BlockSize = 1 << BlockShift;
    private const int Words = 16;

    private const uint IdSalt = 0x9E3779B9;
    private const uint ClassSalt = 0x85EBCA6B;
    private const uint TagSalt = 0xC2B2AE35;
    private const uint AttributeSalt = 0x27D4EB2F;

    /// <summary>The most names asked of one selector.</summary>
    private const int MaxHashes = 4;

    // What the filter keeps for the nodes of one stretch of the arena: for an element with children the set above those children,
    // and for an element a cascade has tried selectors on its own names.
    private sealed class Block
    {
        public readonly ulong[]?[] Under = new ulong[]?[BlockSize];
        public readonly ulong[] Own = new ulong[BlockSize];
    }

    // The set above an element that has no element above it.
    private static readonly ulong[] s_none = new ulong[Words];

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

    /// <summary>The names on the element's ancestors, for <see cref="MayHold"/>: one look-up serves every selector tried on the element.</summary>
    public ReadOnlySpan<ulong> Above(int element)
    {
        int parent = ParentOf(_doc.Arena, element);
        return parent < 0 ? s_none : Under(parent);
    }

    /// <summary>False when some required name is on no ancestor of the element.</summary>
    public bool MayMatch(int element, uint[] required) => MayHold(Above(element), required);

    /// <summary>False when some required name is not in <paramref name="above"/>.</summary>
    public static bool MayHold(ReadOnlySpan<ulong> above, uint[] required)
    {
        foreach (uint hash in required)
        {
            if ((above[(int)((hash >> 6) & (Words - 1))] & (1UL << (int)(hash & 63))) == 0)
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

    // The bit of an element's own names that says it was computed; the other 63 hold the names.
    private const ulong Computed = 1UL << 63;

    /// <summary>
    /// One bit for each of the element's own id, classes and attribute names. A selector that names one of them cannot match an element
    /// whose word lacks <see cref="Simple.OwnBit"/>, which is answered without reading the element's attributes. As with the ancestors'
    /// names, the word can claim too much and never too little.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ulong OwnNames(int element)
    {
        // Read and written whole: half of a word would reject what matches.
        if (_blocks[element >> BlockShift] is { } block)
        {
            ulong names = Volatile.Read(ref block.Own[element & (BlockSize - 1)]);
            if (names != 0)
            {
                return names;
            }
        }

        return ReadOwnNames(element);
    }

    private ulong ReadOwnNames(int element)
    {
        ulong names = Computed;
        var node = new Node(_doc, element);
        var own = new IntoWord(ref names);
        VisitIdAndClasses(node, ref own);
        Arena a = _doc.Arena;
        for (int i = a.AttrStart[element], end = i + a.AttrCount[element]; i < end; i++)
        {
            own.Add(Hash(_doc.Names.NameOf(a.AName[i]), AttributeSalt));
        }

        Volatile.Write(ref BlockOf(element).Own[element & (BlockSize - 1)], names);
        return names;
    }

    /// <summary>The bit <see cref="OwnNames"/> sets for an id, class or attribute name, each in any ASCII case.</summary>
    public static ulong BitOf(string name, SimpleKind kind) =>
        1UL << (int)(Hash(name, kind == SimpleKind.Id ? IdSalt : kind == SimpleKind.Class ? ClassSalt : AttributeSalt) % 63);

    private Block BlockOf(int node)
    {
        ref Block? slot = ref _blocks[node >> BlockShift];
        return Volatile.Read(ref slot) ?? Interlocked.CompareExchange(ref slot, new Block(), null) ?? slot!;
    }

    // The element that stands above a node for matching: its parent element, or the host of the shadow root that is its parent.
    internal static int ParentOf(Arena a, int node)
    {
        int p = a.Parent[node];
        if (p < 0)
        {
            return -1;
        }

        return a.Kind[p] == (byte)NodeKind.Element ? p : a.Kind[p] == (byte)NodeKind.ShadowRoot ? a.Aux[p] : -1;
    }

    private ulong[]? Done(int node) => Volatile.Read(ref BlockOf(node).Under[node & (BlockSize - 1)]);

    // The names on an element and on its ancestors: what is above its children.
    private ulong[] Under(int element)
    {
        if (Done(element) is { } done)
        {
            return done;
        }

        // A cascade walks the tree from the top, so the element above has its set already and nothing need be listed.
        Arena a = _doc.Arena;
        int parent = ParentOf(a, element);
        ulong[]? above = parent < 0 ? s_none : Done(parent);
        if (above is not null)
        {
            return Fill(element, above);
        }

        // Up to the nearest element already computed, then down again: a loop, so depth never reaches the call stack.
        var pending = new List<int> { element };
        for (; parent >= 0 && (above = Done(parent)) is null; parent = ParentOf(a, parent))
        {
            pending.Add(parent);
        }

        above ??= s_none;
        for (int i = pending.Count - 1; i >= 0; i--)
        {
            above = Fill(pending[i], above);
        }

        return above;
    }

    // Adds one element's names to the set above it.
    private ulong[] Fill(int node, ulong[] above)
    {
        Span<ulong> bits = stackalloc ulong[Words];
        above.CopyTo(bits);
        var into = new IntoBits(bits);
        Visit(new Node(_doc, node), ref into);
        ulong[] under = bits.SequenceEqual(above) ? above : bits.ToArray();
        Volatile.Write(ref BlockOf(node).Under[node & (BlockSize - 1)], under);
        return under;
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

    private ref struct IntoWord(ref ulong word) : INames
    {
        private readonly ref ulong _word = ref word;

        public readonly void Add(uint hash) => _word |= 1UL << (int)(hash % 63);
    }

    private static void Visit<T>(Node node, ref T into)
        where T : INames, allows ref struct
    {
        into.Add(Hash(node.LocalName, TagSalt));
        VisitIdAndClasses(node, ref into);
    }

    private static void VisitIdAndClasses<T>(Node node, ref T into)
        where T : INames, allows ref struct
    {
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
