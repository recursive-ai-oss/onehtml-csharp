using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Dom;

// Many steps walk down the stack of open elements to the nearest element of a name or a boundary: the scope checks (HTML
// 13.2.4.2), the two "any other end tag" steps (13.2.6.4.7 and 13.2.6.5), the li, dd and dt start tags and "reset the insertion
// mode appropriately". Most leave the stack as it was, so with thousands of elements open a run of short tags would walk them
// all each time. A deep stack therefore gets an index of positions that answers those questions without the walk.
internal sealed partial class TreeBuilder
{
    // Below this depth the walk is as cheap as keeping the index.
    private const int IndexedStackDepth = 64;

    // Building the index costs about this many steps of a walk for each open element.
    private const int WalkStepsPerIndexedElement = 16;

    // Kept up to date by Push and Pop once built; dropped when an element is put into or taken out of the middle of the stack.
    private StackNames? _stackNames;

    // Elements the walks have passed, and how many of them when the index was last dropped. It is built again only once the walks
    // since then add up to its cost, so input that keeps changing the middle of the stack cannot make it be built over and over.
    private long _walked;
    private long _walkedAtDrop;

    // Work done by the last parse that finished on this thread, for tests that bound it: elements passed by the walks, and
    // characters of element names read to decide whether they can host a shadow root.
    [ThreadStatic]
    internal static long LastStackSteps;
    [ThreadStatic]
    internal static long LastHostNameChars;

    private long _hostNameChars;

    private sealed class StackNames
    {
        // Stack positions, ascending: of every element by its name in ASCII lower case, of HTML elements by name atom, of all
        // HTML elements and of all special elements.
        private readonly Dictionary<string, List<int>> _byLowerName = new(StringComparer.Ordinal);
        private readonly Dictionary<int, List<int>> _htmlByName = [];
        private readonly List<int> _html = [];
        private readonly List<int> _special = [];

        // The boundaries of the scopes (the list item and button scopes add theirs to the default ones), h1 to h6, the elements that
        // end the li, dd and dt walk, and the elements that decide the insertion mode.
        private readonly List<int> _boundary = [];
        private readonly List<int> _listBoundary = [];
        private readonly List<int> _buttonBoundary = [];
        private readonly List<int> _tableBoundary = [];
        private readonly List<int> _headings = [];
        private readonly List<int> _listStop = [];
        private readonly List<int> _reset = [];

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
                if (atom >= N.H1 && atom <= N.H6)
                {
                    _headings.Add(position);
                }

                if (DecidesInsertionMode(atom))
                {
                    _reset.Add(position);
                }
            }

            if (special)
            {
                _special.Add(position);
                if (!(ns == Html && atom is N.Address or N.Div or N.P))
                {
                    _listStop.Add(position);
                }
            }

            if (IsScopeBoundary(Scope.Default, ns, atom))
            {
                _boundary.Add(position);
            }
            else if (IsScopeBoundary(Scope.ListItem, ns, atom))
            {
                _listBoundary.Add(position);
            }
            else if (IsScopeBoundary(Scope.Button, ns, atom))
            {
                _buttonBoundary.Add(position);
            }

            if (IsScopeBoundary(Scope.Table, ns, atom))
            {
                _tableBoundary.Add(position);
            }
        }

        public void Pop(byte ns, int atom, string name, bool special)
        {
            RemoveTop(_byLowerName[Lower(name)]);
            if (ns == Html)
            {
                RemoveTop(_htmlByName[atom]);
                RemoveTop(_html);
                if (atom >= N.H1 && atom <= N.H6)
                {
                    RemoveTop(_headings);
                }

                if (DecidesInsertionMode(atom))
                {
                    RemoveTop(_reset);
                }
            }

            if (special)
            {
                RemoveTop(_special);
                if (!(ns == Html && atom is N.Address or N.Div or N.P))
                {
                    RemoveTop(_listStop);
                }
            }

            if (IsScopeBoundary(Scope.Default, ns, atom))
            {
                RemoveTop(_boundary);
            }
            else if (IsScopeBoundary(Scope.ListItem, ns, atom))
            {
                RemoveTop(_listBoundary);
            }
            else if (IsScopeBoundary(Scope.Button, ns, atom))
            {
                RemoveTop(_buttonBoundary);
            }

            if (IsScopeBoundary(Scope.Table, ns, atom))
            {
                RemoveTop(_tableBoundary);
            }
        }

        /// <summary>The position of the topmost element that bounds the scope, or -1.</summary>
        private int Boundary(Scope scope) => scope switch
        {
            Scope.Table => Top(_tableBoundary),
            Scope.ListItem => Math.Max(Top(_boundary), Top(_listBoundary)),
            Scope.Button => Math.Max(Top(_boundary), Top(_buttonBoundary)),
            _ => Top(_boundary),
        };

        private int TopHtml(int atom) => atom >= 0 && _htmlByName.TryGetValue(atom, out List<int>? list) ? Top(list) : -1;

        // An element that is both the one looked for and a boundary is found, as the walk tests the name first.
        public bool InScope(Scope scope, int a, int b, int c)
        {
            int top = Math.Max(TopHtml(a), Math.Max(TopHtml(b), TopHtml(c)));
            return top >= 0 && top >= Boundary(scope);
        }

        public bool HeadingInScope() => Top(_headings) >= 0 && Top(_headings) >= Boundary(Scope.Default);

        public bool NodeInScope(Scope scope, int atom, int node, int[] stack)
        {
            if (!_htmlByName.TryGetValue(atom, out List<int>? list))
            {
                return false;
            }

            int boundary = Boundary(scope);
            for (int i = list.Count - 1; i >= 0 && list[i] >= boundary; i--)
            {
                if (stack[list[i]] == node)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The position of the li (or dd or dt) an li (or dd or dt) start tag closes, or -1.</summary>
        public int ListItemToClose(bool dd)
        {
            int top = dd ? Math.Max(TopHtml(N.Dd), TopHtml(N.Dt)) : TopHtml(N.Li);
            return top >= Top(_listStop) ? top : -1;
        }

        public int TopInsertionModeElement() => Top(_reset);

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

        private static int Top(List<int> list) => list.Count == 0 ? -1 : list[^1];

        private static void RemoveTop(List<int> list) => list.RemoveAt(list.Count - 1);

        private static string Lower(string name) => name.AsSpan().ContainsAnyInRange('A', 'Z') ? Selectors.SelectorParser.AsciiLower(name) : name;
    }

    private StackNames? DeepStackNames()
    {
        if (_sp <= IndexedStackDepth)
        {
            return null;
        }

        if (_stackNames is null && _walked - _walkedAtDrop >= (long)WalkStepsPerIndexedElement * _sp)
        {
            _stackNames = new StackNames();
            for (int i = 0; i < _sp; i++)
            {
                IndexPushed(i);
            }
        }

        return _stackNames;
    }

    private void DropStackNames()
    {
        _stackNames = null;
        _walkedAtDrop = _walked;
    }

    private static bool DecidesInsertionMode(int atom) =>
        atom is N.Td or N.Th or N.Tr or N.Tbody or N.Thead or N.Tfoot or N.Caption or N.Colgroup or N.Table or N.Template or N.Head or N.Body
            or N.Frameset or N.Html;

    private void IndexPushed(int position)
    {
        int node = _stack[position];
        _stackNames!.Push(position, _a.Ns[node], _a.Name[node], _names.NameOf(_a.Name[node]), IsSpecialNode(node));
    }
}
