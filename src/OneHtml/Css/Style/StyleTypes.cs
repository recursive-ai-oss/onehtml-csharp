using System;
using RecursiveAI.OneHtml.Selectors;
using System.Collections.Generic;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The origin of a style sheet (CSS Cascade 5 §6.2).</summary>
public enum StyleOrigin : byte
{
    /// <summary>The user-agent sheet: the CSS of the HTML Standard's Rendering section.</summary>
    UserAgent = 0,

    /// <summary>Sheets the caller supplies as the user's own. None by default.</summary>
    User = 1,

    /// <summary>The page's own sheets: <c>style</c> and <c>link</c> elements, <c>style=""</c> attributes and presentational hints.</summary>
    Author = 2,
}

/// <summary>
/// Decides whether a declaration's value is valid for a property whose grammar the library does not check itself
/// (CSS Syntax 3 section 5.4.6 / CSS Cascade 5 section 4.3: a declaration the user agent cannot parse is dropped before the
/// cascade, so an earlier declaration of the same property stands). Set through <see cref="StyleSourceOptions.DeclarationValidator"/>.
/// </summary>
/// <param name="property">The lowercase property name. For a shorthand the library expands, each longhand is passed with its own value; see <see cref="StyleSourceOptions.DeclarationValidator"/>.</param>
/// <param name="value">The value's tokens, without <c>!important</c>. Never empty, never a CSS-wide keyword, never containing <c>var()</c>. The range is only valid during the call.</param>
/// <param name="origin">The origin of the declaration: <see cref="StyleOrigin.Author"/> (sheets, <c>style=""</c>) or <see cref="StyleOrigin.User"/>.</param>
/// <returns>True to keep the declaration; false to drop it.</returns>
public delegate bool DeclarationValidator(string property, TokenRange value, StyleOrigin origin);

/// <summary>The bytes or text of a style sheet the caller fetched, or a sheet the caller already has parsed.</summary>
public sealed class StylesheetResource
{
    private readonly string? _text;

    private StylesheetResource(Stylesheet sheet) => Sheet = sheet;

    /// <summary>
    /// A sheet that is already parsed, for example one made by <see cref="Stylesheet.InsertRule"/>: the cascade uses it as it is and parses
    /// nothing. Give the same instance wherever the same rules apply, so that they are kept once. The sheet's limits are checked against
    /// <see cref="StyleSourceOptions.ParseOptions"/>.
    /// </summary>
    /// <param name="sheet">The sheet. Its <see cref="Stylesheet.Location"/> is not used: relative references resolve as for text in the same place.</param>
    public static StylesheetResource FromSheet(Stylesheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        return new StylesheetResource(sheet);
    }

    /// <summary>The parsed sheet, or null when the resource is bytes or text.</summary>
    public Stylesheet? Sheet { get; }
    /// <summary>A sheet as bytes. The encoding is decided by the CSS Syntax rules: the label, an <c>@charset</c>, then UTF-8.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <param name="protocolEncodingLabel">The <c>charset</c> of the transport's <c>Content-Type</c>, if any.</param>
    public StylesheetResource(byte[] bytes, string? protocolEncodingLabel = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        Bytes = bytes;
        ProtocolEncodingLabel = protocolEncodingLabel;
    }

    /// <summary>A sheet that is already text.</summary>
    /// <param name="text">The text.</param>
    public StylesheetResource(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _text = text;
    }

    /// <summary>The bytes, or null when the resource is text.</summary>
    public byte[]? Bytes { get; }

    /// <summary>The text, or null when the resource is bytes. Reading it on a resource made by <see cref="FromSheet"/> builds the sheet's text.</summary>
    public string? Text => _text ?? Sheet?.Text;

    /// <summary>The transport's encoding label, or null.</summary>
    public string? ProtocolEncodingLabel { get; }
}

/// <summary>Returns the sheet for an absolute URL, or null when the caller does not have it. The library never fetches.</summary>
/// <param name="absoluteUrl">The URL of a <c>link</c> or <c>@import</c>, resolved against the document's base URL, without its fragment.</param>
public delegate StylesheetResource? StylesheetResolver(string absoluteUrl);

