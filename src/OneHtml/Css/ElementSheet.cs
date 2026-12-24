using System;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// What the host has set on one <c>style</c> or <c>link</c> element beyond its markup (CSSOM 6.1: the element's style sheet is an object the cascade
/// reads, and changing it does not change the element's text or attributes).
/// </summary>
public sealed class ElementSheet
{
    /// <summary>Creates the state.</summary>
    /// <param name="resource">The sheet to use in place of the element's text (<c>style</c>) or of the resolver's answer (<c>link</c>); null keeps the element's own.</param>
    /// <param name="disabled">True when the sheet must not apply (CSSOM <c>sheet.disabled</c>).</param>
    public ElementSheet(StylesheetResource? resource, bool disabled = false)
    {
        Resource = resource;
        Disabled = disabled;
    }

    /// <summary>A sheet from CSS text.</summary>
    /// <param name="cssText">The sheet's text.</param>
    /// <exception cref="ArgumentNullException"><paramref name="cssText"/> is null.</exception>
    public static ElementSheet FromText(string cssText) => new(new StylesheetResource(cssText));

    /// <summary>A sheet that is already parsed (<see cref="StylesheetResource.FromSheet"/>): nothing is parsed again.</summary>
    /// <param name="sheet">The sheet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sheet"/> is null.</exception>
    public static ElementSheet FromSheet(Stylesheet sheet) => new(StylesheetResource.FromSheet(sheet));

    /// <summary>The replacement sheet, or null to use the element's text or the resolved resource.</summary>
    public StylesheetResource? Resource { get; }

    /// <summary>True when the sheet does not apply, whatever the element's <c>disabled</c> attribute says.</summary>
    public bool Disabled { get; }
}
