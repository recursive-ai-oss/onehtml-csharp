using System;
using System.Threading;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// A style sheet built from text by the caller, the counterpart of a CSSOM <c>new CSSStyleSheet()</c> that a document or a shadow root adopts
/// (CSSOM "constructed style sheet", <c>adoptedStyleSheets</c>). It is an immutable value: <see cref="ReplaceSync"/>, <see cref="WithMedia"/> and
/// <see cref="WithDisabled"/> return a new sheet, so a caller that holds one object in several roots gives every holder the same rules.
/// Adopted sheets apply after the tree's own <c>style</c> and <c>link</c> sheets, in the order given, and are set through
/// <see cref="StyleSourceOptions.DocumentAdoptedStyleSheets"/> and <see cref="StyleSourceOptions.ShadowAdoptedStyleSheets"/>.
/// </summary>
public sealed class ConstructedStyleSheet
{
    private readonly object _lock = new();
    private Stylesheet? _parsed;

    private ConstructedStyleSheet(string text, string? media, bool disabled, string? pendingKey = null)
    {
        Text = text;
        Media = media;
        Disabled = disabled;
        PendingKey = pendingKey;
    }

    /// <summary>
    /// For the empty stand-in a declarative shadow root adopts while a sheet it names is still being fetched, the key the host gave when it
    /// reported the sheet pending (<see cref="Mutation.AdoptedSheetResolution.Pending"/>); null for every other sheet. A sheet derived from a
    /// stand-in (<see cref="ReplaceSync"/>, <see cref="WithMedia"/>, <see cref="WithDisabled"/>) keeps the key, so the fetched sheet replaces it wherever it is
    /// adopted, whatever script did to it meanwhile (<see cref="Mutation.MutableDocument.CompleteAdoptedSheet"/>).
    /// </summary>
    public string? PendingKey { get; }

    internal static ConstructedStyleSheet CreatePending(string key) => new(string.Empty, null, false, key);

    /// <summary>The text last given to <see cref="Create"/> or <see cref="ReplaceSync"/>.</summary>
    public string Text { get; }

    /// <summary>The media query list text, or null for none (the sheet always applies). A sheet whose media does not match the style context contributes no rules.</summary>
    public string? Media { get; }

    /// <summary>True when the sheet is disabled and contributes no rules (CSSOM <c>disabled</c>).</summary>
    public bool Disabled { get; }

    /// <summary>
    /// Makes a sheet from text with CSSOM <c>replaceSync()</c> semantics: the text is parsed as a style sheet, and every <c>@import</c> rule in it is
    /// refused (ignored), because a constructed sheet cannot load other sheets. Invalid CSS never throws.
    /// </summary>
    /// <param name="cssText">The sheet's text; null is empty.</param>
    /// <param name="media">A media query list, or null.</param>
    /// <param name="disabled">Whether the sheet starts disabled.</param>
    public static ConstructedStyleSheet Create(string? cssText = null, string? media = null, bool disabled = false) => new(cssText ?? string.Empty, media, disabled);

    /// <summary>A sheet with the same media and disabled flag and new rules (CSSOM <c>replaceSync()</c>; <c>replace()</c> with no network is the same). <c>@import</c> rules are refused.</summary>
    /// <param name="cssText">The new text; null is empty.</param>
    public ConstructedStyleSheet ReplaceSync(string? cssText) => new(cssText ?? string.Empty, Media, Disabled, PendingKey);

    /// <summary>The same sheet with another media query list.</summary>
    /// <param name="media">A media query list, or null for none.</param>
    public ConstructedStyleSheet WithMedia(string? media) => new(Text, media, Disabled, PendingKey);

    /// <summary>The same sheet, enabled or disabled.</summary>
    /// <param name="disabled">The new <see cref="Disabled"/> flag.</param>
    public ConstructedStyleSheet WithDisabled(bool disabled) => new(Text, Media, disabled, PendingKey);

    internal Stylesheet Parsed(CssParseOptions options, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return _parsed ??= Stylesheet.Parse(Text, null, options, cancellationToken);
        }
    }
}
