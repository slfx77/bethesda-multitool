namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The blend class of an object or actor mesh: the low byte of the ALPHA_1 register value its header stores at
///     <c>+0x18</c> (<see cref="BosPs2Mesh.Alpha1" />), which the object draw writes as stored (<see cref="BosObjectAlpha" />).
/// </summary>
internal enum BosObjectAlphaClass
{
    /// <summary>A low byte none of the four retail values: no retail mesh. Drawn opaque with the hole test, counted.</summary>
    Unclassified,

    /// <summary>0x01, (Cd - Cs) As + Cs: the texel alpha is a TRANSPARENCY, 1 opaque, 0x7F and up a hole (455 meshes).</summary>
    Translucent,

    /// <summary>
    ///     0x09 (flag 0x10), Cd As + Cs over the environment pass drawn first: the alpha weights the reflection; the base
    ///     color itself is drawn whole (110 meshes).
    /// </summary>
    Environment,

    /// <summary>0x29, Cd FIX + Cs with FIX at <c>+0x20</c>: additive-like, the texel alpha unused (56 meshes).</summary>
    FixedAdditive,

    /// <summary>0x48, Cs As + Cd: additive, the alpha an intensity of NORMAL polarity, At / 128 (27 meshes).</summary>
    Additive
}

/// <summary>How a document draws an object texture's alpha (the material's alpha mode).</summary>
internal enum BosObjectAlphaMode
{
    /// <summary>Alpha does not affect visibility.</summary>
    Opaque,

    /// <summary>Alpha is a coverage test (cutoff 0.5 over 0 or 255).</summary>
    Mask,

    /// <summary>Alpha is an opacity, blended.</summary>
    Blend,

    /// <summary>
    ///     Cs As + Cd: the alpha an additive intensity, At / 128 (ALPHA_1 0x48; drawn by Shared's Additive, SRC_ALPHA / ONE,
    ///     no depth write; bos-map-layers 2026-10-28).
    /// </summary>
    Additive
}

/// <summary>What an object texture's own alpha means outside a mesh, by the meshes that bind it (<see cref="BosObjectAlphaTable" />).</summary>
internal enum BosObjectTextureBinding
{
    /// <summary>
    ///     Bound to an ALPHA_1 = 0x01 mesh, or to no object mesh the table knows (the default): a transparency, At &lt;= 1
    ///     opaque, 0x7F and up a hole, between them 1 - At / 128.
    /// </summary>
    Transparency,

    /// <summary>
    ///     Bound only to 0x09 and 0x29 meshes (and one shared with 0x48): the alpha is an environment weight or unused, so the
    ///     surface is opaque apart from the holes every class cuts.
    /// </summary>
    Auxiliary,

    /// <summary>Bound only to 0x48 meshes: an additive intensity of normal polarity, At / 128.</summary>
    Additive
}

/// <summary>A texture's texels by PS2 alpha band: at most 1, 2 to 0x7E, and 0x7F and up (the holes).</summary>
/// <param name="Texels">Every texel counted.</param>
/// <param name="Low">Texels with At &lt;= 1 (opaque in the transparency reading).</param>
/// <param name="Graded">Texels with At from 2 to 0x7E.</param>
/// <param name="Holes">Texels with At &gt;= 0x7F, which the object alpha test discards in every class.</param>
internal readonly record struct BosObjectAlphaCounts(int Texels, int Low, int Graded, int Holes);

