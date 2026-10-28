using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Core.Worlds.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Battlespire;

/// <summary>
///     The water plane's static rules (W-1, W-3, W-4, W-5 in docs/formats/battlespire-game-exe-sky-water-20261027.md) against
///     the design's vectors (design/out/d02_vectors.json), each beside the near miss it rejects.
/// </summary>
public sealed class BattlespireWaterPlaneTests
{
    /// <summary>
    ///     ⚑ The water is on when column 4's second letter is 'Y' (case-sensitive, 0x266A0) on a line other than 1, 2 and 7
    ///     (LoadMap's tail forces those off). ⛔ Near misses: a 'Y' on line 7 drawing water, and a case-folded 'y'.
    /// </summary>
    [Fact]
    public void IsOn_NeedsAnUpperCaseYOffLinesOneTwoAndSeven()
    {
        var table = BattlespireLevelTable.Parse(
            "a.bs6\tLv1\t1336\tNYF\txxxx\t555\t1024\r\n" +
            "b.bs6\tLv2\t1024\tNYF\tsky1.bsi\t555\t4000\r\n" +
            "c.bs6\tLv3\t1336\tNYF\tl2sky.bsi\t555\t4000\r\n" +
            "d.bs6\tLv4\t1336\tNNF\txxxx\t555\t3500\r\n" +
            "e.bs6\tLv5\t2000\tNyC\tl5sky.bsi\t444\t31000\r\n" +
            "f.bs6\tLv6\t1336\tNYF\tl6sky.bsi\t555\t3500\r\n" +
            "g.bs6\tLv7\t3500\tNYC\tsky1.bsi\t444\t31000\r\n");
        var rows = table.Rows;

        Assert.Equal([false, false, true, false, false, true, false],
            rows.Select(BattlespireWaterPlane.IsOn).ToArray());
    }

    /// <summary>
    ///     ⚑ The water level is the main level's WATR when the line turns the water on, else 10,000; a 'Y' line over a level
    ///     holding no WATR keeps 10,000 (Assumed, O-W1). ⛔ Near miss: a missing WATR taken as 0, which would put water at y 0.
    /// </summary>
    [Fact]
    public void Level_IsTheWatrWhenOn()
    {
        // The Lv3 label does not set the table's one-based line number.
        var row = BattlespireLevelTable.Parse("c.bs6\tLv3\t1336\tNYF\tl2sky.bsi\t555\t4000\r\n").Rows[0]
            with { Line = 3 };
        var off = BattlespireLevelTable.Parse("c.bs6\tLv3\t1336\tNNF\tl2sky.bsi\t555\t4000\r\n").Rows[0]
            with { Line = 3 };

        Assert.Equal(303, BattlespireWaterPlane.Level(row, Level(303)));
        Assert.Equal(0, BattlespireWaterPlane.Level(row, Level(0)));
        Assert.Equal(BattlespireWaterPlane.NoWater, BattlespireWaterPlane.Level(row, Level(null)));
        Assert.Equal(BattlespireWaterPlane.NoWater, BattlespireWaterPlane.Level(off, Level(303)));
        Assert.Equal(0, Level(null).Water);
    }

    /// <summary>
    ///     ⚑ The frame is (clock / 142) mod 8 (d02): clock 141 frame 0, 142 frame 1, 1135 frame 7, 1136 frame 0; the render
    ///     clock is taken mod 100,000 first, so counter frame 2,008 (100,400 ms) shows frame 2 where the raw clock would
    ///     show 3. ⛔ Near misses: clock / 100 (141 gives 1) and the raw clock.
    /// </summary>
    [Fact]
    public void Frame_IsTheClockOverThePeriod_ModTheFrames()
    {
        Assert.Equal(0, BattlespireWaterPlane.Frame(141, 142, 8));
        Assert.Equal(1, BattlespireWaterPlane.Frame(142, 142, 8));
        Assert.Equal(7, BattlespireWaterPlane.Frame(1135, 142, 8));
        Assert.Equal(0, BattlespireWaterPlane.Frame(1136, 142, 8));
        Assert.NotEqual(BattlespireWaterPlane.Frame(141, 100, 8), BattlespireWaterPlane.Frame(141, 142, 8));
        Assert.Equal(400, BattlespireEnvironmentClock.RenderClock(2008));
        Assert.Equal(2, BattlespireWaterPlane.Frame(BattlespireEnvironmentClock.RenderClock(2008), 142, 8));
        Assert.Equal(3, (100_400 / 142) % 8);
    }

    /// <summary>
    ///     ⚑ The water texel wraps mod 128 (d02's water ray Q (97.2, 324, -64.8), far 1336: u 0, v 79), and the tint level is
    ///     texel / 2 (texel 22, WATER2's commonest, is level 11). ⛔ Near misses: mod 256 (u 128) and the texel itself as the
    ///     level (22).
    /// </summary>
    [Fact]
    public void Texel_WrapsMod128_AndTheTintLevelIsHalfTheTexel()
    {
        var origin = BattlespireSkySheet.Origin(BattlespireSkySheet.Size(1336), 0);

        Assert.Equal(0, BattlespireSkySheet.Texel(97.2 + -64.8, origin, BattlespireWaterPlane.TexelMask));
        Assert.Equal(79, BattlespireSkySheet.Texel(-64.8 - 97.2, origin, BattlespireWaterPlane.TexelMask));
        Assert.Equal(128, BattlespireSkySheet.Texel(97.2 + -64.8, origin, 0xFF));
        Assert.Equal(11, BattlespireWaterPlane.TintLevel(22));
        Assert.NotEqual(22, BattlespireWaterPlane.TintLevel(22));
        Assert.Equal(63, BattlespireWaterPlane.MaximumTexel);
    }

    private static Bs6File Level(int? water)
    {
        var builder = new Bs6TestLevelBuilder { Water = water };
        builder.AddMesh("block");
        builder.AddObject(1, 0, (0, 0, 0), (0, 0, 0));
        return Bs6File.Parse(builder.Build(), "LEVEL.BS6");
    }
}
