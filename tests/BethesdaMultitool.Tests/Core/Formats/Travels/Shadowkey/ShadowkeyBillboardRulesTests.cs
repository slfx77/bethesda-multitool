using BethesdaMultitool.Core.Formats.Travels.Shadowkey;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Shadowkey;

/// <summary>
///     The billboard arithmetic of <see cref="ShadowkeyBillboardRules" /> against values computed by hand from the read
///     rules (docs/formats/reference/shadowkey.md, BILLBOARDS) and the second reader's emulated table
///     (TestOutput/matrix-plan-20261116/SK-BILLBOARDS-RE/verify/VERIFY.md section 1). Each test names a wrong rule it
///     catches.
/// </summary>
public sealed class ShadowkeyBillboardRulesTests
{
    /// <summary>
    ///     The emulated table: (kx, ky, w, h) gives (hw, hh). Catches the linear rule (row 1 gives 0), a rule that uses k
    ///     twice (row 1 gives 4) and an unsigned 16-bit store (row 6 gives +2,048).
    /// </summary>
    [Theory]
    [InlineData(8, 8, 16, 16, 8, 8)]
    [InlineData(8, 8, 32, 32, 32, 32)]
    [InlineData(512, 512, 16, 16, 512, 512)]
    [InlineData(512, 512, 32, 32, 2048, 2048)]
    [InlineData(512, 40, 16, 64, 512, 640)]
    [InlineData(2048, 8, 16, 16, -2048, 8)]
    [InlineData(4096, 8, 16, 16, 0, 8)]
    [InlineData(-8, 8, 16, 16, -8, 8)]
    public void HalfExtent_IsTheEmulatedTable(int kx, int ky, int width, int height, int halfWidth, int halfHeight)
    {
        Assert.Equal((halfWidth, halfHeight),
            (ShadowkeyBillboardRules.HalfExtent(kx, width), ShadowkeyBillboardRules.HalfExtent(ky, height)));
    }

    /// <summary>(8, 16) is 8 and (512, 16) is 512; the linear rule (k x size) &gt;&gt; 8 gives 0 and 32.</summary>
    [Fact]
    public void HalfExtent_IsNotTheLinearRule()
    {
        Assert.Equal(8, ShadowkeyBillboardRules.HalfExtent(8, 16));
        Assert.Equal(512, ShadowkeyBillboardRules.HalfExtent(512, 16));
        Assert.NotEqual((8 * 16) >> 8, ShadowkeyBillboardRules.HalfExtent(8, 16));
        Assert.NotEqual((512 * 16) >> 8, ShadowkeyBillboardRules.HalfExtent(512, 16));
    }

    /// <summary>
    ///     (40, 64) is 640: the size enters twice. A rule that uses k twice, (s16(k x size) x k) &gt;&gt; 8, gives 400.
    ///     (64, 64) gives 1,024 under both, the row that cannot tell them apart (ky = 64 on a 64-row sprite).
    /// </summary>
    [Fact]
    public void HalfExtent_UsesTheSizeTwice()
    {
        Assert.Equal(640, ShadowkeyBillboardRules.HalfExtent(40, 64));
        Assert.NotEqual((40 * 64 * 40) >> 8, ShadowkeyBillboardRules.HalfExtent(40, 64));
        Assert.Equal(1024, ShadowkeyBillboardRules.HalfExtent(64, 64));
        Assert.Equal((64 * 64 * 64) >> 8, ShadowkeyBillboardRules.HalfExtent(64, 64));
    }

    /// <summary>
    ///     The first product is kept as a signed 16-bit value: (2048, 16) is -2,048, (4096, 16) is 0, (4097, 16) is 1, and
    ///     (2,000,000,000, 16) is 1,024 (the 32-bit product's low 16 bits are 0x4000). Catches no wrap (2,048, 4,096,
    ///     4,097), an unsigned wrap (+2,048 for the first) and a checked product (it throws on the last).
    /// </summary>
    [Fact]
    public void HalfExtent_WrapsAsASigned16BitValue()
    {
        Assert.Equal(-2048, ShadowkeyBillboardRules.HalfExtent(2048, 16));
        Assert.Equal(0, ShadowkeyBillboardRules.HalfExtent(4096, 16));
        Assert.Equal(1, ShadowkeyBillboardRules.HalfExtent(4097, 16));
        Assert.Equal(1024, ShadowkeyBillboardRules.HalfExtent(2_000_000_000, 16));
    }

