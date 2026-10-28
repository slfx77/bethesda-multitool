using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Text;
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
///     The world view's terrain drawn by Shared palette light programs (palette light Stage A, adoption 7.1) through the
///     Redguard scene reader on the synthetic install of <see cref="RedguardSceneTerrainShadingTests" />: one programmed
///     material per record over the raw texels, each triangle's row in a Face stream, the environment published once, the
///     SHADE remap, RawFrom 63 and the HAZE pointer evaluated by Shared's reference evaluator on hand-built tables.
/// </summary>
/// <remarks>
///     <para>
///         The install adds <c>3dart/HAZE.000</c> (WORLD.INI declares no <c>world_haze</c>, which reads 0, as RG.EXE's sky
///         reads it): row r maps index i to i + 3r + 5 (mod 256), so no row is the identity. SHADE.000 row r maps i to
///         i + r + 1, test.COL entry i is (i, 255 - i, 7).
///     </para>
///     <para>
///         The expected rows are the variant test's, from an independent Python walk of RG.EXE's rule
///         (TestOutput/redguard-lit-terrain-20261010/scripts/synthetic.py): under world 1, 130,044 triangles on row 61
///         (130,042 on record 0, 2 on record 1), 2 on row 36, cell (11, 21)'s (a, d, c) on row 56 and 3 unshaded, (a, c, b)
///         among them. The expected colors follow from the tables above by hand.
///     </para>
/// </remarks>
public sealed class RedguardScenePaletteLightTests
{
    private const string Registry =
        "[world]\n" +
        "world_map[1]=maps\\TEST.RGM\nworld_palette[1]=3dart\\test.COL\nworld_world[1]=maps\\TEST.WLD\n" +
        "world_ambient[1]=36\nworld_sun[1]=-63000, 30000, -10000, 28\nworld_shade[1]=0\n";

    /// <summary>Cell (11, 21)'s corners in the document frame: a (raised 160 units), b, c and d.</summary>
    private static readonly Vector3 CornerA = new(720_896, 40_960, -15_400_960);

    private static readonly Vector3 CornerB = new(786_432, 0, -15_400_960);

    private static readonly Vector3 CornerC = new(786_432, 0, -15_335_424);

    private static readonly Vector3 CornerD = new(720_896, 0, -15_335_424);

    /// <summary>
    ///     One programmed material per record, each over the record's raw frame 0 (10, 20, 30, 40 and 50, 60, 70, 80) on
    ///     test.COL, naming the one published environment; the environment is published once and the document passes
    ///     Shared's document check against it. ⛔ Near miss: the variants' names (TEXTURE.302#0 row 61) are absent, and the
    ///     check against no environment names the material and the id.
    /// </summary>
    [Fact]
    public void WorldView_DrawsOneProgrammedMaterialPerRecord_AndPublishesItsEnvironment()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(published);

