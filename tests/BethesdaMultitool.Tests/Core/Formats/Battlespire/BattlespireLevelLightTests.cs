using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     The light and row arithmetic of a lit Battlespire level against values worked out by hand from the lighting doc
///     (docs/formats/battlespire-bsi-lighting-20261008.md, sections 5, 6, 7 and 9; GAME.EXE read, emulated and verified):
///     A = trunc(clamp(ambient, 0, 16128)), a face L = min((b &lt;&lt; 8) + A, 0x3F00), a flat L = min(A, 0x3F00), row
///     L &gt;&gt; 9. The near misses the emulation ruled out are scored too, so a wrong rule cannot pass.
/// </summary>
public sealed class BattlespireLevelLightTests
{
    /// <summary>
    ///     Plane byte 0 adds nothing: L = A, row A &gt;&gt; 9 (L1's 1,024 is row 2, the deathmatch 2,048 row 4, L2's 4,000 row
    ///     7); byte 15 at A 1,024 is L 4,864, row 9; byte 6 at L4's 3,500 is L 5,036, row 9; byte 63 is 63 &lt;&lt; 8 = 0x3F00,
    ///     full light at any ambient.
    /// </summary>
    [Theory]
    [InlineData(0, 1024, 1024, 2)]
    [InlineData(0, 2048, 2048, 4)]
    [InlineData(0, 4000, 4000, 7)]
    [InlineData(15, 1024, 4864, 9)]
    [InlineData(6, 3500, 5036, 9)]
    [InlineData(63, 0, 0x3F00, 31)]
    [InlineData(63, 1024, 0x3F00, 31)]
    public void FaceLight_IsThePlaneByteShiftedEightPlusTheAmbient(int planeByte, int ambient, int light, int row)
    {
        Assert.Equal(light, BattlespireLevelLight.FaceLight((byte)planeByte, ambient));
        Assert.Equal(row, new BattlespireLevelLight(ambient, "test").FaceRow((byte)planeByte));
    }

    /// <summary>
    ///     The near misses of the face rule the emulation scored (sub_8d000, 600 cases): the byte shifted 9 (196 of 600)
    ///     draws byte 15 at A 1,024 at row 17, no ambient (61 of 600) at row 7, a clamp at 0x3E00 (410 of 600) byte 63 at
    ///     L 0x3E00. The true rule draws row 9 and L 0x3F00, so each control differs from it.
    /// </summary>
    [Fact]
    public void FaceLight_NearMisses_Differ()
    {
        var light = new BattlespireLevelLight(1024, "test");

        Assert.Equal(9, light.FaceRow(15));
        Assert.Equal(17, Math.Min((15 << 9) + 1024, 0x3F00) >> 9);
        Assert.Equal(7, Math.Min(15 << 8, 0x3F00) >> 9);
        Assert.Equal(0x3F00, BattlespireLevelLight.FaceLight(63, 1024));
        Assert.NotEqual(0x3E00, BattlespireLevelLight.FaceLight(63, 1024));
    }

    /// <summary>
    ///     0x3F00 saturates: L1's plane bytes 60 and 61 give (60 &lt;&lt; 8) + 1,024 = 16,384 and 16,640, both clamped to
    ///     0x3F00 and drawn at row 31 (8 retail L1 planes; L1 has no byte-63 plane). Without the clamp they would index row
    ///     32, past the 32-row table.
    /// </summary>
    [Theory]
    [InlineData(60)]
    [InlineData(61)]
    public void FaceLight_SaturatesAtTheLightCap(int planeByte)
    {
        var unclamped = (planeByte << 8) + 1024;

        Assert.True(unclamped > 0x3F00);
        Assert.Equal(0x3F00, BattlespireLevelLight.FaceLight((byte)planeByte, 1024));
        Assert.Equal(31, new BattlespireLevelLight(1024, "test").FaceRow((byte)planeByte));
        Assert.Equal(32, unclamped >> 9);
    }

    /// <summary>
    ///     A = trunc(clamp(ambient, 0, 16128)), the emulated clamp code 0x6F20D..0x6F247: 31,000 (L5 and L8) to 16,128,
    ///     16,128.9 to 16,128, -5 to 0, 1,234.75 to 1,234 and 99.5 to 99 (truncated, never rounded: the retail control word
    ///     rounds toward zero; rounding to nearest, the investigator's first emulation, gives 1,235 and 100).
    /// </summary>
    [Theory]
    [InlineData(31000d, 16128)]
    [InlineData(16128.9d, 16128)]
    [InlineData(-5d, 0)]
    [InlineData(1234.75d, 1234)]
    [InlineData(99.5d, 99)]
    [InlineData(1024d, 1024)]
    public void AmbientOf_ClampsThenTruncates(double ambient, int expected)
    {
        Assert.Equal(expected, BattlespireLevelLight.AmbientOf(ambient));
    }

