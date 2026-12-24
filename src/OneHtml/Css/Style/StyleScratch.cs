using System;
using RecursiveAI.OneHtml.Dom;

namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// One computed value written by <see cref="DocumentStyles.ResolveInto"/> or <see cref="LiveDocumentStyles.ResolveInto"/>: a property of an element
/// that the custom property overrides changed.
/// </summary>
public readonly struct ResolvedValue
{
    internal ResolvedValue(Node element, string property, bool isCustom, bool hasTyped, TypedCustomValue typed, string? text)
    {
        Element = element;
        Property = property;
        IsCustomProperty = isCustom;
        HasTypedValue = hasTyped;
        Typed = typed;
        Text = text;
    }

    /// <summary>The element the value is for.</summary>
    public Node Element { get; }

    /// <summary>The property: a custom property name with its <c>--</c> prefix, or a standard property's name in lower case (a flow-relative property under the element's writing mode is named by the physical property it maps to).</summary>
    public string Property { get; }

    /// <summary>True when <see cref="Property"/> is a custom property.</summary>
    public bool IsCustomProperty { get; }

    /// <summary>
    /// True when the value is <see cref="Typed"/>; false when it is <see cref="Text"/>. The typed form is produced for the common case: a registered
    /// custom property of the overridden element and the elements that inherit it, and the standard properties whose whole value is <c>var()</c> of it.
    /// Anything else (a value inside <c>calc()</c> or a function, a shorthand, a custom property built from another one, a document with shadow roots)
    /// comes as text.
    /// </summary>
    public bool HasTypedValue { get; }

    /// <summary>The value when <see cref="HasTypedValue"/>: the value the property has after <c>var()</c> is substituted, for a custom property its computed value (a length in px).</summary>
    public TypedCustomValue Typed { get; }

    /// <summary>The value as the style stores it (<see cref="ComputedStyle.GetPropertyValue(string)"/>) when not <see cref="HasTypedValue"/>; null when a custom property is no longer set (guaranteed-invalid) for the element.</summary>
    public string? Text { get; }

    /// <summary>The value as CSS text, whichever form it has. Allocates for a typed value.</summary>
    public string? ToCss() => HasTypedValue ? Typed.ToCss() : Text;
}

/// <summary>
/// Caller-owned storage for <see cref="DocumentStyles.ResolveInto"/>. Create one and pass it to every call: it keeps its buffers, so a call after the
/// first few allocates nothing on the typed path. A scratch holds the result of the latest call only, and is not safe for use by two threads at once.
/// </summary>
public sealed class StyleScratch
{
    internal struct Frame
    {
        public int Index;
        public uint ParentMask;
        public int ParentStart;
        public int ParentCount;
        public bool Classic;
    }

    private ResolvedValue[] _values = new ResolvedValue[32];
    private int[] _slots = new int[32];
    private int _count;

    internal Frame[] Frames = new Frame[32];
    internal int FrameCount;
    internal readonly string[] Names = new string[32];
    internal readonly RegisteredProperty?[] Registered = new RegisteredProperty?[32];
    internal readonly TypedCustomValue[] Computed = new TypedCustomValue[32];
    internal readonly System.Collections.Generic.Dictionary<ComputedStyle, LengthContext> Lengths = new(System.Collections.Generic.ReferenceEqualityComparer.Instance);

    /// <summary>The most values one call writes; further values are dropped and <see cref="IsTruncated"/> says so. Default 4,194,304.</summary>
    public int MaxValues { get; init; } = 1 << 22;

    /// <summary>True when the latest call hit <see cref="MaxValues"/>.</summary>
    public bool IsTruncated { get; private set; }

    /// <summary>The document the latest call read.</summary>
    public Document? Document { get; private set; }

    /// <summary>The number of values the latest call wrote.</summary>
    public int Count => _count;

    /// <summary>The values of the latest call: the overridden element first, then its descendants in document order; within an element, custom properties first.</summary>
    public ReadOnlySpan<ResolvedValue> Values => new(_values, 0, _count);

    /// <summary>One value of the latest call.</summary>
    /// <param name="index">0 up to <see cref="Count"/> exclusive.</param>
    /// <exception cref="ArgumentOutOfRangeException">The index is out of range.</exception>
    public ResolvedValue this[int index] => (uint)index < (uint)_count ? _values[index] : throw new ArgumentOutOfRangeException(nameof(index));

    internal void Begin(Document document)
    {
        Document = document;
        _count = 0;
        FrameCount = 0;
        IsTruncated = false;
        if (Lengths.Count > 1024)
        {
            Lengths.Clear();
        }
    }

    internal int SlotAt(int i) => _slots[i];

    internal ResolvedValue At(int i) => _values[i];

    internal void Truncate(int count) => _count = count;

    internal void Add(in ResolvedValue value, int slot)
    {
        if (_count >= MaxValues)
        {
            IsTruncated = true;
            return;
        }

        if (_count == _values.Length)
        {
            Array.Resize(ref _values, (int)Math.Min((long)_values.Length * 2, Array.MaxLength));
            Array.Resize(ref _slots, _values.Length);
        }

        _values[_count] = value;
        _slots[_count++] = slot;
    }

    internal void Push(in Frame frame)
    {
        if (FrameCount == Frames.Length)
        {
            Array.Resize(ref Frames, Frames.Length * 2);
        }

        Frames[FrameCount++] = frame;
    }
}
