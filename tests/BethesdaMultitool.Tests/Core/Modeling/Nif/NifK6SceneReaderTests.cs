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
///     Cut-2 package K6 Fallout 4 scene graphs through the full reader: BSTriShape, BSSubIndexTriShape and
///     BSMeshLODTriShape geometry from their own BSVertexData (half-float positions unless Full_Precision is set), the
///     BS 130 segment and LOD facts, the retail .btr land layout, and the shapes that store no vertex data. Fixtures
///     are hand-laid from nif.xml (<see cref="NifK6Fallout4Fixtures" />); each test names the wrong reading it refuses.
/// </summary>
public sealed class NifK6SceneReaderTests
{
    /// <summary>
    ///     The root's translation and the shape's half-float positions (widened exactly), normal bytes (b / 127.5 - 1),
    ///     half-float UVs and color bytes (b / 255) reach the document in stored order, and the document passes
    ///     Shared's structure validation. The facts name the BSVertexData struct and the half precision. Control: the
    ///     stored bytes of vertex 1's x and y (halves 2 and 0) read as one float32, the Skyrim SE layout, are not 2.
    /// </summary>
    [Fact]
    public void HalfPositionsAreWidenedExactly()
    {
        var result = Read(NifK6Fallout4Fixtures.Scene());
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
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK6Fallout4Fixtures.ShapeBlock));
        var facts = PayloadOf(document, primitive)["vertexData"]!.AsObject();
        Assert.Equal("BSVertexData", facts["vertexStruct"]!.GetValue<string>());
        Assert.StartsWith("half float", facts["positionPrecision"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(NifK6Fallout4Fixtures.Stride(NifK6Fallout4Fixtures.StaticAttributes),
            facts["vertexStride"]!.GetValue<int>());

        var storedHalves = BitConverter.GetBytes(NifK6Fallout4Fixtures.Half(2f))
            .Concat(BitConverter.GetBytes(NifK6Fallout4Fixtures.Half(0f))).ToArray();
        Assert.NotEqual(2f, BitConverter.ToSingle(storedHalves));
    }

    /// <summary>
    ///     With Full_Precision set the position is a float32 Vector3 and the bitangent X a float (a 32-byte vertex for
    ///     the static set, against 24 with halves), read exactly, and the facts say so. Control: the half and full
    ///     layouts of the same attributes differ in stride, so a reader that ignored the bit would not tile either
    ///     file.
    /// </summary>
    [Fact]
    public void FullPrecisionPositionsAreFloat32()
    {
        const int full = NifK6Fallout4Fixtures.StaticAttributes | NifK6Fallout4Fixtures.FullPrecisionBit;
        var document = Read(NifK6Fallout4Fixtures.Scene(full)).Document;
        var primitive = PrimitiveOf(document, "Shape");
        for (var v = 0; v < 3; v++)
        {
            var (x, y, z) = NifK6Fallout4Fixtures.Positions[v];
            Assert.Equal(new Vector3(x, y, z), primitive.Vertices[v].Position);
        }

        var facts = PayloadOf(document, primitive)["vertexData"]!.AsObject();
        Assert.StartsWith("float32", facts["positionPrecision"]!.GetValue<string>(), StringComparison.Ordinal);
        Assert.Equal(32, NifK6Fallout4Fixtures.Stride(full));
        Assert.Equal(24, NifK6Fallout4Fixtures.Stride(NifK6Fallout4Fixtures.StaticAttributes));
    }

    /// <summary>
    ///     The vertex stride is the BSVertexData struct the attribute bits select (census control V1: the descriptor's
    ///     size nibble equals it on 153,897 of 153,897 retail shapes that store data, and the BSVertexDataSSE struct
    ///     differs on 134,984 of them), and the shape must tile under it: four bytes per vertex the attributes do not
    ///     name refuse the file as corrupt input. Control: the same shape without them reads.
    /// </summary>
    [Fact]
    public void StrideFollowsTheAttributeBits()
    {
        var error = Assert.Throws<InvalidDataException>(() =>
            Read(NifK6Fallout4Fixtures.Scene(trailingVertexBytes: 4)));
        Assert.StartsWith($"NIF block {NifK6Fallout4Fixtures.ShapeBlock} (BSTriShape)", error.Message,
            StringComparison.Ordinal);
        Assert.Equal(3, PrimitiveOf(Read(NifK6Fallout4Fixtures.Scene()).Document, "Shape").Vertices.Count);
    }

    /// <summary>
    ///     The typed tangent is the stored Bitangent (X the half float after the position, widened, Y and Z the fourth
    ///     bytes of the normal and the tangent), which runs along +dP/du (census control V4: 80,090,174 of 80,186,778
    ///     retail corner samples), and the stored Tangent, which runs along +dP/dv (80,067,137), gives only the
    ///     handedness: w = -1 for this unmirrored mapping. Control: the stored Tangent is not the typed tangent.
    /// </summary>
    [Fact]
    public void TangentIsTheStoredBitangent()
    {
        var primitive = PrimitiveOf(Read(NifK6Fallout4Fixtures.Scene()).Document, "Shape");
        var tangents = Assert.IsType<SceneTangents>(primitive.Tangents);
        var expected = new Vector4(NifK6Fallout4Fixtures.BitangentX, NifK6Fallout4Fixtures.Unit(128),
            NifK6Fallout4Fixtures.Unit(128), -1f);
        Assert.All(tangents.Values, value => Assert.Equal(expected, value));
        var storedTangent = new Vector3(NifK6Fallout4Fixtures.Unit(128), NifK6Fallout4Fixtures.Unit(255),
            NifK6Fallout4Fixtures.Unit(128));
        Assert.NotEqual(storedTangent, new Vector3(tangents.Values[0].X, tangents.Values[0].Y, tangents.Values[0].Z));
    }

    /// <summary>
    ///     BMT's renderer (NifSubmeshExtractor.ExtractBsTriShape, the World tab's BSTriShape decode, which reads
    ///     Fallout 4 half positions) reads the same positions, normals, UVs, colors and bitangents from the same bytes
    ///     as the model reader, which reads the schema decoder's value tree: two independent decodes of one layout that
    ///     must agree.
    /// </summary>
    [Fact]
    public void RendererDecodeAgrees()
    {
        var bytes = NifK6Fallout4Fixtures.Scene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, info.Blocks[NifK6Fallout4Fixtures.ShapeBlock], false,
            info.BsVersion, info.BinaryVersion, Matrix4x4.Identity);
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
    ///     A BSSubIndexTriShape with the BS 130 segment layout (one segment with one sub-segment, Total Segments above
    ///     Num Segments, so the shared Segment Data and its .ssf path follow) decodes strictly and draws every stored
    ///     triangle; the segments stay in the primitive's native facts. Control: the BSSubIndexTriShape of
    ///     <see cref="NifK6Fallout4Fixtures.Scene" />, whose segment count equals its total, stores no Segment Data.
    /// </summary>
    [Fact]
    public void SubIndexSegmentsStayNative()
    {
        var result = Read(NifK6Fallout4Fixtures.SegmentedScene());
        SceneValidation.ValidateStructure(result.Document);
        var primitive = PrimitiveOf(result.Document, "Shape");
        Assert.Equal(4, primitive.Vertices.Count);
        Assert.Equal([0, 1, 2, 1, 3, 2], primitive.Indices);
        Assert.Null(primitive.MaterialIndex);
        var segments = PayloadOf(result.Document, primitive)["vertexData"]!["segments"]!.AsObject();
        Assert.Equal(2L, segments["numPrimitives"]!.GetValue<long>());
        Assert.Equal(1L, segments["numSegments"]!.GetValue<long>());
        Assert.Equal(2L, segments["totalSegments"]!.GetValue<long>());
        Assert.NotNull(segments["segmentData"]);
        Assert.Contains(@"meshes\k6\shape.ssf", segments["segmentData"]!.ToJsonString().Replace(@"\\", @"\"),
            StringComparison.Ordinal);

        var plain = Read(NifK6Fallout4Fixtures.Scene(shapeType: "BSSubIndexTriShape")).Document;
        var plainSegments = PayloadOf(plain, PrimitiveOf(plain, "Shape"))["vertexData"]!["segments"]!.AsObject();
        Assert.Null(plainSegments["segmentData"]);
    }

    /// <summary>
    ///     A BSMeshLODTriShape carries its whole stored triangle list and keeps its three LOD sizes in the primitive's
    ///     'lod' fact with one LOD-shape diagnostic. Fallout4.exe's rule is Read (1.10.155, FO4-PRECOMBINE2): the sizes
    ///     are cumulative steps, so with sizes (1, 1, 0) level 1 draws 1 triangle and levels 2 and 3 draw 2, and the
    ///     drawn level is 3, the nearest. Near misses: "each level draws only its own range" gives levels 1, 1, 0;
    ///     "level 1 is the finest" names level 1 as drawn; the old label is the string "every stored triangle
    ///     (Assumed)". Second case, a stored tail beyond the sizes, (1, 0, 0) over 2 stored triangles: the primitive
    ///     still holds both (the model reader keeps every stored triangle; a reader that cut the tail gives
    ///     [0, 1, 2]), and the facts say the game draws 1 at every level. Control: a plain BSTriShape raises no
    ///     LOD-shape diagnostic and carries no 'lod' fact.
    /// </summary>
    [Fact]
    public void MeshLodShapeDrawsEveryTriangle()
    {
        var document = Read(NifK6Fallout4Fixtures.MeshLodScene(1, 1, 0)).Document;
        var primitive = PrimitiveOf(document, "Shape");
        Assert.Equal([0, 1, 2, 1, 3, 2], primitive.Indices);
        var lod = PayloadOf(document, primitive)["lod"]!.AsObject();
        Assert.Equal([1UL, 1UL, 0UL], lod["sizes"]!.AsArray().Select(size => size!.GetValue<ulong>()));
        Assert.Equal(3, lod["drawnLevel"]!.GetValue<int>());
        Assert.Equal([1UL, 2UL, 2UL],
            lod["levels"]!.AsArray().Select(level => level!["triangles"]!.GetValue<ulong>()));
        var rule = lod["rule"]!.GetValue<string>();
        Assert.StartsWith("Fallout4.exe (Read, 1.10.155): level L draws the first size[0] + ... + size[L - 1] stored " +
            "triangles", rule, StringComparison.Ordinal);
        Assert.DoesNotContain("Assumed", rule, StringComparison.Ordinal);
        var diagnostic = Assert.Single(document.Diagnostics,
            row => row.Code == NifModelGeometryReader.LodShapeDiagnostic);
        Assert.EndsWith("(Fallout 4: Fallout4.exe draws level 3, the whole sum, nearest; Read in 1.10.155).",
            DiagnosticText(diagnostic), StringComparison.Ordinal);

        var tail = Read(NifK6Fallout4Fixtures.MeshLodScene(1, 0, 0)).Document;
        var tailPrimitive = PrimitiveOf(tail, "Shape");
        Assert.Equal([0, 1, 2, 1, 3, 2], tailPrimitive.Indices);
        var tailLod = PayloadOf(tail, tailPrimitive)["lod"]!.AsObject();
        Assert.Equal(3, tailLod["drawnLevel"]!.GetValue<int>());
        Assert.Equal([1UL, 1UL, 1UL],
            tailLod["levels"]!.AsArray().Select(level => level!["triangles"]!.GetValue<ulong>()));

        var plain = Read(NifK6Fallout4Fixtures.Scene()).Document;
        Assert.DoesNotContain(plain.Diagnostics, row => row.Code == NifModelGeometryReader.LodShapeDiagnostic);
        Assert.False(PayloadOf(plain, PrimitiveOf(plain, "Shape")).ContainsKey("lod"));
    }

    /// <summary>
    ///     A shape whose Data Size is 0 (every shape of the retail MeshesExtra archive, 1,069,144 of them: the
    ///     precombined meshes, whose geometry the NIF does not hold) yields no primitive: its node is placed without a
    ///     mesh and the shape is NativeOnly with the empty-geometry reason. Control: the same shape with its vertex
    ///     data is typed.
    /// </summary>
    [Fact]
    public void ShapeWithoutVertexDataStaysNative()
    {
        var result = Read(NifK6Fallout4Fixtures.EmptyShapeScene());
        SceneValidation.ValidateStructure(result.Document);
        Assert.Null(Assert.Single(result.Document.Nodes, node => node.Name == "Shape").MeshIndex);
        var row = Assert.Single(result.Coverage.Classifications,
            classification => classification.ElementIdentity == $"block:{NifK6Fallout4Fixtures.ShapeBlock}");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(NifModelCoverage.EmptyGeometryReason, row.Reason);

        Assert.Equal(ModelSourceCoverageKind.Typed,
            Kind(Read(NifK6Fallout4Fixtures.Scene()), NifK6Fallout4Fixtures.ShapeBlock));
    }

    /// <summary>
    ///     A retail-shaped .btr land shape (Vertex and UVs only, half positions, a 12-byte vertex) reads as typed
    ///     geometry without a material, with flat normals. Control: its stride is 12, not the 20 the SE struct would
    ///     give.
    /// </summary>
    [Fact]
    public void TerrainLandShapeReads()
    {
        var result = Read(NifK6Fallout4Fixtures.TerrainScene());
        SceneValidation.ValidateStructure(result.Document);
        var primitive = PrimitiveOf(result.Document, "Land");
        Assert.Equal(new Vector3(0f, 3f, 0f), primitive.Vertices[2].Position);
        Assert.Equal(new Vector2(1f, 0f), primitive.Vertices[1].TexCoord);
        Assert.Null(primitive.MaterialIndex);
        Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode);
        Assert.Equal(12, NifK6Fallout4Fixtures.Stride(NifK6Fallout4Fixtures.TerrainAttributes));
        Assert.Equal(20, NifK5SkyrimSeFixtures.Stride(NifK5SkyrimSeFixtures.VertexBit | NifK5SkyrimSeFixtures.UvBit));
    }

    /// <summary>
    ///     A non-finite stored half position on a drawn shape is corrupt input under the existing rule, and the refusal
    ///     names the shape block. Control: the finite fixture reads.
    /// </summary>
    [Fact]
    public void NonFiniteHalfPositionRefusesTheFile()
    {
        var bytes = NifK6Fallout4Fixtures.Scene(positionBytes: v =>
        {
            var x = v == 1 ? BitConverter.HalfToUInt16Bits(Half.NaN) : NifK6Fallout4Fixtures.Half(0f);
            return BitConverter.GetBytes(x).Concat(BitConverter.GetBytes(NifK6Fallout4Fixtures.Half(v)))
                .Concat(BitConverter.GetBytes(NifK6Fallout4Fixtures.Half(0f)))
                .Concat(BitConverter.GetBytes(NifK6Fallout4Fixtures.Half(NifK6Fallout4Fixtures.BitangentX))).ToArray();
        });
        var error = Assert.Throws<InvalidDataException>(() => Read(bytes));
        Assert.StartsWith($"NIF block {NifK6Fallout4Fixtures.ShapeBlock} (BSTriShape)", error.Message,
            StringComparison.Ordinal);
        Assert.EndsWith("is not finite.", error.Message, StringComparison.Ordinal);
        Assert.Equal(3, PrimitiveOf(Read(NifK6Fallout4Fixtures.Scene()).Document, "Shape").Vertices.Count);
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
