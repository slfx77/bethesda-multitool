using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Water;

/// <summary>The one rule by which the 2D map, its model overlay and the 3D export pick the clouds their water mirrors.</summary>
public sealed class WaterCloudSheetTests
{
    [Fact]
    public void SheetsComeInDrawingOrderWithTheirTintAndWithoutThePlaceholder()
    {
        var weather = Weather((3, @"sky\three.dds", new WeatherRgba(0, 255, 0, 0)),
            (0, @"sky\ALPHA.dds", new WeatherRgba(255, 255, 255, 0)), (1, @"sky\one.dds", new WeatherRgba(255, 0, 0, 0)));

        var sheets = WaterCloudSheet.Of(BethesdaGame.FalloutNewVegas, weather, 12f, AtmosphereState.ClimateTiming.Default);

        Assert.Equal([@"sky\one.dds", @"sky\three.dds"], sheets.Select(static s => s.Texture));
        Assert.Equal([Vector3.UnitX, Vector3.UnitY], sheets.Select(static s => s.Tint));
        Assert.Equal(0.37f, sheets[0].Shift, 1e-5f);
        Assert.Equal(1.11f, sheets[1].Shift, 1e-5f);
    }

    [Fact]
    public void AWeatherlessPlaceAndAnotherGameGiveNone()
    {
        var weather = Weather((0, @"sky\one.dds", new WeatherRgba(255, 255, 255, 0)));
        Assert.Empty(WaterCloudSheet.Of(BethesdaGame.FalloutNewVegas, null, 12f, AtmosphereState.ClimateTiming.Default));
        Assert.Empty(WaterCloudSheet.Of(BethesdaGame.Skyrim, weather, 12f, AtmosphereState.ClimateTiming.Default));
        Assert.Single(WaterCloudSheet.Of(BethesdaGame.Fallout3, weather, 12f, AtmosphereState.ClimateTiming.Default));
    }

    private static WeatherRecord Weather(params (int Index, string Texture, WeatherRgba Color)[] layers)
    {
        return new WeatherRecord
        {
            CloudLayers =
            [
                .. layers.Select(static l => new WeatherCloudLayer
                {
                    SourceIndex = l.Index, Texture = l.Texture,
                    Color = new WeatherColor(l.Color, l.Color, l.Color, l.Color)
                })
            ]
        };
    }
}
