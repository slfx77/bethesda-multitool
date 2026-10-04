using BethesdaMultitool.Core.Modeling.Census;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Census;

/// <summary>
///     The numeric and naming rules the NIF tagger transcribes from the independent probe (plan section 5.1): the
///     rotation checks over columns in nif.xml storage order, the four-decimal falloff test, the <c>_n</c> stem rule of
///     the X360 specular companion, the additive-or-mixed blend test, and the tag families (section 5.4).
/// </summary>
/// <remarks>
///     Controls: the identity rotation carries neither rotation tag while a scaled and a reflected one each carry
///     theirs; a falloff inside half a four-decimal step of the default is not authored while one a step away is.
/// </remarks>
public sealed class NifCensusRulesTests
{
    private static readonly double[] Identity = [1, 0, 0, 0, 1, 0, 0, 0, 1];

    [Fact]
    public void TheRotationChecks_SeparateOrthonormalScaledAndReflected()
    {
        var identity = NifCensusNodeTags.RotationChecks(Identity);
        var scaled = NifCensusNodeTags.RotationChecks([2, 0, 0, 0, 1, 0, 0, 0, 1]);
        var reflected = NifCensusNodeTags.RotationChecks([1, 0, 0, 0, 1, 0, 0, 0, -1]);

        Assert.Equal(0, identity.Error);
        Assert.Equal(1, identity.Determinant);
        Assert.True(scaled.Error > NifCensusNodeTags.RotationTolerance);
        Assert.Equal(3, scaled.Error, 12);
        Assert.Equal(0, reflected.Error);
        Assert.True(reflected.Determinant < 0);
    }

    /// <summary>
    ///     The checks dot COLUMNS (m11 m21 m31 | m12 m22 m32 | m13 m23 m33 in storage order): a shear whose stored rows are
    ///     unit length but whose columns are not is caught, at the probe's tolerance and no tighter.
    /// </summary>
    [Fact]
    public void TheRotationChecks_DotTheStoredColumns_AtTheProbesTolerance()
    {
        // Stored order m11 m21 m31 m12 m22 m32 m13 m23 m33: column 0 = (1, 0, 0), column 1 = (0.6, 0.8, 0).
        var sheared = NifCensusNodeTags.RotationChecks([1, 0, 0, 0.6, 0.8, 0, 0, 0, 1]);
        var nearlyOrthonormal = NifCensusNodeTags.RotationChecks([1, 0, 0, 0.0009, 1, 0, 0, 0, 1]);

        Assert.Equal(0.6, sheared.Error, 12);
        Assert.True(nearlyOrthonormal.Error <= NifCensusNodeTags.RotationTolerance);
    }

    [Fact]
    public void ANanEntry_NeverRaisesTheError_AsPythonsMaxKeepsTheFirstOperand()
    {
        var checks = NifCensusNodeTags.RotationChecks([double.NaN, 0, 0, 0, 1, 0, 0, 0, 1]);

        Assert.Equal(0, checks.Error);
    }

    [Theory]
    [InlineData(1f, 0f, 1f, 0f, false)]
    [InlineData(1f, 0.00004f, 1f, 0f, false)]
    [InlineData(0.99996f, 0f, 1f, 0f, false)]
    [InlineData(1f, 0.0001f, 1f, 0f, true)]
    [InlineData(0.5f, 0f, 1f, 0f, true)]
    [InlineData(1f, 0f, 1f, float.NaN, true)]
    public void TheFalloff_IsAuthoredExactlyWhenAValueRoundsAwayFromTheDefault(float startAngle, float stopAngle,
        float startOpacity, float stopOpacity, bool authored)
    {
        Assert.Equal(authored,
            NifCensusPropertyTags.IsAuthoredFalloff([startAngle, stopAngle, startOpacity, stopOpacity]));
    }

    [Theory]
    [InlineData(@"textures\clutter\cup_n.dds", true)]
    [InlineData(@"textures\clutter\cup_N.DDS", true)]
    [InlineData(@"textures\clutter\cup_n", true)]
    [InlineData(@"textures\clutter\cup_s.dds", false)]
    [InlineData(@"textures\clutter\cup.dds", false)]
    [InlineData(@"textures\a_n.dir\cup.dds", false)]
    [InlineData("textures/clutter/cup_n.dds", true)]
    public void TheNormalMapStem_FollowsTheProbesSplitext(string path, bool expected)
    {
        Assert.Equal(expected, NifCensusPropertyTags.StemEndsWithNormalSuffix(path));
    }

