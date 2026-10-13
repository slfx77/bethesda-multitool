using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K4 scene graphs through the full reader: Skyrim LE nodes and transforms, NiTriShape geometry with the
///     BS 83 data layout (Material CRC included), BSDismemberSkinInstance skins with their body-part face streams, the
///     terrain's BSSegmentedTriShape, and the BSLODTriShape decline. Fixtures are hand-laid from nif.xml
///     (<see cref="NifK4SkyrimFixtures" />).
/// </summary>
public sealed class NifK4SceneReaderTests
{
    /// <summary>
    ///     The root's stored translation, the shape's stored positions, normals, UV set 0 and triangle reach the document
    ///     exactly, and the document passes Shared's structure validation. Control: the same scene without a UV set stores
    ///     zero texture coordinates and leaves every texture layer out with the UV-set diagnostic.
    /// </summary>
    [Fact]
    public void GeometryAndNodeTransformsAreRead()
    {
        var result = Read(NifK4SkyrimFixtures.Scene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var root = Assert.Single(document.Nodes, node => node.Name == "Root");
        Assert.Equal(new Vector3(1f, 2f, 3f), root.LocalTransform.Translation);
        var primitive = PrimitiveOf(document, "Shape");
        Assert.Equal(3, primitive.Vertices.Count);
        Assert.Equal([0, 1, 2], primitive.Indices);
        Assert.Equal(new Vector3(2f, 0f, 0f), primitive.Vertices[1].Position);
        Assert.Equal(new Vector3(0f, 0f, 1f), primitive.Vertices[2].Normal);
        Assert.Equal(new Vector2(0f, 1f), primitive.Vertices[2].TexCoord);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK4SkyrimFixtures.ShapeBlock));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, 2));

        var control = Read(NifK4SkyrimFixtures.Scene(uvs: false)).Document;
        Assert.Empty(NifMaterialFixtures.MaterialOf(control).Layers);
        Assert.Contains(control.Diagnostics, row => row.Code == NifModelMaterialReader.UvSetDiagnostic);
    }

    /// <summary>
    ///     A BSDismemberSkinInstance skin is typed on the existing skin path: one joint, the influences of NiSkinData, and
    ///     the stored body part as a Face-domain stream (the BS 83 partition carries its LOD Level and Global VB bytes).
    ///     Control: a different stored body part reaches the stream unchanged, so the value is not a constant.
    /// </summary>
    [Fact]
    public void DismemberSkinIsTyped()
    {
        var result = Read(NifK4SkyrimFixtures.SkinnedScene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var skin = Assert.Single(document.Skins);
        Assert.Single(skin.JointNodeIndices);
        var primitive = PrimitiveOf(document, "Body");
        Assert.NotNull(primitive.SkinInfluences);
        Assert.Equal((ushort)32, BodyPart(primitive));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, 4));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, 5));
        Assert.Equal("BSDismemberSkinInstance",
            PayloadOf(document, primitive)["skinInstanceType"]!.GetValue<string>());

        var control = Read(NifK4SkyrimFixtures.SkinnedScene(bodyPart: 34)).Document;
        Assert.Equal((ushort)34, BodyPart(PrimitiveOf(control, "Body")));
    }

    /// <summary>
    ///     A terrain BSSegmentedTriShape with no shader link is typed geometry without a material, its segment list kept as
    ///     native state. Control: the lighting-shaded NiTriShape of <see cref="NifK4SkyrimFixtures.Scene" /> has one.
    /// </summary>
    [Fact]
    public void SegmentedTerrainShapeReadsWithoutAMaterial()
    {
        var result = Read(NifK4SkyrimFixtures.Segment());
        SceneValidation.ValidateStructure(result.Document);
        var primitive = PrimitiveOf(result.Document, "Shape");
        Assert.Null(primitive.MaterialIndex);
        Assert.Equal(3, primitive.Vertices.Count);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK4SkyrimFixtures.ShapeBlock));
        Assert.True(BlockPayload(result.Document, NifK4SkyrimFixtures.ShapeBlock)["fields"]!.AsObject()
            .ContainsKey("Segment"));

        Assert.NotNull(PrimitiveOf(Read(NifK4SkyrimFixtures.Scene()).Document, "Shape").MaterialIndex);
    }

    /// <summary>
    ///     BSLODTriShape stays outside the geometry table: its node is placed without a mesh and the block keeps the other-
    ///     geometry reason, and the shader it links is not typed. Control: the same shader linked by an NiTriShape is typed.
    /// </summary>
    [Fact]
    public void LodTriShapeStaysNative()
    {
        var result = Read(NifK4SkyrimFixtures.LodShape());
        var node = Assert.Single(result.Document.Nodes, row => row.Name == "Lod");
        Assert.Null(node.MeshIndex);
        var lod = Assert.Single(result.Coverage.Classifications,
            row => row.ElementIdentity == $"block:{NifK4SkyrimFixtures.ShapeBlock}");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, lod.Kind);
        Assert.Equal(NifModelCoverage.OtherGeometryReason, lod.Reason);
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, Kind(result, NifK4SkyrimFixtures.ShaderBlock));

        Assert.Equal(ModelSourceCoverageKind.Typed,
            Kind(Read(NifK4SkyrimFixtures.Scene()), NifK4SkyrimFixtures.ShaderBlock));
    }

    private static ushort BodyPart(ScenePrimitive primitive)
    {
        var stream = Assert.Single(primitive.Attributes,
            attribute => attribute.Name == NifModelDismemberFaces.BodyPartAttribute);
        Assert.Equal(SceneAttributeDomain.Face, stream.Domain);
        return BitConverter.ToUInt16(stream.GetTupleBytes(0));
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
