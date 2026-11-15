using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>One decoded view picture of Stormhold or Dawnstar: RGBA bytes, row-major, top row first.</summary>
/// <remarks>
///     <para>
///         <b>Transparency.</b> Every view picture is palettized, and a transparent pixel leaves what is under it
///         (TRAVELS-3D S6 2.1). Decoded, the transparent palette entry is alpha 0 and every other pixel alpha 255; a
///         pixel is transparent here exactly when its alpha is 0. That rests on the PNG decoder writing alpha 0 for a
///         <c>tRNS</c> alpha of 0, which the opt-in retail tests check on the games' own pictures.
///     </para>
/// </remarks>
internal sealed class TravelsPicture
{
    private readonly byte[] _rgba;

    /// <summary>Copies a picture's pixels.</summary>
    /// <param name="name">The picture's file name.</param>
    /// <param name="width">The positive width in pixels.</param>
    /// <param name="height">The positive height in pixels.</param>
    /// <param name="rgba">Exactly <c>width * height * 4</c> bytes: r, g, b, a per pixel, row-major, top row first.</param>
    /// <exception cref="ArgumentException">The name is blank, or the byte count is not the size's.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A size is 0 or less.</exception>
    public TravelsPicture(string name, int width, int height, ReadOnlySpan<byte> rgba)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        var expected = (long)width * height * 4;
        if (rgba.Length != expected)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {width} x {height} picture holds {expected} RGBA bytes; {rgba.Length} were given."), nameof(rgba));
        }

        Name = name;
        Width = width;
        Height = height;
        _rgba = rgba.ToArray();
    }

    /// <summary>The picture's file name.</summary>
    public string Name { get; }

    /// <summary>The width in pixels.</summary>
    public int Width { get; }

    /// <summary>The height in pixels.</summary>
    public int Height { get; }

    /// <summary>The pixels: r, g, b, a, row-major, top row first.</summary>
    public ReadOnlySpan<byte> Rgba => _rgba;

    /// <summary>Whether pixel (x, y) is transparent: its alpha is 0.</summary>
    /// <param name="x">The column, 0 the left.</param>
    /// <param name="y">The row, 0 the top.</param>
    /// <returns>True for a transparent pixel.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The pixel is outside the picture.</exception>
    public bool IsTransparent(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Width);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Height);
        return _rgba[4 * (y * Width + x) + 3] == 0;
    }
}
