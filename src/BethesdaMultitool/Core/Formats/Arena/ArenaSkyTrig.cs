namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>
///     ACD.EXE's fixed-point trigonometry for the exterior sky (docs/formats/arena-acd-exe-exterior-sky-20261026.md
///     section 2.5; verifier claims re-7, V-2 and V-3): every sky object is turned through the executable's 640-word sine
///     table with 16-bit products, and the table and the integer forms are load-bearing (exact float trigonometry draws
///     another frame on 4,267 of 32,768 sky states).
/// </summary>
/// <remarks>
///     <para>
///         S(a) = T[a] and C(a) = T[a + 128] for a in 0 to 511 (every angle is masked to its low nine bits here, as the
///         callers mask it). <see cref="W16" /> wraps to a signed 16-bit value, <see cref="HighWord" /> is
///         w16(floor(a b / 65,536)) and <see cref="Negate" /> maps -32,768 to 32,767, as the routines' <c>neg</c> of a
///         word does through the table's one minimum.
///     </para>
///     <para>
///         Each rotation first doubles both inputs with a 16-bit wrap (<c>add ax, ax</c>): 0000:93F0 turns (x, y),
///         0000:9388 turns (y, z) and leaves the low word of its last product, w16(2z C), in AX, and 0000:93BC turns (x, z).
///         <see cref="SkyPoint" /> is 0000:E51B: the clock turns (x, y) by t = (CCFE &gt;&gt; 1) &amp; 0x1FF, the latitude
///         tilts (y, z) by -(CB66 + E052) &amp; 0x1FF, the heading turns (x, z); a depth of 1,000 or less is hidden, else
///         the point projects at 160 / depth with a truncating division (0000:E032). <see cref="Ring" /> places a sky
///         object 10,000 units out and <see cref="ProjectRing" /> projects it by the heading alone (292B:057F, visible when
///         the depth exceeds 100).
///     </para>
/// </remarks>
internal sealed class ArenaSkyTrig
{
    /// <summary>The play view's centre column C3D6 (0000:A5D1).</summary>
    public const int CenterColumn = 159;

    /// <summary>The focal length [CCF4] = [CCF6] (no writer).</summary>
    public const int FocalLength = 160;

    /// <summary>The depth at or below which 0000:E51B reports a point hidden.</summary>
    public const int SkyPointDepthLimit = 1000;

    /// <summary>The depth a ring object must exceed to be drawn (292B:057F).</summary>
    public const int RingDepthLimit = 100;

    /// <summary>The ring radius the loader places horizon images, clouds and the volcano at.</summary>
    public const int RingRadius = 10_000;

    private readonly short[] _sine;

    /// <summary>The trigonometry over an executable's sine table.</summary>
    /// <param name="tables">The executable's sky tables.</param>
    public ArenaSkyTrig(ArenaSkyTables tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        _sine = [.. tables.Sine];
    }

    /// <summary>The trigonometry over a sine table of 640 words.</summary>
    /// <param name="sine">The table.</param>
    /// <exception cref="ArgumentException">The table does not hold 640 words.</exception>
    public ArenaSkyTrig(IReadOnlyList<short> sine)
    {
        ArgumentNullException.ThrowIfNull(sine);
        if (sine.Count != ArenaSkyTables.SineEntries)
        {
            throw new ArgumentException("ACD.EXE's sine table holds 640 words.", nameof(sine));
        }

        _sine = [.. sine];
    }

    /// <summary>S(a), the table's entry a (a masked to 0 to 511).</summary>
    /// <param name="angle">The angle, 512 a turn.</param>
    /// <returns>The sine word.</returns>
    public int Sin(int angle)
    {
        return _sine[angle & 0x1FF];
    }

    /// <summary>C(a), the table's entry a + 128 (a masked to 0 to 511).</summary>
    /// <param name="angle">The angle, 512 a turn.</param>
    /// <returns>The cosine word.</returns>
    public int Cos(int angle)
    {
        return _sine[(angle & 0x1FF) + 128];
    }

    /// <summary>
    ///     0000:93F0: (x, y) turned by a: with x2 = w16(2x) and y2 = w16(2y), (w16(hi(x2, C) + hi(y2, S)),
    ///     w16(hi(x2, neg(S)) + hi(y2, C))).
    /// </summary>
    public (int X, int Y) RotateXy(int x, int y, int angle)
    {
        var (x2, y2) = (W16(2 * x), W16(2 * y));
        var (c, s) = (Cos(angle), Sin(angle));
        return (W16(HighWord(x2, c) + HighWord(y2, s)), W16(HighWord(x2, Negate(s)) + HighWord(y2, c)));
    }

    /// <summary>
    ///     0000:9388: (y, z) turned by a the same way, with the low word of its last product, w16(z2 C), the value it
    ///     leaves in AX (moon 2 takes it as its x, V-3).
    /// </summary>
    public (int Y, int Z, int Leftover) RotateYz(int y, int z, int angle)
    {
        var (y2, z2) = (W16(2 * y), W16(2 * z));
        var (c, s) = (Cos(angle), Sin(angle));
        return (W16(HighWord(y2, c) + HighWord(z2, s)), W16(HighWord(y2, Negate(s)) + HighWord(z2, c)), W16(z2 * c));
    }

