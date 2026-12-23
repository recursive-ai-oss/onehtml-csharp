using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The media type of the output being styled (Media Queries 5 §2.1). Deprecated types never match.</summary>
public enum MediaType : byte
{
    /// <summary>Screen output.</summary>
    Screen,

    /// <summary>Print output.</summary>
    Print,
}

/// <summary><c>prefers-color-scheme</c>.</summary>
public enum PrefersColorScheme : byte
{
    /// <summary><c>light</c>.</summary>
    Light,

    /// <summary><c>dark</c>.</summary>
    Dark,
}

/// <summary><c>prefers-reduced-motion</c>, <c>prefers-reduced-transparency</c> and <c>prefers-reduced-data</c>.</summary>
public enum PrefersReduced : byte
{
    /// <summary><c>no-preference</c>.</summary>
    NoPreference,

    /// <summary><c>reduce</c>.</summary>
    Reduce,
}

/// <summary><c>prefers-contrast</c>.</summary>
public enum PrefersContrast : byte
{
    /// <summary><c>no-preference</c>.</summary>
    NoPreference,

    /// <summary><c>more</c>.</summary>
    More,

    /// <summary><c>less</c>.</summary>
    Less,

    /// <summary><c>custom</c>.</summary>
    Custom,
}

/// <summary>Whether the primary input can hover (<c>hover</c>, <c>any-hover</c>).</summary>
public enum HoverCapability : byte
{
    /// <summary><c>none</c>.</summary>
    None,

    /// <summary><c>hover</c>.</summary>
    Hover,
}

/// <summary>The accuracies of a set of pointing devices (<c>any-pointer</c>): each member present is one the host has.</summary>
[System.Flags]
public enum PointerCapabilities : byte
{
    /// <summary>No pointing device (<c>any-pointer: none</c>).</summary>
    None = 0,

    /// <summary>At least one coarse pointer, such as a touchscreen.</summary>
    Coarse = 1,

    /// <summary>At least one fine pointer, such as a mouse.</summary>
    Fine = 2,
}

/// <summary>The pointing device accuracy (<c>pointer</c>, <c>any-pointer</c>).</summary>
public enum PointerCapability : byte
{
    /// <summary><c>none</c>.</summary>
    None,

    /// <summary><c>coarse</c>.</summary>
    Coarse,

    /// <summary><c>fine</c>.</summary>
    Fine,
}

/// <summary>The media-feature values a media query is evaluated against: the media half of the style context (CSS Media Queries 5 §4 to §7). Immutable; change a value with <c>with</c>.</summary>
public sealed record MediaFeatures
{
    /// <summary>1280×720 px, 1 device pixel per CSS pixel, screen, light scheme, no preferences, a hover-capable fine pointer, no script.</summary>
    public static MediaFeatures Default { get; } = new();

    /// <summary>Screen or print.</summary>
    public MediaType Type { get; init; } = MediaType.Screen;

    /// <summary>Viewport width in CSS px (<c>width</c>, and <c>device-width</c>).</summary>
    public double Width { get; init; } = 1280;

    /// <summary>Viewport height in CSS px (<c>height</c>, and <c>device-height</c>).</summary>
    public double Height { get; init; } = 720;

    /// <summary>Device pixels per CSS pixel (<c>resolution</c>).</summary>
    public double DevicePixelRatio { get; init; } = 1;

    /// <summary><c>prefers-color-scheme</c>.</summary>
    public PrefersColorScheme ColorScheme { get; init; } = PrefersColorScheme.Light;

    /// <summary><c>prefers-reduced-motion</c>.</summary>
    public PrefersReduced ReducedMotion { get; init; } = PrefersReduced.NoPreference;

    /// <summary><c>prefers-reduced-transparency</c>.</summary>
    public PrefersReduced ReducedTransparency { get; init; } = PrefersReduced.NoPreference;

    /// <summary><c>prefers-reduced-data</c>.</summary>
    public PrefersReduced ReducedData { get; init; } = PrefersReduced.NoPreference;

