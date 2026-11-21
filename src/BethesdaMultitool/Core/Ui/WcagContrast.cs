using System.Globalization;

namespace BethesdaMultitool.Core.Ui;

/// <summary>An sRGB color with its alpha, as XAML states one (#AARRGGBB, or #RRGGBB for an opaque color).</summary>
internal readonly record struct ArgbColor(byte A, byte R, byte G, byte B)
{
    /// <summary>Whether the color covers what lies under it.</summary>
    internal bool IsOpaque => A == 0xFF;

    /// <summary>#RRGGBB for an opaque color, #AARRGGBB otherwise.</summary>
    public override string ToString() =>
        IsOpaque ? $"#{R:X2}{G:X2}{B:X2}" : $"#{A:X2}{R:X2}{G:X2}{B:X2}";
}

/// <summary>
///     WCAG 2.x contrast (ours, from the WCAG 2.2 definitions of relative luminance and contrast ratio): the
///     luminance of an sRGB color, the ratio of two colors, and the composite of a translucent color over an opaque
///     one, as XAML blends a brush over what lies under it.
/// </summary>
internal static class WcagContrast
{
    /// <summary>The relative luminance of the color's red, green and blue (its alpha is not read).</summary>
    internal static double RelativeLuminance(ArgbColor color) =>
        (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));

    /// <summary>The contrast ratio of two opaque colors: (lighter + 0.05) / (darker + 0.05), 1 to 21.</summary>
    internal static double Ratio(ArgbColor first, ArgbColor second)
    {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    /// <summary>
    ///     The opaque color a translucent <paramref name="top" /> gives over an opaque <paramref name="bottom" />: each
    ///     channel top x a + bottom x (1 - a), a = alpha / 255, rounded half to even.
    /// </summary>
    internal static ArgbColor Over(ArgbColor top, ArgbColor bottom)
    {
        if (!bottom.IsOpaque)
        {
            throw new ArgumentException($"The color under {top} must be opaque: {bottom}.", nameof(bottom));
        }

        var alpha = top.A / 255.0;
        return new ArgbColor(0xFF, Blend(top.R, bottom.R, alpha), Blend(top.G, bottom.G, alpha),
            Blend(top.B, bottom.B, alpha));
    }

    /// <summary>The color with its alpha scaled by a brush's Opacity (alpha x opacity, rounded half to even).</summary>
    internal static ArgbColor WithOpacity(ArgbColor color, double opacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(opacity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(opacity, 1.0);
        return color with { A = (byte)Math.Round(color.A * opacity, MidpointRounding.ToEven) };
    }

    /// <summary>Parses a XAML hex color: #AARRGGBB or #RRGGBB (opaque). Throws on anything else.</summary>
    internal static ArgbColor ParseXamlColor(string text)
    {
        return TryParseXamlColor(text, out var color)
            ? color
            : throw new FormatException($"Not a XAML hex color (#AARRGGBB or #RRGGBB): '{text}'.");
    }

    /// <summary>Parses a XAML hex color: #AARRGGBB or #RRGGBB (opaque); false for a named color or else.</summary>
    internal static bool TryParseXamlColor(string? text, out ArgbColor color)
    {
        color = default;
        var digits = text?.Trim();
        if (digits is null || !digits.StartsWith('#'))
        {
            return false;
        }

        digits = digits[1..];
        if (digits.Length == 6)
        {
            digits = "FF" + digits;
        }

        if (digits.Length != 8 || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture,
                out var value))
        {
            return false;
        }

        color = new ArgbColor((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
        return true;
    }

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static byte Blend(byte top, byte bottom, double alpha) =>
        (byte)Math.Round((top * alpha) + (bottom * (1 - alpha)), MidpointRounding.ToEven);
}