    /// <summary>
    ///     Python's <c>'%.4f'</c>: an exact tie (an odd multiple of 1/32) rounds to even, where half away from zero would
    ///     give 1.0313 for 1.03125; every other value is correctly rounded.
    /// </summary>
    [Theory]
    [InlineData(1.03125, "1.0312")]
    [InlineData(1.09375, "1.0938")]
    [InlineData(-1.03125, "-1.0312")]
    [InlineData(1.333333300219643, "1.3333")]
    [InlineData(1.7777777777777777, "1.7778")]
    [InlineData(0.00005, "0.0001")]
    [InlineData(2.675, "2.6750")]
    public void TheAspect_IsFormattedAsPythonFormatsIt(double value, string text)
    {
        Assert.Equal(text, NifCensusCameraTags.FormatFourDecimals(value));
    }

    [Theory]
    [InlineData(new[] { 0.0, 0.0, 1.0, 0.0, 0.99999994, 0.0, -1.0, 0.0, -4.371139e-08 }, "exporter")]
    [InlineData(new[] { -4.371139e-08, 0.0, 1.0, 1.0, -7.586432e-07, 4.371139e-08, 7.586432e-07, 0.99999994, 0.0 },
        "yforward")]
    [InlineData(new[] { 1.0, 0.0, 0.0, 0.0, 1.0, 0.0, 0.0, 0.0, 1.0 }, "general")]
    [InlineData(new[] { 0.0, 0.0, 1.0, 0.0, 1.0, 0.0, -1.0, 0.0, 0.0001 }, "general")]
    public void TheCameraBasis_RoundsEachStoredFloatToFourDecimals(double[] rotation, string basis)
    {
        Assert.Equal(basis, NifCensusCameraTags.Basis(rotation));
    }

    [Theory]
    [InlineData("SRC_ALPHA", "ONE", true)]
    [InlineData("ONE", "ONE", true)]
    [InlineData("ONE", "SRC_COLOR", true)]
    [InlineData("ZERO", "SRC_COLOR", false)]
    [InlineData("SRC_ALPHA", "INV_SRC_ALPHA", false)]
    public void TheAdditiveOrMixedBlend_IsTheProbes(string source, string destination, bool expected)
    {
        Assert.Equal(expected, NifCensusNodeTags.IsAdditiveOrMixed(source, destination));
    }

    [Theory]
    [InlineData("blend=SRC_ALPHA/ONE", "blend")]
    [InlineData("blend+test=1", "blend+test")]
    [InlineData("normals=nonunit", "normals=nonunit")]
    [InlineData("normals=1", "normals")]
    [InlineData("stencil=enable:1/draw:BOTH/test:ALWAYS", "stencil")]
    [InlineData("anim:key:NiTransformData/rotation/LINEAR_KEY", "anim:key")]
    [InlineData("anim:key:negTime", "anim:key:negTime")]
    [InlineData("anim:tbc:rotation", "anim:tbc")]
    [InlineData("anim:tbc:rotation:cneb", "anim:tbc:cneb")]
    [InlineData("anim:quad:NiFloatData/data:fneb", "anim:quad:fneb")]
    [InlineData("anim:quat:dotNeg:unit", "anim:quat")]
    [InlineData("anim:morph:embedded=differ", "anim:morph:embedded")]
    [InlineData("anim:seq:cb=NiVisController|NiBoolInterpolator|ctrlRef=y", "anim:seq:cb")]
    [InlineData("anim:seq:multi", "anim:seq:multi")]
    [InlineData("anim:ctrl:NiVisController|cycle=LOOP|active=1|mgr=0", "anim:ctrl")]
    [InlineData("cell:frames=128+", "cell:frames")]
    [InlineData("normalW:01", "normalW")]
    [InlineData("probe:Tentative:afterVertexCount", "probe")]
    [InlineData("weightSum!=65535", "weightSum!")]
    [InlineData("unusedVertices", "unusedVertices")]
    public void EveryTag_HasItsFamily(string tag, string family)
    {
        Assert.Equal(family, MeshCensusTagFamily.Of(tag));
    }
}
