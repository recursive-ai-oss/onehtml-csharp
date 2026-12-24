using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Dom;

// The two "any other end tag" steps (HTML 13.2.6.4.7 and 13.2.6.5) walk down the stack of open elements looking for the tag's
// name, and an end tag that matches nothing leaves the stack as it was. With thousands of elements open, a run of such tags
// would walk them all each time, so a deep stack gets an index by name that answers whether the walk can find anything.
internal sealed partial class TreeBuilder
{
    // Below this depth the walk is as cheap as keeping the index.
    private const int IndexedStackDepth = 64;

    // Kept up to date by Push and Pop once built; dropped when an element is put into or taken out of the middle of the stack.
    private StackNames? _stackNames;

    private sealed class StackNames
    {
        // Stack positions, ascending: of every element by its name in ASCII lower case, of HTML elements by name atom, of all
        // HTML elements and of all special elements.
        private readonly Dictionary<string, List<int>> _byLowerName = new(StringComparer.Ordinal);
        private readonly Dictionary<int, List<int>> _htmlByName = [];
        private readonly List<int> _html = [];
        private readonly List<int> _special = [];

        public void Push(int position, byte ns, int atom, string name, bool special)
        {
            string lower = Lower(name);
            if (!_byLowerName.TryGetValue(lower, out List<int>? list))
            {
                _byLowerName[lower] = list = [];
            }

            list.Add(position);
            if (ns == Html)
            {
                if (!_htmlByName.TryGetValue(atom, out List<int>? named))
                {
                    _htmlByName[atom] = named = [];
                }

                named.Add(position);
                _html.Add(position);
            }

            if (special)
            {
                _special.Add(position);
            }
        }

        public void Pop(byte ns, int atom, string name, bool special)
        {
            RemoveTop(_byLowerName[Lower(name)]);
            if (ns == Html)
            {
                RemoveTop(_htmlByName[atom]);
                RemoveTop(_html);
            }

            if (special)
            {
                RemoveTop(_special);
            }
        }

        /// <summary>Whether the foreign content walk, which stops above the first HTML element below the current node, meets the name.</summary>
        public bool ForeignWalkFinds(ReadOnlySpan<char> lowerName, int current)
        {
            if (!_byLowerName.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(lowerName, out List<int>? list) || list.Count == 0)
            {
                return false;
            }

            int i = _html.Count - 1;
            while (i >= 0 && _html[i] >= current)
            {
                i--;
            }

            return list[^1] > (i < 0 ? -1 : _html[i]);
        }

        /// <summary>Whether the "in body" walk, which stops at the first special element, meets an HTML element of the name.</summary>
        public bool InBodyWalkFinds(int atom) =>
            _htmlByName.TryGetValue(atom, out List<int>? list) && list.Count > 0 && (_special.Count == 0 || list[^1] >= _special[^1]);

        private static void RemoveTop(List<int> list) => list.RemoveAt(list.Count - 1);

        private static string Lower(string name) => name.AsSpan().ContainsAnyInRange('A', 'Z') ? Selectors.SelectorParser.AsciiLower(name) : name;
    }

    private StackNames? DeepStackNames()
    {
        if (_sp <= IndexedStackDepth)
        {
            return null;
        }

        if (_stackNames is null)
        {
            _stackNames = new StackNames();
            for (int i = 0; i < _sp; i++)
            {
                IndexPushed(i);
            }
        }

        return _stackNames;
    }

    private void IndexPushed(int position)
    {
        int node = _stack[position];
        _stackNames!.Push(position, _a.Ns[node], _a.Name[node], _names.NameOf(_a.Name[node]), IsSpecialNode(node));
    }
}
