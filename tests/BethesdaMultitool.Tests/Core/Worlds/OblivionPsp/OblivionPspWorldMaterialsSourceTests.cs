using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     The world materials and lights end to end through the Oblivion PSP world source, over the synthetic tree of
///     <see cref="OblivionPspWorldMaterialsTestData" />: the pack, the strict entry readers, the world reader, the texture
///     dictionary reader, the light entities, and the model document the scene draws, with its native rows.
/// </summary>
/// <remarks>
///     Expected colors are the GE bytes the rules give, sRGB-decoded by Python
///     (<c>TestOutput/oblivion-psp-materials-20261015/receipts/expected_colors.py</c>): Glow (255, 158, 94) becomes
///     (1, 0.341914, 0.111932); Dusk's lit corner 0.131379 becomes 0.0156009 and its unlit one 0.4 becomes 0.132868;
///     April (15, 23, 31) becomes (0.0047770, 0.0085681, 0.0137021); Quiet's unlit (100, 150, 200) becomes
///     (0.127438, 0.304987, 0.577580).
/// </remarks>
public sealed class OblivionPspWorldMaterialsSourceTests
{
    private static readonly string[] GlowImages = ["rock", "fringe", "fence", "deep"];

    private static readonly SceneAlphaMode[] GlowAlpha =
    [
        SceneAlphaMode.Opaque, SceneAlphaMode.Blend, SceneAlphaMode.Mask, SceneAlphaMode.Mask, SceneAlphaMode.Blend,
        SceneAlphaMode.Blend
    ];

    private static readonly int[] OneMip = [1];

    private static readonly bool[] LitThenUnlit = [true, false];

    /// <summary>
    ///     Glow: every material unlit with a white base color, its texture sampled by the BOUND raster's word (fringe's
    ///     material says 0x1106, its raster 0x1103: nearest within the nearest level), the mip-filtered rasters carrying
    ///     their GE levels (width 32: two) as authored mips, the alpha classes over those levels (fringe Blend from its
    ///     partial level 1, deep Mask because its partial level 2 is not sampled, fence Mask on level 0 alone), material
    ///     alpha 127 and prelit alpha 200 Blend; the lit vertex color the prelit color plus the ambient (30).
    /// </summary>
    [Fact]
    public async Task Glow_DrawsTheGeMaterials()
    {
        using var install = OblivionPspWorldMaterialsTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/glow", token);

        Assert.NotNull(model);
        Assert.Empty(model.Diagnostics);
        Assert.Equal(GlowImages, model.Images.Select(static image => image.Name));
        Assert.Equal(OneMip, model.Images.Where(static image => image.MipLevels.Count > 0)
            .Select(static image => image.MipLevels.Count).Distinct());
        Assert.Equal((16, 16), (model.Images[1].MipLevels[0].Width, model.Images[1].MipLevels[0].Height));
        Assert.Empty(model.Images[2].MipLevels);
        Assert.Single(model.Images[3].MipLevels);
        Assert.Equal(GlowAlpha, model.Materials.Select(static material => material.AlphaMode));
        Assert.All(model.Materials, static material =>
            Assert.True(material.Unlit && !material.DoubleSided && material.BaseColor == Vector4.One));
        Assert.Equal(Sampler(SceneTextureFilter.Linear, SceneTextureFilter.Linear), SamplerOf(model, 0));
        Assert.Equal(Sampler(SceneTextureFilter.NearestMipmapNearest, SceneTextureFilter.Nearest), SamplerOf(model, 1));
        Assert.Equal(Sampler(SceneTextureFilter.Linear, SceneTextureFilter.Linear), SamplerOf(model, 2));
        Assert.Equal(Sampler(SceneTextureFilter.LinearMipmapNearest, SceneTextureFilter.Linear), SamplerOf(model, 3));
        Assert.Equal(3, model.Samplers.Count);

        var primitives = Assert.Single(model.Meshes).Primitives;
        Assert.Equal(6, primitives.Count);
        var corner = primitives[0].Vertices[0].Color;
        Assert.Equal(1f, corner.X);
        Assert.Equal(0.341914f, corner.Y, 5);
        Assert.Equal(0.111932f, corner.Z, 5);
        Assert.Equal(1f, corner.W);
        Assert.Equal(127f / 255f, primitives[4].Vertices[0].Color.W, 6);
        Assert.Equal(OblivionPspWorldMaterialsTestData.FifthQuadAlpha / 255f, primitives[5].Vertices[0].Color.W, 6);
        Assert.All(primitives, static primitive => Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode));

