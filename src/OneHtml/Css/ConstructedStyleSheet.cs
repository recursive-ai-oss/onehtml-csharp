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

    private readonly string? _text;

    private ConstructedStyleSheet(Stylesheet sheet, string? media, bool disabled, string? pendingKey)
    {
        _parsed = sheet;
        Media = media;
        Disabled = disabled;
        PendingKey = pendingKey;
    }

    private ConstructedStyleSheet(string text, string? media, bool disabled, string? pendingKey = null)
    {
        _text = text;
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

    /// <summary>
    /// The text last given to <see cref="Create"/> or <see cref="ReplaceSync"/>, with the rules that <see cref="InsertRule"/>, <see cref="DeleteRule"/> and
    /// <see cref="ReplaceRule"/> have changed since. After those, reading it builds the sheet's text.
    /// </summary>
    public string Text => _text ?? _parsed!.Text;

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
    public ConstructedStyleSheet WithMedia(string? media) => With(media, Disabled);

    /// <summary>The same sheet, enabled or disabled.</summary>
    /// <param name="disabled">The new <see cref="Disabled"/> flag.</param>
    public ConstructedStyleSheet WithDisabled(bool disabled) => With(Media, disabled);

    /// <summary>
    /// A sheet with one more rule (CSSOM <c>insertRule()</c> on a constructed sheet): <see cref="Stylesheet.InsertRule"/>, and <c>@import</c> is a
    /// <c>SyntaxError</c>. Only <paramref name="rule"/> is parsed, once the sheet's own text has been.
    /// </summary>
    /// <param name="rule">The text of exactly one rule.</param>
    /// <param name="index">The index the rule gets; the number of rules appends.</param>
    /// <param name="groups">The grouping rules that lead to the list, as for <see cref="Stylesheet.InsertRule"/>.</param>
    /// <param name="options">Limits; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the parse.</param>
    public ConstructedStyleSheet InsertRule(string rule, int index, ReadOnlySpan<int> groups = default, CssParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Mutated(Parsed(options ?? CssParseOptions.Default, cancellationToken).MutateConstructed(rule, index, groups, false, options, cancellationToken));
    }

    /// <summary>A sheet without one rule (CSSOM <c>deleteRule()</c>), as <see cref="Stylesheet.DeleteRule"/>.</summary>
    /// <param name="index">The rule's index.</param>
    /// <param name="groups">The grouping rules that lead to the list.</param>
    /// <param name="options">Limits; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    public ConstructedStyleSheet DeleteRule(int index, ReadOnlySpan<int> groups = default, CssParseOptions? options = null, CancellationToken cancellationToken = default)
        => Mutated(Parsed(options ?? CssParseOptions.Default, cancellationToken).MutateConstructed(null, index, groups, false, options, cancellationToken));

    /// <summary>A sheet with one rule exchanged, as <see cref="Stylesheet.ReplaceRule"/>; <c>@import</c> is a <c>SyntaxError</c>.</summary>
    /// <param name="rule">The text of the new rule.</param>
    /// <param name="index">The index of the rule to replace.</param>
    /// <param name="groups">The grouping rules that lead to the list.</param>
    /// <param name="options">Limits; <see cref="CssParseOptions.Default"/> when null.</param>
    /// <param name="cancellationToken">Cancels the parse.</param>
    public ConstructedStyleSheet ReplaceRule(string rule, int index, ReadOnlySpan<int> groups = default, CssParseOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Mutated(Parsed(options ?? CssParseOptions.Default, cancellationToken).MutateConstructed(rule, index, groups, true, options, cancellationToken));
    }

    private ConstructedStyleSheet Mutated(Stylesheet sheet) => new(sheet, Media, Disabled, PendingKey);

    private ConstructedStyleSheet With(string? media, bool disabled)
    {
        if (_text is null)
        {
            return new ConstructedStyleSheet(_parsed!, media, disabled, PendingKey);
        }

        return new ConstructedStyleSheet(_text, media, disabled, PendingKey);
    }

    internal Stylesheet Parsed(CssParseOptions options, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            if (_parsed is null)
            {
                return _parsed = Stylesheet.Parse(Text, null, options, cancellationToken);
            }

            (long length, long tokens) = _parsed.Measure();
            if (length > options.MaxInputLength)
            {
                throw new CssLimitExceededException(CssLimit.InputLength, options.MaxInputLength);
            }

            if (tokens > options.MaxTokens)
            {
                throw new CssLimitExceededException(CssLimit.TokenCount, options.MaxTokens);
            }

            return _parsed;
        }
    }
}
