using System;
using System.Collections.Generic;
using RecursiveAI.OneHtml.Mutation;

namespace RecursiveAI.OneHtml.Events;

/// <summary>Modifier keys held during a UI event (UI Events: <c>ctrlKey</c>, <c>shiftKey</c>, <c>altKey</c>, <c>metaKey</c> and the lock keys).</summary>
[Flags]
public enum EventModifiers
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary>Control.</summary>
    Control = 1,

    /// <summary>Shift.</summary>
    Shift = 2,

    /// <summary>Alt (Option).</summary>
    Alt = 4,

    /// <summary>Meta (Command, Windows).</summary>
    Meta = 8,

    /// <summary>Caps lock is on.</summary>
    CapsLock = 16,

    /// <summary>Num lock is on.</summary>
    NumLock = 32,

    /// <summary>Alt graph.</summary>
    AltGraph = 64,
}

/// <summary>A UI Events <c>UIEvent</c>: an event with a detail number and the view it happened in.</summary>
public class UiEvent : DomEvent
{
    /// <summary>An uninitialized UI event.</summary>
    public UiEvent()
    {
    }

    /// <summary>A UI event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries. UI Events marks user-generated UI events composed.</param>
    public UiEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>The <c>detail</c> attribute (a click count for mouse events).</summary>
    public int Detail { get; set; }

    /// <summary>The <c>view</c> attribute: the host's window object, or null.</summary>
    public object? View { get; set; }

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        Detail = 0;
        View = null;
    }
}

/// <summary>A UI Events <c>MouseEvent</c>. A <c>click</c> event of this class is an activation event (DOM 2.9).</summary>
public class MouseEvent : UiEvent
{
    /// <summary>An uninitialized mouse event.</summary>
    public MouseEvent()
    {
    }

    /// <summary>A mouse event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public MouseEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>Screen X.</summary>
    public double ScreenX { get; set; }

    /// <summary>Screen Y.</summary>
    public double ScreenY { get; set; }

    /// <summary>Client X.</summary>
    public double ClientX { get; set; }

    /// <summary>Client Y.</summary>
    public double ClientY { get; set; }

    /// <summary>The button that changed state: 0 main, 1 auxiliary, 2 secondary, 3 back, 4 forward.</summary>
    public short Button { get; set; }

    /// <summary>The buttons held, as a bit mask (1 primary, 2 secondary, 4 auxiliary, 8 back, 16 forward).</summary>
    public ushort Buttons { get; set; }

    /// <summary>The modifier keys held.</summary>
    public EventModifiers Modifiers { get; set; }

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        base.ResetPayload();
        ScreenX = ScreenY = ClientX = ClientY = 0;
        Button = 0;
        Buttons = 0;
        Modifiers = EventModifiers.None;
    }
}

/// <summary>A Pointer Events <c>PointerEvent</c>.</summary>
public class PointerEvent : MouseEvent
{
    /// <summary>An uninitialized pointer event.</summary>
    public PointerEvent()
    {
    }

    /// <summary>A pointer event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public PointerEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>
    /// A <c>click</c> as the HTML Standard's "fire a synthetic pointer event" makes it (<c>click()</c>, a label forwarding to its control, keyboard
    /// activation): it bubbles, is cancelable and composed, has pointer id -1, an empty pointer type, is not primary and carries the other fields at their defaults.
    /// The event is not trusted; a host that dispatches it for a real key press sets <see cref="DomEvent.IsTrusted"/>.
    /// </summary>
    /// <returns>A new event.</returns>
    public static PointerEvent CreateSyntheticClick() =>
        new("click", bubbles: true, cancelable: true, composed: true) { PointerId = -1 };

    /// <summary>The pointer id.</summary>
    public int PointerId { get; set; }

    /// <summary>Contact width in CSS pixels.</summary>
    public double Width { get; set; } = 1;

    /// <summary>Contact height in CSS pixels.</summary>
    public double Height { get; set; } = 1;

    /// <summary>Normalized pressure, 0 to 1.</summary>
    public float Pressure { get; set; }

    /// <summary>Normalized tangential pressure.</summary>
    public float TangentialPressure { get; set; }

    /// <summary>Plane angle between the Y-Z plane and the pen's plane, in degrees.</summary>
    public double TiltX { get; set; }

    /// <summary>Plane angle between the X-Z plane and the pen's plane, in degrees.</summary>
    public double TiltY { get; set; }

    /// <summary>Clockwise rotation of the pointer, in degrees.</summary>
    public double Twist { get; set; }

