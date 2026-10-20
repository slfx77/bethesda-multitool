using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Formats.Png;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneTestSupport;
using Ground = BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel.BosLevelSceneGroundFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The S7 collision layer on the synthetic level with ground (<see cref="BosLevelSceneGroundFixture" />): the ground
///     records as terraced height-field meshes under the <c>scene.collision</c> root, the surface they draw against the
///     point query, the rival sample centres, the highest-match choice kept in the native rows, the diagnostics and the
///     census; and, since the assets preview rework's package B0b, how the layer is drawn: class-colored outlines
///     with a view-depth offset (design v2 section 8.2). Each rule is checked against the rival reading it rules out.
/// </summary>
public sealed class BosLevelSceneGroundTests
{
    private static readonly string[] RowKinds =
    [
        BosLevelSceneNativeState.LevelKind, BosLevelSceneNativeState.WorldKind, BosLevelSceneNativeState.ElementsKind,
        BosLevelSceneNativeState.GeometryKind, BosLevelSceneNativeState.TexturesKind, BosLevelSceneNativeState.PassesKind,
        BosLevelSceneNativeState.AlphaKind, BosLevelSceneNativeState.AlphaElementsKind,
        BosLevelSceneLightingNativeState.LightingKind, BosLevelSceneLightingNativeState.LightingElementsKind,
        BosLevelSceneNativeState.WaterKind, BosLevelSceneNativeState.PlacementsKind,
        BosLevelSceneObjectNativeState.ObjectsKind, BosLevelSceneObjectNativeState.DocumentsKind,
        BosLevelSceneGroundNativeState.GroundKind, BosLevelSceneGroundNativeState.RecordsKind,
        BosLevelSceneGroundNativeState.PlacementsKind
    ];

    /// <summary>The three drawn ground records, typed by the reader.</summary>
    private static readonly int[] DrawnRecords = [0, 1, 2];

