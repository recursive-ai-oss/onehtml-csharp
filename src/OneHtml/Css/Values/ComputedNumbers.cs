using System;
using System.Globalization;
using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The number form of a computed value as <c>getComputedStyle</c> writes it: six significant digits, no trailing zeros, and an exponent
/// (<c>1.23457e+06</c>) when the decimal exponent is below -4 or at least 6, as C's <c>%g</c> does (CSSOM "serialize a CSS component value" leaves the
/// precision to the user agent; CSS Color 4 section 15.1 asks for at least six digits).
/// </summary>
internal static class ComputedNumbers
{
    /// <summary>The number rounded to six significant digits and written in the shortest form.</summary>
    public static string Format(double v)
    {
        if (!double.IsFinite(v))
        {
            return CssUnits.FormatNumber(v);
        }

        if (v == 0)
        {
            return 1 / v < 0 ? "-0" : "0";
        }

        // "E5" gives d.ddddde+XXX with the digits already rounded to six significant ones.
        string e = v.ToString("E5", CultureInfo.InvariantCulture);
        int ePos = e.IndexOf('E', StringComparison.Ordinal);
        int exp = int.Parse(e.AsSpan(ePos + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
        bool negative = e[0] == '-';
        string digits = e[(negative ? 1 : 0)..ePos].Replace(".", string.Empty, StringComparison.Ordinal).TrimEnd('0');
        if (digits.Length == 0)
        {
            digits = "0";
        }

        var sb = new StringBuilder();
        if (negative)
        {
            sb.Append('-');
        }

        if (exp < -4 || exp >= 6)
        {
            sb.Append(digits[0]);
            if (digits.Length > 1)
            {
                sb.Append('.').Append(digits, 1, digits.Length - 1);
            }

            sb.Append('e').Append(exp < 0 ? '-' : '+');
            int abs = Math.Abs(exp);
            if (abs < 10)
            {
                sb.Append('0');
            }

            return sb.Append(abs.ToString(CultureInfo.InvariantCulture)).ToString();
        }

        if (exp < 0)
        {
            sb.Append("0.").Append('0', -exp - 1).Append(digits);
        }
        else if (digits.Length <= exp + 1)
        {
            sb.Append(digits).Append('0', exp + 1 - digits.Length);
        }
        else
        {
            sb.Append(digits, 0, exp + 1).Append('.').Append(digits, exp + 1, digits.Length - exp - 1);
        }

        return sb.ToString();
    }

    /// <summary>
    /// Rewrites every decimal number in a computed value text to <see cref="Format"/>. Strings, <c>url()</c>, identifiers, hex colors and numbers written
    /// as plain integers are left as they are, so an integer such as a <c>z-index</c> keeps all its digits.
    /// </summary>
    public static string Round(string text)
    {
        int i = 0;
        StringBuilder? sb = null;
        int copied = 0;
        while (i < text.Length)
        {
            char ch = text[i];
            if (ch is '"' or '\'')
            {
                i = SkipString(text, i);
                continue;
            }

            if (IsIdentChar(ch) || ch == '#')
            {
                // An identifier, a function name, a hex color or a unit-less word; `url(` hides an unquoted address.
                int start = i;
                i++;
                while (i < text.Length && (IsIdentChar(text[i]) || char.IsAsciiDigit(text[i]) || text[i] == '-'))
                {
                    i++;
                }

                if (i < text.Length && text[i] == '(' && i - start == 3 && text.AsSpan(start, 3).Equals("url", StringComparison.OrdinalIgnoreCase))
                {
                    int close = text.IndexOf(')', i);
                    i = close < 0 ? text.Length : close + 1;
                }

                continue;
            }

            if (StartsNumber(text, i))
            {
                int start = i;
                bool fractional = false;
                if (text[i] is '+' or '-')
                {
                    i++;
                }

                while (i < text.Length && char.IsAsciiDigit(text[i]))
                {
                    i++;
                }

                if (i < text.Length && text[i] == '.' && i + 1 < text.Length && char.IsAsciiDigit(text[i + 1]))
                {
                    fractional = true;
                    i++;
                    while (i < text.Length && char.IsAsciiDigit(text[i]))
                    {
                        i++;
                    }
                }

                if (i < text.Length && text[i] is 'e' or 'E')
                {
                    int j = i + 1;
                    if (j < text.Length && text[j] is '+' or '-')
                    {
                        j++;
                    }

                    if (j < text.Length && char.IsAsciiDigit(text[j]))
                    {
                        while (j < text.Length && char.IsAsciiDigit(text[j]))
                        {
                            j++;
                        }

                        fractional = true;
                        i = j;
                    }
                }

                bool negativeZero = !fractional && i - start == 2 && text[start] == '-' && text[start + 1] == '0';
                if ((fractional || negativeZero) && double.TryParse(text.AsSpan(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                {
                    // Chrome never writes a negative zero.
                    string formatted = v == 0 ? "0" : Format(v);
                    if (formatted != text.Substring(start, i - start))
                    {
                        sb ??= new StringBuilder(text.Length + 8);
                        sb.Append(text, copied, start - copied).Append(formatted);
                        copied = i;
                    }
                }

                continue;
            }

            i++;
        }

        if (sb is null)
        {
            return text;
        }

        return sb.Append(text, copied, text.Length - copied).ToString();
    }

    private static bool IsIdentChar(char c) => char.IsAsciiLetter(c) || c == '_' || c == '\\' || c > 127;

    private static bool StartsNumber(string t, int i)
    {
        char c = t[i];
        if (char.IsAsciiDigit(c))
        {
            return true;
        }

        if (c == '.')
        {
            return i + 1 < t.Length && char.IsAsciiDigit(t[i + 1]);
        }

        if (c is '+' or '-')
        {
            if (i + 1 >= t.Length)
            {
                return false;
            }

            char n = t[i + 1];
            return char.IsAsciiDigit(n) || (n == '.' && i + 2 < t.Length && char.IsAsciiDigit(t[i + 2]));
        }

        return false;
    }

    private static int SkipString(string t, int i)
    {
        char q = t[i++];
        while (i < t.Length)
        {
            if (t[i] == '\\')
            {
                i += 2;
                continue;
            }

            if (t[i++] == q)
            {
                break;
            }
        }

        return Math.Min(i, t.Length);
    }
}
