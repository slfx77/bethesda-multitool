using System.Text.Json;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Redguard;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of RG.EXE's scape shading (B6) on the retail Steam install, against figures
///     measured outside the C# code: the B6 verifier's emulation and census
///     (TestOutput/rg-exe-b6-re-20261010-verify/receipts/v1b_wrap_census.json, v1c_flat_ground_rows.json) and this package's
///     independent Python census of every cell (TestOutput/redguard-lit-terrain-20261010/scripts/census.py, census.json).
/// </summary>
/// <remarks>
///     ISLAND.WLD under world 1 (ambient 36, sun (-63000, 30000, -10000) x 28, SHADE.000): 74,847 polygons as RG.EXE draws
///     them, 72,085 facing the sun, 107 wrapped, 8,428 unshaded, flat ground on row 61, 980 (record, row) variants. Under
///     world 28 (ambient 22, sun (-63000, 10000, -10000) x 16, SHADE.028): 68,739 facing, none wrapped, 1,312 unshaded,
///     flat ground on row 26, 1,279 variants; world 30 (EXTPALAC, the same WLD and light) the same; world 27 (the night,
///     ambient 16, brightness 8, SHADE.010) flat ground on row 23 and 320 unshaded. Over every WORLD.INI world with a
///     terrain, only ISLAND world 1 and HIDEOUT world 17 wrap, 107 polygons each.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class RedguardScapeShadingRetailTests
{
    /// <summary>The WORLD.INI worlds with a sun whose terrain the wrap census covers.</summary>
    private static readonly int[] WrapCensusWorlds = [0, 1, 6, 17, 27, 28, 30];

    /// <summary>The wrapped polygons per world of <see cref="WrapCensusWorlds" /> (the verifier's 107 and 107).</summary>
    private static readonly int[] WrapCensusCounts = [0, 107, 0, 107, 0, 0, 0];

    /// <summary>ISLAND world 1's polygon rows (row, count), row 63 the unshaded ones.</summary>
    private static readonly (int Row, int Count)[] World1Rows =
    [
        (36, 2942), (37, 132), (38, 51), (39, 118), (40, 132), (41, 70), (42, 310), (43, 215), (44, 433), (45, 49),
        (46, 267), (47, 222), (48, 107), (49, 167), (50, 265), (51, 545), (52, 81), (53, 880), (54, 430), (55, 226),
        (56, 125), (57, 320), (58, 443), (59, 61), (60, 647), (61, 56301), (62, 880), (63, 8428)
    ];

    /// <summary>ISLAND world 28's polygon rows (row, count), row 63 the unshaded ones.</summary>
    private static readonly (int Row, int Count)[] World28Rows =
    [
        (22, 7345), (23, 405), (24, 352), (25, 489), (26, 56947), (27, 919), (28, 640), (29, 445), (30, 385), (31, 644),
        (32, 646), (33, 445), (34, 228), (35, 218), (36, 397), (37, 289), (38, 318), (39, 193), (40, 150), (41, 236),
        (42, 191), (43, 153), (44, 106), (45, 104), (46, 160), (47, 75), (48, 99), (49, 105), (50, 125), (51, 74),
        (52, 57), (53, 59), (54, 86), (55, 84), (56, 53), (57, 46), (58, 44), (59, 47), (60, 86), (61, 47), (62, 43),
        (63, 1312)
    ];

    /// <summary>The flat cell normal, (0, -65,536, 0).</summary>
    private static readonly (long X, long Y, long Z) Flat = (0, -65_536, 0);

    /// <summary>
    ///     ISLAND under world 1: flat ground on row 61 (36 + 25), the census of all 255 x 255 cells as RG.EXE draws them,
    ///     and the 107 polygons whose 32-bit product wraps (the cx = 0 border wall and one at (4, 0)). SHADE.000's row 63 is
    ///     the identity on 254 of 256 entries, as both B6 reports measured, which is why drawing the raw texel there (the
    ///     engine's unshaded rasterizer) and drawing row 63 differ at all.
    /// </summary>
    [Fact]
    public void Island_World1_LandsOnTheVerifiersRowsAndWraps()
    {
        var (root, registry, island) = Retail();
        var light = Light(registry, 1);
        var shade = RedguardShadeTable.Parse(Art(root, "SHADE.000"), "SHADE.000");

        var census = RedguardScapeShadeCensus.Measure(island, light, TestContext.Current.CancellationToken);

        Assert.Equal(61, RedguardScapeShading.Shade(light, Flat).Row);
        Assert.Equal(74_847, census.Polygons);
        Assert.Equal(72_085, census.FacingSun);
        Assert.Equal(107, census.Wrapped);
        Assert.Equal(8_428, census.Unshaded);
        Assert.Equal(Histogram(World1Rows), census.Rows);
        Assert.Equal(254, Enumerable.Range(0, 256).Count(index => shade.Row(63)[index] == index));
    }

    /// <summary>
    ///     The world, not the WLD, keys the light: the same ISLAND.WLD under world 28 lands flat ground on row 26 and wraps
    ///     nothing; world 30 (EXTPALAC's world, the same light) counts the same; world 27 (the night) puts flat ground on
    ///     row 23 and leaves only 320 polygons unshaded.
    /// </summary>
    [Fact]
    public void Island_OtherWorlds_ChangeTheCensus()
    {
        var (_, registry, island) = Retail();
        var token = TestContext.Current.CancellationToken;

        var dusk = RedguardScapeShadeCensus.Measure(island, Light(registry, 28), token);
        var palace = RedguardScapeShadeCensus.Measure(island, Light(registry, 30), token);
        var night = RedguardScapeShadeCensus.Measure(island, Light(registry, 27), token);

        Assert.Equal(26, RedguardScapeShading.Shade(Light(registry, 28), Flat).Row);
        Assert.Equal(68_739, dusk.FacingSun);
        Assert.Equal(0, dusk.Wrapped);
        Assert.Equal(1_312, dusk.Unshaded);
        Assert.Equal(Histogram(World28Rows), dusk.Rows);
        Assert.Equal(dusk.Rows, palace.Rows);
        Assert.Equal(23, RedguardScapeShading.Shade(Light(registry, 27), Flat).Row);
        Assert.Equal(57_257, night.Rows[23]);
        Assert.Equal(320, night.Unshaded);
        Assert.Equal(0, night.Wrapped);
    }

    /// <summary>
    ///     Over every WORLD.INI world with a terrain (0, 1, 6, 17, 27, 28, 30), RG.EXE's 32-bit product wraps only on ISLAND
    ///     world 1 and HIDEOUT world 17, 107 polygons each, as the verifier's census found.
    /// </summary>
    [Fact]
    public void WrapCensus_IsIslandWorld1AndHideoutWorld17Only()
    {
        var (root, registry, _) = Retail();
        var token = TestContext.Current.CancellationToken;
        var wraps = new SortedDictionary<int, int>();

        foreach (var world in registry.Worlds.Where(static world => world.TerrainPath is not null))
        {
            var name = world.TerrainPath!.Replace('\\', '/').Split('/')[^1];
            var terrain = RedguardWldFile.Parse(File.ReadAllBytes(Path.Combine(root, "maps", name)), name);
            wraps[world.Index] = RedguardScapeShadeCensus.Measure(terrain, Light(registry, world.Index), token).Wrapped;
        }

        Assert.Equal(WrapCensusWorlds, wraps.Keys);
        Assert.Equal(WrapCensusCounts, wraps.Values);
    }

    /// <summary>
    ///     The world view draws ISLAND's terrain shaded under world 1 (its first registering world): 980 unlit variants;
    ///     record 1's row-61 variant is SHADE.000 row 61 applied to the record's frame 0, which differs from the raw texels,
    ///     while its unshaded variant is exactly the raw texels, both over island.COL; the terrain row reports the wrapped
    ///     107; flats are unlit and statics keep their lit material.
    /// </summary>
    [Fact]
    public async Task IslandWorldView_DrawsTheShadedVariantsOfWorld1()
    {
        var (root, _, _) = Retail();
        var model = await LoadModelAsync(root, "redguard/map/ISLAND");

        var materials = TerrainMaterials(model);
        Assert.Equal(980, materials.Count);
        Assert.All(materials, static material => Assert.True(material.Unlit, material.Name));
        var raw = RecordFrame0(root, 1);
        var shade = Art(root, "SHADE.000");
        var islandRgb = Art(root, "island.col").AsSpan(8, 768).ToArray();
        var lit = Pixels(model, materials, "TEXTURE.302#1 row 61", islandRgb);
        Assert.Equal(raw.Select(index => shade[61 * 256 + index]).ToArray(), lit);
        Assert.NotEqual(raw, lit);
        Assert.Equal(raw, Pixels(model, materials, "TEXTURE.302#1 unshaded", islandRgb));
        var shading = Shading(model);
        Assert.Equal(107, shading.GetProperty("wrapped").GetInt32());
        Assert.Equal(74_847, shading.GetProperty("polygons").GetInt32());
        Assert.Equal(980, shading.GetProperty("variants").GetInt32());
        Assert.True(MaterialOf(model, "flat:0").Unlit);
        Assert.False(MaterialOf(model, "static:0").Unlit);
    }

    /// <summary>
    ///     ISLAND's world 28 entry draws the same terrain under world 28: 1,279 variants, record 1's flat-ground variant on
    ///     row 26 through SHADE.028 over sunset.COL (world 28's palette, not the plan world's island.COL), nothing wrapped.
    /// </summary>
    [Fact]
    public async Task IslandWorldView_World28_UsesItsOwnShadeAndPalette()
    {
        var (root, _, _) = Retail();
        var model = await LoadModelAsync(root, "redguard/map/ISLAND/world/28");

        var materials = TerrainMaterials(model);
        Assert.Equal(1_279, materials.Count);
        var raw = RecordFrame0(root, 1);
        var shade = Art(root, "SHADE.028");
        var lit = Pixels(model, materials, "TEXTURE.302#1 row 26", Art(root, "sunset.col").AsSpan(8, 768).ToArray());
        Assert.Equal(raw.Select(index => shade[26 * 256 + index]).ToArray(), lit);
        Assert.Equal(0, Shading(model).GetProperty("wrapped").GetInt32());
        Assert.Equal(1_312, Shading(model).GetProperty("unshaded").GetInt32());
    }

    private static (string Root, RedguardWorldIni Registry, RedguardWldFile Island) Retail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls Adventures: Redguard"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, RedguardWorldIni.FileName)),
            RealAssetPaths.SkipMessage("WORLD.INI"));
        var island = Path.Combine(root, "maps", "ISLAND.WLD");
        return (root, RedguardWorldIni.Load(root), RedguardWldFile.Parse(File.ReadAllBytes(island), "ISLAND.WLD"));
    }

    private static RedguardScapeLight Light(RedguardWorldIni registry, int index)
    {
        var light = RedguardScapeLight.TryRead(registry.Worlds.Single(world => world.Index == index), out var reason);
        Assert.True(light is not null, reason);
        return light;
    }

    private static int[] Histogram((int Row, int Count)[] rows)
    {
        var histogram = new int[64];
        foreach (var (row, count) in rows)
        {
            histogram[row] = count;
        }

        return histogram;
    }

    private static async Task<ModelDocument> LoadModelAsync(string root, string key)
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = RedguardWorldSource.Open(root);
        await source.LoadCatalogAsync(token);
        var model = await source.Content.LoadModelAsync(key, token);
        Assert.NotNull(model);
        return model;
    }

    private static byte[] Art(string root, string name)
    {
        return File.ReadAllBytes(Path.Combine(root, "3dart", name));
    }

    /// <summary>TEXTURE.302 record <paramref name="record" />'s frame 0, read by the TEXTURE parser (not the shading).</summary>
    private static byte[] RecordFrame0(string root, int record)
    {
        return DaggerfallTextureFile.Parse(Art(root, "TEXTURE.302"), "TEXTURE.302").Records[record].Frames[0].Indices;
    }

    private static List<SceneMaterial> TerrainMaterials(ModelDocument model)
    {
        var helper = Assert.Single(model.Nodes, static node => node.Name == "terrain");
        var ground = model.Nodes[Assert.Single(helper.Children)];
        return model.Meshes[ground.MeshIndex!.Value].Primitives
            .Select(primitive => model.Materials[primitive.MaterialIndex!.Value]).Distinct().ToList();
    }

    /// <summary>A variant's PNG indices, after checking its palette.</summary>
    private static byte[] Pixels(ModelDocument model, List<SceneMaterial> materials, string name, byte[] rgb)
    {
        var material = Assert.Single(materials, candidate => candidate.Name == name);
        var png = model.Images[material.Texture!.Value.ImageIndex].CopyContent();
        Assert.Equal(rgb, XnGineTextureTestSupport.Plte(png));
        return XnGineTextureTestSupport.Indices(png);
    }

    private static JsonElement Shading(ModelDocument model)
    {
        var row = Assert.Single(model.NativeStates, static state => state.Kind == RedguardSceneTerrain.TerrainKind);
        return JsonDocument.Parse(row.PayloadJson).RootElement.GetProperty("shading").Clone();
    }

    private static SceneMaterial MaterialOf(ModelDocument model, string placement)
    {
        var root = Assert.Single(model.Nodes, candidate => candidate.Name == placement);
        var node = model.Nodes[Assert.Single(root.Children)];
        return model.Materials[model.Meshes[node.MeshIndex!.Value].Primitives[0].MaterialIndex!.Value];
    }
}