    /// <summary><c>prefers-contrast</c>.</summary>
    public PrefersContrast Contrast { get; init; } = PrefersContrast.NoPreference;

    /// <summary><c>forced-colors: active</c> when true, <c>none</c> otherwise.</summary>
    public bool ForcedColors { get; init; }

    /// <summary><c>hover</c>.</summary>
    public HoverCapability Hover { get; init; } = HoverCapability.Hover;

    /// <summary><c>any-hover</c>: <see cref="HoverCapability.Hover"/> when any input device of the host can hover, whatever the primary one does
    /// (Media Queries 4 section 5.4), so a host with a touchscreen as its primary input and a mouse sets <see cref="HoverCapability.Hover"/> here and
    /// <see cref="HoverCapability.None"/> in <see cref="Hover"/>.</summary>
    public HoverCapability AnyHover { get; init; } = HoverCapability.Hover;

    /// <summary><c>pointer</c>.</summary>
    public PointerCapability PrimaryPointer { get; init; } = PointerCapability.Fine;

    /// <summary><c>any-pointer</c> as a single device: setting it is the same as setting <see cref="AnyPointers"/> to that one accuracy.
    /// Reads the most accurate member of <see cref="AnyPointers"/>.</summary>
    public PointerCapability AnyPointer
    {
        get => AnyPointers.HasFlag(PointerCapabilities.Fine) ? PointerCapability.Fine : AnyPointers.HasFlag(PointerCapabilities.Coarse) ? PointerCapability.Coarse : PointerCapability.None;
        init => AnyPointers = value switch { PointerCapability.Fine => PointerCapabilities.Fine, PointerCapability.Coarse => PointerCapabilities.Coarse, _ => PointerCapabilities.None };
    }

    /// <summary><c>any-pointer</c> as the set of the host's pointing devices (Media Queries 4 section 5.3): with a mouse and a touchscreen,
    /// <c>(any-pointer: fine)</c> and <c>(any-pointer: coarse)</c> both match, and <c>none</c> matches only when the set is empty.
    /// Defaults to a fine pointer.</summary>
    public PointerCapabilities AnyPointers { get; init; } = PointerCapabilities.Fine;

    /// <summary>Bits per color component (<c>color</c>); 8 by default, 0 for a monochrome device.</summary>
    public int ColorBits { get; init; } = 8;

    /// <summary><c>scripting</c> (Media Queries 5): <c>none</c> (the default, because the library runs no script), <c>initial-only</c> or <c>enabled</c>.
    /// A host that runs scripts sets it, so that <c>(scripting: none)</c> rules stop applying.</summary>
    /// <remarks>
    /// <c>(scripting)</c> alone is true for <c>initial-only</c> and <c>enabled</c>, so both also get the user-agent rule that hides <c>noscript</c>.
    /// The keyword is matched ASCII case-insensitively and reads back in lowercase; any other value, null included, is taken as <c>none</c>.
    /// This affects style only: how <c>noscript</c> content is parsed is <see cref="ParseOptions.ScriptingEnabled"/>, which is set separately.
    /// </remarks>
    public string Scripting
    {
        get => _scripting;
        init => _scripting = value?.AsciiLower() switch { "enabled" => "enabled", "initial-only" => "initial-only", _ => "none" };
    }

    private readonly string _scripting = "none";
}

/// <summary>How the focused element received focus; it decides <c>:focus-visible</c> (HTML 4.16.3 and Selectors 4 §10.3).</summary>
public enum FocusSource : byte
{
    /// <summary>Keyboard (or script-driven) focus: <c>:focus-visible</c> matches the focused element.</summary>
    Keyboard,

    /// <summary>Focus from a pointing device: <c>:focus-visible</c> matches only text-entry controls and editing hosts, as Chrome documents it.</summary>
    PointingDevice,
}