/// <summary>
///     How Fallout: Brotherhood of Steel draws an object or actor texture's alpha (OBJ-ALPHA 2026-10-12, investigator
///     TestOutput/bos-objalpha-20261012 and independent verifier TestOutput/bos-objalpha-verify-20261012, binding where
///     they differ; spec 17): ONE rule for the level scene's object documents (PS2 and Xbox) and for a texture exported
///     alone (<see cref="BosTexture" />, <c>sprite render</c>).
/// </summary>
/// <remarks>
///     <para>
///         ⚑ Read on the PS2 (SLUS_205.39): the object draw 0x00182420 -> 0x00177200 -> 0x00174D38 sends one A+D packet
///         with ALPHA_1 = the mesh's <c>+0x18</c> (<c>ld 0x18(a3)</c> at 0x00174E88) and TEST_1 = 0x507F5 unconditionally
///         (0x00174EF4..0x00174F20; also 0x0017467C, 0x00177B74, 0x001AD034): alpha test on, LESS, AREF 0x7F, a failing
///         texel writing nothing, so EVERY class discards At &gt;= 0x7F. Every object texture's header <c>+0x0C</c> gives
///         TCC 1 and TFX 3 (HIGHLIGHT2, bits 21..22; 2,631 of 2,983 sections, every one an object texture), so the source
///         alpha As is At exactly: the vertex alpha Af only brightens RGB (VU1 programs 66 and 68, emulated; Af = 0 by
///         default), lighting never changes alpha. A batch's PRIM decides blending: 0x15C (ABE on) everywhere but the 63
///         batches of three meshes that draw 0x11C (ABE off: hardwood E17D69FC, apple 90B64264, Chain-Link Gate BF8FDF63).
///     </para>
///     <para>
///         The rule per class (<see cref="Decide" />, <see cref="LoweredAlpha" />): 0x01 Opaque when no counted texel is
///         graded or a hole, Mask (alpha' = At &lt; 0x7F ? 1 : 0, cutoff 0.5) when blending is off or the texels are
///         only &lt;= 1 or holes, otherwise Blend with alpha' = 1 - At / 128, At &lt;= 1 read as 1 (the GS leaves a 1/128
///         destination leak there, not drawn); 0x09 and 0x29 Opaque, or Mask where a hole occurs (their alpha is an
///         environment weight or unused); 0x48 Additive with alpha' = At / 128 (NORMAL polarity), drawn by Shared's
///         Additive (SRC_ALPHA / ONE, no depth write: Cs At / 128 + Cd, summed in linear light where the GS adds display
///         codes; the 44 Glowing Radscorpion placements the game draws with a depth write draw without one; bos-map-layers
///         2026-10-28, al-8 to al-12). Measured over the 524 fixed-up resolving (mesh, texture) pairs of the 55 PS2 DDFs (this
///         package's scratch/scripts/census_bindings.py over the verifier's pair cache): deciding from every texel the
///         texture uploads gives the same decision as deciding from the texels the mesh samples on 524 of 524, so the
///         decision reads the uploaded texels (<see cref="BosTexture.TryCountStoredAlpha" />), the same in an inspection
///         read and a conversion read.
///     </para>
///     <para>
///         ⚑ Xbox (default.xbe 0x00077EA0): the port rewrote every object palette but the additive-only ones as
///         a' = (256 - 2a) &amp; 0xFF (82,640 of 82,640 used class-0x01 entries, 23,551 of 23,551 class-0x09, 3,342 of 3,342
///         class-0x29), and stored a' = 2a on the 9 textures bound only to 0x48 meshes (1,771 of 1,771); this reader reads
///         a = (256 - a') / 2, or a' / 2 on those 9 (<see cref="Ps2AlphaFromXbox" />), and applies the PS2 rule. Assumed:
///         the Xbox's own draw differs (no blending, ALPHA_REF 0x40 GREATER keeps a PS2 At below 112, additive meshes
///         SRC_ALPHA / ONE at twice the PS2 weight); the scene shows the PS2 look on both consoles.
///     </para>
/// </remarks>
internal static class BosObjectAlpha
{
    /// <summary>The GS unit: alpha reaches 1.0 at 0x80.</summary>
    public const int Unit = 0x80;

    /// <summary>The object alpha test's reference, AREF of TEST_1 0x507F5 (LESS): a texel at or above it is discarded.</summary>
    public const int HoleReference = 0x7F;

    /// <summary>The largest At the transparency reading draws fully opaque: 1 (an opaque body), and 0.</summary>
    public const int OpaqueLimit = 1;

