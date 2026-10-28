using System.Globalization;
using System.Numerics;
using System.Text.Json;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Composition;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The wilderness's own documents over hand-built terrain: the ground (<see cref="DaggerfallWildernessGround" />), the
///     scenery chunks (<see cref="DaggerfallWildernessScenery" />), how a chunk places its flats and what it charges the
///     world composition, and the objects-only read of an RMB block the wilderness places its town with
///     (<see cref="DaggerfallRmbSceneModelReader" />).
/// </summary>
public sealed class DaggerfallWildernessDocumentsTests
{
    private const string TerrainSet = SceneLayerKinds.LayerIdPrefix + SceneLayerKinds.Terrain;

    /// <summary>
    ///     The ground draws every quad of map rows and columns 0 to 254 (255 x 255 = 65,025), each from the tile at its
    ///     north-west vertex (record tile &amp; 0x3F of the ground set) with RE-31's UVs (<see cref="DaggerfallRmbSceneGround.CornerUv" />
    ///     of the tile and the scenery byte's bits 0 and 1), its corners at 256 (256 column, T[height], 256 row); one primitive
    ///     per 16,000 quads of a record (record 0's 65,024 quads in five, record 5's one quad in one); the node is in
    ///     <c>scene.terrain</c>. Without the ground set's TEXTURE file the ground is still drawn, with placeholder materials and
    ///     the untextured diagnostic (review WR-07). ⚠ Near miss: a quad textured by its south-east vertex's tile gives record 5
    ///     no quad.
    /// </summary>
    [Fact]
    public void QuadsUvsAndRecords()
    {
        var token = TestContext.Current.CancellationToken;
        var maps = DaggerfallTerrainMaps.Fresh();
        maps.Memory.AsSpan(DaggerfallTerrainMaps.Heights, DaggerfallTerrainMaps.MapLength).Fill(44);
        maps.Memory[DaggerfallTerrainMaps.Heights] = 4;
        maps.Memory[DaggerfallTerrainMaps.Tiles] = 0x45;
        maps.Memory[DaggerfallTerrainMaps.Scenery] = 0x01;
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["ART_PAL.COL"] = DaggerfallSceneTestSupport.Palette(),
            ["TEXTURE.303"] = DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((64, 64), 6).ToArray())
        };

        var ground = WithContext(files, (owner, context) => DaggerfallWildernessGround.Build(owner, context,
            XnGineTextureCodec.Instance, maps, 303, "Test ground", null, token));

        Assert.Equal(65_025, ground.Quads);
        Assert.Equal([0, 5], ground.Records);
        Assert.Null(ground.TextureReason);
        var document = ground.Document;
        SceneValidation.ValidateStructure(document, token);
        Assert.Equal(DaggerfallWildernessGround.NodeName, Assert.Single(document.Nodes).Name);
        var primitives = document.Meshes.Single().Primitives;
        Assert.Equal(6, primitives.Count);
        Assert.Equal(4 * 65_025, primitives.Sum(static primitive => primitive.Vertices.Count));
        Assert.All(primitives, static primitive => Assert.True(primitive.Vertices.Count <= 4 * DaggerfallWildernessGround.MaxQuadsPerPrimitive));
        var single = Assert.Single(primitives, static primitive => primitive.Vertices.Count == 4);
        Assert.Equal(DaggerfallWildernessUnits.Vertex(0, 0, 4), single.Vertices[0].Position);
        Assert.Equal(DaggerfallWildernessUnits.Vertex(0, 1, 44), single.Vertices[1].Position);
        Assert.Equal(DaggerfallWildernessUnits.Vertex(1, 0, 44), single.Vertices[2].Position);
        Assert.Equal(DaggerfallWildernessUnits.Vertex(1, 1, 44), single.Vertices[3].Position);
        for (var corner = 0; corner < 4; corner++)
        {
            Assert.Equal(DaggerfallRmbSceneGround.CornerUv(0x45, 1, corner & 1, corner >> 1), single.Vertices[corner].TexCoord);
        }

        Assert.Equal([0, 2, 3, 0, 3, 1], single.Indices);
        var positions = primitives.SelectMany(static primitive => primitive.Vertices)
            .Select(static vertex => vertex.Position).ToList();
        Assert.Equal(new Vector3(65_536 * 255f, 256 * 680f, 65_536 * 255f), positions.Aggregate(Vector3.Max));
        Assert.Equal(Vector3.Zero, positions.Aggregate(Vector3.Min) * new Vector3(1, 0, 1));
        Assert.Contains(document.LayerSets, static set => set.Id == TerrainSet && set.Members.Contains(0));

        var bare = WithContext(new Dictionary<string, byte[]>(StringComparer.Ordinal), (owner, context) =>
            DaggerfallWildernessGround.Build(owner, context, XnGineTextureCodec.Instance, maps, 303, "Bare ground", null,
                token));
        Assert.NotNull(bare.TextureReason);
        Assert.Equal(65_025, bare.Quads);
        Assert.Contains(bare.Document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallWildernessGround.UntexturedDiagnostic);
        SceneValidation.ValidateStructure(bare.Document, token);
    }

    /// <summary>
    ///     The scenery chunks: 16 of 64 x 64 vertices, chunk 4 i + j holding rows 64 i to 64 i + 63 and columns 64 j to
    ///     64 j + 63; a scenery byte k &lt;&lt; 2 (1 &lt;= k &lt;= 33) places nature record k - 1 standing at its vertex
    ///     (FALL.EXE's sub_13E69C, review WR-16), a billboard node at the vertex's translation; 0xFF and k = 0 place nothing,
    ///     nor does a nature set of 1 or less. ⚠ Near miss: record k (off by one) would list record 3.
    /// </summary>
    [Fact]
    public void ChunksHoldTheirVertices()
    {
        var token = TestContext.Current.CancellationToken;
        var maps = DaggerfallTerrainMaps.Fresh();
        maps.Memory.AsSpan(DaggerfallTerrainMaps.Heights, DaggerfallTerrainMaps.MapLength).Fill(20);
        maps.Memory[DaggerfallTerrainMaps.Scenery + (70 << 8) + 130] = 3 << 2;
        maps.Memory[DaggerfallTerrainMaps.Scenery + (10 << 8) + 10] = 0xFF;
        maps.Memory[DaggerfallTerrainMaps.Scenery + (11 << 8) + 10] = 0x03;
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["TEXTURE.505"] = DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((2, 4), 6).ToArray())
        };

        var scenery = WithContext(files, (owner, context) => DaggerfallWildernessScenery.Build(owner, context,
            XnGineTextureCodec.Instance, maps, 505, "Test", null, token));

        Assert.Equal(DaggerfallWildernessScenery.ChunkCount, scenery.Chunks.Count);
        Assert.Equal(1, scenery.Sprites);
        Assert.Equal(1, scenery.SpritesPerChunk[6]);
        Assert.Equal((64, 128), DaggerfallWildernessScenery.ChunkOrigin(6));
        var chunk = scenery.Chunks[6];
        Assert.All(scenery.Chunks, document => SceneValidation.ValidateStructure(document, token));
        var node = Assert.Single(chunk.Nodes, static candidate =>
            candidate.Name == DaggerfallWildernessScenery.NodeName(70, 130));
        Assert.Equal(DaggerfallWildernessUnits.Vertex(70, 130, 20), node.LocalTransform.Translation);
        Assert.NotNull(node.Billboard);
        using var row = JsonDocument.Parse(Assert.Single(chunk.NativeStates,
            static state => state.Kind == DaggerfallWildernessScenery.ChunkKind).PayloadJson);
        Assert.Equal(1, row.RootElement.GetProperty("records").GetProperty("2").GetInt32());
        Assert.Contains(chunk.LayerSets, static set => set.Id == TerrainSet && set.Members.Contains(0));
        Assert.True(DaggerfallWildernessScenery.IsDrawn(33 << 2));
        Assert.False(DaggerfallWildernessScenery.IsDrawn(34 << 2));
        Assert.False(DaggerfallWildernessScenery.IsDrawn(0xFF));
        Assert.False(DaggerfallWildernessScenery.IsDrawn(0x03));
        Assert.Equal(32, DaggerfallWildernessScenery.Record(33 << 2));

        var none = WithContext(files, (owner, context) => DaggerfallWildernessScenery.Build(owner, context,
            XnGineTextureCodec.Instance, maps, 1, "None", null, token));
        Assert.Equal(0, none.Sprites);
    }

    /// <summary>
    ///     ⚑ A chunk's flat node (the sprite's own node, mesh and billboard, at the vertex's translation under an identity
    ///     root) puts every quad corner where a composed placement of the sprite document at the same translation puts it:
    ///     both reach Shared's billboard evaluation (<see cref="SceneBillboardEvaluator" />) with the same pre-facing
    ///     transform, so the faced corners are equal for any camera. ⚠ Near miss: the translation baked into the quad's
    ///     vertices (node at the identity) makes the billboard turn about the document's origin, and its corners move.
    /// </summary>
    [Fact]
    public void DirectNodeEqualsComposedPlacement()
    {
        var token = TestContext.Current.CancellationToken;
        var maps = DaggerfallTerrainMaps.Fresh();
        maps.Memory.AsSpan(DaggerfallTerrainMaps.Heights, DaggerfallTerrainMaps.MapLength).Fill(30);
        maps.Memory[DaggerfallTerrainMaps.Scenery + (90 << 8) + 40] = 2 << 2;
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["TEXTURE.505"] = DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((2, 4), 6).ToArray())
        };
        var position = DaggerfallWildernessUnits.Vertex(90, 40, 30);
        var offset = new Vector3(30_000, 20_000, -50_000);
        var camera = new CameraPose(position + offset, -offset, Vector3.UnitY);

        var (direct, composed, baked) = WithContext(files, (owner, context) =>
        {
            var chunk = DaggerfallWildernessScenery.Build(owner, context, XnGineTextureCodec.Instance, maps, 505, "Test",
                null, token).Chunks[4];
            var sprite = new DaggerfallSceneFlats(owner, context, XnGineTextureCodec.Instance,
                DaggerfallSceneMemory.TextureFileBound + DaggerfallSceneMemory.PaletteAllowance,
                DaggerfallSceneFlatStyle.RmbBlock, token).Resolve(505, 1);
            Assert.True(sprite.IsResolved);
            var placement = ModelSceneComposer.Compose("composed", [new ModelScenePlacement("flat", sprite.Placement!,
                Matrix4x4.CreateTranslation(position))], DaggerfallWildernessUnits.Units, DaggerfallSceneUnits.Basis, null,
                token).Document;
            return (FacedCorners(chunk, DaggerfallWildernessScenery.NodeName(90, 40), camera),
                FacedCorners(placement, null, camera), BakedCorners(sprite.Placement!, position, camera));
        });

        Assert.Equal(4, direct.Length);
        Assert.Equal(composed, direct);
        Assert.NotEqual(direct, baked);
    }

    /// <summary>
    ///     ⚑ The ground and the 16 direct chunks of synthetic S-A's arrival (21,805 flats) fit one world composition as the
    ///     viewer composes it (each model lowered by the world view's policy, <see cref="WorldTopDown.Lower" />, then
    ///     <see cref="ModelSceneComposer" />): a chunk charges its flats plus its distinct sprites' resources (review WR-14).
    ///     ⚠ Near miss: the same flats composed one placement each, chunk by chunk (16 compositions of at most 4,096
    ///     placements), then placed in one world composition, charge about four rows a flat (two nodes, a scene and a root)
    ///     and exceed the composer's 65,536 rows.
    /// </summary>
    [Fact]
    public void RowsStayUnderTheBudget()
    {
        var token = TestContext.Current.CancellationToken;
        var scenario = DaggerfallTerrainFixture.ScenarioA;
        var arrival = DaggerfallTerrainArrival.Run(new DaggerfallTerrainArrivalInputs(DaggerfallTerrainFixture.WoodsFile(),
            scenario.Column, scenario.Row, DaggerfallTerrainFixture.RegionTable(), DaggerfallTerrainFixture.NatureTable(),
            []), token);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["TEXTURE.303"] = DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((4, 4), 56).ToArray()),
            ["TEXTURE.505"] = DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((2, 4), 33).ToArray())
        };
        var hidden = new HashSet<string>(DaggerfallWorldDocumentSource.HiddenLayerSets, StringComparer.Ordinal);

        var (direct, flats, refusal) = WithContext(files, (owner, context) =>
        {
            var ground = DaggerfallWildernessGround.Build(owner, context, XnGineTextureCodec.Instance, arrival.Maps, 303,
                "S-A ground", null, token);
            var scenery = DaggerfallWildernessScenery.Build(owner, context, XnGineTextureCodec.Instance, arrival.Maps, 505,
                "S-A", null, token);
            Assert.Empty(scenery.Unresolved);
            var composed = WorldComposition([ground.Document, .. scenery.Chunks], hidden, token);
            var perPlacement = PerPlacementChunks(owner, context, arrival.Maps, 505, token);
            var refused = Assert.Throws<NotSupportedException>(() =>
                WorldComposition([ground.Document, .. perPlacement], hidden, token));
            return (composed, scenery.Sprites, refused.Message);
        });

        Assert.Equal(21_805, flats);
        Assert.Equal(1 + DaggerfallWildernessScenery.ChunkCount, direct.Placements.Count);
        Assert.InRange(direct.Document.Nodes.Count, 21_805, 23_000);
        Assert.Contains("row", refusal, StringComparison.Ordinal);
    }

    /// <summary>
    ///     ⚑ A block read objects-only places its own models (and flats) where the full read does, with no ground node and no
    ///     scenery (the wilderness's terrain carries both, stamped by sub_88551), and its presentation row says so; the full
    ///     read's row carries no such key (a whole block's document is unchanged). ⚠ Near miss: the full read places both.
    /// </summary>
    [Fact]
    public void ObjectsOnlyDropsGroundAndScenery()
    {
        var builder = new DaggerfallTestRmbBuilder().FillGround(0x00);
        builder.SetGround(3, 4, 0x00, 5 << 2);
        builder.AddMiscModel(DaggerfallRmbSceneTestSupport.MeshId, (1000, 0, -1000));
        var block = builder.Build();

        var full = ReadBlock(block, false);
        var objects = ReadBlock(block, true);

        Assert.True(DaggerfallRmbSceneTestSupport.HasNode(full, DaggerfallRmbSceneGround.PlacementIdentity));
        Assert.True(DaggerfallRmbSceneTestSupport.HasNode(full, "scenery:52"));
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(objects, DaggerfallRmbSceneGround.PlacementIdentity));
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(objects, "scenery:52"));
        Assert.Equal(DaggerfallRmbSceneTestSupport.Root(full, "misc/model:0").LocalTransform,
            DaggerfallRmbSceneTestSupport.Root(objects, "misc/model:0").LocalTransform);
        using var presentation = JsonDocument.Parse(Assert.Single(objects.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.PresentationKind).PayloadJson);
        Assert.True(presentation.RootElement.GetProperty("objectsOnly").GetBoolean());
        using var fullPresentation = JsonDocument.Parse(Assert.Single(full.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.PresentationKind).PayloadJson);
        Assert.False(fullPresentation.RootElement.TryGetProperty("objectsOnly", out _));
    }

    /// <summary>The corners of a document's billboard quad after Shared's facing, for a named node or the one billboard.</summary>
    private static Vector3[] FacedCorners(ModelDocument document, string? nodeName, CameraPose camera)
    {
        var index = -1;
        for (var i = 0; i < document.Nodes.Count; i++)
        {
            var candidate = document.Nodes[i];
            if (candidate.Billboard is not null && (nodeName is null || candidate.Name == nodeName))
            {
                Assert.Equal(-1, index);
                index = i;
            }
        }

        Assert.NotEqual(-1, index);
        var node = document.Nodes[index];
        var faced = SceneBillboardEvaluator.Evaluate(node.Billboard!, World(document, index), camera);
        return document.Meshes[node.MeshIndex!.Value].Primitives[0].Vertices
            .Select(vertex => Vector3.Transform(vertex.Position, faced)).ToArray();
    }

    /// <summary>The near miss: the sprite's vertices moved by the translation, faced at the identity.</summary>
    private static Vector3[] BakedCorners(ModelDocument sprite, Vector3 position, CameraPose camera)
    {
        var node = sprite.Nodes[0];
        var faced = SceneBillboardEvaluator.Evaluate(node.Billboard!, Matrix4x4.Identity, camera);
        return sprite.Meshes[node.MeshIndex!.Value].Primitives[0].Vertices
            .Select(vertex => Vector3.Transform(vertex.Position + position, faced)).ToArray();
    }

    /// <summary>A node's document transform: its local transform, then each ancestor's (row vectors).</summary>
    private static Matrix4x4 World(ModelDocument document, int node)
    {
        var parent = Enumerable.Repeat(-1, document.Nodes.Count).ToArray();
        for (var i = 0; i < document.Nodes.Count; i++)
        {
            foreach (var child in document.Nodes[i].Children)
            {
                parent[child] = i;
            }
        }

        var world = Matrix4x4.Identity;
        for (var at = node; at >= 0; at = parent[at])
        {
            world *= document.Nodes[at].LocalTransform;
        }

        return world;
    }

    /// <summary>The world composition the viewer builds: each document lowered by its policy, then composed at the identity.</summary>
    private static ModelCompositionResult WorldComposition(IReadOnlyList<ModelDocument> documents,
        IReadOnlySet<string> hidden, CancellationToken cancellationToken)
    {
        var placements = new List<ModelScenePlacement>(documents.Count);
        for (var i = 0; i < documents.Count; i++)
        {
            placements.Add(new ModelScenePlacement(string.Create(CultureInfo.InvariantCulture, $"instance:{i}"),
                WorldTopDown.Lower(documents[i], null, hidden, cancellationToken), Matrix4x4.Identity));
        }

        return ModelSceneComposer.Compose("wilderness", placements, DaggerfallWildernessUnits.Units, null,
            "daggerfall/location/0/0/wilderness", cancellationToken);
    }

    /// <summary>The near miss's chunks: each chunk's flats composed one placement each (empty chunks left out).</summary>
    private static List<ModelDocument> PerPlacementChunks(ModelSourceItem owner, ModelReadContext context,
        DaggerfallTerrainMaps maps, int natureArchive, CancellationToken cancellationToken)
    {
        var flats = new DaggerfallSceneFlats(owner, context, XnGineTextureCodec.Instance,
            DaggerfallSceneMemory.TextureFileBound + DaggerfallSceneMemory.PaletteAllowance,
            DaggerfallSceneFlatStyle.RmbBlock, cancellationToken);
        var chunks = new List<ModelDocument>(DaggerfallWildernessScenery.ChunkCount);
        for (var chunk = 0; chunk < DaggerfallWildernessScenery.ChunkCount; chunk++)
        {
            var (firstRow, firstColumn) = DaggerfallWildernessScenery.ChunkOrigin(chunk);
            var placements = new List<ModelScenePlacement>();
            for (var row = firstRow; row < firstRow + DaggerfallWildernessScenery.ChunkSide; row++)
            {
                for (var column = firstColumn; column < firstColumn + DaggerfallWildernessScenery.ChunkSide; column++)
                {
                    var value = maps.SceneryByte(row, column);
                    if (!DaggerfallWildernessScenery.IsDrawn(value))
                    {
                        continue;
                    }

                    var sprite = flats.Resolve(natureArchive, DaggerfallWildernessScenery.Record(value));
                    placements.Add(new ModelScenePlacement(DaggerfallWildernessScenery.NodeName(row, column),
                        sprite.Placement!, Matrix4x4.CreateTranslation(
                            DaggerfallWildernessUnits.Vertex(row, column, maps.HeightIndex(row, column)))));
                }
            }

            if (placements.Count > 0)
            {
                chunks.Add(ModelSceneComposer.Compose(
                    string.Create(CultureInfo.InvariantCulture, $"per placement {chunk}"), placements,
                    DaggerfallWildernessUnits.Units, DaggerfallSceneUnits.Basis, null, cancellationToken).Document);
            }
        }

        return chunks;
    }

    private static ModelDocument ReadBlock(byte[] block, bool objectsOnly)
    {
        var companions = DaggerfallSceneTestSupport.Companions();
        companions["TEXTURE.302"] = DaggerfallSceneTestSupport.Sprites(0, (64, 64));
        companions["TEXTURE.504"] = DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((2, 4), 6).ToArray());
        var source = new InMemoryAssetSource("daggerfall-rmb-objects-only");
        foreach (var pair in companions)
        {
            source.Add(pair.Key, pair.Value);
        }

        var item = new ModelSourceItem(source, source.Add("TESTAA00.RMB", block));
        using var stream = new MemoryStream(block, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var token = TestContext.Current.CancellationToken;
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata, null, null,
                ModelReadPurpose.Inspection);
            var result = new DaggerfallRmbSceneModelReader(XnGineTextureCodec.Instance, DaggerfallRmbClimate.Default,
                false, objectsOnly).Read(item, context, token);
            SceneValidation.ValidateStructure(result.Document, token);
            return result.Document;
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static T WithContext<T>(Dictionary<string, byte[]> files, Func<ModelSourceItem, ModelReadContext, T> build)
    {
        var source = new InMemoryAssetSource("daggerfall-wilderness");
        foreach (var pair in files)
        {
            source.Add(pair.Key, pair.Value);
        }

        var owner = new byte[] { 0 };
        var item = new ModelSourceItem(source, source.Add("WOODS.WLD", owner));
        using var stream = new MemoryStream(owner, false);
        var cache = BethesdaModelRegistration.CreateCache();
        try
        {
            var context = new ModelReadContext(item, stream, cache, ModelNativeDetail.Metadata, null, null,
                ModelReadPurpose.Preview);
            return build(item, context);
        }
        finally
        {
            cache.DisposeAsync().AsTask().GetAwaiter().GetResult();
            source.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }
}
