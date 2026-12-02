using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData.Water;
using Xunit;

namespace BethesdaMultitool.Tests.Core.WorldData.Water;

/// <summary>
///     Pins <see cref="ZenithWater" /> to hand-computed values of BMT's 3D water shaders evaluated straight down
///     (V = N = R = +Z, slant column = vertical column = d). Colours: Shallow (51, 102, 153), Deep (0, 51, 102),
///     Reflection (102, 102, 102) over 255; sky zenith (0.3, 0.5, 0.9); sun colour (1, 0.9, 0.8).
/// </summary>
public sealed class ZenithWaterTests
{
    private const float Tolerance = 1e-5f;

    private static readonly Vector3 SkyZenith = new(0.3f, 0.5f, 0.9f);
    private static readonly Vector3 SunColor = new(1f, 0.9f, 0.8f);

    [Fact]
    public void FalloutClassic_FollowsTheWater000LanesAtEachDepth()
    {
        // NVCleanWater surface (WaterSurfaceParams.Default): F0 .025, Reflectivity .5, FogNear -80, FogFar 850,
        // DepthFalloff 0..0.01, AboveWaterFogAmount .75. water_fnv.frag.hlsl:108 fogFar, :149-159 lanes and feather,
        // :242-244 body x saturate(Lb.z) with Lb = normalize(x, 4y, z) = 0.316228 for the sun (0, .6, .8),
        // :271-274 reflection, :280-281 Fe = F0 x lane, :301-302 fog weight, :342-343 composite.
        var water = Water(WaterSurfaceParams.Default);
        var sky = Sky(new Vector3(0f, 0.6f, 0.8f));

        var at425 = ZenithWater.FalloutClassic(425f, water, sky);
        AssertClose(new Vector3(0.0170926503f, 0.0437779459f, 0.0717132415f), at425.Premultiplied);
        AssertClose(new Vector3(0.5853326613f), at425.GroundTransmission);

        var at8 = ZenithWater.FalloutClassic(8.5f, water, sky);
        AssertClose(new Vector3(0.0045551426f, 0.0090929102f, 0.0136556778f), at8.Premultiplied);
        AssertClose(new Vector3(0.928396875f), at8.GroundTransmission);

        // At the waterline the feather and the Fresnel lane are both zero: no water.
        var atShore = ZenithWater.FalloutClassic(0f, water, sky);
        AssertClose(Vector3.Zero, atShore.Premultiplied);
        AssertClose(Vector3.One, atShore.GroundTransmission);

        // No ground under the water (far plane): every lane saturates, alpha 1 - .975 x .25.
        var open = ZenithWater.FalloutClassic(float.PositiveInfinity, water, sky);
        AssertClose(new Vector3(0.0087500024f, 0.0574983129f, 0.1087466235f), open.Premultiplied);
        AssertClose(new Vector3(0.24375f), open.GroundTransmission);
    }

    [Fact]
    public void FalloutClassic_ScalesTheSkyReflectionByTheWatrHdrMultiplier()
    {
        // DNAM@160 ReflectionHDRMult reaches the surface through WaterAppearance; WATER000 multiplies the
        // reflection by max(0.1 x 20, 1) = 2 (water_fnv.frag.hlsl:253-261).
        var props = new Dictionary<string, object?>
        {
            ["ShallowColor"] = 0x996633u,
            ["DeepColor"] = 0x663300u,
            ["ReflectionColor"] = 0x666666u,
            ["ReflectionHDRMult"] = 20f
        };
        var water = WaterAppearance.FromVisualProperties(props, null);
        Assert.NotNull(water);
        Assert.Equal(20f, water.Surface.ReflectionHdrMult);

        var open = ZenithWater.FalloutClassic(float.PositiveInfinity, water, Sky(new Vector3(0f, 0.6f, 0.8f)));
        AssertClose(new Vector3(0.0175000024f, 0.0687483129f, 0.1249966235f), open.Premultiplied);
    }

    [Fact]
    public void FalloutClassic_DegenerateFogRangeFallsBackToTheAnamOpacity()
    {
        // FogNear = FogFar (interior waters): W = saturate(depthT x ANAM) (water_fnv.frag.hlsl:312-315).
        var surface = WaterSurfaceParams.Default with { FogNear = 1000f, FogFar = 1000f, Opacity = 0.85f };
        var pixel = ZenithWater.FalloutClassic(500f, Water(surface), Sky(new Vector3(0f, 0.6f, 0.8f)));
        AssertClose(new Vector3(0.0309408527f, 0.0852770113f, 0.1408619211f), pixel.Premultiplied);
        AssertClose(new Vector3(0.1481268731f), pixel.GroundTransmission);
    }

