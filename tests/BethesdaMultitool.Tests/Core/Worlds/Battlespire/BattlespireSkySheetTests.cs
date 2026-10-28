using BethesdaMultitool.Core.Worlds.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The sky sheet's static rules (S-3, S-5, S-7 in docs/formats/battlespire-game-exe-sky-water-20261027.md) against the
///     vectors the design computed outside BMT (TestOutput/battlespire-sky-water-20261026/design/out/d02_vectors.json),
///     each beside the near miss it rejects.
/// </summary>
public sealed class BattlespireSkySheetTests
{
    /// <summary>
    ///     ⚑ The plane's offset goes by the LEVELS.TXT line GAME.EXE's level number reads: -400 on line 2, -600 on lines 3, 5,
    ///     6 and 7, none on lines 1 and 4 and the multiplayer lines (the plane then sits at world y 0); 328 or 528 above a
    ///     standing eye. ⛔ Near miss: an offset chosen by the line's sky name (lines 2 and 7 both name sky1.bsi and differ).
    /// </summary>
    [Fact]
    public void PlaneOffset_GoesByTheLine()
    {
        Assert.Equal(-400, BattlespireSkySheet.PlaneOffset(2));
        Assert.All(new[] { 3, 5, 6, 7 }, static line => Assert.Equal(-600, BattlespireSkySheet.PlaneOffset(line)));
        Assert.All(new[] { 1, 4, 8, 17 }, static line => Assert.Null(BattlespireSkySheet.PlaneOffset(line)));
        Assert.NotEqual(BattlespireSkySheet.PlaneOffset(2), BattlespireSkySheet.PlaneOffset(7));
        Assert.Equal(-400, BattlespireSkySheet.PlaneY(-400, -72));
        Assert.Equal(-600 + 72 - 100, BattlespireSkySheet.PlaneY(-600, -100));
        Assert.Equal(0, BattlespireSkySheet.PlaneY(null, -100));
        Assert.Equal(-528, BattlespireSkySheet.Rise(-600, 12_345.5));
        Assert.Equal(100, BattlespireSkySheet.Rise(null, -100));
    }

