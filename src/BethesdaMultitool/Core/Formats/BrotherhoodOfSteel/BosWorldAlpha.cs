namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>What a world element's texture alpha means, chosen by its flags (<see cref="BosWorldAlpha.Classify" />).</summary>
internal enum BosWorldAlphaClass
{
    /// <summary>
    ///     No flag 0x10, 0x200 or 0x400 (retail flags 0x1 and 0x2): alpha darkens the color, ALPHA_1 = 2 with the alpha
    ///     test off.
    /// </summary>
    Plain,

    /// <summary>Flag 0x400 without 0x10 or 0x200 (retail 0x401, 0x402): alpha is a coverage test, LOW alpha solid.</summary>
    Cutout,

    /// <summary>
    ///     Flag 0x10 without 0x200 or 0x400 (retail 0x11, 0x12): alpha weights an additive environment pass drawn first;
    ///     the base color is unchanged.
    /// </summary>
    Environment,

    /// <summary>Flag 0x200, or 0x10 with 0x400: no retail element; drawn opaque with its colors as stored.</summary>
    Unclassified
}

/// <summary>
///     How Fallout: Brotherhood of Steel draws a world texture's alpha (V-ALPHA 2026-10-12, investigator
///     TestOutput/bos-valpha-20261012 and independent verifier TestOutput/bos-valpha-verify-20261012, binding; spec 17).
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Read on the PS2 (SLUS_205.39 0x001AD93C..0x001ADA70 builds one A+D packet per element): flag 0x10 sets
///         ALPHA_2 = 0x2A and ALPHA_1 = 9 (0x001AD9D8..0x001AD9E8); otherwise ALPHA_1 = 1 when flags and 0x600, else 2
///         (0x001ADA10..0x001ADA2C); TEST_1 = 0x582F5 when flags and 0x400, else 0x587F4 (0x001ADA40..0x001ADA70). Decoded
///         with the public GS layouts and confirmed by the binaries' own use: 0x582F5 is alpha test ON, LESS, AREF 0x2F,
///         a failing texel writing nothing (the Xbox draws the same 260 elements with ALPHA_FUNC 0x201 = GL_LESS); 0x587F4
///         has the alpha test off; ALPHA 2 is Cs + floor(-Cs As / 128) with COLCLAMP 1 (frame setup 0x0018AE78), ALPHA 9 is
///         Cs + Cd As over the environment color the program-72 batch drew first, and every cutout batch's PRIM is 0x11C,
///         blending off.
///     </para>
///     <para>
///         ⚑ The texel alpha As = (At Af) >> 7 (GS TFX MODULATE with TCC 1: every descriptor's TEX0 low word sets them):
///         At the palette alpha (PS2 0..0x80, 0x80 = 1.0, uploaded verbatim by 0x001A0CC0) and Af the vertex alpha
///         (<see cref="BosLevelAmbient" />). The Xbox stores a' = 2a - 1 (0 for 0, spec 9.7); this reader converts it back,
///         a = (a' + 1) >> 1, and applies the PS2 rule. That is Assumed for the Xbox: its combiner (world.xpu
///         R0.rgb x (1 - R0.a), normal.xpu with ALPHA_REF 0x40) is read, its rounding is not, and the verifier's inferred
///         Xbox model disagrees with the PS2 rule on about 1% of cutout texels (50,349 of 4,438,635, all at At 33 to 58).
///     </para>
/// </remarks>
internal static class BosWorldAlpha
{
    /// <summary>The GS unit: alpha and color factors reach 1.0 at 0x80.</summary>
    public const int Unit = 0x80;

    /// <summary>The cutout test's reference, AREF of TEST_1 0x582F5: a texel is kept when As is BELOW it.</summary>
    public const int CutoutReference = 0x2F;

    /// <summary>The flag that makes ALPHA_1 1 with blending (flags and 0x600); no retail world element sets it alone.</summary>
    public const ushort BlendFlag = 0x0200;

