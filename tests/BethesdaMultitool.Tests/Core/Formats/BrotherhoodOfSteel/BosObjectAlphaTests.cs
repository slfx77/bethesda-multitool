using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic vectors for the object alpha rule (<see cref="BosObjectAlpha" />, OBJ-ALPHA 2026-10-12): every class with
///     its rival scored, the GS test polarity, the Xbox read-back with the additive exception, the PRIM census, the
///     standalone lowering and the measured binding tables. Every expected byte is computed here from the GS arithmetic as
///     the reports state it (TEST LESS 0x7F; ALPHA_1 (A - B) C + D over As / 128), never read back from the code.
/// </summary>
public sealed class BosObjectAlphaTests
{
    /// <summary>
    ///     The class is the ALPHA_1 low byte, whatever the FIX in bits 32..39 (0x29 meshes store 0x20 to 0x41 there):
    ///     0x01, 0x09, 0x29, 0x48; every other byte, 0x00 and the sprite path's 0x44 included, is unclassified.
    /// </summary>
    [Theory]
    [InlineData(0x01UL, BosObjectAlphaClass.Translucent)]
    [InlineData(0x09UL, BosObjectAlphaClass.Environment)]
    [InlineData(0x0000_0080_0000_0009UL, BosObjectAlphaClass.Environment)]
    [InlineData(0x0000_0050_0000_0029UL, BosObjectAlphaClass.FixedAdditive)]
    [InlineData(0x48UL, BosObjectAlphaClass.Additive)]
    [InlineData(0x00UL, BosObjectAlphaClass.Unclassified)]
    [InlineData(0x44UL, BosObjectAlphaClass.Unclassified)]
    internal void Classify_ReadsTheAlpha1LowByte(ulong alpha1, BosObjectAlphaClass expected)
    {
        Assert.Equal(expected, BosObjectAlpha.Classify(alpha1));
    }

    /// <summary>
    ///     The test is LESS 0x7F: At 0 to 0x7E is kept, 0x7F and up discarded. ⛔ Rival, GEQUAL 0x7F (the dirty-room
    ///     reading the world cutouts also refuted): it keeps exactly the texels LESS discards, so an all-1 texture (the
    ///     2,242 retail flag-class sections, every object body) would draw nothing at all.
    /// </summary>
    [Fact]
    public void TheHoleTest_IsLessThan0x7F()
    {
        Assert.False(BosObjectAlpha.IsHole(0));
        Assert.False(BosObjectAlpha.IsHole(1));
        Assert.False(BosObjectAlpha.IsHole(0x7E));
        Assert.True(BosObjectAlpha.IsHole(0x7F));
        Assert.True(BosObjectAlpha.IsHole(0x80));

        var allOne = Enumerable.Repeat(1, 1000).ToList();
        Assert.Equal(1000, allOne.Count(static at => !BosObjectAlpha.IsHole(at)));
        Assert.Equal(0, allOne.Count(static at => at >= BosObjectAlpha.HoleReference));
    }

