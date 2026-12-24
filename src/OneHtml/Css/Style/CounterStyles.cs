using System;
using System.Collections.Generic;
using System.Linq;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// One descriptor of a <c>@counter-style</c> rule that parsed (CSS Counter Styles 3 section 3). A descriptor that is unknown, repeated and then
/// overridden, or whose value does not match its grammar is not here (section 3: it is ignored in its entirety and does not invalidate the rule).
/// </summary>
public sealed class CounterStyleDescriptor
{
    internal CounterStyleDescriptor(string name, string value, ComponentValueList components)
    {
        Name = name;
        Value = value;
        Components = components;
    }

    /// <summary>The descriptor name, lower case: <c>system</c>, <c>negative</c>, <c>prefix</c>, <c>suffix</c>, <c>range</c>, <c>pad</c>, <c>fallback</c>, <c>symbols</c>, <c>additive-symbols</c> or <c>speak-as</c>.</summary>
    public string Name { get; }

    /// <summary>
    /// The value in the form a CSSOM serialization gives it: single spaces between components, <c>, </c> between list entries, keywords in lower
    /// case, <c>pad</c> and <c>additive-symbols</c> with the integer first, an unquoted <c>url()</c> quoted. Integers written as math functions stay as written.
    /// </summary>
    public string Value { get; }

    /// <summary>The value as written in the style sheet, as component values (comments and the whitespace around it excluded).</summary>
    public ComponentValueList Components { get; }

    /// <inheritdoc />
    public override string ToString() => Name + ": " + Value;
}

/// <summary>
/// A <c>@counter-style</c> rule that defines a counter style (CSS Counter Styles 3 section 3), as the cascade sees it. Of several rules with one name only
/// one wins, by origin, then layer, then source order, and it replaces the others entirely (rules cascade atomically). A rule takes part only when its
/// name is valid (a custom identifier other than <c>none</c>, <c>decimal</c> and the predefined symbolic styles, any ASCII case) and its descriptors
/// give a counter style: the <c>symbols</c> or <c>additive-symbols</c> the <c>system</c> needs, with the minimum number of entries, and none of them for
/// <c>extends</c>. The rule is then listed with its descriptors; the library does not build the counter's representation.
/// </summary>
public sealed class CounterStyleRule
{
    private readonly RuleDatabase _db;
    private readonly CounterStyleEntry _entry;

    internal CounterStyleRule(RuleDatabase db, CounterStyleEntry entry)
    {
        _db = db;
        _entry = entry;
    }

    internal CounterStyleEntry Entry => _entry;

    /// <summary>The counter style's name, case-sensitive.</summary>
    public string Name => _entry.Name;

    /// <summary>The origin of the sheet that holds the rule.</summary>
    public StyleOrigin Origin => _entry.Origin;

    /// <summary>The cascade layer the rule is in, <c>a.b</c>; empty when unlayered.</summary>
    public string LayerPath => _db.Layers.PathOf(_entry.Layer);

    /// <summary>The rule in its style sheet.</summary>
    public CssNode Node => _entry.Node;

    /// <summary>The sheet's <c>style</c> or <c>link</c> element; the null node for user sheets and imports.</summary>
    public Node Owner => _entry.Owner;

    /// <summary>The URL of the sheet, or null for <c>style</c> text.</summary>
    public string? Url => _entry.Url;

    /// <summary>True when the rule is in a shadow tree's style sheet (see <see cref="DocumentStyles.GetCounterStyleRules"/>).</summary>
    public bool IsInShadowTree => _entry.ScopeRoot >= 0;

    /// <summary>The descriptors that parsed, one per name (the last valid declaration of each), in the order <c>system</c>, <c>negative</c>, <c>prefix</c>, <c>suffix</c>, <c>range</c>, <c>pad</c>, <c>fallback</c>, <c>symbols</c>, <c>additive-symbols</c>, <c>speak-as</c>.</summary>
    public IReadOnlyList<CounterStyleDescriptor> Descriptors => _entry.Descriptors;