    /// <summary>The GS register ALPHA_1.</summary>
    public const int Alpha1Register = 0x42;

    /// <summary>The GS register TEST_1.</summary>
    public const int Test1Register = 0x47;

    /// <summary>ALPHA_1 of a plain element: Cs - Cs As, the darkening.</summary>
    public const ulong DarkeningAlpha1 = 2;

    /// <summary>ALPHA_1 of an environment element's base pass: Cs + Cd As.</summary>
    public const ulong EnvironmentAlpha1 = 9;

    /// <summary>ALPHA_1 of a cutout (flags and 0x600); its batches draw with blending off, so it has no effect.</summary>
    public const ulong CutoutAlpha1 = 1;

    /// <summary>TEST_1 of a cutout: alpha test on, LESS, AREF 0x2F, a failing texel updating no buffer (AFAIL KEEP).</summary>
    public const ulong CutoutTest1 = 0x582F5;

    /// <summary>TEST_1 of every other world element: alpha test off.</summary>
    public const ulong OpaqueTest1 = 0x587F4;

    /// <summary>The VU1 program of a one-tag world batch (spec 6.3).</summary>
    public const int SinglePassProgram = 70;

    /// <summary>The VU1 program of a two-tag world batch: the environment pass, then the base pass (spec 6.3).</summary>
    public const int EnvironmentProgram = 72;

    /// <summary>The largest byte value.</summary>
    private const int ByteMax = 255;

    /// <summary>The class an element's flags select (see <see cref="BosWorldAlphaClass" />).</summary>
    /// <param name="flags">The element's <c>+0x3C</c>.</param>
    /// <returns>The class.</returns>
    public static BosWorldAlphaClass Classify(ushort flags)
    {
        var environment = (flags & BosWorldElement.EnvironmentPassFlag) != 0;
        var cutout = (flags & BosWorldElement.CutoutFlag) != 0;
        if ((flags & BlendFlag) != 0 || (environment && cutout))
        {
            return BosWorldAlphaClass.Unclassified;
        }

        if (cutout)
        {
            return BosWorldAlphaClass.Cutout;
        }

        return environment ? BosWorldAlphaClass.Environment : BosWorldAlphaClass.Plain;
    }