/// <summary>
/// Everything a style computation depends on that is not the document: the media features and one browser-realistic
/// interaction state (at most one focused element, one hovered element, optionally an active element and a
/// <c>:target</c>). Immutable; make a variant with <c>with</c>. New members get defaults, so callers that build a context
/// from <see cref="Default"/> keep working when they are added. Node handles must belong to the document the context is
/// used with. Script-driven states are invisible, so state results are "CSS only".
/// </summary>
public sealed record StyleContext
{
    /// <summary>A 1280×720 light-scheme screen with no preferences and nothing focused, hovered, active or targeted.</summary>
    public static StyleContext Default { get; } = new();

    /// <summary>The media features.</summary>
    public MediaFeatures Media { get; init; } = MediaFeatures.Default;

    /// <summary>
    /// What the computed <c>font-family</c> reads when no declaration sets it: the platform's default family, which CSS Fonts 4 section 2.1 leaves to the
    /// user agent. <c>"Times New Roman"</c> by default, as headless Chrome reports on Linux; a host with other platform fonts sets its own. The text is
    /// returned as given (quote a name that needs it).
    /// </summary>
    public string DefaultFontFamily { get; init; } = "\"Times New Roman\"";

    private IReadOnlyList<RegisteredProperty> _registered = [];

    /// <summary>
    /// The custom properties registered through the API (<c>CSS.registerProperty</c>), in registration order. Empty by default. An <c>@property</c>
    /// rule of the same name in a style sheet is overridden by the registration here. Make a context with <see cref="WithRegisteredProperties(IEnumerable{ValueTuple{string, string, bool, string}})"/>.
    /// </summary>
    public IReadOnlyList<RegisteredProperty> RegisteredProperties { get => _registered; init => _registered = value ?? []; }

    /// <summary>
    /// The same context with these custom properties registered (CSS Properties and Values API 1, <c>CSS.registerProperty</c>); it replaces any earlier
    /// registrations of the context. A property that is registered computes typed values, inherits only when told to, and starts from its initial value.
    /// </summary>
    /// <param name="properties">The registrations: name (<c>--x</c>), syntax string (<c>&lt;length&gt;</c>, <c>*</c>, ...), whether it inherits, and the initial value (required unless the syntax is <c>*</c>).</param>
    /// <exception cref="ArgumentException">A registration is invalid, or a name is registered twice.</exception>
    public StyleContext WithRegisteredProperties(IEnumerable<(string Name, string Syntax, bool Inherits, string? InitialValue)> properties)
    {
        ArgumentNullException.ThrowIfNull(properties);
        var list = new List<RegisteredProperty>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach ((string name, string syntax, bool inherits, string? initial) in properties)
        {
            RegisteredProperty p = RegisteredProperty.Create(name, syntax, inherits, initial);
            if (!seen.Add(p.Name))
            {
                throw new ArgumentException("The property " + p.Name + " is registered twice.", nameof(properties));
            }

            list.Add(p);
        }

        return this with { RegisteredProperties = list };
    }

    /// <summary>The same context with these registrations (already validated, for example from <see cref="RegisteredProperty.Create"/>).</summary>
    /// <param name="properties">The registrations.</param>
    public StyleContext WithRegisteredProperties(IReadOnlyList<RegisteredProperty> properties) => this with { RegisteredProperties = properties };

    /// <summary>
    /// The content-box sizes of the query containers, measured by the caller's layout (CSS Conditional 5). Empty by default: size queries are unknown and
    /// <c>cq*</c> units use the small viewport. The nodes must belong to the document the context is used with.
    /// </summary>
    public ContainerSizes ContainerSizes { get; init; } = ContainerSizes.Empty;

    /// <summary>
    /// What <c>env()</c> reads (CSS Environment Variables 1): the safe-area and keyboard insets, the title-bar area of a window-controls-overlay app and the like.
    /// <see cref="EnvironmentValues.Default"/> by default, which is a plain rectangular window. A host that knows better (a phone with system bars, an on-screen
    /// keyboard, a window that draws into its title bar) sets the values it has; a value that changes restyles only the elements whose style read <c>env()</c>
    /// (see <see cref="DocumentStyles.WithContext"/> and <see cref="LiveDocumentStyles.ApplyEnvironment"/>). It is used by style and custom property values
    /// and by <c>calc()</c> and the other math functions inside them; it is not read by media queries, container queries or <c>@keyframes</c>, as in Chrome.
    /// </summary>
    public EnvironmentValues Environment { get; init; } = EnvironmentValues.Default;

