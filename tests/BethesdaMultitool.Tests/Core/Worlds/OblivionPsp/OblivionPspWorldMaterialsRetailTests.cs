using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP world materials and lights over the six dated builds'
///     <c>GR.ARC</c> zones, against the counts the materials verifier measured outside the C# code
///     (<c>TestOutput/oblivion-psp-materials-verify-20261014/REPORT.md</c> section 3: lit zones, world lights, bound raster
///     words, Blend / Mask / Opaque, the lift census) and this package's Python replica of the same rules over the
///     verifier's own readers (<c>TestOutput/oblivion-psp-materials-20261015/receipts/check_rules.py</c> and
///     <c>check_lift.py</c>), which reproduces every one of the verifier's tables and adds the per-sector figures.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspWorldMaterialsRetailTests
{
    private static readonly int[] January31Modes = [835, 506, 15_341];

    private static readonly byte[] PrelitBlack = [0, 0, 0, 255];

    /// <summary>The expected figures per build (see the type remarks).</summary>
    private static readonly Dictionary<string, Expected> Builds = new(StringComparer.Ordinal)
    {
        ["2006-6-9"] = new Expected([4, 0], 0, [0, 0, 0, 51], [65, 77, 900], [1_039, 0, 0, 0, 0], 0, []),
        ["2006-11-21"] = new Expected([113, 0], 65, [39, 38, 906, 1_560], [525, 429, 11_321],
            [10_613, 6, 14, 1_433, 0], 20,
            [("rhalta_5", 15, 24), ("chartestpink", 2, 2), ("daggerfallob_1", 53, 53)]),
        ["2007-1-11"] = new Expected([171, 0], 61, [42, 42, 1_166, 1_696], [831, 506, 15_201], [16_318, 10, 28, 0, 0],
            38, [("rhalta_2", 56, 56), ("chartestpink", 0, 2)]),
        ["2007-1-31"] = new Expected([180, 0], 62, [43, 43, 1_104, 1_633], [835, 506, 15_341], [16_457, 10, 28, 0, 0],
            38, [("rhalta_2", 56, 56), ("chartestpink", 0, 1), ("glenpointob_1", 1, 1)]),
        ["2007-2-1"] = new Expected([180, 0], 62, [43, 43, 1_104, 1_633], [835, 506, 15_341], [16_457, 10, 28, 0, 0],
            38, [("rhalta_2", 56, 56), ("chartestpink", 0, 1), ("glenpointob_1", 1, 1)]),
        ["2007-4-27"] = new Expected([0, 6], 0, [0, 0, 0, 222], [16, 34, 881], [929, 0, 0, 0, 0], 0, [])
    };

    /// <summary>
    ///     Every build's zones, read through the adapter's own path (geometry, lights, material rules): the pack's light
    ///     layout on EVERY zone, lights or none (the 2007-4-27 pack's in the shifted one, decided once per pack), the light
    ///     entities by layout, the world lights, the zones lit in any and in every sector and the lit sectors, the used
    ///     materials' alpha classes over the GE levels (level 0 alone is the near miss: 831 / 510 in 2007-1-31), the bound
    ///     raster words (each counted by value; any other word must not occur) and the references that bind no raster
    ///     (2006-11-21 binds 50 more to the persistent stream Body and 2007-1-11 its 30, every one word 0x1102 with an
    ///     opaque CLUT and a material alpha of 255, so no alpha class moves: texture binding design D2), the materials
    ///     whose min filter samples the raster's levels, and the per-zone sector pins (2006-11-21 Rhalta_5, the one zone lit
    ///     in part).
    /// </summary>
    /// <param name="date">The build's date.</param>
    [Theory]
    [InlineData("2006-6-9")]
    [InlineData("2006-11-21")]
    [InlineData("2007-1-11")]
    [InlineData("2007-1-31")]
    [InlineData("2007-2-1")]
    [InlineData("2007-4-27")]
    public async Task Build_MaterialsAndLights_MatchTheVerifier(string date)
    {
        var expected = Builds[date];
        await using var source = OpenRetail(date);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        var layouts = new int[2];
        var worldLights = 0;
        var lighting = new int[4];
        var sectors = 0;
        var alpha = new int[3];
        var words = new int[5];
        var packLayout = date == "2007-4-27" ? OblivionPspLightLayout.April2007 : OblivionPspLightLayout.Original;
        var sampled = 0;
        var pins = new List<(string, int, int)>();
        foreach (var entry in catalog.Entries)
        {
            var geometry = await source.LoadGeometryAsync(entry, token);
            Assert.NotNull(geometry);
            Assert.Empty(geometry.Lights.Problems);
            Assert.Equal(packLayout, geometry.Zone.LightLayout);
            Assert.Equal(packLayout, geometry.Lights.Layout);
            foreach (var light in geometry.Lights.Lights)
            {
                layouts[light.Layout == OblivionPspLightLayout.Original ? 0 : 1]++;
            }

            worldLights += geometry.Lights.WorldLights.Count;
            var lit = geometry.SectorLighting.Count(static sector => sector.IsLit);
            lighting[0] += lit > 0 ? 1 : 0;
            lighting[1] += lit == geometry.SectorLighting.Count && lit > 0 ? 1 : 0;
            lighting[2] += lit;
            sectors += geometry.SectorLighting.Count;
            if (expected.Pins.Any(pin => pin.Zone == geometry.Zone.Key))
            {
                pins.Add((geometry.Zone.Key, lit, geometry.SectorLighting.Count));
            }

            foreach (var rule in OblivionPspWorldMaterialRules.Resolve(geometry, token).Where(static rule => rule.Used))
            {
                alpha[rule.AlphaMode switch
                {
                    SceneAlphaMode.Blend => 0,
                    SceneAlphaMode.Mask => 1,
                    _ => 2
                }]++;
                if (rule.Texture is { } texture)
                {
                    words[texture.FilterAddressing switch
                    {
                        0x1102 => 0,
                        0x1103 => 1,
                        0x1104 => 2,
                        _ => 4
                    }]++;
                    sampled += texture.SampledLevels.Count > 1 ? 1 : 0;
                    Assert.True(rule.SamplerDefined);
                }
                else if (rule.Material.Texture is not null)
                {
                    words[3]++;
                }
            }
        }

        lighting[3] = sectors;
        Assert.Equal(expected.Layouts, layouts);
        Assert.Equal(expected.WorldLights, worldLights);
        Assert.Equal(expected.Lighting, lighting);
        Assert.Equal(expected.Alpha, alpha);
        Assert.Equal(expected.Words, words);
        Assert.Equal(expected.SampledLevels, sampled);
        Assert.Equal(expected.Pins.OrderBy(static pin => pin.Zone, StringComparer.Ordinal),
            pins.OrderBy(static pin => pin.Item1, StringComparer.Ordinal));
    }

    /// <summary>
    ///     2007-1-31's models carry the bake and the rows: the lit prelit vertex census (769,467 vertices in lit sectors of
    ///     prelit worlds, 19,832 of them black, 331,739 below 64 in every channel: the verifier's lift-impact figures);
    ///     Rhalta_2's ambient 30 (its first drawn corner, prelit black, bakes to 30 exactly); GlenpointOb_1's 0x411E1E and
    ///     the greybox DaggerfallOb_1's 70; every world mesh's materials Blend / Mask / Opaque 835 / 506 / 15,341 by
    ///     primitive, 15 world images carrying their GE levels as mips, the three native row kinds and no world diagnostic
    ///     (the placed objects sharing these documents are pinned by OblivionPspPlacedObjectsRetailTests).
    /// </summary>
    [Fact]
    public async Task January31_ModelsCarryTheBakeAndTheRows()
    {
        await using var source = OpenRetail("2007-1-31");
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        long litPrelit = 0, black = 0, dark = 0;
        var modes = new int[3];
        var mipImages = 0;
        foreach (var entry in catalog.Entries)
        {
            var geometry = await source.LoadGeometryAsync(entry, token);
            Assert.NotNull(geometry);
            var prelitWorld = (geometry.World.Flags & RwWorldFlags.Prelit) != 0;
            for (var index = 0; index < geometry.World.Sectors.Count; index++)
            {
                var sector = geometry.World.Sectors[index];
                if (!prelitWorld || !geometry.SectorLighting[index].IsLit || sector.Prelit is not { } prelit)
                {
                    continue;
                }

                for (var vertex = 0; vertex < sector.Positions.Length; vertex++)
                {
                    var (r, g, b) = (prelit[vertex * 4], prelit[vertex * 4 + 1], prelit[vertex * 4 + 2]);
                    litPrelit++;
                    black += r == 0 && g == 0 && b == 0 ? 1 : 0;
                    dark += Math.Max(r, Math.Max(g, b)) < 64 ? 1 : 0;
                }
            }

            switch (geometry.Zone.Key)
            {
                case "rhalta_2":
                    AssertRhalta2(geometry);
                    break;
                case "glenpointob_1":
                    Assert.Equal(new Vector3(65, 30, 30), Bytes(geometry.Lights.Ambient));
                    break;
                case "daggerfallob_1":
                    Assert.Equal(new Vector3(70, 70, 70), Bytes(geometry.Lights.Ambient));
                    Assert.Single(geometry.Lights.Directionals);
                    break;
            }

            var model = await source.LoadModelAsync(entry.Id, token);
            Assert.NotNull(model);
            Assert.Empty(OblivionPspWorldModelParts.WorldDiagnostics(model));
            Assert.Contains(model.NativeStates, static row => row.Kind == OblivionPspWorldNativeState.RenderStateKind);
            Assert.Contains(model.NativeStates, static row => row.Kind == OblivionPspWorldNativeState.LightsKind);
            Assert.Contains(model.NativeStates, static row => row.Kind == OblivionPspWorldNativeState.MaterialsKind);
            var worldImages = OblivionPspWorldModelParts.WorldImageCount(model, geometry.World.Materials.Count);
            mipImages += model.Images.Take(worldImages).Count(static image => image.MipLevels.Count > 0);
            var world = OblivionPspWorldModelParts.WorldMesh(model)?.Primitives ?? [];
            foreach (var materialIndex in world.Select(static primitive => primitive.MaterialIndex))
            {
                var material = Assert.NotNull(materialIndex);
                modes[model.Materials[material].AlphaMode switch
                {
                    SceneAlphaMode.Blend => 0,
                    SceneAlphaMode.Mask => 1,
                    _ => 2
                }]++;
            }
        }

        Assert.Equal(769_467L, litPrelit);
        Assert.Equal(19_832L, black);
        Assert.Equal(331_739L, dark);
        Assert.Equal(January31Modes, modes);
        Assert.Equal(15, mipImages);
    }

    /// <summary>
    ///     Rhalta_2: one ambient world light of 30 lights all 56 sectors; its first drawn corner (sector 3, vertex 0,
    ///     material 333, prelit (0, 0, 0, 255), a white material) bakes to (30, 30, 30, 255) / 255 exactly. Near miss:
    ///     drawing prelit alone (the earlier adapter) leaves it black.
    /// </summary>
    private static void AssertRhalta2(OblivionPspWorldGeometry geometry)
    {
        Assert.Equal(new Vector3(30, 30, 30), Bytes(geometry.Lights.Ambient));
        var sector = geometry.World.Sectors[3];
        var triangle = sector.Triangles.First(static candidate => !candidate.IsDegenerate);
        Assert.Equal(0, triangle.A);
        Assert.Equal(333, triangle.Material);
        Assert.NotNull(sector.Prelit);
        Assert.Equal(PrelitBlack, sector.Prelit.Take(4));
        var color = OblivionPspWorldShading.VertexColor(geometry.World.Flags, sector, 0,
            geometry.World.Materials[333], geometry.Lights, geometry.SectorLighting[3]);
        Assert.Equal(new Vector4(30f / 255f, 30f / 255f, 30f / 255f, 1f), color);
    }

    private static Vector3 Bytes(Vector3 ambient)
    {
        return new Vector3(MathF.Truncate(255f * ambient.X), MathF.Truncate(255f * ambient.Y),
            MathF.Truncate(255f * ambient.Z));
    }

    private static OblivionPspWorldSource OpenRetail(string date)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(date);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + date));
        return OblivionPspWorldSource.Open(root);
    }

    /// <summary>One build's expected figures.</summary>
    /// <param name="Layouts">Light entities read with the original and the 2007-4-27 layout.</param>
    /// <param name="WorldLights">The world lights.</param>
    /// <param name="Lighting">Zones lit in any sector, zones lit in every sector, lit sectors, sectors.</param>
    /// <param name="Alpha">Used materials Blend, Mask, Opaque.</param>
    /// <param name="Words">
    ///     Used materials bound to 0x1102, 0x1103, 0x1104, those whose texture does not resolve, and those bound to any
    ///     other word (0 on retail).
    /// </param>
    /// <param name="SampledLevels">Used materials whose min filter samples more than one level.</param>
    /// <param name="Pins">Zones and their lit and total sectors.</param>
    private sealed record Expected(
        int[] Layouts,
        int WorldLights,
        int[] Lighting,
        int[] Alpha,
        int[] Words,
        int SampledLevels,
        (string Zone, int Lit, int Sectors)[] Pins);
}
