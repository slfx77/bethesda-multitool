using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Atmosphere;

public sealed class WeatherCloudMotionTests
{
    [Fact]
    public void Resolve_SemanticAuthoredZero_RemainsStill()
    {
        var weather = new WeatherRecord
        {
            CloudSpeedsX = [0.75f],
            CloudSpeedsY = [-0.5f]
        };
        var layer = new WeatherCloudLayer { SourceIndex = 0, SpeedU = 0f, SpeedV = 0f };

        Assert.Equal(Vector2.Zero, WeatherCloudMotion.Resolve(weather, layer, 0));
    }

    [Fact]
    public void Resolve_SemanticSparseLayer_IsAuthoritativeWhenLegacyArraysDisagree()
    {
        var weather = new WeatherRecord
        {
            CloudSpeedsX = [1f],
            CloudSpeedsY = [1f]
        };
        var layer = new WeatherCloudLayer
        {
            SourceIndex = 15,
            SpeedU = 15f / 127f,
            SpeedV = -13f / 127f
        };

        var resolved = WeatherCloudMotion.Resolve(weather, layer, 15);

        Assert.Equal(15f / 127f * 0.01f, resolved.X, 7);
        Assert.Equal(-13f / 127f * 0.01f, resolved.Y, 7);
    }

    [Fact]
    public void Resolve_ComposesWithSparseWeatherLayerLookup()
    {
        var weather = new WeatherRecord
        {
            CloudLayers =
            [
                new WeatherCloudLayer { SourceIndex = 0, SpeedU = 1f, SpeedV = 1f },
                new WeatherCloudLayer { SourceIndex = 19, SpeedU = 0.25f, SpeedV = -0.5f }
            ]
        };

        var layer = weather.FindCloudLayerBySourceIndex(19);
        var resolved = WeatherCloudMotion.Resolve(weather, layer, 19);

        Assert.NotNull(layer);
        Assert.Equal(0.0025f, resolved.X, 7);
        Assert.Equal(-0.005f, resolved.Y, 7);
    }

    [Fact]
    public void Resolve_TexturedLayerWithNoSpeed_RemainsStill()
    {
        var layer = new WeatherCloudLayer
        {
            SourceIndex = 15,
            Texture = @"textures\sky\clouds.dds"
        };

        Assert.Equal(Vector2.Zero, WeatherCloudMotion.Resolve(new WeatherRecord(), layer, 15));
    }

