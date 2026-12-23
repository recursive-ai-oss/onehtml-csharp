using System;
using System.Collections.Generic;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

public sealed partial class ComputedStyle
{
    // The computed line height in px once worked out; NaN before that, NormalLineHeight for normal.
    private double _lineHeight = double.NaN;

    private const double NormalLineHeight = -1;

    /// <summary>
    /// The computed <c>line-height</c> in px (a number is that multiple of the font size), or a negative number for <c>normal</c>, whose height only the
    /// renderer's font knows.
    /// </summary>
    internal double LineHeightPx
    {
        get
        {
            double known = Volatile.Read(ref _lineHeight);
            if (!double.IsNaN(known))
            {
                return known;
            }

            // Only a value in lh or rlh reads the parent's line height; such a chain is worked out from the top, without recursion.
            List<ComputedStyle>? above = null;
            for (ComputedStyle s = this; s.Parent is { } p && double.IsNaN(Volatile.Read(ref p._lineHeight)) && s.Get(PropertyIds.LineHeight).UsesLineHeightUnit; s = p)
            {
                (above ??= []).Add(p);
            }

            for (int i = (above?.Count ?? 0) - 1; i >= 0; i--)
            {
                above![i].ComputeLineHeight();
            }

            return ComputeLineHeight();
        }
    }

    private double ComputeLineHeight()
    {
        StyleValue v = Get(PropertyIds.LineHeight);
        double fontSize = FontSizePx;
        LengthContext ctx = ContextWithoutLineHeight(fontSize);
        if (v.UsesLineHeightUnit)
        {
            ctx = WithParentLineHeights(ctx);
        }

        double px = LineHeightOf(v, fontSize, in ctx);
        Volatile.Write(ref _lineHeight, px);
        return px;
    }

    // A line-height value in px under a font size, or NormalLineHeight.
    internal static double LineHeightOf(StyleValue v, double fontSizePx, in LengthContext context)
    {
        if (v.IsInitial || !CssQuantity.TryParse(v.Tokens, QuantityKinds.Number | QuantityKinds.Percentage | QuantityKinds.Length, out CssQuantity q))
        {
            return NormalLineHeight;
        }

        double px = q.Resolve(in context, fontSizePx);
        if (q.Dimension == CssDimension.Number)
        {
            px *= fontSizePx;
        }

        // CSS Values 4 section 10.12: a calculation is clamped to the range of the property, and NaN is 0.
        return double.IsNaN(px) ? 0 : Math.Clamp(px, 0, float.MaxValue);
    }

    // What LengthContext takes for a computed line height: 0 there means normal, so a line height of zero is the smallest number instead.
    internal static double InContext(double lineHeightPx) => lineHeightPx < 0 ? 0 : Math.Max(lineHeightPx, double.Epsilon);

    // In font-size and line-height, lh and rlh are the parent's (CSS Values 4 section 6.1.1), and on the root element those of the initial values.
    internal LengthContext WithParentLineHeights(in LengthContext context)
    {
        if (Parent is not { } parent)
        {
            return context with { LineHeight = 1.2 * 16, RootLineHeight = 1.2 * 16 };
        }

        return context with { LineHeight = parent.LineHeightOrFallback, RootLineHeight = Root.LineHeightOrFallback };
    }

    private double LineHeightOrFallback => LineHeightPx is var px && px < 0 ? 1.2 * FontSizePx : InContext(px);
}
