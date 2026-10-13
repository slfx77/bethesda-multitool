using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     The S10 alpha rules (<see cref="BosWorldAlpha" />, V-ALPHA 2026-10-12; spec 17) on hand-computed values: the class
///     each flag set selects, the cutout test LESS 0x2F against its rival GEQUAL, the level Af moving a boundary texel, the
///     plain darkening's floor and clamp, the Xbox a' = 2a - 1 read back, and the A+D reader the batch states come from.
///     Every expected value is written out here from the GS arithmetic, never read back from the code under test.
/// </summary>
public sealed class BosWorldAlphaTests
{
    /// <summary>The verifier's cutoffs: the largest kept At for each retail Af (V-ALPHA verifier, rule 2).</summary>
    private static readonly (int Af, int LastKept)[] Cutoffs = [(0x80, 46), (0x6E, 54), (0x64, 60), (0x78, 50), (0x46, 85)];

    /// <summary>Stored palette colors (R | G &lt;&lt; 8 | B &lt;&lt; 16 | A &lt;&lt; 24) for the bake checks.</summary>
    private static readonly uint[] Palette = [Pack(200, 101, 1, 0x40), Pack(255, 128, 0, 0x80), Pack(9, 9, 9, 0)];

    /// <summary>
    ///     ⚑ The flags choose the class: 0x1 and 0x2 plain, 0x401 and 0x402 cutout, 0x11 and 0x12 environment, the water
    ///     flag ignored; 0x200, and 0x10 with 0x400, unclassified (no retail element).
    ///     ⛔ Control: reading 0x411 by its cutout bit alone would call it a cutout.
    /// </summary>
    [Fact]
    public void Classify_ChoosesTheClassByTheFlags()
    {
        Assert.Equal(BosWorldAlphaClass.Plain, BosWorldAlpha.Classify(0x0001));
        Assert.Equal(BosWorldAlphaClass.Plain, BosWorldAlpha.Classify(0x0002));
        Assert.Equal(BosWorldAlphaClass.Cutout, BosWorldAlpha.Classify(0x0401));
        Assert.Equal(BosWorldAlphaClass.Cutout, BosWorldAlpha.Classify(0x0402));
        Assert.Equal(BosWorldAlphaClass.Environment, BosWorldAlpha.Classify(0x0011));
        Assert.Equal(BosWorldAlphaClass.Environment, BosWorldAlpha.Classify(0x0012));
        Assert.Equal(BosWorldAlphaClass.Unclassified, BosWorldAlpha.Classify(0x0201));
        Assert.Equal(BosWorldAlphaClass.Unclassified, BosWorldAlpha.Classify(0x0411));

        // ⛔ Control: the cutout bit alone.
        Assert.NotEqual(0, 0x0411 & BosWorldElement.CutoutFlag);
    }

    /// <summary>
    ///     ⚑ TEST LESS 0x2F at Af 0x80: As = At, so At 1 and 46 are kept, 47 and 0x80 discarded; stored LOW alpha is solid.
    ///     ⛔ Control: the rival GEQUAL reading (kept when As is at or above 0x2F) keeps exactly the opposite texels, on every
    ///     At from 0 to 0x80.
    /// </summary>
    [Fact]
    public void CutoutKeeps_KeepsLowAlphaBelowTheReference()
    {
        Assert.True(BosWorldAlpha.CutoutKeeps(1, 0x80));
        Assert.True(BosWorldAlpha.CutoutKeeps(46, 0x80));
        Assert.False(BosWorldAlpha.CutoutKeeps(47, 0x80));
        Assert.False(BosWorldAlpha.CutoutKeeps(0x80, 0x80));

        // ⛔ Control: GEQUAL 0x2F disagrees on every alpha.
        for (var at = 0; at <= 0x80; at++)
        {
            var rival = (at * 0x80) >> 7 >= 0x2F;
            Assert.NotEqual(rival, BosWorldAlpha.CutoutKeeps(at, 0x80));
        }
    }

    /// <summary>
    ///     ⚑ The level Af moves the boundary: the last kept At is 46 at Af 0x80, 54 at 0x6E, 60 at 0x64, 50 at 0x78 and 85 at
    ///     0x46, each the next At discarded (the verifier's cutoffs).
    ///     ⛔ Control: At 60 is kept at the record's 0x64 and discarded at 0x80, the value DCKS_3's start script writes, so
    ///     Af changes a boundary texel.
    /// </summary>
    [Fact]
    public void CutoutKeeps_MovesItsBoundaryWithTheLevelAf()
    {
        foreach (var (af, lastKept) in Cutoffs)
        {
            Assert.True(BosWorldAlpha.CutoutKeeps(lastKept, af), af.ToString("X", CultureInfo.InvariantCulture));
            Assert.False(BosWorldAlpha.CutoutKeeps(lastKept + 1, af), af.ToString("X", CultureInfo.InvariantCulture));
        }

        // ⛔ Control: the same texel under the two values of DCKS_3's Af.
        Assert.True(BosWorldAlpha.CutoutKeeps(60, 0x64));
        Assert.False(BosWorldAlpha.CutoutKeeps(60, 0x80));
    }

