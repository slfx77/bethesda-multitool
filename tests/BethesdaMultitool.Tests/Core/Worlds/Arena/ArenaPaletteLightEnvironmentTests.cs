using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The exterior light states the Arena world view takes from its sky (palette light adoption 7.2), over the sky tests'
///     synthetic files and tables (<see cref="ArenaSkyTestData" />, whose light ramp is the retail one). The expected
///     values are restated from docs/formats/arena-light-and-walk-20261010.md section 1.7: n = 10, 9, 8, 7, 6, 5, 4, 4, 3,
///     3, 2, 2, 1, 1, 0, 0 by step; C8E7 = n + max(n / 2 - 1, 0); C8E9 = max(C8E7 - 1, 0); night 14 / 13 with the water
///     through row 10.
/// </summary>
public sealed class ArenaPaletteLightEnvironmentTests
{
    /// <summary>The documented ramp, one row per dawn or dusk step.</summary>
    private static readonly int[] Ramp = [10, 9, 8, 7, 6, 5, 4, 4, 3, 3, 2, 2, 1, 1, 0, 0];

    /// <summary>The documented C8E7 per step.</summary>
    private static readonly int[] Thresholds = [14, 12, 11, 9, 8, 6, 5, 5, 3, 3, 2, 2, 1, 1, 0, 0];

    /// <summary>
    ///     Each of the 16 dawn and dusk steps takes the ramp's n, C8E7 and C8E9 and lights the water through row n. ⛔ Near
    ///     miss: the ramp one step late (step s reading n of step s + 1), the sky lane's D3 near miss: the moment of the
    ///     clock one step on is a different row from step 0's, so reading it at step 0 fails.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DawnAndDusk_FollowTheRamp(bool dawn)
    {
        for (var step = 0; step < Ramp.Length; step++)
        {
            var moment = ArenaPaletteLightEnvironment.Moment(Sky(dawn ? 0x100 + step : 0x300 - step, 0, false));

            Assert.True(moment.Shaded);
            Assert.Equal(Thresholds[step], moment.Threshold);
            Assert.Equal(Math.Max(Thresholds[step] - 1, 0), moment.Unlit);
            Assert.Equal(Ramp[step], moment.WaterRow);
            Assert.True(moment.LampsLit);
            Assert.Equal(2, moment.InnerPenalty);
            Assert.Equal((dawn ? "dawn-" : "dusk-") + step, moment.StateId);
        }

        var first = ArenaPaletteLightEnvironment.Moment(Sky(dawn ? 0x100 : 0x300, 0, false));
        var late = ArenaPaletteLightEnvironment.Moment(Sky(dawn ? 0x101 : 0x2FF, 0, false));
        Assert.NotEqual(late.WaterRow, first.WaterRow);
        Assert.NotEqual(late.Threshold, first.Threshold);
    }

    /// <summary>
    ///     Night is NORMAL.LGT at 14 / 13 with the lamps lit and the water through row 10; full day without fog is raw with
    ///     the sky's black window; fog by day is FOG.LGT with the 640 light and no level light. The palette entries are
    ///     the sky renderer's (⛔ near miss: PAL.COL's own entry 0x71).
    /// </summary>
    [Fact]
    public void NightClearDayAndFog_TakeTheirStates()
    {
        var nightSky = Sky(42, 0, false);
        var night = ArenaPaletteLightEnvironment.Moment(nightSky);
        Assert.Equal("night", night.StateId);
        Assert.Equal((14, 13), (night.Threshold, night.Unlit));
        Assert.Equal(10, night.WaterRow);
        Assert.True(night.LevelLights);
        Assert.True(night.LampsLit);
        Assert.True(night.FlatTableRebuilt);
        Assert.Equal(Unpack(nightSky.Colors[0x71]), night.PaletteOverrides[0x71]);

        var noonSky = Sky(0x200, 0, false);
        var noon = ArenaPaletteLightEnvironment.Moment(noonSky);
        Assert.Equal("clear-day", noon.StateId);
        Assert.False(noon.Shaded);
        Assert.Null(noon.WaterRow);
        Assert.Equal(new ScenePaletteEntry(0, 0, 0, 255), noon.PaletteOverrides[0x71]);
        for (var entry = 1; entry <= 8; entry++)
        {
            Assert.Equal(Unpack(noonSky.Colors[entry]), noon.PaletteOverrides[entry]);
        }

        Assert.Equal(9, noon.PaletteOverrides.Count);
        var palCol = ArenaSkyTestData.Files["PAL.COL"];
        Assert.NotEqual(new ScenePaletteEntry(palCol[8 + 3 * 0x71], palCol[9 + 3 * 0x71], palCol[10 + 3 * 0x71], 255),
            noon.PaletteOverrides[0x71]);

        var fog = ArenaPaletteLightEnvironment.Moment(Sky(0x200, 1, true));
        Assert.Equal("fog-day", fog.StateId);
        Assert.True(fog.Fog);
        Assert.Equal(640, fog.WallPlayerRadius);
        Assert.Equal(640, fog.FloorPlayerRadius);
        Assert.False(fog.LevelLights);
        Assert.Null(fog.WaterRow);
    }

    /// <summary>The sky renderer at a clock word, over the synthetic set (latitude word 87, climate 1).</summary>
    private static ArenaSkyRenderer Sky(int ccfe, byte weather, bool fog)
    {
        var minute = 0;
        while (ArenaSkyRules.Ccfe((uint)minute) != ccfe)
        {
            minute++;
        }

        var minutes = ArenaSkyRules.NewGameMinutes - 720 + (uint)minute;
        return ArenaSkyTestData.Renderer(new ArenaSkyState(minutes, weather, fog, 87, 1, 0, 40, 40, 0x6A09E667));
    }

    private static ScenePaletteEntry Unpack(uint color)
    {
        return new ScenePaletteEntry((byte)(color & 0xFF), (byte)((color >> 8) & 0xFF), (byte)((color >> 16) & 0xFF),
            255);
    }
}
