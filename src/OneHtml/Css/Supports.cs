using System;
using System.Collections.Frozen;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace RecursiveAI.OneHtml.Css;

/// <summary>Hooks and choices for <c>@supports</c> evaluation.</summary>
public sealed class SupportsOptions
{
    /// <summary>The defaults: <c>selector()</c> is checked for syntax only.</summary>
    public static SupportsOptions Default { get; } = new();

    /// <summary>
    /// Decides <c>selector(...)</c> conditions from the selector's text (without the function wrapper). The selectors
    /// component supplies a real check; when null, the text only has to look like one complex selector (no top-level
    /// comma, no braces, strings or semicolons outside attribute brackets, not empty).
    /// </summary>
    public Func<string, bool>? SelectorSupported { get; init; }

    // Set while the style sheets of a quirks-mode document are read: CSS Values 4 appendix C and CSS Color 4 appendix B
    // make quirky values valid in an @supports rule there, though not in CSS.supports().
    internal bool Quirks { get; init; }
}

/// <summary>A parsed <c>@supports</c> condition (CSS Conditional 3 §6).</summary>
public sealed class SupportsCondition
{
    private readonly MqNode? _root;

    private SupportsCondition(MqNode? root, string text)
    {
        _root = root;
        Text = text;
    }

    /// <summary>False when the text is not a valid <c>&lt;supports-condition&gt;</c>; such a condition evaluates to false.</summary>
    public bool IsValid => _root is not null;

    /// <summary>The condition text, trimmed of whitespace. A condition that ends in a string broken by a newline keeps that one newline, so that the text tokenizes the same way when parsed again.</summary>
    public string Text { get; }

    // A condition has no nesting limit: it is parsed and evaluated without recursion, in time and memory in proportion to its length.
    private static readonly CssParseOptions AnyDepth = new() { MaxNestingDepth = int.MaxValue };

    /// <summary>
    /// Parses a condition. A bare declaration (<c>display: grid</c>) is accepted too, as <c>CSS.supports()</c> does. Blocks may nest to any
    /// depth; the input length and token limits of <see cref="CssParseOptions.Default"/> apply.
    /// </summary>
    /// <param name="text">The condition.</param>
    /// <param name="options">Evaluation options; null for the defaults.</param>
    public static SupportsCondition Parse(string text, SupportsOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Parse(CssTree.ParseComponentValueList(text, AnyDepth).Values, options);
    }

    /// <summary>Parses a condition from component values.</summary>
    /// <param name="values">The prelude of <c>@supports</c>.</param>
    /// <param name="options">Evaluation options; null for the defaults.</param>
    public static SupportsCondition Parse(ComponentValueList values, SupportsOptions? options = null)
    {
        options ??= SupportsOptions.Default;
        TokenRange r = TokenRange.Of(values).Trim();
        string text = r.RawText();
        if (!r.IsEmpty && r.Kind(r.To - 1) == CssTokenKind.BadString && r.Tree.Tokens[r.To - 1].End < r.Tree.Text.Length)
        {
            // CSS Syntax 4.3.5: a string ends at a newline, which is not part of it and makes it a bad-string. The newline
            // is the whitespace the trim just dropped; without it the text ends in an ordinary string cut off by the end
            // of the input, a different token, and the condition would read back differently.
            text += r.Tree.Text[r.Tree.Tokens[r.To - 1].End];
        }

        if (r.IsEmpty)
        {
            return new SupportsCondition(null, text);
        }

        MqNode? root = MediaQueryParser.ParseCondition(r, allowOr: true, (inner, raw) => Leaf(inner, raw, options), (rr, i, raw) => FunctionLeaf(rr, i, raw, options));
        if (root is null && r.Kind(r.From) is not (CssTokenKind.LeftParen or CssTokenKind.Function) && !r.IsIdent(r.From, "not"))
        {
            MqNode leaf = Leaf(r, text, options);
            root = leaf.Kind == MqKind.General ? null : leaf;
        }

        return new SupportsCondition(root, text);
    }

    /// <summary>Evaluates the condition. Unknown terms (<c>&lt;general-enclosed&gt;</c>) count as false, as does a condition that does not parse.</summary>
    public bool Evaluate() => _root is not null && MediaQueryParser.Evaluate(_root, MediaFeatures.Default) == Tri.True;

