namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The display gamma ramp of the Xbox release of Fallout: Brotherhood of Steel at the default Brightness: a table the
///     console's DAC applies to every byte of the finished frame, so a display transform of the PICTURE, never of a stored
///     color (rule <c>bmt.bos.level.xbox-display-gamma/1</c>; decided by rule on 2026-11-23: draw it).
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Read and emulated (default.xbe 0x0008F330, V-BOOST 2026-10-14; docs/formats/bos-level-worlds.md section 9.7):
///         the Brightness option b drives a gamma ramp out = trunc(255 x (v / 255)^g + 0.5) per channel, g = ((1 - 0.8 b) x
///         2) x 1.2, which is 1.44 at the default b = 0.5, so 128 shows as 95. The PS2's brightness frame copy is the
///         identity at its default (0x0018A950): the ramp is the Xbox's alone.
///     </para>
///     <para>
///         ⚑ The table is the same under every arithmetic the code could use (BOS-XBOX-LIGHT tools/m01_gamma_ramp.py): the
///         exponent as float64 1.44 or float32 1.44000006, the power in float64 or float32, give the same 256 bytes; so do
///         rounding half to even and half up (no v lands on a half). Rivals named by the tests: plain truncation (no +0.5)
///         differs on 117 entries (128 would show as 94), the inverse exponent 1 / 1.44 on 253 (128 as 158), and an
///         sRGB-style 2.2 / 1.44 on 243 (128 as 89). The ramp merges 34 of the 256 codes and fixes only 0, 254 and 255.
///     </para>
///     <para>
///         ⚠ Where it applies: to the display bytes of a finished picture (the 2D top view's surface colors, a capture, the
///         live 3D view), after every blend, exactly once. It is NEVER baked into a palette, an image or a vertex color:
///         the GLB keeps the stored colors, and an additive or blended surface must sum BEFORE the ramp (a ramp per
///         surface would darken a sum the console adds in display codes and only then ramps).
///     </para>
/// </remarks>
internal static class BosXboxDisplayGamma
{
    /// <summary>The Brightness option's default (the slider's middle).</summary>
    public const double DefaultBrightness = 0.5;

    /// <summary>The ramp's exponent at the default Brightness: ((1 - 0.8 x 0.5) x 2) x 1.2.</summary>
    public const double DefaultExponent = 1.44;

    /// <summary>Entries in the ramp: one per display byte.</summary>
    public const int Length = 256;

    private const int ByteMax = 255;

    private static readonly byte[] DefaultTable = Build(DefaultExponent);

    /// <summary>The ramp at the default Brightness: entry v is the byte the DAC shows for the frame byte v.</summary>
    public static ReadOnlySpan<byte> Default => DefaultTable;

    /// <summary>The exponent a Brightness value gives: ((1 - 0.8 b) x 2) x 1.2 (0x0008F330).</summary>
    /// <param name="brightness">The option, 0 to 1.</param>
    /// <returns>The exponent.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The value is not finite or outside 0 to 1.</exception>
    public static double Exponent(double brightness)
    {
        if (!double.IsFinite(brightness) || brightness is < 0 or > 1)
        {
            throw new ArgumentOutOfRangeException(nameof(brightness));
        }

        return (1 - 0.8 * brightness) * 2 * 1.2;
    }

    /// <summary>The ramp for an exponent: trunc(255 x (v / 255)^g + 0.5) for v = 0 to 255.</summary>
    /// <param name="exponent">The exponent, positive and finite.</param>
    /// <returns>A new 256-byte table.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The exponent is not positive and finite.</exception>
    public static byte[] Build(double exponent)
    {
        if (!double.IsFinite(exponent) || exponent <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(exponent));
        }

        var table = new byte[Length];
        for (var v = 0; v < Length; v++)
        {
            table[v] = (byte)Math.Min(ByteMax, Math.Truncate(ByteMax * Math.Pow(v / (double)ByteMax, exponent) + 0.5));
        }

        return table;
    }

    /// <summary>The byte the default ramp shows for a frame byte.</summary>
    /// <param name="value">The frame byte.</param>
    /// <returns>The displayed byte.</returns>
    public static byte Apply(byte value)
    {
        return DefaultTable[value];
    }
}