    /// <summary>TEST_1 of every object draw: alpha test on, LESS, AREF 0x7F, a failing texel kept out (0x00174EF4).</summary>
    public const ulong ObjectTest1 = 0x507F5;

    /// <summary>ALPHA_1 low byte 0x01.</summary>
    public const byte TranslucentAlpha1 = 0x01;

    /// <summary>ALPHA_1 low byte 0x09.</summary>
    public const byte EnvironmentAlpha1 = 0x09;

    /// <summary>ALPHA_1 low byte 0x29.</summary>
    public const byte FixedAdditiveAlpha1 = 0x29;

    /// <summary>ALPHA_1 low byte 0x48.</summary>
    public const byte AdditiveAlpha1 = 0x48;

    /// <summary>The PRIM bit ABE: alpha blending on (0x15C) or off (0x11C).</summary>
    public const int PrimAlphaBlend = 0x40;

    /// <summary>The PRIM bit CTXT: a GS context-2 tag (0x35C, the environment pass of a flag-0x10 mesh).</summary>
    public const int PrimContext2 = 0x200;

    /// <summary>
    ///     The record flag (<c>+0x08</c> bit 4) that makes the draw write ZBUF with ZMSK set, no depth write
    ///     (0x00182550 -> 0x001754C0; 0x001774D4..0x00177518): set on 249 of 256 ALPHA_1 0x48 records and 178 of 182 0x29
    ///     records, which glTF cannot express.
    /// </summary>
    public const ulong NoDepthWriteRecordFlag = 0x10;

    /// <summary>The largest byte value.</summary>
    private const int ByteMax = 255;

    /// <summary>The class an ALPHA_1 register value selects (its low byte).</summary>
    /// <param name="alpha1">The mesh's u64 at <c>+0x18</c>.</param>
    /// <returns>The class.</returns>
    public static BosObjectAlphaClass Classify(ulong alpha1)
    {
        return (byte)alpha1 switch
        {
            TranslucentAlpha1 => BosObjectAlphaClass.Translucent,
            EnvironmentAlpha1 => BosObjectAlphaClass.Environment,
            FixedAdditiveAlpha1 => BosObjectAlphaClass.FixedAdditive,
            AdditiveAlpha1 => BosObjectAlphaClass.Additive,
            _ => BosObjectAlphaClass.Unclassified
        };
    }

    /// <summary>True when the object alpha test discards a texel of PS2 alpha <paramref name="ps2Alpha" /> (TEST LESS 0x7F).</summary>
    /// <param name="ps2Alpha">At, 0..255.</param>
    /// <returns>Whether the texel is a hole.</returns>
    public static bool IsHole(int ps2Alpha)
    {
        return ps2Alpha >= HoleReference;
    }

