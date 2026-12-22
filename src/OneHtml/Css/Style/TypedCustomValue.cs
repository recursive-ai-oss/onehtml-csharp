using System;

namespace RecursiveAI.OneHtml.Css;

/// <summary>The kinds of value a <see cref="TypedCustomValue"/> holds.</summary>
public enum TypedCustomValueKind : byte
{
    /// <summary>A number, for the <c>&lt;number&gt;</c> and <c>&lt;integer&gt;</c> syntaxes.</summary>
    Number = 0,

    /// <summary>A length with its unit, for the <c>&lt;length&gt;</c> and <c>&lt;length-percentage&gt;</c> syntaxes.</summary>
    Length = 1,

    /// <summary>A percentage, for the <c>&lt;percentage&gt;</c> and <c>&lt;length-percentage&gt;</c> syntaxes.</summary>
    Percentage = 2,

    /// <summary>A colour, for the <c>&lt;color&gt;</c> syntax.</summary>
    Color = 3,
}

/// <summary>
/// A value of a registered custom property that is already typed: no CSS text to parse. It is what
/// <see cref="CustomPropertyOverrides.SetTyped"/> takes, and what <see cref="ResolvedValue.Typed"/> gives back, so a host that interpolates a number,
/// a length, a percentage or a colour per frame never builds or reads text.
/// <para>
/// A typed value means the same as the CSS text <see cref="ToCss"/> writes: <c>FromLength(2, CssUnit.Em)</c> is <c>2em</c>, and the registered
/// syntax computes it as it computes that text (an <c>em</c> length becomes px under the element's font size, a percentage stays a percentage in
/// a <c>&lt;length-percentage&gt;</c>). A number zero also matches a <c>&lt;length&gt;</c> syntax, as the text <c>0</c> does. A value the registered
/// syntax does not accept is invalid at computed-value time, as the equivalent text is.
/// </para>
/// </summary>
public readonly struct TypedCustomValue : IEquatable<TypedCustomValue>
{
    private readonly double _number;
    private readonly CssUnit _unit;
    private readonly CssColor _color;
    private readonly TypedCustomValueKind _kind;

    private TypedCustomValue(TypedCustomValueKind kind, double number, CssUnit unit, CssColor color)
    {
        _kind = kind;
        _number = number == 0 ? 0 : number; // -0 and 0 are one value; the text of -0 would not read back as a plain zero
        _unit = unit;
        _color = color;
    }

    /// <summary>Which kind of value this is.</summary>
    public TypedCustomValueKind Kind => _kind;

    /// <summary>The number of a <see cref="TypedCustomValueKind.Number"/>, the magnitude of a length, or the percentage points of a percentage (50 for <c>50%</c>). Zero for a colour.</summary>
    public double Number => _number;

    /// <summary>The unit of a length; <see cref="CssUnit.None"/> for the other kinds.</summary>
    public CssUnit Unit => _unit;

    /// <summary>The colour of a <see cref="TypedCustomValueKind.Color"/>; the default colour for the other kinds.</summary>
    public CssColor Color => _color;

    /// <summary>A number.</summary>
    /// <param name="value">A finite number.</param>
    /// <exception cref="ArgumentException">The number is NaN or infinite, which no CSS text writes.</exception>
    public static TypedCustomValue FromNumber(double value)
    {
        RequireFinite(value);
        return new TypedCustomValue(TypedCustomValueKind.Number, value, CssUnit.None, default);
    }

    /// <summary>A length.</summary>
    /// <param name="value">A finite magnitude.</param>
    /// <param name="unit">A length unit (<see cref="CssUnit.Px"/>, <see cref="CssUnit.Em"/>, <see cref="CssUnit.Vw"/>, ...).</param>
    /// <exception cref="ArgumentException">The magnitude is not finite or the unit is not a length unit.</exception>
    public static TypedCustomValue FromLength(double value, CssUnit unit)
    {
        RequireFinite(value);
        if (CssUnits.GetDimension(unit) != CssDimension.Length)
        {
            throw new ArgumentException("The unit is not a length unit.", nameof(unit));
        }

        return new TypedCustomValue(TypedCustomValueKind.Length, value, unit, default);
    }

    /// <summary>A percentage.</summary>
    /// <param name="percent">A finite number of percentage points: 50 is <c>50%</c>.</param>
    /// <exception cref="ArgumentException">The number is not finite.</exception>
    public static TypedCustomValue FromPercentage(double percent)
    {
        RequireFinite(percent);
        return new TypedCustomValue(TypedCustomValueKind.Percentage, percent, CssUnit.Percent, default);
    }

    /// <summary>A colour.</summary>
    /// <param name="color">The colour. <c>currentcolor</c> is allowed; the registered property then computes it as the text <c>currentcolor</c> does.</param>
    public static TypedCustomValue FromColor(CssColor color) => new(TypedCustomValueKind.Color, 0, CssUnit.None, color);

    private static void RequireFinite(double value)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentException("The value must be a finite number.", nameof(value));
        }
    }

    /// <summary>The value as CSS text: <c>2em</c>, <c>50%</c>, <c>0.5</c>, <c>rgb(255, 0, 0)</c>. Allocates.</summary>
    public string ToCss() => _kind switch
    {
        TypedCustomValueKind.Number => CssUnits.FormatNumber(_number),
        TypedCustomValueKind.Length => CssUnits.FormatNumber(_number) + CssUnits.GetName(_unit),
        TypedCustomValueKind.Percentage => CssUnits.FormatNumber(_number) + "%",
        _ => _color.ToCss(),
    };

    /// <inheritdoc />
    public override string ToString() => ToCss();

    /// <summary>Whether two values have the same kind, magnitude, unit and colour components. Allocates nothing.</summary>
    /// <param name="other">The other value.</param>
    public bool Equals(TypedCustomValue other) =>
        _kind == other._kind && _number.Equals(other._number) && _unit == other._unit && (_kind != TypedCustomValueKind.Color || SameColor(_color, other._color));

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is TypedCustomValue v && Equals(v);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(_kind, _number, _unit, _color.C1, _color.C2, _color.C3, _color.Alpha);

    /// <summary>Equality.</summary>
    public static bool operator ==(TypedCustomValue left, TypedCustomValue right) => left.Equals(right);

    /// <summary>Inequality.</summary>
    public static bool operator !=(TypedCustomValue left, TypedCustomValue right) => !left.Equals(right);

    private static bool SameColor(CssColor a, CssColor b) =>
        a.Space == b.Space && a.C1.Equals(b.C1) && a.C2.Equals(b.C2) && a.C3.Equals(b.C3) && a.Alpha.Equals(b.Alpha) && a.MissingMask == b.MissingMask
        && a.IsLegacy == b.IsLegacy && a.Kind == b.Kind && string.Equals(a.SystemName, b.SystemName, StringComparison.Ordinal)
        && (a.Kind != ColorKind.CurrentColorFunction || a.ToCss() == b.ToCss());

    // Whether the value, written as text and read back, is the same value. A number written with an exponent, a colour with a long alpha or
    // a colour that is not plain legacy sRGB may read back as another value, so the allocation-free path leaves those to the text path.
    internal bool RoundTripsAsText()
    {
        switch (_kind)
        {
            case TypedCustomValueKind.Color:
                CssColor c = _color;
                if (c.Kind != ColorKind.Value || c.SystemName is not null || !c.IsLegacy || c.Space != ColorSpace.Srgb || c.MissingMask != 0)
                {
                    return false;
                }

                double a = c.Alpha * 100;
                return Math.Abs(a - Math.Round(a)) < 1e-9 && IsEightBit(c.C1) && IsEightBit(c.C2) && IsEightBit(c.C3);
            default:
                double m = Math.Abs(_number);
                return m == 0 || (m >= 1e-4 && m <= 1e15);
        }
    }

    private static bool IsEightBit(double channel)
    {
        double v = channel * 255;
        return Math.Abs(v - Math.Round(v)) < 1e-9;
    }
}
