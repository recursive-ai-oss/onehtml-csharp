using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// What the computed styles of a rule set read of the media features other than through media queries: the viewport's size, by
/// viewport (and container) lengths, and the preferred color scheme, by elements whose <c>color-scheme</c> leaves the choice to it.
/// The tests are of the written text and may say yes too often, never too seldom.
/// </summary>
internal sealed class MediaDependencies
{
    private MediaDependencies()
    {
    }

    /// <summary>The element rules with a declaration (or a container condition) that reads the viewport's size.</summary>
    public List<StyleRule> SizeRules { get; } = [];

    /// <summary>The element rules whose <c>color-scheme</c> declaration reads the preference.</summary>
    public List<StyleRule> SchemeRules { get; } = [];

    /// <summary>Something beyond the elements a rule of <see cref="SizeRules"/> matches reads the size: a keyframe, a registered initial value, a shadow-tree rule.</summary>
    public bool SizeEverywhere { get; private set; }

    /// <summary>As <see cref="SizeEverywhere"/>, for the preferred color scheme.</summary>
    public bool SchemeEverywhere { get; private set; }

    public static MediaDependencies Of(RuleDatabase db)
    {
        var found = new MediaDependencies();
        foreach (StyleRule r in db.Rules)
        {
            bool size = false, scheme = false;
            foreach (CssNode d in r.DeclNodes)
            {
                size |= ReadsSize(d.Raw);
                scheme |= ReadsScheme(d.Raw);
            }

            for (ContainerCondition? c = r.Container; c is not null; c = c.Outer)
            {
                size |= ReadsSize(c.Text);
            }

            if (!size && !scheme)
            {
                continue;
            }

            // What :host, ::slotted() and ::part() reach is not found by matching the selector against an element alone.
            foreach (ComplexSelector s in r.Selectors!.Items)
            {
                bool scoped = s.HasHostForm;
                foreach (Compound k in s.Compounds)
                {
                    scoped |= k.Slotted is not null || k.Part is not null;
                }

                found.SizeEverywhere |= scoped && size;
                found.SchemeEverywhere |= scoped && scheme;
            }

            if (size)
            {
                found.SizeRules.Add(r);
            }

            if (scheme)
            {
                found.SchemeRules.Add(r);
            }
        }

        foreach (KeyframeEntry entry in db.KeyframeEntries)
        {
            found.SizeEverywhere |= ReadsSize(entry.Node.Raw);
            found.SchemeEverywhere |= ReadsScheme(entry.Node.Raw);
        }

        foreach (RegisteredProperty p in db.PropertyRules.Values)
        {
            found.SizeEverywhere |= p.InitialValue is { } initial && ReadsSize(initial);
        }

        return found;
    }

    /// <summary>
    /// True when the text has a number with a viewport or container unit, an <c>attr()</c> that names a type (the attribute may then
    /// hold such a length), or an escape outside a string, which could spell either.
    /// </summary>
    public static bool ReadsSize(ReadOnlySpan<char> css)
    {
        for (int i = 0; i < css.Length; i++)
        {
            char c = css[i];
            if (c is '"' or '\'')
            {
                for (i++; i < css.Length && css[i] != c; i++)
                {
                    if (css[i] == '\\')
                    {
                        i++;
                    }
                }
            }
            else if (c == '/' && i + 1 < css.Length && css[i + 1] == '*')
            {
                int end = css[(i + 2)..].IndexOf("*/", StringComparison.Ordinal);
                i = end < 0 ? css.Length : i + end + 3;
            }
            else if (c == '\\')
            {
                return true;
            }
            else if (char.IsAsciiDigit(c))
            {
                int from = i + 1;
                while (from < css.Length && char.IsAsciiDigit(css[from]))
                {
                    from++;
                }

                int to = from;
                while (to < css.Length && char.IsAsciiLetter(css[to]))
                {
                    to++;
                }

                if (IsSizeUnit(css[from..to]))
                {
                    return true;
                }

                i = to - 1;
            }
        }

        return css.Contains("attr(", StringComparison.OrdinalIgnoreCase) && css.Contains("type(", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True for a <c>color-scheme</c> declaration that names both schemes or takes its value from elsewhere, and for any escape, which could spell one.</summary>
    public static bool ReadsScheme(ReadOnlySpan<char> declarations) =>
        declarations.Contains('\\')
        || (declarations.Contains("color-scheme", StringComparison.OrdinalIgnoreCase)
            && (declarations.Contains("var(", StringComparison.OrdinalIgnoreCase)
                || (declarations.Contains("light", StringComparison.OrdinalIgnoreCase) && declarations.Contains("dark", StringComparison.OrdinalIgnoreCase))));

    private static bool IsSizeUnit(ReadOnlySpan<char> unit)
    {
        if (unit.Length is >= 3 and <= 5 && (unit[0] | 0x20) == 'c' && (unit[1] | 0x20) == 'q')
        {
            unit = unit[2..];
        }
        else
        {
            if (unit.Length > 2 && (unit[0] | 0x20) is 's' or 'l' or 'd')
            {
                unit = unit[1..];
            }

            if (unit.Length < 2 || (unit[0] | 0x20) != 'v')
            {
                return false;
            }

            unit = unit[1..];
        }

        return unit.Length switch
        {
            1 => (unit[0] | 0x20) is 'w' or 'h' or 'i' or 'b',
            3 => unit.Equals("min", StringComparison.OrdinalIgnoreCase) || unit.Equals("max", StringComparison.OrdinalIgnoreCase),
            _ => false,
        };
    }
}
