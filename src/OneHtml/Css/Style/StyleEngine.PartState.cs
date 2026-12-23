using System;
using System.Globalization;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

internal sealed partial class StyleEngine
{
    // What Chrome writes on a part of a form control from the control's value, as if in the part's own style attribute: it beats normal author
    // declarations and loses to important ones. True when the part's style hangs on the value, which a later view or state may hold differently.
    private bool OfferPartState(Node el, string pseudo, SelectorMatchOptions? options, CascadeScratch s)
    {
        bool swatch = pseudo == "-webkit-color-swatch";
        if (!swatch && pseudo != "-webkit-search-cancel-button")
        {
            return false;
        }

        string value = options?.State?.FormState?.GetValue(el) ?? el.GetAttribute("value") ?? "";
        string? declarations = swatch ? SwatchColor(value) : value.AsSpan().Trim("\r\n").IsEmpty ? "opacity: 0; pointer-events: none" : null;
        if (declarations is not null && InlineRule(declarations, DeclarationKind.InlineStyle) is { } rule)
        {
            foreach (ParsedDeclaration d in rule.Parsed)
            {
                foreach (StyleValue v in d.Values)
                {
                    Offer(s, MakeCand(s, rule, 0, d, v));
                }
            }
        }

        return true;
    }

    // The color of a color input's value: any CSS color without its alpha, black for anything else (Chrome 156).
    private static string SwatchColor(string value)
    {
        // Anything that does not parse leaves the default value, black.
        (byte r, byte g, byte b, _) = CssColor.TryParse(value, out CssColor color) ? color.ToRgba8() : default;
        return string.Create(CultureInfo.InvariantCulture, $"background-color: rgb({r}, {g}, {b})");
    }
}
