using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K7 Fallout 76 scene graphs through the full reader: BSTriShape and BSSubIndexTriShape geometry from
///     their own BSVertexData (the Fallout 4 struct: half-float positions unless Full_Precision is set) behind the BS 155
///     Bounding Box, the .bto shape, and the shapes that store no vertex data. Fixtures are hand-laid from nif.xml
///     (<see cref="NifK7Fallout76Fixtures" />); each test names the wrong reading it refuses.
/// </summary>
public sealed class NifK7SceneReaderTests
{
    /// <summary>
    ///     The root's translation and the shape's half-float positions (widened exactly), normal bytes (b / 127.5 - 1),
    ///     half-float UVs and color bytes (b / 255) reach the document in stored order behind the BS 155 Bounding Box,
    ///     and the document passes Shared's structure validation. Control: the same shape written without its Bounding
    ///     Box (the BS 130 layout) does not tile at BS 155, and the strict read refuses it naming the shape block.
    /// </summary>
    [Fact]
    public void HalfPositionsReadBehindTheBoundingBox()
    {
        var result = Read(NifK7Fallout76Fixtures.Scene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        Assert.Equal(new Vector3(1f, 2f, 3f), Assert.Single(document.Nodes, node => node.Name == "Root")
            .LocalTransform.Translation);
        var primitive = PrimitiveOf(document, "Shape");
        Assert.Equal(3, primitive.Vertices.Count);
        Assert.Equal([0, 1, 2], primitive.Indices);
        for (var v = 0; v < 3; v++)
        {
            var (x, y, z) = NifK6Fallout4Fixtures.Positions[v];
            Assert.Equal(new Vector3(x, y, z), primitive.Vertices[v].Position);
        }

        var normal = new Vector3(NifK6Fallout4Fixtures.Unit(128), NifK6Fallout4Fixtures.Unit(128),
            NifK6Fallout4Fixtures.Unit(255));
        Assert.All(primitive.Vertices, vertex => Assert.Equal(normal, vertex.Normal));
        Assert.Equal(new Vector2(0f, 1f), primitive.Vertices[2].TexCoord);
        Assert.Equal(new Vector4(1f, 0f, 0f, 128 / 255f), primitive.Vertices[0].Color);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK7Fallout76Fixtures.ShapeBlock));
        var facts = PayloadOf(document, primitive)["vertexData"]!.AsObject();
        Assert.Equal("BSVertexData", facts["vertexStruct"]!.GetValue<string>());
        Assert.StartsWith("half float", facts["positionPrecision"]!.GetValue<string>(), StringComparison.Ordinal);