    /// <summary>The same context with one environment variable (without indices) set; see <see cref="EnvironmentValues.With(string, string)"/>.</summary>
    /// <param name="name">The variable name, for example <c>safe-area-inset-top</c>.</param>
    /// <param name="value">The CSS text, for example <c>24px</c>.</param>
    /// <exception cref="ArgumentException">The name or value is not usable.</exception>
    public StyleContext WithEnvironmentVariable(string name, string value) => this with { Environment = Environment.With(name, value) };

    /// <summary>The same context with other environment values.</summary>
    /// <param name="values">The values; they replace the current ones.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is null.</exception>
    public StyleContext WithEnvironment(EnvironmentValues values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return this with { Environment = values };
    }

    /// <summary>The same context with other container sizes.</summary>
    /// <param name="sizes">The sizes; they replace the current ones.</param>
    /// <exception cref="ArgumentNullException"><paramref name="sizes"/> is null.</exception>
    public StyleContext WithContainerSizes(ContainerSizes sizes)
    {
        ArgumentNullException.ThrowIfNull(sizes);
        return this with { ContainerSizes = sizes };
    }

    /// <summary>The focused element (<c>:focus</c>, and <c>:focus-within</c> on it and its ancestors); the null node for none.</summary>
    public Node Focus { get; init; }

    /// <summary>How <see cref="Focus"/> was given; <see cref="FocusSource.Keyboard"/> by default.</summary>
    public FocusSource FocusSource { get; init; }

    /// <summary>The hovered element: it and its ancestors match <c>:hover</c>, and so does the control of a hovered <c>label</c>.</summary>
    public Node Hover { get; init; }

    /// <summary>The element being activated (<c>:active</c>); it and its ancestors match, and so does the control of an activated <c>label</c>.</summary>
    public Node Active { get; init; }

    /// <summary>The element the URL fragment names (<c>:target</c>; <c>:target-within</c> on its ancestors).</summary>
    public Node Target { get; init; }

    /// <summary>
    /// The scroll target whose scroll marker is the current one (<c>:target-current</c>, CSS Overflow 5 section 3.3.1); the null node for none. The host
    /// that scrolls says which one it is. Only that element matches, and its <c>::scroll-marker</c> in a rule such as <c>::scroll-marker:target-current</c>.
    /// </summary>
    public Node TargetCurrent { get; init; }

    private NodeSet _targetCurrentSet = NodeSet.Empty;

    /// <summary>
    /// Every scroll target whose scroll marker is the current one of its group (CSS Overflow 5 section 3.3.1), for a page with several scroll marker groups, each with a
    /// current marker of its own. Empty by default; null reads as empty. Each named element matches <c>:target-current</c> (and so does its <c>::scroll-marker</c> in
    /// <c>::scroll-marker:target-current</c>), no ancestors do. <see cref="TargetCurrent"/> is the one-element case and adds to this set; both may be used. The nodes
    /// must belong to the document the context is used with. Reading it gives the set sorted by document order, without duplicates.
    /// </summary>
    public IReadOnlyCollection<Node> TargetCurrentSet { get => _targetCurrentSet; init => _targetCurrentSet = NodeSet.From(value); }

    /// <summary>The same context with exactly these elements as current scroll targets (<see cref="TargetCurrentSet"/>).</summary>
    /// <param name="elements">The elements; null or empty clears the set.</param>
    public StyleContext WithTargetCurrentSet(IEnumerable<Node>? elements) => this with { TargetCurrentSet = NodeSet.From(elements) };

    private ScrollButtonSet _disabledScrollButtons = ScrollButtonSet.Empty;

