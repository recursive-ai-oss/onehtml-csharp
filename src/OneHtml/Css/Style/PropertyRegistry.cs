using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The registered custom properties in force for one style computation: the context's registrations, then the <c>@property</c> rules of the sheets for names the context does not register.</summary>
internal sealed class PropertyRegistry
{
    private readonly Dictionary<string, RegisteredProperty> _byName;

    private readonly Dictionary<string, string?> _initial = new(StringComparer.Ordinal);

    private PropertyRegistry(Dictionary<string, RegisteredProperty> byName, in LengthContext context, BoundedCache<(string, string, LengthContext), string?> computed)
    {
        _computed = computed;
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

    // A page sets the same few values on element after element; computing one tokenizes its text.
    private readonly BoundedCache<(string Syntax, string Text, LengthContext Context), string?> _computed;

    /// <summary>
    /// <see cref="RegisteredProperty.Compute"/>, remembered by the syntax, the text and everything in <paramref name="context"/>, on which alone it
    /// depends, so one cache serves any set of registrations.
    /// </summary>
    public string? Compute(RegisteredProperty property, string text, in LengthContext context)
    {
        if (property.IsUniversal || text.Length > VarSubstitution.MaxCachedTextLength)
        {
            return property.Compute(text, in context);
        }

        (string, string, LengthContext) key = (property.Syntax, text, context);
        if (!_computed.TryGet(key, out string? computed))
        {
            computed = property.Compute(text, in context);
            _computed.Add(key, computed);
        }

        return computed;
    }

    // Whether each declared value matched its syntax, weak in the value so that those of a changing style attribute go with it.
    private readonly ConditionalWeakTable<StyleValue, object> _accepted = [];
    private static readonly object Accepted = new();
    private static readonly object Rejected = new();

    /// <summary>
    /// Whether a custom property declaration survives parse time (CSS Properties and Values API 1 section 2.2: a declaration of a registered property
    /// whose value does not match the syntax is dropped when it is parsed, so an earlier valid one stands). Values with <c>var()</c> or <c>attr()</c>, CSS-wide keywords
    /// and properties that are not registered or have the universal syntax always survive; the first two are checked at computed-value time.
    /// </summary>
    public bool Survives(StyleValue v, string name)
    {
        if (v.Keyword != CssWideKeyword.None || !_byName.TryGetValue(name, out RegisteredProperty? rp) || rp.IsUniversal)
        {
            return true;
        }

        // The answer is kept for every question about the value: looking for var() already reads all of it, and each element asks.
        if (!_accepted.TryGetValue(v, out object? answer))
        {
            answer = Accepted;
            if (!VarSubstitution.ContainsSubstitution(v.Tokens))
            {
                SubstitutionResult text = VarSubstitution.Substitute(v.Tokens, EmptyLookup);
                answer = text.IsValid && rp.Compute(text.Text, LengthContext.Default) is not null ? Accepted : Rejected;
            }

            _accepted.AddOrUpdate(v, answer);
        }

        return answer == Accepted;
    }

    private static readonly Dictionary<string, string> EmptyLookup = new(StringComparer.Ordinal);

    public bool TryGet(string name, out RegisteredProperty? property) => _byName.TryGetValue(name, out property);

    /// <summary>The registry for these registrations, or null when there are none.</summary>
    public static PropertyRegistry? Create(IReadOnlyList<RegisteredProperty> fromContext, Dictionary<string, RegisteredProperty> fromSheets, in LengthContext context, BoundedCache<(string, string, LengthContext), string?> computed)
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

        return new PropertyRegistry(d, in context, computed);
    }
}
