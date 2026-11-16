using System.Numerics;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Tests.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Models;
using Xunit;
using Slot = BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall.DaggerfallTestDungeonBuilder.Slot;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene;

/// <summary>
///     The sixth conventional layer set, <c>scene.ceilings</c> (2026-10-09): declared default-on, last, by every registered
///     scene reader through <see cref="SceneLayerKinds.CreateLayerSets" />, empty except in an Arena interior, whose ceiling
///     node holds exactly the interior ceiling the voxel assembly builds, moved out of the level's mesh while every other
///     element keeps its place. Since travels-export the set is not empty in a Stormhold or Dawnstar map either: its one
///     member is the map's derived ceiling node. Every document is read from the readers' own synthetic fixtures.
/// </summary>
public sealed class SceneLayerCeilingsTests
{
    /// <summary>The six conventional identities, in declaration order.</summary>
    private static readonly string[] ConventionalIds =
        ["scene.lights", "scene.markers", "scene.collision", "scene.editor", "scene.terrain", "scene.ceilings"];

    /// <summary>The six sets' defaults: the five include kinds off, the ceilings on.</summary>
    private static readonly bool[] ConventionalDefaults = [false, false, false, false, false, true];

    /// <summary>The members the fixture hands the ceilings set.</summary>
    private static readonly int[] CeilingMembers = [7, 9];

    /// <summary>The ceilings set's one member in a Stormhold or Dawnstar map: the derived ceiling node.</summary>
    private static readonly int[] TravelsCeilingMembers = [TravelsSceneDocuments.CeilingNode];

    /// <summary>
    ///     The helper declares six sets in <see cref="SceneLayerKinds.All" /> order: the five include kinds default-off, then
    ///     the ceilings default-on with the members it is given; all share one source kind and no exclusive group. The
    ///     ceilings are the one default-on kind and are not an include kind.
    /// </summary>
    [Fact]
    public void CreateLayerSets_DeclaresTheSixConventionalSets_CeilingsLastAndOnByDefault()
    {
        var sets = SceneLayerKinds.CreateLayerSets(static kind =>
            kind == SceneLayerKinds.Ceilings ? CeilingMembers : Array.Empty<int>());

        Assert.Equal(ConventionalIds, sets.Select(static set => set.Id));
        Assert.Equal(ConventionalDefaults, sets.Select(static set => set.DefaultOn));
        Assert.Equal(CeilingMembers, sets[^1].Members);
        Assert.All(sets.Take(5), static set => Assert.Empty(set.Members));
        Assert.All(sets, static set => Assert.Equal(SceneLayerKinds.SourceKind, set.SourceKind));
        Assert.All(sets, static set => Assert.Null(set.ExclusiveGroup));
        Assert.Equal(SceneLayerKinds.All.Except(SceneLayerKinds.IncludeKinds), SceneLayerKinds.DefaultOnKinds);
        Assert.True(SceneLayerKinds.IsKind(SceneLayerKinds.Ceilings));
        Assert.False(SceneLayerKinds.IsIncludeKind(SceneLayerKinds.Ceilings));
    }

    /// <summary>
    ///     A document of every registered scene reader (the Battlespire level, the Daggerfall block, dungeon and RMB block,
    ///     the Redguard map, an Arena city map, an Arena wilderness chunk, the Brotherhood of Steel level, since
    ///     psp-zone-export an Oblivion PSP zone, none of which builds an interior ceiling, and since travels-export a
    ///     Stormhold map) declares exactly the six conventional sets, the ceilings default-on and empty except the Stormhold
    ///     map's, whose one member is its derived ceiling node. The registry check makes a reader
    ///     registered later fail here until it is read here too.
    /// </summary>
    [Fact]
    public void EveryRegisteredSceneReader_DeclaresTheDefaultOnCeilingsSet()
    {
        var documents = new List<ModelDocument>
        {
            Battlespire(),
            DaggerfallSceneTestSupport.ReadBlock(DaggerfallBlock(), DaggerfallSceneTestSupport.Companions()).Document,
            DaggerfallDungeon(),
            DaggerfallRmb(),
            RedguardSceneTestInstall.Standard().Read(cancellationToken: TestContext.Current.CancellationToken).Document,
            ArenaSceneTestData.Read(ArenaCity(), companions: ArenaSceneTestData.Companions()).Document,
            ArenaSceneTestData.Read(ArenaSceneTestData.RawRmd(5), "WILD001.RMD").Document,
            BosLevelSceneTestSupport.Read(BosLevelSceneFixture.Files()).Document,
            OblivionPspZone(),
            TravelsMap()
        };

        var registered = BethesdaSceneRegistration.CreateReaders().Registrations
            .Select(static registration => registration.FormatId).Order(StringComparer.Ordinal);
        Assert.Equal(registered, documents.Select(static document => document.SourceFormat).Order(StringComparer.Ordinal));
        foreach (var document in documents)
        {
            Assert.Equal(ConventionalIds, document.LayerSets.Select(static set => set.Id));
            Assert.Equal(ConventionalDefaults, document.LayerSets.Select(static set => set.DefaultOn));
            Assert.Equal(document.SourceFormat == TravelsSceneDocuments.FormatId
                ? TravelsCeilingMembers
                : Array.Empty<int>(), document.LayerSets[^1].Members);
        }
    }