    /// <summary>0000:93BC: (x, z) turned by a: (w16(hi(x2, C) + hi(z2, neg(S))), w16(hi(x2, S) + hi(z2, C))).</summary>
    public (int X, int Z) RotateXz(int x, int z, int angle)
    {
        var (x2, z2) = (W16(2 * x), W16(2 * z));
        var (c, s) = (Cos(angle), Sin(angle));
        return (W16(HighWord(x2, c) + HighWord(z2, Negate(s))), W16(HighWord(x2, s) + HighWord(z2, c)));
    }

    /// <summary>
    ///     0000:E51B: a sky point (x west, y down, z south) turned by the clock, tilted by the latitude and turned by the
    ///     heading; hidden at a depth of 1,000 or less, when the point is the turned (x, y) unprojected; else its
    ///     projection (trunc(160 x / z), trunc(160 y / z)) relative to the view's centre column and horizon row.
    /// </summary>
    /// <param name="x">The point's x.</param>
    /// <param name="y">The point's y.</param>
    /// <param name="z">The point's z.</param>
    /// <param name="ccfe">The clock word CCFE (0 to 1,023).</param>
    /// <param name="skyWord">The latitude word CB66 (0 to 511).</param>
    /// <param name="tilt">The object's E052: 13 for the sun and the stars, 30 for moon 1, 45 for moon 2.</param>
    /// <param name="heading">The heading C3DA, 512 a turn (0 south, 0x80 west, clockwise).</param>
    /// <returns>The point and whether 0000:E51B reports it hidden.</returns>
    public (int X, int Y, bool Hidden) SkyPoint(int x, int y, int z, int ccfe, int skyWord, int tilt, int heading)
    {
        var (x1, y1) = RotateXy(x, y, (ccfe >> 1) & 0x1FF);
        var (y2, z2, _) = RotateYz(y1, z, -(skyWord + tilt) & 0x1FF);
        var (x3, z3) = RotateXz(x1, z2, heading & 0x1FF);
        if (z3 <= SkyPointDepthLimit)
        {
            return (x3, y2, true);
        }

        return (Idiv(x3 * FocalLength, z3), Idiv(y2 * FocalLength, z3), false);
    }

    /// <summary>A ring object at angle a: (w16(2 hi(10,000, S(a))), w16(2 hi(10,000, C(a)))).</summary>
    /// <param name="angle">The angle, 512 a turn.</param>
    /// <returns>The object's (x, z).</returns>
    public (short Dx, short Dz) Ring(int angle)
    {
        return ((short)W16(2 * HighWord(RingRadius, Sin(angle))), (short)W16(2 * HighWord(RingRadius, Cos(angle))));
    }

    /// <summary>
    ///     292B:057F: a ring object turned by the heading through 0000:93BC; visible when the depth exceeds 100, at screen
    ///     column 159 + trunc(160 x' / z') (unwrapped; the callers subtract the image's half width and wrap as the game
    ///     does).
    /// </summary>
    /// <param name="dx">The object's x.</param>
    /// <param name="dz">The object's z.</param>
    /// <param name="heading">The heading, 512 a turn.</param>
    /// <returns>The screen column and whether the object is in front of the viewer.</returns>
    public (int ScreenX, bool Visible) ProjectRing(int dx, int dz, int heading)
    {
        var (xr, zr) = RotateXz(dx, dz, heading & 0x1FF);
        return zr <= RingDepthLimit ? (0, false) : (CenterColumn + Idiv(xr * FocalLength, zr), true);
    }

    /// <summary>A value wrapped to a signed 16-bit word.</summary>
    /// <param name="value">The value.</param>
    /// <returns>Its low 16 bits as a signed word.</returns>
    public static int W16(int value)
    {
        return unchecked((short)value);
    }

    /// <summary>hi(a, b): the high word of the 32-bit product, w16(floor(a b / 65,536)), as <c>imul</c> leaves it in DX.</summary>
    /// <param name="a">The first factor.</param>
    /// <param name="b">The second factor.</param>
    /// <returns>The high word.</returns>
    public static int HighWord(int a, int b)
    {
        return W16((int)(((long)a * b) >> 16));
    }

    /// <summary>neg(s): -s, except that -32,768 becomes 32,767 (the routines negate a table word that has no 16-bit opposite).</summary>
    /// <param name="value">The word.</param>
    /// <returns>Its opposite.</returns>
    public static int Negate(int value)
    {
        return value == short.MinValue ? short.MaxValue : -value;
    }

    /// <summary>A truncating division, <c>idiv</c>'s (0000:E032).</summary>
    /// <param name="numerator">The numerator.</param>
    /// <param name="denominator">The denominator, never 0 here (a visible depth exceeds 100).</param>
    /// <returns>The quotient rounded toward zero.</returns>
    public static int Idiv(int numerator, int denominator)
    {
        return numerator / denominator;
    }
}
