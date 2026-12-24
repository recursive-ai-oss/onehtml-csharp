using System;
using System.Collections.Generic;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>How an <c>attr()</c> reads the attribute value (CSS Values 5 section 8.7, <c>&lt;attr-type&gt;</c>).</summary>
internal enum AttrTypeKind : byte
{
    /// <summary>No type given: the value is a string, and a missing attribute without a fallback gives the empty string.</summary>
    None,

    /// <summary><c>raw-string</c>: the value is a string; only a missing attribute fails.</summary>
    RawString,

    /// <summary><c>number</c>: the value, trimmed, is one number.</summary>
    Number,

    /// <summary>A unit keyword (<c>px</c>, <c>em</c>, <c>%</c>, ...): a number given that unit.</summary>
    Unit,

    /// <summary><c>type(&lt;syntax&gt;)</c>.</summary>
    Syntax,
}

/// <summary>The parsed first argument of an <c>attr()</c>: <c>&lt;attr-name&gt; &lt;attr-type&gt;?</c>.</summary>
internal readonly record struct AttrSpec(string Name, AttrTypeKind Type, string? Unit, string? Syntax, bool Namespaced = false);

/// <summary>
/// The parts of <c>attr()</c> (CSS Values 5 section 8.7) that do not depend on where it is substituted: reading its arguments and turning one
/// attribute value into the text that replaces the function. The cascade, the custom property resolver and container style queries share it.
/// Nothing here recurses on input depth.
/// </summary>
internal static class AttrFunction
{
    /// <summary>True when the value contains an <c>attr()</c> at any depth.</summary>
    public static bool ContainsAttr(ComponentValueList value)
    {
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "attr"))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether an <c>attr()</c> is well formed at parse time: <c>attr( &lt;declaration-value&gt; , &lt;declaration-value&gt;? )</c>. The first argument is not empty,
    /// and neither argument holds a bad token, a semicolon or a top-level <c>!</c>. What the arguments mean is decided at computed-value time.
    /// </summary>
    /// <param name="args">The tokens between the parentheses.</param>
    /// <param name="references">The indices of the <c>var()</c> and <c>env()</c> functions of a range that holds <paramref name="args"/>, in order.</param>
    public static bool IsValidSyntax(TokenRange args, int[] references)
    {
        Split(args, out TokenRange first, out int fbFrom, out _);
        if (first.Trim().IsEmpty)
        {
            return false;
        }

        for (int i = args.From; i < args.To; i = args.Next(i))
        {
            VarSubstitution.SyntaxSteps++;
            CssTokenKind k = args.Kind(i);
            if (k is CssTokenKind.BadString or CssTokenKind.BadUrl or CssTokenKind.Semicolon || args.IsDelim(i, '!'))
            {
                return false;
            }
        }

        // With nothing in the first argument that a var() could still change, it must read as <attr-name> <attr-type>? now, and a type() must hold a syntax.
        if (!VarSubstitution.AnyIn(references, first.From, first.To))
        {
            if (!TryParseSpec(first, out AttrSpec spec) || (spec.Type == AttrTypeKind.Syntax && !RegisteredProperty.IsAttrSyntax(spec.Syntax!)))
            {
                return false;
            }
        }

        _ = fbFrom;
        return true;
    }

    /// <summary>Splits the arguments at the first top-level comma. <paramref name="fallbackFrom"/> is -1 when there is no comma (a trailing comma gives an empty fallback).</summary>
    /// <param name="args">The tokens between the parentheses.</param>
    /// <param name="first">The first argument.</param>
    /// <param name="fallbackFrom">First token of the fallback, or -1.</param>
    /// <param name="fallbackTo">Index past the last token of the fallback.</param>
    public static void Split(TokenRange args, out TokenRange first, out int fallbackFrom, out int fallbackTo)
    {
        for (int i = args.From; i < args.To; i = args.Next(i))
        {
            if (args.Kind(i) == CssTokenKind.Comma)
            {
                first = args.Sub(args.From, i);
                fallbackFrom = Math.Min(args.SkipWs(i + 1), args.To);
                fallbackTo = args.To;
                return;
            }
        }

        first = args;
        fallbackFrom = -1;
        fallbackTo = -1;
    }

    /// <summary>Reads <c>&lt;attr-name&gt; &lt;attr-type&gt;?</c>; false when the argument is not that (the function then takes its fallback).</summary>
    /// <param name="first">The first argument, after any <c>var()</c> in it has been substituted.</param>
    /// <param name="spec">The result.</param>
    public static bool TryParseSpec(TokenRange first, out AttrSpec spec)
    {
        spec = default;
        TokenRange r = first.Trim();
        int i = r.From;
        if (i >= r.To)
        {
            return false;
        }

        // <attr-name> = [ <ident-token>? '|' ]? <ident-token>, with no whitespace inside; there is no wildcard prefix. A namespace prefix is resolved by the
        // style sheet's @namespace rules, which a computed-value substitution cannot see, so an attribute named with a prefix is not found (the
        // function takes its fallback). "|name" names the null namespace, which is what a plain name means.
        string name;
        bool namespaced = false;
        if (r.Kind(i) == CssTokenKind.Ident)
        {
            name = r.IdentString(i);
            i++;
            if (i < r.To && r.IsDelim(i, '|'))
            {
                if (i + 1 >= r.To || r.Kind(i + 1) != CssTokenKind.Ident)
                {
                    return false;
                }

                name = r.IdentString(i + 1);
                namespaced = true;
                i += 2;
            }
        }
        else if (r.IsDelim(i, '|') && i + 1 < r.To && r.Kind(i + 1) == CssTokenKind.Ident)
        {
            name = r.IdentString(i + 1);
            i += 2;
        }
        else
        {
            return false;
        }

        i = r.SkipWs(i);
        if (i >= r.To)
        {
            spec = new AttrSpec(name, AttrTypeKind.None, null, null, namespaced);
            return true;
        }

        int end = r.Next(i);
        if (r.SkipWs(end) < r.To)
        {
            return false;
        }

        if (r.IsFunction(i, "type"))
        {
            TokenRange syntax = r.Inner(i).Trim();
            if (syntax.IsEmpty)
            {
                return false;
            }

            spec = new AttrSpec(name, AttrTypeKind.Syntax, null, syntax.RawText(), namespaced);
            return true;
        }

        if (r.Kind(i) == CssTokenKind.Ident)
        {
            string t = r.IdentString(i);
            if (t.Equals("raw-string", StringComparison.OrdinalIgnoreCase))
            {
                spec = new AttrSpec(name, AttrTypeKind.RawString, null, null, namespaced);
                return true;
            }

            if (t.Equals("number", StringComparison.OrdinalIgnoreCase))
            {
                spec = new AttrSpec(name, AttrTypeKind.Number, null, null, namespaced);
                return true;
            }

            // Any other identifier is a unit name; one that is not a known unit fails when the value is read (CSS Values 5: it "triggers fallback").
            spec = new AttrSpec(name, AttrTypeKind.Unit, t, null, namespaced);
            return true;
        }

        if (r.IsDelim(i, '%'))
        {
            spec = new AttrSpec(name, AttrTypeKind.Unit, "%", null, namespaced);
            return true;
        }

        return false;
    }

    /// <summary>
    /// The text an attribute value stands for under a type that needs no further substitution: a string, a number or a number with a unit. Null means the
    /// value does not parse, so the function takes its fallback. A <see cref="AttrTypeKind.Syntax"/> type is not handled here.
    /// </summary>
    /// <param name="spec">The parsed arguments.</param>
    /// <param name="value">The attribute's value.</param>
    public static string? Literal(in AttrSpec spec, string value)
    {
        switch (spec.Type)
        {
            case AttrTypeKind.None:
            case AttrTypeKind.RawString:
                return Quote(value);
            case AttrTypeKind.Number:
                return NumberText(value);
            case AttrTypeKind.Unit:
            {
                // The unit is applied to a number, so an attribute that already has one ("3em") does not parse.
                CssUnit unit = CssUnit.None;
                if (spec.Unit != "%" && !CssUnits.TryParse(spec.Unit, out unit))
                {
                    return null;
                }

                string? n = NumberText(value);
                return n is null ? null : n + (spec.Unit == "%" ? "%" : CssUnits.GetName(unit));
            }

            default:
                return null;
        }
    }

    // One number token, nothing else, after trimming the CSS white space.
    private static string? NumberText(string value)
    {
        string t = value.Trim(' ', '\t', '\n', '\r', '\f');
        if (t.Length == 0 || t.Length > 64)
        {
            return null;
        }

        CssTree tree;
        try
        {
            tree = CssTree.ParseComponentValueList(t);
        }
        catch (CssLimitExceededException)
        {
            return null;
        }

        TokenRange r = TokenRange.Of(tree.Values).Trim();
        return !r.IsEmpty && r.Next(r.From) == r.To && r.Kind(r.From) == CssTokenKind.Number ? r.RawText() : null;
    }

    /// <summary>The text with every known unit written in lower case, as a value parsed against a syntax is written (<c>3EM</c> is <c>3em</c>).</summary>
    /// <param name="text">A value that matched a syntax.</param>
    public static string NormalizeUnits(string text)
    {
        CssTree tree;
        try
        {
            tree = CssTree.ParseComponentValueList(text);
        }
        catch (CssLimitExceededException)
        {
            return text;
        }

        TokenRange r = TokenRange.Of(tree.Values);
        StringBuilder? sb = null;
        int copied = 0;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) != CssTokenKind.Dimension || !r.TryUnit(i, out CssUnit unit))
            {
                continue;
            }

            string name = CssUnits.GetName(unit);
            int start = tree.Tokens[i].Aux;
            int end = tree.Tokens[i].End;
            if (string.Equals(text.Substring(start, end - start), name, StringComparison.Ordinal))
            {
                continue;
            }

            sb ??= new StringBuilder(text.Length);
            sb.Append(text, copied, start - copied).Append(name);
            copied = end;
        }

        return sb is null ? text : sb.Append(text, copied, text.Length - copied).ToString();
    }

    /// <summary>The CSS string token for a value: quotes and backslashes escaped, control characters and line breaks written as hex escapes.</summary>
    /// <param name="value">The text.</param>
    public static string Quote(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char c in value)
        {
            if (c is '"' or '\\')
            {
                sb.Append('\\').Append(c);
            }
            else if (c < ' ' || c == '\u007f')
            {
                sb.Append('\\').Append(((int)c).ToString("x", System.Globalization.CultureInfo.InvariantCulture)).Append(' ');
            }
            else
            {
                sb.Append(c);
            }
        }

        return sb.Append('"').ToString();
    }

    /// <summary>
    /// The attribute names an <c>attr()</c> in the value reads, for sharing styles between elements that read the same attribute values. False when the
    /// names cannot be told from the tokens alone (a <c>var()</c> in the name argument, an unreadable argument): the function may then read any attribute.
    /// </summary>
    /// <param name="value">A declaration's value.</param>
    /// <param name="names">The names, in the order they appear.</param>
    /// <param name="syntaxOnly">Only the functions with a <c>type()</c>, the ones that substitute inside the attribute's value.</param>
    public static bool TryStaticNames(ComponentValueList value, List<string> names, bool syntaxOnly = false)
    {
        TokenRange r = TokenRange.Of(value);
        for (int i = r.From; i < r.To; i++)
        {
            if (!r.IsFunction(i, "attr"))
            {
                continue;
            }

            Split(r.Inner(i), out TokenRange first, out _, out _);
            if (!TryParseSpec(first, out AttrSpec spec))
            {
                return false;
            }

            if (!spec.Namespaced && (!syntaxOnly || spec.Type == AttrTypeKind.Syntax))
            {
                names.Add(spec.Name);
            }
        }

        return true;
    }

    /// <summary>
    /// Evaluates one <c>attr()</c> against an element without substituting inside the attribute's value or the fallback: the text that replaces it, or the
    /// fallback text, or null for guaranteed-invalid. The container style query reads it through this.
    /// </summary>
    /// <param name="args">The tokens between the parentheses.</param>
    /// <param name="getAttribute">The element's attribute by name, or null when it has none.</param>
    public static string? EvaluateFlat(TokenRange args, Func<string, string?> getAttribute)
    {
        Split(args, out TokenRange first, out int fbFrom, out int fbTo);
        string? fallback = fbFrom < 0 ? null : args.Sub(fbFrom, fbTo).Trim().RawText();
        string? text = null;
        bool typed = false;
        if (TryParseSpec(first, out AttrSpec spec))
        {
            typed = spec.Type != AttrTypeKind.None;
            if (!spec.Namespaced && getAttribute(spec.Name) is { } value)
            {
                text = spec.Type == AttrTypeKind.Syntax ? (RegisteredProperty.MatchesSyntax(spec.Syntax!, value) ? value.Trim(' ', '\t', '\n', '\r', '\f') : null) : Literal(in spec, value);
            }
        }

        return text ?? fallback ?? (typed ? null : "\"\"");
    }
}
