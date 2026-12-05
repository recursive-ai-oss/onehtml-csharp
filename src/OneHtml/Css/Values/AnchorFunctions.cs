using System;

namespace RecursiveAI.OneHtml.Css;

/// <summary>Which of the anchor functions a property accepts (CSS Anchor Positioning 1 sections 3.2 and 4.1).</summary>
[Flags]
internal enum AnchorUse
{
    None = 0,

    /// <summary><c>anchor()</c>: the inset properties only.</summary>
    Anchor = 1,

    /// <summary><c>anchor-size()</c>: the sizing, inset and margin properties.</summary>
    Size = 2,

    Both = Anchor | Size,
}

/// <summary>
/// Parse-time checks for <c>anchor()</c> and <c>anchor-size()</c>. The library has no layout, so the functions are never resolved: a value that
/// uses them is checked for its shape, kept as written, and reported to the caller as needing anchor resolution. The check replaces each
/// outermost function by <c>0px</c> (both resolve to a length) and lets the ordinary length-percentage parser judge the rest, so the functions
/// work alone, inside <c>calc()</c>, <c>min()</c>, <c>max()</c> and <c>clamp()</c>, and as fallbacks.
/// </summary>
internal static class AnchorFunctions
{
    /// <summary>More anchor functions than this in one value make it invalid; each is checked on its own and fallbacks nest, so the cap bounds the work.</summary>
    public const int MaxFunctions = 64;

    /// <summary>Returned by <see cref="Component"/> when the component is not, and holds no, anchor function.</summary>
    public const int NotAnchor = -2;

    /// <summary>The anchor functions a property accepts, by its (alias-resolved) name.</summary>
    public static AnchorUse UseOf(string name) => name switch
    {
        "top" or "right" or "bottom" or "left" or "inset" or "inset-block" or "inset-inline" or "inset-block-start" or "inset-block-end"
            or "inset-inline-start" or "inset-inline-end" => AnchorUse.Both,
        "width" or "height" or "min-width" or "min-height" or "max-width" or "max-height" or "block-size" or "inline-size" or "min-block-size"
            or "min-inline-size" or "max-block-size" or "max-inline-size"
            or "margin" or "margin-top" or "margin-right" or "margin-bottom" or "margin-left" or "margin-block" or "margin-block-start"
            or "margin-block-end" or "margin-inline" or "margin-inline-start" or "margin-inline-end" => AnchorUse.Size,
        _ => AnchorUse.None,
    };

