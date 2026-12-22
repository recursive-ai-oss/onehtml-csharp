using System;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// Which box of a custom scrollbar is being styled, and its state: what the pseudo-classes written after a <c>::-webkit-scrollbar</c> family
/// pseudo-element match (non-standard; the meanings are those WebKit and Chrome document). The host that lays the scrollbar out combines the flags
/// that hold for the box it paints. Nothing is checked between flags, and <c>:enabled</c> matches unless <see cref="Disabled"/> is set.
/// </summary>
[Flags]
public enum ScrollbarState
{
    /// <summary>No state: only <c>:enabled</c> matches.</summary>
    None = 0,

    /// <summary><c>:horizontal</c>, a piece of a horizontal scrollbar.</summary>
    Horizontal = 1 << 0,

    /// <summary><c>:vertical</c>, a piece of a vertical scrollbar.</summary>
    Vertical = 1 << 1,

    /// <summary><c>:decrement</c>, a button or track piece that moves toward the start of the content.</summary>
    Decrement = 1 << 2,

    /// <summary><c>:increment</c>, a button or track piece that moves toward the end of the content.</summary>
    Increment = 1 << 3,

    /// <summary><c>:start</c>, a button or track piece placed before the thumb.</summary>
    Start = 1 << 4,

    /// <summary><c>:end</c>, a button or track piece placed after the thumb.</summary>
    End = 1 << 5,

    /// <summary><c>:double-button</c>, a button of a pair at one end, or a track piece next to such a pair.</summary>
    DoubleButton = 1 << 6,

    /// <summary><c>:single-button</c>, a button alone at an end, or a track piece next to one.</summary>
    SingleButton = 1 << 7,

    /// <summary><c>:no-button</c>, a track piece that reaches the end of the scrollbar.</summary>
    NoButton = 1 << 8,

    /// <summary><c>:corner-present</c>, a piece of a scrollbar beside which there is a scrollbar corner.</summary>
    CornerPresent = 1 << 9,

    /// <summary><c>:window-inactive</c>, the window holding the scrollbar is not the active one.</summary>
    WindowInactive = 1 << 10,

    /// <summary><c>:hover</c>, the pointer is over this piece.</summary>
    Hover = 1 << 11,

    /// <summary><c>:active</c>, this piece is being pressed.</summary>
    Active = 1 << 12,

    /// <summary><c>:disabled</c>, the piece cannot be used.</summary>
    Disabled = 1 << 13,
}