    [Fact]
    public void Resolve_LegacyProjection_UsesBothAuthoredAxesAtRecoveredScale()
    {
        var weather = new WeatherRecord
        {
            CloudSpeedsX = [0f, 0.5f],
            CloudSpeedsY = [0f, -0.25f]
        };

        var resolved = WeatherCloudMotion.Resolve(weather, null, 1);

        Assert.Equal(0.005f, resolved.X, 6);
        Assert.Equal(-0.0025f, resolved.Y, 6);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion)]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Resolve_LegacyScalarUsesUnsignedSpeedAndAuthoredWind(BethesdaGame game)
    {
        // FNV MemDebug Clouds::Update: (ONAM byte / 255) * fWeatherCloudSpeedMax(.1)
        // * Sky.fWindSpeed * dt. Byte 51 is exactly .2 for both speed and wind.
        var weather = new WeatherRecord
        {
            Data = new WeatherData { WindSpeed = 51 },
            CloudLayers =
            [
                new WeatherCloudLayer
                {
                    SourceIndex = 0,
                    SpeedU = 51f / 255f
                }
            ]
        };

        var resolved = WeatherCloudMotion.Resolve(
            weather, weather.CloudLayers[0], 0, game);

        Assert.Equal(0.004f, resolved.X, 7);
        Assert.Equal(0f, resolved.Y);
    }

    [Fact]
    public void Resolve_FnvEmptyOnamUsesRetailByte33DefaultForExistingCloudSource()
    {
        var weather = new WeatherRecord
        {
            Data = new WeatherData { WindSpeed = 255 },
            CloudLayers =
            [
                new WeatherCloudLayer
                {
                    SourceIndex = 3,
                    Texture = @"sky\clouds.dds"
                }
            ]
        };

        var resolved = WeatherCloudMotion.Resolve(
            weather,
            weather.CloudLayers[0],
            3,
            BethesdaGame.FalloutNewVegas);

        // Retail PC TESWeather::GetCloudSpeed initializes its byte accumulator to 0x33 when
        // the weather has no ONAM array: (51 / 255) * fWeatherCloudSpeedMax(.1) * full wind.
        Assert.Equal(0.02f, resolved.X, 7);
        Assert.Equal(0f, resolved.Y);
    }

    [Fact]
    public void Resolve_FnvNonEmptyOnamOutOfRangeReusesSlotZeroInsteadOfByte33Default()
    {
        var weather = new WeatherRecord
        {
            Data = new WeatherData { WindSpeed = 255 },
            CloudSpeedsX = [102f / 255f],
            CloudLayers =
            [
                new WeatherCloudLayer
                {
                    SourceIndex = 3,
                    Texture = @"sky\clouds.dds"
                }
            ]
        };

        var resolved = WeatherCloudMotion.Resolve(
            weather,
            weather.CloudLayers[0],
            3,
            BethesdaGame.FalloutNewVegas);

        // Retail bounds handling selects ONAM[0] when count > 0 and index >= count.
        Assert.Equal(0.04f, resolved.X, 7);
        Assert.NotEqual(0.02f, resolved.X);
    }

    /// <summary>
    ///     Oblivion's Clear (0x38EEE: wind 25, DATA bytes 42 and 19) as the parser now shapes it: layer 0 (DNAM) SpeedV
    ///     19/255, layer 1 (CNAM) SpeedV 42/255. Clouds::Update scrolls V by wind/255 x dt x byte/255 x 0.1, so one 60 s
    ///     step gives 0.0438293 and 0.0968858, the verifier's emulated values (OB-SKYHDR C16-C18). Near misses: a
    ///     per-frame step at 60 fps (x60), a game-minute base (half), the U axis.
    /// </summary>
    [Fact]
    public void Resolve_Tes4ClearScrollsVAtEngineRate()
    {
        var weather = new WeatherRecord
        {
            Data = new WeatherData { WindSpeed = 25, CloudSpeedLower = 42, CloudSpeedUpper = 19 },
            CloudSpeedsY = [19f / 255f, 42f / 255f],
            CloudLayers =
            [
                new WeatherCloudLayer { SourceIndex = 0, SpeedV = 19f / 255f },
                new WeatherCloudLayer { SourceIndex = 1, SpeedV = 42f / 255f }
            ]
        };

        var upper = WeatherCloudMotion.Resolve(weather, weather.CloudLayers[0], 0, BethesdaGame.Oblivion);
        var lower = WeatherCloudMotion.Resolve(weather, weather.CloudLayers[1], 1, BethesdaGame.Oblivion);
        var upperOffset = WeatherCloudTransitionResolver.OffsetAtTime(upper, 60f);
        var lowerOffset = WeatherCloudTransitionResolver.OffsetAtTime(lower, 60f);

        Assert.Equal(0f, upper.X);
        Assert.Equal(0f, lower.X);
        Assert.Equal(0f, upperOffset.X);
        Assert.Equal(0f, lowerOffset.X);
        Assert.InRange(upperOffset.Y, 0.0438293f - 2e-6f, 0.0438293f + 2e-6f);
        Assert.InRange(lowerOffset.Y, 0.0968858f - 2e-6f, 0.0968858f + 2e-6f);
        // Near misses: x60 (per frame at 60 fps) wraps far from it, and a game-minute base halves it.
        Assert.True(MathF.Abs(upperOffset.Y - WeatherCloudTransitionResolver.OffsetAtTime(upper * 60f, 60f).Y) > 1e-3f);
        Assert.True(MathF.Abs(lowerOffset.Y - (0.0968858f / 2f)) > 1e-3f);
    }

    [Fact]
    public void Resolve_MissingWeatherOrOutOfRangeLayer_RemainsStill()
    {
        Assert.Equal(Vector2.Zero, WeatherCloudMotion.Resolve(null, null, 0));
        Assert.Equal(Vector2.Zero, WeatherCloudMotion.Resolve(new WeatherRecord(), null, 4));
        Assert.Equal(Vector2.Zero, WeatherCloudMotion.Resolve(new WeatherRecord(), null, -1));
    }
}