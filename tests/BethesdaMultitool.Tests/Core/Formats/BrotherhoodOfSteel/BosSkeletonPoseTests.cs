using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     Synthetic checks of the skinning palette (BoS level plan, slice S9c): the depth stack against the "previous bone as
///     parent" near miss and the parent-index reading, the rotation sense against its conjugate and the x, y, z, w order,
///     the offset fold, and the EE's quantization (truncation, the int32 clamp, the 16-bit wrap). Expected values come
///     from S9c scratch/scripts/synthetic_expect.py (the investigator's formula, an independent decoder) or are written out.
/// </summary>
public sealed class BosSkeletonPoseTests
{
    private const double Tolerance = 1e-12;

    /// <summary>
    ///     ⚑ "Depths" (depths 0, 1, 2, 1): bone 0 turned 90 degrees about z at (0, 0, 10) carries bone 1 to (0, 1, 10),
    ///     bone 2 to (0, 3, 10), and bone 3, whose depth-stack parent is bone 0, to (-3, 0, 10). ⛔ Rivals written out:
    ///     "previous bone as parent" puts bone 3 at (-3, 3, 10) (the verifier's retail near miss, 55,615 bones against
    ///     72,380), +0x10 read as a parent index (bone 1) at (-3, 1, 10); the conjugate rotation puts bone 1 at (0, -1, 10)
    ///     and the quaternion read x, y, z, w (a turn about x) at (1, 0, 10). Bone 0's rows read (0, -1, 0) and (1, 0, 0),
    ///     the conjugate's (0, 1, 0) and (-1, 0, 0).
    /// </summary>
    [Fact]
    public void Palette_ParentsEachBoneThroughTheDepthStack()
    {
        var animation = BosAnimation.Parse(BosAnimationFixture.Build(BosAnimationFixture.DepthStack), "depths");
        Assert.True(BosSkeletonPose.TryBuild(animation, BosAnimationSampler.Sample(animation, 0), out var pose,
            out var error), error);

        AssertTranslation((0, 0, 10), pose.Bones[0]);
        AssertTranslation((0, 1, 10), pose.Bones[1]);
        AssertTranslation((0, 3, 10), pose.Bones[2]);
        AssertTranslation((-3, 0, 10), pose.Bones[3]);
        Assert.NotEqual((-3.0, 3.0, 10.0), Rounded(pose.Bones[3]));
        Assert.NotEqual((-3.0, 1.0, 10.0), Rounded(pose.Bones[3]));
        Assert.NotEqual((0.0, -1.0, 10.0), Rounded(pose.Bones[1]));
        Assert.NotEqual((1.0, 0.0, 10.0), Rounded(pose.Bones[1]));

        var root = pose.Bones[0];
        Assert.Equal(0, root.R00, Tolerance);
        Assert.Equal(-1, root.R01, Tolerance);
        Assert.Equal(1, root.R10, Tolerance);
        Assert.Equal(0, root.R11, Tolerance);
        Assert.Equal(1, root.R22, Tolerance);
        Assert.Equal(pose.Bones, pose.Joints);
    }

    /// <summary>
    ///     ⚑ "Walk" at frame 7.5, M = N T(o) for every bone (rows R0., T0 | R1., T1 | R2., T2): bone 0 (1, 0, 0, 7.984375 |
    ///     0, 1, 0, 0.03125 | 0, 0, 1, -1.5); bone 1, depth 1, parent bone 0, its offset (0, -2, 0) folded
    ///     (-0.0051661442794581625, -0.9999866553876026, 0, 9.984348310775205 | 0.9999866553876026, -0.0051661442794581625,
    ///     0, 2.0415822885589163 | 0, 0, 1, -1.5); bone 2, depth 1, parent bone 0, its offset (1, 0, -1) folded (1, 0, 0,
    ///     7.984375 | 0, 0.9999694828875292, -0.007812380792529411, 0.03906238079252941 | 0, 0.007812380792529411,
    ///     0.9999694828875292, -2.499969482887529).
    /// </summary>
    [Fact]
    public void Palette_FoldsTheOffsetsAfterComposing()
    {
        var animation = BosAnimation.Parse(BosAnimationFixture.Build(BosAnimationFixture.Walk), "walk");
        Assert.True(BosSkeletonPose.TryBuild(animation, BosAnimationSampler.Sample(animation, 7.5), out var pose,
            out var error), error);

        AssertMatrix(new BosBoneMatrix(1, 0, 0, 7.984375, 0, 1, 0, 0.03125, 0, 0, 1, -1.5), pose.Bones[0]);
        AssertMatrix(new BosBoneMatrix(-0.0051661442794581625, -0.9999866553876026, 0, 9.984348310775205,
            0.9999866553876026, -0.0051661442794581625, 0, 2.0415822885589163, 0, 0, 1, -1.5), pose.Bones[1]);
        AssertMatrix(new BosBoneMatrix(1, 0, 0, 7.984375, 0, 0.9999694828875292, -0.007812380792529411,
            0.03906238079252941, 0, 0.007812380792529411, 0.9999694828875292, -2.499969482887529), pose.Bones[2]);
        // The joint is N before the fold: bone 2's T2 is -1.5 there, -2.499969482887529 after the fold.
        Assert.Equal(-1.5, pose.Joints[2].T2, Tolerance);
    }