/// <summary>Where the style sheets of a document come from, and bounds on them.</summary>
public sealed class StyleSourceOptions
{
    private readonly long? _maxImportedLength;
    private readonly long? _maxMatchSteps;

    /// <summary>
    /// The most characters all imported sheets may add up to, a sheet counted each time it is imported; past it further imports are
    /// left out with a <see cref="StyleDiagnosticKind.LimitExceeded"/> diagnostic. <see langword="null"/>, the default, means a quarter of
    /// <see cref="CssParseOptions.MaxInputLength"/>.
    /// </summary>
    public long? MaxImportedLength
    {
        get => _maxImportedLength;
        init => _maxImportedLength = NotNegative(value);
    }

    /// <summary>
    /// The most work applying style rules may take, in match steps, a count that is the same on every machine, at every run and on any
    /// number of threads. <see langword="null"/>, the default, sets no limit; 500,000,000 is over twenty times what the largest real pages
    /// measured take. One step is counted for each rule tried on an element or pseudo-element and for each further element or node a
    /// selector looks at, one for 64 characters of text, 16 for each element a container query looks at, and for each rule that matches
    /// 32 and 4 for each longhand it declares. Building the styles and every read from them share the limit; each view made by
    /// <see cref="DocumentStyles.WithContext"/> or <see cref="DocumentStyles.Restyle"/>, and each change to a
    /// <see cref="LiveDocumentStyles"/>, starts a count of its own. <see cref="MatchLimitBehavior"/> says what happens when it is passed.
    /// </summary>
    public long? MaxMatchSteps
    {
        get => _maxMatchSteps;
        init => _maxMatchSteps = NotNegative(value);
    }

    /// <summary>What happens when <see cref="MaxMatchSteps"/> is passed; <see cref="Css.MatchLimitBehavior.Throw"/> by default.</summary>
    public MatchLimitBehavior MatchLimitBehavior { get; init; }

    private static long? NotNegative(long? value) => value is < 0 ? throw new ArgumentOutOfRangeException(nameof(value), "A limit cannot be negative.") : value;

    // The most entries each cache of repeated work may hold while styles are computed; 0 turns them off, which tests compare against.
    internal int ValueCacheCapacity { get; init; } = 4096;

    /// <summary>The document's URL, used as the base for relative <c>href</c>s unless a <c>base</c> element says otherwise. Without it relative URLs cannot be resolved and are reported missing.</summary>
    public string? BaseUrl { get; init; }

    /// <summary>Supplies linked and imported sheets by absolute URL. Without it linked sheets are reported missing.</summary>
    public StylesheetResolver? Resolver { get; init; }

    /// <summary>Constructed sheets the document adopts, applied after its own sheets in this order. None by default.</summary>
    public IReadOnlyList<ConstructedStyleSheet>? DocumentAdoptedStyleSheets { get; init; }

    /// <summary>
    /// Constructed sheets that shadow roots adopt, by the root node (a node of the document the styles are made for); they apply after the root's own
    /// sheets in this order. A key that is not a shadow root of the document is ignored.
    /// </summary>
    public IReadOnlyDictionary<Node, IReadOnlyList<ConstructedStyleSheet>>? ShadowAdoptedStyleSheets { get; init; }

    /// <summary>
    /// Sheets the host set directly on <c>style</c> and <c>link</c> elements of the document (the elements are nodes of the document the styles
    /// are made for; other keys are ignored). A <c>style</c> element's entry replaces the sheet parsed from its text, without rewriting the text;
    /// a <c>link</c> element's entry is the sheet that arrived for it, used without asking <see cref="Resolver"/>. The element's own
    /// <c>disabled</c>, <c>type</c> and <c>media</c> attributes and, for a link, <c>rel</c> and <c>href</c> still decide whether it applies. None by default.
    /// </summary>
    public IReadOnlyDictionary<Node, ElementSheet>? ElementSheets { get; init; }

    /// <summary>Sheets of the user origin, in order. Empty by default.</summary>
    public IReadOnlyList<Stylesheet>? UserSheets { get; init; }

    /// <summary>Whether the user-agent sheet applies; true by default.</summary>
    public bool IncludeUserAgentSheet { get; init; } = true;

