using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Accessibility.Tree;

/// <summary>
/// The form state a tree reads from the style context's overrides, with the content attribute as the fallback: what a user or a script
/// changed (HTML 4.10.5.4 checkedness, 4.10.7 selectedness, 4.10.18.5 disabled) replaces what the markup says.
/// </summary>
internal static class FormReads
{
    /// <summary>Whether the control, fieldset, optgroup or option is disabled by its own state (not by an ancestor).</summary>
    public static bool Disabled(Node el, FormStateOverrides? form) => form?.GetDisabled(el) ?? el.HasAttribute("disabled");

    /// <summary>The selectedness an option has before the select's reset algorithm: the override, else the <c>selected</c> attribute.</summary>
    public static bool Selected(Node option, FormStateOverrides? form) => form?.GetChecked(option) ?? option.HasAttribute("selected");

    /// <summary>The value of an <c>input</c>: what a user or script set (HTML 4.10.5.4 dirty value), else the <c>value</c> attribute, or null when it has none.</summary>
    public static string? InputValue(Node input, FormStateOverrides? form) => form?.GetValue(input) ?? input.GetAttribute("value");

    /// <summary>The text a <c>textarea</c> holds: what a user or script set, else its content without the newline the parser drops after the start tag.</summary>
    public static string TextareaText(Node textarea, FormStateOverrides? form)
    {
        if (form?.GetValue(textarea) is { } set)
        {
            return set;
        }

        string t = textarea.TextContent ?? string.Empty;
        return t.StartsWith('\n') ? t[1..] : t;
    }

    /// <summary>Whether an option is disabled itself or by its optgroup (HTML 4.10.7, the "first option that is not disabled" step).</summary>
    public static bool OptionDisabled(Node option, FormStateOverrides? form) =>
        Disabled(option, form) || option.ParentElement is { IsNull: false } g && g.LocalName == "optgroup" && Disabled(g, form);
}
