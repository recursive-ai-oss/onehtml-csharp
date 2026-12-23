using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// What the computed styles of a rule set read of the media features other than through media queries: the viewport's size, by
/// viewport (and container) lengths, and the preferred color scheme, by elements whose <c>color-scheme</c> leaves the choice to it.
/// The tests read the tokens the cascade reads and may say yes too often, never too seldom: a value can only come by a viewport unit that
/// is written as one, or through a function that brings in text from elsewhere.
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
                size |= ReadsSize(d);
                scheme |= ReadsScheme(d);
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
            foreach (CssNode frame in entry.Node.Children)
            {
                foreach (CssNode d in frame.Declarations)
                {
                    found.SizeEverywhere |= ReadsSize(d);
                    found.SchemeEverywhere |= ReadsScheme(d);
                }
            }
        }

        foreach (RegisteredProperty p in db.PropertyRules.Values)
        {
            found.SizeEverywhere |= p.InitialValue is { } initial && ReadsSize(initial);
        }

        return found;
    }

    /// <summary>
    /// True when the value has a dimension with a viewport or container unit, or an <c>attr()</c> or <c>env()</c>, which can stand for one
    /// (an attribute or an environment variable holds any text, and <c>attr()</c> also takes a unit as an argument).
    /// </summary>
    public static bool ReadsSize(CssNode declaration) => ReadsSize(TokenRange.Of(declaration.Value));

    /// <summary>As <see cref="ReadsSize(CssNode)"/>, for a value or a condition held as text.</summary>
    public static bool ReadsSize(string text)
    {
        try
        {
            return ReadsSize(TokenRange.Parse(text));
        }
        catch (CssLimitExceededException)
        {
            return true;
        }
    }

    // Every token, those inside blocks and functions too.
    private static bool ReadsSize(TokenRange tokens)
    {
        for (int i = tokens.From; i < tokens.To; i++)
        {
            switch (tokens.Kind(i))
            {
                case CssTokenKind.Dimension:
                    if (CssUnits.TryParse(tokens.TokenAt(i).Value, out CssUnit unit) && (CssUnits.IsViewportRelative(unit) || CssUnits.IsContainerRelative(unit)))
                    {
                        return true;
                    }

                    break;
                case CssTokenKind.Function:
                    string name = tokens.TokenAt(i).Value;
                    if (name.Equals("attr", StringComparison.OrdinalIgnoreCase) || name.Equals("env", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }

                    break;
            }
        }

        return false;
    }

    /// <summary>
    /// True for a <c>color-scheme</c> declaration that names both schemes, or has any function (<c>var()</c>, <c>attr()</c>, <c>env()</c>,
    /// <c>if()</c>), which takes its value from elsewhere.
    /// </summary>
    public static bool ReadsScheme(CssNode declaration)
    {
        if (!declaration.Name.Equals("color-scheme", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        TokenRange tokens = TokenRange.Of(declaration.Value);
        bool light = false, dark = false;
        for (int i = tokens.From; i < tokens.To; i++)
        {
            if (tokens.Kind(i) == CssTokenKind.Function)
            {
                return true;
            }

            if (tokens.Kind(i) == CssTokenKind.Ident)
            {
                string word = tokens.TokenAt(i).Value;
                light |= word.Equals("light", StringComparison.OrdinalIgnoreCase);
                dark |= word.Equals("dark", StringComparison.OrdinalIgnoreCase);
            }
        }

        return light && dark;
    }
}
