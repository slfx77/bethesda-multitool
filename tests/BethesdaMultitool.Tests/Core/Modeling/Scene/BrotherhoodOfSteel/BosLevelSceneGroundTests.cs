using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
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
///     census. Each rule is checked against the rival reading it rules out.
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