    private static bool IsAnchorName(ReadOnlySpan<char> name, out bool size)
    {
        size = name.Equals("anchor-size", StringComparison.OrdinalIgnoreCase);
        return size || name.Equals("anchor", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>True when any token of the range is an <c>anchor()</c> or <c>anchor-size()</c> function, at any depth.</summary>
    public static bool Contains(TokenRange r)
    {
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) == CssTokenKind.Function && IsAnchorName(r.Name(i, out _), out _))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Checks every anchor function in the range against <paramref name="use"/> and its grammar, and returns the range's text with each outermost
    /// function replaced by <c>0px</c>. False when a function is not allowed here, is malformed or unclosed, or there are too many.
    /// </summary>
    public static bool TrySubstitute(TokenRange r, AnchorUse use, out string text)
    {
        text = string.Empty;
        int count = 0;
        for (int i = r.From; i < r.To; i++)
        {
            if (r.Kind(i) != CssTokenKind.Function || !IsAnchorName(r.Name(i, out _), out bool size))
            {
                continue;
            }

            if (++count > MaxFunctions || (use & (size ? AnchorUse.Size : AnchorUse.Anchor)) == 0 || !ValidFunction(r, i, size))
            {
                return false;
            }
        }

        text = Replace(r);
        return true;
    }

    /// <summary>
    /// Checks one component value of a shorthand (<c>inset</c>, <c>margin</c>) that is, or contains, an anchor function. Returns the index just past
    /// it, -1 when it is invalid, or <see cref="NotAnchor"/> when it holds no anchor function.
    /// </summary>
    public static int Component(TokenRange r, int i, AnchorUse use)
    {
        if (r.Kind(i) != CssTokenKind.Function)
        {
            return NotAnchor;
        }

        int end = r.Next(i);
        TokenRange part = r.Sub(i, end);
        if (!Contains(part))
        {
            return NotAnchor;
        }

        return TrySubstitute(part, use, out string text) && IsLengthPercentage(text) ? end : -1;
    }

    /// <summary>True when the text is exactly one length-percentage (a unitless zero counts, a negative value is fine).</summary>
    public static bool IsLengthPercentage(string text)
    {
        TokenRange t = TokenRange.Parse(text).Trim();
        return !t.IsEmpty
            && CssQuantity.TryParse(t, t.From, QuantityKinds.LengthPercentage | QuantityKinds.UnitlessZeroLength, null, out _, out int next)
            && next == t.To;
    }

    // The text of the range with each outermost anchor function written as 0px; everything else is copied as written.
    private static string Replace(TokenRange r)
    {
        if (r.IsEmpty)
        {
            return string.Empty;
        }

        string src = r.Tree.Text;
        var sb = new System.Text.StringBuilder();
        int copied = r.Tree.Tokens[r.From].Start;
        int i = r.From;
        while (i < r.To)
        {
            if (r.Kind(i) == CssTokenKind.Function && IsAnchorName(r.Name(i, out _), out _))
            {
                int next = r.Next(i);
                sb.Append(src, copied, r.Tree.Tokens[i].Start - copied).Append("0px");
                copied = r.Tree.Tokens[next - 1].End;
                i = next;
                continue;
            }

            i++;
        }

        return sb.Append(src, copied, r.Tree.Tokens[r.To - 1].End - copied).ToString();
    }

    // anchor( <anchor-name>? && <anchor-side> , <length-percentage>? ) and anchor-size( [ <anchor-name> || <anchor-size> ]? , <length-percentage>? ).
    // The tests for the specification add: a comma needs both a keyword part and a fallback after it, and anchor-size() also takes a lone fallback.
    private static bool ValidFunction(TokenRange r, int fn, bool size)
    {
        if (r.Close(fn) >= r.To)
        {
            return false; // unclosed at the end of the value
        }

        TokenRange inner = r.Inner(fn);
        int k = inner.SkipWs(inner.From);
        if (size && k < inner.To && inner.Kind(k) is not (CssTokenKind.Ident or CssTokenKind.Comma))
        {
            return IsFallback(inner.Sub(k, inner.To).Trim());
        }

        bool name = false, keyword = false;
        int comma = -1;
        while (k < inner.To)
        {
            CssTokenKind kind = inner.Kind(k);
            if (kind == CssTokenKind.Whitespace)
            {
                k++;
                continue;
            }

            if (kind == CssTokenKind.Comma)
            {
                comma = k;
                break;
            }

            int next = inner.Next(k);
            if (kind == CssTokenKind.Ident)
            {
                ReadOnlySpan<char> word = inner.Name(k, out _);
                if (word.StartsWith("--", StringComparison.Ordinal))
                {
                    if (name)
                    {
                        return false;
                    }

                    name = true;
                }
                else if (size ? IsSizeKeyword(word) : IsSideKeyword(word))
                {
                    if (keyword)
                    {
                        return false;
                    }

                    keyword = true;
                }
                else
                {
                    return false;
                }
            }
            else if (!size && !keyword && CssQuantity.TryParse(inner, k, QuantityKinds.Percentage, null, out _, out int after) && after == next)
            {
                keyword = true; // a <percentage> side, written plainly or as a math function
            }
            else
            {
                return false;
            }

            k = next;
        }

        if (!size && !keyword)
        {
            return false;
        }

        if (comma < 0)
        {
            return true;
        }

        return (name || keyword) && IsFallback(inner.Sub(comma + 1, inner.To).Trim());
    }

    private static bool IsFallback(TokenRange fallback) => !fallback.IsEmpty && IsLengthPercentage(Replace(fallback));

    private static bool IsSideKeyword(ReadOnlySpan<char> w) =>
        w.Equals("inside", StringComparison.OrdinalIgnoreCase) || w.Equals("outside", StringComparison.OrdinalIgnoreCase)
        || w.Equals("top", StringComparison.OrdinalIgnoreCase) || w.Equals("left", StringComparison.OrdinalIgnoreCase)
        || w.Equals("right", StringComparison.OrdinalIgnoreCase) || w.Equals("bottom", StringComparison.OrdinalIgnoreCase)
        || w.Equals("start", StringComparison.OrdinalIgnoreCase) || w.Equals("end", StringComparison.OrdinalIgnoreCase)
        || w.Equals("self-start", StringComparison.OrdinalIgnoreCase) || w.Equals("self-end", StringComparison.OrdinalIgnoreCase)
        || w.Equals("center", StringComparison.OrdinalIgnoreCase);

    private static bool IsSizeKeyword(ReadOnlySpan<char> w) =>
        w.Equals("width", StringComparison.OrdinalIgnoreCase) || w.Equals("height", StringComparison.OrdinalIgnoreCase)
        || w.Equals("block", StringComparison.OrdinalIgnoreCase) || w.Equals("inline", StringComparison.OrdinalIgnoreCase)
        || w.Equals("self-block", StringComparison.OrdinalIgnoreCase) || w.Equals("self-inline", StringComparison.OrdinalIgnoreCase);
}