    /// <summary>
    ///     An Arena interior (a 4 x 3 map with a solid wall at column 0, row 0 and a flat at column 2, row 1) builds its
    ///     interior ceiling under the 11 voxels that are not the wall. The default-on ceilings set lists one node, the level
    ///     node's last child after the flat, at identity, the document's last node and mesh: one quad under each of those
    ///     11 voxels and no other, all at the wall height 100 and every triangle facing down into the room, drawn with the
    ///     slot-0 texture an .INF without <c>*CEILING</c> gives the ceiling (FLOOR.IMG). The level's own mesh keeps no
    ///     ceiling face, and the level row counts the same triangles as before (faces and ceiling together). Control: the
    ///     same map as a city block builds no ceiling, and its document is one node and one mesh with an empty set.
    /// </summary>
    [Fact]
    public void ArenaCeilingNode_HoldsExactlyTheInteriorCeilingFaces()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel().SetMap1Voxel(0, 0, 0x0202).SetMap1Voxel(2, 1, 0x8000);
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ArenaSceneTestData.InfWithFlats("PLAIN.IMG"));
        companions["PLAIN.IMG"] = ArenaSceneTestData.FlatImg(4, 6, 10);

        var document = ArenaSceneTestData.Read(map.Build(), companions: companions).Document;

        var set = Assert.Single(document.LayerSets,
            static candidate => candidate.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Ceilings));
        Assert.True(set.DefaultOn);
        var ceilingIndex = Assert.Single(set.Members);
        var root = document.Nodes[Assert.Single(Assert.Single(document.Scenes).RootNodeIndices)];
        Assert.Equal(2, root.Children.Count);
        Assert.NotNull(document.Nodes[root.Children[0]].Billboard);
        Assert.Equal(ceilingIndex, root.Children[1]);
        Assert.Equal(document.Nodes.Count - 1, ceilingIndex);
        var ceilingNode = document.Nodes[ceilingIndex];
        Assert.Equal(ArenaSceneGeometry.CeilingName("TEST"), ceilingNode.Name);
        Assert.Equal(Matrix4x4.Identity, ceilingNode.LocalTransform);
        Assert.Null(ceilingNode.Billboard);
        Assert.Equal(document.Meshes.Count - 1, ceilingNode.MeshIndex);

        var ceiling = document.Meshes[ceilingNode.MeshIndex!.Value];
        var cells = new List<(int Column, int Row)>();
        foreach (var primitive in ceiling.Primitives)
        {
            Assert.Equal("FLOOR.IMG", document.Materials[primitive.MaterialIndex!.Value].Name);
            Assert.Equal(0, primitive.Vertices.Count % 4);
            for (var quad = 0; quad < primitive.Vertices.Count; quad += 4)
            {
                var corners = primitive.Vertices.Skip(quad).Take(4).Select(static vertex => vertex.Position).ToList();
                Assert.All(corners, static position => Assert.Equal(100f, position.Y));
                var center = corners.Aggregate(Vector3.Zero, static (sum, position) => sum + position) / 4f;
                cells.Add((4 - 1 - (int)(center.X / 128), (int)(center.Z / 128)));
            }

            Assert.Equal(primitive.Indices.Count / 3, Triangles(primitive, static normal => normal.Y < 0));
        }

        var expected = Enumerable.Range(0, 3)
            .SelectMany(static row => Enumerable.Range(0, 4).Select(column => (Column: column, Row: row)))
            .Where(static cell => cell != (0, 0));
        Assert.Equal(expected.Order(), cells.Order());

        var level = document.Meshes[root.MeshIndex!.Value];
        Assert.Equal(0, level.Primitives.Sum(static primitive => Triangles(primitive, static normal => normal.Y < 0,
            static positions => positions.All(static position => MathF.Abs(position.Y - 100f) < 0.001f))));
        var row = ArenaMifSceneModelReaderTests.Row(document, ArenaSceneNativeState.LevelKind);
        Assert.Equal(row["triangles"]!.GetValue<int>(), TriangleCount(level) + TriangleCount(ceiling));

        var city = new ArenaSceneTestData.Map(4, 3);
        city.AddLevel(null).SetMap1Voxel(0, 0, 0x0202);
        var cityDocument = ArenaSceneTestData.Read(city.Build(), companions: ArenaSceneTestData.Companions()).Document;
        Assert.Empty(cityDocument.LayerSets[^1].Members);
        Assert.Single(cityDocument.Nodes);
        Assert.Single(cityDocument.Meshes);
    }

    /// <summary>The triangles of a primitive whose winding normal passes a test (and whose corners pass another).</summary>
    private static int Triangles(ScenePrimitive primitive, Func<Vector3, bool> normal,
        Func<Vector3[], bool>? corners = null)
    {
        var count = 0;
        for (var i = 0; i < primitive.Indices.Count; i += 3)
        {
            var a = primitive.Vertices[primitive.Indices[i]].Position;
            var b = primitive.Vertices[primitive.Indices[i + 1]].Position;
            var c = primitive.Vertices[primitive.Indices[i + 2]].Position;
            if (normal(Vector3.Cross(b - a, c - a)) && (corners is null || corners([a, b, c])))
            {
                count++;
            }
        }

        return count;
    }

    private static int TriangleCount(SceneMesh mesh)
    {
        return mesh.Primitives.Sum(static primitive => primitive.Indices.Count / 3);
    }

    private static ModelDocument Battlespire()
    {
        var builder = new Bs6TestLevelBuilder();
        builder.AddMesh("same");
        builder.AddObject(12, 0, (3, 5, 7), (512, 0, 0));
        return Bs6SceneTestSupport.Read(builder.Build(), new Dictionary<string, byte[]>
        {
            ["same.3D"] = Bs6SceneTestSupport.Mesh(), ["WALL.BSI"] = Bs6SceneTestSupport.Sprite()
        });
    }

    private static byte[] DaggerfallBlock()
    {
        var builder = new DaggerfallTestBlockBuilder();
        builder.Reference(0, DaggerfallSceneTestSupport.MeshName);
        builder.AddModel(0, (100, 0, 100), (0, 0, 0), 0);
        return builder.Build();
    }

    private static ModelDocument DaggerfallDungeon()
    {
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["N0000000.RDB"] = DaggerfallBlock();
        var record = DaggerfallTestDungeonBuilder.Record("Test Hold", [new Slot(0, 0, 0, 0, true)]);
        return DaggerfallSceneTestSupport.ReadDungeon(record, companions).Document;
    }

    private static ModelDocument DaggerfallRmb()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.AddMiscModel(DaggerfallRmbSceneTestSupport.MeshId, (3000, -40, -500), -512);
        return DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), DaggerfallSceneTestSupport.Companions()).Document;
    }

    /// <summary>The synthetic Oblivion PSP tree's zone Alpha, read through the scene reader's zone source.</summary>
    private static ModelDocument OblivionPspZone()
    {
        using var install = OblivionPspWorldTestData.CreateInstall();
        var zones = OblivionPspZoneSource.Open(install.Root, OblivionPspPersistentStreamTable.Retail);
        try
        {
            return zones.BuildModel("Alpha", TestContext.Current.CancellationToken).Document;
        }
        finally
        {
            zones.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    /// <summary>The synthetic Stormhold folder's map 2, read through the scene reader's map source.</summary>
    private static ModelDocument TravelsMap()
    {
        using var install = TravelsSceneTestInstalls.StormholdDirectory();
        var maps = TravelsDungeonSource.TryOpen(install.Root) ??
                   throw new InvalidOperationException("The synthetic Stormhold folder did not open as maps.");
        try
        {
            return maps.BuildModelAsync("travels/dungeon/2", TestContext.Current.CancellationToken).AsTask()
                .GetAwaiter().GetResult();
        }
        finally
        {
            maps.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static byte[] ArenaCity()
    {
        var map = new ArenaSceneTestData.Map(4, 3);
        map.AddLevel(null).SetMap1Voxel(0, 0, 0x0202);
        return map.Build();
    }
}