    private static MqNode Leaf(TokenRange inner, string raw, SupportsOptions options)
    {
        // ( <declaration> ): name ':' value ['!important']
        MqNode General() => new() { Kind = MqKind.General, Text = raw };
        int i = inner.SkipWs(inner.From);
        if (i >= inner.To || inner.Kind(i) != CssTokenKind.Ident)
        {
            return General();
        }

        string name = inner.IdentString(i);
        int colon = inner.SkipWs(i + 1);
        if (colon >= inner.To || inner.Kind(colon) != CssTokenKind.Colon)
        {
            return General();
        }

        TokenRange value = inner.Sub(colon + 1, inner.To).Trim();
        // Trailing !important is allowed and ignored.
        int end = value.To;
        int j = value.From;
        int bang = -1;
        while (j < value.To)
        {
            if (value.IsDelim(j, '!'))
            {
                bang = j;
            }

            j = value.Next(j);
        }

        if (bang >= 0)
        {
            int after = value.SkipWs(bang + 1);
            if (after >= value.To || !value.IsIdent(after, "important") || value.SkipWs(after + 1) < value.To)
            {
                return General();
            }

            end = bang;
        }

        TokenRange v = value.Sub(value.From, end).Trim();
        string css = raw;
        var list = new ComponentValueList(v.Tree, v.From, v.To);
        if (options.Quirks && PropertyTable.TryGet(name, out PropertyInfo? quirky))
        {
            QuirkyValues.Rewrite(quirky.Name, ref list);
        }

        bool supported = DeclarationSupport.IsSupported(name, list);
        return new MqNode { Kind = MqKind.Feature, Text = css, Leaf = () => supported };
    }

    private static MqNode? FunctionLeaf(TokenRange r, int i, string raw, SupportsOptions options)
    {
        string name = r.IdentString(i).AsciiLower();
        TokenRange inner = r.Inner(i);
        switch (name)
        {
            case "selector":
            {
                string selector = inner.Trim().RawText();
                bool ok = options.SelectorSupported is { } check ? check(selector) : LooksLikeComplexSelector(inner.Trim());
                return new MqNode { Kind = MqKind.Feature, Text = raw, Leaf = () => ok };
            }

            case "font-format":
            {
                bool ok = OneIdentIn(inner, FontFormats);
                return new MqNode { Kind = MqKind.Feature, Text = raw, Leaf = () => ok };
            }

            case "font-tech":
            {
                bool ok = OneIdentIn(inner, FontTechs);
                return new MqNode { Kind = MqKind.Feature, Text = raw, Leaf = () => ok };
            }

            case "at-rule":
            {
                TokenRange t = inner.Trim();
                bool ok = !t.IsEmpty && t.Kind(t.From) == CssTokenKind.AtKeyword && t.Next(t.From) == t.To && ValueKinds.In(AtRules, new CssToken(t.Tree, t.From).Value);
                return new MqNode { Kind = MqKind.Feature, Text = raw, Leaf = () => ok };
            }

            default:
                return null;
        }
    }

    // The font formats and technologies this library reports as supported: those a user agent that renders web fonts handles.
    private static readonly FrozenSet<string> FontFormats = ValueKinds.Set("collection", "opentype", "truetype", "woff", "woff2");
    private static readonly FrozenSet<string> FontTechs = ValueKinds.Set("features-opentype", "features-aat", "features-graphite", "variations", "palettes", "incremental-patch", "incremental-range", "incremental", "color-colrv0", "color-colrv1", "color-svg", "color-sbix", "color-cbdt");
    private static readonly FrozenSet<string> AtRules = ValueKinds.Set("media", "supports", "import", "namespace", "layer", "font-face", "keyframes", "page", "property", "container", "counter-style", "scope", "starting-style", "font-feature-values", "font-palette-values", "charset");

    private static bool OneIdentIn(TokenRange inner, FrozenSet<string> set)
    {
        TokenRange t = inner.Trim();
        return !t.IsEmpty && t.Kind(t.From) == CssTokenKind.Ident && t.Next(t.From) == t.To && ValueKinds.In(set, t.Name(t.From, out _));
    }

