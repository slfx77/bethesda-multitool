using System.Globalization;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     The world view's terrain light (B6) through the Redguard world source on the synthetic install
///     (<see cref="RedguardWorldTestData.CreateInstall" /> with TEXTURE.302, record k a 2 x 2 of index k + 100): each
///     document's model key is its own identity, the map's entry lights TEST as its first registering world (1) and world
///     7's child entry as world 7, with that world's SHADE table and palette; the Inspection panel states the choice.
/// </summary>
/// <remarks>
///     WORLD.INI here is the test data's registry plus the light keys of ISLAND's worlds 1 and 28 on worlds 1 and 7:
///     world 1 ambient 36, sun (-63000, 30000, -10000) x 28, SHADE.000; world 7 ambient 22, sun (-63000, 10000, -10000) x
///     16, SHADE.028. SHADE.000 row r maps index i to i + r + 1 and SHADE.028 to i + 2r + 3 (mod 256). The terrain's two
///     raised corners give, by an independent Python walk (TestOutput/redguard-lit-terrain-20261010/scripts/synthetic.py),
///     65,033 polygons: under world 1 rows 61 x 65,021, 56 x 2, 36 x 4 and 6 unshaded; under world 7 rows 26 x 65,021,
///     22 x 4 and 23, 29, 46, 49 twice each.
/// </remarks>
public sealed class RedguardWorldTerrainLightTests
{
    /// <summary>The raw terrain material names the synthetic world keeps when its light is unavailable.</summary>
    private static readonly string[] UnavailableTerrainMaterials = ["TEXTURE.302#0", "TEXTURE.302#42"];

    private const string LightKeys =
        "world_ambient[1]=36\r\nworld_sun[1]=-63000, 30000, -10000, 28\r\nworld_shade[1]=0\r\n" +
        "world_ambient[7]=22\r\nworld_sun[7]=-63000, 10000, -10000, 16\r\nworld_shade[7]=28\r\n";