    /// <summary>
    ///     The PS2 alpha (0..0x80) of a stored palette alpha: the byte itself on the PS2; on the Xbox, which stores
    ///     a' = 2a - 1 (0 for 0), (a' + 1) >> 1.
    /// </summary>
    /// <param name="platform">The console the palette was stored for.</param>
    /// <param name="stored">The stored alpha byte, 0..255.</param>
    /// <returns>The PS2 alpha.</returns>
    public static int Ps2Alpha(BosPlatform platform, int stored)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stored);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stored, ByteMax);
        return platform == BosPlatform.Xbox ? (stored + 1) >> 1 : stored;
    }

    /// <summary>As = (At Af) >> 7, at most 255 (TFX MODULATE).</summary>
    /// <param name="textureAlpha">At, the PS2 alpha 0..255.</param>
    /// <param name="vertexAlpha">Af, 0..255.</param>
    /// <returns>As.</returns>
    public static int TexelAlpha(int textureAlpha, int vertexAlpha)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(textureAlpha);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(textureAlpha, ByteMax);
        ArgumentOutOfRangeException.ThrowIfNegative(vertexAlpha);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(vertexAlpha, ByteMax);
        return Math.Min(ByteMax, (textureAlpha * vertexAlpha) >> 7);
    }

    /// <summary>True when a cutout keeps the texel: As below <see cref="CutoutReference" /> (TEST LESS 0x2F).</summary>
    /// <param name="textureAlpha">At, the PS2 alpha.</param>
    /// <param name="vertexAlpha">Af.</param>
    /// <returns>Whether the texel is drawn.</returns>
    public static bool CutoutKeeps(int textureAlpha, int vertexAlpha)
    {
        return TexelAlpha(textureAlpha, vertexAlpha) < CutoutReference;
    }

    /// <summary>
    ///     A plain element's displayed channel: Cs + floor(-Cs As / 128), clamped to 0..255 (ALPHA_1 = 2, COLCLAMP 1).
    /// </summary>
    /// <param name="channel">The texel's R, G or B, 0..255.</param>
    /// <param name="textureAlpha">At, the PS2 alpha.</param>
    /// <param name="vertexAlpha">Af.</param>
    /// <returns>The darkened channel.</returns>
    public static int Darken(int channel, int textureAlpha, int vertexAlpha)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(channel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(channel, ByteMax);
        var alpha = TexelAlpha(textureAlpha, vertexAlpha);

        // The GS multiplies (A - B) C and shifts right 7 as a signed value: floor, not truncation toward zero.
        return Math.Clamp(channel + ((-channel * alpha) >> 7), 0, ByteMax);
    }

    /// <summary>
    ///     128 x the darkening factor 1 - min(128, As) / 128, an integer 0..128: the measure the V-ALPHA censuses average
    ///     over texels.
    /// </summary>
    /// <param name="textureAlpha">At, the PS2 alpha.</param>
    /// <param name="vertexAlpha">Af.</param>
    /// <returns>The scaled factor.</returns>
    public static int DarkeningWeight(int textureAlpha, int vertexAlpha)
    {
        return Unit - Math.Min(Unit, TexelAlpha(textureAlpha, vertexAlpha));
    }

    /// <summary>A palette's RGB triples as stored (packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24).</summary>
    /// <param name="palette">The palette in logical order.</param>
    /// <returns>The PLTE bytes.</returns>
    public static byte[] StoredRgb(uint[] palette)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var rgb = new byte[palette.Length * 3];
        for (var i = 0; i < palette.Length; i++)
        {
            rgb[3 * i] = (byte)palette[i];
            rgb[3 * i + 1] = (byte)(palette[i] >> 8);
            rgb[3 * i + 2] = (byte)(palette[i] >> 16);
        }

        return rgb;
    }

    /// <summary>A plain element's palette as drawn: every entry's R, G and B darkened by its alpha (<see cref="Darken" />).</summary>
    /// <param name="palette">The palette in logical order.</param>
    /// <param name="platform">The console it was stored for.</param>
    /// <param name="vertexAlpha">Af.</param>
    /// <returns>The PLTE bytes.</returns>
    public static byte[] DarkenedRgb(uint[] palette, BosPlatform platform, int vertexAlpha)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var rgb = new byte[palette.Length * 3];
        for (var i = 0; i < palette.Length; i++)
        {
            var color = palette[i];
            var alpha = Ps2Alpha(platform, (int)(color >> 24));
            rgb[3 * i] = (byte)Darken((byte)color, alpha, vertexAlpha);
            rgb[3 * i + 1] = (byte)Darken((byte)(color >> 8), alpha, vertexAlpha);
            rgb[3 * i + 2] = (byte)Darken((byte)(color >> 16), alpha, vertexAlpha);
        }

        return rgb;
    }

    /// <summary>
    ///     A cutout's per-entry coverage as tRNS bytes: 255 where the test keeps the entry (<see cref="CutoutKeeps" />),
    ///     else 0. Stored LOW alpha is solid: the raw alpha is never passed through.
    /// </summary>
    /// <param name="palette">The palette in logical order.</param>
    /// <param name="platform">The console it was stored for.</param>
    /// <param name="vertexAlpha">Af.</param>
    /// <returns>The tRNS bytes, one per entry.</returns>
    public static byte[] CutoutCoverage(uint[] palette, BosPlatform platform, int vertexAlpha)
    {
        ArgumentNullException.ThrowIfNull(palette);
        var coverage = new byte[palette.Length];
        for (var i = 0; i < palette.Length; i++)
        {
            var alpha = Ps2Alpha(platform, (int)(palette[i] >> 24));
            coverage[i] = CutoutKeeps(alpha, vertexAlpha) ? (byte)ByteMax : (byte)0;
        }

        return coverage;
    }
}
