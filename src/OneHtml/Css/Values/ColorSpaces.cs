namespace RecursiveAI.OneHtml.Css;

/// <summary>
/// The kinds of analogous color components of CSS Color 4 section 12.2. When a color with a missing (<c>none</c>) component is
/// converted to another space, the component of the same role in the new space is missing too.
/// </summary>
public enum ColorComponentRole : byte
{
    /// <summary>No analogous component in any other space (for example HWB whiteness and blackness).</summary>
    None,

    /// <summary>Red in an RGB-like space, or X in XYZ.</summary>
    Red,

    /// <summary>Green, or Y in XYZ.</summary>
    Green,

    /// <summary>Blue, or Z in XYZ.</summary>
    Blue,

    /// <summary>Lightness: HSL lightness, and L in Lab, LCH, Oklab and Oklch.</summary>
    Lightness,

    /// <summary>Colorfulness: HSL saturation, and chroma in LCH and Oklch.</summary>
    Colorfulness,

    /// <summary>Hue: HSL, HWB, LCH and Oklch.</summary>
    Hue,

    /// <summary>The first opponent axis, a in Lab and Oklab.</summary>
    OpponentA,

    /// <summary>The second opponent axis, b in Lab and Oklab.</summary>
    OpponentB,
}

/// <summary>Facts about <see cref="ColorSpace"/> values that a renderer shares with the library's color mixing.</summary>
public static class ColorSpaces
{
    /// <summary>
    /// The role of component <paramref name="index"/> (0, 1 or 2, as <see cref="CssColor.C1"/> to <see cref="CssColor.C3"/>) of
    /// <paramref name="space"/> in the analogous-component table of CSS Color 4 section 12.2. Carry a missing component
    /// to the component of the same role in the target space, and no other.
    /// </summary>
    /// <param name="space">The color space.</param>
    /// <param name="index">0, 1 or 2.</param>
    /// <returns><see cref="ColorComponentRole.None"/> when the component has no analogue, or the index is out of range.</returns>
    public static ColorComponentRole GetComponentRole(ColorSpace space, int index)
    {
        if (index is < 0 or > 2)
        {
            return ColorComponentRole.None;
        }

        return space switch
        {
            ColorSpace.Hsl => index switch { 0 => ColorComponentRole.Hue, 1 => ColorComponentRole.Colorfulness, _ => ColorComponentRole.Lightness },
            ColorSpace.Hwb => index == 0 ? ColorComponentRole.Hue : ColorComponentRole.None,
            ColorSpace.Lab or ColorSpace.Oklab => index switch { 0 => ColorComponentRole.Lightness, 1 => ColorComponentRole.OpponentA, _ => ColorComponentRole.OpponentB },
            ColorSpace.Lch or ColorSpace.Oklch => index switch { 0 => ColorComponentRole.Lightness, 1 => ColorComponentRole.Colorfulness, _ => ColorComponentRole.Hue },
            _ => index switch { 0 => ColorComponentRole.Red, 1 => ColorComponentRole.Green, _ => ColorComponentRole.Blue },
        };
    }

    /// <summary>
    /// The missing-component mask (bit 0 to 2 for components 1 to 3) that a color with <paramref name="sourceMask"/> missing components in
    /// <paramref name="source"/> carries into <paramref name="target"/> when converted (CSS Color 4 section 12.2). Alpha is not part of it.
    /// </summary>
    /// <param name="source">The space the color is in.</param>
    /// <param name="sourceMask">Bit 0 to 2: component 1 to 3 is missing; other bits are ignored.</param>
    /// <param name="target">The space it is converted to.</param>
    public static byte CarryMissingComponents(ColorSpace source, byte sourceMask, ColorSpace target) =>
        source == target ? (byte)(sourceMask & 7) : ColorMath.CarryMissing(source, (byte)(sourceMask & 7), target);
}