    /// <summary>The PS2 alpha of an Xbox palette byte: a' / 2 on an additive-only texture, else (256 - a') / 2.</summary>
    /// <param name="stored">The stored Xbox alpha a', 0..255.</param>
    /// <param name="additiveTexture">True for a texture bound only to ALPHA_1 0x48 meshes (<see cref="BosObjectAlphaTable" />).</param>
    /// <returns>The PS2 alpha At.</returns>
    public static int Ps2AlphaFromXbox(int stored, bool additiveTexture)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stored);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stored, ByteMax);
        return additiveTexture ? stored >> 1 : (Unit * 2 - stored) >> 1;
    }

    /// <summary>The PS2 alpha of a stored palette byte: the byte itself on the PS2, <see cref="Ps2AlphaFromXbox" /> on the Xbox.</summary>
    /// <param name="platform">The console the palette was stored for.</param>
    /// <param name="stored">The stored alpha byte.</param>
    /// <param name="additiveTexture">True for an additive-only texture.</param>
    /// <returns>At.</returns>
    public static int Ps2Alpha(BosPlatform platform, int stored, bool additiveTexture)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(stored);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stored, ByteMax);
        return platform == BosPlatform.Xbox ? Ps2AlphaFromXbox(stored, additiveTexture) : stored;
    }

    /// <summary>A texture's counts by alpha band from a histogram of its STORED alpha bytes (256 bins).</summary>
    /// <param name="platform">The console the texture was stored for.</param>
    /// <param name="stored">Texels per stored alpha byte.</param>
    /// <param name="additiveTexture">True for an additive-only texture (the Xbox reading).</param>
    /// <returns>The counts, in PS2 alpha.</returns>
    public static BosObjectAlphaCounts Counts(BosPlatform platform, ReadOnlySpan<int> stored, bool additiveTexture)
    {
        if (stored.Length != ByteMax + 1)
        {
            throw new ArgumentException("A stored-alpha histogram has 256 bins.", nameof(stored));
        }

        var texels = 0;
        var low = 0;
        var graded = 0;
        var holes = 0;
        for (var value = 0; value <= ByteMax; value++)
        {
            var count = stored[value];
            if (count == 0)
            {
                continue;
            }

            texels += count;
            var at = Ps2Alpha(platform, value, additiveTexture);
            if (IsHole(at))
            {
                holes += count;
            }
            else if (at <= OpaqueLimit)
            {
                low += count;
            }
            else
            {
                graded += count;
            }
        }

        return new BosObjectAlphaCounts(texels, low, graded, holes);
    }

    /// <summary>
    ///     The mode a (mesh, texture) pair draws with (see the type remarks): 0x48 Additive; 0x01 Blend when blending is on
    ///     and a texel is graded; every other case Mask when a texel is a hole, else Opaque.
    /// </summary>
    /// <param name="alphaClass">The binding mesh's class.</param>
    /// <param name="unblended">True when the mesh's drawn batches draw with blending off (PRIM 0x11C).</param>
    /// <param name="counts">The texture's texels by alpha band.</param>
    /// <returns>The mode.</returns>
    public static BosObjectAlphaMode Decide(BosObjectAlphaClass alphaClass, bool unblended, BosObjectAlphaCounts counts)
    {
        if (alphaClass == BosObjectAlphaClass.Additive)
        {
            return BosObjectAlphaMode.Additive;
        }

        if (alphaClass == BosObjectAlphaClass.Translucent && !unblended && counts.Graded > 0)
        {
            return BosObjectAlphaMode.Blend;
        }

        return counts.Holes > 0 ? BosObjectAlphaMode.Mask : BosObjectAlphaMode.Opaque;
    }

    /// <summary>
    ///     The 8-bit alpha a texel of PS2 alpha <paramref name="ps2Alpha" /> gets in a document drawn by
    ///     <paramref name="mode" /> under <paramref name="alphaClass" />: Opaque 255; a hole 0 in Mask, Blend and Additive;
    ///     Mask 255 otherwise; Additive (and Blend under 0x48) At x 255 / 128; Blend under every other class 255 for At
    ///     &lt;= 1 and (128 - At) x 255 / 128 above (rounded half up, as <see cref="BosTexture.ScaleAlpha" />).
    /// </summary>
    /// <param name="alphaClass">The binding mesh's class.</param>
    /// <param name="mode">The pair's mode.</param>
    /// <param name="ps2Alpha">At.</param>
    /// <returns>The alpha byte.</returns>
    public static byte LoweredAlpha(BosObjectAlphaClass alphaClass, BosObjectAlphaMode mode, int ps2Alpha)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ps2Alpha);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(ps2Alpha, ByteMax);
        if (mode == BosObjectAlphaMode.Opaque)
        {
            return ByteMax;
        }

        if (IsHole(ps2Alpha))
        {
            return 0;
        }

        if (mode == BosObjectAlphaMode.Mask)
        {
            return ByteMax;
        }

        if (mode == BosObjectAlphaMode.Additive || alphaClass == BosObjectAlphaClass.Additive)
        {
            return BosTexture.ScaleAlpha((byte)ps2Alpha);
        }

        return ps2Alpha <= OpaqueLimit ? (byte)ByteMax : BosTexture.ScaleAlpha((byte)(Unit - ps2Alpha));
    }

    /// <summary>
    ///     The 8-bit alpha of a texel of a TFX-3 texture exported alone, by the meshes that bind it: the same rule as
    ///     <see cref="LoweredAlpha" />, read as 0x01 Blend (a transparency), 0x09 Mask (opaque apart from the holes) or 0x48
    ///     Additive (an additive intensity; the same bytes as the former 0x48 Blend).
    /// </summary>
    /// <param name="binding">The texture's binding.</param>
    /// <param name="ps2Alpha">At.</param>
    /// <returns>The alpha byte.</returns>
    public static byte StandaloneAlpha(BosObjectTextureBinding binding, int ps2Alpha)
    {
        return binding switch
        {
            BosObjectTextureBinding.Additive => LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive,
                ps2Alpha),
            BosObjectTextureBinding.Auxiliary => LoweredAlpha(BosObjectAlphaClass.Environment, BosObjectAlphaMode.Mask,
                ps2Alpha),
            _ => LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Blend, ps2Alpha)
        };
    }

    /// <summary>
    ///     A palette's tRNS bytes for a document drawn by <paramref name="mode" /> (<see cref="LoweredAlpha" /> per entry), or
    ///     none for Opaque. The palette is packed R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24 as stored.
    /// </summary>
    /// <param name="palette">The palette in logical order.</param>
    /// <param name="platform">The console it was stored for.</param>
    /// <param name="additiveTexture">True for an additive-only texture (the Xbox reading).</param>
    /// <param name="alphaClass">The binding mesh's class.</param>
    /// <param name="mode">The pair's mode.</param>
    /// <returns>One byte per entry, or empty.</returns>
    public static byte[] Transparency(uint[] palette, BosPlatform platform, bool additiveTexture,
        BosObjectAlphaClass alphaClass, BosObjectAlphaMode mode)
    {
        ArgumentNullException.ThrowIfNull(palette);
        if (mode == BosObjectAlphaMode.Opaque)
        {
            return [];
        }

        var alpha = new byte[palette.Length];
        for (var i = 0; i < palette.Length; i++)
        {
            alpha[i] = LoweredAlpha(alphaClass, mode, Ps2Alpha(platform, (int)(palette[i] >> 24), additiveTexture));
        }

        return alpha;
    }

    /// <summary>True for a GIF tag that sets PRIM in GS context 1: the base pass a batch blends or not.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns>Whether it is a context-1 PRIM tag.</returns>
    public static bool IsBaseContextTag(BosVifGifTag tag)
    {
        return tag.HasPrim && (tag.Prim & PrimContext2) == 0;
    }

    /// <summary>
    ///     The context-1 PRIM tags of a PS2 mesh's submeshes in <paramref name="submeshMask" />, by blending: ABE on
    ///     (0x15C) and off (0x11C). Retail: 0x11C on every batch of three meshes and on no batch of any other.
    /// </summary>
    /// <param name="mesh">The mesh.</param>
    /// <param name="submeshMask">The submeshes drawn.</param>
    /// <returns>The blended and the unblended tag counts.</returns>
    public static (int Blended, int Unblended) CountPrims(BosPs2Mesh mesh, ulong submeshMask)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var blended = 0;
        var unblended = 0;
        foreach (var submesh in mesh.Submeshes)
        {
            if (submesh.Index >= BosPs2Mesh.MaximumSubmeshes || ((submeshMask >> submesh.Index) & 1) == 0)
            {
                continue;
            }

            foreach (var batch in submesh.Batches)
            {
                foreach (var tag in batch.Batch.GifTags)
                {
                    if (!IsBaseContextTag(tag))
                    {
                        continue;
                    }

                    if ((tag.Prim & PrimAlphaBlend) != 0)
                    {
                        blended++;
                    }
                    else
                    {
                        unblended++;
                    }
                }
            }
        }

        return (blended, unblended);
    }
}