    /// <summary>
    ///     ALPHA_1 0x01, (Cd - Cs) At / 128 + Cs: the alpha is a transparency. All texels at most 1 draw OPAQUE (255 for
    ///     At 1). ⛔ Rival, the old scaled branch a x 255 / 128: At 1 -> 2, an opaque body about 1% visible.
    /// </summary>
    [Fact]
    public void Translucent_AllAtMostOne_IsOpaque()
    {
        var counts = new BosObjectAlphaCounts(100, 100, 0, 0);

        Assert.Equal(BosObjectAlphaMode.Opaque, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, false, counts));
        Assert.Equal(255, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Blend, 1));
        Assert.Equal(255, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Blend, 0));
        Assert.Equal(2, BosTexture.ScaleAlpha(1));
    }

    /// <summary>
    ///     0x01 with texels only at most 1 or holes: MASK, alpha' 255 below 0x7F and 0 from it. ⛔ Rival, the scaled branch:
    ///     a hole (0x80) becomes solid (255).
    /// </summary>
    [Fact]
    public void Translucent_LowAndHolesOnly_IsMask()
    {
        var counts = new BosObjectAlphaCounts(100, 70, 0, 30);

        Assert.Equal(BosObjectAlphaMode.Mask, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, false, counts));
        Assert.Equal(255, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Mask, 1));
        Assert.Equal(255, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Mask, 0x7E));
        Assert.Equal(0, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Mask, 0x7F));
        Assert.Equal(0, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Mask, 0x80));
        Assert.Equal(255, BosTexture.ScaleAlpha(0x80));
    }

    /// <summary>
    ///     0x01 with a graded texel and blending on: BLEND, alpha' = 1 - At / 128 rounded half up: 0x20 -> 191, 0x40 -> 128,
    ///     0x7E -> 4, 2 -> 251, 1 -> 255, holes 0. ⛔ Rival, the normal polarity At / 128: 0x20 -> 64.
    /// </summary>
    [Theory]
    [InlineData(1, 255)]
    [InlineData(2, 251)]
    [InlineData(0x20, 191)]
    [InlineData(0x40, 128)]
    [InlineData(0x7E, 4)]
    [InlineData(0x7F, 0)]
    [InlineData(0x80, 0)]
    public void Translucent_Graded_IsBlendOverOneMinusAt(int at, int expected)
    {
        var counts = new BosObjectAlphaCounts(100, 50, 30, 20);

        Assert.Equal(BosObjectAlphaMode.Blend, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, false, counts));
        Assert.Equal(expected, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Blend, at));
    }

    /// <summary>
    ///     PRIM 0x11C (blending off: the hardwood, apple and Chain-Link Gate batches): the graded texels cannot blend, only
    ///     the test cuts, so the same counts draw MASK with holes and OPAQUE without. ⛔ Control: blending on, the same
    ///     counts draw BLEND.
    /// </summary>
    [Fact]
    public void Translucent_Unblended_IsMaskOrOpaque()
    {
        var holed = new BosObjectAlphaCounts(100, 50, 30, 20);
        var solid = new BosObjectAlphaCounts(100, 50, 50, 0);

        Assert.Equal(BosObjectAlphaMode.Mask, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, true, holed));
        Assert.Equal(BosObjectAlphaMode.Opaque, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, true, solid));
        Assert.Equal(BosObjectAlphaMode.Blend, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, false, holed));
        Assert.Equal(BosObjectAlphaMode.Blend, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, false, solid));
    }

    /// <summary>
    ///     ALPHA_1 0x09 (the environment pass's weight) and 0x29 (alpha unused): graded texels do not make them translucent;
    ///     only a hole makes MASK. ⛔ Rival, the 0x01 rule on the same counts: BLEND.
    /// </summary>
    [Theory]
    [InlineData(BosObjectAlphaClass.Environment)]
    [InlineData(BosObjectAlphaClass.FixedAdditive)]
    [InlineData(BosObjectAlphaClass.Unclassified)]
    internal void EnvironmentFixAndUnclassified_AreOpaqueUnlessAHoleIsCut(BosObjectAlphaClass alphaClass)
    {
        var graded = new BosObjectAlphaCounts(100, 30, 70, 0);
        var holed = new BosObjectAlphaCounts(100, 30, 69, 1);

        Assert.Equal(BosObjectAlphaMode.Opaque, BosObjectAlpha.Decide(alphaClass, false, graded));
        Assert.Equal(BosObjectAlphaMode.Mask, BosObjectAlpha.Decide(alphaClass, false, holed));
        Assert.Equal(255, BosObjectAlpha.LoweredAlpha(alphaClass, BosObjectAlphaMode.Mask, 0x40));
        Assert.Equal(0, BosObjectAlpha.LoweredAlpha(alphaClass, BosObjectAlphaMode.Mask, 0x80));
        Assert.Equal(BosObjectAlphaMode.Blend, BosObjectAlpha.Decide(BosObjectAlphaClass.Translucent, false, graded));
    }

    /// <summary>
    ///     ALPHA_1 0x48, Cs At / 128 + Cd: NORMAL polarity, ADDITIVE (bos-map-layers, Shared's SRC_ALPHA / ONE) with alpha' =
    ///     At x 255 / 128 (0 -> 0, 1 -> 2, 0x40 -> 128, 0x7E -> 251), holes 0, whatever the counts; every At gives the bytes
    ///     the former 0x48 Blend gave (<see cref="BosTexture.ScaleAlpha" />, 0 from 0x7F), so no PNG changes. ⛔ Rivals:
    ///     Blend, the mode before the switch (Decide no longer returns it for 0x48); the transparency reading, 0 -> 255 (the
    ///     brightest glow at the texel the game adds nothing for).
    /// </summary>
    [Fact]
    public void Additive_IsAdditiveWithNormalPolarity()
    {
        Assert.Equal(BosObjectAlphaMode.Additive,
            BosObjectAlpha.Decide(BosObjectAlphaClass.Additive, false, new BosObjectAlphaCounts(10, 10, 0, 0)));
        Assert.Equal(BosObjectAlphaMode.Additive,
            BosObjectAlpha.Decide(BosObjectAlphaClass.Additive, true, new BosObjectAlphaCounts(10, 0, 10, 0)));
        Assert.NotEqual(BosObjectAlphaMode.Blend,
            BosObjectAlpha.Decide(BosObjectAlphaClass.Additive, false, new BosObjectAlphaCounts(10, 0, 10, 0)));
        Assert.Equal(0, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive, 0));
        Assert.Equal(2, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive, 1));
        Assert.Equal(128, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive, 0x40));
        Assert.Equal(251, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive, 0x7E));
        Assert.Equal(0, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive, 0x80));
        for (var at = 0; at <= 0xFF; at++)
        {
            var expected = at >= BosObjectAlpha.HoleReference ? (byte)0 : BosTexture.ScaleAlpha((byte)at);
            Assert.Equal(expected, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive, at));
            Assert.Equal(BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Blend, at),
                BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Additive, BosObjectAlphaMode.Additive, at));
        }

        Assert.Equal(255, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Blend, 0));
    }

    /// <summary>OPAQUE writes no alpha: every entry 255, holes included (the material ignores the channel).</summary>
    [Fact]
    public void Opaque_LowersEveryEntryTo255()
    {
        uint[] palette = [0x80000000u, 0x01000000u];

        Assert.Equal(255, BosObjectAlpha.LoweredAlpha(BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Opaque, 0x80));
        Assert.Empty(BosObjectAlpha.Transparency(palette, BosPlatform.Ps2, false, BosObjectAlphaClass.Translucent,
            BosObjectAlphaMode.Opaque));
    }

    /// <summary>
    ///     The Xbox stores a' = (256 - 2a) &amp; 0xFF: 254 reads back as 1 (opaque), 0 as 0x80 (a hole), 128 as 0x40. On an
    ///     additive-only texture it stores a' = 2a: 20 reads back as 10 and 254 as 0x7F. ⛔ Rivals: the world rule
    ///     (a' + 1) >> 1 reads 254 as 127, a HOLE where the game draws an opaque body; the inverted reading of the additive
    ///     20 gives 118, a near-opaque glow where the game adds a tenth of the color.
    /// </summary>
    [Fact]
    public void Ps2AlphaFromXbox_InvertsAllButTheAdditiveOnlyTextures()
    {
        Assert.Equal(1, BosObjectAlpha.Ps2AlphaFromXbox(254, false));
        Assert.Equal(0x80, BosObjectAlpha.Ps2AlphaFromXbox(0, false));
        Assert.Equal(0x40, BosObjectAlpha.Ps2AlphaFromXbox(128, false));
        Assert.Equal(10, BosObjectAlpha.Ps2AlphaFromXbox(20, true));
        Assert.Equal(0x7F, BosObjectAlpha.Ps2AlphaFromXbox(254, true));
        Assert.Equal(1, BosObjectAlpha.Ps2Alpha(BosPlatform.Xbox, 254, false));
        Assert.Equal(254, BosObjectAlpha.Ps2Alpha(BosPlatform.Ps2, 254, false));

        Assert.True(BosObjectAlpha.IsHole((254 + 1) >> 1));
        Assert.False(BosObjectAlpha.IsHole(BosObjectAlpha.Ps2AlphaFromXbox(254, false)));
        Assert.Equal(118, BosObjectAlpha.Ps2AlphaFromXbox(20, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => BosObjectAlpha.Ps2AlphaFromXbox(256, false));
    }

    /// <summary>
    ///     A stored-alpha histogram becomes PS2 bands: PS2 bins are At itself; Xbox bins are read back first, so a' 254 is
    ///     low (At 1), 0 a hole (0x80), 128 graded (0x40) and 1 a hole (127); the additive-only reading (a' / 2) makes 254
    ///     a hole (127) and 0 and 1 low (0). ⛔ Control: the same bins read as PS2 alphas: 254 and 128 holes, 0 and 1 low.
    /// </summary>
    [Fact]
    public void Counts_BandTheStoredHistogramPerConsole()
    {
        var stored = new int[256];
        stored[254] = 10;
        stored[0] = 3;
        stored[128] = 5;
        stored[1] = 2;

        Assert.Equal(new BosObjectAlphaCounts(20, 10, 5, 5), BosObjectAlpha.Counts(BosPlatform.Xbox, stored, false));
        Assert.Equal(new BosObjectAlphaCounts(20, 5, 5, 10), BosObjectAlpha.Counts(BosPlatform.Xbox, stored, true));
        Assert.Equal(new BosObjectAlphaCounts(20, 5, 0, 15), BosObjectAlpha.Counts(BosPlatform.Ps2, stored, false));
        Assert.Throws<ArgumentException>(() => BosObjectAlpha.Counts(BosPlatform.Ps2, new int[255], false));
    }

    /// <summary>
    ///     The tRNS of a palette: per entry <see cref="BosObjectAlpha.LoweredAlpha" /> of its PS2 alpha, the Xbox entries read
    ///     back first. Xbox 254 / 0 / 128 under 0x01 BLEND: 255, 0, 128.
    /// </summary>
    [Fact]
    public void Transparency_LowersEveryPaletteEntry()
    {
        uint[] palette = [0x01000000u, 0x80112233u, 0x20000000u];
        uint[] xbox = [0xFE000000u, 0x00112233u, 0x80000000u];

        byte[] blend = [255, 0, 191];
        byte[] mask = [255, 0, 255];
        byte[] xboxBlend = [255, 0, 128];

        Assert.Equal(blend, BosObjectAlpha.Transparency(palette, BosPlatform.Ps2, false,
            BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Blend));
        Assert.Equal(mask, BosObjectAlpha.Transparency(palette, BosPlatform.Ps2, false,
            BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Mask));
        Assert.Equal(xboxBlend, BosObjectAlpha.Transparency(xbox, BosPlatform.Xbox, false,
            BosObjectAlphaClass.Translucent, BosObjectAlphaMode.Blend));
    }

    /// <summary>
    ///     A texture alone (no mesh) by its binding: Transparency as 0x01 BLEND, Auxiliary as 0x09 MASK (opaque apart from
    ///     the holes), Additive as 0x48 ADDITIVE.
    /// </summary>
    [Theory]
    [InlineData(BosObjectTextureBinding.Transparency, 1, 255)]
    [InlineData(BosObjectTextureBinding.Transparency, 0x20, 191)]
    [InlineData(BosObjectTextureBinding.Transparency, 0x80, 0)]
    [InlineData(BosObjectTextureBinding.Auxiliary, 0x20, 255)]
    [InlineData(BosObjectTextureBinding.Auxiliary, 0x7F, 0)]
    [InlineData(BosObjectTextureBinding.Additive, 0x20, 64)]
    [InlineData(BosObjectTextureBinding.Additive, 0, 0)]
    [InlineData(BosObjectTextureBinding.Additive, 0x80, 0)]
    internal void StandaloneAlpha_FollowsTheBinding(BosObjectTextureBinding binding, int at, int expected)
    {
        Assert.Equal(expected, BosObjectAlpha.StandaloneAlpha(binding, at));
    }

    /// <summary>
    ///     The PRIM census reads each batch's context-1 tags: a program-66 mesh drawing 0x11C is all unblended, 0x15C all
    ///     blended; a program-68 batch's context-2 tag (0x35C, the environment pass) is not counted. A submesh outside the
    ///     mask is not counted either.
    /// </summary>
    [Fact]
    public void CountPrims_CountsTheContextOneTagsOfTheDrawnSubmeshes()
    {
        var unblended = BosPs2Mesh.Parse(BosPs2MeshFixture.Section([Span(66, 0x11C), Span(66, 0x11C)]), "gate");
        var blended = BosPs2Mesh.Parse(BosPs2MeshFixture.Section([Span(68, 0x15C)]), "chrome");

        Assert.Equal((0, 2), BosObjectAlpha.CountPrims(unblended, 0b11));
        Assert.Equal((0, 1), BosObjectAlpha.CountPrims(unblended, 0b01));
        Assert.Equal((0, 0), BosObjectAlpha.CountPrims(unblended, 0));
        Assert.Equal((1, 0), BosObjectAlpha.CountPrims(blended, 0b1));
    }

    /// <summary>
    ///     The measured tables: 9 additive-only textures, 53 auxiliary ones (8411DFDF, shared by 0x29 and 0x48 meshes,
    ///     among them; 34564131, shared by 0x01 and 0x29, not), 3 blending-off meshes, 12 Xbox class exceptions. The Xbox
    ///     flag rule: 0x10 -> 0x09, 0x18 -> 0x29, 0x08 -> 0x48, else 0x01; an exception wins (the IntDiner window 25E50731
    ///     carries 0x18 and is 0x48).
    /// </summary>
    [Fact]
    public void TheTables_HoldTheMeasuredBindings()
    {
        Assert.Equal(9, BosObjectAlphaTable.AdditiveTextures.Count);
        Assert.Equal(53, BosObjectAlphaTable.AuxiliaryTextures.Count);
        Assert.Equal(3, BosObjectAlphaTable.UnblendedMeshes.Count);
        Assert.Equal(12, BosObjectAlphaTable.XboxClassExceptions.Count);
        Assert.Empty(BosObjectAlphaTable.AdditiveTextures.Intersect(BosObjectAlphaTable.AuxiliaryTextures));

        Assert.Equal(BosObjectTextureBinding.Additive, BosObjectAlphaTable.Binding(0xA12D5EC7));
        Assert.Equal(BosObjectTextureBinding.Auxiliary, BosObjectAlphaTable.Binding(0x0E36F903));
        Assert.Equal(BosObjectTextureBinding.Auxiliary, BosObjectAlphaTable.Binding(0x8411DFDF));
        Assert.Equal(BosObjectTextureBinding.Transparency, BosObjectAlphaTable.Binding(0x34564131));
        Assert.True(BosObjectAlphaTable.IsAdditiveTexture(0xAFEF6DFC));
        Assert.True(BosObjectAlphaTable.IsUnblendedOnPs2(0xBF8FDF63));
        Assert.False(BosObjectAlphaTable.IsUnblendedOnPs2(0x0A176E90));

        Assert.Equal(BosObjectAlphaClass.Environment, BosObjectAlphaTable.XboxFlagClass(0x10));
        Assert.Equal(BosObjectAlphaClass.FixedAdditive, BosObjectAlphaTable.XboxFlagClass(0x18));
        Assert.Equal(BosObjectAlphaClass.FixedAdditive, BosObjectAlphaTable.XboxFlagClass(0x1C));
        Assert.Equal(BosObjectAlphaClass.Additive, BosObjectAlphaTable.XboxFlagClass(0x88));
        Assert.Equal(BosObjectAlphaClass.Translucent, BosObjectAlphaTable.XboxFlagClass(0x20));
        Assert.Equal(BosObjectAlphaClass.Additive, BosObjectAlphaTable.XboxClass(0x25E50731, 0x18, out var listed));
        Assert.True(listed);
        Assert.Equal(BosObjectAlphaClass.FixedAdditive, BosObjectAlphaTable.XboxClass(0x12345678, 0x18, out listed));
        Assert.False(listed);
        Assert.Equal(BosObjectAlphaClass.Translucent, BosObjectAlphaTable.XboxClass(0xAB5864F1, 0x09, out _));
    }

    /// <summary>
    ///     The Xbox census the rule decides from: every index counted by its palette's stored alpha a'. ⛔ Controls: a section
    ///     the Xbox reader refuses counts nothing; a histogram of the wrong length is refused.
    /// </summary>
    [Fact]
    public void XboxTryCountStoredAlpha_CountsEveryIndexByItsStoredAlpha()
    {
        var palette = new byte[BosXboxTexture.PaletteLength];
        palette[0 * 4 + 3] = 254;
        palette[1 * 4 + 3] = 0;
        palette[2 * 4 + 3] = 128;
        byte[] indices = [0, 0, 0, 1, 2, 2];
        var section = XboxSection(3, 2, palette, indices);

        var counts = new int[256];
        Assert.True(BosXboxTexture.TryCountStoredAlpha(section, counts));
        Assert.Equal(3, counts[254]);
        Assert.Equal(1, counts[0]);
        Assert.Equal(2, counts[128]);
        Assert.Equal(6, counts.Sum());

        var none = new int[256];
        Assert.False(BosXboxTexture.TryCountStoredAlpha(section.AsSpan(0, section.Length - 1), none));
        Assert.Equal(0, none.Sum());
        Assert.Throws<ArgumentException>(() => BosXboxTexture.TryCountStoredAlpha(section, new int[16]));
    }

    private static byte[] Span(int program, int prim)
    {
        var builder = new BosVifPacketBuilder();
        BosPs2MeshFixture.ObjectBatch(builder, BosPs2MeshFixture.Triangle(0), BosPs2MeshFixture.OpenRun(0),
            program: program, prim: prim);
        return builder.Build();
    }

    /// <summary>An Xbox P8 texture section: the 0x38 header (flags 0x4014), the palette, the indices (spec 9).</summary>
    private static byte[] XboxSection(int width, int height, byte[] palette, byte[] indices)
    {
        var b = new byte[BosXboxTexture.StandardDataOffset + palette.Length + indices.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)width);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)height);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 0x4014);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), BosXboxTexture.StandardDataOffset);
        palette.CopyTo(b.AsSpan(BosXboxTexture.StandardDataOffset));
        indices.CopyTo(b.AsSpan(BosXboxTexture.StandardDataOffset + palette.Length));
        return b;
    }
}