    /// <summary>
    /// Limits for sheets the library parses (<c>style</c> text, resolved sheets, <c>style=""</c>); the defaults of <see cref="CssParseOptions"/> when null.
    /// <see cref="CssParseOptions.MaxInputLength"/> also bounds the imported sheets together, to a quarter of it (4,194,304 characters by
    /// default): their characters are added up, a sheet each time an <c>@import</c> applies it, and the first that does not fit and all
    /// imports after it are ignored, with <see cref="StyleDiagnosticKind.LimitExceeded"/> reported.
    /// </summary>
    public CssParseOptions? ParseOptions { get; init; }

    /// <summary>The deepest <c>@import</c> chain followed. Deeper imports are ignored and reported. Default 16.</summary>
    public int MaxImportDepth { get; init; } = 16;

    /// <summary>
    /// The most different sheets (including imports) taken into one document. Default 4,096. A sheet applied again, by another element or
    /// shadow root with the same text, the same URL or the same adopted sheet, is not counted again. One source sheet applies at most this many imports.
    /// </summary>
    public int MaxSheets { get; init; } = 4096;

    /// <summary>The most style rules (nested rules and declaration runs count) taken into one document. Default 2,000,000.</summary>
    public int MaxRules { get; init; } = 2_000_000;

    /// <summary>
    /// Bounds the selector text that nested style rules add up to in one document's author and user sheets, in characters. A nested selector
    /// stands for its parent's selector text at every <c>&amp;</c> (written out or implied), so small sheets can name very large selectors. The
    /// limit is this value or four times the characters of the author and user sheets gathered so far, whichever is larger. Each nested style
    /// rule counts its own prelude's length plus its parent's resolved selector text once for every <c>&amp;</c> in the prelude (at least once),
    /// at most 65,536; each further group of declarations (after a nested rule, or inside a nested <c>@media</c> and the like) counts the
    /// parent's selector text once. The rule that takes the sum past the limit and every nested rule after it, in the order the sheets apply,
    /// are ignored with the rules inside them, and one <see cref="StyleDiagnosticKind.LimitExceeded"/> diagnostic says so. Rules that are not
    /// nested do not count. Default 4,194,304.
    /// </summary>
    public int MaxNestedSelectorLength { get; init; } = 1 << 22;

    /// <summary>The most cascade layers per origin. Default 65,536.</summary>
    public int MaxLayers { get; init; } = 1 << 16;

    /// <summary>
    /// A caller-supplied grammar check, consulted when a declaration is collected into the cascade; null (the default) accepts
    /// everything the library itself accepts, and changes nothing. A declaration it rejects is dropped as if it had not parsed:
    /// it neither wins nor counts as <c>!important</c>, so an earlier declaration, or the inherited or initial value, applies.
    /// <para>
    /// What it sees: declarations of author and user sheets and of <c>style=""</c>, for properties the library does not type
    /// (see <see cref="TypedProperties.IsTyped"/>) after the library's own syntax check has passed. It is not asked about
    /// custom properties, CSS-wide keywords, <c>all</c>, values containing <c>var()</c> (they stay invalid at computed-value time
    /// when substitution fails), the user-agent sheet, or presentational hints. A shorthand the library expands
    /// (<c>margin</c>, <c>border</c>, <c>background</c>, ...) is validated by its longhands: the callback gets each untyped
    /// longhand with its expanded value, and one rejection drops the whole shorthand declaration, as an invalid part makes the
    /// whole shorthand invalid. A shorthand the library does not expand is passed as written.
    /// </para>
    /// <para>
    /// It must be deterministic, quick and safe to call from several threads: a rule's declarations are validated once, on first
    /// use, but two threads may race to do it. A restyle, an overlay and a fresh <see cref="DocumentStyles"/> built with the same
    /// validator give the same results. Exceptions it throws propagate to the caller of the style query.
    /// </para>
    /// </summary>
    public DeclarationValidator? DeclarationValidator { get; init; }