    [Fact]
    public void Skyrim_WithOpticsUsesTheUnlitBodyAndTheRecoveredFogWeight()
    {
        // Optics: near 0, far 1000, amount .5 (power 2), DepthControl all 1 (water_skyrim_optics.hlsli:19-37).
        // F0 .1, Reflectivity .5, Specular Power 10, FogNear 0 and FogFar 1000 (DNAM@32/@36, as the optics).
        var surface = WaterSurfaceParams.Default with
        {
            FresnelAmount = 0.1f, ReflectivityAmount = 0.5f, Shininess = 10f, FogNear = 0f, FogFar = 1000f
        };
        var water = Water(surface) with { SkyrimOptics = new SkyrimWaterOptics(0f, 1000f, 0.5f, (1f, 1f, 1f, 1f)) };
        var sky = Sky(new Vector3(0f, 0.6f, 0.8f));

        // d 250: fraction .25, W = 1 - .75^2, Fe = .1 x .25, specular .8^10 scaled by 1 + (.25 - 1).
        var at250 = ZenithWater.Skyrim(250f, water, sky);
        AssertClose(new Vector3(0.0995779212f, 0.1847060666f, 0.2723342120f), at250.Premultiplied);
        AssertClose(new Vector3(0.5484375f), at250.GroundTransmission);

        var atShore = ZenithWater.Skyrim(0f, water, sky);
        AssertClose(Vector3.Zero, atShore.Premultiplied);
        AssertClose(Vector3.One, atShore.GroundTransmission);

        var at1000 = ZenithWater.Skyrim(1000f, water, sky);
        AssertClose(new Vector3(0.1423741848f, 0.3216367663f, 0.5108993478f), at1000.Premultiplied);
        AssertClose(Vector3.Zero, at1000.GroundTransmission);
    }

    [Fact]
    public void Skyrim_WithoutOpticsRunsTheFalloutPathWithoutTheHdrMultiplier()
    {
        var water = Water(WaterSurfaceParams.Default);
        var sky = Sky(new Vector3(0f, 0.6f, 0.8f));
        Assert.Equal(ZenithWater.FalloutClassic(425f, water, sky), ZenithWater.Skyrim(425f, water, sky));
    }

    [Fact]
    public void Oblivion_ReflectiveWaterUnderASkyTakesTheWater007ArmAndTheShoreAlpha()
    {
        // F0 .1, Reflectivity .5, SunPower 50, ANAM 100; sun 15 degrees from zenith: cos(15)^50 = .176681.
        // color = lerp(Shallow, lerp(Reflection, zenith, .5), .1) + spec (water_oblivion.frag.hlsl:184, :225-230).
        // alpha = lerp(.25, max(1, F0), d/125) x (1 - s^3) (:197, :288-291).
        var surface = WaterSurfaceParams.Default with
        {
            FresnelAmount = 0.1f, ReflectivityAmount = 0.5f, SunPower = 50f, Opacity = 1f
        };
        var water = Water(surface);
        var sky = Sky(SunFifteenDegreesFromZenith());
        var color = new Vector3(0.3916806162f, 0.5640125545f, 0.7463444929f);

        var at20 = ZenithWater.Oblivion(20f, water, sky);
        AssertClose(Vector3.Zero, at20.Premultiplied);
        AssertClose(Vector3.One, at20.GroundTransmission);

        var at50 = ZenithWater.Oblivion(50f, water, sky);
        AssertClose(color * 0.5067055480f, at50.Premultiplied);
        AssertClose(new Vector3(1f - 0.5067055480f), at50.GroundTransmission);

        var at200 = ZenithWater.Oblivion(200f, water, sky);
        AssertClose(color, at200.Premultiplied);
        AssertClose(Vector3.Zero, at200.GroundTransmission);

        // TNAM DetailMap: lerp(color, detail, TextureBlend) straight down (:268).
        var detailed = ZenithWater.Oblivion(200f, Water(surface with { TextureBlend = 0.25f }), sky,
            new Vector3(1f, 0f, 0f));
        AssertClose(new Vector3(0.5437604621f, 0.4230094159f, 0.5597583697f), detailed.Premultiplied);
    }

