using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Atmosphere;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Water;

/// <summary>
///     The clouds the 2D map's Fallout 3 and New Vegas water mirrors (owner decision of December 22): the lit weather's own
///     sheets, tints and order over the zenith, fading to their average as the map zooms out.
/// </summary>
public sealed class MapWaterCloudsTests
{
    private static readonly Vector3 Zenith = new(0.2f, 0.4f, 0.8f);

    [Fact]
    public void EachSheetIsBlendedInSourceOrderInItsOwnTint()
    {
        // Flat textures, so every point and zoom gives the same color: red at half cover, then green at a quarter.
        var weather = Weather((1, @"sky\one.dds", new WeatherRgba(255, 0, 0, 0)),
            (3, @"sky\three.dds", new WeatherRgba(0, 255, 0, 0)));
        var clouds = Create(weather, path => Flat(path.Contains("one", StringComparison.Ordinal) ? 128 : 64));

        var sky = Assert.IsType<MapWaterClouds>(clouds).Over(Zenith, 100f, 200f, Vector2.Zero, 4f, 1f);

        var expected = Vector3.Lerp(Vector3.Lerp(Zenith, Vector3.UnitX, 128 / 255f), Vector3.UnitY, 64 / 255f);
        Assert.True((expected - sky).Length() < 1e-4f, $"expected {expected}, got {sky}");
    }

    [Fact]
    public void ThePlaceholderAMissingTextureAndOtherGamesDrawNoSheet()
    {
        var white = new WeatherRgba(255, 255, 255, 0);
        Assert.Null(Create(Weather((0, @"sky\Alpha.dds", white)), _ => Flat(255)));
        Assert.Null(Create(Weather((0, @"sky\one.dds", white)), _ => null));
        Assert.Null(Create(null, _ => Flat(255)));
        Assert.Null(MapWaterClouds.TryCreate(BethesdaGame.Skyrim, Weather((0, @"sky\one.dds", white)), 12f,
            AtmosphereState.ClimateTiming.Default, _ => Flat(255)));
    }

    [Fact]
    public void ZoomedOutThePatternIsItsAverageEverywhere()
    {
        var clouds = Assert.IsType<MapWaterClouds>(Create(
            Weather((0, @"sky\one.dds", new WeatherRgba(255, 255, 255, 0))), _ => HalfCovered()));

        // Half the sheet is covered: close in, points differ; at strength 0 none does.
        var near = Enumerable.Range(0, 16).Select(i => clouds.Over(Zenith, i * 3584f, 0f, Vector2.Zero, 1f, 1f)).ToList();
        Assert.True(near.Max(static c => c.X) - near.Min(static c => c.X) > 0.3f);
        var average = Vector3.Lerp(Zenith, Vector3.One, 128 / 255f);
        foreach (var x in new[] { 0f, 14336f, 40000f })
        {
            var flat = clouds.Over(Zenith, x, 0f, Vector2.Zero, 1f, 0f);
            Assert.True((average - flat).Length() < 5e-3f, $"expected {average}, got {flat}");
        }

        // A ripple's slope moves what is mirrored.
        Assert.NotEqual(clouds.Over(Zenith, 28672f, 0f, Vector2.Zero, 1f, 1f),
            clouds.Over(Zenith, 28672f, 0f, new Vector2(0.5f, 0f), 1f, 1f));
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(6f, 0f)]
    [InlineData(10f, 0.52f)]
    [InlineData(16f, 1f)]
    [InlineData(1056f, 1f)]
    public void TheCloudsFadeInBetweenSixAndSixteenPixelsACell(float pixelsPerCell, float strength)
    {
        Assert.Equal(strength, MapWaterClouds.StrengthAt(pixelsPerCell), 0.01f);
    }

    [Fact]
    public void TheMapsWaterMirrorsTheClouds_AndTheOpaqueHeightmapOnlyTheirAverage()
    {
        var (cache, _) = MapWaterLookTests.FalloutWorld();
        var cell = MapWaterLookTests.TerrainCell(3, 0, static (_, _) => -5000f);
        // No sun: its glint, straight overhead here, would clip every pixel to white.
        var sky = new ZenithSky(Vector3.UnitZ, Vector3.One, 0f, new Vector3(0.2f), Zenith, true, true);
        var clouds = Create(Weather((0, @"sky\one.dds", new WeatherRgba(255, 255, 255, 0))), _ => HalfCovered());

        byte[] Tile(MapWaterClouds? mirrored, bool opaque, float? strength = null) => Assert.IsType<byte[]>(
            MapWaterLook.Create(BethesdaGame.FalloutNewVegas, sky, opaque: opaque, clouds: mirrored)
                .BuildCellTile(cell, cache, null, 33, strength));

        var bare = Tile(null, false);
        var clouded = Tile(clouds, false);
        Assert.NotEqual(bare, clouded);
        Assert.True(Colors(clouded) > 1);
        Assert.Equal(1, Colors(Tile(clouds, false, 0f)));
        var opaqueTile = Tile(clouds, true, 1f);
        Assert.Equal(1, Colors(opaqueTile));
        Assert.Equal(255, opaqueTile[3]);
    }

    private static int Colors(byte[] tile)
    {
        return Enumerable.Range(0, tile.Length / 4).Select(i => BitConverter.ToUInt32(tile, i * 4)).Distinct().Count();
    }

    private static MapWaterClouds? Create(WeatherRecord? weather, Func<string, DecodedTexture?> load)
    {
        return MapWaterClouds.TryCreate(BethesdaGame.FalloutNewVegas, weather, 12f,
            AtmosphereState.ClimateTiming.Default, load);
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

    private static DecodedTexture Flat(int alpha)
    {
        return Texture((_, _) => (byte)alpha);
    }

    private static DecodedTexture HalfCovered()
    {
        return Texture(static (x, _) => x < 8 ? (byte)0 : (byte)255);
    }

    private static DecodedTexture Texture(Func<int, int, byte> alpha)
    {
        const int size = 16;
        var pixels = new byte[size * size * 4];
        for (var i = 0; i < size * size; i++)
        {
            pixels[i * 4] = pixels[i * 4 + 1] = pixels[i * 4 + 2] = 255;
            pixels[i * 4 + 3] = alpha(i % size, i / size);
        }

        return new DecodedTexture
        {
            MipLevels = [new DecodedTextureMipLevel { Pixels = pixels, Width = size, Height = size }]
        };
    }
}