    // Syntax-only stand-in for selector(): one non-empty complex selector made of selector-looking tokens.
    private static bool LooksLikeComplexSelector(TokenRange t)
    {
        if (t.IsEmpty)
        {
            return false;
        }

        int i = t.From;
        while (i < t.To)
        {
            switch (t.Kind(i))
            {
                case CssTokenKind.Comma:
                case CssTokenKind.Semicolon:
                case CssTokenKind.QuotedString:
                case CssTokenKind.BadString:
                case CssTokenKind.BadUrl:
                case CssTokenKind.LeftBrace:
                case CssTokenKind.RightBrace:
                case CssTokenKind.RightParen:
                case CssTokenKind.RightBracket:
                case CssTokenKind.Number:
                case CssTokenKind.Percentage:
                case CssTokenKind.AtKeyword:
                    return false;
            }

            i = t.Next(i);
        }

        return true;
    }
}

/// <summary>Whether a declaration is supported (<c>@supports (property: value)</c>, <c>CSS.supports(property, value)</c>).</summary>
public static class DeclarationSupport
{
    /// <summary>
    /// The rule (CSS Conditional 3 §6.1, narrowed to what this library can check): custom properties accept any value; a
    /// property must be in the property table; CSS-wide keywords and values containing <c>var()</c> are accepted; a typed
    /// property (see <see cref="TypedProperties.IsTyped"/>) must parse with its typed parser; a shorthand with a grammar
    /// here must expand; a property whose value syntax is only keywords and simple types (<c>&lt;length&gt;</c>,
    /// <c>&lt;color&gt;</c>, ...) must match it; every other property is supported when its value is syntactically
    /// acceptable: non-empty, no bad strings or URLs, no stray closing brackets, no braces or semicolons at the top level.
    /// No document is involved, so the answer is that of standards mode: unitless lengths and hashless colours, which a
    /// quirks-mode document accepts in its declarations and <c>@supports</c> rules, are not supported here, as in
    /// <c>CSS.supports()</c>.
    /// </summary>
    /// <param name="property">The property name.</param>
    /// <param name="value">The value, without <c>!important</c>.</param>
    public static bool IsSupported(string property, ComponentValueList value) => Check(property, value, strict: true);

    /// <summary>
    /// Whether a style declaration setter (<c>style.top = "3"</c>, <c>setProperty</c>) takes the value on an element of a document in
    /// <paramref name="mode"/>, and what it stores. In quirks mode a unitless length or hashless hex colour is taken in the properties that
    /// have the quirk (Quirks Mode Standard 3.1 and 3.2) and stored with its unit or <c>#</c> (<c>3</c> as <c>3px</c>). As in Chrome 156, a
    /// value given to <c>color</c>, <c>background-color</c> or a single border side's colour that is, as a whole, 3 or 6 hex digits is
    /// that hex colour (<c>123</c> is <c>#123</c>, where a style sheet reads <c>#000123</c>); this asks for <paramref name="value"/> to be
    /// all of the text it was parsed from. In limited-quirks and standards mode the answer is that of
    /// <see cref="IsSupported(string, ComponentValueList)"/>. Not for <c>CSS.supports()</c> or Typed OM, which have no quirks.
    /// </summary>
    /// <param name="property">The property name.</param>
    /// <param name="value">The value, without <c>!important</c>.</param>
    /// <param name="mode">The mode of the element's document (<see cref="Document.Mode"/>).</param>
    /// <param name="stored">The value to keep: <paramref name="value"/> itself unless a quirk applied, then a newly parsed list. Also
    /// <paramref name="value"/> itself when the answer is false.</param>
    /// <exception cref="ArgumentNullException"><paramref name="property"/> is null.</exception>
    /// <exception cref="ArgumentException"><paramref name="value"/> is the default, uninitialized list.</exception>
    public static bool IsSupported(string property, ComponentValueList value, QuirksMode mode, out ComponentValueList stored)
    {
        ArgumentNullException.ThrowIfNull(property);
        stored = value;
        if (mode != QuirksMode.Quirks || !PropertyTable.TryGet(property, out PropertyInfo? info))
        {
            return IsSupported(property, value);
        }

        ComponentValueList read = value;
        if (!QuirkyValues.RewriteSetterColor(info.Name, ref read))
        {
            QuirkyValues.Rewrite(info.Name, ref read);
        }

        if (!IsSupported(property, read))
        {
            return false;
        }

        stored = read;
        return true;
    }

    // The cascade's parse-time check: the same rules without the value-definition matcher, so which declarations the cascade drops is unchanged.
    internal static bool IsSupportedForCascade(string property, ComponentValueList value) => Check(property, value, strict: false);

