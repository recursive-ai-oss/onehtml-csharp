using System;
using System.Linq;
using RecursiveAI.OneHtml.Css;

namespace RecursiveAI.OneHtml.Tests;

/// <summary>
/// Compares two styles that should be the same, such as a restyled one and a fresh one. <see cref="ComputedStyle.FirstDifference"/> compares value text,
/// and equal text in relative units can compute differently, so the computed values are compared too.
/// </summary>
internal static class ComputedCompare
{
    // The properties whose computed value can move although their text is that of an initial value.
    private static readonly string[] Always = ["font-size", "font-weight", "color", "line-height"];

    public static string? FirstComputedDifference(this ComputedStyle a, ComputedStyle b)
    {
        if (a.FirstDifference(b) is { } byText)
        {
            return byText;
        }

        if (ReferenceEquals(a, b))
        {
            return null;
        }

        foreach (PropertyInfo info in PropertyTable.All)
        {
            StyleValue value = a.GetValue(info.Name)!;
            if (!value.IsInitial && MayBeRelative(value.Text) && a.GetComputedValue(info.Name) != b.GetComputedValue(info.Name))
            {
                return info.Name + " (computed)";
            }
        }

        return Always.FirstOrDefault(p => a.GetComputedValue(p) != b.GetComputedValue(p));
    }

    private static bool MayBeRelative(string text) =>
        text.Any(char.IsAsciiDigit) || text.Contains("current", StringComparison.OrdinalIgnoreCase) || text.Contains("light-dark", StringComparison.OrdinalIgnoreCase)
        || text.Contains("larger", StringComparison.OrdinalIgnoreCase) || text.Contains("smaller", StringComparison.OrdinalIgnoreCase);
}
