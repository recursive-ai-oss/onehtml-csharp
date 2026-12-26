using System;

namespace RecursiveAI.OneHtml.Css;

// Most reads of a computed value find a keyword, or the initial value, of a property whose value is written as it was cascaded. Writing it out
// the long way gives the same text after looking at the property's name several times over, so those reads are answered first.
public sealed partial class ComputedStyle
{
    // Properties whose computed text may differ from the cascaded text. Every name ComputeValue or WriteComputedValue treats by itself has to be
    // here; a test compares the two ways for every property.
    private static readonly bool[] Rewritten = BuildRewritten();

    // The computed text of the initial value of the other properties, where it is not a keyword: it depends on nothing of the element.
    private static readonly string?[] InitialTexts = new string?[PropertyIds.Count];

    private static bool[] BuildRewritten()
    {
        var rewritten = new bool[PropertyIds.Count];
        for (int id = 0; id < rewritten.Length; id++)
        {
            string name = PropertyIds.Info[id].Name;

            // Animation and transition lists are written canonically (`auto` as `0s`, `step-start` as `steps(1, start)`).
            rewritten[id] = PropertyIds.Info[id].IsShorthand || HoldsColors(name)
                || name.StartsWith("animation-", StringComparison.Ordinal) || name.StartsWith("transition-", StringComparison.Ordinal);
        }

        foreach (string name in new[]
        {
            "color", "background-color", "outline-color", "font-size", "font-weight", "font-style", "font-family", "display", "-webkit-box-orient",
            "visibility", "opacity", "zoom", "position", "top", "right", "bottom", "left", "overflow-x", "overflow-y", "overflow", "position-visibility",
            "outline-style", "outline-width", "outline-offset", "border-top-width", "border-right-width", "border-bottom-width", "border-left-width",
            "border-top-color", "border-right-color", "border-bottom-color", "border-left-color", "column-rule-color", "text-decoration-color",
            "text-emphasis-color", "-webkit-text-fill-color", "-webkit-text-stroke-color", "caret-color", "accent-color", "fill", "stroke", "flood-color",
            "stop-color", "lighting-color", "scrollbar-color", "column-rule-width", "line-height", "-webkit-border-horizontal-spacing",
            "-webkit-border-vertical-spacing", "font-stretch", "font-width", "column-width", "column-count", "background-repeat",
            "background-attachment", "background-origin", "background-clip", "background-size", "background-position-x", "background-position-y",
            "shape-image-threshold", "corner-top-left-shape", "corner-top-right-shape", "corner-bottom-right-shape", "corner-bottom-left-shape",
            "speak", "grid-lanes-direction", "grid-lanes-pack", "clip", "fit-tolerance", "flow-tolerance", "vertical-align", "word-spacing",
            "box-shadow", "text-shadow", "aspect-ratio", "text-decoration-line",

            // Written out from their longhands although the table does not file them as shorthands.
            "border-spacing", "background-position", "container", "columns",
        })
        {
            int id = PropertyIds.Get(name);
            if (id >= 0)
            {
                rewritten[id] = true;
            }
        }

        return rewritten;
    }

    // The computed text when nothing is to be done to the cascaded one, or null.
    private string? Unchanged(int id, bool concreteColors)
    {
        int physical = LogicalMap.Physical(id, Mode) is var p and >= 0 ? p : id;
        if (Rewritten[id] || Rewritten[physical])
        {
            return null;
        }

        StyleValue value = Get(physical);
        string text = value.Text;
        bool letters = false, other = false;
        foreach (char c in text)
        {
            if (char.IsAsciiLetter(c))
            {
                letters = true;
            }
            else if (c is not ('-' or ' '))
            {
                other = true;
                break;
            }
        }

        if (letters && !other)
        {
            return text;
        }

        // An initial value with no letter in it has no unit and no function: nothing in it is relative to anything.
        if (!concreteColors || !ReferenceEquals(value, InitialOf(physical)) || text.AsSpan().ContainsAnyInRange('a', 'z'))
        {
            return null;
        }

        return InitialTexts[physical] ??= WriteComputedValue(physical, PropertyIds.Info[physical].Name, concreteColors);
    }
}