    private static bool Check(string property, ComponentValueList value, bool strict)
    {
        ArgumentNullException.ThrowIfNull(property);
        if (property.StartsWith("--", StringComparison.Ordinal))
        {
            TokenRange cv = TokenRange.Of(value).Trim();
            return property.Length > 2 && (cv.IsEmpty || SyntacticallyAcceptable(cv, allowBlocks: true)) && VarSubstitution.IsValidSyntax(value);
        }

        if (!PropertyTable.TryGet(property, out PropertyInfo? info))
        {
            return false;
        }

        LegacyValues.RewriteForm(property, ref value);
        TokenRange r = TokenRange.Of(value).Trim();
        if (r.IsEmpty)
        {
            return false;
        }

        // A legacy name with keywords of its own is judged by those alone.
        if (LegacyValues.IsRestricted(property))
        {
            return LegacyValues.TryRewrite(property, ref value) && VarSubstitution.IsValidSyntax(value);
        }

        bool hasVar = VarSubstitution.ContainsVar(value);
        if (!SyntacticallyAcceptable(r, allowBlocks: hasVar))
        {
            return false;
        }

        if (CssWideKeywords.Detect(value) != CssWideKeyword.None)
        {
            return true;
        }

        if (hasVar)
        {
            return VarSubstitution.IsValidSyntax(value);
        }

        if (QuirkyValues.HasBareNumber(PropertyTable.ResolveAlias(info).Name, r))
        {
            return false;
        }

        if (LegacyValues.IsMask(property))
        {
            return Shorthands.Expand(property, value).Status == ShorthandStatus.Expanded;
        }

        if (LegacyValues.IsMaskClip(property) && LegacyValues.IsMaskClipList(r))
        {
            return true;
        }

        // anchor() and anchor-size() are valid only in the properties CSS Anchor Positioning 1 names (sections 3.2 and 4.1), and must have the shape it gives.
        // The shorthands and typed offsets check their own components; any other property is judged with each function written as a length.
        if (AnchorFunctions.Contains(r))
        {
            PropertyInfo resolved = PropertyTable.ResolveAlias(info);
            AnchorUse use = AnchorFunctions.UseOf(resolved.Name);
            if (use == AnchorUse.None)
            {
                return false;
            }

            if (!info.IsShorthand && !TypedProperties.IsTyped(info.Name))
            {
                return AnchorFunctions.TrySubstitute(r, use, out string substituted) && Check(property, CssTree.ParseComponentValueList(substituted).Values, strict);
            }

            if (TypedProperties.IsTyped(info.Name))
            {
                return TypedProperties.IsValid(info.Name, value);
            }

            if (Shorthands.HasGrammar(info.Name))
            {
                return Shorthands.Expand(info.Name, value).Status == ShorthandStatus.Expanded;
            }
        }

        // attr(), env() and the other arbitrary substitution functions (CSS Values 5) stand for text this check cannot see, in any property and at any
        // depth, so such a value is supported when it is otherwise well formed. (The cascade check below keeps its own behaviour.)
        if (strict && ValueGrammar.HasArbitrarySubstitution(r))
        {
            return true;
        }

        // Value definitions written out where the table's entry cannot be matched as it stands decide the value when they can; the older
        // checks below decide the rest. A property browsers check at parse time is decided the same way in the cascade.
        PropertyInfo definedFor = PropertyTable.ResolveAlias(info);
        if (ValueGrammar.IsJudgedForQuirks(definedFor.Name) && IsPlainValue(definedFor.Name, r))
        {
            return true;
        }

        // Chrome 156 takes the three-part positions of background-position under -webkit-mask-position, and not under mask-position.
        string? written = info.Name == "-webkit-mask-position" ? "[ <position> | [ center | [ left | right ] <length-percentage>? ] && [ center | [ top | bottom ] <length-percentage>? ] ]#"
            : strict ? ValueGrammar.PropertyDefinition(definedFor.Name) : ValueGrammar.ParseTimeDefinition(definedFor.Name);
        if (written is { } definition)
        {
            switch (ValueGrammar.Validate(definition, r, 0))
            {
                // The math types do not follow progress() inside calc(): such a value is kept, as Chrome 156 keeps it.
                case ValueGrammar.Outcome.NoMatch:
                    return ValueGrammar.IsJudgedForQuirks(definedFor.Name) && ContainsProgress(r);
                case ValueGrammar.Outcome.Match:
                    return true;
            }
        }

        if (TypedProperties.IsTyped(info.Name) || info.Name is "content" or "clip-path" or "background-image" or "speak-as")
        {
            return TypedProperties.IsValid(info.Name, value);
        }

        PropertyInfo target = PropertyTable.ResolveAlias(info);
        if (target.Name is "font-variant-ligatures" or "font-variant-alternates" or "font-variant-numeric" or "font-variant-east-asian")
        {
            return Shorthands.IsFontVariantLonghand(target.Name, r);
        }

        if (target.Name is "grid-row-start" or "grid-row-end" or "grid-column-start" or "grid-column-end")
        {
            return Shorthands.IsGridLine(r);
        }

        if (AnimationGrammar.Handles(target.Name))
        {
            return AnimationGrammar.IsValid(target.Name, r);
        }

        if (info.IsShorthand && Shorthands.HasGrammar(info.Name))
        {
            return Shorthands.Expand(info.Name, value).Status == ShorthandStatus.Expanded;
        }

        if (target.Syntax is { } syntax)
        {
            // The legacy flexible box properties are small, fully defined grammars (Compatibility Standard section 5.2) whose integer ranges the keyword-and-type
            // check below does not enforce, and browsers drop a value outside them at parse time, so the cascade matches them against the full grammar. `scroll-marker-group` is matched the same way: its two keyword groups combine with `||`, which the keyword check below cannot see (CSS Overflow 5 section 3.1).
            if (target.Name.StartsWith("-webkit-box-", StringComparison.Ordinal) || target.Name is "-webkit-line-clamp" or "scroll-marker-group")
            {
                return ValueGrammar.Validate(ValueGrammar.PropertyDefinition(target.Name) ?? syntax, r, 0) != ValueGrammar.Outcome.NoMatch;
            }

            SimpleSyntax.Result result = SimpleSyntax.Validate(syntax, r);
            if (result != SimpleSyntax.Result.Unhandled)
            {
                return result == SimpleSyntax.Result.Valid;
            }

            // A grammar with sequences, groups, functions or repetition: match it as a value definition (CSS Values 4 section 2). A value
            // the matcher cannot decide (a type it does not know, a very long value) stays supported.
            if (AlignmentGrammar(target.Name) is { } alignment)
            {
                return ValueGrammar.Validate(alignment, r, 0) != ValueGrammar.Outcome.NoMatch;
            }

            if (strict)
            {
                return ValueGrammar.Validate(syntax, r, 0) != ValueGrammar.Outcome.NoMatch;
            }
        }

        return true;
    }