    /// <summary>
    ///     ⚑ The collision layer: <c>scene.collision</c> (default-off) holds one node, <c>collision</c>, under the
    ///     composer's <c>ground</c> helper root; its children are the three drawn records' nodes, each placing its patch's
    ///     mesh (records 0 and 2 the same terraced mesh); the empty-patch record 3 and the disabled record 4 have none. The
    ///     terraced mesh holds four rectangles: three walkable (heights 0 and 8, two rows tall, and 16) and the obstruction
    ///     sample, each four vertices and two triangles, in two primitives on the shared double-sided ground materials.
    ///     ⛔ Control: a vertex per sample (the interpolated reading) would hold six vertices, not sixteen.
    /// </summary>
    [Fact]
    public void Read_DrawsTheDrawableRecordsAsTerracedMeshesUnderTheCollisionLayer()
    {
        var document = Read(Ground.Files()).Document;
        var collision = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Collision));
        Assert.False(collision.DefaultOn);
        var root = Assert.Single(collision.Members);
        Assert.Equal(BosLevelSceneGround.RootNodeName, document.Nodes[root].Name);
        Assert.Equal(["ground:0", "ground:1", "ground:2"],
            document.Nodes[root].Children.Select(child => document.Nodes[child].Name));
        var helper = NodeIndex(document, BosLevelSceneComposition.GroundIdentity);
        Assert.Contains(root, document.Nodes[helper].Children);
        Assert.Contains(helper, document.Scenes[document.DefaultSceneIndex].RootNodeIndices);
        Assert.DoesNotContain(document.Nodes, static node => node.Name is "ground:3" or "ground:4");

        var offsets = Ground.World().PatchOffsets;
        var terraced = Node(document, "ground:0").MeshIndex!.Value;
        Assert.Equal(terraced, Node(document, "ground:2").MeshIndex);
        Assert.Equal(BosLevelSceneGround.PatchName(offsets[Ground.TerracedPatch]), document.Meshes[terraced].Name);
        var primitives = document.Meshes[terraced].Primitives;
        Assert.Equal([BosLevelSceneGround.WalkableMaterialName, BosLevelSceneGround.ObstructionMaterialName],
            primitives.Select(static primitive => primitive.Name));
        Assert.Equal((12, 18), (primitives[0].Vertices.Count, primitives[0].Indices.Count));
        Assert.Equal((4, 6), (primitives[1].Vertices.Count, primitives[1].Indices.Count));
        Assert.All(primitives, primitive =>
        {
            var material = document.Materials[primitive.MaterialIndex!.Value];
            Assert.Equal(primitive.Name, material.Name);
            Assert.True(material.DoubleSided);
            Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode);
        });
        Assert.Equal([0f, 8f, 16f], primitives[0].Vertices.Select(static v => v.Position.Z).Distinct().Order());
        Assert.All(primitives[1].Vertices, static v => Assert.Equal(16f, v.Position.Z));

        // ⛔ The interpolated reading: one vertex per sample.
        Assert.NotEqual(Ground.Tables.Patches[Ground.TerracedPatch].Samples.Count,
            primitives.Sum(static primitive => primitive.Vertices.Count));
        var flat = document.Meshes[Node(document, "ground:1").MeshIndex!.Value];
        Assert.Equal(BosLevelSceneGround.PatchName(offsets[Ground.FlatPatch]), flat.Name);
        Assert.Equal(4, Assert.Single(flat.Primitives).Vertices.Count);
    }

    /// <summary>
    ///     ⚑ Each record's node is the exact inverse of the query's local frame: record 0 maps local (u, v, h) to (100 + u,
    ///     40 + v, 5 + h), so the terraced mesh's far corner (12, 8, 16) lands on its rectangle's corner (112, 48, 21);
    ///     record 2's flag bit 0 mirrors it, determinant -1, (u, v) to (200 + u, 60 - v).
    ///     ⛔ Control: placing record 2 without the mirror puts its corner (12, 8) at (212, 68), outside its rectangle
    ///     (y 52 to 60).
    /// </summary>
    [Fact]
    public void Read_PlacesEachRecordByTheInverseOfItsLocalFrame()
    {
        var document = Read(Ground.Files()).Document;
        var first = World(document, NodeIndex(document, "ground:0"));
        var mirrored = World(document, NodeIndex(document, "ground:2"));

        Assert.Equal(new Vector3(112, 48, 21), Vector3.Transform(new Vector3(12, 8, 16), first));
        Assert.Equal(1f, first.GetDeterminant(), 5);
        Assert.Equal(-1f, mirrored.GetDeterminant(), 5);
        Assert.Equal(new Vector3(212, 52, 16), Vector3.Transform(new Vector3(12, 8, 16), mirrored));

        // ⛔ The same corner unmirrored.
        Assert.Equal(new Vector3(212, 68, 16),
            Vector3.Transform(new Vector3(12, 8, 16), Matrix4x4.CreateTranslation(200, 60, 0)));
    }

    /// <summary>
    ///     ⚑ The drawn surface IS the point query's: at the centre of every drawn record's sample cell and under every
    ///     placement, the highest drawn terrace answers what the point query (<c>BosGroundQuery.Highest</c>) answers,
    ///     record 1's 25 over record 0's 5 included.
    ///     ⛔ Controls: terraces centred at 4 i (shifted by -2) answer 21 where the query answers 13, at (106.5, 41), and
    ///     terraces centred at 4 i + 4 (shifted by +2) answer nothing where the query answers 5, at (101.5, 45).
    /// </summary>
    [Fact]
    public void Read_TheDrawnSurfaceIsThePointQuerysAndTheRivalCentresAreNot()
    {
        var document = Read(Ground.Files()).Document;
        var world = Ground.ParsedWorld();
        var probes = new List<Vector2>();
        foreach (var record in world.Ground.Records.Where(static r => r.Index is 0 or 1 or 2))
        {
            var patch = world.Ground.PatchAt(record.PatchOffset);
            for (var row = 0; row < patch.Height; row++)
            {
                for (var column = 0; column < patch.Width; column++)
                {
                    var (x, y) = BosLevelSceneGround.ToWorld(record, 4 * (patch.X0 + column) + 2,
                        4 * (patch.Y0 + row) + 2);
                    probes.Add(new Vector2((float)x, (float)y));
                }
            }
        }

        probes.AddRange(Ground.Placements.Skip(4).Select(static p => new Vector2(p.X, p.Y)));
        Assert.Equal(16, probes.Count);
        Assert.All(probes, probe => Assert.Equal(BosGroundQuery.Highest(world, probe.X, probe.Y),
            Surface(document, probe, 0)));
        Assert.Equal(25, Surface(document, new Vector2(102, 42), 0));

        Assert.Equal(13, BosGroundQuery.Highest(world, 106.5f, 41));
        Assert.Equal(21, Surface(document, new Vector2(106.5f, 41), -2));
        Assert.Equal(5, BosGroundQuery.Highest(world, 101.5f, 45));
        Assert.Null(Surface(document, new Vector2(101.5f, 45), 2));
    }

    /// <summary>
    ///     ⚑ The highest-match choice stays in the native rows: under the first ground placement the query matches record 0
    ///     (5) and record 1 (25), in list order, and answers 25; the record rows give each record's outcome, node and frame;
    ///     the ground row the grid, the cell lists, the patches and the totals.
    ///     ⛔ Control: the lowest match, 5, is 20 below the placement's stored z.
    /// </summary>
    [Fact]
    public void Read_KeepsTheHighestMatchChoiceInTheNativeRows()
    {
        var document = Read(Ground.Files()).Document;

        Assert.Equal(RowKinds, document.NativeStates.Select(static row => row.Kind));
        var placements = Row(document, BosLevelSceneGroundNativeState.PlacementsKind)["placements"]!.AsArray();
        Assert.Equal(7, placements.Count);
        var onTop = placements[4]!.AsArray();
        Assert.Equal(25, onTop[4]!.GetValue<int>());
        Assert.Equal(25, onTop[5]!.GetValue<int>());
        Assert.Equal("[[0,5],[1,25]]", onTop[6]!.ToJsonString());
        Assert.Equal(21, placements[5]![4]!.GetValue<int>());
        Assert.Equal(8, placements[6]![4]!.GetValue<int>());
        Assert.Null(placements[0]![4]);
        Assert.NotEqual(25, onTop[6]!.AsArray().Min(static match => match![1]!.GetValue<int>()));

        var records = Row(document, BosLevelSceneGroundNativeState.RecordsKind)["records"]!.AsArray();
        Assert.Equal(["Drawn", "Drawn", "Drawn", "EmptyPatch", "Disabled"],
            records.Select(static row => row![1]!.GetValue<string>()));
        Assert.Equal(-1d, records[2]![9]!.GetValue<double>());
        Assert.Null(records[3]![2]);
        var ground = Row(document, BosLevelSceneGroundNativeState.GroundKind);
        Assert.Equal(2, ground["cellLists"]!.AsArray().Count);
        Assert.Equal(3, ground["patches"]!.AsArray().Count);
        Assert.Equal(5L, ground["totals"]!["rectangles"]!.GetValue<long>());
        Assert.Equal(20L, ground["totals"]!["vertices"]!.GetValue<long>());
        Assert.Equal(NodeIndex(document, BosLevelSceneGround.RootNodeName), ground["root"]!.GetValue<int>());
    }

    /// <summary>
    ///     ⚑ The diagnostics: the collision code counts the drawn records, rectangles, vertices and the mirrored record and
    ///     names the two not drawn; the query code states how the placements stand on the query (two within 0.5, one
    ///     within 8, four without ground; one where two heights match, at the highest) and its query arithmetic; the extent
    ///     code names record 1, whose patch reaches one unit past its rectangle.
    /// </summary>
    [Fact]
    public void Read_RaisesTheCollisionQueryAndExtentDiagnostics()
    {
        var document = Read(Ground.Files()).Document;
        var codes = document.Diagnostics.Select(static d => d.Code).ToList();

        Assert.Equal(codes.Distinct(StringComparer.Ordinal), codes);
        Assert.Equal(SceneDiagnosticSeverity.Information, Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == BosLevelSceneGroundDiagnostics.Query).Severity);
        Assert.Equal(SceneDiagnosticSeverity.Warning, Assert.Single(document.Diagnostics,
            static diagnostic => diagnostic.Code == BosLevelSceneDiagnostics.Collision).Severity);
        var collision = Diagnostic(document, BosLevelSceneDiagnostics.Collision);
        Assert.StartsWith(
            "3 of 5 ground records drawn as the default-off scene.collision layer over 2 patch mesh(es): 5 terraced " +
            "rectangles (4 walkable, 1 obstruction, 0 floor-search skip), 20 vertices, 10 triangles; 1 mirrored record(s)",
            collision, StringComparison.Ordinal);
        Assert.Contains("2 not drawn: record 3: its patch at", collision, StringComparison.Ordinal);
        Assert.Contains("record 4: flag bit 1 is set", collision, StringComparison.Ordinal);
        var query = Diagnostic(document, BosLevelSceneGroundDiagnostics.Query);
        Assert.StartsWith(
            "the point query under the 7 placements: the stored z within 0.5 of its answer at 2, within 8 at 1, farther " +
            "at 0, no ground at 4; 1 stand where two or more heights match and the query takes the highest (the stored z " +
            "sits at the highest on 1, at a lower match only on 0); rounding toward zero and IEEE rounding to nearest " +
            "answer differently at 0", query, StringComparison.Ordinal);
        Assert.Contains("The query uses toward-zero arithmetic on both platforms.", query, StringComparison.Ordinal);
        Assert.StartsWith("1 drawn ground record(s) draw a patch reaching past their rectangle (at most 1 units; 0 sample",
            Diagnostic(document, BosLevelSceneGroundDiagnostics.Extent), StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The census adds the five ground records (three typed, two native with their reasons) and types the two drawn
    ///     patches and the record table; the empty patch, the two cell lists and the cell table stay native: 35 elements,
    ///     23 typed, 12 native only.
    /// </summary>
    [Fact]
    public void Read_ClassifiesEveryGroundRecordAndRegionOnce()
    {
        var coverage = Read(Ground.Files()).Coverage;
        var offsets = Ground.World().PatchOffsets;

        Assert.Equal((35, 23, 12, 0), (coverage.TotalCount, coverage.TypedCount, coverage.NativeOnlyCount,
            coverage.DroppedCount));
        Assert.All(DrawnRecords, index => Assert.Equal(ModelSourceCoverageKind.Typed,
            coverage.GetClassification(BosLevelSceneGround.RecordName(index)).Kind));
        Assert.Contains("flag bit 1", coverage.GetClassification("ground:4").Reason, StringComparison.Ordinal);
        Assert.Equal(ModelSourceCoverageKind.Typed,
            coverage.GetClassification("world:GroundPatch@" + offsets[Ground.TerracedPatch]).Kind);
        Assert.Contains("an empty patch",
            coverage.GetClassification("world:GroundPatch@" + offsets[Ground.EmptyPatch]).Reason,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ The S4 level, which has no ground record, gains nothing: no ground node, row or census element, and
    ///     <c>scene.collision</c> stays empty; its collision diagnostic says so.
    /// </summary>
    [Fact]
    public void Read_ALevelWithoutGroundRecords_KeepsAnEmptyCollisionLayer()
    {
        var result = Read(BosLevelSceneFixture.Files());
        var document = result.Document;

        Assert.Empty(Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Collision)).Members);
        Assert.DoesNotContain(document.Nodes, static node => node.Name == BosLevelSceneGround.RootNodeName);
        Assert.DoesNotContain(document.NativeStates,
            static row => row.Kind.StartsWith(BosLevelSceneGroundNativeState.GroundKind, StringComparison.Ordinal));
        Assert.Equal("No ground record: the collision layer is empty.",
            Diagnostic(document, BosLevelSceneDiagnostics.Collision));
        Assert.Equal(20, result.Coverage.TotalCount);
    }

    /// <summary>
    ///     ⚑ How the layer is drawn (assets preview rework B0b, design v2 section 8.2; rule P2 of census B0a): the
    ///     terraced mesh's two primitives bind the two class materials, each double-sided, lit and MASK at 0.5 under a
    ///     white base color, over its class's own outline image (a PNG named after the material) through a
    ///     nearest-filtered, repeating sampler; each material's only render state is the view-depth offset
    ///     (1 - 2^-10, -2, -2^-16), every term exact in float32, so the coefficients the native shader receives equal
    ///     the declaration (Shared narrows each term to float32 once and refuses only a non-finite, subnormal or erased
    ///     one), and every other declaration absent (the native renderer admits the offset only as a presentation-only
    ///     state). The image decodes to 16 x 16 texels: alpha 255 on the 60 texels of the one-texel border, in the
    ///     class's color, sRGB (160, 231, 179) walkable and (237, 149, 137) obstruction, and alpha 0 on the other 196.
    ///     ⛔ Control: a world element's material in the same document declares no render state and samples its own
    ///     image through the world textures' sampler (repeat, filters automatic).
    /// </summary>
    [Fact]
    public void Read_DrawsEachClassAsAnOutlinePulledTowardTheViewer()
    {
        var document = Read(Ground.Files()).Document;
        var primitives = document.Meshes[Node(document, "ground:0").MeshIndex!.Value].Primitives;
        var borders = new Dictionary<string, (byte Red, byte Green, byte Blue)>(StringComparer.Ordinal)
        {
            [BosLevelSceneGround.WalkableMaterialName] = (160, 231, 179),
            [BosLevelSceneGround.ObstructionMaterialName] = (237, 149, 137)
        };

        Assert.Equal(2, primitives.Count);
        foreach (var primitive in primitives)
        {
            var material = document.Materials[primitive.MaterialIndex!.Value];
            Assert.Equal((primitive.Name, SceneAlphaMode.Mask, 0.5f, Vector4.One, true, false),
                (material.Name, material.AlphaMode, material.AlphaCutoff, material.BaseColor, material.DoubleSided,
                    material.Unlit));
            var state = Assert.IsType<SceneRenderState>(material.RenderState);
            var offset = Assert.IsType<SceneViewDepthOffset>(state.ViewDepthOffset);
            Assert.Equal((0.9990234375, -2d, -0.0000152587890625),
                (offset.PerspectiveScale, offset.PerspectiveOffset, offset.OrthographicOffset));
            Assert.Equal(offset.PerspectiveScale, (float)offset.PerspectiveScale);
            Assert.Equal(offset.OrthographicOffset, (float)offset.OrthographicOffset);
            Assert.Null(state.Blend);
            Assert.Null(state.AlphaTest);
            Assert.Null(state.Depth);
            Assert.Null(state.Stencil);
            Assert.Null(state.Cull);
            Assert.Null(state.FrontFace);
            Assert.Null(state.DrawOrder);
            Assert.Null(state.VertexColorUse);
            Assert.Null(state.ViewAngleOpacity);
            var binding = Assert.NotNull(material.Texture);
            Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat, SceneTextureFilter.Nearest,
                SceneTextureFilter.Nearest), document.Samplers[binding.SamplerIndex]);
            var image = document.Images[binding.ImageIndex];
            Assert.Equal(primitive.Name + "-outline", image.Name);
            Assert.Null(image.Source);
            var decoded = PngImageDecoder.Decode(image.CopyContent());
            Assert.Equal((16, 16), (decoded.Width, decoded.Height));
            var (red, green, blue) = borders[primitive.Name];
            var border = 0;
            for (var texel = 0; texel < 256; texel++)
            {
                var (row, column) = Math.DivRem(texel, 16);
                var at = 4 * texel;
                if (row is 0 or 15 || column is 0 or 15)
                {
                    border++;
                    Assert.Equal((red, green, blue, byte.MaxValue),
                        (decoded.Pixels[at], decoded.Pixels[at + 1], decoded.Pixels[at + 2], decoded.Pixels[at + 3]));
                }
                else
                {
                    Assert.Equal((byte)0, decoded.Pixels[at + 3]);
                }
            }

            Assert.Equal(60, border);
        }

        // ⛔ Control: the world element's material.
        var element = document.Materials[Assert.Single(document.Meshes[Node(document, "element:0").MeshIndex!.Value]
            .Primitives).MaterialIndex!.Value];
        Assert.Null(element.RenderState);
        Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat),
            document.Samplers[Assert.NotNull(element.Texture).SamplerIndex]);
    }

    /// <summary>
    ///     ⚑ Every terrace corner's UV is its local (u, v) / 4, one outline repeat per sample cell: the terraced mesh's
    ///     walkable rectangles (columns 0 and 1 two rows tall, then column 2's lower sample) span UV (0, 0)-(1, 2),
    ///     (1, 0)-(2, 2) and (2, 1)-(3, 2), its obstruction sample (2, 0)-(3, 1), and the flat patch's one sample
    ///     (0, 0)-(1, 1).
    ///     ⛔ Controls: before the outlines every UV was (0, 0), one border texel for the whole layer; and a UV per
    ///     rectangle (0 to 1 across each quad) would draw ONE outline around a merged rectangle of two cells, whose v
    ///     span is 2, two outlines.
    /// </summary>
    [Fact]
    public void Read_MapsEverySampleCellOntoOneOutline()
    {
        var document = Read(Ground.Files()).Document;
        var terraced = document.Meshes[Node(document, "ground:0").MeshIndex!.Value].Primitives;
        var flat = Assert.Single(document.Meshes[Node(document, "ground:1").MeshIndex!.Value].Primitives);

        Assert.Equal(
        [
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 2), new Vector2(0, 2),
            new Vector2(1, 0), new Vector2(2, 0), new Vector2(2, 2), new Vector2(1, 2),
            new Vector2(2, 1), new Vector2(3, 1), new Vector2(3, 2), new Vector2(2, 2)
        ], terraced[0].Vertices.Select(static vertex => vertex.TexCoord));
        Assert.Equal([new Vector2(2, 0), new Vector2(3, 0), new Vector2(3, 1), new Vector2(2, 1)],
            terraced[1].Vertices.Select(static vertex => vertex.TexCoord));
        Assert.Equal([new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1)],
            flat.Vertices.Select(static vertex => vertex.TexCoord));
        Assert.All(terraced.Append(flat).SelectMany(static primitive => primitive.Vertices),
            static vertex => Assert.Equal(new Vector2(vertex.Position.X, vertex.Position.Y) / 4, vertex.TexCoord));

        // ⛔ Controls: no UV is the old (0, 0) alone; the first, two-cell rectangle spans two repeats in v.
        Assert.Contains(terraced[0].Vertices, static vertex => vertex.TexCoord != Vector2.Zero);
        var first = terraced[0].Vertices.Take(4).ToList();
        Assert.Equal(2f, first.Max(static vertex => vertex.TexCoord.Y) - first.Min(static vertex => vertex.TexCoord.Y));
    }

    /// <summary>
    ///     ⚑ Each class's outline image texel by texel, the floor-search skip class included (the fixture has no such
    ///     sample): 16 x 16 RGBA, every texel the sRGB encoding (IEC 61966-2-1, rounded half up) of the linear color
    ///     the layer was drawn in before its outlines, alpha 255 on the one-texel border and 0 inside, so MASK at 0.5
    ///     keeps exactly the 60 border texels.
    ///     ⛔ Controls: the linear factor written as bytes (round(255 x 0.35) = 89 for the walkable red) is not the
    ///     stored color; a two-texel border would keep texel (1, 1).
    /// </summary>
    [Theory]
    [InlineData(0, 0.35f, 0.8f, 0.45f, 160, 231, 179)]
    [InlineData(1, 0.85f, 0.3f, 0.25f, 237, 149, 137)]
    [InlineData(2, 0.95f, 0.75f, 0.2f, 249, 225, 124)]
    public void OutlinePixels_AreAOneTexelBorderInTheClassColor(int sampleClass, float linearRed, float linearGreen,
        float linearBlue, int red, int green, int blue)
    {
        Assert.Equal((red, green, blue), (Srgb(linearRed), Srgb(linearGreen), Srgb(linearBlue)));
        var expected = new byte[16 * 16 * 4];
        for (var row = 0; row < 16; row++)
        {
            for (var column = 0; column < 16; column++)
            {
                var at = 4 * (16 * row + column);
                expected[at] = (byte)red;
                expected[at + 1] = (byte)green;
                expected[at + 2] = (byte)blue;
                expected[at + 3] = row is 0 or 15 || column is 0 or 15 ? (byte)255 : (byte)0;
            }
        }

        var pixels = BosLevelSceneGround.OutlinePixels((BosLevelSceneGroundClass)sampleClass);

        Assert.Equal(expected, pixels);
        Assert.Equal(60, Enumerable.Range(0, 256)
            .Count(texel => pixels[4 * texel + 3] / 255f >= BosLevelSceneGround.OutlineCutoff));

        // ⛔ Controls: the linear bytes; a two-texel border.
        Assert.NotEqual((int)MathF.Round(255 * linearRed, MidpointRounding.AwayFromZero), pixels[0]);
        Assert.Equal((byte)0, pixels[4 * (16 + 1) + 3]);
    }

    /// <summary>
    ///     ⚑ An inspection read draws the layer as a conversion read does: the same ground materials, bindings and
    ///     view-depth offset, and the same outline images byte for byte, since they are generated, not decoded.
    ///     ⛔ Control: the same inspection read's world texture image keeps no payload (an inspection read decodes no
    ///     source pixel), while every outline image keeps its PNG.
    /// </summary>
    [Fact]
    public void Read_InspectionDrawsTheSameOutlines()
    {
        var conversion = Read(Ground.Files()).Document;
        var inspection = Read(Ground.Files(), purpose: ModelReadPurpose.Inspection).Document;
        var converted = GroundMaterials(conversion);
        var inspected = GroundMaterials(inspection);

        Assert.Equal(converted.Select(static material => (material.Name, material.AlphaMode, material.Texture)),
            inspected.Select(static material => (material.Name, material.AlphaMode, material.Texture)));
        foreach (var (left, right) in converted.Zip(inspected))
        {
            var leftOffset = Assert.IsType<SceneViewDepthOffset>(left.RenderState?.ViewDepthOffset);
            var rightOffset = Assert.IsType<SceneViewDepthOffset>(right.RenderState?.ViewDepthOffset);
            Assert.Equal((leftOffset.PerspectiveScale, leftOffset.PerspectiveOffset, leftOffset.OrthographicOffset),
                (rightOffset.PerspectiveScale, rightOffset.PerspectiveOffset, rightOffset.OrthographicOffset));
            var outline = inspection.Images[Assert.NotNull(right.Texture).ImageIndex].CopyContent();
            Assert.NotEmpty(outline);
            Assert.Equal(conversion.Images[Assert.NotNull(left.Texture).ImageIndex].CopyContent(), outline);
        }

        // ⛔ Control: the inspection read's world texture image.
        var elementMesh = inspection.Meshes[Node(inspection, "element:0").MeshIndex!.Value];
        var element = inspection.Materials[Assert.Single(elementMesh.Primitives).MaterialIndex!.Value];
        Assert.Null(inspection.Images[Assert.NotNull(element.Texture).ImageIndex].Source!.Derivation!.Payload);
    }

    /// <summary>
    ///     ⚑ The ground row and the format metadata state rule bmt.bos.level.ground/2, whose text says what is drawn:
    ///     the outline image, the view-depth offset, the census that chose them, and that the game never draws the
    ///     terraces.
    ///     ⛔ Control: version 1 (opaque terraces in the preview colors, no offset) is gone from both.
    /// </summary>
    [Fact]
    public void Read_StatesTheOutlineRule()
    {
        var ground = Row(Read(Ground.Files()).Document, BosLevelSceneGroundNativeState.GroundKind);
        var text = ground["rule"]!.GetValue<string>();
        string[] phrases =
        [
            "drawn as class-colored OUTLINES, a presentation choice (the game never draws the terraces",
            "MASK at cutoff 0.5 under a white base color over a generated 16 x 16 RGBA image",
            "at UV = local (u, v) / 4", "(1 - 2^-10) d - 2", "by -2^-16", "census B0a", "so rule P2"
        ];

        Assert.Equal("bmt.bos.level.ground/2", ground["ruleId"]!.GetValue<string>());
        Assert.Equal(BosLevelSceneFormat.GroundRule, text);
        Assert.All(phrases, phrase => Assert.Contains(phrase, text, StringComparison.Ordinal));
        var rule = Assert.Single(BosLevelSceneFormat.Metadata.AdmissionRules,
            static candidate => candidate.Id == BosLevelSceneFormat.GroundRuleId);
        Assert.Equal(text, rule.Handling);

        // ⛔ Control: version 1.
        Assert.DoesNotContain(BosLevelSceneFormat.Metadata.AdmissionRules,
            static candidate => candidate.Id == "bmt.bos.level.ground/1");
        Assert.DoesNotContain("the preview colors are a presentation choice", text, StringComparison.Ordinal);
    }

    /// <summary>The IEC 61966-2-1 sRGB encoding of a linear value in [0, 1], rounded half up to a byte value.</summary>
    private static int Srgb(float linear)
    {
        double value = linear;
        var encoded = value <= 0.0031308 ? 12.92 * value : 1.055 * Math.Pow(value, 1 / 2.4) - 0.055;
        return (int)Math.Floor(encoded * 255 + 0.5);
    }

    /// <summary>The materials of the terraced mesh's primitives, in primitive order.</summary>
    private static List<SceneMaterial> GroundMaterials(ModelDocument document)
    {
        return
        [
            .. document.Meshes[Node(document, "ground:0").MeshIndex!.Value].Primitives
                .Select(primitive => document.Materials[primitive.MaterialIndex!.Value])
        ];
    }

    /// <summary>
    ///     The highest drawn terrace at (x, y): every node under the collision root, its quads (corners 0 and 2 of each four
    ///     vertices) in its local frame, shifted by <paramref name="shift" /> on both axes, the point mapped through the
    ///     inverse of the node's world matrix, half-open on each axis as the query's floor is; null where none covers it.
    /// </summary>
    private static int? Surface(ModelDocument document, Vector2 point, float shift)
    {
        var collision = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Collision));
        int? best = null;
        foreach (var node in document.Nodes[Assert.Single(collision.Members)].Children)
        {
            Assert.True(Matrix4x4.Invert(World(document, node), out var inverse));
            var local = Vector3.Transform(new Vector3(point, 0), inverse);
            foreach (var primitive in document.Meshes[document.Nodes[node].MeshIndex!.Value].Primitives)
            {
                for (var quad = 0; quad < primitive.Vertices.Count; quad += 4)
                {
                    var low = primitive.Vertices[quad].Position;
                    var high = primitive.Vertices[quad + 2].Position;
                    if (local.X >= low.X + shift && local.X < high.X + shift && local.Y >= low.Y + shift &&
                        local.Y < high.Y + shift)
                    {
                        var z = (int)Vector3.Transform(low, World(document, node)).Z;
                        best = best is { } known ? Math.Max(known, z) : z;
                    }
                }
            }
        }

        return best;
    }
}
