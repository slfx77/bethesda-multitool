using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Tests.Core.Modeling.Xngine;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The RMB scene's ground and scenery (RE-31, FALL.EXE 1.07 read and independently verified, 2026-10-08;
///     <c>docs/formats/daggerfall-fall-exe-rmb-content-20261008.md</c> section 5) on synthetic blocks: each tile's
///     orientation through FALL.EXE's two jump tables, proved with a chiral texture whose four quadrants every one of the
///     eight turns and mirrors places differently; the ground set and the nature set the climate set chooses; scenery at
///     its tile's north-west vertex; the tiles the stamp leaves to the generated terrain; a ground set the companions lack;
///     the terrain layer; and the north-row stamp (section 5.1), which writes a block's ground and scenery one tile row
///     south. Expected quadrants and rows are read off the report by hand, never from the reader.
/// </summary>
public sealed class DaggerfallRmbSceneGroundTests
{
    /// <summary>The quadrant labels of the chiral texture: its top-left, top-right, bottom-left and bottom-right 32 x 32.</summary>
    private const int TopLeft = 1;

    private const int TopRight = 2;

    private const int BottomLeft = 5;

    private const int BottomRight = 6;

    /// <summary>The north-row fixture's tiles (row, column) as stored: RMB rows 0, 7 and 15 of column 3.</summary>
    private static readonly (int Row, int Column)[] StoredTiles = [(0, 3), (7, 3), (15, 3)];

    /// <summary>The same tiles stamped one row south: rows 1 and 8, the row-15 tile dropped.</summary>
    private static readonly (int Row, int Column)[] ShiftedTiles = [(1, 3), (8, 3)];

    /// <summary>The location fixture's ground shifts per cell: the southern cell unshifted, the northern shifted.</summary>
    private static readonly bool[] CellShifts = [false, true];