    // The box alignment properties, written out in full because their value definitions use multi-word types (<baseline-position>,
    // <overflow-position>? <self-position>) that the property table refers to without defining. Written from CSS Box Alignment 3 §6-§9
    // (current Editor's Draft: flow-start/flow-end, and `unsafe normal`/`safe normal` for the items and self properties), with `anchor-center`
    // on the *-self properties only (CSS Anchor Positioning 1 §3.3). A value outside them is invalid at parse time (CSS Cascade 5 §4.3).
    private const string SelfPosition = "center | start | end | self-start | self-end | flex-start | flex-end | flow-start | flow-end";
    private const string ContentPosition = "center | start | end | flex-start | flex-end | flow-start | flow-end";
    private const string ContentDistribution = "space-between | space-around | space-evenly | stretch";
    private const string Baseline = "[ first | last ]? baseline";
    private const string Overflow = "[ unsafe | safe ]";

    private static bool ContainsProgress(TokenRange r)
    {
        for (int i = r.From; i < r.To; i++)
        {
            if (r.IsFunction(i, "progress"))
            {
                return true;
            }
        }

        return false;
    }

    // The usual values of the properties judged in full for the unitless length quirk (a zero, a length, a percentage, a
    // common keyword), accepted without running the grammar, so that a cascade allocates no more for them.
    private static bool IsPlainValue(string property, TokenRange r)
    {
        if (r.Next(r.From) < r.To)
        {
            return false;
        }

        bool margin = property.StartsWith("margin-", StringComparison.Ordinal);
        bool border = property.StartsWith("border-", StringComparison.Ordinal);
        bool signed = margin || property is "text-indent" or "vertical-align" or "mask-position";
        switch (r.Kind(r.From))
        {
            case CssTokenKind.Number:
                return r.Number(r.From) == 0;
            case CssTokenKind.Percentage:
                return !border && (signed || r.Number(r.From) >= 0);
            case CssTokenKind.Dimension:
                return r.TryUnit(r.From, out CssUnit unit)
                    && (CssUnits.IsAbsoluteLength(unit) || CssUnits.IsFontRelative(unit) || CssUnits.IsViewportRelative(unit) || CssUnits.IsContainerRelative(unit))
                    && (signed || r.Number(r.From) >= 0);
            case CssTokenKind.Ident:
                return property switch
                {
                    "width" or "height" or "min-width" or "min-height" => r.IsIdent(r.From, "auto"),
                    "max-width" or "max-height" => r.IsIdent(r.From, "none"),
                    "vertical-align" => r.IsIdent(r.From, "baseline") || r.IsIdent(r.From, "middle") || r.IsIdent(r.From, "top") || r.IsIdent(r.From, "bottom"),
                    _ => (margin && r.IsIdent(r.From, "auto")) || (border && (r.IsIdent(r.From, "thin") || r.IsIdent(r.From, "medium") || r.IsIdent(r.From, "thick"))),
                };
            default:
                return false;
        }
    }