    /// <summary>The truncation control: rounding the two fractional ambients would give 1,235 and 100.</summary>
    [Fact]
    public void AmbientOf_DoesNotRound()
    {
        Assert.Equal(1235, (int)Math.Round(1234.75d, MidpointRounding.AwayFromZero));
        Assert.Equal(100, (int)Math.Round(99.5d, MidpointRounding.AwayFromZero));
        Assert.Equal(1234, BattlespireLevelLight.AmbientOf(1234.75d));
        Assert.Equal(99, BattlespireLevelLight.AmbientOf(99.5d));
    }

    /// <summary>A NaN ambient is refused; an ambient outside 0..16,128 cannot build a light.</summary>
    [Fact]
    public void Ambient_OutsideItsDomain_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => BattlespireLevelLight.AmbientOf(double.NaN));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BattlespireLevelLight(16129, "test"));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BattlespireLevelLight(-1, "test"));
        Assert.Throws<ArgumentOutOfRangeException>(() => BattlespireLevelLight.FaceLight(0, 16129));
    }

    /// <summary>
    ///     A drawn flat takes L = min(A, 0x3F00), the FLAT submit passing plane byte 0: L1 row 2, L5 row 31, a dark level of
    ///     ambient 300 row 0. The near miss "full bright" (552 of 2,000 in the emulation) would draw every flat at row 31.
    /// </summary>
    [Theory]
    [InlineData(1024, 2)]
    [InlineData(16128, 31)]
    [InlineData(300, 0)]
    public void FlatRow_IsTheAmbientRow(int ambient, int row)
    {
        var light = new BattlespireLevelLight(ambient, "test");

        Assert.Equal(row, light.FlatRow);
        Assert.Equal(Math.Min(ambient, 0x3F00), BattlespireLevelLight.FlatLight(ambient));
    }

    /// <summary>
    ///     LEVELS.TXT's 7th token is read by C atoi: leading white space, an optional sign, digits to the first other
    ///     character; none gives 0; an overflow saturates.
    /// </summary>
    [Theory]
    [InlineData("1024", 1024)]
    [InlineData(" \t31000", 31000)]
    [InlineData("+7", 7)]
    [InlineData("-5", -5)]
    [InlineData("12abc", 12)]
    [InlineData("abc", 0)]
    [InlineData("", 0)]
    [InlineData(null, 0)]
    [InlineData("99999999999", int.MaxValue)]
    [InlineData("-99999999999", int.MinValue)]
    public void ParseAmbientToken_IsAtoi(string? token, int expected)
    {
        Assert.Equal(expected, BattlespireLevelLight.ParseAmbientToken(token));
    }

    /// <summary>
    ///     A LEVELS.TXT line's light: retail line 1 (Lv1, 1,024) gives A 1,024 and flat row 2, row 31 from plane byte 58;
    ///     line 5 (Lv5, 31,000) A 16,128 and row 31 everywhere while keeping the raw 31,000.
    /// </summary>
    [Fact]
    public void FromLevelsTxt_ReadsTheSeventhToken()
    {
        var l1 = BattlespireLevelLight.FromLevelsTxt(1, "Lv1", "1024");
        var l5 = BattlespireLevelLight.FromLevelsTxt(5, "Lv5", "31000");

        Assert.Equal((1024, 1024, 2), (l1.Ambient, l1.RawAmbient, l1.FlatRow));
        Assert.Equal((16128, 31000, 31), (l5.Ambient, l5.RawAmbient, l5.FlatRow));
        Assert.Equal(1, l1.Line);
        Assert.Equal(5, l5.Line);
        Assert.Equal("LEVELS.TXT line 1 (Lv1), 7th token '1024' = 1024", l1.Source);
        Assert.Contains("row 2 at b = 0, row 31 from b = 58", l1.Describe(), StringComparison.Ordinal);
        Assert.Contains("row 31 at b = 0, row 31 from b = 0", l5.Describe(), StringComparison.Ordinal);
        Assert.Equal(30, l1.FaceRow(57));
        Assert.Equal(31, l1.FaceRow(58));
    }
}
