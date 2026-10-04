using BethesdaMultitool.Core.Modeling.Census;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The reader-agnostic facts (plan section 4.1): the NIF key parsed from the probe's evidence (pinned against the
///     production <see cref="NifModelProbe.Describe" /> text and a real Unsupported probe of a synthetic header), the
///     coverage identity folding, and the Starfield helpers the tagger shares with its script (power of two, meshlet
///     bucket, the Tentative stage).
/// </summary>
/// <remarks>Control: a reworded evidence description is rejected, so the parse does not accept any text.</remarks>
public sealed class MeshCensusFactsTests
{
    [Fact]
    public void TheNifKey_ParsesFromTheProbesOwnDescriptions()
    {
        Assert.Equal("20.2.0.7/uv11/bs34/LE",
            MeshCensusFacts.NifKeyFromEvidence(NifModelProbe.Describe(0x14020007, 11, 34, false)));
        Assert.Equal("20.2.0.7/uv11/bs34/BE",
            MeshCensusFacts.NifKeyFromEvidence(NifModelProbe.Describe(0x14020007, 11, 34, true)));
        Assert.Equal("20.2.0.7/uv11/bs24/LE",
            MeshCensusFacts.NifKeyFromEvidence(NifModelProbe.DescribeAnimationStream(0x14020007, 11, 24, false)));
        Assert.Equal("20.0.0.4/uv10/bs11/LE",
            MeshCensusFacts.NifKeyFromEvidence(NifModelProbe.Describe(0x14000004, 10, 11, false)));
    }

    [Fact]
    public void AnUnsupportedHeader_KeysFromItsProbeEvidence()
    {
        var prefix = NifModelTestSupport.IdentityPrefix("Gamebryo File Format, Version 20.2.0.7", 0x14020007, false,
            11, 1, 99);

        var probe = NifModelTestSupport.Probe(prefix, isComplete: false);

        Assert.Equal(ModelProbeKind.Unsupported, probe.Kind);
        Assert.Equal("20.2.0.7/uv11/bs99/LE", MeshCensusFacts.NifKeyFromEvidence(probe.Evidence?.Description));
        Assert.Equal("20.2.0.7/uv11/bs99/LE",
            MeshCensusFacts.KeyWithoutRows(MeshCensusVocabulary.NifFormatId, probe.Evidence?.Description));
    }

    [Theory]
    [InlineData("NIF 20.2.0.7, user 11, BS 34, LE")]
    [InlineData("NIF 20.2.0.7, user 11, BS 34")]
    [InlineData("Gamebryo 20.2.0.7, user 11, BS 34, little-endian")]
    [InlineData("NIF 20.2.7, user 11, BS 34, little-endian")]
    [InlineData("NIF 20.2.0.7, user eleven, BS 34, little-endian")]
    [InlineData("NIF 20.2.0.7, user 11, BS 34, little-endian, something else")]
    [InlineData("")]
    public void Control_AReworded_Description_IsRejected(string evidence)
    {
        Assert.Null(MeshCensusFacts.NifKeyFromEvidence(evidence));
        Assert.Equal("unknown", MeshCensusFacts.KeyWithoutRows(MeshCensusVocabulary.NifFormatId, evidence));
    }

    [Fact]
    public void AnotherReadersKeyWithoutRows_IsItsFormatId()
    {
        Assert.Equal(MeshCensusVocabulary.StarfieldFormatId,
            MeshCensusFacts.KeyWithoutRows(MeshCensusVocabulary.StarfieldFormatId, "anything"));
    }

    [Theory]
    [InlineData("plane:12", "plane")]
    [InlineData("frame:3:points", "frame:points")]
    [InlineData("unclaimed:100-200", "unclaimed")]
    [InlineData("header", "header")]
    [InlineData("12", "12")]
    [InlineData("skin:a1", "skin:a1")]
    public void CoverageIdentities_FoldTheirNumericSegments(string identity, string folded)
    {
        Assert.Equal(folded, MeshCensusFacts.FoldIdentity(identity));
    }

    [Theory]
    [InlineData(4f, true)]
    [InlineData(0.25f, true)]
    [InlineData(1f, true)]
    [InlineData(3f, false)]
    [InlineData(0f, false)]
    [InlineData(-2f, false)]
    [InlineData(float.NaN, false)]
    [InlineData(float.PositiveInfinity, false)]
    public void TheStarfieldScale_IsAPowerOfTwoExactlyAsTheScriptDecides(float scale, bool expected)
    {
        Assert.Equal(expected, StarfieldCensusTags.IsPowerOfTwo(scale));
    }

    [Theory]
    [InlineData(0, "0")]
    [InlineData(1, "1")]
    [InlineData(2, "2-4")]
    [InlineData(4, "2-4")]
    [InlineData(5, "5-16")]
    [InlineData(64, "17-64")]
    [InlineData(65, "65-256")]
    [InlineData(257, "257+")]
    public void TheMeshletBucket_IsTheScripts(long count, string bucket)
    {
        Assert.Equal(bucket, StarfieldCensusTags.MeshletBucket(count));
    }

    [Theory]
    [InlineData("Starfield .mesh v2, 1234 vertices, no meshlet tail", true)]
    [InlineData("Starfield .mesh v2, 4 vertices", true)]
    [InlineData("Starfield .mesh v2, walk beyond the probe prefix", false)]
    [InlineData("Starfield .mesh v2", false)]
    public void TheTentativeStage_ReadsTheVertexCountFromTheEvidence(string evidence, bool after)
    {
        Assert.Equal(after, StarfieldCensusTags.ReachedVertexCount(evidence));
    }
}