    [Fact]
    public void Oblivion_WithoutASkyTakesTheRtFreeArm()
    {
        // color = saturate(body + F x Refl x lerp(body, Reflection, 1 - Refl) + spec) (water_oblivion.frag.hlsl:234-240).
        var surface = WaterSurfaceParams.Default with
        {
            FresnelAmount = 0.1f, ReflectivityAmount = 0.5f, SunPower = 50f, Opacity = 1f
        };
        var sky = Sky(SunFifteenDegreesFromZenith()) with { SkyEnabled = false };
        var pixel = ZenithWater.Oblivion(200f, Water(surface), sky);
        AssertClose(new Vector3(0.3916806162f, 0.5790125545f, 0.7663444929f), pixel.Premultiplied);
    }

    [Fact]
    public void Morrowind_ModulatesTheFrameByThePlaneLightAtWorldAlpha()
    {
        var sky = Sky(new Vector3(0f, 0.6f, 0.8f));
        var light = ZenithWater.MorrowindPlaneLight(sky);
        AssertClose(new Vector3(1f, 0.92f, 0.94f), light);

        var pixel = ZenithWater.Morrowind(new Vector3(0.5f, 0.6f, 0.7f), 1f, light, 0.75f);
        AssertClose(new Vector3(0.375f, 0.414f, 0.4935f), pixel.Premultiplied);
        AssertClose(new Vector3(0.25f), pixel.GroundTransmission);
        AssertClose(new Vector3(0.375f, 0.414f, 0.4935f) + new Vector3(0.25f), pixel.Over(Vector3.One));

        AssertClose(Vector3.One, ZenithWater.MorrowindPlaneLight(sky with { Lit = false }));
    }

    [Fact]
    public void UnlitViewsDrawNoSunSpecular()
    {
        var surface = WaterSurfaceParams.Default with
        {
            FresnelAmount = 0.1f, ReflectivityAmount = 0.5f, SunPower = 50f, Opacity = 1f
        };
        var sky = Sky(SunFifteenDegreesFromZenith()) with { Lit = false };
        var pixel = ZenithWater.Oblivion(200f, Water(surface), sky);
        AssertClose(new Vector3(0.215f, 0.405f, 0.605f), pixel.Premultiplied);
    }

    [Fact]
    public void Fallout4Fallout76AndStarfieldDrawNoWaterAndSayWhy()
    {
        foreach (var game in new[] { BethesdaGame.Fallout4, BethesdaGame.Fallout76, BethesdaGame.Starfield })
        {
            Assert.False(ZenithWater.IsRead(game));
            Assert.Contains("not been read", ZenithWater.NotReadReason(game), StringComparison.Ordinal);
            Assert.False(ZenithWater.TryForGame(game, 100f, Water(WaterSurfaceParams.Default), Sky(Vector3.UnitZ),
                out _));
        }

        foreach (var game in new[]
                 {
                     BethesdaGame.Morrowind, BethesdaGame.Oblivion, BethesdaGame.Fallout3,
                     BethesdaGame.FalloutNewVegas, BethesdaGame.Skyrim
                 })
        {
            Assert.True(ZenithWater.IsRead(game));
            Assert.Null(ZenithWater.NotReadReason(game));
        }

        Assert.False(ZenithWater.TryForGame(BethesdaGame.Morrowind, 0f, Water(WaterSurfaceParams.Default),
            Sky(Vector3.UnitZ), out _));
        Assert.True(ZenithWater.TryForGame(BethesdaGame.FalloutNewVegas, 425f, Water(WaterSurfaceParams.Default),
            Sky(new Vector3(0f, 0.6f, 0.8f)), out var viaGame));
        Assert.Equal(ZenithWater.FalloutClassic(425f, Water(WaterSurfaceParams.Default), Sky(new Vector3(0f, 0.6f, 0.8f))),
            viaGame);
    }

    private static WaterAppearance Water(WaterSurfaceParams surface)
    {
        return new WaterAppearance((51, 102, 153), (0, 51, 102), (102, 102, 102), null, surface);
    }

    private static ZenithSky Sky(Vector3 sunToLight)
    {
        return new ZenithSky(sunToLight, SunColor, 1f, new Vector3(0.2f, 0.2f, 0.3f), SkyZenith, true, true);
    }

    private static Vector3 SunFifteenDegreesFromZenith()
    {
        var radians = 15f * MathF.PI / 180f;
        return new Vector3(0f, MathF.Sin(radians), MathF.Cos(radians));
    }

    private static void AssertClose(Vector3 expected, Vector3 actual)
    {
        Assert.True(Vector3.Distance(expected, actual) <= Tolerance, $"expected {expected}, got {actual}");
    }
}