        var error = Assert.Throws<InvalidDataException>(() => Read(NifK7Fallout76Fixtures.Scene(boundingBox: false)));
        Assert.Contains($"block {NifK7Fallout76Fixtures.ShapeBlock}", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The BS 155 Bounding Box (center and half-extents) is kept as the primitive's native fact, exactly as stored.
    ///     Control: a Fallout 4 shape (BS 130) has no Bounding Box and its facts carry none.
    /// </summary>
    [Fact]
    public void BoundingBoxIsANativeFact()
    {
        var document = Read(NifK7Fallout76Fixtures.Scene()).Document;
        var box = PayloadOf(document, PrimitiveOf(document, "Shape"))["vertexData"]!["boundingBox"]!.ToJsonString();
        Assert.Contains("1.5", box, StringComparison.Ordinal);
        Assert.Contains("Center", box, StringComparison.Ordinal);
        Assert.Contains("Dimensions", box, StringComparison.Ordinal);

        var fallout4 = Read(NifK6Fallout4Fixtures.Scene()).Document;
        Assert.False(PayloadOf(fallout4, PrimitiveOf(fallout4, "Shape"))["vertexData"]!.AsObject()
            .ContainsKey("boundingBox"));
    }

    /// <summary>
    ///     With Full_Precision set the position is a float32 Vector3 and the bitangent X a float, read exactly, and the
    ///     facts say so. Control: the half and full layouts of the same attributes differ in stride (24 and 32 bytes).
    /// </summary>
    [Fact]
    public void FullPrecisionPositionsAreFloat32()
    {
        const int full = NifK7Fallout76Fixtures.StaticAttributes | NifK6Fallout4Fixtures.FullPrecisionBit;
        var document = Read(NifK7Fallout76Fixtures.Scene(full)).Document;
        var primitive = PrimitiveOf(document, "Shape");
        for (var v = 0; v < 3; v++)
        {
            var (x, y, z) = NifK6Fallout4Fixtures.Positions[v];
            Assert.Equal(new Vector3(x, y, z), primitive.Vertices[v].Position);
        }

        var facts = PayloadOf(document, primitive)["vertexData"]!.AsObject();
        Assert.StartsWith("float32", facts["positionPrecision"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.NotEqual(NifK6Fallout4Fixtures.Stride(full),
            NifK6Fallout4Fixtures.Stride(NifK7Fallout76Fixtures.StaticAttributes));
    }

    /// <summary>
    ///     The typed tangent is the stored Bitangent, and the stored Tangent gives only the handedness (w = -1 here), as
    ///     at the Fallout 4 key. Control: the stored Tangent is not the typed tangent.
    /// </summary>
    [Fact]
    public void TangentIsTheStoredBitangent()
    {
        var primitive = PrimitiveOf(Read(NifK7Fallout76Fixtures.Scene()).Document, "Shape");
        var tangents = Assert.IsType<SceneTangents>(primitive.Tangents);
        var expected = new Vector4(NifK6Fallout4Fixtures.BitangentX, NifK6Fallout4Fixtures.Unit(128),
            NifK6Fallout4Fixtures.Unit(128), -1f);
        Assert.All(tangents.Values, value => Assert.Equal(expected, value));
        var storedTangent = new Vector3(NifK6Fallout4Fixtures.Unit(128), NifK6Fallout4Fixtures.Unit(255),
            NifK6Fallout4Fixtures.Unit(128));
        Assert.NotEqual(storedTangent, new Vector3(tangents.Values[0].X, tangents.Values[0].Y, tangents.Values[0].Z));
    }

    /// <summary>
    ///     BMT's renderer (NifSubmeshExtractor.ExtractBsTriShape, which skips the BS 155 Bounding Box itself) reads the
    ///     same positions, normals, UVs and bitangents from the same bytes as the model reader, which reads the schema
    ///     decoder's value tree: two independent decodes of one layout that must agree.
    /// </summary>
    [Fact]
    public void RendererDecodeAgrees()
    {
        var bytes = NifK7Fallout76Fixtures.Scene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, info.Blocks[NifK7Fallout76Fixtures.ShapeBlock],
            false, info.BsVersion, info.BinaryVersion, Matrix4x4.Identity);
        Assert.NotNull(submesh);
        var primitive = PrimitiveOf(Read(bytes).Document, "Shape");
        var tangents = Assert.IsType<SceneTangents>(primitive.Tangents);
        for (var v = 0; v < 3; v++)
        {
            var vertex = primitive.Vertices[v];
            Assert.Equal(new Vector3(submesh.Positions[v * 3], submesh.Positions[v * 3 + 1], submesh.Positions[v * 3 + 2]),
                vertex.Position);
            Assert.Equal(new Vector3(submesh.Normals![v * 3], submesh.Normals[v * 3 + 1], submesh.Normals[v * 3 + 2]),
                vertex.Normal);
            Assert.Equal(new Vector2(submesh.UVs![v * 2], submesh.UVs[v * 2 + 1]), vertex.TexCoord);
            Assert.Equal(new Vector3(submesh.Bitangents![v * 3], submesh.Bitangents[v * 3 + 1],
                submesh.Bitangents[v * 3 + 2]), new Vector3(tangents.Values[v].X, tangents.Values[v].Y,
                tangents.Values[v].Z));
        }
    }

    /// <summary>
    ///     A BS 155 BSSubIndexTriShape (one segment covering its triangle) decodes strictly and draws every stored
    ///     triangle, its segments native facts. Control: the plain BSTriShape of the same scene carries no segment
    ///     facts.
    /// </summary>
    [Fact]
    public void SubIndexShapeDrawsEveryTriangle()
    {
        var result = Read(NifK7Fallout76Fixtures.Scene(shapeType: "BSSubIndexTriShape"));
        SceneValidation.ValidateStructure(result.Document);
        var primitive = PrimitiveOf(result.Document, "Shape");
        Assert.Equal([0, 1, 2], primitive.Indices);
        var segments = PayloadOf(result.Document, primitive)["vertexData"]!["segments"]!.AsObject();
        Assert.Equal(1L, segments["numSegments"]!.GetValue<long>());

        var plain = Read(NifK7Fallout76Fixtures.Scene()).Document;
        Assert.False(PayloadOf(plain, PrimitiveOf(plain, "Shape"))["vertexData"]!.AsObject().ContainsKey("segments"));
    }

    /// <summary>
    ///     A shape whose Data Size is 0 yields no primitive: its node is placed without a mesh and the shape is
    ///     NativeOnly with the empty-geometry reason. Control: the same shape with its vertex data is typed.
    /// </summary>
    [Fact]
    public void ShapeWithoutVertexDataStaysNative()
    {
        var result = Read(NifK7Fallout76Fixtures.EmptyShapeScene());
        SceneValidation.ValidateStructure(result.Document);
        Assert.Null(Assert.Single(result.Document.Nodes, node => node.Name == "Shape").MeshIndex);
        var row = Assert.Single(result.Coverage.Classifications,
            classification => classification.ElementIdentity == $"block:{NifK7Fallout76Fixtures.ShapeBlock}");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(NifModelCoverage.EmptyGeometryReason, row.Reason);

        Assert.Equal(ModelSourceCoverageKind.Typed,
            Kind(Read(NifK7Fallout76Fixtures.Scene()), NifK7Fallout76Fixtures.ShapeBlock));
    }

    /// <summary>
    ///     A terrain-style shape at BS 155 (Vertex and UVs only, half positions, a 12-byte vertex) reads as typed
    ///     geometry without a material, with flat normals. Control: its stride is 12, not the 20 the Skyrim SE struct would give.
    /// </summary>
    [Fact]
    public void TerrainObjectShapeReads()
    {
        var result = Read(NifK7Fallout76Fixtures.TerrainScene());
        SceneValidation.ValidateStructure(result.Document);
        var primitive = PrimitiveOf(result.Document, "Land");
        Assert.Equal(new Vector3(0f, 3f, 0f), primitive.Vertices[2].Position);
        Assert.Equal(new Vector2(1f, 0f), primitive.Vertices[1].TexCoord);
        Assert.Null(primitive.MaterialIndex);
        Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode);
        Assert.Equal(12, NifK6Fallout4Fixtures.Stride(NifK6Fallout4Fixtures.TerrainAttributes));
        Assert.Equal(20, NifK5SkyrimSeFixtures.Stride(NifK5SkyrimSeFixtures.VertexBit | NifK5SkyrimSeFixtures.UvBit));
    }

    private static ModelSourceCoverageKind Kind(ModelReadResult result, int block)
    {
        return Assert.Single(result.Coverage.Classifications, row => row.ElementIdentity == $"block:{block}").Kind;
    }

    private static JsonObject PayloadOf(ModelDocument document, ScenePrimitive primitive)
    {
        var meshIndex = document.Meshes.Select((candidate, index) => (candidate, index))
            .Single(pair => pair.candidate.Primitives.Contains(primitive)).index;
        return PrimitivePayload(document, meshIndex);
    }
}