    internal static string? AlignmentGrammar(string name) => name switch
    {
        "align-items" => "normal | stretch | " + Baseline + " | " + Overflow + "? [ normal | " + SelfPosition + " ]",
        "justify-items" => "normal | stretch | " + Baseline + " | " + Overflow + "? [ normal | " + SelfPosition + " | left | right ] | legacy | legacy && [ left | right | center ]",
        "align-self" => "auto | " + Overflow + "? [ normal | " + SelfPosition + " ] | stretch | " + Baseline + " | anchor-center",
        "justify-self" => "auto | " + Overflow + "? [ normal | " + SelfPosition + " | left | right ] | stretch | " + Baseline + " | anchor-center",
        "align-content" => "normal | " + Baseline + " | " + ContentDistribution + " | " + Overflow + "? " + "[ " + ContentPosition + " ]",
        "justify-content" => "normal | " + ContentDistribution + " | " + Overflow + "? [ " + ContentPosition + " | left | right ]",
        _ => null,
    };

    internal static bool SyntacticallyAcceptable(TokenRange r, bool allowBlocks = false)
    {
        int i = r.From;
        while (i < r.To)
        {
            switch (r.Kind(i))
            {
                case CssTokenKind.BadString:
                case CssTokenKind.BadUrl:
                case CssTokenKind.Semicolon:
                case CssTokenKind.RightBrace:
                case CssTokenKind.RightParen:
                case CssTokenKind.RightBracket:
                    return false;
                case CssTokenKind.LeftBrace when !allowBlocks:
                    return false;
                case CssTokenKind.Delim when r.IsDelim(i, '!'):
                    return false;
            }

            i = r.Next(i);
        }

        return true;
    }
}

/// <summary>
/// Checks a value against a value-definition syntax that is only a list of keywords and simple types joined by
/// <c>|</c> (for example <c>auto | &lt;length-percentage [0,∞]&gt;</c>). Anything more complex is reported as unhandled.
/// </summary>
internal static partial class SimpleSyntax
{
    public enum Result : byte
    {
        Unhandled,
        Valid,
        Invalid,
    }

    [GeneratedRegex(@"^[A-Za-z][A-Za-z0-9-]*$", RegexOptions.CultureInvariant)]
    private static partial Regex KeywordRegex();
    [GeneratedRegex(@"^<([a-z-]+)(?:\s*\[(-?[0-9.]+|-∞),\s*(-?[0-9.]+|∞)\])?>$", RegexOptions.CultureInvariant)]
    private static partial Regex TypeRefRegex();

    // The alternatives of a syntax that this check can answer, or null. The syntaxes are those of the property table, so each is
    // taken apart once for the process: a cascade asks for every declaration it parses.
    private static readonly ConcurrentDictionary<string, Parsed?> s_parsed = new(StringComparer.Ordinal);

    private sealed record Parsed((string Name, bool NonNegative)[] Types, string[] Keywords);

