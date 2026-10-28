using System.Buffers.Binary;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the palette light terrain (adoption 7.1) on the retail Steam install,
///     against figures measured outside the C# code: the Redguard doc's section 8 census, which equals the B6 verifier's
///     (docs/formats/redguard-rg-exe-scape-shading-20261010.md; ISLAND world 1: 74,847 polygons, 72,085 facing the sun,
///     107 wrapped, 8,428 unshaded; NECRISLE world 6: 67,303, 66,931, 0, 271), and each world's own WORLD.INI
///     <c>world_haze</c> (ISLAND world 1 HAZE.001, NECRISLE world 6 HAZE.006).
/// </summary>
/// <remarks>
///     The row stream is checked against the variant path of the same read (an unattached source): every triangle of
///     the 255 x 255 cells (130,050) is in exactly one programmed primitive and the stream's row histogram equals the
///     variants' triangle rows, so the programs lose and move no triangle. The programmed chunks keep the builder's four
///     shared vertices a cell (CL-S14): each primitive holds two vertices per triangle, 260,100 over the 65,025 cells.
///     ⛔ Near miss: a stream built per variant, or per triangle, would carry the same histogram but split the welded
///     cells, three vertices a triangle (390,150, six a cell), which the vertex count refuses; the census pins the rows
///     themselves, the comparison the triangles.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardPaletteLightRetailTests
{
    /// <summary>The cells' triangles: 255 x 255 cells, two each.</summary>
    private const int Triangles = 130_050;

    /// <summary>The cells' vertices as the builder welds them: four a cell, two per triangle.</summary>
    private const int WeldedVertices = 260_100;

    [Theory]
    [InlineData("redguard/map/ISLAND", 1, "HAZE.001", 74_847, 72_085, 107, 8_428)]
    [InlineData("redguard/map/NECRISLE", 6, "HAZE.006", 67_303, 66_931, 0, 271)]
    public async Task TheProgrammedTerrain_CarriesTheCensusRows_AndTheWorldsHaze(string key, int world,
        string haze, int polygons, int facing, int wrapped, int unshaded)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls Adventures: Redguard"));
        var token = TestContext.Current.CancellationToken;
        var published = new List<ScenePaletteLightEnvironment>();
        ModelDocument programmed;
        ModelDocument variants;
        await using (var lit = RedguardWorldSource.Open(root))
        {
            lit.AttachPaletteLights(environment =>
            {
                lock (published) published.Add(environment);
            });
            await lit.LoadCatalogAsync(token);
            programmed = await lit.Content.LoadModelAsync(key, token) ?? throw new InvalidDataException(key);
        }

        await using (var plain = RedguardWorldSource.Open(root))
        {
            await plain.LoadCatalogAsync(token);
            variants = await plain.Content.LoadModelAsync(key, token) ?? throw new InvalidDataException(key);
        }

        var environment = Assert.Single(published);
        Assert.Empty(ScenePaletteLightValidation.CheckDocument(programmed,
            id => id == environment.Id ? environment : null));
        var shading = Shading(programmed);
        Assert.Equal(world, shading.GetProperty("world").GetInt32());
        Assert.Equal(polygons, shading.GetProperty("polygons").GetInt32());
        Assert.Equal(facing, shading.GetProperty("facingSun").GetInt32());
        Assert.Equal(wrapped, shading.GetProperty("wrapped").GetInt32());
        Assert.Equal(unshaded, shading.GetProperty("unshaded").GetInt32());
        Assert.Equal(haze, shading.GetProperty("paletteLight").GetProperty("haze").GetProperty("name").GetString());
        Assert.Equal(environment.Id, shading.GetProperty("paletteLight").GetProperty("environment").GetString());

        var histogram = new int[RedguardScenePaletteLight.RawFromRow + 1];
        var triangles = 0;
        var vertices = 0;
        foreach (var primitive in Terrain(programmed))
        {
            Assert.Equal(primitive.Indices.Count / 3 * 2, primitive.Vertices.Count);
            vertices += primitive.Vertices.Count;
            Assert.NotNull(programmed.Materials[primitive.MaterialIndex!.Value].Source?.PaletteLight);
            var stream = Assert.Single(primitive.Attributes,
                static attribute => attribute.Name == RedguardScenePaletteLight.RowStream);
            for (var t = 0; t < stream.Count; t++)
            {
                histogram[BinaryPrimitives.ReadInt32LittleEndian(stream.GetTupleBytes(t))]++;
            }

            triangles += stream.Count;
        }

        Assert.Equal(Triangles, triangles);
        Assert.Equal(WeldedVertices, vertices);
        var expected = Shading(variants).GetProperty("triangleRows");
        for (var row = 0; row < RedguardScenePaletteLight.RawFromRow; row++)
        {
            var count = expected.TryGetProperty(row.ToString(System.Globalization.CultureInfo.InvariantCulture),
                out var value)
                ? value.GetInt32()
                : 0;
            Assert.True(count == histogram[row], $"row {row}: variants {count}, stream {histogram[row]}");
        }

        Assert.Equal(expected.GetProperty("unshaded").GetInt32(), histogram[RedguardScenePaletteLight.RawFromRow]);
    }

    private static IReadOnlyList<ScenePrimitive> Terrain(ModelDocument model)
    {
        var helper = Assert.Single(model.Nodes, static node => node.Name == "terrain");
        return model.Meshes[model.Nodes[Assert.Single(helper.Children)].MeshIndex!.Value].Primitives;
    }

    private static JsonElement Shading(ModelDocument model)
    {
        var row = Assert.Single(model.NativeStates, static state => state.Kind == RedguardSceneTerrain.TerrainKind);
        return JsonDocument.Parse(row.PayloadJson).RootElement.GetProperty("shading").Clone();
    }
}