    /// <summary>
    ///     The map's entry and world 7's child carry two model keys, and each model shades the same terrain under its own
    ///     world: flat record 0 (index 100) on row 61 through SHADE.000 (162) over test.COL, and on row 26 through SHADE.028
    ///     (155) over night.COL; record 42 (cell (3, 5)) likewise on row 61 and 26. Every terrain material is unlit and the
    ///     flat is unlit in both; the census is world 1's and world 7's.
    /// </summary>
    [Fact]
    public async Task EachWorldsEntry_ShadesTheTerrainUnderItsOwnLight()
    {
        using var install = LitInstall();
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var map = await source.LoadSceneAsync(Entry(catalog, "redguard/map/TEST"), token);
        var night = await source.LoadSceneAsync(Entry(catalog, "redguard/world/7"), token);

        Assert.NotNull(map);
        Assert.NotNull(night);
        Assert.Equal("redguard/map/TEST#part/terrain",
            Assert.Single(map.Document.Instances, static instance => instance.Id == RedguardWorldLegend.GeometryElement).ModelKey);
        Assert.Equal("redguard/map/TEST/world/7#part/terrain",
            Assert.Single(night.Document.Instances, static instance => instance.Id == RedguardWorldLegend.GeometryElement).ModelKey);
        var day = await source.Content.LoadModelAsync("redguard/map/TEST", token);
        var dusk = await source.Content.LoadModelAsync("redguard/map/TEST/world/7", token);
        Assert.NotNull(day);
        Assert.NotNull(dusk);
        var testRgb = XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), 7));
        var nightRgb = XnGineTestTextureBuilder.Rgb768(static i => (7, (byte)i, (byte)(255 - i)));
        Variant(day, "TEXTURE.302#0 row 61", 162, testRgb);
        Variant(day, "TEXTURE.302#42 row 61", 204, testRgb);
        Variant(dusk, "TEXTURE.302#0 row 26", 155, nightRgb);
        Variant(dusk, "TEXTURE.302#42 row 26", 197, nightRgb);
        Assert.All(TerrainMaterials(day).Concat(TerrainMaterials(dusk)),
            static material => Assert.True(material.Unlit, material.Name));
        Assert.Equal(5, TerrainMaterials(day).Count);
        Assert.Equal(7, TerrainMaterials(dusk).Count);
        Assert.True(Assert.Single(day.Materials, static material => material.Name == "TEXTURE.352#1").Unlit);
        Assert.Equal(65_021, Shading(day).GetProperty("polygonRows").GetProperty("61").GetInt32());
        Assert.Equal(6, Shading(day).GetProperty("unshaded").GetInt32());
        Assert.Equal(65_021, Shading(dusk).GetProperty("polygonRows").GetProperty("26").GetInt32());
        Assert.Equal(4, Shading(dusk).GetProperty("polygonRows").GetProperty("22").GetInt32());
        Assert.Equal(0, Shading(dusk).GetProperty("unshaded").GetInt32());
        Assert.Null(await source.Content.LoadModelAsync("redguard/map/TEST/world/9", token));
    }

    /// <summary>
    ///     The Inspection panel states the light: the map's entry is world 1, the first of the worlds that register TEST, the
    ///     default; world 7's entry is its own world; HALL, which has no terrain, states none.
    /// </summary>
    [Fact]
    public async Task Inspection_StatesTheWorldTheTerrainIsLitBy()
    {
        using var install = LitInstall();
        await using var documents = RedguardWorldDocumentSource.Open(install.Root, 1);
        var token = TestContext.Current.CancellationToken;
        var catalog = await documents.LoadCatalogAsync(token);

        var map = await documents.LoadSceneAsync(Entry(catalog, "redguard/map/TEST"), token);
        var night = await documents.LoadSceneAsync(Entry(catalog, "redguard/world/7"), token);
        var hall = await documents.LoadSceneAsync(Entry(catalog, "redguard/map/HALL"), token);

        Assert.Equal(
            "WORLD.INI world 1: ambient 36, sun (-63000, 30000, -10000) brightness 28, SHADE.000 (the first of the worlds " +
            "that register TEST (1, 7), the default; each other world's entry draws the map under its own light); one " +
            "SHADE row per polygon as RG.EXE shades the scape; flats full-bright; the haze is not drawn",
            Light(map));
        Assert.StartsWith("WORLD.INI world 7: ambient 22, sun (-63000, 10000, -10000) brightness 16, SHADE.028 (the world " +
                          "of this entry", Light(night), StringComparison.Ordinal);
        Assert.Null(Light(hall));
    }

    /// <summary>
    ///     A WORLD.INI without the light keys (the plain test registry) draws the raw texels and says why: world 1 declares
    ///     no world_ambient. The terrain keeps one material per record, as before B6.
    /// </summary>
    [Fact]
    public async Task AWorldWithoutLightKeys_DrawsTheRawTexels_AndSaysWhy()
    {
        using var install = RedguardWorldTestData.CreateInstall(surfaceTextures: true);
        await using var source = RedguardWorldSource.Open(install.Root);
        var token = TestContext.Current.CancellationToken;
        await source.LoadCatalogAsync(token);

        var model = await source.Content.LoadModelAsync("redguard/map/TEST", token);

        Assert.NotNull(model);
        Assert.Equal(UnavailableTerrainMaterials,
            TerrainMaterials(model).Select(static material => material.Name).Order(StringComparer.Ordinal));
        var reason = Assert.Single(model.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShadeUnavailable);
        Assert.Contains("WORLD.INI world 1 declares no world_ambient",
            reason.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture)), StringComparison.Ordinal);
    }

    /// <summary>The synthetic install with TEXTURE.302, the light keys and the two SHADE tables (see the type remarks).</summary>
    private static RedguardWorldTestData.Install LitInstall()
    {
        var install = RedguardWorldTestData.CreateInstall(surfaceTextures: true);
        install.Write("WORLD.INI", Encoding.ASCII.GetBytes(RedguardWorldTestData.Registry + LightKeys));
        install.Write("3dart/SHADE.000",
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + row + 1) & 0xFF)));
        install.Write("3dart/SHADE.028",
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + 2 * row + 3) & 0xFF)));
        return install;
    }

    /// <summary>The distinct materials of a model's terrain primitives.</summary>
    private static List<SceneMaterial> TerrainMaterials(ModelDocument model)
    {
        var helper = Assert.Single(model.Nodes, static node => node.Name == "terrain");
        var ground = model.Nodes[Assert.Single(helper.Children)];
        return model.Meshes[ground.MeshIndex!.Value].Primitives
            .Select(primitive => model.Materials[primitive.MaterialIndex!.Value]).Distinct().ToList();
    }

    /// <summary>A terrain variant's image: every texel the given index, over the given palette.</summary>
    private static void Variant(ModelDocument model, string name, byte index, byte[] rgb)
    {
        var terrain = TerrainMaterials(model);
        Assert.True(terrain.Count(candidate => candidate.Name == name) == 1, string.Create(CultureInfo.InvariantCulture,
            $"expected one terrain material '{name}'; terrain has [{string.Join(", ", terrain.Select(static m => m.Name))}]; " +
            $"diagnostics: {string.Join(" | ", model.Diagnostics.Select(static d => d.Code + ": " + d.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture))))}"));
        var material = terrain.Single(candidate => candidate.Name == name);
        var png = model.Images[material.Texture!.Value.ImageIndex].CopyContent();
        Assert.Equal(new[] { index, index, index, index }, XnGineTextureTestSupport.Indices(png));
        Assert.Equal(rgb, XnGineTextureTestSupport.Plte(png));
    }

    private static JsonElement Shading(ModelDocument model)
    {
        var row = Assert.Single(model.NativeStates, static state => state.Kind == RedguardSceneTerrain.TerrainKind);
        return JsonDocument.Parse(row.PayloadJson).RootElement.GetProperty("shading").Clone();
    }

    private static string? Light(WorldScenePresentation? scene)
    {
        Assert.NotNull(scene);
        var details = scene.DescribeElement!(RedguardWorldLegend.GeometryElement);
        Assert.NotNull(details);
        return details.Properties.Where(static property => property.Key == RedguardWorldTerrainLight.PropertyName)
            .Select(static property => property.Value).SingleOrDefault();
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
