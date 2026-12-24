using System;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Events;

// The activation behaviours OneHtml owns because they only touch DOM and form state: checkbox and radio toggling with its revert,
// label forwarding, summary toggling its details, and the submit and reset buttons reaching their form (HTML 4.10, 4.11).
// What touches the outside world (following a link, submitting, popups) goes through EventHostHooks.
internal static class BuiltInActivation
{
    public static bool Has(MutableNode n, EventState st)
    {
        if (n.Kind != NodeKind.Element)
        {
            return false;
        }

        // HTML 4.10.18.5: a disabled form control has no activation behaviour (no toggling, no submit, no label forwarding).
        if (IsDisabled(n))
        {
            return false;
        }

        if (n.Namespace == ElementNamespace.Html && n.LocalName is "a" or "area" or "input" or "button" or "label" or "summary")
        {
            return true;
        }

        return st.HasActivationRegistrations && st.GetActivation(n) is not null;
    }

    private sealed class PreState
    {
        public (bool? Value, bool Dirty) Saved;
        public (bool? Value, bool Dirty) PreviousSaved;
        public MutableNode PreviouslyChecked;
        public object? Extra;
    }

    public static object? LegacyPre(MutableNode n, DomEvent e, EventState st)
    {
        var state = new PreState();
        if (n.Namespace == ElementNamespace.Html && n.LocalName == "input")
        {
            // HTML 4.10.5.1.15 and .16 legacy-pre-activation: the checkbox flips, the radio becomes checked; the dirty flag goes up with it.
            // What was there is kept so a canceled click puts it back.
            MutableDocument d = n.Document!;
            if (InputType(n) == "checkbox")
            {
                state.Saved = d.SaveCheckedState(n);
                n.Checked = !n.Checked;
            }
            else if (InputType(n) == "radio")
            {
                state.Saved = d.SaveCheckedState(n);
                state.PreviouslyChecked = CheckedInGroup(n);
                if (!state.PreviouslyChecked.IsNull)
                {
                    state.PreviousSaved = d.SaveCheckedState(state.PreviouslyChecked);
                }

                n.Checked = true;
            }
        }

        if (st.GetActivation(n) is { } extra)
        {
            state.Extra = extra.LegacyPreActivation(n, e);
        }

        return state;
    }

    public static void LegacyCanceled(MutableNode n, DomEvent e, object? raw, EventState st)
    {
        var state = (PreState)raw!;
        if (n.Namespace == ElementNamespace.Html && n.LocalName == "input")
        {
            MutableDocument d = n.Document!;
            if (InputType(n) == "checkbox")
            {
                d.RestoreCheckedState(n, state.Saved);
            }
            else if (InputType(n) == "radio")
            {
                // HTML: the radio that was checked goes back to checked when it is still in this element's group; otherwise this one goes back to what it was.
                MutableNode prev = state.PreviouslyChecked;
                d.RestoreCheckedState(n, state.Saved);
                if (!prev.IsNull && !prev.IsStale && SameGroup(n, prev))
                {
                    d.RestoreCheckedState(prev, state.PreviousSaved);
                }
            }
        }

        st.GetActivation(n)?.LegacyCanceledActivation(n, e, state.Extra);
    }

    public static void Activate(MutableNode n, DomEvent e, MutableNode originalTarget, EventHostHooks hooks, EventState st)
    {
        if (n.Namespace == ElementNamespace.Html)
        {
            switch (n.LocalName)
            {
                case "a":
                case "area":
                    if (n.HasAttribute("href"))
                    {
                        hooks.FollowHyperlink(n, e);
                    }

                    break;
                case "input":
                    ActivateInput(n, e, hooks);
                    break;
                case "button":
                    ActivateButton(n, e, hooks);
                    break;
                case "label":
                    ActivateLabel(n, e, originalTarget, hooks);
                    break;
                case "summary":
                    ActivateSummary(n);
                    break;
            }
        }

        // The hooks and events above run host code, which may have released the element.
        if (!n.IsStale)
        {
            st.GetActivation(n)?.Activate(n, e);
        }
    }

