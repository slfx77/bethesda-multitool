using BethesdaMultitool.Core.Formats.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     GAME.EXE's slope-0 haze (H-1, H-2 in docs/formats/battlespire-game-exe-sky-water-20261027.md) against the design's
///     vectors (TestOutput/battlespire-sky-water-20261026/design/out/d02_vectors.json), each beside its near miss.
/// </summary>
public sealed class BattlespireHazeTests
{
    /// <summary>
    ///     ⚑ The level of a view depth: none at or before the start, 0 at or past the far distance, else
    ///     (trunc(k (start - z)) + 0xF80 &amp; 0xF80) &gt;&gt; 7, k = 3840 / (far - start). ⛔ Near misses: a rounded fog
    ///     (614.48 gives 24), a floored fog (24), and haze at z == start (31 instead of none).
    /// </summary>
    /// <param name="far">The far distance.</param>
    /// <param name="start">The start distance.</param>
    /// <param name="depth">The view depth.</param>
    /// <param name="expected">The level, or -1 for no haze.</param>
    [Theory]
    [InlineData(1024, 512, 512.0, -1)]
    [InlineData(1024, 512, 600.0, 25)]
    [InlineData(1024, 512, 614.48, 25)]
    [InlineData(1024, 512, 1023.9, 1)]
    [InlineData(1024, 512, 1024.0, 0)]
    [InlineData(1336, 824, 1000.0, 20)]
    [InlineData(2000, 8, 914.0, 17)]
    [InlineData(3500, 8, 3499.0, 1)]
    [InlineData(1024, 8, 528.0, 15)]
    [InlineData(1500, 988, 1200.0, 18)]
    public void Level_FollowsGameExesFog(int far, int start, double depth, int expected)
    {
        var level = BattlespireHaze.Level(depth, new BattlespireHazeInputs(555, far, start));

        Assert.Equal(expected < 0 ? (int?)null : expected, level);
    }

    /// <summary>The near misses of the 614.48 vector: a rounded and a floored fog both give level 24.</summary>
    [Fact]
    public void Level_TruncatesTowardZero_NotRoundsOrFloors()
    {
        var k = 3840.0 / 512;
        var product = k * (512 - 614.48);
        Assert.Equal(24, (((long)Math.Round(product) + 0xF80) & 0xF80) >> 7);
        Assert.Equal(24, (((long)Math.Floor(product) + 0xF80) & 0xF80) >> 7);
        Assert.Equal(25, BattlespireHaze.Level(614.48, new BattlespireHazeInputs(555, 1024, 512)));
    }

    /// <summary>
    ///     ⚑ The start: far - 512 without 'C', 8 with it (d02: 1336 NNF 824, 1024 NNF 512, 2000 NYC 8, 3500 NNC 8, 2000 CNF
    ///     1488); no haze is installed at start -1 or when start reaches far; under water HAZE.666, far 1024, start 8; a zone
    ///     far 1500 and start 988. The table's file name is HAZE. and three digits.
    /// </summary>
    [Fact]
    public void Inputs_StartAndInstall()
    {
        Assert.Equal(824, BattlespireHaze.Start(1336, nearStart: false));
        Assert.Equal(512, BattlespireHaze.Start(1024, nearStart: false));
        Assert.Equal(8, BattlespireHaze.Start(2000, nearStart: true));
        Assert.Equal(8, BattlespireHaze.Start(3500, nearStart: true));
        Assert.Equal(1488, BattlespireHaze.Start(2000, nearStart: false));
        Assert.False(new BattlespireHazeInputs(555, 511, BattlespireHaze.Start(511, false)).Installs);
        Assert.Null(BattlespireHaze.Level(400, new BattlespireHazeInputs(555, 511, -1)));
        Assert.False(new BattlespireHazeInputs(555, 1024, 1024).Installs);
        Assert.Null(BattlespireHaze.Level(2000, new BattlespireHazeInputs(555, 1024, 1024)));
        Assert.True(new BattlespireHazeInputs(555, 1024, 1023).Installs);
        Assert.Equal(new BattlespireHazeInputs(666, 1024, 8), BattlespireHaze.UnderWater);
        Assert.Equal((1500, 988), (BattlespireHaze.ZoneFar, BattlespireHaze.ZoneStart));
        Assert.Equal("HAZE.555", new BattlespireHazeInputs(555, 1336, 824).FileName);
        Assert.Equal("HAZE.007", new BattlespireHazeInputs(7, 1336, 824).FileName);
        Assert.Equal("HAZE.444 (far 2000, start 8)", new BattlespireHazeInputs(444, 2000, 8).Describe());
    }

    /// <summary>Apply leaves a color alone without haze and looks it up through the table at a level.</summary>
    [Fact]
    public void Apply_LooksTheColorUpAtTheLevel()
    {
        var bytes = new byte[BattlespireColorTables.Length];
        bytes[0x1000 + 5 * 128 + 3 * 4] = 0x60;
        var table = BattlespireColorTables.TryRead(bytes);

        Assert.NotNull(table);
        Assert.Equal((ushort)0x0063, BattlespireHaze.Apply(0x0063, null, table));
        Assert.Equal((ushort)0x0060, BattlespireHaze.Apply(0x0063, 5, table));
    }
}
