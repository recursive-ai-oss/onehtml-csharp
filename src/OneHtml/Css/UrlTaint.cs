using System;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The security rule of <c>attr()</c> (CSS Values 5 section 8.7.2): text that came from an attribute is "attr()-tainted", and a declaration that uses tainted
/// text as or inside a URL is invalid at computed-value time. Page text could otherwise be sent to a third party by a style sheet alone.
/// </summary>
internal static class UrlTaint
{
    // The functions that take a URL or an image made from one. An image-set() or src() holding a tainted string is a tainted URL.
    private static readonly string[] UrlFunctions = ["url", "src", "image", "image-set", "-webkit-image-set", "cross-fade", "-webkit-cross-fade"];

    /// <summary>True when a part of the substituted value that an <c>attr()</c> produced is, or sits inside, a URL.</summary>
    /// <param name="result">A valid substitution result.</param>
    public static bool Violates(in SubstitutionResult result)
    {
        (int Start, int End)[]? ranges = result.Tainted;
        if (ranges is null || !result.IsValid)
        {
            return false;
        }

        CssTree tree;
        try
        {
            tree = CssTree.ParseComponentValueList(result.Text);
        }
        catch (CssLimitExceededException)
        {
            return true;
        }

        TokenRange r = TokenRange.Of(tree.Values);
        for (int i = r.From; i < r.To; i++)
        {
            CssTokenKind k = r.Kind(i);
            if (k is CssTokenKind.Url or CssTokenKind.BadUrl)
            {
                if (Overlaps(ranges, tree.Tokens[i].Start, tree.Tokens[i].End))
                {
                    return true;
                }
            }
            else if (k == CssTokenKind.Function && IsUrlFunction(r, i))
            {
                int close = r.Close(i);
                int end = close < r.To ? tree.Tokens[close].End : tree.Text.Length;
                if (Overlaps(ranges, tree.Tokens[i].Start, end))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsUrlFunction(TokenRange r, int i)
    {
        foreach (string f in UrlFunctions)
        {
            if (r.IsFunction(i, f))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Overlaps((int Start, int End)[] ranges, int start, int end)
    {
        foreach ((int a, int b) in ranges)
        {
            if (a < end && b > start)
            {
                return true;
            }
        }

        return false;
    }
}