    private static void ActivateInput(MutableNode n, DomEvent e, EventHostHooks hooks)
    {
        string type = InputType(n);
        if (type is "checkbox" or "radio")
        {
            // HTML 4.10.5.1.15 and .16 input activation behavior. The events are trusted when the click that activated the control was
            // (a pointer or key press the host dispatched), untrusted after click() or a script-made click.
            if (n.IsConnected)
            {
                EventDispatcher.Dispatch(n, new DomEvent("input", bubbles: true, composed: true) { IsTrusted = e.IsTrusted }, hooks);
                if (!n.IsStale)
                {
                    EventDispatcher.Dispatch(n, new DomEvent("change", bubbles: true) { IsTrusted = e.IsTrusted }, hooks);
                }
            }

            return;
        }

        if (IsDisabled(n))
        {
            return;
        }

        switch (type)
        {
            case "submit":
            case "image":
                SubmitFormOf(n, n, e.IsTrusted, hooks);
                break;
            case "reset":
                ResetFormOf(n, e.IsTrusted, hooks);
                break;
        }
    }

    private static void ActivateButton(MutableNode n, DomEvent e, EventHostHooks hooks)
    {
        if (IsDisabled(n))
        {
            return;
        }

        string type = (n.GetAttribute("type") ?? string.Empty).ToLowerInvariantAscii();
        if (type == "reset")
        {
            ResetFormOf(n, e.IsTrusted, hooks);
        }
        else if (type != "button")
        {
            SubmitFormOf(n, n, e.IsTrusted, hooks);
        }
    }

    private static void SubmitFormOf(MutableNode control, MutableNode submitter, bool trusted, EventHostHooks hooks)
    {
        MutableNode form = FormOwner(control);
        // HTML 4.10.21.3 "submit": a form that "cannot navigate" (here: is not connected) is not submitted and gets no events.
        if (form.IsNull || !form.IsConnected)
        {
            return;
        }

        // HTML 4.10.21.3 "submit": the host first gets to stop the submission (interactive constraint validation); then the submit event, which is
        // cancelable; then the host builds the entry list and navigates.
        if (!hooks.BeforeSubmit(form, submitter) || form.IsStale || submitter.IsStale)
        {
            return;
        }

        var ev = new SubmitEvent("submit", bubbles: true, cancelable: true) { Submitter = submitter, IsTrusted = trusted };
        // "Cannot navigate" is checked again: a submit listener may have taken the form out.
        if (EventDispatcher.Dispatch(form, ev, hooks) && !form.IsStale && form.IsConnected && !submitter.IsStale)
        {
            hooks.SubmitForm(form, submitter);
        }
    }

    private static void ResetFormOf(MutableNode control, bool trusted, EventHostHooks hooks)
    {
        MutableNode form = FormOwner(control);
        if (form.IsNull)
        {
            return;
        }

        if (EventDispatcher.Dispatch(form, new DomEvent("reset", bubbles: true, cancelable: true) { IsTrusted = trusted }, hooks) && !form.IsStale)
        {
            form.ResetFormState();
            if (!form.IsStale)
            {
                hooks.ResetForm(form);
            }
        }
    }

    private static void ActivateSummary(MutableNode n)
    {
        // HTML 4.11.2: a summary that is the first summary child of its details toggles it.
        MutableNode details = n.Parent;
        if (details.IsNull || details.Kind != NodeKind.Element || details.Namespace != ElementNamespace.Html || details.LocalName != "details")
        {
            return;
        }

        for (MutableNode c = details.FirstChild; !c.IsNull; c = c.NextSibling)
        {
            if (c.Kind == NodeKind.Element && c.Namespace == ElementNamespace.Html && c.LocalName == "summary")
            {
                if (c == n)
                {
                    if (details.HasAttribute("open"))
                    {
                        details.RemoveAttribute("open");
                    }
                    else
                    {
                        details.SetAttribute("open", string.Empty);
                    }
                }

                return;
            }
        }
    }