    internal StyleSourceOptions WithResolver(StylesheetResolver? resolver) => new()
    {
        BaseUrl = BaseUrl,
        Resolver = resolver,
        UserSheets = UserSheets,
        ElementSheets = ElementSheets,
        DocumentAdoptedStyleSheets = DocumentAdoptedStyleSheets,
        ShadowAdoptedStyleSheets = ShadowAdoptedStyleSheets,
        IncludeUserAgentSheet = IncludeUserAgentSheet,
        ParseOptions = ParseOptions,
        MaxImportDepth = MaxImportDepth,
        MaxSheets = MaxSheets,
        MaxRules = MaxRules,
        MaxLayers = MaxLayers,
        MaxNestedSelectorLength = MaxNestedSelectorLength,
        MaxImportedLength = MaxImportedLength,
        MaxMatchSteps = MaxMatchSteps,
        MatchLimitBehavior = MatchLimitBehavior,
        DeclarationValidator = DeclarationValidator,
    };
}

/// <summary>What happens when <see cref="StyleSourceOptions.MaxMatchSteps"/> is passed. Either way the styles' <c>MatchLimitExceeded</c> is true and their diagnostics say so.</summary>
public enum MatchLimitBehavior : byte
{
    /// <summary>
    /// The call that needed the element which would pass the limit throws <see cref="CssLimitExceededException"/>
    /// (<see cref="CssLimit.MatchSteps"/>), and so does every later call that needs one not computed before. What was computed stays
    /// readable. A live document whose change throws is to be discarded.
    /// </summary>
    Throw,

    /// <summary>
    /// No call throws. From the element that would pass the limit on, author and user style sheets are no longer applied: elements and
    /// pseudo-elements not computed before get the user-agent sheet, their attributes and inheritance.
    /// </summary>
    StopRules,
}

/// <summary>What the style-source gatherer could not do.</summary>
public enum StyleDiagnosticKind : byte
{
    /// <summary>A linked or imported sheet was not supplied by the resolver (or its URL could not be resolved).</summary>
    MissingStylesheet,

    /// <summary>An <c>@import</c> would load a sheet that is already being imported.</summary>
    ImportCycle,

    /// <summary>An <c>@import</c> chain is deeper than <see cref="StyleSourceOptions.MaxImportDepth"/>.</summary>
    ImportDepthExceeded,

    /// <summary>A bound of <see cref="StyleSourceOptions"/> was reached; the rest of the input is ignored.</summary>
    LimitExceeded,

    /// <summary>A rule this library does not evaluate (<c>@scope</c>, <c>@container</c>) was skipped.</summary>
    UnsupportedRule,

    /// <summary>A style rule's selector could not be parsed (or nesting made it too long), so the rule is dropped.</summary>
    InvalidSelector,
}

/// <summary>One thing reported while gathering style sources.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Message">A sentence about it.</param>
/// <param name="Url">The URL involved, if any.</param>
public sealed record StyleDiagnostic(StyleDiagnosticKind Kind, string Message, string? Url = null);

/// <summary>A style sheet taken into a document's cascade.</summary>
public sealed class StyleSheetInfo
{
    internal StyleSheetInfo(Stylesheet sheet, StyleOrigin origin, Node owner, string? url, bool isImport)
    {
        Sheet = sheet;
        Origin = origin;
        Owner = owner;
        Url = url;
        IsImport = isImport;
    }

    /// <summary>The parsed sheet.</summary>
    public Stylesheet Sheet { get; }

    /// <summary>Its origin.</summary>
    public StyleOrigin Origin { get; }

    /// <summary>The <c>style</c> or <c>link</c> element it came from; the null node for the user-agent sheet, user sheets and imports.</summary>
    public Node Owner { get; }

    /// <summary>The absolute URL it was loaded from, or null for <c>style</c> text and built-in sheets.</summary>
    public string? Url { get; }

    /// <summary>True when an <c>@import</c> loaded it.</summary>
    public bool IsImport { get; }
}

/// <summary>What kind of declaration a value came from.</summary>
public enum DeclarationKind : byte
{
    /// <summary>A rule of a style sheet.</summary>
    Sheet,

    /// <summary>A <c>style=""</c> attribute.</summary>
    InlineStyle,

    /// <summary>An HTML presentational attribute (<c>bgcolor</c>, <c>font color</c>, …), treated as an author rule of zero specificity.</summary>
    PresentationalHint,
}

