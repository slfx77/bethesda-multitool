using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Modeling.Census;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The comparison the Bucket-B oracle tests make (plan section 8), pinned on hand-built tag sets so it can be seen to
///     fail: the planted <c>blend=ONE/ONE</c> control, a removed census tag, a decremented block count; the absent and
///     undecidable families skipped and counted, never compared; and the scope filter.
/// </summary>
public sealed class MeshCensusOracleComparisonTests
{
    private static readonly string[] Census = ["alphatest=GREATER/128", "normals=1", "uvsets=1"];

    [Fact]
    public void EqualSets_Agree()
    {
        var outcome = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId, Census, Census, []);

        Assert.True(outcome.Agrees, outcome.Describe());
        Assert.Equal(3, outcome.Compared);
    }

    [Fact]
    public void Control_APlantedBlend_IsMissing_AndARemovedCensusTag_IsMissing()
    {
        var planted = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId,
            [.. Census, "blend=ONE/ONE"], Census, []);
        var removed = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId, Census,
            Census.Where(static tag => tag != "normals=1"), []);
        var extra = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId,
            Census.Where(static tag => tag != "normals=1"), Census, []);

        Assert.Equal(["blend=ONE/ONE"], planted.Missing);
        Assert.False(planted.Agrees);
        Assert.Equal(["normals=1"], removed.Missing);
        Assert.Equal(["normals=1"], extra.Extra);
    }

    [Fact]
    public void AnAbsentFamily_IsSkippedAndCounted_NeverCompared()
    {
        var outcome = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId,
            [.. Census, MeshCensusTagFamily.NonUnitNormals], Census, []);

        Assert.True(outcome.Agrees, outcome.Describe());
        Assert.Equal(1, outcome.SkippedAbsent);

        // The same tag under a reader whose vocabulary does not list it is compared, and missing.
        var compared = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.XnGineFormatId,
            [.. Census, MeshCensusTagFamily.NonUnitNormals], Census, []);
        Assert.Equal([MeshCensusTagFamily.NonUnitNormals], compared.Missing);
    }

    [Fact]
    public void AnUndecidableFamily_IsSkippedOnBothSides_AndOnlyThatFamily()
    {
        var outcome = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId,
            ["blend=SRC_ALPHA/ONE", "normals=1"], ["blend=ONE/ONE", "normals=1"], ["blend"]);
        var control = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId,
            ["blend=SRC_ALPHA/ONE", "normals=1"], ["blend=ONE/ONE", "normals=1"], ["normals"]);

        Assert.True(outcome.Agrees, outcome.Describe());
        Assert.Equal(1, outcome.SkippedUndecidable);
        Assert.Equal(["blend=SRC_ALPHA/ONE"], control.Missing);
        Assert.Equal(["blend=ONE/ONE"], control.Extra);
    }

    [Fact]
    public void TheScope_LeavesOutOfScopeTagsOnBothSides()
    {
        var outcome = MeshCensusOracleComparison.CompareTags(MeshCensusVocabulary.NifFormatId, Census,
            [.. Census, "anim:animated"], [],
            static tag => !tag.StartsWith(MeshCensusTagFamily.AnimationPrefix, StringComparison.Ordinal));

        Assert.True(outcome.Agrees, outcome.Describe());
    }

    /// <summary>
    ///     The static absent vocabulary is exactly the plan's (section 5): a family that becomes derivable must be removed
    ///     from the list to be compared, and adding a derivable family to it fails here.
    /// </summary>
    [Fact]
    public void TheAbsentVocabulary_IsThePlansList()
    {
        Assert.Equal([MeshCensusTagFamily.NonUnitNormals], Families(MeshCensusVocabulary.NifFormatId));
        Assert.Equal(["degenerateTriangles", "cullOvershoot"], Families(MeshCensusVocabulary.StarfieldFormatId));
        Assert.Equal(["duplicate-payload", "duplicate-name", "unused-uvs"],
            Families(MeshCensusVocabulary.ShadowkeyMeshFormatId));
        Assert.Equal(
        [
            "cell:painted", "sky-rate-10", "sky-uv-variant", "outside-grid", "on-blocked", "unterminated-name",
            "slot-at-or-above-texture-count"
        ], Families(MeshCensusVocabulary.ShadowkeyZoneFormatId));
        Assert.Empty(Families(MeshCensusVocabulary.XnGineFormatId));
        Assert.Empty(Families(MeshCensusVocabulary.RedguardFormatId));
        Assert.All(MeshCensusVocabulary.Absent(MeshCensusVocabulary.NifFormatId),
            static family => Assert.False(string.IsNullOrWhiteSpace(family.Reason)));
    }

    [Fact]
    public void Control_ADecrementedBlockCount_IsAMismatch()
    {
        var expectation = new JsonObject
        {
            ["blockTypeNames"] = new JsonArray("NiNode", "NiTriShape"),
            ["blockTypeIndices"] = new JsonArray(0, 1, 0)
        };
        var expected = MeshCensusOracleComparison.ExpectedBlockTypes(expectation);
        var census = new Dictionary<string, int>(StringComparer.Ordinal) { ["NiNode"] = 2, ["NiTriShape"] = 1 };
        var decremented = new Dictionary<string, int>(census) { ["NiNode"] = 1 };

        Assert.Null(MeshCensusOracleComparison.BlockTypeMismatch(expected, census));
        Assert.Equal("NiNode: oracle 2, census 1", MeshCensusOracleComparison.BlockTypeMismatch(expected, decremented));
        Assert.NotNull(MeshCensusOracleComparison.BlockTypeMismatch(expected, null));
    }

    /// <summary>The absent family names of one reader, in the vocabulary's order.</summary>
    private static string[] Families(string formatId)
    {
        return [.. MeshCensusVocabulary.Absent(formatId).Select(static family => family.Family)];
    }
}