    /// <summary>"mouse", "pen", "touch" or empty.</summary>
    public string PointerType { get; set; } = string.Empty;

    /// <summary>Whether this is the primary pointer of its type.</summary>
    public bool IsPrimary { get; set; }

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        base.ResetPayload();
        PointerId = 0;
        Width = Height = 1;
        Pressure = TangentialPressure = 0;
        TiltX = TiltY = Twist = 0;
        PointerType = string.Empty;
        IsPrimary = false;
    }
}

/// <summary>A UI Events <c>WheelEvent</c>.</summary>
public class WheelEvent : MouseEvent
{
    /// <summary>An uninitialized wheel event.</summary>
    public WheelEvent()
    {
    }

    /// <summary>A wheel event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public WheelEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>Horizontal delta.</summary>
    public double DeltaX { get; set; }

    /// <summary>Vertical delta.</summary>
    public double DeltaY { get; set; }

    /// <summary>Z delta.</summary>
    public double DeltaZ { get; set; }

    /// <summary>0 pixels, 1 lines, 2 pages.</summary>
    public int DeltaMode { get; set; }

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        base.ResetPayload();
        DeltaX = DeltaY = DeltaZ = 0;
        DeltaMode = 0;
    }
}

/// <summary>A UI Events <c>KeyboardEvent</c>.</summary>
public class KeyboardEvent : UiEvent
{
    /// <summary>An uninitialized keyboard event.</summary>
    public KeyboardEvent()
    {
    }

    /// <summary>A keyboard event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public KeyboardEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>The <c>key</c> value ("a", "Enter", "ArrowLeft").</summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>The <c>code</c> value of the physical key ("KeyA", "Enter").</summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>0 standard, 1 left, 2 right, 3 numpad.</summary>
    public int Location { get; set; }

    /// <summary>True when the key is held down and repeating.</summary>
    public bool Repeat { get; set; }

    /// <summary>True during composition.</summary>
    public bool IsComposing { get; set; }

    /// <summary>The legacy <c>keyCode</c>.</summary>
    public int KeyCode { get; set; }

    /// <summary>The legacy <c>charCode</c>.</summary>
    public int CharCode { get; set; }

    /// <summary>The modifier keys held.</summary>
    public EventModifiers Modifiers { get; set; }

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        base.ResetPayload();
        Key = string.Empty;
        Code = string.Empty;
        Location = 0;
        Repeat = IsComposing = false;
        KeyCode = CharCode = 0;
        Modifiers = EventModifiers.None;
    }
}

/// <summary>A UI Events <c>FocusEvent</c>; its related target is <see cref="DomEvent.RelatedTarget"/>.</summary>
public class FocusEvent : UiEvent
{
    /// <summary>An uninitialized focus event.</summary>
    public FocusEvent()
    {
    }

    /// <summary>A focus event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public FocusEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }
}

/// <summary>A UI Events <c>CompositionEvent</c>.</summary>
public class CompositionEvent : UiEvent
{
    /// <summary>An uninitialized composition event.</summary>
    public CompositionEvent()
    {
    }

    /// <summary>A composition event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public CompositionEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>The composed text.</summary>
    public string Data { get; set; } = string.Empty;

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        base.ResetPayload();
        Data = string.Empty;
    }
}

/// <summary>A UI Events <c>InputEvent</c> (<c>beforeinput</c>, <c>input</c>).</summary>
public class InputEvent : UiEvent
{
    /// <summary>An uninitialized input event.</summary>
    public InputEvent()
    {
    }

    /// <summary>An input event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public InputEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>The inserted text, or null.</summary>
    public string? Data { get; set; }

    /// <summary>True during composition.</summary>
    public bool IsComposing { get; set; }

    /// <summary>The input type ("insertText", "deleteContentBackward").</summary>
    public string InputType { get; set; } = string.Empty;

    /// <summary>
    /// The ranges the host says the edit will change (Input Events 2, <c>getTargetRanges()</c>). The host fills it before it dispatches
    /// <c>beforeinput</c>; <see cref="GetTargetRanges"/> is what a listener reads. Null or empty means none. <see cref="DomEvent.Reset"/> clears it.
    /// </summary>
    public IReadOnlyList<StaticRange>? TargetRanges { get; set; }

