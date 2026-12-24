using System;
using System.Collections.Generic;
using System.Globalization;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // CSS Borders 4 section 4.1: the computed value of a corner shape is the superellipse() that stands for it. The keywords are fixed
    // parameters (round 1, scoop -1, bevel 0, notch -infinity, square infinity, squircle 2); a superellipse() keeps its parameter as a number,
    // with a math function folded, and `infinity` and `-infinity` as they are.
    private string CornerShapeText(string specified)
    {
        string text = specified.Trim();
        if (text.Length == 0)
        {
            return "superellipse(1)";
        }

        string? keyword = text.Length <= 8 ? CornerShapeKeywordParameter(text) : null;
        if (keyword is not null)
        {
            return "superellipse(" + keyword + ")";
        }

        TokenRange r = TokenRange.Of(CssTree.ParseComponentValueList(text).Values).Trim();
        if (r.IsEmpty || r.Kind(r.From) != CssTokenKind.Function || r.Next(r.From) != r.To)
        {
            return text;
        }

        string inner = r.Inner(r.From).Trim().RawText();
        if (inner.Equals("infinity", StringComparison.OrdinalIgnoreCase) || inner.Equals("-infinity", StringComparison.OrdinalIgnoreCase))
        {
            return inner[0] == '-' ? "superellipse(-infinity)" : "superellipse(infinity)";
        }

        string folded = SpecifiedValueText.Serialize(CssTree.ParseComponentValueList(inner).Values, LengthContextFor(FontSizePx));
        return double.TryParse(folded, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? "superellipse(" + CssUnits.FormatNumber(v) + ")" : text;
    }

    private static string? CornerShapeKeywordParameter(string keyword)
    {
        if (keyword.Equals("round", StringComparison.OrdinalIgnoreCase))
        {
            return "1";
        }

        if (keyword.Equals("scoop", StringComparison.OrdinalIgnoreCase))
        {
            return "-1";
        }

        if (keyword.Equals("bevel", StringComparison.OrdinalIgnoreCase))
        {
            return "0";
        }

        if (keyword.Equals("notch", StringComparison.OrdinalIgnoreCase))
        {
            return "-infinity";
        }

        if (keyword.Equals("square", StringComparison.OrdinalIgnoreCase))
        {
            return "infinity";
        }

        return keyword.Equals("squircle", StringComparison.OrdinalIgnoreCase) ? "2" : null;
    }

    // The corner shorthands as getComputedStyle writes them (CSS Borders 4 sections 4.4 and 5, CSSOM 6.7.2): the shape values first, in the shortest
    // one-to-four form, then the radii as border-radius writes them. In the combined forms a part that holds its initial value in every corner (round
    // shapes, 0px radii) is left out, and when both are left out the value is 0px. Null for any other property.
    private string? SerializeCornerShorthand(string property)
    {
        string name = property.AsciiLower();
        bool shapesOnly = name.StartsWith("corner", StringComparison.Ordinal) && name.EndsWith("-shape", StringComparison.Ordinal);
        bool radiusSide = name.StartsWith("border-", StringComparison.Ordinal) && name.EndsWith("-radius", StringComparison.Ordinal) && name != "border-radius";
        bool combined = !shapesOnly && (name == "corner" || name.StartsWith("corner-", StringComparison.Ordinal));
        if (!(shapesOnly || radiusSide || combined) || !PropertyTable.TryGet(name, out PropertyInfo? info) || !info.IsShorthand)
        {
            return null;
        }

        string[] shapeLeaves = [];
        string[] radiusLeaves = [];
        if (shapesOnly)
        {
            shapeLeaves = info.Longhands;
        }
        else if (radiusSide)
        {
            radiusLeaves = info.Longhands;
        }
        else
        {
            string shapeName = info.Longhands[0].EndsWith("-shape", StringComparison.Ordinal) ? info.Longhands[0] : info.Longhands[1];
            shapeLeaves = PropertyTable.TryGet(shapeName, out PropertyInfo? sp) && sp.IsShorthand ? sp.Longhands : [shapeName];
            radiusLeaves = new string[shapeLeaves.Length];
            for (int k = 0; k < shapeLeaves.Length; k++)
            {
                // corner-<corner>-shape pairs with border-<corner>-radius.
                radiusLeaves[k] = "border-" + shapeLeaves[k]["corner-".Length..^"-shape".Length] + "-radius";
            }
        }

        string shapePart = string.Empty;
        bool allRound = true;
        if (shapeLeaves.Length > 0)
        {
            var shapes = new string[shapeLeaves.Length];
            for (int k = 0; k < shapes.Length; k++)
            {
                shapes[k] = GetComputedValue(shapeLeaves[k]);
                allRound &= shapes[k] == "superellipse(1)";
            }

            shapePart = Shorthands.ShortestCopies(shapes);
        }

        string radiusPart = string.Empty;
        bool allZero = true;
        if (radiusLeaves.Length > 0)
        {
            var radii = new string[radiusLeaves.Length];
            for (int k = 0; k < radii.Length; k++)
            {
                radii[k] = GetComputedValue(radiusLeaves[k]);
                allZero &= radii[k] == "0px";
            }

            radiusPart = Shorthands.SerializeRadiiList(radii);
            if (radiusPart.Length == 0)
            {
                return string.Empty;
            }
        }

        if (shapesOnly)
        {
            return shapePart;
        }

        if (radiusSide)
        {
            return radiusPart;
        }

        var parts = new List<string>(2);
        if (!allRound)
        {
            parts.Add(shapePart);
        }

        if (!allZero)
        {
            parts.Add(radiusPart);
        }

        return parts.Count == 0 ? "0px" : string.Join(' ', parts);
    }
}
