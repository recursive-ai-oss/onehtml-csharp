using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The sheets parsed from the text of <c>style</c> elements, so equal texts are parsed once, also by the gather after this one.
/// A page's style elements mostly come in the order they had, with the text they had, and a large one costs more to hash than
/// to compare: a gather first compares each element's text with the one at the same place of the earlier gather, and a text's hash
/// is taken once, when it is first seen, and carried on.
/// </summary>
internal sealed class ElementTexts
{
    private readonly record struct Text(string Value, int Hash);

    private sealed class ByText : IEqualityComparer<Text>, IAlternateEqualityComparer<ReadOnlySpan<char>, Text>
    {
        public static readonly ByText Instance = new();

        public bool Equals(Text x, Text y) => x.Hash == y.Hash && string.Equals(x.Value, y.Value, StringComparison.Ordinal);

        public int GetHashCode(Text obj) => obj.Hash;

        public bool Equals(ReadOnlySpan<char> alternate, Text other) => alternate.SequenceEqual(other.Value);

        public int GetHashCode(ReadOnlySpan<char> alternate) => string.GetHashCode(alternate);

        public Text Create(ReadOnlySpan<char> alternate) => new(alternate.ToString(), GetHashCode(alternate));
    }

    private readonly Dictionary<Text, Stylesheet> _sheets = new(ByText.Instance);

    // One entry for each style element gathered, in the order of the gather.
    private readonly List<(Text Text, Stylesheet Sheet)> _elements = [];

    // The entry of the earlier gather the next element is compared with.
    private int _next;

    /// <summary>
    /// The sheet of an element with this text, if this gather or the earlier one has parsed it. When it returns true the element is
    /// noted as having it.
    /// </summary>
    public bool TryGet(ReadOnlySpan<char> text, ElementTexts? earlier, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Stylesheet? sheet)
    {
        if (earlier is not null && _next < earlier._elements.Count && text.SequenceEqual(earlier._elements[_next].Text.Value))
        {
            (Text known, sheet) = earlier._elements[_next++];

            // Of two sheets parsed from one text, the first stands for both.
            if (!_sheets.TryAdd(known, sheet))
            {
                sheet = _sheets[known];
            }

            _elements.Add((known, sheet));
            return true;
        }

        if (_sheets.Count > 0 && _sheets.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out Text found, out sheet))
        {
            _elements.Add((found, sheet));
            return true;
        }

        if (earlier is not null && earlier._sheets.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(text, out found, out sheet))
        {
            _sheets.Add(found, sheet);
            _elements.Add((found, sheet));

            // An element that came or went shifts the ones after it: go on from where this text stood.
            for (int i = _next; i < earlier._elements.Count && i < _next + Reach; i++)
            {
                if (ReferenceEquals(earlier._elements[i].Text.Value, found.Value))
                {
                    _next = i + 1;
                    break;
                }
            }

            return true;
        }

        sheet = null;
        return false;
    }

    // How far ahead a text is looked for after the order stopped agreeing.
    private const int Reach = 16;

    /// <summary>Notes the sheet parsed for an element whose text <see cref="TryGet"/> did not know.</summary>
    public void Add(string text, Stylesheet sheet)
    {
        var key = new Text(text, string.GetHashCode(text.AsSpan()));
        _sheets.Add(key, sheet);
        _elements.Add((key, sheet));
    }
}
