using System.Globalization;
using BethesdaMultitool.Core.Formats.Battlespire;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     GAME.EXE's sky sheet as static rules (S-1 to S-9 in docs/formats/battlespire-game-exe-sky-water-20261027.md; read,
///     emulated and independently verified 2026-10-27): a world plane above the eye, drawn first in full screen rows over
///     its clipped quad, its texture anchored to the eye along the world diagonals.
/// </summary>
/// <remarks>
///     <para>
///         <b>Height</b> (S-3): <c>sub_26238</c> sets [0x16C228] to -400 for level 2 and -600 for levels 3, 5, 6, 7 and 8,
///         and keeps -10000 for levels 1 and 4 and every multiplayer load (its local level 9); level L reads LEVELS.TXT line
///         L, level 8 line 7. Each frame the plane is float(feet y + [0x16C228]) unless -10000, and the eye is 72 above the
///         feet, so the plane lies 328 (line 2) or 528 above a standing eye. With -10000 the plane keeps <c>sub_71c00</c>'s
///         height 0 (0x71C25), world y 0 [Read; no retail line reaches it].
///     </para>
///     <para>
///         <b>Quad</b> (S-4, S-8): (+-S, H, +-S) about the world origin, S = 50 x far (50.0 at 0xD7BF8), the far plane 10 S
///         while it is clipped; one full-width span per row from the clipped quad's top row to its bottom row.
///     </para>
///     <para>
///         <b>Texture</b> (S-5, S-7): u = 0.25 (Qx + Qz) + o and v = 0.25 (Qz - Qx) + o texels, Q the plane hit relative to
///         the eye in world units, one texel each 2.83 world units along the world diagonals. In integers the rasterizer's
///         8.8 value is trunc(64 (Qx + Qz)) plus the low 16 bits of the raw float bits of the origin -S/2 + s, and the texel
///         is that sum shifted right 8, masked to the image (<see cref="Texel" />). The step is
///         s = ((clock mod 100,000) / d) mod trunc(S) (0x6A89F..0x6A8CF), d 150 after every load and 100 after the
///         full-screen interface closes (V-2); one step moves u and v by -2^(15 - E) texels, E = floor(log2(S / 2)), a drift
///         toward native +z of 4 x 2^(15 - E) world units.
///     </para>
///     <para>
///         <b>Light</b> (S-9): L = 0x3F00, HTBL row 31, full bright, no ambient and no point light.
///     </para>
/// </remarks>
internal static class BattlespireSkySheet
{
    /// <summary>The plane's offset from the feet on line 2 (0x263E4): -400, 328 above a standing eye.</summary>
    public const int Line2Offset = -400;

    /// <summary>The plane's offset from the feet on lines 3, 5, 6 and 7: -600, 528 above a standing eye.</summary>
    public const int HighOffset = -600;

    /// <summary>The eye above the feet: 72 (0x3D0D9..0x3D0E4).</summary>
    public const double EyeHeight = BattlespireWalkMotion.EyeHeight;

    /// <summary>The quad's half extent per unit of far distance: 50 (0xD7BF8).</summary>
    public const double SizeFactor = 50;

    /// <summary>The far plane while the quad is clipped, per unit of S: 10 (0x6A1E0..0x6A1F6).</summary>
    public const double FarFactor = 10;

    /// <summary>The near plane GAME.EXE clips the quad against, in world units: 10.</summary>
    public const double NearPlane = 10;

    /// <summary>The sky image's side: 256, drawn at a 256-byte pitch.</summary>
    public const int ImageSize = 256;

    /// <summary>The mask of a sky texel coordinate: 0xFF.</summary>
    public const int TexelMask = 0xFF;

    /// <summary>The step divisor after the full-screen interface closes (0x71C8E, 0x71C98): 100 ms.</summary>
    public const int InterfaceDivisor = 100;

    /// <summary>The step divisor after every LoadMap or saved-game load (sub_72198 at 0x266FF): 150 ms.</summary>
    public const int LoadDivisor = 150;

    /// <summary>The HTBL row the sheet draws: 31, light 0x3F00 (0x71CA2).</summary>
    public const int LightRow = 31;

    /// <summary>
    ///     The plane's offset from the feet for a LEVELS.TXT line (see the type remarks): -400 for line 2, -600 for lines 3,
    ///     5, 6 and 7, null for every other line (levels 1 and 4 and every multiplayer load keep -10000).
    /// </summary>
    /// <param name="line">The 1-based LEVELS.TXT line.</param>
    /// <returns>The offset, or null.</returns>
    public static int? PlaneOffset(int line)
    {
        return line switch
        {
            2 => Line2Offset,
            3 or 5 or 6 or 7 => HighOffset,
            _ => null
        };
    }

    /// <summary>
    ///     The plane's world y (y down) for an eye: eye y + 72 + offset, or world y 0 when the line keeps no offset (0x71C25).
    /// </summary>
    /// <param name="offset">The line's offset (<see cref="PlaneOffset" />), or null.</param>
    /// <param name="eyeY">The eye's world y, y down.</param>
    /// <returns>The plane's world y.</returns>
    public static double PlaneY(int? offset, double eyeY)
    {
        return offset is { } value ? eyeY + EyeHeight + value : 0;
    }

    /// <summary>
    ///     The plane's y relative to the eye, y down (negative above): 72 + offset, or minus the eye's y on a line with no
    ///     offset (the plane at world y 0); <see cref="PlaneY" /> less the eye's y, without its rounding.
    /// </summary>
    /// <param name="offset">The line's offset, or null.</param>
    /// <param name="eyeY">The eye's world y, y down.</param>
    /// <returns>The plane's y relative to the eye.</returns>
    public static double Rise(int? offset, double eyeY)
    {
        return offset is { } value ? EyeHeight + value : -eyeY;
    }