        var environment = Assert.Single(published);
        var materials = Terrain(document).Select(primitive => document.Materials[primitive.MaterialIndex!.Value])
            .Distinct().ToList();
        Assert.Equal(new[] { "TEXTURE.302#0 scape light", "TEXTURE.302#1 scape light" },
            materials.Select(static material => material.Name).Order(StringComparer.Ordinal));
        Assert.All(materials, material =>
        {
            var program = material.Source?.PaletteLight;
            Assert.NotNull(program);
            Assert.Equal(environment.Id, program.Environment);
            Assert.Equal(RedguardScenePaletteLight.RawFromRow, program.Row.RawFrom);
            Assert.Equal(RedguardScenePaletteLight.ShadeTableId, program.RowTable);
            Assert.Equal(ScenePaletteLightPostKind.IndexRemapByPointer, program.Post!.Kind);
            Assert.True(material.Unlit, material.Name);
        });
        var rgb = XnGineTestTextureBuilder.Rgb768(static i => ((byte)i, (byte)(255 - i), 7));
        Pixels(document, materials, "TEXTURE.302#0 scape light", [10, 20, 30, 40], rgb);
        Pixels(document, materials, "TEXTURE.302#1 scape light", [50, 60, 70, 80], rgb);
        Assert.DoesNotContain(document.Materials, static material => material.Name == "TEXTURE.302#0 row 61");
        Assert.Empty(ScenePaletteLightValidation.CheckDocument(document,
            id => id == environment.Id ? environment : null));
        var unresolved = ScenePaletteLightValidation.CheckDocument(document, static _ => null);
        Assert.NotEmpty(unresolved);
        Assert.Contains(unresolved, problem => problem.Contains(environment.Id, StringComparison.Ordinal));
    }

    /// <summary>
    ///     Each triangle carries its own polygon's row in the Face stream, on the builder's own welded vertices: (a, d, c)
    ///     row 56 and (a, c, b) 63 (unshaded), and the histogram over every triangle is the variants' (61 x 130,044, 36 x 2,
    ///     56 x 1, 63 x 3). ⛔ Near miss: one averaged normal per quad would put both triangles of cell (11, 21) on one row.
    /// </summary>
    [Fact]
    public void WorldView_CarriesEachTrianglesRowInAFaceStream()
    {
        var document = Read([]);
        var histogram = new SortedDictionary<int, int>();
        int? adc = null;
        int? acb = null;
        foreach (var primitive in Terrain(document))
        {
            var stream = Assert.Single(primitive.Attributes);
            Assert.Equal(RedguardScenePaletteLight.RowStream, stream.Name);
            Assert.Equal(SceneAttributeDomain.Face, stream.Domain);
            Assert.Equal(primitive.Indices.Count / 3, stream.Count);
            Assert.NotNull(primitive.Faces);
            Assert.Equal(primitive.Indices, primitive.Faces.CornerIndices);
            for (var t = 0; t < stream.Count; t++)
            {
                var row = BinaryPrimitives.ReadInt32LittleEndian(stream.GetTupleBytes(t));
                histogram[row] = histogram.GetValueOrDefault(row) + 1;
                var corners = new[]
                {
                    primitive.Vertices[primitive.Indices[3 * t]].Position,
                    primitive.Vertices[primitive.Indices[3 * t + 1]].Position,
                    primitive.Vertices[primitive.Indices[3 * t + 2]].Position
                };
                if (corners.SequenceEqual([CornerA, CornerD, CornerC])) adc = row;
                if (corners.SequenceEqual([CornerA, CornerC, CornerB])) acb = row;
            }
        }

        Assert.Equal(56, adc);
        Assert.Equal(63, acb);
        Assert.Equal(new SortedDictionary<int, int> { [36] = 2, [56] = 1, [61] = 130_044, [63] = 3 }, histogram);
    }

    /// <summary>
    ///     The program over Shared's reference evaluator: texel 10 on row 61 is SHADE.000's 72 at view depth 3,032 (not
    ///     hazed: the haze starts beyond 3,032), HAZE row 62 of it, 7, at 3,033, and HAZE row 0, 77, at 3,800 and beyond; on
    ///     row 63 the raw texel 10 at 3,032, and beyond it the raw texel hazed too, as RG.EXE's post-pass runs on every
    ///     span: HAZE row 62 of 10 at 3,033 is (10 + 186 + 5) &amp; 0xFF = 201. ⛔ Near misses: hazing from 3,031 would draw
    ///     7 at 3,032; the SHADE table's own row 63 would draw 74; a post skipped for raw rows would leave 10 at 3,033.
    /// </summary>
    [Fact]
    public void Program_ShadesThenHazesAsRgExe()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        var document = Read(published);
        var environment = Assert.Single(published);
        var program = document.Materials.Select(static material => material.Source?.PaletteLight)
            .OfType<ScenePaletteLightProgram>().First();
        var evaluator = new ScenePaletteLightEvaluator(environment);

        Assert.Equal(Entry(72), Shade(evaluator, program, 10, 61, 3_032));
        Assert.Equal(Entry(7), Shade(evaluator, program, 10, 61, 3_033));
        Assert.Equal(Entry(77), Shade(evaluator, program, 10, 61, 3_800));
        Assert.Equal(Entry(77), Shade(evaluator, program, 10, 61, 9_000));
        Assert.Equal(Entry(10), Shade(evaluator, program, 10, 63, 3_032));
        Assert.Equal(Entry(201), Shade(evaluator, program, 10, 63, 3_033));
        Assert.NotEqual(Entry(10), Shade(evaluator, program, 10, 63, 3_033));
        Assert.NotEqual(Entry(7), Shade(evaluator, program, 10, 61, 3_032));
        Assert.NotEqual(Entry(74), Shade(evaluator, program, 10, 63, 3_032));
    }

    /// <summary>
    ///     The engine frame is RG.EXE's world units, +Y down: the document's Q x 256 undone, a similarity of scale 1/256, so
    ///     the haze reads the drawn depth in world units; corner a is world (2816, -160, 60160). ⛔ Near miss: the inverse
    ///     scale (256) would start the haze 65,536 times too near.
    /// </summary>
    [Fact]
    public void Environment_MapsTheDocumentToRgExeWorldUnits()
    {
        var published = new List<ScenePaletteLightEnvironment>();
        _ = Read(published);
        var environment = Assert.Single(published);

        Assert.Equal(1 / 256d, environment.EngineScale, 12);
        Assert.Equal(new Vector3(2_816, -160, 60_160), environment.ToEngine(CornerA));
        Assert.Equal(RedguardScenePaletteLight.RuleId, environment.Revision);
        Assert.Equal(2, environment.Images.Count);
    }

    /// <summary>
    ///     A requested program that cannot be built (no HAZE table) leaves the variants and the scene note says why, and
    ///     nothing is published. ⛔ Near miss: programs without their HAZE table would name tables the environment lacks.
    /// </summary>
    [Fact]
    public void AMissingHazeTable_KeepsTheVariants_AndSaysWhy()
    {
        var install = Install();
        install.Files.Remove("3dart/HAZE.000");
        var published = new List<ScenePaletteLightEnvironment>();
        var document = install.Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(1, "day")
        {
            PublishPaletteLight = published.Add
        }, cancellationToken: TestContext.Current.CancellationToken).Document;

        Assert.Empty(published);
        Assert.Contains(document.Materials, static material => material.Name == "TEXTURE.302#0 row 61");
        Assert.DoesNotContain(document.Materials, static material => material.Source?.PaletteLight is not null);
        var note = Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == RedguardSceneDiagnostics.TerrainShaded).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
        Assert.Contains("palette light programs were requested and are not drawn: world 1's HAZE.000 does not load",
            note, StringComparison.Ordinal);
    }

    /// <summary>The install, with the HAZE table (see the type remarks).</summary>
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
        install.Files["3dart/HAZE.000"] =
            RedguardScapeShadingTests.ShadeBytes(static (row, index) => (byte)((index + 3 * row + 5) & 0xFF));
        return install;
    }

    /// <summary>Reads the install as the world view reads it, collecting the published environments.</summary>
    private static ModelDocument Read(List<ScenePaletteLightEnvironment> published)
    {
        return Install().Read(ModelReadPurpose.Preview, terrainLight: new RedguardSceneTerrainLight(1, "day")
        {
            PublishPaletteLight = published.Add
        }, cancellationToken: TestContext.Current.CancellationToken).Document;
    }

    /// <summary>The terrain's primitives: the mesh of the node under the <c>terrain</c> placement's helper root.</summary>
    private static IReadOnlyList<ScenePrimitive> Terrain(ModelDocument document)
    {
        var helper = Assert.Single(document.Nodes, static node => node.Name == "terrain");
        return document.Meshes[document.Nodes[Assert.Single(helper.Children)].MeshIndex!.Value].Primitives;
    }

    /// <summary>The base image is an indexed PNG of exactly these raw indices over exactly this palette.</summary>
    private static void Pixels(ModelDocument document, IReadOnlyList<SceneMaterial> materials, string name,
        byte[] indices, byte[] rgb)
    {
        var material = Assert.Single(materials, candidate => candidate.Name == name);
        var png = document.Images[material.Texture!.Value.ImageIndex].CopyContent();
        Assert.Equal(indices, XnGineTextureTestSupport.Indices(png));
        Assert.Equal(rgb, XnGineTextureTestSupport.Plte(png));
    }

    /// <summary>The evaluator's color for a texel on a row at an engine view depth.</summary>
    private static ScenePaletteEntry? Shade(ScenePaletteLightEvaluator evaluator, ScenePaletteLightProgram program,
        int texel, int row, float depth)
    {
        var point = new ScenePaletteLightPoint(Vector3.Zero, depth, Vector3.Zero, (_, _) => row);
        return evaluator.Shade(program, texel, point, 0);
    }

    /// <summary>test.COL entry i: (i, 255 - i, 7), opaque.</summary>
    private static ScenePaletteEntry Entry(int index)
    {
        return new ScenePaletteEntry((byte)index, (byte)(255 - index), 7, 255);
    }
}
