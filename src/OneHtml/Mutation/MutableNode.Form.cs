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
    /// The reset algorithm (HTML 4.10.18.4 and 4.10.21.4): on a <c>form</c>, resets every control it owns; on an <c>input</c> or <c>option</c>, sets the checkedness or
    /// selectedness back to what the content attribute says and clears the dirty flag; on a <c>select</c>, resets its options. The user-interacted flag
    /// the host fed is cleared too. Text values are the host's. Does nothing for other nodes. Dispatching <c>reset</c> from a button calls this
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

        if (LocalName is "input" or "select" or "textarea" or "button")
        {
            D.SetFormState(this, FormStateKind.UserInteracted, null);
        }
    }

    private bool IsHtmlNamed(int slot, int name) => D.ElementIs(slot, name);
}