    /// <summary>
    ///     ⚑ The EE's words for "Walk" at frame 0 and frame 7, bone 1 (rows R, T x 64): frame 0 (0, -4096, 0, 192 | 4096, 0,
    ///     0, 128 | 0, 0, 4096, 128); frame 7 (-19, -4095, 0, 639 | 4095, -19, 0, 128 | 0, 0, 4096, -96), read back
    ///     /4096 and /64. ⛔ Rounding to nearest instead of truncating would give -20 and -4096 at frame 7.
    /// </summary>
    [Fact]
    public void Quantize_TruncatesTowardZeroAsTheEeStores()
    {
        var animation = BosAnimation.Parse(BosAnimationFixture.Build(BosAnimationFixture.Walk), "walk");
        Assert.True(BosSkeletonPose.TryBuild(animation, BosAnimationSampler.Sample(animation, 0), out var zero, out _));
        Assert.True(BosSkeletonPose.TryBuild(animation, BosAnimationSampler.Sample(animation, 7), out var seven, out _));

        Assert.Equal(new short[] { 0, -4096, 0, 192, 4096, 0, 0, 128, 0, 0, 4096, 128 },
            BosSkeletonPose.Quantize(zero.Bones[1]));
        var words = BosSkeletonPose.Quantize(seven.Bones[1]);
        Assert.Equal(new short[] { -19, -4095, 0, 639, 4095, -19, 0, 128, 0, 0, 4096, -96 }, words);
        Assert.NotEqual((short)-20, words[0]);
        Assert.NotEqual((short)-4096, words[1]);
        AssertMatrix(new BosBoneMatrix(-19 / 4096.0, -4095 / 4096.0, 0, 639 / 64.0, 4095 / 4096.0, -19 / 4096.0, 0, 2,
            0, 0, 1, -1.5), BosSkeletonPose.Dequantize(words));
        AssertMatrix(BosSkeletonPose.Dequantize(words), seven.Quantized()[1]);
    }

    /// <summary>
    ///     The words wrap (PPACH keeps the low 16 bits) and ftoi saturates: a translation of 600 units is 38,400 / 64 ths,
    ///     stored -27,136; -0.99999 truncates to -4,095; -0.01 unit truncates to 0; 1e12 saturates to 0x7FFFFFFF, stored -1.
    /// </summary>
    [Fact]
    public void Quantize_WrapsTheLow16BitsAfterSaturating()
    {
        var words = BosSkeletonPose.Quantize(new BosBoneMatrix(-0.99999, 0, 0, 600, 0, 1, 0, -0.01, 0, 0, 1e12, 0));
        Assert.Equal((short)-4095, words[0]);
        Assert.Equal((short)-27136, words[3]);
        Assert.Equal((short)0, words[7]);
        Assert.Equal((short)-1, words[10]);
    }

    /// <summary>⛔ A rotation whose four components are all 0 does not normalize: the palette is refused, with the bone named.</summary>
    [Fact]
    public void TryBuild_RefusesARotationThatDoesNotNormalize()
    {
        var spec = BosAnimationFixture.Small with { Poses = [[0, 0, 0, 0, 0, 0, 0]] };
        var animation = BosAnimation.Parse(BosAnimationFixture.Build(spec), "zero");

        Assert.False(BosSkeletonPose.TryBuild(animation, BosAnimationSampler.Sample(animation, 0), out _, out var error));
        Assert.Contains("bone 0's rotation has squared length 0", error, StringComparison.Ordinal);
    }

    private static (double, double, double) Rounded(BosBoneMatrix matrix)
    {
        return (Math.Round(matrix.T0, 9) + 0.0, Math.Round(matrix.T1, 9) + 0.0, Math.Round(matrix.T2, 9) + 0.0);
    }

    private static void AssertTranslation((double X, double Y, double Z) expected, BosBoneMatrix actual)
    {
        Assert.Equal(expected.X, actual.T0, Tolerance);
        Assert.Equal(expected.Y, actual.T1, Tolerance);
        Assert.Equal(expected.Z, actual.T2, Tolerance);
    }

    private static void AssertMatrix(BosBoneMatrix expected, BosBoneMatrix actual)
    {
        double[] e = [expected.R00, expected.R01, expected.R02, expected.T0, expected.R10, expected.R11, expected.R12,
            expected.T1, expected.R20, expected.R21, expected.R22, expected.T2];
        double[] a = [actual.R00, actual.R01, actual.R02, actual.T0, actual.R10, actual.R11, actual.R12, actual.T1,
            actual.R20, actual.R21, actual.R22, actual.T2];
        for (var i = 0; i < e.Length; i++)
        {
            Assert.Equal(e[i], a[i], Tolerance);
        }
    }
}