    private static void ActivateLabel(MutableNode label, DomEvent e, MutableNode originalTarget, EventHostHooks hooks)
    {
        // HTML 4.10.4: a click on the label's control, or on interactive content inside the label, does nothing more; otherwise the
        // click is forwarded to the labeled control as a synthetic, untrusted click.
        MutableNode control = LabeledControl(label);
        if (control.IsNull || IsDisabled(control))
        {
            return;
        }

        // A released target has no ancestors left to look at, like one that was only removed from the label.
        for (MutableNode t = originalTarget; !t.IsNull && !t.IsStale && t != label; t = t.Parent)
        {
            if (t == control || IsInteractiveContent(t))
            {
                return;
            }
        }

        // The host focuses the control first, as a click on the control itself would.
        hooks.FocusLabeledControl(label, control);
        if (control.IsStale)
        {
            return;
        }

        PointerEvent click = PointerEvent.CreateSyntheticClick();
        if (e is MouseEvent me)
        {
            click.Modifiers = me.Modifiers;
            click.ClientX = me.ClientX;
            click.ClientY = me.ClientY;
            click.ScreenX = me.ScreenX;
            click.ScreenY = me.ScreenY;
            click.Button = me.Button;
            click.Detail = me.Detail;
        }

        EventDispatcher.Dispatch(control, click, hooks);
    }

    // ---- helpers over markup ----

    public static string ToLowerInvariantAscii(this string s)
    {
        foreach (char c in s)
        {
            if (c is >= 'A' and <= 'Z')
            {
                return string.Create(s.Length, s, static (span, src) =>
                {
                    for (int i = 0; i < src.Length; i++)
                    {
                        char ch = src[i];
                        span[i] = ch is >= 'A' and <= 'Z' ? (char)(ch + 32) : ch;
                    }
                });
            }
        }

        return s;
    }

    private static string InputType(MutableNode n) => (n.GetAttribute("type") ?? string.Empty).ToLowerInvariantAscii();

    // The disabled attribute, or the override the host or a script set for it.
    private static bool DisabledOwn(MutableNode n) => n.Document!.FormFlag(n, Selectors.FormStateKind.Disabled) ?? n.HasAttribute("disabled");

