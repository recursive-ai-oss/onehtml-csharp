using System;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The registered custom properties in force for one style computation: the context's registrations, then the <c>@property</c> rules of the sheets for names the context does not register.</summary>
internal sealed class PropertyRegistry
{
    private readonly Dictionary<string, RegisteredProperty> _byName;

    private readonly Dictionary<string, string?> _initial = new(StringComparer.Ordinal);

    private PropertyRegistry(Dictionary<string, RegisteredProperty> byName, in LengthContext context)
    {
        _byName = byName;
        All = [.. byName.Values];
        Array.Sort(All, static (a, b) => string.CompareOrdinal(a.Name, b.Name));
        var non = new List<RegisteredProperty>();
        foreach (RegisteredProperty p in All)
        {
            if (!p.Inherits)
            {
                non.Add(p);
            }
        }

        NonInheriting = [.. non];
        foreach (RegisteredProperty p in All)
        {
            _initial[p.Name] = p.InitialFor(in context);
        }
    }

    /// <summary>The computed initial value of a registered property in this context, or null for none.</summary>
    public string? InitialOf(RegisteredProperty property) => _initial[property.Name];

    /// <summary>Every registration, ordered by name.</summary>
    public RegisteredProperty[] All { get; }

    /// <summary>The registrations that do not inherit, ordered by name.</summary>
    public RegisteredProperty[] NonInheriting { get; }

    public bool TryGet(string name, out RegisteredProperty? property) => _byName.TryGetValue(name, out property);

    /// <summary>The registry for these registrations, or null when there are none.</summary>
    public static PropertyRegistry? Create(IReadOnlyList<RegisteredProperty> fromContext, Dictionary<string, RegisteredProperty> fromSheets, in LengthContext context)
    {
        if (fromContext.Count == 0 && fromSheets.Count == 0)
        {
            return null;
        }

        var d = new Dictionary<string, RegisteredProperty>(fromSheets, StringComparer.Ordinal);
        foreach (RegisteredProperty p in fromContext)
        {
            d[p.Name] = p;
        }

        return new PropertyRegistry(d, in context);
    }
}