    /// <summary>
    ///     A size is an unsigned 16-bit word: -1 and 65,536 throw; 0 and 65,535 do not (catches a size taken unchecked).
    ///     (1, 65,535): s16(65,535) = -1, (-1 x 65,535) &gt;&gt; 8 = -256.
    /// </summary>
    [Fact]
    public void HalfExtent_RefusesASizeOutsideAWord()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyBillboardRules.HalfExtent(8, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ShadowkeyBillboardRules.HalfExtent(8, 65_536));
        Assert.Equal(0, ShadowkeyBillboardRules.HalfExtent(8, 0));
        Assert.Equal(-256, ShadowkeyBillboardRules.HalfExtent(1, 65_535));
    }

    /// <summary>
    ///     (-1, 10) is -1: (-10 x 10) &gt;&gt; 8 shifts arithmetically; a division by 256 gives 0 (catches a division).
    /// </summary>
    [Fact]
    public void HalfExtent_ShiftsNegativeProductsDown()
    {
        Assert.Equal(-1, ShadowkeyBillboardRules.HalfExtent(-1, 10));
        Assert.NotEqual(-100 / 256, ShadowkeyBillboardRules.HalfExtent(-1, 10));
    }

    /// <summary>(5, 10) is 2: 2 x (500 &gt;&gt; 8); doubling before the shift, 500 &gt;&gt; 7, gives 3.</summary>
    [Fact]
    public void FullExtent_DoublesAfterTheShift()
    {
        Assert.Equal(2, ShadowkeyBillboardRules.FullExtent(5, 10));
        Assert.NotEqual(500 >> 7, ShadowkeyBillboardRules.FullExtent(5, 10));
    }

    /// <summary>
    ///     Mode 0 is opaque at any level; mode 1 takes step (level + 31) &gt;&gt; 6. Catches level &gt;&gt; 6 (33 would be
    ///     NotDrawn), (level + 32) &gt;&gt; 6 (32 would be Quarter) and a negative step read as not drawn (-32).
    /// </summary>
    [Theory]
    [InlineData(0, 0, ShadowkeyBillboardBlend.Opaque)]
    [InlineData(0, 128, ShadowkeyBillboardBlend.Opaque)]
    [InlineData(0, -5, ShadowkeyBillboardBlend.Opaque)]
    [InlineData(1, 32, ShadowkeyBillboardBlend.NotDrawn)]
    [InlineData(1, 33, ShadowkeyBillboardBlend.Quarter)]
    [InlineData(1, 96, ShadowkeyBillboardBlend.Quarter)]
    [InlineData(1, 97, ShadowkeyBillboardBlend.Half)]
    [InlineData(1, 128, ShadowkeyBillboardBlend.Half)]
    [InlineData(1, 161, ShadowkeyBillboardBlend.ThreeQuarters)]
    [InlineData(1, 225, ShadowkeyBillboardBlend.Opaque)]
    [InlineData(1, 256, ShadowkeyBillboardBlend.Opaque)]
    [InlineData(1, 289, ShadowkeyBillboardBlend.Opaque)]
    [InlineData(1, -32, ShadowkeyBillboardBlend.Opaque)]
    [InlineData(1, -31, ShadowkeyBillboardBlend.NotDrawn)]
    internal void Blend_FollowsModeAndLevel(int mode, int level, ShadowkeyBillboardBlend expected)
    {
        Assert.Equal(expected, ShadowkeyBillboardRules.Blend(mode, level));
    }

    /// <summary>
    ///     Modes 2, -1 and 7 at level 256 draw nothing, where modes 0 and 1 at 256 draw opaque. Catches "any mode but 0
    ///     blends" and "any mode but 1 is opaque".
    /// </summary>
    [Fact]
    public void Blend_AModeOtherThanZeroOrOne_DrawsNothing()
    {
        Assert.Equal(ShadowkeyBillboardBlend.NotDrawn, ShadowkeyBillboardRules.Blend(2, 256));
        Assert.Equal(ShadowkeyBillboardBlend.NotDrawn, ShadowkeyBillboardRules.Blend(-1, 256));
        Assert.Equal(ShadowkeyBillboardBlend.NotDrawn, ShadowkeyBillboardRules.Blend(7, 256));
        Assert.Equal(ShadowkeyBillboardBlend.Opaque, ShadowkeyBillboardRules.Blend(0, 256));
        Assert.Equal(ShadowkeyBillboardBlend.Opaque, ShadowkeyBillboardRules.Blend(1, 256));
    }

    /// <summary>The share of the sprite in each mix (catches a share taken from the step without the quarter).</summary>
    [Fact]
    public void SourceShare_IsTheQuarterSteps()
    {
        Assert.Equal(0.0, ShadowkeyBillboardRules.SourceShare(ShadowkeyBillboardBlend.NotDrawn));
        Assert.Equal(0.25, ShadowkeyBillboardRules.SourceShare(ShadowkeyBillboardBlend.Quarter));
        Assert.Equal(0.5, ShadowkeyBillboardRules.SourceShare(ShadowkeyBillboardBlend.Half));
        Assert.Equal(0.75, ShadowkeyBillboardRules.SourceShare(ShadowkeyBillboardBlend.ThreeQuarters));
        Assert.Equal(1.0, ShadowkeyBillboardRules.SourceShare(ShadowkeyBillboardBlend.Opaque));
    }

    /// <summary>
    ///     Retail's rate 128: one frame every 65,536 / 1,920 = 34.1333 dt units, 409.6 for the 12-frame loop; rates 0 and -1
    ///     give none. Catches 256 / (15 r), which gives 0.1333.
    /// </summary>
    [Fact]
    public void FrameDtUnits_AtTheRetailRate()
    {
        var frame = ShadowkeyBillboardRules.FrameDtUnits(128);

        Assert.NotNull(frame);
        Assert.Equal(34.1333, frame.Value, 4);
        Assert.Equal(409.6, 12 * frame.Value, 4);
        Assert.NotEqual(256.0 / (15 * 128), frame.Value, 4);
        Assert.Null(ShadowkeyBillboardRules.FrameDtUnits(0));
        Assert.Null(ShadowkeyBillboardRules.FrameDtUnits(-1));
    }
}
