namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     How a billboard's pixels reach the frame in <c>6r51.app</c> (the billboard reading's claim C45, confirmed by its
///     second reader with one addition: a mode other than 0 or 1 draws nothing; docs/formats/reference/shadowkey.md,
///     BILLBOARDS).
/// </summary>
internal enum ShadowkeyBillboardBlend
{
    /// <summary>Nothing is drawn (mode 1 with step 0, or a mode other than 0 and 1).</summary>
    NotDrawn = 0,

    /// <summary>A quarter of the sprite's color code over three quarters of the code behind it (mode 1, step 1).</summary>
    Quarter = 1,

    /// <summary>Half the sprite's color code plus half the code behind it (mode 1, step 2).</summary>
    Half = 2,

    /// <summary>Three quarters of the sprite's color code (mode 1, step 3).</summary>
    ThreeQuarters = 3,

    /// <summary>Opaque (mode 0; or mode 1 with step 4, 5 and more, or negative).</summary>
    Opaque = 4
}

/// <summary>
///     The arithmetic of <c>6r51.app</c>'s billboards, as read from the program and checked by a second reader
///     (docs/formats/reference/shadowkey.md, BILLBOARDS; claims C5, C9, C27 to C29, C45, C50): the size rule, the blend
///     of a mode and a level, and the frame step of an animated effect.
/// </summary>
/// <remarks>
///     <para>
///         Size (C27, C28; the wrap C29): with w and h the sprite's own width and height and kx, ky the entity's two
///         32-bit size factors, the half width is (s16(kx x w) x w) &gt;&gt; 8 and the half height (s16(ky x h) x h)
///         &gt;&gt; 8: the first product is kept as a signed 16-bit value (so it wraps modulo 65,536 and may turn negative),
///         the second is a 32-bit product shifted arithmetically. The picture is twice each half about its bottom center,
///         so the sprite's own size enters twice. Near misses: the linear rule (k x w) &gt;&gt; 8, a rule that uses k
///         twice, and no wrap.
///     </para>
///     <para>
///         Blend (C45 with its addition, C46, C61): mode 0 is opaque; mode 1 takes step (level + 31) &gt;&gt; 6: 0 draws
///         nothing, 1 a quarter, 2 half, 3 three quarters, anything else opaque; any other mode draws nothing. The game's
///         mixes are sums of shifted and masked 4-bit color codes, each channel floored.
///     </para>
///     <para>
///         Frames (C9, C50): an animated effect keeps an 8.8 frame; each tick adds (dt x 15 x rate) &gt;&gt; 8, so one frame
///         lasts 65,536 / (15 x rate) dt units; the time unit of dt is not read (C53).
///     </para>
/// </remarks>
internal static class ShadowkeyBillboardRules
{
    /// <summary>The mode that draws a billboard opaque (C45).</summary>
    public const int OpaqueMode = 0;

    /// <summary>The mode that blends a billboard by its level (C45).</summary>
    public const int BlendMode = 1;

    /// <summary>The blend level the animated effect's constructor leaves, which Level.CreateEffect keeps (C9, C49).</summary>
    public const int AnimatedCreationLevel = 0x80;

    /// <summary>The blend level of a plain billboard (CreateSprite, C5; no retail call at load).</summary>
    public const int PlainCreationLevel = 0x100;

    /// <summary>The factor a call's rate and life are multiplied by (C9).</summary>
    public const int RateFactor = 15;

    /// <summary>One frame of the 8.8 frame counter (C50).</summary>
    public const int FrameUnit = 0x100;

    /// <summary>The half extent in zone units: (s16(factor x size) x size) &gt;&gt; 8 (C27; the wrap of C29).</summary>
    /// <param name="factor">The entity's 32-bit size factor (kx or ky).</param>
    /// <param name="size">The sprite's own width or height, an unsigned 16-bit word.</param>
    /// <returns>The half extent, which may be 0 or negative.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size" /> is outside 0 to 65,535.</exception>
    public static int HalfExtent(int factor, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, ushort.MaxValue);
        var stored = unchecked((short)(factor * size));
        return (stored * size) >> 8;
    }

    /// <summary>The full extent: 2 x <see cref="HalfExtent" /> (the doubling comes after the shift, C27).</summary>
    /// <param name="factor">The entity's 32-bit size factor.</param>
    /// <param name="size">The sprite's own width or height.</param>
    /// <returns>The full extent, which may be 0 or negative.</returns>
    public static int FullExtent(int factor, int size)
    {
        return 2 * HalfExtent(factor, size);
    }

    /// <summary>The blend of a mode and a level (C45 and its addition).</summary>
    /// <param name="mode">The entity's mode, read as a signed 16-bit value.</param>
    /// <param name="level">The entity's blend level.</param>
    /// <returns>The blend.</returns>
    public static ShadowkeyBillboardBlend Blend(int mode, int level)
    {
        if (mode == OpaqueMode)
        {
            return ShadowkeyBillboardBlend.Opaque;
        }

        if (mode != BlendMode)
        {
            return ShadowkeyBillboardBlend.NotDrawn;
        }

        var step = BlendStep(level);
        return step switch
        {
            0 => ShadowkeyBillboardBlend.NotDrawn,
            1 => ShadowkeyBillboardBlend.Quarter,
            2 => ShadowkeyBillboardBlend.Half,
            3 => ShadowkeyBillboardBlend.ThreeQuarters,
            _ => ShadowkeyBillboardBlend.Opaque
        };
    }

    /// <summary>The step mode 1 takes from a level: (level + 31) &gt;&gt; 6, an arithmetic shift.</summary>
    /// <param name="level">The blend level.</param>
    /// <returns>The step.</returns>
    public static int BlendStep(int level)
    {
        return unchecked(level + 31) >> 6;
    }

    /// <summary>The share of the sprite in the mix: 0, 0.25, 0.5, 0.75 or 1.</summary>
    /// <param name="blend">The blend.</param>
    /// <returns>The share.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="blend" /> is not a defined value.</exception>
    public static double SourceShare(ShadowkeyBillboardBlend blend)
    {
        return blend switch
        {
            ShadowkeyBillboardBlend.NotDrawn => 0,
            ShadowkeyBillboardBlend.Quarter => 0.25,
            ShadowkeyBillboardBlend.Half => 0.5,
            ShadowkeyBillboardBlend.ThreeQuarters => 0.75,
            ShadowkeyBillboardBlend.Opaque => 1,
            _ => throw new ArgumentOutOfRangeException(nameof(blend), blend, "Not a billboard blend.")
        };
    }

    /// <summary>The dt units one frame lasts at a call's rate: 65,536 / (15 x rate); null for a rate of 0 or less.</summary>
    /// <param name="rate">The call's rate argument.</param>
    /// <returns>The dt units, or null.</returns>
    public static double? FrameDtUnits(int rate)
    {
        if (rate <= 0)
        {
            return null;
        }

        return FrameUnit * (double)FrameUnit / (RateFactor * (double)rate);
    }
}
