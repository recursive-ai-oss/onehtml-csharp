using System;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Which custom properties a declared value reads through <c>var()</c>, found once per value and remembered: the allocation-free override path asks it
/// for every declaration of every element it visits, every frame.
/// </summary>
internal sealed class VarShape
{
    public static readonly VarShape None = new([], null);

    private VarShape(string[] names, string? soleName)
    {
        Names = names;
        SoleName = soleName;
    }

    /// <summary>The distinct names the value reads, at any depth, in order of first use (fallbacks included).</summary>
    public string[] Names { get; }

    /// <summary>The name when the whole value is a single <c>var(--name)</c> or <c>var(--name, fallback)</c>, else null.</summary>
    public string? SoleName { get; }

    public bool UsesVar => Names.Length > 0;

    public bool Reads(string name)
    {
        foreach (string n in Names)
        {
            if (string.Equals(n, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The shape of a cascaded value. For a value that waits on a shorthand's substitution the shape of the whole shorthand declaration.</summary>
    public static VarShape Of(StyleValue value)
    {
        // Kept on the value itself: a side table keyed by the value allocates on every lookup.
        if (value.Shape is { } known)
        {
            return known;
        }

        ComponentValueList tokens = value.Declaration is { ShorthandName: not null } d ? d.FullValue : value.Tokens;
        VarShape made = Analyze(tokens);
        return Interlocked.CompareExchange(ref value.Shape, made, null) ?? made;
    }

    internal static VarShape Analyze(ComponentValueList tokens)
    {
        TokenRange r = TokenRange.Of(tokens).Trim();
        List<string>? names = null;
        HashSet<string>? seen = null;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "var") && VarSubstitution.TryReferenceName(r, i, out string? name, out _, out _) && name is not null)
            {
                names ??= [];
                seen ??= new(StringComparer.Ordinal);
                if (seen.Add(name))
                {
                    names.Add(name);
                }
            }
        }

        if (names is null)
        {
            return None;
        }

        string? sole = null;
        if (!r.IsEmpty && r.IsFunction(r.From, "var") && r.Next(r.From) == r.To && VarSubstitution.TryReferenceName(r, r.From, out string? first, out _, out _))
        {
            sole = first;
        }

        return new VarShape([.. names], sole);
    }
}