        var state = Row(model, OblivionPspWorldNativeState.RenderStateKind);
        Assert.Equal(6, (int)state["counts"]!["usedMaterials"]!);
        Assert.Equal(3, (int)state["counts"]!["blend"]!);
        Assert.Equal(2, (int)state["counts"]!["mask"]!);
        Assert.Equal(2, (int)state["counts"]!["sampledLevelMaterials"]!);
        Assert.Equal("ReverseEngineered", (string)state["alphaTest"]!["provenance"]!);
        var lights = Row(model, OblivionPspWorldNativeState.LightsKind);
        Assert.Equal("Original", (string)lights["layout"]!);
        Assert.Equal(30, (int)lights["ambient"]![0]!);
        Assert.Equal(1, (int)lights["litSectors"]!);
        var materials = Row(model, OblivionPspWorldNativeState.MaterialsKind);
        var fringe = materials["materials"]![1]!;
        Assert.Equal("0x00001106", (string)fringe[5]!);
        Assert.Equal("0x00001103", (string)fringe[6]!);
        Assert.Equal("0xC6000004", (string)fringe[7]!);
    }

    /// <summary>
    ///     Dusk: the point light lights only the sector its sphere reaches (the far one draws the flat material color,
    ///     unlit); the lit corner (0, 0, 0) gets DMC 102 x N . L 0.870 / 2.65 and no ambient (the atomics-only light lights
    ///     no sector).
    /// </summary>
    [Fact]
    public async Task Dusk_LightsOnlyTheSectorItsPointLightReaches()
    {
        using var install = OblivionPspWorldMaterialsTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.True(catalog.TryGetEntry("oblivion-psp/zone/dusk", out var entry));

        var geometry = await source.LoadGeometryAsync(entry, token);
        var model = await source.LoadModelAsync(entry.Id, token);

        Assert.NotNull(geometry);
        Assert.Equal(LitThenUnlit, geometry.SectorLighting.Select(static sector => sector.IsLit));
        Assert.Equal(2, geometry.Lights.Lights.Count);
        Assert.Single(geometry.Lights.WorldLights);
        Assert.False(geometry.Lights.HasAmbient);
        Assert.NotNull(model);
        var material = Assert.Single(model.Materials);
        Assert.Null(material.Texture);
        Assert.Equal(SceneAlphaMode.Opaque, material.AlphaMode);
        var vertices = Assert.Single(Assert.Single(model.Meshes).Primitives).Vertices;
        Assert.Equal(Vector3.Zero, vertices[0].Position);
        Assert.Equal(0.0156009f, vertices[0].Color.X, 5);
        Assert.Equal(new Vector3(100, 0, 0), vertices[4].Position);
        Assert.Equal(0.132868f, vertices[4].Color.X, 5);
        var fidelity = Row(model, OblivionPspWorldNativeState.RenderStateKind)["approximated"]!.AsArray()
            .Select(static row => (string)row!["field"]!);
        Assert.Contains("lights/sector-ties", fidelity);
    }

    /// <summary>
    ///     April: a light in the 2007-4-27 layout (name first) is an ambient world light of 40, so the greybox material
    ///     (100, 150, 200, modulating) bakes EMC (15, 23, 31); the alpha test is marked Assumed for that build.
    /// </summary>
    [Fact]
    public async Task April_ReadsTheShiftedLightLayout()
    {
        using var install = OblivionPspWorldMaterialsTestData.CreateAprilInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/april", token);

        Assert.NotNull(model);
        var color = Assert.Single(model.Meshes).Primitives[0].Vertices[0].Color;
        Assert.Equal(0.0047770f, color.X, 6);
        Assert.Equal(0.0085681f, color.Y, 6);
        Assert.Equal(0.0137021f, color.Z, 6);
        Assert.Equal("April2007", (string)Row(model, OblivionPspWorldNativeState.LightsKind)["layout"]!);
        Assert.Equal("Assumed",
            (string)Row(model, OblivionPspWorldNativeState.RenderStateKind)["alphaTest"]!["provenance"]!);
    }

    /// <summary>
    ///     Quiet has no light entity, but its pack is a 2007-4-27 one (April's light carries the six-command set): the
    ///     layout is decided once per pack, so Quiet's lights row says April2007 and its alpha test is Assumed; its one
    ///     sector draws unlit, the flat material color. Near miss: deciding the layout per zone leaves Quiet without one
    ///     and records the alpha test as read.
    /// </summary>
    [Fact]
    public async Task ALightlessZoneOfAnAprilPack_TakesThePackLayout()
    {
        using var install = OblivionPspWorldMaterialsTestData.CreateAprilInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/quiet", token);

        Assert.NotNull(model);
        var color = Assert.Single(model.Meshes).Primitives[0].Vertices[0].Color;
        Assert.Equal(0.127438f, color.X, 5);
        Assert.Equal(0.304987f, color.Y, 5);
        Assert.Equal(0.577580f, color.Z, 5);
        var lights = Row(model, OblivionPspWorldNativeState.LightsKind);
        Assert.Equal("April2007", (string)lights["layout"]!);
        Assert.Empty(lights["lights"]!.AsArray());
        Assert.Equal(0, (int)lights["litSectors"]!);
        Assert.Equal("Assumed",
            (string)Row(model, OblivionPspWorldNativeState.RenderStateKind)["alphaTest"]!["provenance"]!);
    }

    /// <summary>
    ///     A pack without a light (the cycle 15 tree: its one <c>CColorLight</c> entity carries no <c>CBaseLight</c>
    ///     section) does not tell its executable, so the alpha test is Assumed and the lights row has no layout. Near miss:
    ///     "not the 2007-4-27 layout" would record the alpha test as read.
    /// </summary>
    [Fact]
    public async Task APackWithoutALight_RecordsTheAlphaTestAssumed()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        await using var source = OblivionPspWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.LoadModelAsync("oblivion-psp/zone/beta", token);

        Assert.NotNull(model);
        Assert.Null(Row(model, OblivionPspWorldNativeState.LightsKind)["layout"]);
        Assert.Equal("Assumed",
            (string)Row(model, OblivionPspWorldNativeState.RenderStateKind)["alphaTest"]!["provenance"]!);
    }

    private static SceneSampler Sampler(SceneTextureFilter min, SceneTextureFilter mag)
    {
        return new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, min, mag);
    }

    private static SceneSampler SamplerOf(ModelDocument model, int material)
    {
        var binding = Assert.NotNull(model.Materials[material].Texture);
        return model.Samplers[binding.SamplerIndex];
    }

    private static JsonNode Row(ModelDocument model, string kind)
    {
        var row = Assert.Single(model.NativeStates, state => state.Kind == kind);
        var payload = JsonNode.Parse(row.PayloadJson);
        Assert.NotNull(payload);
        return payload;
    }
}
