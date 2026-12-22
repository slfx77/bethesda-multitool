using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Water;

/// <summary>
///     The 2D map's Fallout 3 and New Vegas ripples (owner report of December 21: the map's water "is not using its
///     texture"): water_noise.comp.hlsl's steps on the CPU, then the water shader's tilt of the normal. The noise is a step
///     from 0 to 1, whose Sobel slope is known by hand: 4 times the noise scale at the step, 0 elsewhere.
/// </summary>
public sealed class FalloutRippleMapTests
{
    private const float UvScale = 1024f; // 4 world units a texel

    private static readonly ZenithSky Noon = new(new Vector3(0f, 0.6f, 0.8f), new Vector3(1f, 0.9f, 0.8f), 1f,
        new Vector3(0.2f), new Vector3(0.3f, 0.5f, 0.9f), true, true);

    [Theory]
    [InlineData(2, false, -1f, 0f)] // layer 1 reads blue; rising toward +X: the normal leans to -X
    [InlineData(2, true, 0f, 1f)] // rising toward +V: the engine's second pair has the opposite sign
    public void AStepInTheNoiseGivesTheSobelSlopeWithTheEnginesSigns(int channel, bool alongV, float x, float y)
    {
        // Slope 4 * 0.25 = 1 at texels 127 and 128: normalize(-+1, 0, 1).
        var map = Assert.IsType<FalloutRippleMap>(FalloutRippleMap.TryCreate(Step(channel, alongV), Surface(0.25f)));

        var atStep = alongV ? map.PerturbationAt(2f, 128.5f * 4f, 0f) : map.PerturbationAt(128.5f * 4f, 2f, 0f);
        var away = alongV ? map.PerturbationAt(2f, 64.5f * 4f, 0f) : map.PerturbationAt(64.5f * 4f, 2f, 0f);

        const float half = 0.70710678f;
        AssertClose(new Vector3(x * half, y * half, half), atStep);
        AssertClose(Vector3.UnitZ, away);
        // The far edge wraps to the near one: the step back down leans the other way.
        var wrap = alongV ? map.PerturbationAt(2f, 2f, 0f) : map.PerturbationAt(2f, 2f, 0f);
        Assert.Equal(-Math.Sign(x + y), Math.Sign(alongV ? wrap.Y : wrap.X));
    }

    [Fact]
    public void LayerOneReadsBlueAlone()
    {
        // Near miss: layer 1 over red or green would ripple here.
        foreach (var other in new[] { 0, 1 })
        {
            var map = Assert.IsType<FalloutRippleMap>(FalloutRippleMap.TryCreate(Step(other, false), Surface(0.25f)));
            AssertClose(Vector3.UnitZ, map.PerturbationAt(128.5f * 4f, 2f, 0f));
        }
    }

    [Fact]
    public void FarOutTheRipplesAverageToFlatWater()
    {
        var map = Assert.IsType<FalloutRippleMap>(FalloutRippleMap.TryCreate(Step(2, false), Surface(0.25f)));

        Assert.Equal(0f, map.LevelFor(4f));
        Assert.Equal(5f, map.LevelFor(128f), 1e-3f);
        Assert.Equal(8f, map.LevelFor(1_000_000f));
        AssertClose(Vector3.UnitZ, map.PerturbationAt(128.5f * 4f, 2f, 8f));
        Assert.Null(FalloutRippleMap.TryCreate(null, Surface(0.25f)));
        Assert.Null(FalloutRippleMap.TryCreate(Step(2, false), Surface(0.25f) with { NormalsUvScale = 0f }));
    }

    [Fact]
    public void ARippleTiltsTheBodyLightTheFresnelAndTheGlints()
    {
        // Deep water, feather 1: N = normalize(ripple + Z). Toward the sun's side the body brightens, away it darkens.
        var water = new WaterAppearance((51, 102, 153), (0, 51, 102), (102, 102, 102), null,
            Surface(1f) with { FresnelAmount = 0.02f, ReflectivityAmount = 0f, Shininess = 400f });
        var flat = ZenithWater.FalloutClassic(5000f, water, Noon);

        Assert.Equal(flat, ZenithWater.FalloutClassic(5000f, water, Noon, Vector3.UnitZ));
        var toward = ZenithWater.FalloutClassic(5000f, water, Noon, new Vector3(0f, 0.4f, 0.9f));
        var away = ZenithWater.FalloutClassic(5000f, water, Noon, new Vector3(0f, -0.4f, 0.9f));
        Assert.True(toward.Premultiplied.Z > flat.Premultiplied.Z);
        Assert.True(away.Premultiplied.Z < flat.Premultiplied.Z);
        // The reflected ray meets the sun, 36.87 degrees off the zenith, on a slope of half that: tan(18.43) = 1/3.
        var glint = ZenithWater.FalloutClassic(5000f, water, Noon, new Vector3(0f, 0.6f, 0.8f));
        Assert.True(glint.Premultiplied.X > 1f);
        // No water column, no ripple: the feather is 0 at the shore.
        Assert.Equal(ZenithWater.FalloutClassic(0f, water, Noon),
            ZenithWater.FalloutClassic(0f, water, Noon, new Vector3(0.5f, 0.5f, 0.7f)));
    }

    [Fact]
    public void TheMapsTileShadesEachSampleWithTheRippleAtItsWorldPoint()
    {
        // Cell (3, 0) of 4096 units is four 1024-unit tiles in, so world and local points share their ripple only when
        // the cell's own origin is added; at 1056 pixels a cell a pixel is under one texel: level 0.
        var (cache, appearance) = MapWaterLookTests.FalloutWorld();
        var cell = MapWaterLookTests.TerrainCell(3, 0, static (_, _) => -5000f);
        var noise = Step(2, false);
        var asked = new List<string>();
        var look = MapWaterLook.Create(BethesdaGame.FalloutNewVegas, Noon, loadTexture: path =>
        {
            asked.Add(path);
            return noise;
        });

        var tile = Assert.IsType<byte[]>(look.BuildCellTile(cell, cache, null, 264));

        var map = Assert.IsType<FalloutRippleMap>(FalloutRippleMap.TryCreate(noise, appearance.Surface));
        Assert.Equal(appearance.NoiseTexture, Assert.Single(asked));
        var units = 4096f / 264f;
        for (var px = 0; px < 264; px += 7)
        {
            var expected = ZenithWater.FalloutClassic(5000f, appearance, Noon,
                map.PerturbationAt(3 * 4096f + (px + 0.5f) * units, 4096f - 100.5f * units, map.LevelFor(units)));
            MapWaterLookTests.AssertPixel(expected, tile, (100 * 264 + px) * 4);
        }
    }

    private static DecodedTexture Step(int channel, bool alongV)
    {
        const int size = 256;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                pixels[(y * size + x) * 4 + channel] = (alongV ? y : x) >= size / 2 ? (byte)255 : (byte)0;
            }
        }

        return new DecodedTexture
        {
            MipLevels = [new DecodedTextureMipLevel { Pixels = pixels, Width = size, Height = size }]
        };
    }

    private static WaterSurfaceParams Surface(float noiseScale)
    {
        return WaterSurfaceParams.Default with
        {
            NormalsUvScale = UvScale,
            NoiseScale = noiseScale,
            Layer1 = new WaterNoiseLayer(0f, 0f, 0f, 1f),
            Layer2 = default,
            Layer3 = default
        };
    }

    // Within one step of the stored bytes (1/127.5 after the unpacking).
    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True((expected - actual).Length() < 0.012f, $"expected {expected}, got {actual}");
    }
}
