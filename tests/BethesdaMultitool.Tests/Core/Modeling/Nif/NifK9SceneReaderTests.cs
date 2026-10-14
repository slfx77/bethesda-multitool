using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifK9OblivionTenFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifMaterialFixtures;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K9 scene reading at the Gamebryo 10.x keys (Oblivion's 10.0.1.0 to 10.2.0.0 meshes), against fixtures
///     hand-laid from nif.xml (<see cref="NifK9OblivionTenFixtures" />) and literal expected values: the geometry of every
///     key with its version-gated fields, the properties and base texture, the NiSkinData skins and the partition
///     NiSkinData links through 10.1.0.0, the Billboard Mode field from 10.1.0.0, and the controllers that stay native.
/// </summary>
public sealed class NifK9SceneReaderTests
{
    private static readonly int[] TriangleIndices = [0, 1, 2];

    /// <summary>Vertex 0's weights in bone order: 0.75 on the hip, 0.25 on the spine.</summary>
    private static readonly float[] HipFirstWeights = [0.75f, 0.25f];

    /// <summary>Vertex 0's joint slots: the first bone, then the second.</summary>
    private static readonly int[] FirstJointSlots = [0, 1];

    /// <summary>
    ///     The geometry reads at every key: the NiTriShape's triangle, positions, normals and UVs (absent at 10.1.0.101 and
    ///     10.2.0.0 BS 11, whose bounds have no NiTriShape) and the NiTriStrips' four-point strip as two triangles, each
    ///     typed with its data. The data fields differ by key (Group ID, Keep and Compress Flags, Has Triangles, Has Points
    ///     are each absent at some), so each key is the others' control.
    /// </summary>
    [Theory]
    [InlineData("10.0.1.0")]
    [InlineData("10.0.1.2 BS 1")]
    [InlineData("10.0.1.2 BS 3")]
    [InlineData("10.1.0.101")]
    [InlineData("10.1.0.106")]
    [InlineData("10.2.0.0 BS 9")]
    [InlineData("10.2.0.0 BS 11")]
    public void GeometryReadsAtEveryKey(string key)
    {
        var shape = key is not ("10.1.0.101" or "10.2.0.0 BS 11");
        var result = Read(SceneAt(key));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        if (shape)
        {
            var primitive = PrimitiveOf(document, "Shape");
            Assert.Equal(TriangleIndices, primitive.Indices);
            Assert.Equal(new Vector3(2, 0, 0), primitive.Vertices[1].Position);
            Assert.Equal(Vector3.UnitZ, primitive.Vertices[1].Normal);
            Assert.Equal(new Vector2(1, 0), primitive.Vertices[1].TexCoord);
            Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:1").Kind);
            Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:2").Kind);
        }

        var strips = PrimitiveOf(document, "Strips");
        Assert.Equal(4, strips.Vertices.Count);
        Assert.Equal(6, strips.Indices.Count);
        Assert.Equal(new Vector3(1, 1, 1), strips.Vertices[3].Position);
        Assert.Equal(new Vector2(1, 1), strips.Vertices[3].TexCoord);
        var stripsBlock = shape ? 6 : 4;
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification($"block:{stripsBlock}").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed,
            result.Coverage.GetClassification($"block:{stripsBlock + 1}").Kind);
    }

    /// <summary>
    ///     Data or properties laid out at another key's field versions do not tile, and the read is refused as invalid
    ///     data: the 10.1.0.106 data layout (Keep and Compress Flags, Has Triangles, Has Points) in a 10.0.1.0 or 10.0.1.2
    ///     stream, the 10.2.0.0 layout (Group ID) in a 10.1.0.106 stream, and the 10.1.0.106 property layout (no Flags, a
    ///     texture transform bool, Pixel Data and Direct Render) in a 10.0.1.0 stream. Control: each stream with its own
    ///     layouts reads (<see cref="GeometryReadsAtEveryKey" />).
    /// </summary>
    [Theory]
    [InlineData("10.0.1.0", "10.1.0.106", false)]
    [InlineData("10.0.1.2 BS 1", "10.1.0.106", false)]
    [InlineData("10.1.0.106", "10.2.0.0 BS 9", false)]
    [InlineData("10.0.1.0", "10.1.0.106", true)]
    public void AnotherKeysLayoutIsRefused(string key, string layout, bool properties)
    {
        var other = KeyOf(layout);
        var options = properties
            ? new NifK9SceneOptions { PropertyLayout = other }
            : new NifK9SceneOptions { DataLayout = other };
        Assert.Throws<InvalidDataException>(() => Read(NifK9OblivionTenFixtures.Scene(KeyOf(key), options)));
        Assert.NotEmpty(Read(NifK9OblivionTenFixtures.Scene(KeyOf(key))).Document.Meshes);
    }

    /// <summary>
    ///     The NiMaterialProperty's colors and glossiness and the texturing property's base map at a key that stores the
    ///     properties' Flags (10.0.1.0) and one that does not (10.2.0.0 BS 9): the authored name, the sampler from Clamp Mode
    ///     3 (WRAP_S_WRAP_T) and Filter Mode 2 (FILTER_TRILERP), UV set 0.
    /// </summary>
    [Theory]
    [InlineData("10.0.1.0")]
    [InlineData("10.2.0.0 BS 9")]
    public void MaterialAndBaseMapReadFromTheProperties(string key)
    {
        var document = Read(SceneAt(key)).Document;
        var source = MaterialOf(document).Source!;
        Assert.Equal(new Vector4(0.6f, 0.7f, 0.8f, 1f), source.BaseColor);
        Assert.Equal(new Vector3(0.2f, 0.3f, 0.4f), source.AmbientColor);
        Assert.Equal(17f, source.Glossiness);
        var baseLayer = Assert.Single(source.Layers, static layer => layer.Role == SceneTextureLayerRole.BaseColor);
        Assert.Equal(0, baseLayer.Binding.TextureCoordinateSet);
        Assert.Equal(BaseTextureName, ImageOf(document, baseLayer).Name);
        Assert.Equal(new SceneSampler(SceneTextureWrap.Repeat, SceneTextureWrap.Repeat,
                SceneTextureFilter.LinearMipmapLinear, SceneTextureFilter.Linear),
            document.Samplers[baseLayer.Binding.SamplerIndex]);
    }

    /// <summary>
    ///     The base texture's authored Data-relative name resolves through the companion resolver to the stored file.
    ///     Control: with no texture supplied the image is missing, with a reason.
    /// </summary>
    [Fact]
    public void BaseTextureResolvesItsAuthoredPath()
    {
        var dds = SyntheticDds.Dxt1Single(SyntheticDds.OpaqueDxt1Block);
        var resolved = NifModelTextureSourceTests.ReadTextures(NifK9OblivionTenFixtures.Scene(Key10010), (BaseTextureName, dds)).Document;
        var image = BaseImage(resolved);
        Assert.Null(image.Source!.MissingReason);
        Assert.Equal("textures/k9/base.dds", image.Source.Location!.AssetReference!.Path);

        var missing = BaseImage(NifModelTextureSourceTests.ReadTextures(NifK9OblivionTenFixtures.Scene(Key10010)).Document);
        Assert.False(string.IsNullOrEmpty(missing.Source!.MissingReason));
    }

    /// <summary>
    ///     A skin types at 10.0.1.2 (the partition linked from NiSkinData) and at 10.1.0.106 (from NiSkinInstance): its two
    ///     joints, the inverse binds as the stored Skin Transforms, vertex 0's influences in bone order with the stride 2,
    ///     the instance and data typed, and the partition native (the weights are NiSkinData's at both keys).
    /// </summary>
    [Theory]
    [InlineData("10.0.1.2 BS 3")]
    [InlineData("10.1.0.106")]
    public void SkinTypesWithItsDataWeights(string key)
    {
        var result = Read(SkinnedScene(KeyOf(key)));
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var skin = Assert.Single(document.Skins);
        var nodes = document.Nodes.ToList();
        var hip = nodes.FindIndex(static node => node.Name == "Bip01");
        var spine = nodes.FindIndex(static node => node.Name == "Bip01 Spine");
        Assert.Equal(new[] { hip, spine }, skin.JointNodeIndices);
        Assert.Equal(Vector3.Zero, skin.InverseBindMatrices[0].Translation);
        Assert.Equal(new Vector3(0, 0, -10), skin.InverseBindMatrices[1].Translation);
        var influences = Assert.IsType<SceneSkinInfluences>(PrimitiveOf(document, "Body").SkinInfluences);
        Assert.Equal(2, influences.InfluencesPerVertex);
        Assert.Equal(HipFirstWeights, influences.Weights.Take(2));
        Assert.Equal(FirstJointSlots, influences.JointIndices.Take(2));
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:5").Kind);
        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:6").Kind);
        var partition = result.Coverage.GetClassification("block:7");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, partition.Kind);
        Assert.Equal(NifModelCoverage.PartitionNativeReason, partition.Reason);
    }

    /// <summary>
    ///     Through 10.1.0.0 nif.xml stores the Skin Partition link on NiSkinData: the partition it links is kept native with
    ///     the partition reason beside the typed skin, and the skin facts name it (dataSkinPartition). Controls: with the
    ///     link -1 the same partition block is unreachable and the facts name none; at 10.1.0.106 the NiSkinInstance links
    ///     it, so the facts name no data-side partition and record the instance's.
    /// </summary>
    [Fact]
    public void DataSidePartitionIsKeptNativeAndNamed()
    {
        var linked = Read(SkinnedScene(Key10012Bs3));
        var linkedSkin = SkinFacts(linked.Document);
        Assert.Equal(7, linkedSkin["dataSkinPartition"]!.GetValue<int>());
        Assert.Equal(-1, linkedSkin["skinPartition"]!.GetValue<int>());
        Assert.Equal(NifModelCoverage.PartitionNativeReason, linked.Coverage.GetClassification("block:7").Reason);

        var unlinked = Read(SkinnedScene(Key10012Bs3, false));
        Assert.False(SkinFacts(unlinked.Document).ContainsKey("dataSkinPartition"));
        Assert.Equal(NifModelCoverage.UnreachableReason, unlinked.Coverage.GetClassification("block:7").Reason);
        Assert.Single(unlinked.Document.Skins);

        var instance = SkinFacts(Read(SkinnedScene(Key101106)).Document);
        Assert.False(instance.ContainsKey("dataSkinPartition"));
        Assert.Equal(7, instance["skinPartition"]!.GetValue<int>());
    }

    /// <summary>
    ///     From 10.1.0.0 an NiBillboardNode stores its mode in the Billboard Mode field, and its Flags bits 5 and 6 are not
    ///     read: mode 4 (RIGID_FACE_CENTER, aimed at the camera position) with Flags 0x004E, whose bits 5 and 6 hold 2, and
    ///     mode 2 (RIGID_FACE_CAMERA, the camera plane) with Flags 0x000E, whose bits hold 0. The native fact carries the
    ///     field's mode and no Flags rule.
    /// </summary>
    [Theory]
    [InlineData(4, 0x004E, SceneBillboardAim.CameraPosition)]
    [InlineData(2, 0x000E, SceneBillboardAim.CameraPlane)]
    public void BillboardModeComesFromTheField(int mode, int flags, SceneBillboardAim aim)
    {
        var document = Read(NifK9OblivionTenFixtures.Scene(Key10200Bs9, new NifK9SceneOptions
        {
            BillboardMode = (ushort)mode, BillboardFlags = (ushort)flags
        })).Document;
        var nodes = document.Nodes.ToList();
        var node = nodes.Single(static candidate => candidate.Name == "Billboard");
        var billboard = Assert.IsType<SceneBillboard>(node.Billboard);
        Assert.Equal((ulong)mode, billboard.RawMode);
        Assert.Equal(aim, billboard.Aim);
        Assert.Equal(nodes.FindIndex(static candidate => candidate.Name == "Strips"), Assert.Single(node.Children));
        var facts = BlockPayload(document, 8)["node"]!["billboard"]!.AsObject();
        Assert.Equal(mode, facts["mode"]!.GetValue<int>());
        Assert.False(facts.ContainsKey("modeSource"));
    }

    /// <summary>
    ///     Animation is not mapped at a 10.x key: the root's active NiTransformController (after its Manager Controlled bool
    ///     at 10.1.0.106) stays native with the K9 reason and no clip is read. Control: its interpolator and key data are not
    ///     given that reason; they keep their table rows (a transform curve no clip reaches).
    /// </summary>
    [Theory]
    [InlineData("10.1.0.106")]
    [InlineData("10.2.0.0 BS 9")]
    public void ControllersStayNativeWithTheGamebryoTenReason(string key)
    {
        var result = Read(AnimatedScene(KeyOf(key)));
        Assert.Empty(result.Document.Animations);
        var controller = result.Coverage.GetClassification("block:1");
        Assert.Equal(ModelSourceCoverageKind.NativeOnly, controller.Kind);
        Assert.Equal(NifModelAnimationReasons.GamebryoTenAnimation, controller.Reason);
        foreach (var block in new[] { 2, 3 })
        {
            var curve = result.Coverage.GetClassification($"block:{block}");
            Assert.Equal(ModelSourceCoverageKind.NativeOnly, curve.Kind);
            Assert.Equal(NifModelAnimationCoverage.CurveUnreachedReason, curve.Reason);
        }

        Assert.Equal(ModelSourceCoverageKind.Typed, result.Coverage.GetClassification("block:0").Kind);
    }

    /// <summary>The fixture key of one label.</summary>
    private static NifK9Key KeyOf(string key)
    {
        return key switch
        {
            "10.0.1.0" => Key10010,
            "10.0.1.2 BS 1" => Key10012Bs1,
            "10.0.1.2 BS 3" => Key10012Bs3,
            "10.1.0.101" => Key101101,
            "10.1.0.106" => Key101106,
            "10.2.0.0 BS 9" => Key10200Bs9,
            "10.2.0.0 BS 11" => Key10200Bs11,
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "No K9 fixture key has this label.")
        };
    }

    /// <summary>The scene fixture of one key label (the 10.1.0.101 and 10.2.0.0 BS 11 bounds have no NiTriShape).</summary>
    private static byte[] SceneAt(string key)
    {
        return key is "10.1.0.101" or "10.2.0.0 BS 11"
            ? NifK9OblivionTenFixtures.Scene(KeyOf(key), new NifK9SceneOptions { Shape = false })
            : NifK9OblivionTenFixtures.Scene(KeyOf(key));
    }

    /// <summary>The image the "Shape" primitive's BaseColor layer binds.</summary>
    private static SceneImage BaseImage(ModelDocument document)
    {
        var layer = Assert.Single(MaterialOf(document).Source!.Layers,
            static candidate => candidate.Role == SceneTextureLayerRole.BaseColor);
        return ImageOf(document, layer);
    }

    /// <summary>The skin facts of the "Body" primitive's native row.</summary>
    private static JsonObject SkinFacts(ModelDocument document)
    {
        var mesh = Assert.IsType<int>(document.Nodes.Single(static node => node.Name == "Body").MeshIndex);
        return PrimitivePayload(document, mesh)["skin"]!.AsObject();
    }
}
