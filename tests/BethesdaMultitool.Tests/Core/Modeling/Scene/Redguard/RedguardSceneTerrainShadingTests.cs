using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>
///     The world view's shaded terrain (B6) through the Redguard scene reader on a synthetic install: one variant per
///     (record, row), each triangle on its own polygon's row, the SHADE remap and the world's palette, unlit materials, the
///     light keyed by the WORLD.INI world, the census notes, and the reads that must not shade. Expected rows come from an
///     independent Python walk of RG.EXE's rule (TestOutput/redguard-lit-terrain-20261010/scripts/synthetic.py), the
///     expected pixels from the literal tables below.
/// </summary>
/// <remarks>
///     <para>
///         The install: the scene reader's standard one (<see cref="RedguardSceneTestInstall.Standard" />, with terrain),
///         its WLD replaced by a flat one with one raised corner (height index 10, 160 units, at grid point (11, 21)) and
///         surface record 0 everywhere but cell (3, 5), record 1; TEXTURE.302 record 0 a 2 x 2 of indices 10, 20, 30, 40
///         and record 1 of 50, 60, 70, 80. WORLD.INI registers TEST.RGM twice: world 1 (test.COL; ambient 36, sun
///         (-63000, 30000, -10000) x 28, SHADE.000) and world 2 (dusk.COL; ambient 22, sun (-63000, 10000, -10000) x 16,
///         SHADE.028), ISLAND's worlds 1 and 28.
///     </para>
///     <para>
///         The tables: SHADE.000 row r maps index i to i + r + 1 and SHADE.028 to i + 2r + 3 (mod 256), so neither row 63
///         is the identity; test.COL entry i is (i, 255 - i, 7) and dusk.COL's (7, i, 255 - i).
///     </para>
/// </remarks>
public sealed class RedguardSceneTerrainShadingTests
{
    /// <summary>The raw (unshaded) terrain material names of the synthetic tile.</summary>
    private static readonly string[] RawTerrainMaterials = ["TEXTURE.302#0", "TEXTURE.302#1"];

    private const string Registry =
        "[world]\n" +
        "world_map[1]=maps\\TEST.RGM\nworld_palette[1]=3dart\\test.COL\nworld_world[1]=maps\\TEST.WLD\n" +
        "world_ambient[1]=36\nworld_sun[1]=-63000, 30000, -10000, 28\nworld_shade[1]=0\n" +
        "world_map[2]=maps\\TEST.RGM\nworld_palette[2]=3dart\\dusk.COL\nworld_world[2]=maps\\TEST.WLD\n" +
        "world_ambient[2]=22\nworld_sun[2]=-63000, 10000, -10000, 16\nworld_shade[2]=28\n";

    /// <summary>World 1's variants: record 0 on rows 36, 56 and 61 and unshaded, record 1 (cell (3, 5)) on row 61.</summary>
    private static readonly string[] World1Variants =
    [
        "TEXTURE.302#0 row 36", "TEXTURE.302#0 row 56", "TEXTURE.302#0 row 61", "TEXTURE.302#0 unshaded",
        "TEXTURE.302#1 row 61"
    ];

    /// <summary>World 2's variants: record 0 on rows 22, 23, 26, 29, 46 and 49, record 1 on row 26.</summary>
    private static readonly string[] World2Variants =
    [
        "TEXTURE.302#0 row 22", "TEXTURE.302#0 row 23", "TEXTURE.302#0 row 26", "TEXTURE.302#0 row 29",
        "TEXTURE.302#0 row 46", "TEXTURE.302#0 row 49", "TEXTURE.302#1 row 26"
    ];

    /// <summary>Cell (11, 21)'s corners in the document frame: a (raised 160 units), b, c and d.</summary>
    private static readonly Vector3 CornerA = new(720_896, 40_960, -15_400_960);

    private static readonly Vector3 CornerB = new(786_432, 0, -15_400_960);

    private static readonly Vector3 CornerC = new(786_432, 0, -15_335_424);

    private static readonly Vector3 CornerD = new(720_896, 0, -15_335_424);

