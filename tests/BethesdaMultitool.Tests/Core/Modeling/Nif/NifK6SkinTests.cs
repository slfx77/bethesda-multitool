using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K6 Fallout 4 skins: a shape's Skin names a BSSkin::Instance whose Bones are the joints and whose
///     BSSkin::BoneData transforms are the inverse binds, read as an NiSkinData Skin Transform is (S R^T T), and the
///     influences are the shape's own vertex lanes. Fixtures are hand-laid from nif.xml
///     (<see cref="NifK6Fallout4Fixtures.SkinnedScene" />); each test names the wrong reading it refuses.
/// </summary>
public sealed class NifK6SkinTests
{
    /// <summary>
    ///     The skin's joints are the instance's Bones in order, its skeleton root the instance's, and the instance and
    ///     the bone data are Typed. The inverse binds are S R^T T of each BSSkinBoneTrans: the identity bone gives a
    ///     pure translation (0, 0, -1) and the quarter turn scaled by 2 and translated by (1, 2, 3) gives rows (0, 2,
    ///     0), (-2, 0, 0), (0, 0, 2), (1, 2, 3). Control: the transposed reading (S R T), which scores 1,094 of the
    ///     13,809 multi-bone retail skins against this reading's 5,139, gives (0, -2, 0) and (2, 0, 0).
    /// </summary>
    [Fact]
    public void InverseBindsAreTheBoneDataTransforms()
    {
        var result = Read(NifK6Fallout4Fixtures.SkinnedScene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var skin = Assert.Single(document.Skins);
        Assert.Equal(["Bone A", "Bone B"], skin.JointNodeIndices.Select(index => document.Nodes[index].Name));
        Assert.Equal(SceneSkinBindMode.InverseBind, skin.BindMode);
        Assert.Equal(new Matrix4x4(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, -1f, 1f),
            skin.InverseBindMatrices[0]);
        var turned = skin.InverseBindMatrices[1];
        Assert.Equal(new Matrix4x4(0f, 2f, 0f, 0f, -2f, 0f, 0f, 0f, 0f, 0f, 2f, 0f, 1f, 2f, 3f, 1f), turned);
        var transposed = new Matrix4x4(0f, -2f, 0f, 0f, 2f, 0f, 0f, 0f, 0f, 0f, 2f, 0f, 1f, 2f, 3f, 1f);
        Assert.NotEqual(transposed, turned);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK6Fallout4Fixtures.SkinInstanceBlock));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK6Fallout4Fixtures.BoneDataBlock));

        var payload = SkinPayload(document);
        Assert.Equal(NifModelSkinReader.BoneDataBindRule, payload["inverseBindRule"]!.GetValue<string>());
        Assert.StartsWith("none", payload["overallTransform"]!.GetValue<string>(), StringComparison.Ordinal);
    }

    /// <summary>
    ///     The influences are the shape's vertex lanes, stride 4 in stored vertex order: joint = the instance's Bones
    ///     slot the Bone Index names, weight = the half Bone Weight widened exactly; a zero-weight lane is padding
    ///     (joint 0). Control: vertex 2 naming slot 0 instead of slot 1 moves its weight to joint 0.
    /// </summary>
    [Fact]
    public void InfluencesAreTheVertexLanes()
    {
        var primitive = PrimitiveOf(Read(NifK6Fallout4Fixtures.SkinnedScene()).Document, "Body");
        var influences = Assert.IsType<SceneSkinInfluences>(primitive.SkinInfluences);
        Assert.Equal(4, influences.InfluencesPerVertex);
        Assert.Equal([0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0], influences.JointIndices);
        Assert.Equal([1f, 0f, 0f, 0f, 0.75f, 0.25f, 0f, 0f, 1f, 0f, 0f, 0f], influences.Weights);

        var control = PrimitiveOf(Read(NifK6Fallout4Fixtures.SkinnedScene(vertex2Bone: 0)).Document, "Body");
        var controlInfluences = Assert.IsType<SceneSkinInfluences>(control.SkinInfluences);
        Assert.Equal(0, controlInfluences.JointIndices[8]);
    }

    /// <summary>
    ///     A weighted lane naming a Bones slot at or beyond the instance's Num Bones is corrupt input (census: 0 of
    ///     19,469,375 retail skinned vertices). Control: the in-range fixture reads.
    /// </summary>
    [Fact]
    public void WeightedLaneBeyondTheBonesRefusesTheFile()
    {
        Assert.Throws<InvalidDataException>(() => Read(NifK6Fallout4Fixtures.SkinnedScene(vertex2Bone: 2)));
        Assert.NotNull(PrimitiveOf(Read(NifK6Fallout4Fixtures.SkinnedScene()).Document, "Body").SkinInfluences);
    }

    /// <summary>
    ///     The instance's Scales, with the rule that keeps them as stored, and the bone data link stay in the skin's
    ///     native facts: the <c>skin</c> object of the shape's <c>bmt.nif.primitive</c> row, where the skin reader
    ///     records every skin instance's own fields (the <c>bmt.nif.skin</c> row holds the joints and inverse binds).
    ///     Control: the Skyrim SE skin, an NiSkinData skin, records neither.
    /// </summary>
    [Fact]
    public void ScalesStayNative()
    {
        var facts = BodySkinFacts(Read(NifK6Fallout4Fixtures.SkinnedScene()).Document);
        Assert.StartsWith("the BSSkin::Instance Scales are kept as stored", facts["scalesRule"]!.GetValue<string>(),
            StringComparison.Ordinal);
        Assert.NotNull(facts["scales"]);
        Assert.Equal(NifK6Fallout4Fixtures.BoneDataBlock, facts["boneData"]!.GetValue<int>());

        var se = BodySkinFacts(Read(NifK5SkyrimSeFixtures.SkinnedScene()).Document);
        Assert.Null(se["scalesRule"]);
        Assert.Null(se["boneData"]);
    }

    /// <summary>
    ///     At the Fallout 4 key a BSSkin::Instance's Data must name a BSSkin::BoneData: a link to another block (here
    ///     the shader) is corrupt input, and the refusal names the expected type. Control: the BSSkin::BoneData link
    ///     reads.
    /// </summary>
    [Fact]
    public void DataMustNameABsSkinBoneData()
    {
        var error = Assert.Throws<InvalidDataException>(() => Read(NifK6Fallout4Fixtures.SkinnedScene(dataLink: 6)));
        Assert.Contains("BSSkin::BoneData", error.Message, StringComparison.Ordinal);
        Assert.Single(Read(NifK6Fallout4Fixtures.SkinnedScene()).Document.Skins);
    }

    private static JsonObject SkinPayload(ModelDocument document)
    {
        return JsonNode.Parse(Assert.Single(Rows(document, NifModelSkinReader.SkinKind)).PayloadJson)!.AsObject();
    }

    /// <summary>The <c>skin</c> facts of the <c>bmt.nif.primitive</c> row of the shape "Body".</summary>
    private static JsonObject BodySkinFacts(ModelDocument document)
    {
        var mesh = Assert.IsType<int>(document.Nodes.Single(node => node.Name == "Body").MeshIndex);
        return PrimitivePayload(document, mesh)["skin"]!.AsObject();
    }

    private static ModelSourceCoverageKind Kind(ModelReadResult result, int block)
    {
        return Assert.Single(result.Coverage.Classifications, row => row.ElementIdentity == $"block:{block}").Kind;
    }
}