    /// <summary>
    /// The scroll buttons that are disabled, as (scroll container, <c>PseudoElementKind.ScrollButtonUp</c> to <c>ScrollButtonNext</c>) pairs (CSS Overflow 5 section 3.4). A scroll button is disabled
    /// when its scroll container cannot scroll that way, which only layout knows, so the host says. Empty by default, so every scroll button is enabled. In
    /// <see cref="DocumentStyles.GetPseudoStyle(Node, PseudoElementKind)"/> the <c>:disabled</c> after <c>::scroll-button()</c> matches the pairs named here and <c>:enabled</c> matches all others; the
    /// pairs name the direction the host resolved (for a button written as <c>::scroll-button(*)</c> or by its logical direction the host names the kind it asks for). Reading gives the
    /// pairs sorted by element index then kind, without duplicates. The nodes must belong to the document the context is used with. Not interaction state: it does not change
    /// <see cref="HasInteractionState"/> or <see cref="WithoutInteraction"/>.
    /// </summary>
    /// <exception cref="ArgumentException">(Setting) a kind is not a scroll button kind.</exception>
    public IReadOnlyCollection<(Node Element, PseudoElementKind Kind)> DisabledScrollButtons { get => _disabledScrollButtons; init => _disabledScrollButtons = ScrollButtonSet.From(value); }

    /// <summary>The same context with exactly these scroll buttons disabled (<see cref="DisabledScrollButtons"/>); null or empty enables every one.</summary>
    /// <param name="buttons">The (element, kind) pairs; null nodes and duplicates are ignored.</param>
    /// <exception cref="ArgumentException">A kind is not one of <c>PseudoElementKind.ScrollButtonUp</c> to <c>ScrollButtonNext</c>.</exception>
    public StyleContext WithDisabledScrollButtons(IEnumerable<(Node Element, PseudoElementKind Kind)>? buttons) => this with { DisabledScrollButtons = ScrollButtonSet.From(buttons) };

    private FormStateOverrides _formState = FormStateOverrides.Empty;

    /// <summary>
    /// Which links the user has visited, as the host knows it: called with an <c>a</c> or <c>area</c> element that has an <c>href</c>, it says whether the
    /// link's target is in the history (the host resolves the <c>href</c> against the document's base URL). Null means no link is visited. The function may be
    /// called from any thread that reads styles and must not change the document. Only <see cref="DocumentStyles.GetVisitedStyle"/> uses it: every other style
    /// and every selector match treats all links as unvisited, so a page's rules and scripts cannot learn the history (HTML Standard 4.16.3; Selectors 4 section 8.3).
    /// Changing it needs a new context, as every other field does.
    /// </summary>
    public Func<Node, bool>? VisitedLinks
    {
        get => _visitedLinks;
        init
        {
            _visitedLinks = value;
            _visitedSet = null;
        }
    }

    private Func<Node, bool>? _visitedLinks;

    // The elements behind VisitedLinks when it was given as a set: a restyle moves them to the new document's nodes.
    private NodeSet? _visitedSet;

    internal NodeSet? VisitedSet => _visitedSet;

    /// <summary>The same context with this visited-link function (<see cref="VisitedLinks"/>); null clears it.</summary>
    /// <param name="visited">Says whether a link element's target was visited.</param>
    public StyleContext WithVisitedLinks(Func<Node, bool>? visited) => this with { VisitedLinks = visited };

    /// <summary>The same context with exactly these link elements visited (<see cref="VisitedLinks"/>); null or empty clears it.</summary>
    /// <param name="links">The visited <c>a</c> and <c>area</c> elements of the document. A restyle of a changed document keeps the same elements in the set, as it does the hovered one, and drops those that are gone.</param>
    public StyleContext WithVisitedLinks(IEnumerable<Node>? links)
    {
        NodeSet set = NodeSet.From(links);
        StyleContext context = this with { VisitedLinks = set.Count == 0 ? null : n => set.Contains(n.Index) };
        context._visitedSet = set.Count == 0 ? null : set;
        return context;
    }