    /// <summary>
    /// The target ranges of the event, in the order the host gave them. Empty unless the event type is <c>beforeinput</c> and the event
    /// is cancelable (Input Events 2: a <c>beforeinput</c> that cannot be canceled, such as one fired during composition, and every
    /// <c>input</c> event report none), and empty for an event the host made without ranges.
    /// </summary>
    /// <returns>The ranges, or an empty list. Allocates nothing.</returns>
    public IReadOnlyList<StaticRange> GetTargetRanges()
    {
        if (TargetRanges is null || !Cancelable || !string.Equals(Type, "beforeinput", StringComparison.Ordinal))
        {
            return Array.Empty<StaticRange>();
        }

        return TargetRanges;
    }

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        base.ResetPayload();
        Data = null;
        IsComposing = false;
        InputType = string.Empty;
        TargetRanges = null;
    }
}

/// <summary>A DOM <c>CustomEvent</c>: an event with a host-defined detail.</summary>
public class CustomEvent : DomEvent
{
    /// <summary>An uninitialized custom event.</summary>
    public CustomEvent()
    {
    }

    /// <summary>A custom event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public CustomEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>The <c>detail</c> value.</summary>
    public object? Detail { get; set; }

    /// <inheritdoc/>
    protected override void ResetPayload() => Detail = null;
}

/// <summary>One touch of a <see cref="TouchEvent"/>.</summary>
public sealed class TouchPoint
{
    /// <summary>The touch identifier.</summary>
    public int Identifier { get; set; }

    /// <summary>The element the touch started on. During dispatch each listener sees it retargeted against its own current target.</summary>
    public EventTargetRef Target { get; set; }

    /// <summary>Client X.</summary>
    public double ClientX { get; set; }

    /// <summary>Client Y.</summary>
    public double ClientY { get; set; }
}

/// <summary>A Touch Events <c>TouchEvent</c>. The targets of its touches are retargeted for every path item, as DOM 2.9 says.</summary>
public class TouchEvent : UiEvent
{
    /// <summary>An uninitialized touch event.</summary>
    public TouchEvent()
    {
    }

    /// <summary>A touch event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public TouchEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }

    /// <summary>All touches on the surface.</summary>
    public TouchPoint[] Touches { get; set; } = [];

    /// <summary>The touches that started on the target.</summary>
    public TouchPoint[] TargetTouches { get; set; } = [];

    /// <summary>The touches that changed.</summary>
    public TouchPoint[] ChangedTouches { get; set; } = [];

    /// <summary>The modifier keys held.</summary>
    public EventModifiers Modifiers { get; set; }

    /// <inheritdoc/>
    protected internal override int TouchTargetCount => Touches.Length + TargetTouches.Length + ChangedTouches.Length;

    /// <inheritdoc/>
    protected internal override EventTargetRef GetTouchTarget(int index) => PointAt(index).Target;

    /// <inheritdoc/>
    protected internal override void SetTouchTarget(int index, EventTargetRef target) => PointAt(index).Target = target;

    private TouchPoint PointAt(int index)
    {
        if (index < Touches.Length)
        {
            return Touches[index];
        }

        index -= Touches.Length;
        if (index < TargetTouches.Length)
        {
            return TargetTouches[index];
        }

        return ChangedTouches[index - TargetTouches.Length];
    }

    /// <inheritdoc/>
    protected override void ResetPayload()
    {
        base.ResetPayload();
        Touches = TargetTouches = ChangedTouches = [];
        Modifiers = EventModifiers.None;
    }
}

/// <summary>A drag-and-drop <c>DragEvent</c>; the data transfer is the host's, in <see cref="DomEvent.HostData"/> or a subclass.</summary>
public class DragEvent : MouseEvent
{
    /// <summary>An uninitialized drag event.</summary>
    public DragEvent()
    {
    }

    /// <summary>A drag event with a type and flags.</summary>
    /// <param name="type">The event type.</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    /// <param name="composed">Whether it crosses shadow boundaries.</param>
    public DragEvent(string type, bool bubbles = false, bool cancelable = false, bool composed = false)
        : base(type, bubbles, cancelable, composed)
    {
    }
}

/// <summary>The HTML <c>SubmitEvent</c> that precedes a form submission.</summary>
public sealed class SubmitEvent : DomEvent
{
    /// <summary>A submit event.</summary>
    /// <param name="type">The event type ("submit").</param>
    /// <param name="bubbles">Whether it bubbles.</param>
    /// <param name="cancelable">Whether it is cancelable.</param>
    public SubmitEvent(string type, bool bubbles = false, bool cancelable = false)
        : base(type, bubbles, cancelable)
    {
    }

    /// <summary>The element that caused the submission, or the null node.</summary>
    public Mutation.MutableNode Submitter { get; set; }

    /// <inheritdoc/>
    protected override void ResetPayload() => Submitter = default;
}