    /// <summary>The descriptor called <paramref name="name"/> (ASCII case-insensitive), or null when the rule does not specify it (then its initial value applies).</summary>
    /// <param name="name">A descriptor name.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is null.</exception>
    public CounterStyleDescriptor? GetDescriptor(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (CounterStyleDescriptor d in _entry.Descriptors)
        {
            if (string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return d;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public override string ToString() => Name;
}

internal sealed class CounterStyleEntry
{
    public string Name = string.Empty;
    public StyleOrigin Origin;
    public int Layer;
    public int Order;
    public CssNode Node;
    public Node Owner;
    public string? Url;
    public int ScopeRoot = -1;
    public CounterStyleDescriptor[] Descriptors = [];

    /// <summary>The entry as another gather of the same sheet lists it.</summary>
    public CounterStyleEntry At(int order, Node owner)
    {
        var copy = (CounterStyleEntry)MemberwiseClone();
        copy.Order = order;
        copy.Owner = owner;
        return copy;
    }
}

/// <summary>Reads the name and descriptors of a <c>@counter-style</c> rule (CSS Counter Styles 3 sections 2.1 and 3).</summary>
internal static class CounterStyleParser
{
    private static readonly string[] Order = ["system", "negative", "prefix", "suffix", "range", "pad", "fallback", "symbols", "additive-symbols", "speak-as"];

    /// <summary>The counter-style name in the prelude, or null when the prelude is not one valid name that a rule may define.</summary>
    public static string? ParseName(TokenRange prelude)
    {
        TokenRange p = prelude.Trim();
        if (p.IsEmpty || p.Next(p.From) != p.To || !IsStyleName(p, p.From))
        {
            return null;
        }

        string name = p.IdentString(p.From);

        // Section 2: decimal and the predefined symbolic styles cannot be redefined.
        return name.AsciiLower() is "decimal" or "disc" or "circle" or "square" or "disclosure-open" or "disclosure-closed" ? null : name;
    }

    /// <summary>A <c>&lt;counter-style-name&gt;</c> (section 2.1): a custom identifier other than <c>none</c>.</summary>
    private static bool IsStyleName(TokenRange r, int i) => AnimationGrammar.IsCustomIdent(r, i) && !r.IsIdent(i, "none");

    /// <summary>Parses the descriptors of the rule and applies the rules for whether it defines a counter style; null when it does not.</summary>
    public static CounterStyleDescriptor[]? ParseDescriptors(CssNode rule)
    {
        var byName = new Dictionary<string, CounterStyleDescriptor>(StringComparer.Ordinal);
        foreach (CssNode d in rule.Declarations)
        {
            string lower = d.Name.AsciiLower();
            if (d.IsImportant || d.IsCustomProperty || Array.IndexOf(Order, lower) < 0)
            {
                continue;
            }

            TokenRange v = TokenRange.Of(d.Value).Trim();
            string? text = lower switch
            {
                "system" => SystemValue(v),
                "negative" => Symbols(v, 1, 2),
                "prefix" or "suffix" => Symbols(v, 1, 1),
                "range" => Range(v),
                "pad" => Pad(v),
                "fallback" or "speak-as" => NameOrKeyword(v, lower == "speak-as"),
                "symbols" => Symbols(v, 1, int.MaxValue),
                _ => AdditiveSymbols(v),
            };
            if (text is not null)
            {
                // The last valid value of a descriptor wins (section 3).
                byName[lower] = new CounterStyleDescriptor(lower, text, d.Value);
            }
        }

        string system = byName.TryGetValue("system", out CounterStyleDescriptor? sd) ? sd.Value : "symbolic";
        int symbolCount = byName.TryGetValue("symbols", out CounterStyleDescriptor? sym) ? CountSymbols(sym) : 0;
        bool additive = byName.ContainsKey("additive-symbols");
        bool defines = system switch
        {
            "additive" => additive,
            "numeric" or "alphabetic" => symbolCount >= 2,
            _ when system.StartsWith("extends", StringComparison.Ordinal) => symbolCount == 0 && !additive,
            _ => symbolCount >= 1,
        };
        if (!defines)
        {
            return null;
        }

        return [.. Order.Where(byName.ContainsKey).Select(n => byName[n])];
    }

    private static int CountSymbols(CounterStyleDescriptor d)
    {
        TokenRange r = TokenRange.Of(d.Components).Trim();
        int n = 0;
        for (int i = r.SkipWs(r.From); i < r.To; i = r.SkipWs(r.Next(i)))
        {
            n++;
        }

        return n;
    }

    // The components of a range at the top level, whitespace removed: their start indices.
    private static List<int> Words(TokenRange r, int from, int to)
    {
        var l = new List<int>();
        for (int i = r.SkipWs(from); i < to; i = r.SkipWs(r.Next(i)))
        {
            l.Add(i);
        }

        return l;
    }

    // <symbol> = <string> | <image> | <custom-ident>; returns its serialization, or null.
    private static string? Symbol(TokenRange r, int i)
    {
        switch (r.Kind(i))
        {
            case CssTokenKind.QuotedString:
                return CssSerializer.SerializeString(r.StringValue(i));
            case CssTokenKind.Ident:
                return AnimationGrammar.IsCustomIdent(r, i) ? CssSerializer.SerializeIdentifier(r.IdentString(i)) : null;
            case CssTokenKind.Url:
                return "url(" + CssSerializer.SerializeString(r.StringValue(i)) + ")";
            case CssTokenKind.Function:
            {
                // An <image>: url(), image(), image-set(), cross-fade(), element(), paint() or a gradient.
                string fn = r.IdentString(i).AsciiLower();
                bool image = fn is "url" or "src" or "image" or "image-set" or "-webkit-image-set" or "cross-fade" or "-webkit-cross-fade" or "element" or "paint"
                    || fn.EndsWith("gradient", StringComparison.Ordinal);
                if (!image || r.Close(i) >= r.To)
                {
                    return null;
                }

                return r.Sub(i, r.Close(i) + 1).RawText();
            }

            default:
                return null;
        }
    }

    private static string? Symbols(TokenRange r, int min, int max)
    {
        List<int> w = Words(r, r.From, r.To);
        if (w.Count < min || w.Count > max)
        {
            return null;
        }

        var parts = new List<string>(w.Count);
        foreach (int i in w)
        {
            if (Symbol(r, i) is not { } s)
            {
                return null;
            }

            parts.Add(s);
        }

        return string.Join(' ', parts);
    }

    // <integer [0,inf]>: a literal that is not negative, or a math function (kept as written; its value is known only when it is evaluated).
    private static bool NonNegativeInteger(TokenRange r, int i, out string text, out long value, out bool literal)
    {
        text = string.Empty;
        value = 0;
        literal = false;
        if (r.Kind(i) == CssTokenKind.Number && r.IsInteger(i))
        {
            double n = r.Number(i);
            if (n < 0)
            {
                return false;
            }

            value = n >= long.MaxValue ? long.MaxValue : (long)n;
            text = ((long)Math.Min(n, 9e18)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            literal = true;
            return true;
        }

        if (IsMathFunction(r, i))
        {
            text = r.Sub(i, r.Close(i) + 1).RawText();
            return true;
        }

        return false;
    }

    private static bool IsMathFunction(TokenRange r, int i) =>
        r.Kind(i) == CssTokenKind.Function && r.Close(i) < r.To
        && r.IdentString(i).AsciiLower() is "calc" or "min" or "max" or "clamp" or "round" or "mod" or "rem" or "abs" or "sign" or "sin" or "cos" or "tan" or "asin" or "acos" or "atan" or "atan2" or "pow" or "sqrt" or "hypot" or "log" or "exp";

    private static string? SystemValue(TokenRange r)
    {
        List<int> w = Words(r, r.From, r.To);
        if (w.Count is 0 or > 2 || r.Kind(w[0]) != CssTokenKind.Ident)
        {
            return null;
        }

        string kw = r.IdentString(w[0]).AsciiLower();
        switch (kw)
        {
            case "cyclic" or "numeric" or "alphabetic" or "symbolic" or "additive":
                return w.Count == 1 ? kw : null;
            case "fixed":
            {
                if (w.Count == 1)
                {
                    return kw;
                }

                // fixed <integer>?: the first symbol's value; any integer, including a negative one or a math function.
                if (r.Kind(w[1]) == CssTokenKind.Number && r.IsInteger(w[1]))
                {
                    return "fixed " + ((long)r.Number(w[1])).ToString(System.Globalization.CultureInfo.InvariantCulture);
                }

                return IsMathFunction(r, w[1]) ? "fixed " + r.Sub(w[1], r.Close(w[1]) + 1).RawText() : null;
            }

            case "extends":
                return w.Count == 2 && IsStyleName(r, w[1]) ? "extends " + CssSerializer.SerializeIdentifier(r.IdentString(w[1])) : null;
            default:
                return null;
        }
    }

    private static string? NameOrKeyword(TokenRange r, bool speakAs)
    {
        List<int> w = Words(r, r.From, r.To);
        if (w.Count != 1 || !IsStyleName(r, w[0]))
        {
            return null;
        }

        string id = r.IdentString(w[0]);
        if (speakAs && id.AsciiLower() is { } kw && kw is "auto" or "bullets" or "numbers" or "words" or "spell-out")
        {
            return kw;
        }

        return CssSerializer.SerializeIdentifier(id);
    }

    private static string? Pad(TokenRange r)
    {
        List<int> w = Words(r, r.From, r.To);
        if (w.Count != 2)
        {
            return null;
        }

        for (int k = 0; k < 2; k++)
        {
            if (NonNegativeInteger(r, w[k], out string n, out _, out _) && Symbol(r, w[1 - k]) is { } s)
            {
                return n + " " + s;
            }
        }

        return null;
    }

    private static string? AdditiveSymbols(TokenRange r)
    {
        var tuples = new List<string>();
        long previous = long.MaxValue;
        bool first = true;
        int start = r.From;
        for (int i = r.From; i <= r.To;)
        {
            if (i < r.To && r.Kind(i) != CssTokenKind.Comma)
            {
                i = r.Next(i);
                continue;
            }

            List<int> w = Words(r, start, i);
            if (w.Count != 2)
            {
                return null;
            }

            string? tuple = null;
            for (int k = 0; k < 2 && tuple is null; k++)
            {
                if (NonNegativeInteger(r, w[k], out string n, out long value, out bool literal) && Symbol(r, w[1 - k]) is { } s)
                {
                    // Weights must strictly descend (section 3.8); that can only be told for literals.
                    if (literal)
                    {
                        if (!first && value >= previous)
                        {
                            return null;
                        }

                        previous = value;
                        first = false;
                    }

                    tuple = n + " " + s;
                }
            }

            if (tuple is null)
            {
                return null;
            }

            tuples.Add(tuple);
            i++;
            start = i;
            if (i > r.To)
            {
                break;
            }
        }

        return tuples.Count == 0 ? null : string.Join(", ", tuples);
    }

    // [ [ <integer> | infinite ]{2} ]# | auto
    private static string? Range(TokenRange r)
    {
        List<int> auto = Words(r, r.From, r.To);
        if (auto.Count == 1 && r.IsIdent(auto[0], "auto"))
        {
            return "auto";
        }

        var entries = new List<string>();
        int start = r.From;
        for (int i = r.From; i <= r.To;)
        {
            if (i < r.To && r.Kind(i) != CssTokenKind.Comma)
            {
                i = r.Next(i);
                continue;
            }

            List<int> w = Words(r, start, i);
            if (w.Count != 2 || !Bound(r, w[0], out string lo, out double lov, true) || !Bound(r, w[1], out string hi, out double hiv, false) || lov > hiv)
            {
                return null;
            }

            entries.Add(lo + " " + hi);
            i++;
            start = i;
            if (i > r.To)
            {
                break;
            }
        }

        return entries.Count == 0 ? null : string.Join(", ", entries);
    }

    // The value of a bound for the comparison: infinity by position, NaN for a math function (never compared as an error).
    private static bool Bound(TokenRange r, int i, out string text, out double value, bool lower)
    {
        text = string.Empty;
        value = 0;
        if (r.Kind(i) == CssTokenKind.Ident && r.IsIdent(i, "infinite"))
        {
            text = "infinite";
            value = lower ? double.NegativeInfinity : double.PositiveInfinity;
            return true;
        }

        if (r.Kind(i) == CssTokenKind.Number && r.IsInteger(i))
        {
            value = r.Number(i);
            text = ((long)value).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return true;
        }

        if (IsMathFunction(r, i))
        {
            text = r.Sub(i, r.Close(i) + 1).RawText();
            value = lower ? double.NegativeInfinity : double.PositiveInfinity;
            return true;
        }

        return false;
    }
}
