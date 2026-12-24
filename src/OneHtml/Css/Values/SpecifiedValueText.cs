using System.Text;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Serializes a specified value with its math functions simplified (CSS Values 4 section 10.10 and 10.13): <c>calc(1px + 2PX)</c> is
/// <c>calc(3px)</c>, <c>calc(10px + 2em)</c> keeps its terms, a function that does not parse is left as written. Everything outside a math
/// function is copied from the source unchanged.
/// </summary>
public static class SpecifiedValueText
{
    /// <summary>The value as text with each <c>calc()</c> and math function (<c>min()</c>, <c>max()</c>, <c>clamp()</c>, ...) simplified, at any depth.</summary>
    /// <param name="value">The component values of a declaration's value, without <c>!important</c>.</param>
    /// <returns>The text, trimmed of leading and trailing whitespace.</returns>
    public static string Serialize(ComponentValueList value) => Serialize(value, computed: null);

    // A computed value is asked for with the element's length context, so its relative lengths are written in px. It also writes a math function that folded
    // to one number as that number (CSS Values 4 section 10.13): `min(40%, 0%)` is `0%`, where the specified value stays `calc(0%)`.
    internal static string Serialize(ComponentValueList value, LengthContext? computed)
    {
        TokenRange r = TokenRange.Of(value).Trim();
        if (r.IsEmpty)
        {
            return string.Empty;
        }

        string text = r.Tree.Text;
        var sb = new StringBuilder();
        int copied = r.Tree.Tokens[r.From].Start;
        int i = r.From;
        while (i < r.To)
        {
            if (r.Kind(i) == CssTokenKind.Function && CalcParser.IsMathFunctionName(r.Name(i, out _)) && TryMath(r, i, out string? simplified, computed))
            {
                int next = r.Next(i);
                sb.Append(text, copied, r.Tree.Tokens[i].Start - copied).Append(simplified);
                copied = r.Tree.Tokens[next - 1].End;
                i = next;
                continue;
            }

            i++;
        }

        int end = r.Tree.Tokens[r.To - 1].End;
        sb.Append(text, copied, end - copied);
        return sb.ToString();
    }

    /// <summary>The simplified text of the math function at token <paramref name="i"/>, or false when it does not parse.</summary>
    internal static bool TryMath(TokenRange r, int i, out string? text, LengthContext? computed = null)
    {
        text = null;
        if (r.Close(i) >= r.To || !CalcParser.TryParse(r, i, null, out CalcParser.Result res, computed))
        {
            return false;
        }

        CssQuantity q = res.IsConstant ? new CssQuantity(res.Value, res.Unit, null, !(computed is not null && double.IsFinite(res.Value))) : new CssQuantity(0, CssUnit.None, res.Expression, true);
        text = q.ToCss();
        return true;
    }
}