/// <summary>Where a winning declaration is: the sheet, the rule and the source range, for "where did this value come from".</summary>
public sealed class DeclarationSource
{
    internal DeclarationSource(DeclarationKind kind, StyleOrigin origin, CssNode declaration, CssNode rule, Stylesheet? sheet, Node owner, bool important, string layerName, string? selectorText, string? sheetUrl)
    {
        Kind = kind;
        Origin = origin;
        Declaration = declaration;
        Rule = rule;
        Sheet = sheet;
        Owner = owner;
        IsImportant = important;
        LayerName = layerName;
        SelectorText = selectorText;
        SheetUrl = sheetUrl;
    }

    /// <summary>Sheet rule, inline style or presentational hint.</summary>
    public DeclarationKind Kind { get; }

    /// <summary>The origin of the sheet.</summary>
    public StyleOrigin Origin { get; }

    /// <summary>The declaration node. Its <see cref="CssNode.Range"/> is a range of the sheet's text, or of the attribute value for <see cref="DeclarationKind.InlineStyle"/>.</summary>
    public CssNode Declaration { get; }

    /// <summary>The style rule that holds the declaration (the default node for inline style and hints). For a nested rule this is the nested rule.</summary>
    public CssNode Rule { get; }

    /// <summary>The sheet, or null for inline style and hints. A rule that stayed while its sheet changed by other rules, or was given again,
    /// names the version of the sheet it was read from, so <see cref="Declaration"/> and <see cref="Rule"/> are nodes of this sheet's tree.</summary>
    public Stylesheet? Sheet { get; }

    /// <summary>The <c>style</c>/<c>link</c> element of the sheet, the element carrying the <c>style=""</c> attribute or hint, or the null node for built-in and user sheets.
    /// After a restyle the element of a sheet can be a node of an earlier document, the one whose sheets were collected then; map it with the
    /// change set, or read the current owners from <see cref="DocumentStyles.Sheets"/>.</summary>
    public Node Owner { get; }

    /// <summary>Whether the declaration is <c>!important</c>.</summary>
    public bool IsImportant { get; }

    /// <summary>The cascade layer path (<c>a.b</c>), empty when unlayered; anonymous layers print as <c>(anonymous)</c> segments.</summary>
    public string LayerName { get; }

    /// <summary>The (nesting-resolved) selector text of the rule, or null.</summary>
    public string? SelectorText { get; }

    /// <summary>The URL of the sheet, if it has one.</summary>
    public string? SheetUrl { get; }
}

/// <summary>
/// A cascaded value: the winning declaration's value for a property, after CSS-wide keywords, <c>var()</c> and inheritance
/// are resolved. Values stay token lists (<see cref="Tokens"/>); typed access is on <see cref="ComputedStyle"/>.
/// </summary>
public sealed class StyleValue
{
    internal StyleValue(int propertyId, string? customName, ComponentValueList tokens, CssWideKeyword keyword, ParsedDeclaration? declaration, bool pending, string? text)
    {
        PropertyId = propertyId;
        CustomName = customName;
        Tokens = tokens;
        Keyword = keyword;
        Declaration = declaration;
        Pending = pending;
        _text = text;
    }

    private string? _text;
    private int _usesContainerUnits;

    private int _readsDifferently;
    private int _usesLineHeightUnit;

    /// <summary>True when the value has a length in <c>lh</c> or <c>rlh</c>.</summary>
    internal bool UsesLineHeightUnit
    {
        get
        {
            int u = System.Threading.Volatile.Read(ref _usesLineHeightUnit);
            if (u == 0)
            {
                u = 2;
                TokenRange r = TokenRange.Of(Tokens);
                for (int i = r.From; i < r.To; i++)
                {
                    if (r.Kind(i) == CssTokenKind.Dimension && r.TryUnit(i, out CssUnit unit) && unit is CssUnit.Lh or CssUnit.Rlh)
                    {
                        u = 1;
                        break;
                    }
                }

                System.Threading.Volatile.Write(ref _usesLineHeightUnit, u);
            }

            return u == 1;
        }
    }

    /// <summary>
    /// True when a child that inherits this text would compute another value from it: a relative length, or a percentage or relative keyword of
    /// <c>font-size</c>, or a percentage of <c>line-height</c>. <paramref name="slot"/> is the property the value is for.
    /// </summary>
    internal bool ReadsDifferentlyOnAChild(int slot)
    {
        int u = System.Threading.Volatile.Read(ref _readsDifferently);
        if (u == 0)
        {
            u = !IsInitial && ScanRelative(slot) ? 1 : 2;
            System.Threading.Volatile.Write(ref _readsDifferently, u);
        }

        return u == 1;
    }

