namespace BethesdaMultitool.Core.EsmView;

/// <summary>
///     The stored red, green and blue bytes of a color value the record panel draws a swatch for, to the right of the
///     value's text (<see cref="EsmPropertyEntry.Swatch" />; WEATHER-PRES-1). The swatch shows the bytes as stored,
///     opaque: no gamma, color-space or engine-side scaling step, and no alpha (a stored alpha stays in the value's
///     text, where the record has one).
/// </summary>
/// <param name="R">The stored red byte.</param>
/// <param name="G">The stored green byte.</param>
/// <param name="B">The stored blue byte.</param>
public readonly record struct RgbSwatch(byte R, byte G, byte B)
{
    /// <summary>
    ///     The catalog key of a swatch's accessible name, formatted with <see cref="R" />, <see cref="G" /> and
    ///     <see cref="B" /> in that order: "Color swatch, red {0}, green {1}, blue {2}".
    /// </summary>
    internal const string AccessibleNameKey = "PropertyPanel_ColorSwatchName";
}
