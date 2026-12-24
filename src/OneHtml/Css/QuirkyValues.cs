using System;
using System.Collections.Frozen;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The two quirks of CSS parsing in quirks mode: unitless lengths (CSS Values 4 appendix C) and hashless hex colours
/// (CSS Color 4 appendix B). A declaration of a property that has a quirk is rewritten to the value it stands for
/// (<c>3</c> to <c>3px</c>, <c>ff0000</c> to <c>#ff0000</c>) before it is validated, so that everything after sees an
/// ordinary value; the source tree keeps the text as written.
/// </summary>
internal static class QuirkyValues
{
    // The properties of appendix C, and `mask-position` under both its names, which Chrome 156 treats like `background-position`.
    private static readonly FrozenSet<string> Lengths = new[]
    {
        "background-position", "border-bottom-width", "border-left-width", "border-right-width", "border-spacing", "border-top-width",
        "border-width", "bottom", "clip", "font-size", "height", "left", "letter-spacing", "margin", "margin-bottom", "margin-left",
        "margin-right", "margin-top", "mask-position", "-webkit-mask-position", "max-height", "max-width", "min-height", "min-width",
        "padding", "padding-bottom", "padding-left", "padding-right", "padding-top", "right", "text-indent", "top", "vertical-align",
        "width", "word-spacing",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FrozenSet<string> Colors = new[]
    {
        "background-color", "border-bottom-color", "border-color", "border-left-color", "border-right-color", "border-top-color", "color",
    }.ToFrozenSet(StringComparer.Ordinal);

    // The other properties the web-platform-tests name as taking no quirky length; none of them has a use for a bare number either.
    // (Their `column-span` is not here: CSS Multi-column 2 gives it an integer form.)
    private static readonly FrozenSet<string> OtherLengths = new[]
    {
        "background-position-x", "background-position-y", "block-size", "border-bottom-left-radius", "border-bottom-right-radius",
        "border-top-left-radius", "border-top-right-radius", "column-gap", "column-rule-width", "column-width", "flex-basis",
        "grid-auto-columns", "grid-auto-rows", "grid-template-columns", "grid-template-rows", "inline-size", "inset", "inset-block",
        "inset-block-end", "inset-block-start", "inset-inline", "inset-inline-end", "inset-inline-start", "margin-block-end",
        "margin-block-start", "margin-inline-end", "margin-inline-start", "min-block-size", "min-inline-size", "max-block-size",
        "max-inline-size", "offset-distance", "outline-offset", "outline-width", "padding-block-end", "padding-block-start",
        "padding-inline-end", "padding-inline-start", "perspective", "row-gap", "scroll-margin-block-end", "scroll-margin-block-start",
        "scroll-margin-bottom", "scroll-margin-inline-end", "scroll-margin-inline-start", "scroll-margin-left", "scroll-margin-right",
        "scroll-margin-top", "scroll-padding-block-end", "scroll-padding-block-start", "scroll-padding-bottom",
        "scroll-padding-inline-end", "scroll-padding-inline-start", "scroll-padding-left", "scroll-padding-right", "scroll-padding-top",
        "shape-margin", "background-blend-mode", "background-size", "box-shadow", "clip-path", "filter", "mask",
        "object-position", "perspective-origin", "text-shadow", "transform-origin",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// Whether <paramref name="value"/> holds, outside every function, a number other than zero although <paramref name="property"/>
    /// has no use for one: a length written without its unit, where the quirk does not apply. Such a declaration is invalid.
    /// </summary>
    public static bool HasBareNumber(string property, TokenRange value)
    {
        if (!Lengths.Contains(property) && !OtherLengths.Contains(property))
        {
            return false;
        }

        for (int i = value.From; i < value.To; i = value.Next(i))
        {
            if (value.Kind(i) == CssTokenKind.Number && value.Number(i) != 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Replaces <paramref name="value"/>, a value of <paramref name="property"/> (the property table's spelling), when it holds a
    /// quirky length or colour, and says whether it did. Only components outside functions count, except inside <c>rect()</c> of <c>clip</c>. A value that
    /// still holds <c>var()</c> or another substitution function is left alone, to be rewritten once substituted.
    /// </summary>
    public static bool Rewrite(string property, ref ComponentValueList value)
    {
        bool color = Colors.Contains(property);
        if ((!color && !Lengths.Contains(property)) || VarSubstitution.ContainsSubstitution(value))
        {
            return false;
        }

        TokenRange r = TokenRange.Of(value);
        StringBuilder? text = null;
        int copied = 0;
        for (int i = r.From; i < r.To; i = r.Next(i))
        {
            if (color)
            {
                if (HashlessColor(r, i) is { } hex)
                {
                    Replace(r, i, hex, ref text, ref copied);
                }
            }
            else if (IsQuirkyLength(r, i))
            {
                Replace(r, i, Pixels(r, i), ref text, ref copied);
            }
            else if (property == "clip" && r.Kind(i) == CssTokenKind.Function && r.IsFunction(i, "rect"))
            {
                TokenRange inner = r.Inner(i);
                for (int j = inner.From; j < inner.To; j = inner.Next(j))
                {
                    if (IsQuirkyLength(inner, j))
                    {
                        Replace(r, j, Pixels(r, j), ref text, ref copied);
                    }
                }
            }
        }

        if (text is null)
        {
            return false;
        }

        int start = r.Tree.Tokens[r.From].Start;
        text.Append(r.Tree.Text, start + copied, r.Tree.Tokens[r.To - 1].End - start - copied);
        try
        {
            value = CssTree.ParseComponentValueList(text.ToString()).Values;
            return true;
        }
        catch (CssLimitExceededException)
        {
            // A value too large to read again keeps its text, and is then judged as written.
            return false;
        }
    }

    /// <summary>
    /// Chrome 156's reading of a value a script gives one colour longhand: text that is as a whole 3 or 6 hex digits is that hex colour,
    /// whatever tokens it would make (<c>123</c>, <c>1e3</c>). Anything else, spaces around the digits included, is read as in a style sheet.
    /// </summary>
    public static bool RewriteSetterColor(string property, ref ComponentValueList value)
    {
        if (property is not ("color" or "background-color" or "border-top-color" or "border-right-color" or "border-bottom-color" or "border-left-color"))
        {
            return false;
        }

        string text = TokenRange.Of(value).Tree.Text;
        if (text.Length is not (3 or 6) || !IsHex(text) || value.Raw.Length != text.Length)
        {
            return false;
        }

        value = CssTree.ParseComponentValueList("#" + text).Values;
        return true;
    }

    // A zero is a length without the quirk, and reads back the same in every mode.
    private static bool IsQuirkyLength(TokenRange r, int i) => r.Kind(i) == CssTokenKind.Number && r.Number(i) is var n && n != 0 && double.IsFinite(n);

    // Written from the number's value: "+1" and "1e1" read back as 1px and 10px.
    private static string Pixels(TokenRange r, int i) => r.Number(i).ToString(CultureInfo.InvariantCulture) + "px";

    // CSS Color 4 appendix B: an identifier of 3 or 6 hex digits; or a non-negative integer, with or without a unit, whose
    // digits and unit together are hex digits, padded with zeros to 6.
    private static string? HashlessColor(TokenRange r, int i)
    {
        CssTokenKind kind = r.Kind(i);
        if (kind == CssTokenKind.Ident)
        {
            ReadOnlySpan<char> name = r.Name(i, out string? decoded);
            if (decoded is not null)
            {
                name = decoded;
            }

            return name.Length is 3 or 6 && IsHex(name) ? string.Concat("#", name) : null;
        }

        if (kind is not (CssTokenKind.Number or CssTokenKind.Dimension) || !r.IsInteger(i))
        {
            return null;
        }

        ReadOnlySpan<char> token = r.Text(i);
        ReadOnlySpan<char> unit = default;
        if (kind == CssTokenKind.Dimension)
        {
            unit = r.UnitText(i);
            token = token[..^unit.Length];
            if (unit.Contains('\\'))
            {
                unit = CssChars.Decode(unit);
            }
        }

        bool negative = token[0] == '-';
        ReadOnlySpan<char> digits = token.TrimStart("+-").TrimStart('0');
        if ((negative && !digits.IsEmpty) || digits.Length + unit.Length > 6 || !IsHex(unit))
        {
            return null;
        }

        // A number that is zero still has its one digit; the padding supplies it.
        return "#" + string.Concat(digits, unit).PadLeft(6, '0');
    }

    private static bool IsHex(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    // Copies the source up to token i and puts `with` in its place; `copied` counts source characters from the value's first token.
    private static void Replace(TokenRange r, int i, string with, ref StringBuilder? text, ref int copied)
    {
        int start = r.Tree.Tokens[r.From].Start;
        ref readonly Token t = ref r.Tree.Tokens[i];
        text ??= new StringBuilder();
        text.Append(r.Tree.Text, start + copied, t.Start - start - copied).Append(with);
        copied = t.End - start;

        // "3-4" is two numbers, but "3px-4" would be one dimension with the unit "px-4".
        if (t.End < r.Tree.Text.Length && r.Tree.Text[t.End] == '-')
        {
            text.Append(' ');
        }
    }
}
