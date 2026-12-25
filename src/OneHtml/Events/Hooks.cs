using System;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Events;

/// <summary>
/// What the host adds to event dispatch: where listener exceptions go, and the parts of activation behaviour and focus that touch the
/// outside world. Subclass it, override what you need and set <see cref="MutableDocument.EventHooks"/> (or pass it to
/// <see cref="EventDispatcher.Dispatch(EventTargetRef, DomEvent, EventHostHooks?)"/>). The defaults swallow listener exceptions and do nothing.
/// </summary>
public class EventHostHooks
{
    /// <summary>
    /// A listener threw (DOM 2.9 inner invoke: "report the exception"). Dispatch continues with the next listener. The default does nothing;
    /// a script runtime reports the exception to its global's error handling. Do not throw from here.
    /// </summary>
    /// <param name="exception">What the listener threw.</param>
    /// <param name="e">The event.</param>
    /// <param name="currentTarget">The target whose listener threw.</param>
    public virtual void ReportException(Exception exception, DomEvent e, EventTargetRef currentTarget)
    {
    }

    /// <summary>The activation behaviour of an <c>a</c> or <c>area</c> element that has an <c>href</c> (HTML 4.6.x "follow the hyperlink"): the host navigates.</summary>
    /// <param name="element">The element.</param>
    /// <param name="e">The click event.</param>
    public virtual void FollowHyperlink(MutableNode element, DomEvent e)
    {
    }

    /// <summary>
    /// A form is to be submitted (HTML 4.10.21.3 "submit"): the <c>submit</c> event has been dispatched and was not canceled. The host builds
    /// the entry list and navigates. The default does nothing.
    /// </summary>
    /// <param name="form">The form element.</param>
    /// <param name="submitter">The submit button that caused it, or the null node.</param>
    public virtual void SubmitForm(MutableNode form, MutableNode submitter)
    {
    }

    /// <summary>
    /// A form is about to be submitted by a submit button (HTML 4.10.21.3 "submit", before the <c>submit</c> event). The host runs interactive constraint
    /// validation here, and returns false to stop the submission: then no <c>submit</c> event is dispatched and <see cref="SubmitForm"/> is not called.
    /// The default returns true. A form that is not connected is not submitted at all, so this is not called for it, and
    /// <see cref="SubmitForm"/> is not called for a form a <c>submit</c> listener disconnected.
    /// </summary>
    /// <param name="form">The form element.</param>
    /// <param name="submitter">The button that caused it.</param>
    public virtual bool BeforeSubmit(MutableNode form, MutableNode submitter) => true;

    /// <summary>
    /// A click on a <c>label</c> is about to be forwarded to its labeled control (HTML 4.10.4), which is not disabled. Called before the synthetic <c>click</c>, so
    /// the host can focus the control first (<see cref="Focus.FocusElement"/>), as a browser does. The default does nothing.
    /// </summary>
    /// <param name="label">The label element.</param>
    /// <param name="control">Its labeled control.</param>
    public virtual void FocusLabeledControl(MutableNode label, MutableNode control)
    {
    }

    /// <summary>
    /// Focus moved (HTML 6.6.4 focus update steps), after the focused element changed and before <c>focus</c> and <c>focusin</c> are dispatched. The host
    /// applies <see cref="MutableDocument.GetElementStateChange"/> to its live styles here or later. The default does nothing.
    /// </summary>
    /// <param name="oldFocus">The element that lost focus, or the null node.</param>
    /// <param name="newFocus">The element that gained focus, or the null node.</param>
    public virtual void FocusChanged(MutableNode oldFocus, MutableNode newFocus)
    {
    }

    /// <summary>A form is to be reset (HTML 4.10.21.4 "reset"): the <c>reset</c> event was not canceled. The host resets the controls' values.</summary>
    /// <param name="form">The form element.</param>
    public virtual void ResetForm(MutableNode form)
    {
    }

    /// <summary>
    /// Whether an element is a focusable area (HTML 6.6.2). The default is markup-based (<see cref="Focus.IsFocusableByMarkup"/>) and
    /// knows nothing about rendering, so a renderer overrides it to exclude <c>display: none</c> and similar.
    /// </summary>
    /// <param name="element">The element.</param>
    public virtual bool IsFocusable(MutableNode element) => Focus.IsFocusableByMarkup(element);

    /// <summary>Whether an element is inert (HTML 6.6.3), which stops it being focused. The default is false.</summary>
    /// <param name="element">The element.</param>
    public virtual bool IsInert(MutableNode element) => false;

    /// <summary>
    /// The host's object that owns <paramref name="node"/>'s event listeners and handlers, or null (the default) to have the document
    /// keep them until <see cref="MutableDocument.Release"/>. A list the document keeps holds its callbacks strongly, so a listener
    /// that refers to the node's host object keeps that object alive; a list its object owns does not.
    /// <para>
    /// Only the hooks set as <see cref="MutableDocument.EventHooks"/> are asked, not hooks passed to a dispatch. With
    /// <paramref name="create"/> true a listener or handler is being added: make the object if there is none, or return null to leave
    /// the list with the document; a list the document already keeps for the node moves to the object returned. With
    /// <paramref name="create"/> false only return an object that exists. Return the same object for a node as long as it lives, and
    /// one object for one node. A node adopted into another document keeps its listeners: the hooks of that document must return the
    /// same object for the new node. While an event is dispatched the document holds the owners on the path, so their lists stay.
    /// </para>
    /// </summary>
    /// <param name="node">The node, of this document.</param>
    /// <param name="create">True when a listener is about to be added.</param>
    public virtual IEventListenerOwner? GetListenerOwner(MutableNode node, bool create) => null;
}

/// <summary>
/// Extra activation behaviour a host registers for an element (DOM 2.9 "activation behavior" and its legacy variants), for elements whose
/// behaviour OneHtml does not own: a select that opens a popup, a text control that places a caret, a custom control. It runs after the
/// element's built-in behaviour. See <see cref="NodeEvents.SetActivationBehavior"/>.
/// </summary>
public abstract class ActivationBehavior
{
    /// <summary>Runs before the event travels, for the legacy checkbox-like behaviour. Return state to hand back to <see cref="LegacyCanceledActivation"/>. Default: nothing.</summary>
    /// <param name="element">The activation target.</param>
    /// <param name="e">The event.</param>
    public virtual object? LegacyPreActivation(MutableNode element, DomEvent e) => null;

    /// <summary>Runs after dispatch when a listener canceled the event, with what <see cref="LegacyPreActivation"/> returned. Default: nothing.</summary>
    /// <param name="element">The activation target.</param>
    /// <param name="e">The event.</param>
    /// <param name="state">The pre-activation state.</param>
    public virtual void LegacyCanceledActivation(MutableNode element, DomEvent e, object? state)
    {
    }

    /// <summary>Runs after dispatch when no listener canceled the event.</summary>
    /// <param name="element">The activation target.</param>
    /// <param name="e">The event.</param>
    public abstract void Activate(MutableNode element, DomEvent e);
}