    /// <summary>
    ///     ⚑ The plain darkening is Cs + floor(-Cs As / 128): at As 0x40, 200 becomes 100, 101 becomes 50 and 1 becomes 0;
    ///     at As 0 nothing changes.
    ///     ⛔ Control: truncation toward zero, the rival rounding, keeps 101 at 51 and 1 at 1.
    /// </summary>
    [Fact]
    public void Darken_FloorsTheDarkening()
    {
        Assert.Equal(100, BosWorldAlpha.Darken(200, 0x40, 0x80));
        Assert.Equal(50, BosWorldAlpha.Darken(101, 0x40, 0x80));
        Assert.Equal(0, BosWorldAlpha.Darken(1, 0x40, 0x80));
        Assert.Equal(200, BosWorldAlpha.Darken(200, 0, 0x80));
        Assert.Equal(200, BosWorldAlpha.Darken(200, 0x80, 0));

        // ⛔ Control: truncation toward zero.
        Assert.Equal(51, 101 + (int)(-6464 / 128.0));
        Assert.Equal(1, 1 + (int)(-64 / 128.0));
    }

    /// <summary>
    ///     ⚑ COLCLAMP: As caps at 255 ((0x80 x 0xFF) >> 7 = 255), and a channel darkened below 0 clamps to 0: 200 at As 255
    ///     is 200 - 399, so 0; at As 0x80 every channel reaches exactly 0.
    ///     ⛔ Control: unclamped, the byte would wrap to 57.
    /// </summary>
    [Fact]
    public void Darken_ClampsAtZero()
    {
        Assert.Equal(255, BosWorldAlpha.TexelAlpha(0x80, 0xFF));
        Assert.Equal(0, BosWorldAlpha.Darken(200, 0x80, 0xFF));
        Assert.Equal(0, BosWorldAlpha.Darken(255, 0x80, 0x80));

        // ⛔ Control: the unclamped value and its wrapped byte.
        var unclamped = 200 + ((-200 * 255) >> 7);
        Assert.Equal(-199, unclamped);
        Assert.Equal(57, unchecked((byte)unclamped));
    }

    /// <summary>
    ///     ⚑ The darkening weight 128 - min(128, As): 64 at As 0x40, 0 at As 0x80 and above, 128 at As 0.
    /// </summary>
    [Fact]
    public void DarkeningWeight_IsTheScaledFactor()
    {
        Assert.Equal(64, BosWorldAlpha.DarkeningWeight(0x40, 0x80));
        Assert.Equal(0, BosWorldAlpha.DarkeningWeight(0x80, 0x80));
        Assert.Equal(0, BosWorldAlpha.DarkeningWeight(0x80, 0xFF));
        Assert.Equal(128, BosWorldAlpha.DarkeningWeight(0, 0x80));
        Assert.Equal(39, BosWorldAlpha.TexelAlpha(50, 0x64));
    }

    /// <summary>
    ///     ⚑ The Xbox stores a' = 2a - 1 (0 for 0) and the rule reads it back as (a' + 1) >> 1: 1 -> 1, 93 -> 47, 255 -> 128,
    ///     0 -> 0; the PS2 byte is taken as stored.
    ///     ⛔ Controls: the raw a' read as the PS2 alpha discards a texel the PS2 keeps (a = 30 is stored 59, and 59 is not
    ///     below 0x2F), and a' >> 1 keeps a texel the PS2 discards (a = 47 is stored 93, and 93 >> 1 is 46).
    /// </summary>
    [Fact]
    public void Ps2Alpha_ReadsTheXboxByteBack()
    {
        Assert.Equal(1, BosWorldAlpha.Ps2Alpha(BosPlatform.Xbox, 1));
        Assert.Equal(47, BosWorldAlpha.Ps2Alpha(BosPlatform.Xbox, 93));
        Assert.Equal(128, BosWorldAlpha.Ps2Alpha(BosPlatform.Xbox, 255));
        Assert.Equal(0, BosWorldAlpha.Ps2Alpha(BosPlatform.Xbox, 0));
        Assert.Equal(93, BosWorldAlpha.Ps2Alpha(BosPlatform.Ps2, 93));
        for (var a = 1; a <= 0x80; a++)
        {
            Assert.Equal(a, BosWorldAlpha.Ps2Alpha(BosPlatform.Xbox, 2 * a - 1));
        }

        // ⛔ Control 1: a = 30 (kept) read raw as 59.
        Assert.True(BosWorldAlpha.CutoutKeeps(BosWorldAlpha.Ps2Alpha(BosPlatform.Xbox, 59), 0x80));
        Assert.False(BosWorldAlpha.CutoutKeeps(59, 0x80));

        // ⛔ Control 2: a = 47 (discarded) halved without the + 1.
        Assert.False(BosWorldAlpha.CutoutKeeps(BosWorldAlpha.Ps2Alpha(BosPlatform.Xbox, 93), 0x80));
        Assert.True(BosWorldAlpha.CutoutKeeps(93 >> 1, 0x80));
    }