    private bool ScanRelative(int slot)
    {
        bool size = slot == PropertyIds.FontSize;
        TokenRange r = TokenRange.Of(Tokens);
        for (int i = r.From; i < r.To; i++)
        {
            switch (r.Kind(i))
            {
                case CssTokenKind.Dimension when r.TryUnit(i, out CssUnit unit) && ComputedStyle.IsRelativeLength(unit, fontMetrics: false):
                case CssTokenKind.Percentage when size || slot == PropertyIds.LineHeight:
                    return true;
                case CssTokenKind.Ident when size && r.TokenAt(i).Value is var word
                    && (word.Equals("larger", System.StringComparison.OrdinalIgnoreCase) || word.Equals("smaller", System.StringComparison.OrdinalIgnoreCase)
                        || word.Equals("math", System.StringComparison.OrdinalIgnoreCase)):
                    return true;
            }
        }

        return false;
    }

    /// <summary>Which custom properties the value reads through <c>var()</c>, found on first use.</summary>
    internal VarShape? Shape;

    /// <summary>True when the text has a container query length unit (<c>cqw</c>, <c>cqh</c>, <c>cqi</c>, <c>cqb</c>, <c>cqmin</c>, <c>cqmax</c>), which means a different length under each query container.</summary>
    internal bool UsesContainerUnits
    {
        get
        {
            int u = System.Threading.Volatile.Read(ref _usesContainerUnits);
            if (u == 0)
            {
                u = ScanContainerUnits(Text) ? 1 : 2;
                System.Threading.Volatile.Write(ref _usesContainerUnits, u);
            }

            return u == 1;
        }
    }

    // A number, then "cq" and one of w h i b min max, then something that ends the unit. A false positive (the same letters in a string) only stops sharing.
    private static bool ScanContainerUnits(string t)
    {
        for (int i = t.IndexOf("cq", System.StringComparison.OrdinalIgnoreCase); i >= 0; i = t.IndexOf("cq", i + 1, System.StringComparison.OrdinalIgnoreCase))
        {
            if (i == 0 || !(char.IsAsciiDigit(t[i - 1]) || t[i - 1] == '.'))
            {
                continue;
            }

            System.ReadOnlySpan<char> rest = t.AsSpan(i + 2);
            int len = rest.StartsWith("min", System.StringComparison.OrdinalIgnoreCase) || rest.StartsWith("max", System.StringComparison.OrdinalIgnoreCase)
                ? 3
                : rest.Length > 0 && rest[0] is 'w' or 'W' or 'h' or 'H' or 'i' or 'I' or 'b' or 'B' ? 1 : 0;
            if (len > 0 && (rest.Length == len || !(char.IsAsciiLetterOrDigit(rest[len]) || rest[len] is '-' or '_')))
            {
                return true;
            }
        }

        return false;
    }

    internal int PropertyId { get; }

    internal string? CustomName { get; }

    internal CssWideKeyword Keyword { get; }

    internal ParsedDeclaration? Declaration { get; }

    internal bool Pending { get; }

    /// <summary>True when the value has an <c>attr()</c>, which reads an attribute of the element the style is for.</summary>
    internal bool NeedsAttrs { get; init; }

    /// <summary>True for the keyword an <c>attr()</c> substituted to.</summary>
    internal bool FromAttr { get; init; }

    /// <summary>The element whose attributes an <c>attr()</c> in this value reads, once the value is made for it; the null node before that.</summary>
    internal Node AttrElement { get; init; }

    private sealed class NameList(string[]? names)
    {
        public string[]? Names { get; } = names;
    }

    private NameList? _attrNames;

    /// <summary>The attribute names the value's <c>attr()</c> functions read, or null when they cannot be told from the tokens (so any attribute may matter).</summary>
    internal string[]? AttrNames
    {
        get
        {
            NameList? h = System.Threading.Volatile.Read(ref _attrNames);
            if (h is null)
            {
                var list = new System.Collections.Generic.List<string>();
                h = new NameList(AttrFunction.TryStaticNames(Tokens, list) ? [.. list] : null);
                System.Threading.Volatile.Write(ref _attrNames, h);
            }

            return h.Names;
        }
    }