    public static bool IsDisabled(MutableNode n)
    {
        if (n.Kind != NodeKind.Element || n.Namespace != ElementNamespace.Html || n.LocalName is not ("button" or "input" or "select" or "textarea"))
        {
            return false;
        }

        if (DisabledOwn(n))
        {
            return true;
        }

        // A control inside a disabled fieldset is disabled, except inside that fieldset's first legend child.
        MutableNode child = n;
        for (MutableNode p = n.Parent; !p.IsNull; child = p, p = p.Parent)
        {
            if (p.Kind == NodeKind.Element && p.Namespace == ElementNamespace.Html && p.LocalName == "fieldset" && DisabledOwn(p))
            {
                MutableNode firstLegend = default;
                for (MutableNode c = p.FirstChild; !c.IsNull; c = c.NextSibling)
                {
                    if (c.Kind == NodeKind.Element && c.Namespace == ElementNamespace.Html && c.LocalName == "legend")
                    {
                        firstLegend = c;
                        break;
                    }
                }

                if (firstLegend.IsNull || firstLegend != child)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static MutableNode FormOwner(MutableNode control)
    {
        if (control.Kind != NodeKind.Element || control.Namespace != ElementNamespace.Html)
        {
            return default;
        }

        string? attr = control.GetAttribute("form");
        // HTML 4.10.18.3 "reset the form owner": a form attribute counts only while the control is connected (the lookup is in the control's own
        // tree); an unconnected control with the attribute falls back to its nearest ancestor form.
        if (attr is not null && control.IsConnected)
        {
            MutableNode byId = FindById(RootOf(control), attr);
            return !byId.IsNull && byId.Kind == NodeKind.Element && byId.Namespace == ElementNamespace.Html && byId.LocalName == "form" ? byId : default;
        }

        for (MutableNode p = control.Parent; !p.IsNull; p = p.Parent)
        {
            if (p.Kind == NodeKind.Element && p.Namespace == ElementNamespace.Html && p.LocalName == "form")
            {
                return p;
            }
        }

        return default;
    }

    internal static MutableNode RootOf(MutableNode n)
    {
        MutableNode p;
        while (!(p = n.Parent).IsNull)
        {
            n = p;
        }

        return n;
    }

    private static MutableNode FindById(MutableNode root, string id)
    {
        if (id.Length == 0)
        {
            return default;
        }

        MutableNode n = root;
        while (!n.IsNull)
        {
            if (n.Kind == NodeKind.Element && n.GetAttribute("id") == id)
            {
                return n;
            }

            n = NextPreorder(n, root);
        }

        return default;
    }

    internal static MutableNode NextPreorder(MutableNode n, MutableNode scope)
    {
        MutableNode c = n.FirstChild;
        if (!c.IsNull)
        {
            return c;
        }

        while (!n.IsNull && n != scope)
        {
            MutableNode s = n.NextSibling;
            if (!s.IsNull)
            {
                return s;
            }

            n = n.Parent;
        }

        return default;
    }

    private static bool IsLabelable(MutableNode n)
    {
        if (n.Kind != NodeKind.Element || n.Namespace != ElementNamespace.Html)
        {
            return false;
        }

        return n.LocalName switch
        {
            "button" or "meter" or "output" or "progress" or "select" or "textarea" => true,
            "input" => InputType(n) != "hidden",
            // HTML 4.10.2: form-associated custom elements are labelable.
            _ => n.Document!.CeIsFormAssociated(n.Slot) && Dom.TreeBuilder.IsValidCustomElementName(n.LocalName),
        };
    }

    private static MutableNode LabeledControl(MutableNode label)
    {
        string? f = label.GetAttribute("for");
        if (f is not null)
        {
            MutableNode c = FindById(RootOf(label), f);
            return !c.IsNull && IsLabelable(c) ? c : default;
        }

        for (MutableNode n = NextPreorder(label, label); !n.IsNull; n = NextPreorder(n, label))
        {
            if (IsLabelable(n))
            {
                return n;
            }
        }

        return default;
    }

    private static bool IsInteractiveContent(MutableNode n)
    {
        if (n.Kind != NodeKind.Element || n.Namespace != ElementNamespace.Html)
        {
            return false;
        }

        return n.LocalName switch
        {
            "a" => n.HasAttribute("href"),
            "button" or "details" or "embed" or "iframe" or "label" or "select" or "textarea" => true,
            "input" => InputType(n) != "hidden",
            "audio" or "video" => n.HasAttribute("controls"),
            "img" or "object" => n.HasAttribute("usemap"),
            _ => false,
        };
    }

    internal static bool IsRadio(MutableNode n) => n.Kind == NodeKind.Element && n.Namespace == ElementNamespace.Html && n.LocalName == "input" && InputType(n) == "radio";

    // HTML 4.10.5.1.16: the group is the radios in the same tree with the same form owner and the same non-empty name.
    internal static bool SameGroup(MutableNode a, MutableNode b)
    {
        string name = a.GetAttribute("name") ?? string.Empty;
        return name.Length > 0 && IsRadio(a) && IsRadio(b) && name == (b.GetAttribute("name") ?? string.Empty)
            && FormOwner(a) == FormOwner(b) && RootOf(a) == RootOf(b);
    }

    private static MutableNode CheckedInGroup(MutableNode radio)
    {
        string name = radio.GetAttribute("name") ?? string.Empty;
        if (name.Length == 0)
        {
            return default;
        }

        MutableNode root = RootOf(radio);
        for (MutableNode n = root; !n.IsNull; n = NextPreorder(n, root))
        {
            if (n != radio && IsRadio(n) && n.Checked && SameGroup(radio, n))
            {
                return n;
            }
        }

        return default;
    }

    // HTML 4.10.5.1.16: a radio button that is checked unchecks the others of its group. Their dirty flags stay as they were.
    internal static void UncheckGroupMembers(MutableNode radio)
    {
        if (!IsRadio(radio) || (radio.GetAttribute("name") ?? string.Empty).Length == 0)
        {
            return;
        }

        MutableNode root = RootOf(radio);
        MutableDocument d = radio.Document!;
        for (MutableNode n = root; !n.IsNull; n = NextPreorder(n, root))
        {
            if (n != radio && IsRadio(n) && SameGroup(radio, n) && n.Checked)
            {
                d.SetFormState(n, Selectors.FormStateKind.Checked, false);
            }
        }
    }
}