    /// <summary>
    ///     ⚑ The palette lowerings: a plain palette's PLTE darkened entry by entry ((200, 101, 1) at alpha 0x40 becomes
    ///     (100, 50, 0); (255, 128, 0) at 0x80 becomes black; an alpha-0 entry is unchanged), a cutout's tRNS 255 where kept
    ///     (alpha 0x40 = 64 and 0x80 are not; alpha 0 is), the stored RGB as it is. An Xbox palette storing 2a - 1 lowers
    ///     to the same bytes.
    ///     ⛔ Control: the Xbox palette with its raw a' would darken (200, 101, 1) by 127 / 128, not by 64 / 128.
    /// </summary>
    [Fact]
    public void Palettes_LowerEntryByEntry()
    {
        byte[] darkened = [100, 50, 0, 0, 0, 0, 9, 9, 9];
        Assert.Equal(darkened, BosWorldAlpha.DarkenedRgb(Palette, BosPlatform.Ps2, 0x80));
        byte[] stored = [200, 101, 1, 255, 128, 0, 9, 9, 9];
        Assert.Equal(stored, BosWorldAlpha.StoredRgb(Palette));
        byte[] coverage = [0, 0, 255];
        Assert.Equal(coverage, BosWorldAlpha.CutoutCoverage(Palette, BosPlatform.Ps2, 0x80));

        uint[] xbox = [Pack(200, 101, 1, 127), Pack(255, 128, 0, 255), Pack(9, 9, 9, 0)];
        Assert.Equal(darkened, BosWorldAlpha.DarkenedRgb(xbox, BosPlatform.Xbox, 0x80));
        Assert.Equal(coverage, BosWorldAlpha.CutoutCoverage(xbox, BosPlatform.Xbox, 0x80));

        // ⛔ Control: the raw a' (127) as the PS2 alpha.
        Assert.Equal(1, 200 + ((-200 * 127) >> 7));
        Assert.NotEqual(darkened, BosWorldAlpha.DarkenedRgb(xbox, BosPlatform.Ps2, 0x80));
    }

    /// <summary>
    ///     ⚑ A DIRECT of PACKED A+D tags reads as its register writes in order (ALPHA_2, ALPHA_1, TEST_1 of a flag-0x10
    ///     prologue); a tag with another REGS is refused.
    ///     ⛔ Control: the same qwords with REGS 0x4 (PRIM) are not A+D.
    /// </summary>
    [Fact]
    public void AddressData_ReadsTheRegisterWrites()
    {
        var payload = AddressData((0x43, 0x2A), (0x42, 9), (0x47, 0x587F4));

        Assert.True(BosGsAddressData.TryRead(payload, out var writes));
        BosGsRegisterWrite[] expected =
            [new(0x43, 0x2A), new(0x42, 9), new(0x47, 0x587F4)];
        Assert.Equal(expected, writes);

        // ⛔ Control: REGS 0x4.
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(8), 0x4);
        Assert.False(BosGsAddressData.TryRead(payload, out _));
    }

    /// <summary>A PACKED A+D tag (NLOOP n, EOP, NREG 1, REGS 0xE) and its (value, register) qwords.</summary>
    internal static byte[] AddressData(params (int Register, long Value)[] writes)
    {
        var payload = new byte[16 + 16 * writes.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(payload, (ulong)writes.Length | (1UL << 15) | (1UL << 60));
        BinaryPrimitives.WriteUInt64LittleEndian(payload.AsSpan(8), 0xE);
        for (var i = 0; i < writes.Length; i++)
        {
            BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(16 + 16 * i), writes[i].Value);
            BinaryPrimitives.WriteInt64LittleEndian(payload.AsSpan(24 + 16 * i), writes[i].Register);
        }

        return payload;
    }

    private static uint Pack(int red, int green, int blue, int alpha)
    {
        return (uint)red | ((uint)green << 8) | ((uint)blue << 16) | ((uint)alpha << 24);
    }
}
