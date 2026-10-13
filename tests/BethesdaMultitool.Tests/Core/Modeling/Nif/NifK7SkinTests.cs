using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifModelTestSupport;

namespace BethesdaMultitool.Tests.Core.Modeling.Nif;

/// <summary>
///     Cut-2 package K7 Fallout 76 skins: a BS 155 shape's Skin names a BSSkin::Instance whose Bones are the joints and
///     whose BSSkin::BoneData transforms are the inverse binds, read as at the Fallout 4 key (S R^T T), and the
///     influences are the shape's own vertex lanes. Fixtures are hand-laid from nif.xml
///     (<see cref="NifK7Fallout76Fixtures.SkinnedScene" />); each test names the wrong reading it refuses.
/// </summary>
public sealed class NifK7SkinTests
{
    /// <summary>
    ///     The skin's joints are the instance's Bones in order and its inverse binds S R^T T of each BSSkinBoneTrans: the
    ///     identity bone gives a pure translation (0, 0, -1) and the quarter turn scaled by 2 and translated by (1, 2, 3)
    ///     gives rows (0, 2, 0), (-2, 0, 0), (0, 0, 2), (1, 2, 3); the instance and the bone data are Typed. Control:
    ///     the transposed reading (S R T) gives (0, -2, 0) and (2, 0, 0).
    /// </summary>
    [Fact]
    public void InverseBindsAreTheBoneDataTransforms()
    {
        var result = Read(NifK7Fallout76Fixtures.SkinnedScene());
        var document = result.Document;
        SceneValidation.ValidateStructure(document);
        var skin = Assert.Single(document.Skins);
        Assert.Equal(["Bone A", "Bone B"], skin.JointNodeIndices.Select(index => document.Nodes[index].Name));
        Assert.Equal(new Matrix4x4(1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, 0f, 1f, 0f, 0f, 0f, -1f, 1f),
            skin.InverseBindMatrices[0]);
        var turned = skin.InverseBindMatrices[1];
        Assert.Equal(new Matrix4x4(0f, 2f, 0f, 0f, -2f, 0f, 0f, 0f, 0f, 0f, 2f, 0f, 1f, 2f, 3f, 1f), turned);
        Assert.NotEqual(new Matrix4x4(0f, -2f, 0f, 0f, 2f, 0f, 0f, 0f, 0f, 0f, 2f, 0f, 1f, 2f, 3f, 1f), turned);
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK7Fallout76Fixtures.SkinInstanceBlock));
        Assert.Equal(ModelSourceCoverageKind.Typed, Kind(result, NifK7Fallout76Fixtures.BoneDataBlock));
    }

    /// <summary>
    ///     The influences are the shape's vertex lanes, stride 4 in stored vertex order, the four stored half weights
    ///     widened exactly (vertex 1's 0.75 and 0.25). Control: vertex 2 naming slot 0 instead of slot 1 moves its weight
    ///     to joint 0.
    /// </summary>
    [Fact]
    public void InfluencesAreTheVertexLanes()
    {
        var primitive = PrimitiveOf(Read(NifK7Fallout76Fixtures.SkinnedScene()).Document, "Body");
        var influences = Assert.IsType<SceneSkinInfluences>(primitive.SkinInfluences);
        Assert.Equal(4, influences.InfluencesPerVertex);
        Assert.Equal([0, 0, 0, 0, 0, 1, 0, 0, 1, 0, 0, 0], influences.JointIndices);
        Assert.Equal([1f, 0f, 0f, 0f, 0.75f, 0.25f, 0f, 0f, 1f, 0f, 0f, 0f], influences.Weights);

        var control = PrimitiveOf(Read(NifK7Fallout76Fixtures.SkinnedScene(vertex2Bone: 0)).Document, "Body");
        Assert.Equal(0, Assert.IsType<SceneSkinInfluences>(control.SkinInfluences).JointIndices[8]);
    }

    /// <summary>
    ///     A weighted lane naming a Bones slot at or beyond the instance's Num Bones is corrupt input at this key too.
    ///     Control: the in-range fixture reads.
    /// </summary>
    [Fact]
    public void WeightedLaneBeyondTheBonesRefusesTheFile()
    {
        Assert.Throws<InvalidDataException>(() => Read(NifK7Fallout76Fixtures.SkinnedScene(vertex2Bone: 2)));
        Assert.NotNull(PrimitiveOf(Read(NifK7Fallout76Fixtures.SkinnedScene()).Document, "Body").SkinInfluences);
    }

    /// <summary>
    ///     The skin row records the Fallout 76 inverse-bind rule, with its own measurement, and no overall transform.
    ///     Control: the Fallout 4 skin records the Fallout 4 rule.
    /// </summary>
    [Fact]
    public void SkinRowRecordsTheFallout76BindRule()
    {
        var payload = SkinPayload(Read(NifK7Fallout76Fixtures.SkinnedScene()).Document);
        Assert.Equal(NifModelSkinReader.Fallout76BoneDataBindRule, payload["inverseBindRule"]!.GetValue<string>());
        Assert.StartsWith("none", payload["overallTransform"]!.GetValue<string>(), StringComparison.Ordinal);

        var fallout4 = SkinPayload(Read(NifK6Fallout4Fixtures.SkinnedScene()).Document);
        Assert.Equal(NifModelSkinReader.BoneDataBindRule, fallout4["inverseBindRule"]!.GetValue<string>());
    }

    private static JsonObject SkinPayload(ModelDocument document)
    {
        return JsonNode.Parse(Assert.Single(Rows(document, NifModelSkinReader.SkinKind)).PayloadJson)!.AsObject();
    }

    private static ModelSourceCoverageKind Kind(ModelReadResult result, int block)
    {
        return Assert.Single(result.Coverage.Classifications, row => row.ElementIdentity == $"block:{block}").Kind;
    }
}
