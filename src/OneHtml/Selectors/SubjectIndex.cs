using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Selectors;

/// <summary>
/// The items of a long selector list by what their last compound requires of the element they match: an id, else a class, else a type
/// name, else nothing. Only an item whose key the element has can match it, so a match tries those and <see cref="Unkeyed"/> and not the
/// whole list. Keys are compared ignoring case, which finds more than matching accepts (quirks mode ids and classes, HTML type names)
/// and never less. Items that match no element are left out. Immutable once built.
/// </summary>
internal sealed class SubjectIndex
{
    /// <summary>Lists of up to this many items are scanned.</summary>
    public const int Above = 32;

    public readonly Dictionary<string, ComplexSelector[]> Ids;
    public readonly Dictionary<string, ComplexSelector[]> Classes;
    public readonly Dictionary<string, ComplexSelector[]> Tags;
    public readonly ComplexSelector[] Unkeyed;

    public SubjectIndex(ComplexSelector[] items)
    {
        var ids = new Dictionary<string, List<ComplexSelector>>(StringComparer.OrdinalIgnoreCase);
        var classes = new Dictionary<string, List<ComplexSelector>>(StringComparer.OrdinalIgnoreCase);
        var tags = new Dictionary<string, List<ComplexSelector>>(StringComparer.OrdinalIgnoreCase);
        var unkeyed = new List<ComplexSelector>();
        foreach (ComplexSelector s in items)
        {
            if (s.Invalid || s.HasPseudoElement)
            {
                continue;
            }

            Dictionary<string, List<ComplexSelector>>? by = s.Key.Kind switch
            {
                SelectorKeyKind.Id => ids,
                SelectorKeyKind.Class => classes,
                SelectorKeyKind.Tag => tags,
                _ => null,
            };

            if (by is null)
            {
                unkeyed.Add(s);
                continue;
            }

            if (!by.TryGetValue(s.Key.Name, out List<ComplexSelector>? bucket))
            {
                by[s.Key.Name] = bucket = [];
            }

            bucket.Add(s);
        }

        Ids = Freeze(ids);
        Classes = Freeze(classes);
        Tags = Freeze(tags);
        Unkeyed = [.. unkeyed];
    }

    private static Dictionary<string, ComplexSelector[]> Freeze(Dictionary<string, List<ComplexSelector>> from)
    {
        var to = new Dictionary<string, ComplexSelector[]>(from.Count, StringComparer.OrdinalIgnoreCase);
        foreach ((string key, List<ComplexSelector> bucket) in from)
        {
            to[key] = [.. bucket];
        }

        return to;
    }
}