    /// <summary>
    ///     One tile at the block's north-west corner under each orientation byte and scenery bits, its four corners'
    ///     quadrants of the chiral texture (north-west, north-east, south-west, south-east) as the report's table gives them:
    ///     k = 0 as stored; k = 1 a quarter turn counter-clockwise; k = 2 a half turn; k = 3 a quarter turn clockwise; with
    ///     k = 0, b0 mirrors east-west and b1 north-south; with k = 1, b0 transposes and b1 anti-transposes; with k = 2 and 3,
    ///     b0 changes nothing. A counter-clockwise reading of k = 1 and the identity would be told apart by every corner.
    /// </summary>
    [Theory]
    [InlineData(0x00, 0x00, TopLeft, TopRight, BottomLeft, BottomRight)]
    [InlineData(0x40, 0x00, TopRight, BottomRight, TopLeft, BottomLeft)]
    [InlineData(0x80, 0x00, BottomRight, BottomLeft, TopRight, TopLeft)]
    [InlineData(0xC0, 0x00, BottomLeft, TopLeft, BottomRight, TopRight)]
    [InlineData(0x00, 0x01, TopRight, TopLeft, BottomRight, BottomLeft)]
    [InlineData(0x00, 0x02, BottomLeft, BottomRight, TopLeft, TopRight)]
    [InlineData(0x40, 0x01, TopLeft, BottomLeft, TopRight, BottomRight)]
    [InlineData(0x40, 0x02, BottomRight, TopRight, BottomLeft, TopLeft)]
    [InlineData(0x80, 0x01, BottomRight, BottomLeft, TopRight, TopLeft)]
    [InlineData(0xC0, 0x01, BottomLeft, TopLeft, BottomRight, TopRight)]
    public void Tile_TurnsAndMirrorsAsTheJumpTablesSay(int orientation, int bits, int northWest, int northEast,
        int southWest, int southEast)
    {
        var builder = new DaggerfallTestRmbBuilder().FillGround(0xFF);
        builder.SetGround(0, 0, (byte)orientation, (byte)bits);
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), Companions()).Document;

        var primitive = Assert.Single(GroundMesh(document).Primitives);
        Assert.Equal("TEXTURE.302#0", primitive.Name);
        Assert.Equal(4, primitive.Vertices.Count);
        Assert.Equal(new[] { northWest, northEast, southWest, southEast },
            new[]
            {
                Quadrant(primitive, new Vector3(0, 0, 256)), Quadrant(primitive, new Vector3(65536, 0, 256)),
                Quadrant(primitive, new Vector3(0, 0, 65792)), Quadrant(primitive, new Vector3(65536, 0, 65792))
            });
        Assert.All(primitive.Vertices, static vertex =>
            Assert.True(vertex.TexCoord.X is 1f / 64 or 63f / 64 && vertex.TexCoord.Y is 1f / 64 or 63f / 64));
    }

    /// <summary>
    ///     The ground covers the block from its tile grid, one block unit south of the far edge, flat at y = 0, each quad's
    ///     two triangles facing up (document +Y); tiles the stamp leaves to the generated terrain (0xFF, and a record of 56)
    ///     are not drawn: 254 of the 256 tiles, 508 triangles, the corners at x 0 and 1,048,576 and z 256 and 1,048,832.
    ///     The ground is the default-off terrain layer's member, Typed in the census, and its row counts the tiles.
    /// </summary>
    [Fact]
    public void Ground_CoversTheGridFacingUp_ButNotTheTerrainsOwnTiles()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.SetGround(0, 0, 0xFF).SetGround(0, 1, 0x38);
        var result = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), Companions());
        var document = result.Document;

        var primitive = Assert.Single(GroundMesh(document).Primitives);
        Assert.Equal(254 * 6, primitive.Indices.Count);
        Assert.Equal(0f, primitive.Vertices.Min(static vertex => vertex.Position.X));
        Assert.Equal(1048576f, primitive.Vertices.Max(static vertex => vertex.Position.X));
        Assert.Equal(256f, primitive.Vertices.Min(static vertex => vertex.Position.Z));
        Assert.Equal(1048832f, primitive.Vertices.Max(static vertex => vertex.Position.Z));
        Assert.All(primitive.Vertices, static vertex => Assert.Equal(0f, vertex.Position.Y));
        for (var i = 0; i < primitive.Indices.Count; i += 3)
        {
            var a = primitive.Vertices[primitive.Indices[i]].Position;
            var b = primitive.Vertices[primitive.Indices[i + 1]].Position;
            var c = primitive.Vertices[primitive.Indices[i + 2]].Position;
            Assert.True(Vector3.Cross(b - a, c - a).Y > 0, "a ground triangle faces down");
        }

        var terrain = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Terrain));
        var root = document.Nodes.ToList().FindIndex(static node => node.Name == DaggerfallRmbSceneGround.PlacementIdentity);
        Assert.Equal(new[] { root }, terrain.Members);
        Assert.False(terrain.DefaultOn);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("ground").Kind);
        using var row = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneGround.GroundKind).PayloadJson);
        Assert.Equal((254, 2), (row.RootElement.GetProperty("drawnTiles").GetInt32(),
            row.RootElement.GetProperty("terrainTiles").GetInt32()));
        Assert.Contains(document.Diagnostics, static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.Ground);
    }

    /// <summary>
    ///     The climate set chooses the sets (the report's table): 224 draws ground TEXTURE.002 and nature 503; 226 ground
    ///     102 and nature 510; the ocean 223 is read as 228, ground 402 and nature 502; 231 in winter ground 303 and nature
    ///     505; 231 in rain ground 304 and nature 504. The presentation row states the set and whether it is the default.
    /// </summary>
    [Theory]
    [InlineData(224, 0, "TEXTURE.002#0", "TEXTURE.503#4")]
    [InlineData(226, 0, "TEXTURE.102#0", "TEXTURE.510#4")]
    [InlineData(223, 0, "TEXTURE.402#0", "TEXTURE.502#4")]
    [InlineData(231, 1, "TEXTURE.303#0", "TEXTURE.505#4")]
    [InlineData(231, 2, "TEXTURE.304#0", "TEXTURE.504#4")]
    public void ClimateSet_ChoosesTheGroundAndNatureSets(int value, int variant, string ground, string nature)
    {
        var builder = new DaggerfallTestRmbBuilder().FillGround(0xFF);
        builder.SetGround(3, 4, 0x00, 5 << 2);
        var climate = new DaggerfallRmbClimate(value, (DaggerfallRmbGroundVariant)variant);
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), Companions(), climate: climate)
            .Document;

        Assert.Equal(ground, Assert.Single(GroundMesh(document).Primitives).Name);
        var scenery = DaggerfallRmbSceneTestSupport.Root(document, "scenery:52");
        var sprite = document.Nodes[Assert.Single(scenery.Children)];
        Assert.Equal(nature, document.Meshes[sprite.MeshIndex!.Value].Name);
        using var presentation = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.PresentationKind).PayloadJson);
        Assert.Equal(value, presentation.RootElement.GetProperty("climate").GetInt32());
        Assert.False(presentation.RootElement.GetProperty("presentationDefault").GetBoolean());
    }

    /// <summary>
    ///     A scenery byte (5 &lt;&lt; 2) at tile row 2, column 3 draws nature record 4 standing on the tile's north-west vertex,
    ///     engine (768, 0, 4096 - 1 - 512), document (196,608, 0, 131,328); a byte of 0xFF and one whose value (byte
    ///     &gt;&gt; 2) is 0 draw nothing, and neither does a value of 33, which the stamp rejects; the scenery flats are
    ///     terrain layer members beside the ground, and the scenery row lists the drawn one. The default climate set draws
    ///     them from TEXTURE.504 and says it is the presentation default.
    /// </summary>
    [Fact]
    public void Scenery_StandsOnItsTilesNorthWestVertex()
    {
        var builder = new DaggerfallTestRmbBuilder();
        builder.SetGround(2, 3, 0x00, 5 << 2).SetGround(4, 4, 0x00, 0x02).SetGround(5, 5, 0x00, 33 << 2);
        var document = DaggerfallRmbSceneTestSupport.ReadBlock(builder.Build(), Companions()).Document;

        var scenery = DaggerfallRmbSceneTestSupport.Root(document, "scenery:35");
        Assert.Equal(Matrix4x4.Identity with { M41 = 196608, M42 = 0, M43 = 131328 }, scenery.LocalTransform);
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "scenery:68"));
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(document, "scenery:85"));
        var sprite = document.Nodes[Assert.Single(scenery.Children)];
        Assert.Equal("TEXTURE.504#4", document.Meshes[sprite.MeshIndex!.Value].Name);
        var terrain = Assert.Single(document.LayerSets,
            static set => set.Id == SceneLayerKinds.LayerId(SceneLayerKinds.Terrain));
        Assert.Equal(2, terrain.Members.Count);
        Assert.Contains(document.Nodes.ToList().IndexOf(scenery), terrain.Members);
        using var row = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.SceneryKind).PayloadJson);
        var cell = Assert.Single(row.RootElement.GetProperty("scenery").EnumerateArray());
        Assert.Equal(("scenery:35", 4), (cell.GetProperty("identity").GetString(), cell.GetProperty("record").GetInt32()));
        using var presentation = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.PresentationKind).PayloadJson);
        Assert.True(presentation.RootElement.GetProperty("presentationDefault").GetBoolean());
        Assert.Equal("231-dry", presentation.RootElement.GetProperty("token").GetString());
    }

    /// <summary>
    ///     A ground set the companions lack draws no ground: no ground node, the ground NativeOnly in the census with the
    ///     reason, and the unresolved-ground diagnostic; a conversion read of a resolved ground binds its image (one decode
    ///     per distinct record) and an inspection read decodes none.
    /// </summary>
    [Fact]
    public void MissingGroundSet_DrawsNoGround_AndAResolvedOneBindsItsImages()
    {
        var builder = new DaggerfallTestRmbBuilder();
        var bytes = builder.Build();
        var missing = DaggerfallRmbSceneTestSupport.ReadBlock(bytes, DaggerfallSceneTestSupport.Companions());
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(missing.Document, DaggerfallRmbSceneGround.PlacementIdentity));
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, missing.Coverage.GetClassification("ground").Kind);
        Assert.Contains(missing.Document.Diagnostics,
            static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.GroundUnresolved);

        var spy = new XnGineTextureTestSupport.SpyCodec();
        DaggerfallRmbSceneTestSupport.ReadBlock(bytes, Companions(), codec: spy);
        Assert.Equal(0, spy.Calls);
        var converted = DaggerfallRmbSceneTestSupport.ReadBlock(bytes, Companions(), ModelReadPurpose.Conversion, spy)
            .Document;
        Assert.Equal(1, spy.TextureDecodes);
        var primitive = Assert.Single(GroundMesh(converted).Primitives);
        Assert.NotNull(converted.Materials[primitive.MaterialIndex!.Value].Texture);
    }

    /// <summary>
    ///     The north-row stamp (RE-31 section 5.1, sub_88551: when (Z0 &amp; 0x7FFF) == 1 it lowers Z0 by 2 and writes 15
    ///     rows): tiles at RMB rows 0, 7 and 15 of column 3 draw at map rows 0, 7 and 15 as stored and at rows 1 and 8 when
    ///     shifted, the row-15 tile dropped and map row 0 left to the terrain, the quads one tile (65,536 document units)
    ///     further toward document +Z, south. The tile at row 7 carries scenery bit 0, which mirrors it east-west, and the
    ///     bit moves with it: the shifted quad at row 8 starts at the texture's top-right as the stored quad at row 7 does,
    ///     while row 1's starts at the top-left. A scenery byte at row 2, column 5 stands at map row 3, document z 196,864
    ///     (131,328 unshifted), and one at row 15 is dropped. A shift to the north would draw rows 6 and 14 and drop row 0's
    ///     tile; ignoring the shift draws all three. The ground and scenery rows and the ground diagnostic say so.
    /// </summary>
    [Fact]
    public void NorthRowShift_StampsTheGroundAndSceneryOneRowSouth_DroppingRow15()
    {
        var builder = new DaggerfallTestRmbBuilder().FillGround(0xFF);
        builder.SetGround(0, 3, 0x00).SetGround(7, 3, 0x00, 0x01).SetGround(15, 3, 0x00)
            .SetGround(2, 5, 0xFF, 5 << 2).SetGround(15, 6, 0xFF, 5 << 2);
        var bytes = builder.Build();

        var stored = DaggerfallRmbSceneTestSupport.ReadBlock(bytes, Companions()).Document;
        var shifted = DaggerfallRmbSceneTestSupport.ReadBlock(bytes, Companions(), groundShifted: true).Document;

        var storedPrimitive = Assert.Single(GroundMesh(stored).Primitives);
        var shiftedPrimitive = Assert.Single(GroundMesh(shifted).Primitives);
        Assert.Equal(StoredTiles, Tiles(GroundMesh(stored)));
        Assert.Equal(ShiftedTiles, Tiles(GroundMesh(shifted)));
        Assert.Equal(TopRight, Quadrant(storedPrimitive, new Vector3(196608, 0, 459008)));
        Assert.Equal(TopRight, Quadrant(shiftedPrimitive, new Vector3(196608, 0, 524544)));
        Assert.Equal(TopLeft, Quadrant(shiftedPrimitive, new Vector3(196608, 0, 65792)));

        Assert.Equal(new Vector3(327680, 0, 131328),
            DaggerfallRmbSceneTestSupport.Root(stored, "scenery:37").LocalTransform.Translation);
        Assert.Equal(new Vector3(327680, 0, 196864),
            DaggerfallRmbSceneTestSupport.Root(shifted, "scenery:37").LocalTransform.Translation);
        Assert.True(DaggerfallRmbSceneTestSupport.HasNode(stored, "scenery:246"));
        Assert.False(DaggerfallRmbSceneTestSupport.HasNode(shifted, "scenery:246"));

        using var ground = JsonDocument.Parse(Assert.Single(shifted.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneGround.GroundKind).PayloadJson);
        var block = Assert.Single(ground.RootElement.GetProperty("blocks").EnumerateArray());
        Assert.True(block.GetProperty("groundShifted").GetBoolean());
        Assert.Equal((2, 254), (block.GetProperty("drawnTiles").GetInt32(), block.GetProperty("terrainTiles").GetInt32()));
        Assert.Equal(DaggerfallRmbSceneGround.NorthRowRuleId, ground.RootElement.GetProperty("northRowRule").GetString());
        using var scenery = JsonDocument.Parse(Assert.Single(shifted.NativeStates,
            static state => state.Kind == DaggerfallRmbSceneNativeState.SceneryKind).PayloadJson);
        Assert.True(scenery.RootElement.GetProperty("groundShifted").GetBoolean());
        var cell = Assert.Single(scenery.RootElement.GetProperty("scenery").EnumerateArray());
        Assert.Equal(37, cell.GetProperty("cell").GetInt32());
        Assert.Equal((3, 5), (cell.GetProperty("tile")[0].GetInt32(), cell.GetProperty("tile")[1].GetInt32()));
        Assert.Contains("1 of the 1 placed block(s) stamped one tile row south", GroundMessage(shifted),
            StringComparison.Ordinal);
        Assert.Contains("0 of the 1 placed block(s) stamped one tile row south", GroundMessage(stored),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The stamp's north-row test, (Z0 &amp; 0x7FFF) == 1 on the block's far edge (sub_88551 0x885E2..0x885ED): true for
    ///     Daggerfall's north row (Z0 = 9,371,649 + 8 x 4,096 = 9,404,417) and for 1 and 32,769; false for Daggerfall's row 6
    ///     (9,400,321), the cell boundary itself (32,768) and one unit either side of the true case (32,767 is the boundary
    ///     minus one, 32,770 plus two).
    /// </summary>
    [Theory]
    [InlineData(9_404_417L, true)]
    [InlineData(1L, true)]
    [InlineData(32_769L, true)]
    [InlineData(9_400_321L, false)]
    [InlineData(32_768L, false)]
    [InlineData(32_767L, false)]
    [InlineData(32_770L, false)]
    public void ShiftsGround_IsTheStampsNorthRowTest(long farEdge, bool shifts)
    {
        Assert.Equal(shifts, DaggerfallRmbSceneGround.ShiftsGround(farEdge));
    }

    /// <summary>
    ///     The stamped window: unshifted, every cell is its own vertex; shifted, cell 0 lands on vertex 16 and cell 239 on
    ///     255, cells 240 to 255 (RMB row 15) on none, and vertices 0 to 15 (map row 0) take none; the two maps are inverse
    ///     wherever both are defined; a cell outside the 16 x 16 grid is refused.
    /// </summary>
    [Fact]
    public void StampedWindow_MapsEachCellOneRowSouth()
    {
        Assert.Equal((16, 255, -1, -1), (DaggerfallRmbSceneGround.StampedVertex(0, true),
            DaggerfallRmbSceneGround.StampedVertex(239, true), DaggerfallRmbSceneGround.StampedVertex(240, true),
            DaggerfallRmbSceneGround.StampedVertex(255, true)));
        Assert.Equal((-1, -1, 0, 239), (DaggerfallRmbSceneGround.StampedCell(0, true),
            DaggerfallRmbSceneGround.StampedCell(15, true), DaggerfallRmbSceneGround.StampedCell(16, true),
            DaggerfallRmbSceneGround.StampedCell(255, true)));
        for (var index = 0; index < DaggerfallRmbSceneGround.Cells; index++)
        {
            Assert.Equal(index, DaggerfallRmbSceneGround.StampedVertex(index, false));
            Assert.Equal(index, DaggerfallRmbSceneGround.StampedCell(index, false));
            var vertex = DaggerfallRmbSceneGround.StampedVertex(index, true);
            Assert.Equal(index < 240 ? index + 16 : -1, vertex);
            if (vertex >= 0)
            {
                Assert.Equal(index, DaggerfallRmbSceneGround.StampedCell(vertex, true));
            }
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallRmbSceneGround.StampedVertex(256, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => DaggerfallRmbSceneGround.StampedCell(-1, true));
    }

    /// <summary>
    ///     A location places one block at row 0 unshifted and at row 1 shifted (the cell says so): the ground document draws
    ///     it with two meshes, the southern cell's tiles at rows 0, 7 and 15 and the northern cell's at rows 1 and 8, each
    ///     node at its cell's block offset; the location row states each cell's shift and the provenance hash covers it
    ///     (the shifted cell's line ends <c>,ground-shifted</c>).
    /// </summary>
    [Fact]
    public void Location_ShiftsTheCellsItIsTold()
    {
        var builder = new DaggerfallTestRmbBuilder().FillGround(0xFF);
        builder.SetGround(0, 3, 0x00).SetGround(7, 3, 0x00, 0x01).SetGround(15, 3, 0x00);
        var files = Companions();
        files["TESTAA00.RMB"] = builder.Build();
        var layout = new DaggerfallRmbSceneLayout("Shift Town",
        [
            new DaggerfallRmbSceneCell("TESTAA00.RMB", 0, 0),
            new DaggerfallRmbSceneCell("TESTAA00.RMB", 0, 1, GroundShifted: true)
        ]);

        var document = DaggerfallRmbSceneTestSupport.ReadLocation(layout, files).Document;

        var south = DaggerfallRmbSceneTestSupport.Root(document, "block:0/" + DaggerfallRmbSceneGround.NodeSuffix);
        var north = DaggerfallRmbSceneTestSupport.Root(document, "block:1/" + DaggerfallRmbSceneGround.NodeSuffix);
        Assert.NotEqual(south.MeshIndex, north.MeshIndex);
        Assert.Equal(StoredTiles, Tiles(document.Meshes[south.MeshIndex!.Value]));
        Assert.Equal(ShiftedTiles, Tiles(document.Meshes[north.MeshIndex!.Value]));
        Assert.Equal(DaggerfallRmbSceneUnits.BlockOffset(0, 1), north.LocalTransform);
        using var location = JsonDocument.Parse(Assert.Single(document.NativeStates,
            static row => row.Kind == DaggerfallRmbSceneNativeState.LocationKind).PayloadJson);
        Assert.Equal(CellShifts, location.RootElement.GetProperty("cells").EnumerateArray()
            .Select(static cell => cell.GetProperty("groundShifted").GetBoolean()));
        var hash = Convert.ToHexStringLower(SHA256.HashData(files["TESTAA00.RMB"]));
        var text = "Shift Town\n0,0,0,TESTAA00.RMB," + hash + "\n1,0,1,TESTAA00.RMB," + hash + ",ground-shifted\n";
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text))),
            document.SourceProvenance!.Sha256);
    }

    /// <summary>The companions: the usual ones plus every ground set (one chiral 64 x 64 record) and nature set (6 records).</summary>
    private static Dictionary<string, byte[]> Companions()
    {
        var companions = DaggerfallSceneTestSupport.Companions();
        foreach (var archive in new[] { 2, 102, 302, 303, 304, 402 })
        {
            companions[string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}")] = ChiralGround();
        }

        foreach (var archive in new[] { 502, 503, 504, 505, 510 })
        {
            companions[string.Create(CultureInfo.InvariantCulture, $"TEXTURE.{archive:D3}")] =
                DaggerfallSceneTestSupport.Sprites(0, Enumerable.Repeat((2, 4), 6).ToArray());
        }

        return companions;
    }

    /// <summary>
    ///     A TEXTURE file whose record 0 is 64 x 64 with index 1, 2, 5 or 6 in its top-left, top-right, bottom-left and
    ///     bottom-right quadrants (row 0 the top): a texture no turn or mirror maps onto itself.
    /// </summary>
    private static byte[] ChiralGround()
    {
        var pixels = new byte[64 * 64];
        for (var v = 0; v < 64; v++)
        {
            for (var u = 0; u < 64; u++)
            {
                pixels[v * 64 + u] = (byte)((u < 32 ? 1 : 2) + (v < 32 ? 0 : 4));
            }
        }

        var (bytes, _) = XnGineTestTextureBuilder.TextureFile("Ground",
            new XnGineTestTextureBuilder.TextureRecord(64, 64, [pixels]));
        return bytes;
    }

    /// <summary>The quadrant of the chiral texture a vertex's UV samples (texel floor(uv x 64)).</summary>
    private static int Quadrant(ScenePrimitive primitive, Vector3 position)
    {
        var vertex = Assert.Single(primitive.Vertices, candidate => candidate.Position == position);
        var u = (int)MathF.Floor(vertex.TexCoord.X * 64);
        var v = (int)MathF.Floor(vertex.TexCoord.Y * 64);
        return (u < 32 ? 1 : 2) + (v < 32 ? 0 : 4);
    }

    /// <summary>The text of a document's ground diagnostic.</summary>
    private static string GroundMessage(ModelDocument document)
    {
        return Assert.Single(document.Diagnostics,
                static diagnostic => diagnostic.Code == DaggerfallRmbSceneDiagnostics.Ground).Message
            .Resolve(SharedStrings.Create(CultureInfo.InvariantCulture));
    }

    /// <summary>
    ///     The (row, column) of every quad of a ground mesh, read off its first vertex, the north-west corner (document
    ///     (65,536 column, 0, 256 + 65,536 row)), in order.
    /// </summary>
    private static (int Row, int Column)[] Tiles(SceneMesh mesh)
    {
        return mesh.Primitives.SelectMany(static primitive => primitive.Vertices.Where(static (_, index) => index % 4 == 0))
            .Select(static vertex => ((int)((vertex.Position.Z - 256) / 65536), (int)(vertex.Position.X / 65536)))
            .Order().ToArray();
    }

    /// <summary>The ground document's mesh of the block read alone: the mesh of the node under the ground's placement root.</summary>
    private static SceneMesh GroundMesh(ModelDocument document)
    {
        var root = DaggerfallRmbSceneTestSupport.Root(document, DaggerfallRmbSceneGround.PlacementIdentity);
        var node = document.Nodes[Assert.Single(root.Children)];
        Assert.Equal(DaggerfallRmbSceneGround.NodeSuffix, node.Name);
        return document.Meshes[node.MeshIndex!.Value];
    }
}
