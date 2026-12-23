using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The legacy name aliases that take other keywords or value forms than the property they stand for, as Chrome does (docs/cascade.md,
/// "Legacy -webkit- names"). Every other alias takes the property's own grammar. A CSS-wide keyword and a value with a substitution pass as written.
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

    /// <summary>Whether the name has value forms of its own, so that a value is judged and expanded under this name and not the property's.</summary>
    public static bool HasOwnForms(string name) => IsMask(name) || IsMaskClip(name) || IsPerspective(name) || IsRadius(name) || IsBackgroundSize(name);

    /// <summary>The <c>-webkit-mask</c> shorthand, whose layers also take <c>text</c> and the old box names.</summary>
    public static bool IsMask(string name) => name.Equals("-webkit-mask", StringComparison.OrdinalIgnoreCase);

    /// <summary>The <c>-webkit-mask-clip</c> name, which also takes <c>text</c> and the old box names.</summary>
    public static bool IsMaskClip(string name) => name.Equals("-webkit-mask-clip", StringComparison.OrdinalIgnoreCase);

    private static bool IsPerspective(string name) => name.Equals("-webkit-perspective", StringComparison.OrdinalIgnoreCase);

    private static bool IsRadius(string name) => name.Equals("-webkit-border-radius", StringComparison.OrdinalIgnoreCase);

    private static bool IsBackgroundSize(string name) => name.Equals("-webkit-background-size", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Writes an old value form in the property's own terms: a unitless <c>-webkit-perspective</c> is pixels, two <c>-webkit-border-radius</c>
    /// values without a slash are the horizontal and vertical radius of every corner, a single length that ends a <c>-webkit-background-size</c>
    /// gives both sizes, and <c>-webkit-mask-clip</c> spells the boxes without <c>-box</c>. Any other value is left as written, for the
    /// property's grammar to judge. Writing a value this way twice changes nothing.
    /// </summary>
    public static void RewriteForm(string name, ref ComponentValueList value)
    {
        if (VarSubstitution.ContainsSubstitution(value))
        {
            return;
        }

        string? rewritten = IsPerspective(name) ? Perspective(value)
            : IsRadius(name) ? Radius(value)
            : IsBackgroundSize(name) ? BackgroundSize(value)
            : IsMaskClip(name) ? MaskClip(value)
            : null;
        if (rewritten is not null)
        {
            value = CssTree.ParseComponentValueList(rewritten).Values;
        }
    }

    /// <summary>Whether a <c>-webkit-mask-clip</c> value is a list of clips that name takes: <c>text</c>, a box or <c>no-clip</c>.</summary>
    public static bool IsMaskClipList(TokenRange r)
    {
        int i = r.SkipWs(r.From);
        while (i < r.To && r.Kind(i) == CssTokenKind.Ident
            && (r.IsIdent(i, "text") || r.IsIdent(i, "border-box") || r.IsIdent(i, "padding-box") || r.IsIdent(i, "content-box") || r.IsIdent(i, "no-clip")))
        {
            i = r.SkipWs(r.Next(i));
            if (i >= r.To)
            {
                return true;
            }

            if (r.Kind(i) != CssTokenKind.Comma)
            {
                break;
            }

            i = r.SkipWs(r.Next(i));
        }

        return false;
    }

    private static string? Perspective(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value).Trim();
        return !r.IsEmpty && r.SkipWs(r.Next(r.From)) >= r.To
            && CssQuantity.TryParse(r, r.From, QuantityKinds.Number | QuantityKinds.NonNegative, null, out CssQuantity n, out _)
            ? n.Value.ToString("0.######", CultureInfo.InvariantCulture) + "px"
            : null;
    }

    private static string? Radius(ComponentValueList value)
    {
        ComponentValue first = default, second = default;
        int count = 0;
        foreach (ComponentValue v in value)
        {
            if (v.IsWhitespace)
            {
                continue;
            }

            if (v.Kind == ComponentValueKind.Token && v.Token.Kind == CssTokenKind.Delim)
            {
                return null;
            }

            if (count++ == 0)
            {
                first = v;
            }
            else
            {
                second = v;
            }
        }

        return count == 2 ? first.Raw.ToString() + " / " + second.Raw.ToString() : null;
    }

    private static string? BackgroundSize(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value).Trim();
        int last = -1;
        int inLayer = 0;
        for (int i = r.From; i < r.To; i = r.Next(i))
        {
            if (r.Kind(i) == CssTokenKind.Comma)
            {
                inLayer = 0;
            }
            else if (r.Kind(i) != CssTokenKind.Whitespace)
            {
                inLayer++;
                last = i;
            }
        }

        // Only a length or a percentage repeats; a keyword (auto, cover, contain) stands as written, and a bare number stays invalid.
        if (inLayer != 1 || r.Kind(last) == CssTokenKind.Ident || (r.Kind(last) == CssTokenKind.Number && r.Number(last) != 0))
        {
            return null;
        }

        return r.RawText() + " " + r.Sub(last, r.Next(last)).RawText();
    }

    private static string? MaskClip(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value).Trim();
        var result = new StringBuilder();
        bool changed = false;
        for (int i = r.From; i < r.To; i = r.Next(i))
        {
            string text = r.Sub(i, r.Next(i)).RawText();
            if (r.Kind(i) == CssTokenKind.Ident && (r.IsIdent(i, "content") || r.IsIdent(i, "padding") || r.IsIdent(i, "border")))
            {
                text = text.AsciiLower() + "-box";
                changed = true;
            }

            result.Append(text);
        }

        return changed ? result.ToString() : null;
    }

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
