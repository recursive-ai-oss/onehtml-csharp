using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The legacy name aliases that take other keywords than the property they stand for, as Chrome does (docs/cascade.md, "Legacy -webkit- names").
/// Every other alias takes the property's own grammar. A CSS-wide keyword and a value with a substitution pass as written.
/// </summary>
internal static class LegacyValues
{
    // Keyword as written under the legacy name, and the keyword of the property that it stands for.
    private static readonly FrozenDictionary<string, FrozenDictionary<string, string>> Names = new Dictionary<string, FrozenDictionary<string, string>>
    {
        ["-webkit-box-decoration-break"] = Map("slice", "clone"),
        ["-webkit-column-break-after"] = Map("auto", "avoid", "always=column"),
        ["-webkit-column-break-before"] = Map("auto", "avoid", "always=column"),
        ["-webkit-column-break-inside"] = Map("auto", "avoid"),
        ["-webkit-line-break"] = Map("auto", "normal", "loose", "strict", "after-white-space=auto"),
        ["-webkit-ruby-position"] = Map("before=over", "after=under"),
        ["-webkit-text-combine"] = Map("none", "horizontal=all"),
        ["-webkit-text-orientation"] = Map("upright", "sideways", "sideways-right=sideways", "vertical-right=mixed"),
        ["-webkit-writing-mode"] = Map("horizontal-tb", "vertical-rl", "vertical-lr"),
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether the name takes its own set of keywords.</summary>
    public static bool IsRestricted(string name) => Names.ContainsKey(name);

    /// <summary>
    /// Turns a value written under a restricted name into the value of the property it stands for. False when the legacy name does not take it.
    /// </summary>
    public static bool TryRewrite(string name, ref ComponentValueList value)
    {
        if (CssWideKeywords.Detect(value) != CssWideKeyword.None || VarSubstitution.ContainsSubstitution(value))
        {
            return true;
        }

        if (!Names.TryGetValue(name, out FrozenDictionary<string, string>? keywords))
        {
            return false;
        }

        ComponentValue only = default;
        int count = 0;
        foreach (ComponentValue v in value)
        {
            if (!v.IsWhitespace)
            {
                only = v;
                count++;
            }
        }

        if (count != 1 || only.Kind != ComponentValueKind.Token || only.Token.Kind != CssTokenKind.Ident
            || !keywords.TryGetValue(only.Token.Value, out string? standard))
        {
            return false;
        }

        if (!string.Equals(only.Token.Value, standard, StringComparison.OrdinalIgnoreCase))
        {
            value = CssTree.ParseComponentValueList(standard).Values;
        }

        return true;
    }

    private static FrozenDictionary<string, string> Map(params string[] keywords)
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string k in keywords)
        {
            int eq = k.IndexOf('=', StringComparison.Ordinal);
            d[eq < 0 ? k : k[..eq]] = eq < 0 ? k : k[(eq + 1)..];
        }

        return d.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }
}