    /// <summary>True for the context of the pass that computes how visited links paint; set only by <see cref="DocumentStyles.GetVisitedStyle"/>.</summary>
    internal bool VisitedPass { get; init; }

    /// <summary>
    /// Form state that differs from the document's attributes: checkboxes and radio buttons the user toggled, controls a script disabled,
    /// tri-state checkboxes. Any number of elements. <see cref="FormStateOverrides.Empty"/> by default (a null value reads as empty); its elements
    /// must belong to the document the context is used with. See <see cref="FormStateOverrides"/> for what follows from it. The accessibility tree reads the same overrides (checkedness, selectedness, disabled state and values).
    /// </summary>
    public FormStateOverrides FormState { get => _formState; init => _formState = value ?? FormStateOverrides.Empty; }

    /// <summary>True when any element has a form-state override.</summary>
    public bool HasFormState => !_formState.IsEmpty;

    /// <summary>True when any of focus, hover, active, target or target-current is set.</summary>
    public bool HasInteractionState => !Focus.IsNull || !Hover.IsNull || !Active.IsNull || !Target.IsNull || !TargetCurrent.IsNull || _targetCurrentSet.Count > 0;

    /// <summary>A length context for the viewport of <see cref="Media"/> with the usual 16px initial font size.</summary>
    public LengthContext CreateLengthContext() => LengthContext.Default with { ViewportWidth = Media.Width, ViewportHeight = Media.Height };

    /// <summary>The same context with other media features.</summary>
    /// <param name="media">The features.</param>
    public StyleContext WithMedia(MediaFeatures media) => this with { Media = media };

    /// <summary>The same context with this element focused.</summary>
    /// <param name="element">The focused element, or the null node to clear focus.</param>
    /// <param name="source">How it got focus.</param>
    public StyleContext WithFocus(Node element, FocusSource source = FocusSource.Keyboard) => this with { Focus = element, FocusSource = source };

    /// <summary>The same context with other form-state overrides.</summary>
    /// <param name="formState">The overrides; they replace the current ones.</param>
    public StyleContext WithFormState(FormStateOverrides formState) => this with { FormState = formState };

    /// <summary>The same context with this element hovered (the null node clears it).</summary>
    /// <param name="element">The hovered element.</param>
    public StyleContext WithHover(Node element) => this with { Hover = element };

    /// <summary>The same context without any focus, hover, active or target state (form-state overrides stay).</summary>
    public StyleContext WithoutInteraction() => this with { Focus = default, Hover = default, Active = default, Target = default, TargetCurrent = default, TargetCurrentSet = NodeSet.Empty, FocusSource = FocusSource.Keyboard };

    /// <summary>
    /// The interaction state for the selector matcher, or null when there is none. <c>:focus-visible</c> matches after
    /// keyboard focus, and after pointer focus only on text-entry controls and editing hosts (Chrome's documented rule).
    /// The control of a hovered or activated <c>label</c> is added so that it matches too (HTML 4.16.3).
    /// </summary>
    internal InteractionState? ToInteractionState()
    {
        if (!HasInteractionState && !HasFormState && _disabledScrollButtons.Count == 0 && !VisitedPass)
        {
            return null;
        }

        var state = new InteractionState
        {
            Focus = Focus,
            FocusVisible = !Focus.IsNull && (FocusSource == FocusSource.Keyboard || ElementState.IsTextEntryOrEditingHost(Focus)),
            Hover = Hover,
            HoverControl = LabelControl.Of(Hover),
            Active = Active,
            ActiveControl = LabelControl.Of(Active),
            Target = Target,
            TargetCurrent = TargetCurrent,
            TargetCurrentNodes = _targetCurrentSet.Count > 0 ? _targetCurrentSet : null,
            FormState = HasFormState ? _formState : null,
            VisitedPass = VisitedPass,
            VisitedLinks = VisitedPass ? VisitedLinks : null,
        };
        if (_disabledScrollButtons.Count > 0)
        {
            state.SetDisabledScrollButtons(_disabledScrollButtons.Keys);
        }

        return state;
    }
}