    private static Parsed? Parse(string syntax)
    {
        if (syntax.Length > 400)
        {
            return null;
        }

        var types = new List<(string Name, bool NonNegative)>();
        var keywords = new List<string>();
        foreach (string alt in syntax.Split('|', StringSplitOptions.TrimEntries))
        {
            if (KeywordRegex().IsMatch(alt))
            {
                keywords.Add(alt);
                continue;
            }

            Match m = TypeRefRegex().Match(alt);
            if (!m.Success)
            {
                return null;
            }

            string name = m.Groups[1].Value;
            if (!Supported(name))
            {
                return null;
            }

            types.Add((name, m.Groups[2].Success && m.Groups[2].Value == "0"));
        }

        return new Parsed([.. types], [.. keywords]);
    }

    public static Result Validate(string syntax, TokenRange r)
    {
        if (s_parsed.GetOrAdd(syntax, Parse) is not { } parsed)
        {
            return Result.Unhandled;
        }

        ((string Name, bool NonNegative)[] types, string[] keywords) = parsed;

        if (r.Next(r.From) != r.To)
        {
            return Result.Invalid; // all alternatives here are single component values
        }

        int i = r.From;
        if (r.Kind(i) == CssTokenKind.Ident)
        {
            ReadOnlySpan<char> w = r.Name(i, out _);
            foreach (string k in keywords)
            {
                if (w.Equals(k, StringComparison.OrdinalIgnoreCase))
                {
                    return Result.Valid;
                }
            }

            if (Array.Exists(types, t => t.Name is "custom-ident" or "dashed-ident" or "ident"))
            {
                return CssWideKeywords.FromName(w) == CssWideKeyword.None ? Result.Valid : Result.Invalid;
            }
        }

        foreach ((string name, bool nonNegative) in types)
        {
            if (Matches(name, nonNegative, r, i))
            {
                return Result.Valid;
            }
        }

        return Result.Invalid;
    }

    internal static bool Supported(string name) => name is "length" or "length-percentage" or "percentage" or "number" or "integer" or "color"
        or "time" or "angle" or "resolution" or "string" or "url" or "custom-ident" or "dashed-ident" or "ident" or "flex" or "frequency"
        or "zero" or "alpha-value" or "image" or "angle-percentage";

    internal static bool Matches(string type, bool nonNegative, TokenRange r, int i)
    {
        QuantityKinds nn = nonNegative ? QuantityKinds.NonNegative : 0;
        switch (type)
        {
            case "length": return CssQuantity.TryParse(r, i, QuantityKinds.Length | QuantityKinds.UnitlessZeroLength | nn, null, out _, out _);
            case "length-percentage": return CssQuantity.TryParse(r, i, QuantityKinds.LengthPercentage | QuantityKinds.UnitlessZeroLength | nn, null, out _, out _);
            case "percentage": return CssQuantity.TryParse(r, i, QuantityKinds.Percentage | nn, null, out _, out _);
            case "number": return CssQuantity.TryParse(r, i, QuantityKinds.Number | nn, null, out _, out _);
            case "alpha-value": return CssQuantity.TryParse(r, i, QuantityKinds.Number | QuantityKinds.Percentage, null, out _, out _);
            case "integer": return CssQuantity.TryParse(r, i, QuantityKinds.Number | QuantityKinds.IntegerOnly | nn, null, out _, out _);
            case "time": return CssQuantity.TryParse(r, i, QuantityKinds.Time | nn, null, out _, out _);
            case "angle": return CssQuantity.TryParse(r, i, QuantityKinds.Angle | QuantityKinds.UnitlessZeroLength, null, out _, out _) || (r.Kind(i) == CssTokenKind.Number && r.Number(i) == 0);
            case "angle-percentage": return CssQuantity.TryParse(r, i, QuantityKinds.Angle | QuantityKinds.Percentage, null, out _, out _);
            case "frequency": return CssQuantity.TryParse(r, i, QuantityKinds.Frequency | nn, null, out _, out _);
            case "resolution": return CssQuantity.TryParse(r, i, QuantityKinds.Resolution | nn, null, out _, out _);
            case "flex": return CssQuantity.TryParse(r, i, QuantityKinds.Flex | nn, null, out _, out _);
            case "zero": return r.Kind(i) == CssTokenKind.Number && r.Number(i) == 0;
            case "color": return ValueKinds.Color(r, i) > 0;
            case "string": return r.Kind(i) == CssTokenKind.QuotedString;
            case "url": return r.Kind(i) == CssTokenKind.Url || r.IsFunction(i, "url");
            case "image": return ValueKinds.Image(r, i) > 0;
            default: return false;
        }
    }
}