    /// <summary>The quad's half extent S for a far distance: 50 x far.</summary>
    /// <param name="far">The far distance in effect when <c>sub_71c00</c> ran.</param>
    /// <returns>S, in world units.</returns>
    public static double Size(int far)
    {
        return SizeFactor * far;
    }

    /// <summary>
    ///     The raw bits of the float32 origin -S/2 + s. GAME.EXE's x87 runs at 24-bit precision toward zero; -S/2 + s is an
    ///     integer (S/2 = 25 x far, far an int32, 0x11178) and below 2^24 in magnitude for every quad the renderer draws (it
    ///     declines S above 33,554,430; retail S/2 is at most 87,500), so the conversion is exact either way (truncated
    ///     toward zero or rounded, exact here).
    /// </summary>
    /// <param name="size">S.</param>
    /// <param name="step">The scroll step s.</param>
    /// <returns>The bits.</returns>
    public static uint OriginBits(double size, int step)
    {
        return BitConverter.SingleToUInt32Bits((float)(-size / 2 + step));
    }

    /// <summary>The origin the rasterizer adds to both 8.8 coordinates: the low 16 bits of <see cref="OriginBits" />.</summary>
    /// <param name="size">S.</param>
    /// <param name="step">The scroll step s.</param>
    /// <returns>The origin, 0 to 65,535.</returns>
    public static int Origin(double size, int step)
    {
        return (int)(OriginBits(size, step) & 0xFFFF);
    }

    /// <summary>
    ///     The scroll step: s = (render clock / d) mod trunc(S) (0x6A89F..0x6A8CF: an unsigned divide by the divisor, then by
    ///     trunc S, keeping the remainder).
    /// </summary>
    /// <param name="renderClock">The render clock, 0 to 99,999 ms.</param>
    /// <param name="divisor">The step divisor, 100 or 150.</param>
    /// <param name="truncatedSize">trunc(S), positive.</param>
    /// <returns>s.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The clock is negative or the divisor or size is not positive.</exception>
    public static int Step(int renderClock, int divisor, int truncatedSize)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(renderClock);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(divisor);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(truncatedSize);
        return (renderClock / divisor) % truncatedSize;
    }

    /// <summary>
    ///     A texel coordinate: ((trunc(64 along) + origin) &gt;&gt; 8) &amp; mask, along = Qx + Qz for u and Qz - Qx for v
    ///     (S-5 for the sky, mask 0xFF; W-4 for the water, mask 0x7F). The sum is formed in 64 bits, so its low 16 bits, all
    ///     the texel reads, equal GAME.EXE's 32-bit sum.
    /// </summary>
    /// <param name="along">Qx + Qz or Qz - Qx, in world units.</param>
    /// <param name="origin">The origin (<see cref="Origin" />).</param>
    /// <param name="mask">0xFF or 0x7F.</param>
    /// <returns>The texel coordinate.</returns>
    public static int Texel(double along, int origin, int mask)
    {
        return (int)((((long)Math.Truncate(64 * along) + origin) >> 8) & mask);
    }

    /// <summary>
    ///     The image stem a LEVELS.TXT column 5 name selects: GAME.EXE's base-40 key of its first six characters before '.',
    ///     case folded (<c>sub_75154</c>, called at 0x71CB4), decoded again (<see cref="BattlespireTextureName" />); or null
    ///     with GAME.EXE's own complaint when a character is illegal ("TEXTURE FILE ERROR").
    /// </summary>
    /// <param name="column5">The column 5 name, such as <c>sky1.bsi</c>.</param>
    /// <returns>The stem, or null and the reason.</returns>
    public static (string? Stem, string? Reason) Stem(string column5)
    {
        ArgumentNullException.ThrowIfNull(column5);
        try
        {
            var stem = BattlespireTextureName.Decode(BattlespireTextureName.Encode(column5));
            return stem is null
                ? (null, "LEVELS.TXT names the sky sheet '" + column5 + "', which encodes to no texture name")
                : (stem, null);
        }
        catch (ArgumentException)
        {
            return (null, "LEVELS.TXT names the sky sheet '" + column5 + "', which holds a character GAME.EXE's " +
                          "texture key refuses (TEXTURE FILE ERROR)");
        }
    }

    /// <summary>
    ///     The sheet's drift at the first step, in world units a second toward native +z: 4 x 2^(15 - E) world units a step,
    ///     E = floor(log2(S / 2)), 1,000 / d steps a second (40 at S 100,000 and d 100).
    /// </summary>
    /// <param name="size">S, at least 2.</param>
    /// <param name="divisor">The step divisor.</param>
    /// <returns>The drift rate.</returns>
    public static double DriftPerSecond(double size, int divisor)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 2d);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(divisor);
        var exponent = Math.ILogB(size / 2);
        return 4 * Math.ScaleB(1d, 15 - exponent) * 1000d / divisor;
    }

    /// <summary>The plane's place for a summary: <c>528 above the eye</c>, or world y 0 for a line with no offset.</summary>
    /// <param name="offset">The line's offset, or null.</param>
    /// <returns>The description.</returns>
    public static string DescribeHeight(int? offset)
    {
        return offset is { } value
            ? string.Create(CultureInfo.InvariantCulture, $"{-(value + EyeHeight):0} above the eye ({-value:0} above the feet)")
            : "at world y 0 (GAME.EXE keeps sub_71c00's height 0 on a line without a sky offset; Read, no retail line)";
    }
}
