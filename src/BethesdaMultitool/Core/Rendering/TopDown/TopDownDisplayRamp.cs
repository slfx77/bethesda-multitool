namespace BethesdaMultitool.Core.Rendering.TopDown;

/// <summary>
///     A display transform of a finished top-view picture: one 256-entry table the RGB bytes of every pixel pass through,
///     after the surfaces are composed and reduced, exactly once (a game's DAC ramp, such as the Xbox Brotherhood of
///     Steel's, <c>BosXboxDisplayGamma</c>). Alpha is never changed, and no surface color, image or palette is.
/// </summary>
/// <remarks>
///     <para>
///         A tile is premultiplied (<see cref="TopDownRasterizer.RenderInto" />): an opaque pixel's channel goes through
///         the table as it is; a partly covered pixel's channel is first unpremultiplied (c x 255 / a, rounded half up), then
///         ramped, then premultiplied again (r x a / 255, rounded half up); a transparent pixel stays transparent black.
///         So the ramp acts on the color the pixel shows, as the console's DAC acts on the frame, and a composite over the
///         map's own background is that background's business. A straight-alpha picture (the CLI's PNG rows, after
///         <see cref="TopDownRasterizer.Unpremultiply" />) goes through <see cref="ApplyStraight" />: its RGB through the
///         table, alpha untouched.
///     </para>
///     <para>
///         ⚠ The order matters: the ramp follows every composition and every reduction of the coarser levels
///         (<see cref="TopDownRasterizer" />), as a DAC follows the frame. Ramping a level's base pixels before a box
///         reduction would average ramped codes, which nothing on the console does.
///     </para>
/// </remarks>
internal sealed class TopDownDisplayRamp
{
    private const int ByteMax = 255;

    private readonly byte[] _table;

    /// <summary>Copies a 256-entry table.</summary>
    /// <param name="table">The displayed byte per picture byte.</param>
    /// <param name="ruleId">The rule the table states (rows, reports).</param>
    /// <exception cref="ArgumentException">The table does not hold exactly 256 entries, or the rule is blank.</exception>
    public TopDownDisplayRamp(ReadOnlySpan<byte> table, string ruleId)
    {
        if (table.Length != ByteMax + 1)
        {
            throw new ArgumentException("A display ramp holds exactly 256 entries.", nameof(table));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(ruleId);
        _table = table.ToArray();
        RuleId = ruleId;
    }

    /// <summary>The rule the table states.</summary>
    public string RuleId { get; }

    /// <summary>The displayed byte of a picture byte.</summary>
    /// <param name="value">The picture byte.</param>
    /// <returns>The table's entry.</returns>
    public byte this[byte value] => _table[value];

    /// <summary>Ramps premultiplied RGBA8 pixels in place (see the type remarks).</summary>
    /// <param name="pixels">Whole RGBA pixels, premultiplied.</param>
    /// <exception cref="ArgumentException">The span is not whole pixels.</exception>
    public void ApplyPremultiplied(Span<byte> pixels)
    {
        RequireWholePixels(pixels);
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            var alpha = pixels[offset + 3];
            if (alpha == 0)
            {
                continue;
            }

            for (var channel = 0; channel < 3; channel++)
            {
                var stored = pixels[offset + channel];
                if (alpha == ByteMax)
                {
                    pixels[offset + channel] = _table[stored];
                    continue;
                }

                var straight = TopDownImage.RoundToByte(stored * (double)ByteMax / alpha);
                pixels[offset + channel] = TopDownImage.RoundToByte(_table[straight] * (double)alpha / ByteMax);
            }
        }
    }

    /// <summary>Ramps straight-alpha RGBA8 pixels in place: RGB through the table, alpha untouched.</summary>
    /// <param name="pixels">Whole RGBA pixels, straight alpha.</param>
    /// <exception cref="ArgumentException">The span is not whole pixels.</exception>
    public void ApplyStraight(Span<byte> pixels)
    {
        RequireWholePixels(pixels);
        for (var offset = 0; offset < pixels.Length; offset += 4)
        {
            pixels[offset] = _table[pixels[offset]];
            pixels[offset + 1] = _table[pixels[offset + 1]];
            pixels[offset + 2] = _table[pixels[offset + 2]];
        }
    }

    private static void RequireWholePixels(Span<byte> pixels)
    {
        if (pixels.Length % 4 != 0)
        {
            throw new ArgumentException("A display ramp takes whole RGBA pixels.", nameof(pixels));
        }
    }
}