    /// <summary>
    ///     Under world 1 the terrain draws exactly five variants, all unlit: flat ground on row 61 (SHADE.000 row 61 turns
    ///     10, 20, 30, 40 into 72, 82, 92, 102), the unshaded polygons with their raw texels (10, 20, 30, 40, not row 63's
    ///     74, 84, 94, 104), record 1 on row 61 (112, 122, 132, 142), every image over test.COL. Each (record, row) is one
    ///     material and one image however many triangles use it: 130,042 + 2 + 1 + 2 + 3 = 130,050 triangles, each texture
    ///     record decoded once (two for TEXTURE.302 beside the WALL and flat records) and each variant encoded once.
    /// </summary>
    [Fact]
    public void WorldView_DrawsOneUnlitVariantPerRecordAndRow()
    {
        var spy = new XnGineTextureTestSupport.SpyCodec();
        var document = Install().Read(ModelReadPurpose.Preview, spy,
            terrainLight: new RedguardSceneTerrainLight(1, "the test's first world"),
            cancellationToken: TestContext.Current.CancellationToken).Document;

        var terrain = Terrain(document);
        var materials = terrain.Select(primitive => document.Materials[primitive.MaterialIndex!.Value]).Distinct().ToList();
        Assert.Equal(World1Variants, materials.Select(static material => material.Name).Order(StringComparer.Ordinal));
        Assert.All(materials, static material => Assert.True(material.Unlit, material.Name));
        Assert.Equal(5, materials.Select(static material => material.Texture!.Value.ImageIndex).Distinct().Count());
        var rgb = XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), 7));
        Pixels(document, materials, "TEXTURE.302#0 row 61", [72, 82, 92, 102], rgb);
        Pixels(document, materials, "TEXTURE.302#0 unshaded", [10, 20, 30, 40], rgb);
        Pixels(document, materials, "TEXTURE.302#1 row 61", [112, 122, 132, 142], rgb);
        Assert.Equal(130_042, Triangles(document, terrain, "TEXTURE.302#0 row 61").Count);
        Assert.Equal(2, Triangles(document, terrain, "TEXTURE.302#1 row 61").Count);
        Assert.Equal(2, Triangles(document, terrain, "TEXTURE.302#0 row 36").Count);
        Assert.Equal(3, Triangles(document, terrain, "TEXTURE.302#0 unshaded").Count);
        Assert.All(terrain, static primitive => Assert.InRange(primitive.Vertices.Count, 3,
            RedguardSceneTerrainShading.MaximumVerticesPerPrimitive));
        Assert.Equal(4, spy.TextureDecodes);
        Assert.Equal(7, spy.Encodes);
    }

    /// <summary>
    ///     Each triangle takes its own polygon's row: cell (11, 21) is nonplanar, so RG.EXE draws (a, d, c) and (a, c, b).
    ///     Under world 1 they land on row 56 and unshaded; under world 2 on rows 23 and 46, where one averaged normal per
    ///     quad would put both on row 34, which no material carries.
    /// </summary>
    [Fact]
    public void WorldView_ShadesEachTriangle_NotEachQuad()
    {
        var token = TestContext.Current.CancellationToken;
        var day = Install().Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(1, "day"),
            cancellationToken: token).Document;
        var dusk = Install().Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(2, "dusk"),
            cancellationToken: token).Document;

        var adc = new[] { CornerA, CornerD, CornerC };
        var acb = new[] { CornerA, CornerC, CornerB };
        Assert.Equal(adc, Assert.Single(Triangles(day, Terrain(day), "TEXTURE.302#0 row 56")));
        Assert.Contains(Triangles(day, Terrain(day), "TEXTURE.302#0 unshaded"), triangle => triangle.SequenceEqual(acb));
        Assert.Equal(adc, Assert.Single(Triangles(dusk, Terrain(dusk), "TEXTURE.302#0 row 23")));
        Assert.Equal(acb, Assert.Single(Triangles(dusk, Terrain(dusk), "TEXTURE.302#0 row 46")));
        Assert.DoesNotContain(dusk.Materials, static material => material.Name == "TEXTURE.302#0 row 34");
    }

    /// <summary>
    ///     The world, not the WLD, keys the light: the same map and WLD read for world 2 draws seven variants, flat ground on
    ///     row 26 through SHADE.028 (10, 20, 30, 40 become 65, 75, 85, 95) over world 2's own palette, dusk.COL, not the
    ///     plan world's test.COL.
    /// </summary>
    [Fact]
    public void WorldView_KeysTheLightByTheWorld_NotTheTerrain()
    {
        var document = Install().Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(2, "dusk"),
            cancellationToken: TestContext.Current.CancellationToken).Document;

        var materials = Terrain(document).Select(primitive => document.Materials[primitive.MaterialIndex!.Value])
            .Distinct().ToList();
        Assert.Equal(World2Variants, materials.Select(static material => material.Name).Order(StringComparer.Ordinal));
        Pixels(document, materials, "TEXTURE.302#0 row 26", [65, 75, 85, 95],
            XnGineTestTextureBuilder.Rgb768(static i => (7, (byte)i, (byte)(255 - i))));
    }

    /// <summary>
    ///     The notes: the terrain row carries the world, its light, the census as RG.EXE counts polygons (65,029: 65,021
    ///     planar and 8 triangles of the 4 nonplanar cells; rows 36 x 2, 56 x 1, 61 x 65,023, 3 unshaded), no wrapped
    ///     polygon, 5 variants and the haze left out; the scene diagnostic says the same, and the raw-texel note is absent.
    /// </summary>
    [Fact]
    public void WorldView_NotesTheWorldTheCensusAndTheHaze()
    {
        var document = Install().Read(ModelReadPurpose.Preview,
            terrainLight: new RedguardSceneTerrainLight(1, "the first of the worlds that register TEST (1, 2)"),
            cancellationToken: TestContext.Current.CancellationToken).Document;

        var shading = TerrainRow(document).GetProperty("shading");
        Assert.Equal(1, shading.GetProperty("world").GetInt32());
        Assert.Equal(36, shading.GetProperty("ambient").GetInt32());
        Assert.Equal(28, shading.GetProperty("brightness").GetInt32());
        Assert.Equal("SHADE.000", shading.GetProperty("shade").GetProperty("name").GetString());
        Assert.Equal("test.COL", shading.GetProperty("palette").GetProperty("name").GetString());
        Assert.Equal(65_029, shading.GetProperty("polygons").GetInt32());
        Assert.Equal(65_027, shading.GetProperty("facingSun").GetInt32());
        Assert.Equal(0, shading.GetProperty("wrapped").GetInt32());
        Assert.Equal(3, shading.GetProperty("unshaded").GetInt32());
        Assert.Equal(65_023, shading.GetProperty("polygonRows").GetProperty("61").GetInt32());
        Assert.Equal(1, shading.GetProperty("polygonRows").GetProperty("56").GetInt32());
        Assert.Equal(130_050, shading.GetProperty("triangles").GetInt32());
        Assert.Equal(5, shading.GetProperty("variants").GetInt32());
        var note = Text(Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShaded));
        Assert.Contains("WORLD.INI world 1: ambient 36, sun (-63000, 30000, -10000) brightness 28, SHADE.000", note,
            StringComparison.Ordinal);
        Assert.Contains("the first of the worlds that register TEST (1, 2)", note, StringComparison.Ordinal);
        Assert.Contains("65,029 polygons", note, StringComparison.Ordinal);
        Assert.Contains("unshaded 3", note, StringComparison.Ordinal);
        Assert.Contains("haze is not drawn", note, StringComparison.Ordinal);
        Assert.DoesNotContain(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShadeUnavailable);
    }

    /// <summary>
    ///     Flats are full-bright in every read (RG.EXE never shades a retail flat); the statics keep their lit material, as
    ///     their lighting was not traced; and without a light the terrain keeps one lit material per record with the raw
    ///     texels, as a conversion writes it.
    /// </summary>
    [Fact]
    public void Flats_AreUnlitInEveryRead_StaticsAndTheUnlightedTerrainAreNot()
    {
        var token = TestContext.Current.CancellationToken;
        var conversion = Install().Read(ModelReadPurpose.Conversion, cancellationToken: token).Document;
        var view = Install().Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(1, "day"),
            cancellationToken: token).Document;

        foreach (var document in new[] { conversion, view })
        {
            Assert.True(MaterialOf(document, "flat:0").Unlit);
            Assert.False(MaterialOf(document, "static:0").Unlit);
        }

        var raw = Terrain(conversion).Select(primitive => conversion.Materials[primitive.MaterialIndex!.Value]).Distinct()
            .ToList();
        Assert.Equal(RawTerrainMaterials, raw.Select(static material => material.Name).Order());
        Assert.All(raw, static material => Assert.False(material.Unlit));
        Assert.DoesNotContain(conversion.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShaded);
    }

    /// <summary>
    ///     A terrain light is a world view's presentation: a conversion or an inspection that carries one is refused, so an
    ///     export can never bake the light in.
    /// </summary>
    [Fact]
    public void ConversionAndInspection_RefuseATerrainLight()
    {
        var token = TestContext.Current.CancellationToken;
        var light = new RedguardSceneTerrainLight(1, "day");

        Assert.Throws<ArgumentException>(() =>
            Install().Read(ModelReadPurpose.Conversion, terrainLight: light, cancellationToken: token));
        Assert.Throws<ArgumentException>(() =>
            Install().Read(ModelReadPurpose.Inspection, terrainLight: light, cancellationToken: token));
    }

    /// <summary>
    ///     A light that cannot be applied leaves the raw texels and says why: a world WORLD.INI does not declare, and a
    ///     world whose SHADE table is missing.
    /// </summary>
    [Fact]
    public void UnavailableLight_KeepsTheRawTexels_AndSaysWhy()
    {
        var token = TestContext.Current.CancellationToken;
        var undeclared = Install().Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(3, "none"),
            cancellationToken: token).Document;
        var install = Install();
        install.Files.Remove("3dart/SHADE.000");
        var missing = install.Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(1, "day"),
            cancellationToken: token).Document;

        Assert.Contains("WORLD.INI declares no world 3", Unavailable(undeclared), StringComparison.Ordinal);
        Assert.Contains("SHADE.000 does not load", Unavailable(missing), StringComparison.Ordinal);
        foreach (var document in new[] { undeclared, missing })
        {
            Assert.Equal(RawTerrainMaterials, Terrain(document)
                .Select(primitive => document.Materials[primitive.MaterialIndex!.Value].Name).Distinct().Order());
            Assert.DoesNotContain(document.Diagnostics,
                static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShaded);
        }
    }

    /// <summary>The install (see the type remarks).</summary>
    private static RedguardSceneTestInstall Install()
    {
        var install = RedguardSceneTestInstall.Standard(terrain: true);
        install.Files[RedguardSceneTestInstall.RegistryPath] = Encoding.ASCII.GetBytes(Registry);
        install.Files[RedguardSceneTestInstall.TerrainPath] = RedguardWorldTestData.Wld(
            static (x, z) => (x, z) is (11, 21) ? (byte)10 : (byte)0,
            static (x, z) => (x, z) is (3, 5) ? (byte)1 : (byte)0);
        install.Files["3dart/TEXTURE.302"] = XnGineTestTextureBuilder.TextureFile("Landscape",
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[10, 20, 30, 40]]),
            new XnGineTestTextureBuilder.TextureRecord(2, 2, [[50, 60, 70, 80]])).Bytes;
        install.Files["3dart/SHADE.000"] =
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + row + 1) & 0xFF));
        install.Files["3dart/SHADE.028"] =
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + 2 * row + 3) & 0xFF));
        install.Files["3dart/dusk.COL"] = XnGineTestTextureBuilder.ColFile(
            XnGineTestTextureBuilder.Rgb768(static i => (7, (byte)i, (byte)(255 - i))));
        return install;
    }

    /// <summary>The terrain's primitives: the mesh of the node under the <c>terrain</c> placement's helper root.</summary>
    private static IReadOnlyList<ScenePrimitive> Terrain(ModelDocument document)
    {
        var helper = Assert.Single(document.Nodes, static node => node.Name == "terrain");
        return document.Meshes[document.Nodes[Assert.Single(helper.Children)].MeshIndex!.Value].Primitives;
    }

    /// <summary>Every triangle, as its three positions in drawn order, of the terrain primitives drawing one material.</summary>
    private static List<Vector3[]> Triangles(ModelDocument document, IReadOnlyList<ScenePrimitive> terrain, string material)
    {
        var triangles = new List<Vector3[]>();
        foreach (var primitive in terrain.Where(candidate =>
                     document.Materials[candidate.MaterialIndex!.Value].Name == material))
        {
            for (var k = 0; k < primitive.Indices.Count; k += 3)
            {
                triangles.Add([
                    primitive.Vertices[primitive.Indices[k]].Position,
                    primitive.Vertices[primitive.Indices[k + 1]].Position,
                    primitive.Vertices[primitive.Indices[k + 2]].Position
                ]);
            }
        }

        return triangles;
    }

    /// <summary>The variant's image is an indexed PNG of exactly these indices over exactly this palette.</summary>
    private static void Pixels(ModelDocument document, IReadOnlyList<SceneMaterial> materials, string name, byte[] indices,
        byte[] rgb)
    {
        var material = Assert.Single(materials, candidate => candidate.Name == name);
        var png = document.Images[material.Texture!.Value.ImageIndex].CopyContent();
        Assert.Equal(indices, XnGineTextureTestSupport.Indices(png));
        Assert.Equal(rgb, XnGineTextureTestSupport.Plte(png));
        Assert.False(XnGineTextureTestSupport.HasTransparency(png));
    }

    private static SceneMaterial MaterialOf(ModelDocument document, string placement)
    {
        var root = Assert.Single(document.Nodes, candidate => candidate.Name == placement);
        var node = document.Nodes[Assert.Single(root.Children)];
        return document.Materials[document.Meshes[node.MeshIndex!.Value].Primitives[0].MaterialIndex!.Value];
    }

    private static JsonElement TerrainRow(ModelDocument document)
    {
        var row = Assert.Single(document.NativeStates, static state => state.Kind == RedguardSceneTerrain.TerrainKind);
        return JsonDocument.Parse(row.PayloadJson).RootElement.Clone();
    }

    private static string Unavailable(ModelDocument document)
    {
        return Text(Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShadeUnavailable));
    }

    /// <summary>A diagnostic's raw message, resolved through Shared's catalog (DocumentText has no ToString override).</summary>
    private static string Text(SceneDiagnostic diagnostic)
    {
        return diagnostic.Message.Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }
}
