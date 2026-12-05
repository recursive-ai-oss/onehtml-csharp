using System;
using RecursiveAI.OneHtml.Dom;
using RecursiveAI.OneHtml.Events;
using RecursiveAI.OneHtml.Selectors;

namespace RecursiveAI.OneHtml.Mutation;

// Form control state on the node: checkedness and selectedness with their dirty flag, and reset.
public readonly partial struct MutableNode
{
    /// <summary>
    /// The checkedness of an <c>input</c> (<c>input.checked</c>) or the selectedness of an <c>option</c> (<c>option.selected</c>), HTML 4.10.5.4 and 4.10.7.
    /// It is kept on the node apart from the <c>checked</c> and <c>selected</c> content attributes: while the dirty checkedness flag is false it follows
    /// the attribute (adding the attribute checks the control, removing it unchecks it); setting it here sets the flag, after which the attribute
    /// no longer changes it. <c>:checked</c> in the cascade and the accessibility tree read this value, not the attribute, when the document's
    /// form state is passed to them (<see cref="MutableDocument.GetFormStateOverrides"/>).
    /// </summary>
    /// <remarks>
    /// Setting it to true on a radio button unchecks the other buttons of its group (the same tree, form owner and non-empty name); on an
    /// option of a single-choice <c>select</c> it deselects the others. Setting it to false changes only this element. Reading it on another kind of element gives false.
    /// </remarks>
    /// <exception cref="DomException">The node was released.</exception>
    /// <exception cref="ArgumentException">Setting it on an element that is neither an <c>input</c> nor an <c>option</c>.</exception>
    public bool Checked
    {
        get
        {
            int s = D.Check(this);
            if (!IsHtmlNamed(s, N.Input) && !IsHtmlNamed(s, N.Option))
            {
                return false;
            }

            if (D.FormFlag(this, FormStateKind.Checked) is { } v)
            {
                return v;
            }

            return IsHtmlNamed(s, N.Input) ? HasAttribute("checked") : ElementState.IsChecked(D.LiveNode(this), D.CurrentFormOverrides());
        }
        set
        {
            int s = D.Check(this);
            bool input = IsHtmlNamed(s, N.Input);
            if (!input && !IsHtmlNamed(s, N.Option))
            {
                throw new ArgumentException("Only an input or an option has checkedness.", nameof(value));
            }

            D.SetCheckedState(this, value, input);
        }
    }

    /// <summary>
    /// Whether the dirty checkedness flag of an <c>input</c> (or the dirtiness of an <c>option</c>) is set: a user or script set the value, so the content
    /// attribute no longer drives it. Cleared by <see cref="ResetFormState"/>. False for other nodes.
    /// </summary>
    /// <exception cref="DomException">The node was released.</exception>
    public bool CheckednessIsDirty
    {
        get
        {
            D.Check(this);
            return D.IsDirtyChecked(this);
        }
    }

    /// <summary>
    /// <c>input.value</c> and <c>textarea.value</c> (HTML 4.10.5.4 value modes, 4.10.11). For an <c>input</c> whose type has the "value" mode (text, search,
    /// tel, url, email, password, the date and time types, number, range, color) it is the value a user or script set while the dirty value flag is up, and
    /// until then the <c>value</c> attribute, both put through the type's value sanitization algorithm. For the "default" mode (hidden and the buttons) it is
    /// the attribute or the empty string, for "default/on" (checkbox, radio) the attribute or <c>on</c>, for "filename" (file) the empty string (the library holds no
    /// files). For a <c>textarea</c> it is the set value, else its text with newlines normalized to line feeds. Any other node gives the empty string.
    /// </summary>
    /// <remarks>
    /// Setting it follows the same modes: the "value" mode sanitizes the text, stores it and sets the dirty value flag (the attribute no longer drives the value);
    /// the "default" and "default/on" modes write the <c>value</c> attribute; the "filename" mode accepts only the empty string. A null is the empty string.
    /// The cascade, the selector API and the accessibility tree read it through <see cref="MutableDocument.GetFormStateOverrides"/> (<see cref="FormStateKind.Value"/>).
    /// A change of the <c>type</c> attribute does not copy the value to the attribute as HTML 4.10.5.4 describes; a stored value is read again through the new type's
    /// sanitization while that type has the "value" mode, and ignored otherwise.
    /// </remarks>
    /// <exception cref="DomException">The node was released, or (InvalidStateError) a non-empty string was set on a file input.</exception>
    /// <exception cref="ArgumentException">Setting it on an element that is neither an <c>input</c> nor a <c>textarea</c>.</exception>
    public string Value
    {
        get
        {
            int s = D.Check(this);
            if (IsHtmlNamed(s, N.Textarea))
            {
                return D.FormValue(this) ?? ElementState.NormalizeNewlines(TextContent);
            }

            if (!IsHtmlNamed(s, N.Input))
            {
                return string.Empty;
            }

            Node live = D.LiveNode(this);
            InputType t = ElementState.GetInputType(live);
            switch (ElementState.ValueMode(t))
            {
                case 1:
                    return GetAttribute("value") ?? string.Empty;
                case 2:
                    return GetAttribute("value") ?? "on";
                case 3:
                    return string.Empty;
                default:
                    return ElementState.SanitizeForSet(live, t, D.FormValue(this) ?? GetAttribute("value") ?? string.Empty);
            }
        }
        set
        {
            int s = D.Check(this);
            value ??= string.Empty;
            if (IsHtmlNamed(s, N.Textarea))
            {
                D.SetFormValue(this, ElementState.NormalizeNewlines(value));
                return;
            }

            if (!IsHtmlNamed(s, N.Input))
            {
                throw new ArgumentException("Only an input or a textarea has a value.", nameof(value));
            }

            Node live = D.LiveNode(this);
            InputType t = ElementState.GetInputType(live);
            switch (ElementState.ValueMode(t))
            {
                case 1:
                case 2:
                    SetAttribute("value", value);
                    break;
                case 3:
                    if (value.Length != 0)
                    {
                        throw new DomException(DomExceptionKind.InvalidStateError, "The value of a file input can only be set to the empty string.");
                    }

                    break;
                default:
                    D.SetFormValue(this, ElementState.SanitizeForSet(live, t, value));
                    break;
            }
        }
    }

    /// <summary>
    /// Whether the dirty value flag of an <c>input</c> or <c>textarea</c> is up: a user or script set <see cref="Value"/>, so the <c>value</c> attribute (or the
    /// text of a <c>textarea</c>) no longer drives it. Cleared by <see cref="ResetFormState"/>. False for other nodes.
    /// </summary>
    /// <exception cref="DomException">The node was released.</exception>
    public bool ValueIsDirty
    {
        get
        {
            D.Check(this);
            return D.FormValue(this) is not null;
        }
    }

    /// <summary>
    /// For a form-associated element (<c>button</c>, <c>fieldset</c>, <c>input</c>, <c>object</c>, <c>output</c>, <c>select</c>, <c>textarea</c>), its form
    /// owner (HTML 4.10.18.3, the <c>form</c> property): the form its <c>form</c> attribute names in the element's tree scope, a shadow host standing
    /// for the form its root's reference target resolves to, or else the nearest <c>form</c> ancestor. A <c>form</c> attribute counts only while the
    /// element is connected; an unconnected element with one falls back to its nearest <c>form</c> ancestor. The null node when there is none and for
    /// every other node.
    /// </summary>
    /// <exception cref="DomException">The node was released.</exception>
    public MutableNode FormOwner
    {
        get
        {
            D.Check(this);
            if (Kind != NodeKind.Element || Namespace != ElementNamespace.Html || LocalName is not ("button" or "fieldset" or "input" or "object" or "output" or "select" or "textarea"))
            {
                return default;
            }

            if (HasAttribute("form") && !IsConnected)
            {
                return BuiltInActivation.FormOwner(this);
            }

            int owner = ElementState.FormOwner(D.LiveNode(this));
            return owner < 0 ? default : D.Make(owner);
        }
    }

    /// <summary>
    /// The reset algorithm (HTML 4.10.18.4 and 4.10.21.4): on a <c>form</c>, resets every control it owns; on an <c>input</c> or <c>option</c>, sets the checkedness or
    /// selectedness back to what the content attribute says and clears the dirty flag; on a <c>select</c>, resets its options. The user-interacted flag
    /// the host fed is cleared too. The dirty value of an <c>input</c> or <c>textarea</c> is cleared too. Does nothing for other nodes. Dispatching <c>reset</c> from a button calls this
    /// before <see cref="EventHostHooks.ResetForm"/>.
    /// </summary>
    /// <exception cref="DomException">The node was released.</exception>
    public void ResetFormState()
    {
        int s = D.Check(this);
        if (Kind != NodeKind.Element || Namespace != ElementNamespace.Html)
        {
            return;
        }

        if (IsHtmlNamed(s, N.Form))
        {
            for (MutableNode n = BuiltInActivation.NextPreorder(this, this); !n.IsNull; n = BuiltInActivation.NextPreorder(n, this))
            {
                if (n.Kind == NodeKind.Element)
                {
                    n.ResetOne();
                }
            }

            // A control associated with the form through its form attribute can sit outside it.
            MutableNode root = this;
            for (MutableNode p = Parent; !p.IsNull; p = p.Parent)
            {
                root = p;
            }

            for (MutableNode n = root; !n.IsNull; n = BuiltInActivation.NextPreorder(n, root))
            {
                if (n.Kind == NodeKind.Element && n.HasAttribute("form") && BuiltInActivation.FormOwner(n) == this)
                {
                    n.ResetOne();
                }
            }
        }
        else
        {
            ResetOne();
            if (IsHtmlNamed(s, N.Select))
            {
                for (MutableNode n = BuiltInActivation.NextPreorder(this, this); !n.IsNull; n = BuiltInActivation.NextPreorder(n, this))
                {
                    n.ResetOne();
                }
            }
        }
    }

    private void ResetOne()
    {
        if (Kind != NodeKind.Element || Namespace != ElementNamespace.Html)
        {
            return;
        }

        if (LocalName is "input" or "option")
        {
            D.ClearCheckedState(this);
        }

        if (LocalName is "input" or "textarea")
        {
            D.SetFormValue(this, null);
        }

        if (LocalName is "input" or "select" or "textarea" or "button")
        {
            D.SetFormState(this, FormStateKind.UserInteracted, null);
        }
    }

    private bool IsHtmlNamed(int slot, int name) => D.ElementIs(slot, name);
}