    /// <summary>
    ///     ⚑ The image stem is GAME.EXE's base-40 key of the first six characters before '.', case folded, decoded again:
    ///     sky1.bsi and SKY1.BSI give sky1, abcdefgh.bsi gives abcdef; an illegal character is refused with GAME.EXE's own
    ///     complaint.
    /// </summary>
    [Fact]
    public void Stem_IsTheTextureKeysName()
    {
        Assert.Equal(("sky1", (string?)null), BattlespireSkySheet.Stem("sky1.bsi"));
        Assert.Equal("sky1", BattlespireSkySheet.Stem("SKY1.BSI").Stem);
        Assert.Equal("abcdef", BattlespireSkySheet.Stem("abcdefgh.bsi").Stem);
        Assert.Equal("l5sky", BattlespireSkySheet.Stem("l5sky.bsi").Stem);
        var (stem, reason) = BattlespireSkySheet.Stem("sky!.bsi");
        Assert.Null(stem);
        Assert.Contains("TEXTURE FILE ERROR", reason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The origin is the low half of the raw float bits of -S/2 + s (d02): far 1024 at steps 0, 1 and 999 gives
    ///     0xC6C80000, 0xC6C7FE00, 0xC6C03200; far 1336 0xC7027800; far 3500 0xC7AAE600, and at step 123 0xC7AAA880, 61.5
    ///     texels from step 0. ⛔ Near miss: "s texels a step", which would move it 123.
    /// </summary>
    [Fact]
    public void Origin_IsTheFloatBitsOfMinusHalfSPlusTheStep()
    {
        Assert.Equal(0xC6C80000u, BattlespireSkySheet.OriginBits(BattlespireSkySheet.Size(1024), 0));
        Assert.Equal(0xC6C7FE00u, BattlespireSkySheet.OriginBits(BattlespireSkySheet.Size(1024), 1));
        Assert.Equal(0xC6C03200u, BattlespireSkySheet.OriginBits(BattlespireSkySheet.Size(1024), 999));
        Assert.Equal(0xC7027800u, BattlespireSkySheet.OriginBits(BattlespireSkySheet.Size(1336), 0));
        Assert.Equal(0xC7AAE600u, BattlespireSkySheet.OriginBits(BattlespireSkySheet.Size(3500), 0));
        Assert.Equal(0xC7AAA880u, BattlespireSkySheet.OriginBits(BattlespireSkySheet.Size(3500), 123));
        var moved = (BattlespireSkySheet.Origin(175_000, 0) - BattlespireSkySheet.Origin(175_000, 123)) / 256.0;
        Assert.Equal(61.5, moved);
        Assert.NotEqual(123, moved);
        Assert.Equal(0x7800, BattlespireSkySheet.Origin(66_800, 0));
    }

    /// <summary>
    ///     ⚑ The step is (render clock / d) mod trunc(S): at d 100 the clock 99,999 is step 999 and 0 is 0, at d 150 99,999 is
    ///     666; the modulo by trunc S is read (0x6A8AE) though no retail S is below 51,200. ⛔ Near miss: no modulo (1,000
    ///     instead of 0 for clock 5,000 at a divisor of 5 over a quad of 1,000).
    /// </summary>
    [Fact]
    public void Step_DividesTheRenderClock_ThenTakesItModuloTruncS()
    {
        Assert.Equal(999, BattlespireSkySheet.Step(99_999, 100, 66_800));
        Assert.Equal(0, BattlespireSkySheet.Step(0, 100, 66_800));
        Assert.Equal(666, BattlespireSkySheet.Step(99_999, 150, 66_800));
        Assert.Equal(1, BattlespireSkySheet.Step(BattlespireEnvironmentClock.RenderClock(2), 100, 66_800));
        Assert.Equal(0, BattlespireSkySheet.Step(BattlespireEnvironmentClock.RenderClock(2000), 100, 66_800));
        Assert.Equal(0, BattlespireSkySheet.Step(5000, 5, 1000));
        Assert.NotEqual(5000 / 5, BattlespireSkySheet.Step(5000, 5, 1000));
    }

    /// <summary>
    ///     ⚑ The texel of a plane hit Q relative to the eye (d02's sky rays): Q (132, -528, 264) at far 1336 step 0 is (u 219,
    ///     v 153), at far 3500 step 123 (11, 201). ⛔ Near misses at far 1336: the world-anchored map with the eye at
    ///     (1000, y, -2000) gives u 225; twice the scale gives u 62; v's sign swapped gives v 87.
    /// </summary>
    [Fact]
    public void Texel_IsEyeAnchoredAlongTheWorldDiagonals()
    {
        var origin1336 = BattlespireSkySheet.Origin(BattlespireSkySheet.Size(1336), 0);
        var origin3500 = BattlespireSkySheet.Origin(BattlespireSkySheet.Size(3500), 123);

        Assert.Equal(219, BattlespireSkySheet.Texel(132 + 264, origin1336, 0xFF));
        Assert.Equal(153, BattlespireSkySheet.Texel(264 - 132, origin1336, 0xFF));
        Assert.Equal(11, BattlespireSkySheet.Texel(132 + 264, origin3500, 0xFF));
        Assert.Equal(201, BattlespireSkySheet.Texel(264 - 132, origin3500, 0xFF));
        Assert.Equal(225, BattlespireSkySheet.Texel(132 + 1000 + 264 - 2000, origin1336, 0xFF));
        Assert.Equal(62, BattlespireSkySheet.Texel(2 * (132 + 264), origin1336, 0xFF));
        Assert.Equal(87, BattlespireSkySheet.Texel(132 - 264, origin1336, 0xFF));
        Assert.Equal(120, BattlespireSkySheet.Texel(0, origin1336, 0xFF));
    }

    /// <summary>
    ///     The drift a summary states: 4 x 2^(15 - E) world units a step at 10 steps a second, 80 / 40 / 20 at S 51,200,
    ///     66,800 and 100,000, 175,000; at the load divisor 150 two thirds of that.
    /// </summary>
    [Fact]
    public void DriftPerSecond_FollowsTheOriginsExponent()
    {
        Assert.Equal(80, BattlespireSkySheet.DriftPerSecond(51_200, 100));
        Assert.Equal(40, BattlespireSkySheet.DriftPerSecond(66_800, 100));
        Assert.Equal(40, BattlespireSkySheet.DriftPerSecond(100_000, 100));
        Assert.Equal(20, BattlespireSkySheet.DriftPerSecond(175_000, 100));
        Assert.Equal(40 * 100 / 150.0, BattlespireSkySheet.DriftPerSecond(66_800, 150), 10);
        Assert.Equal("528 above the eye (600 above the feet)", BattlespireSkySheet.DescribeHeight(-600));
        Assert.Equal("328 above the eye (400 above the feet)", BattlespireSkySheet.DescribeHeight(-400));
    }
}