    /// <summary>The attribute reader for substitution, or null when the value has no <c>attr()</c> or is not yet made for an element.</summary>
    internal AttrScope? NewAttrScope() => NeedsAttrs && !AttrElement.IsNull ? new AttrScope(AttrElement.GetAttribute) : null;

    /// <summary>This value made for an element, so substitution can read its attributes. Styles are shared by value, so the caller interns the result per attribute signature.</summary>
    internal StyleValue ForElement(Node element) => new(PropertyId, CustomName, Tokens, Keyword, Declaration, Pending, _text) { NeedsAttrs = NeedsAttrs, AttrElement = element, RolledBackFrom = RolledBackFrom };

    /// <summary>For a value a rollback keyword (<c>revert</c>, <c>revert-layer</c>, <c>revert-rule</c>) chose: the declaration's value that held the keyword. The value itself is the declaration the rollback fell back to.</summary>
    internal StyleValue? RolledBackFrom { get; init; }

    /// <summary>
    /// A copy of this value as chosen by the rollback keyword in <paramref name="from"/>, which remembers it, so a style can say how the property was
    /// specified. Pass <c>this == from</c> when nothing was left to fall back to, which is the same as <c>unset</c>. <see cref="RollbackCache"/> keeps the copies.
    /// </summary>
    internal StyleValue RolledBack(StyleValue from) => ReferenceEquals(this, from)
        ? new StyleValue(PropertyId, CustomName, Tokens, CssWideKeyword.Unset, Declaration, false, _text) { RolledBackFrom = from }
        : new StyleValue(PropertyId, CustomName, Tokens, Keyword, Declaration, Pending, _text) { NeedsAttrs = NeedsAttrs, AttrElement = AttrElement, RolledBackFrom = from };

    /// <summary>This value with another keyword, for an <c>attr()</c> that substituted to a CSS-wide keyword.</summary>
    internal StyleValue WithKeyword(CssWideKeyword keyword) => new(PropertyId, CustomName, Tokens, keyword, Declaration, false, _text) { NeedsAttrs = false, FromAttr = true };

    /// <summary>The value as component values. Empty for an initial value the property table has no CSS text for.</summary>
    public ComponentValueList Tokens { get; }

    /// <summary>The value as CSS text, trimmed (after <c>var()</c> substitution).</summary>
    public string Text => _text ??= Tokens.Trimmed().Raw.ToString();

    /// <summary>Where the value was declared, or null for an initial value.</summary>
    public DeclarationSource? Source => Declaration?.Source;

    // What comparisons ask of the source, without making one: a source of a rule put into a sheet by itself takes that sheet's tree.
    internal StyleOrigin? Origin => Declaration?.Rule.Origin;

    internal bool IsImportant => Declaration?.Important ?? false;

    /// <summary>True when the value is the property's initial value (no declaration won, or <c>initial</c> was used).</summary>
    public bool IsInitial { get; internal init; }

    /// <summary>True when the value was taken from the parent (inherited, or by <c>inherit</c>).</summary>
    public bool IsInherited { get; internal init; }

    /// <inheritdoc />
    public override string ToString() => Text;
}

/// <summary>One element reported changed to <see cref="DocumentStyles.Restyle"/>.</summary>
/// <param name="NodeIndex">The element's <see cref="Node.Index"/> in the new document (the same as in the old one when <see cref="StyleChange.OldToNew"/> is null).</param>
/// <param name="AttributeNames">The names of the attributes that changed (added, removed or given another value), lower case; null means "any attribute may have changed".</param>
public readonly record struct ElementChange(int NodeIndex, IReadOnlyList<string>? AttributeNames = null);

/// <summary>What changed between the document a <see cref="DocumentStyles"/> was built for and the next one.</summary>
public sealed class StyleChange
{
    // Elements of the new document that lost the fullscreen flag by being removed, those that were put back included.
    internal IReadOnlyList<(int Index, FormStateKind Kind)>? EndedStates { get; set; }

