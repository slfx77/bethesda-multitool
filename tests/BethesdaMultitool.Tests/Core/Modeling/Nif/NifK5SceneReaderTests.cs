using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K5 Skyrim SE scene graphs through the full reader: BSTriShape geometry from its own BSVertexDataSSE
///     data, skinned shapes from their NiSkinPartition's vertex data and shape-indexed partition triangles, the FaceGen
///     BSDynamicTriShape's Vector4 positions, the terrain's BSSubIndexTriShape, and the shapes that store no vertex data.
///     Fixtures are hand-laid from nif.xml (<see cref="NifK5SkyrimSeFixtures" />); each test names the wrong reading it
///     refuses.
/// </summary>
public sealed class NifK5SceneReaderTests
{
    /// <summary>The triangle the partition view reports for partition 1, in shape indices.</summary>
    private static readonly int[] PartitionOneTriangle = [0, 1, 2];

    /// <summary>
    ///     The root's translation and the shape's float32 positions, normal bytes (b / 127.5 - 1), half-float UVs and color
    ///     bytes (b / 255) reach the document exactly, in stored order, and the document passes Shared's structure
    ///     validation. The shape is its own data block: it, its shader and its texture set are Typed.
    /// </summary>
    [Fact]
    public void StaticShapeStreamsAreRead()
    {
        var result = Read(NifK5SkyrimSeFixtures.Scene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        Assert.Equal(new Vector3(1f, 2f, 3f), Assert.Single(document.Nodes, node => node.Name == "Root")
            .LocalTransform.Translation);
        var primitive = PrimitiveOf(document, "Shape");
        Assert.Equal(3, primitive.Vertices.Count);
        Assert.Equal([0, 1, 2], primitive.Indices);
        Assert.Equal(new Vector3(2f, 0f, 0f), primitive.Vertices[1].Position);
        Assert.Equal(new Vector3(0f, 3f, 0f), primitive.Vertices[2].Position);
        var normal = new Vector3(NifK5SkyrimSeFixtures.Unit(128), NifK5SkyrimSeFixtures.Unit(128),
            NifK5SkyrimSeFixtures.Unit(255));
        Assert.All(primitive.Vertices, vertex => Assert.Equal(normal, vertex.Normal));
        Assert.Equal(SceneNormalMode.Vertex, primitive.NormalMode);
        Assert.Equal(new Vector2(0f, 1f), primitive.Vertices[2].TexCoord);
        Assert.Equal(new Vector4(1f, 0f, 0f, 128 / 255f), primitive.Vertices[0].Color);
        Assert.NotNull(primitive.PrimaryColorAttributeIndex);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK5SkyrimSeFixtures.ShapeBlock));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK5SkyrimSeFixtures.ShaderBlock));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, 3));
        var facts = PayloadOf(document, primitive)["vertexData"]!.AsObject();
        Assert.Equal($"0x{NifK5SkyrimSeFixtures.Descriptor(NifK5SkyrimSeFixtures.StaticAttributes):X16}",
            facts["vertexDesc"]!.GetValue<string>());
        Assert.StartsWith("the shape's own Vertex Data", facts["source"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     SE positions are float32 whatever Full_Precision says (census control V2: every static retail position lies
    ///     inside its Bounding Sphere read as float32, 6,699 of 73,399 shapes as half floats). The same stored bytes read as
    ///     three half floats give a different triangle, and setting the Full_Precision bit changes nothing.
    /// </summary>
    [Fact]
    public void PositionsAreFloat32WhateverFullPrecisionSays()
    {
        var primitive = PrimitiveOf(Read(NifK5SkyrimSeFixtures.Scene()).Document, "Shape");
        var withBit = PrimitiveOf(Read(NifK5SkyrimSeFixtures.Scene(NifK5SkyrimSeFixtures.StaticAttributes |
            NifK5SkyrimSeFixtures.FullPrecisionBit)).Document, "Shape");
        for (var v = 0; v < 3; v++)
        {
            var (x, y, z) = NifK5SkyrimSeFixtures.Positions[v];
            var stored = new Vector3(x, y, z);
            Assert.Equal(stored, primitive.Vertices[v].Position);
            Assert.Equal(stored, withBit.Vertices[v].Position);
        }

        // The near miss: the first six stored bytes of vertex 1 (2f, 0f) read as halves are (0, 2, 0), not (2, 0, 0).
        var bytes = BitConverter.GetBytes(2f).Concat(BitConverter.GetBytes(0f)).ToArray();
        var halves = new Vector3((float)BitConverter.ToHalf(bytes, 0), (float)BitConverter.ToHalf(bytes, 2),
            (float)BitConverter.ToHalf(bytes, 4));
        Assert.NotEqual(halves, primitive.Vertices[1].Position);
    }

    /// <summary>
    ///     The vertex stride is the BSVertexDataSSE struct the attribute bits select (census control V1: the descriptor's
    ///     size nibble agrees on 101,269 of 101,269 retail shapes and partitions, and a fixed 32-byte vertex fails 25,704),
    ///     and the shape must tile under it: four bytes per vertex the attributes do not name refuse the file as corrupt
    ///     input instead of being skipped. Control: the same shape without them reads.
    /// </summary>
    [Fact]
    public void StrideFollowsTheAttributeBits()
    {
        var error = Assert.Throws<InvalidDataException>(() => Read(NifK5SkyrimSeFixtures.Scene(trailingVertexBytes: 4)));
        Assert.StartsWith($"NIF block {NifK5SkyrimSeFixtures.ShapeBlock} (BSTriShape)", error.Message,
            StringComparison.Ordinal);
        Assert.Equal(3, PrimitiveOf(Read(NifK5SkyrimSeFixtures.Scene()).Document, "Shape").Vertices.Count);
    }

    /// <summary>
    ///     The typed tangent is the stored Bitangent (X the float after the position, Y and Z the fourth bytes of the
    ///     normal and the tangent), which runs along +dP/du (census control V4: 48,283,994 of 48,633,135 corner samples),
    ///     and the stored Tangent, which runs along +dP/dv, gives only the handedness: w = sign(dot(cross(N, B), -T)) = -1
    ///     for this unmirrored mapping. The wrong reading (the stored Tangent as the glTF tangent) would give (0.004, 1,
    ///     0.004).
    /// </summary>
    [Fact]
    public void TangentIsTheStoredBitangent()
    {
        var primitive = PrimitiveOf(Read(NifK5SkyrimSeFixtures.Scene()).Document, "Shape");
        var tangents = Assert.IsType<SceneTangents>(primitive.Tangents);
        var expected = new Vector4(NifK5SkyrimSeFixtures.BitangentX, NifK5SkyrimSeFixtures.Unit(128),
            NifK5SkyrimSeFixtures.Unit(128), -1f);
        Assert.All(tangents.Values, value => Assert.Equal(expected, value));
        var storedTangent = new Vector3(NifK5SkyrimSeFixtures.Unit(128), NifK5SkyrimSeFixtures.Unit(255),
            NifK5SkyrimSeFixtures.Unit(128));
        Assert.NotEqual(storedTangent, new Vector3(tangents.Values[0].X, tangents.Values[0].Y, tangents.Values[0].Z));

        var withoutTangents = PrimitiveOf(Read(NifK5SkyrimSeFixtures.Scene(NifK5SkyrimSeFixtures.VertexBit |
            NifK5SkyrimSeFixtures.UvBit | NifK5SkyrimSeFixtures.NormalBit)).Document, "Shape");
        Assert.Null(withoutTangents.Tangents);
    }

    /// <summary>
    ///     BMT's renderer (NifSubmeshExtractor.ExtractBsTriShape, the World tab's BSTriShape decode) reads the same
    ///     positions, normals, UVs, colors and bitangents from the same bytes as the model reader, which reads the schema
    ///     decoder's value tree: two independent decodes of one layout that must agree.
    /// </summary>
    [Fact]
    public void RendererDecodeAgrees()
    {
        var bytes = NifK5SkyrimSeFixtures.Scene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var submesh = NifSubmeshExtractor.ExtractBsTriShape(bytes, info.Blocks[NifK5SkyrimSeFixtures.ShapeBlock], false,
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
            Assert.Equal(new Vector4(submesh.VertexColors![v * 4] / 255f, submesh.VertexColors[v * 4 + 1] / 255f,
                submesh.VertexColors[v * 4 + 2] / 255f, submesh.VertexColors[v * 4 + 3] / 255f), vertex.Color);
            Assert.Equal(new Vector3(submesh.Bitangents![v * 3], submesh.Bitangents[v * 3 + 1],
                submesh.Bitangents[v * 3 + 2]), new Vector3(tangents.Values[v].X, tangents.Values[v].Y,
                tangents.Values[v].Z));
        }
    }

    /// <summary>
    ///     A skinned SE shape stores no vertex data of its own (Data Size, Num Vertices and Num Triangles 0 on every retail
    ///     skinned BSTriShape, census S1): the four vertices come from its NiSkinPartition's Vertex Data and the triangles
    ///     from the partitions' Triangles Copy in partition order. The skin is typed with one joint, each face carries its
    ///     partition's body part (32, then 38), and the partition, which fed the geometry, is Typed. Control: another body
    ///     part for partition 1 reaches face 1 unchanged.
    /// </summary>
    [Fact]
    public void SkinnedShapeReadsThePartitionVertexData()
    {
        var result = Read(NifK5SkyrimSeFixtures.SkinnedScene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var primitive = PrimitiveOf(document, "Body");
        Assert.Equal(4, primitive.Vertices.Count);
        Assert.Equal([0, 1, 2, 1, 3, 2], primitive.Indices);
        Assert.Equal(new Vector3(2f, 3f, 0f), primitive.Vertices[3].Position);
        Assert.NotNull(primitive.SkinInfluences);
        Assert.Single(Assert.Single(document.Skins).JointNodeIndices);
        Assert.Equal(new ushort[] { 32, 38 }, BodyParts(primitive));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, 5));
        var facts = PayloadOf(document, primitive)["vertexData"]!.AsObject();
        Assert.Equal(5, facts["partitionBlock"]!.GetValue<int>());
        Assert.Equal(2, facts["partitionTriangles"]!["copyEqualsTriangles"]!.GetValue<int>());

        var control = Read(NifK5SkyrimSeFixtures.SkinnedScene(bodyPart1: 40)).Document;
        Assert.Equal(new ushort[] { 32, 40 }, BodyParts(PrimitiveOf(control, "Body")));
    }

    /// <summary>
    ///     SE partitions store their triangles in SHAPE vertex indices, each in the partition's vertex map (census control
    ///     P1: 41,900 of 41,900 retail partitions), so the partition view translates them through the inverse map. The BS
    ///     83 reading, partition-local indices, refuses this file (partition 1 stores point 3 with three vertices), as it
    ///     would 24,456 retail partitions. The SE partition also decodes strictly through the schema decoder, whose strict
    ///     grammar now divides Data Size by Vertex Size.
    /// </summary>
    [Fact]
    public void PartitionTrianglesAreShapeIndices()
    {
        var bytes = NifK5SkyrimSeFixtures.SkinnedScene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);
        var partition = decoder.Decode(5, NifDecodeMode.Strict);
        Assert.Equal(4, Assert.IsType<NifArrayValue>(partition.Root.Get("Vertex Data")).Count);

        var views = NifSkinPartitionView.ReadAll(partition, 1, 4, trianglesInShapeIndices: true);
        Assert.Equal(PartitionOneTriangle, views[1].Triangles!.Indices);
        Assert.Equal(new ushort[] { 1, 3, 2 }, views[1].VertexMap);

        var error = Assert.Throws<InvalidDataException>(() => NifSkinPartitionView.ReadAll(partition, 1, 4));
        Assert.Contains("is not below the partition's Num Vertices", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A BSDynamicTriShape's positions are its Vertices array (its descriptor has no Vertex bit, as on all 21,589 retail
    ///     ones) and the w of each entry is the bitangent X (census control D1: with w as the X the stored bitangent runs
    ///     along +dP/du on 99.58% of corner samples, 94.83% with w ignored). Control: the typed tangent's X is the stored w
    ///     (1), not 0.
    /// </summary>
    [Fact]
    public void DynamicShapePositionsComeFromItsVertices()
    {
        var result = Read(NifK5SkyrimSeFixtures.DynamicScene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var primitive = PrimitiveOf(document, "Body");
        Assert.Equal(4, primitive.Vertices.Count);
        for (var v = 0; v < 4; v++)
        {
            var (x, y, z) = NifK5SkyrimSeFixtures.Positions[v];
            Assert.Equal(new Vector3(x, y, z), primitive.Vertices[v].Position);
        }

        var tangents = Assert.IsType<SceneTangents>(primitive.Tangents);
        Assert.All(tangents.Values, value => Assert.Equal(NifK5SkyrimSeFixtures.BitangentX, value.X));
        var dynamic = PayloadOf(document, primitive)["vertexData"]!["dynamic"]!.AsObject();
        Assert.False(dynamic["vertexDataStoresPositions"]!.GetValue<bool>());
        Assert.Equal(4, dynamic["vertices"]!.GetValue<int>());
        Assert.NotNull(primitive.SkinInfluences);
    }

    /// <summary>
    ///     A terrain BSSubIndexTriShape with no shader is typed geometry without a material; its SE segment list stays in the
    ///     primitive's native facts. Control: the lighting-shaded BSTriShape has a material.
    /// </summary>
    [Fact]
    public void SubIndexShapeReadsWithoutAMaterial()
    {
        var result = Read(NifK5SkyrimSeFixtures.SubIndexScene());
        SceneValidation.ValidateStructure(result.Document);
        var primitive = PrimitiveOf(result.Document, "Shape");
        Assert.Null(primitive.MaterialIndex);
        Assert.Equal(SceneNormalMode.Flat, primitive.NormalMode);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK5SkyrimSeFixtures.ShapeBlock));
        var segments = PayloadOf(result.Document, primitive)["vertexData"]!["segments"]!.AsObject();
        Assert.Equal(1L, segments["numSegments"]!.GetValue<long>());

        Assert.NotNull(PrimitiveOf(Read(NifK5SkyrimSeFixtures.Scene()).Document, "Shape").MaterialIndex);
    }

    /// <summary>
    ///     A shape that stores no vertex data and names no partition (37 retail BSTriShape) yields no primitive: its node is
    ///     placed without a mesh and the shape is NativeOnly with the empty-geometry reason. Control: the same shape with its
    ///     vertex data is typed.
    /// </summary>
    [Fact]
    public void ShapeWithoutVertexDataStaysNative()
    {
        var result = Read(NifK5SkyrimSeFixtures.EmptyShapeScene());
        SceneValidation.ValidateStructure(result.Document);
        Assert.Null(Assert.Single(result.Document.Nodes, node => node.Name == "Shape").MeshIndex);
        var row = Assert.Single(result.Coverage.Classifications,
            classification => classification.ElementIdentity == $"block:{NifK5SkyrimSeFixtures.ShapeBlock}");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, row.Kind);
        Assert.Equal(NifModelCoverage.EmptyGeometryReason, row.Reason);

        Assert.Equal(ModelSourceCoverageKind.Typed,
            Kind(Read(NifK5SkyrimSeFixtures.Scene()), NifK5SkyrimSeFixtures.ShapeBlock));
    }

    /// <summary>
    ///     A shape's particle data (half-float copies of its vertices, normals and triangles, on 524 retail shapes) decodes
    ///     with it and stays native: the primitive is the vertex data's, and the stored size is a fact.
    /// </summary>
    [Fact]
    public void ParticleDataStaysNative()
    {
        var document = Read(NifK5SkyrimSeFixtures.Scene(particleDataSize: 42)).Document;
        var primitive = PrimitiveOf(document, "Shape");
        Assert.Equal(3, primitive.Vertices.Count);
        Assert.Equal(42L, PayloadOf(document, primitive)["vertexData"]!["particleDataSize"]!.GetValue<long>());
    }

    /// <summary>
    ///     A non-finite stored position on a drawn SE shape is corrupt input under the existing rule (four retail files),
    ///     and the refusal names the shape block.
    /// </summary>
    [Fact]
    public void NonFinitePositionRefusesTheFile()
    {
        var bytes = NifK5SkyrimSeFixtures.Scene(positionBytes: v => v == 1
            ? BitConverter.GetBytes(float.NaN).Concat(new byte[8]).ToArray()
            : BitConverter.GetBytes(0f).Concat(BitConverter.GetBytes((float)v)).Concat(new byte[4]).ToArray());
        var error = Assert.Throws<InvalidDataException>(() => Read(bytes));
        Assert.StartsWith($"NIF block {NifK5SkyrimSeFixtures.ShapeBlock} (BSTriShape)", error.Message,
            StringComparison.Ordinal);
        Assert.EndsWith("is not finite.", error.Message, StringComparison.Ordinal);
    }

    private static ushort[] BodyParts(ScenePrimitive primitive)
    {
        var stream = Assert.Single(primitive.Attributes,
            attribute => attribute.Name == NifModelDismemberFaces.BodyPartAttribute);
        Assert.Equal(SceneAttributeDomain.Face, stream.Domain);
        return Enumerable.Range(0, stream.Count).Select(face => BitConverter.ToUInt16(stream.GetTupleBytes(face)))
            .ToArray();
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