    /// <summary>
    /// Elements to restyle, by index in the new document: elements whose attributes changed (name them in <see cref="ElementChange.AttributeNames"/>
    /// when known), and elements whose children or text changed. Without <see cref="OldToNew"/> the new document must have the same
    /// tree shape (same node indices, parents and kinds). With it, added, removed and moved elements are found by comparing the
    /// two trees, so they need not be listed.
    /// </summary>
    public IReadOnlyList<ElementChange> Elements { get; init; } = [];

    /// <summary>
    /// For a new document whose node indices differ from the old one (an edited document is parsed again): for each old node index,
    /// the index of the same node in the new document, or -1 when it was removed. Length must be the old node count. Null means
    /// the node indices are the same in both.
    /// </summary>
    public IReadOnlyList<int>? OldToNew { get; init; }

    /// <summary>True when any style sheet changed (a <c>style</c> element's text, a linked sheet's bytes, a <c>link</c> element added, removed or changed): the sheets are gathered again and only elements the changed rules reach are restyled.</summary>
    public bool SheetsChanged { get; init; }

    // Hosts, roots and slots (indexes in the new document) whose flat-tree children changed: the nodes restyled because the flat tree was rearranged.
    internal IReadOnlyList<int>? FlatSeeds { get; init; }

    // What a tree edit touched, when the caller knows exactly: used in place of comparing the two trees.
    internal ShapeSeed? Seed { get; init; }
}

/// <summary>The nodes (indexes in the new document) a tree edit touched directly.</summary>
internal sealed class ShapeSeed
{
    public required int[] Inserted { get; init; }

    public required int[] Moved { get; init; }

    /// <summary>The roots of the removed subtrees, as indexes in the old document.</summary>
    public required int[] Removed { get; init; }

    public required int[] Parents { get; init; }

    /// <summary>The places in the child lists where element siblings were added, removed or moved, or null when they are not known (the whole child list of each touched parent is then restyled).</summary>
    public ShapeGap[]? Gaps { get; init; }
}

/// <summary>A place in a child list an edit changed: the element siblings now on each side of it (indexes in the new document, -1 at the end of the list), and the local name of the element that came or went.</summary>
internal readonly record struct ShapeGap(int Before, int After, string? Type);

/// <summary>How a property's computed value was specified (see <see cref="ComputedStyle.GetSpecified(string)"/>).</summary>
public enum SpecifiedKind : byte
{
    /// <summary>No declaration won: the property has its initial value, or inherits it from the parent.</summary>
    None,

    /// <summary>A declaration with an ordinary value won. <see cref="SpecifiedValue.Origin"/> tells whether it is the user-agent's, the user's or the author's.</summary>
    Value,

    /// <summary>A declaration whose value is a system color keyword won (CSS Color 4 section 6.2); <see cref="SpecifiedValue.SystemColor"/> names it.</summary>
    SystemColor,

    /// <summary>A declaration whose value is a CSS-wide keyword won; <see cref="SpecifiedValue.Keyword"/> says which.</summary>
    CssWide,
}

/// <summary>
/// How the cascade's winning declaration for a property specified its value: what a renderer needs to apply CSS Color Adjustment 1 forced
/// colors, which treat a system color keyword and a CSS-wide keyword differently from an author's color.
/// </summary>
/// <param name="Kind">What kind of value won.</param>
/// <param name="Origin">The origin of the winning declaration; <see cref="StyleOrigin.UserAgent"/> when <paramref name="Kind"/> is <see cref="SpecifiedKind.None"/>. For a CSS-wide <c>revert</c> it is the origin of the declaration that said <c>revert</c>.</param>
/// <param name="IsImportant">True when the winning declaration is <c>!important</c>.</param>
/// <param name="Keyword">The CSS-wide keyword for <see cref="SpecifiedKind.CssWide"/>, otherwise <see cref="CssWideKeyword.None"/>.</param>
/// <param name="SystemColor">The system color keyword in its canonical spelling (<c>CanvasText</c>, <c>LinkText</c>, ...) for <see cref="SpecifiedKind.SystemColor"/>, otherwise null.</param>
public readonly record struct SpecifiedValue(SpecifiedKind Kind, StyleOrigin Origin, bool IsImportant, CssWideKeyword Keyword, string? SystemColor);
