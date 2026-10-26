// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent numeric oracles for ordered normal/additive mixing and malformed pose rejection.</summary>
public sealed class Havok2010PoseMixerTests
{
    /// <summary>Normal accumulation weights raw quaternion components, then normalizes once.</summary>
    [Fact]
    public void NormalChildrenRetainRawQuaternionMagnitudeUntilAccumulation()
    {
        var first = Transform(2) with { Rotation = new Quaternion(0, 0, 0, 2), Scale = new Vector4(2, 4, 6, 8) };
        var second = Transform(6) with { Rotation = new Quaternion(0, 0, 1, 0), Scale = new Vector4(6, 8, 10, 12) };
        var result = Assert.Single(Mix([Layer([first], 0.5f), Layer([second], 0.5f)]));
        Assert.Equal(new Vector4(4, 0, 0, 0), result.Translation);
        Assert.Equal(new Vector4(4, 6, 8, 10), result.Scale);
        Near(new Quaternion(0, 0, 1 / MathF.Sqrt(5), 2 / MathF.Sqrt(5)), result.Rotation);
    }

    /// <summary>Opposite quaternion hemispheres represent the same rotation and must not cancel.</summary>
    [Fact]
    public void NormalChildrenCorrectHemisphereWithoutSlerp()
    {
        var first = Transform(2);
        var second = Transform(6) with { Rotation = -Quaternion.Identity };
        var result = Assert.Single(Mix([Layer([first], 0.5f), Layer([second], 0.5f)]));
        Assert.Equal(4, result.Translation.X);
        Assert.Equal(Quaternion.Identity, result.Rotation);
    }

    /// <summary>Low normal weight is filled from the authored reference pose before renormalizing.</summary>
    [Fact]
    public void ReferenceThresholdFillsOnlyMissingNormalWeight()
    {
        var reference = Reference(10) with { Scale = new Vector3(6, 8, 10), ScaleW = 12 };
        var sample = Transform(2) with { Scale = new Vector4(2, 4, 6, 8) };
        var result = Assert.Single(Mix([Layer([sample], 0.25f)], [reference], 1));
        Assert.Equal(8, result.Translation.X);
        Assert.Equal(new Vector4(5, 7, 9, 11), result.Scale);
    }

    /// <summary>Absent bones retain original reference lanes, while a present zero-mask bone uses reference fill.</summary>
    [Fact]
    public void SparseNormalBindingPreservesAbsentReferenceLanes()
    {
        var absent = Reference(9) with { TranslationW = 7, Rotation = new Quaternion(0, 0, 0, 2), ScaleW = 11 };
        var result = Mix([Layer([Transform(3)], mask: [0])], [Reference(5), absent]);
        Assert.Equal(5, result[0].Translation.X);
        Assert.Equal(Quaternion.Identity, result[0].Rotation);
        Assert.Equal(new Vector4(9, 0, 0, 7), result[1].Translation);
        Assert.Equal(absent.Rotation, result[1].Rotation);
        Assert.Equal(11, result[1].Scale.W);
    }

    /// <summary>Delta rotation precedes base rotation, and delta scale does not scale base translation.</summary>
    [Fact]
    public void AdditiveCompositionUsesDeltaBeforeBase()
    {
        var half = MathF.Sqrt(0.5f);
        var basis = new Havok2010SplineTransform(new Vector4(0, 1, 0, 0), new Quaternion(0, 0, half, half), new Vector4(2, 3, 4, 1));
        var delta = new Havok2010SplineTransform(new Vector4(2, 0, 0, 0), new Quaternion(half, 0, 0, half), new Vector4(5, 6, 7, 1));
        var result = Assert.Single(Mix([Layer([basis]), Layer([delta], hint: 1)]));
        Near(new Vector4(2, 0, 1, 0), result.Translation);
        Near(new Quaternion(0.5f, -0.5f, 0.5f, 0.5f), result.Rotation);
        Assert.Equal(new Vector4(10, 18, 28, 1), result.Scale);
    }

    /// <summary>Fractional additive rotation is normalized component interpolation, not an angular interpolation.</summary>
    [Fact]
    public void FractionalAdditiveRotationUsesNormalizedLinearBlend()
    {
        var delta = Transform(8) with { Rotation = new Quaternion(0, 0, MathF.Sqrt(3) / 2, 0.5f), Scale = new Vector4(5, 9, 13, 1) };
        var result = Assert.Single(Mix([Layer([Transform(0)]), Layer([delta], 0.25f, 1)]));
        Assert.Equal(new Vector4(2, 0, 0, 0), result.Translation);
        Assert.Equal(new Vector4(2, 3, 4, 1), result.Scale);
        Near(new Quaternion(0, 0, MathF.Sqrt(3) / MathF.Sqrt(52), 7 / MathF.Sqrt(52)), result.Rotation);
    }

    /// <summary>Raw offset quaternions reach the native rotation formula without an invented normalization step.</summary>
    [Fact]
    public void RawAdditiveQuaternionAndFourthLanesRemainSignificant()
    {
        var basis = Transform(0) with { Translation = new Vector4(2, 4, 6, 8), Scale = new Vector4(2, 4, 6, 8) };
        var delta = Transform(0) with { Translation = new Vector4(1, 2, 3, 4), Rotation = new Quaternion(0, 0, 0, 0.5f), Scale = new Vector4(3, 5, 7, 9) };
        var result = Assert.Single(Mix([Layer([basis]), Layer([delta], 0.5f, 1)]));
        Assert.Equal(new Vector4(1, 2, 3, 4), result.Translation);
        Assert.Equal(new Vector4(4, 12, 24, 40), result.Scale);
        Assert.Equal(Quaternion.Identity, result.Rotation);
    }

    /// <summary>Track maps use animation order while masks use skeleton order, without mutating either source.</summary>
    [Fact]
    public void SparseAdditiveTracksUseBoneIndexedMask()
    {
        var child = Layer([Transform(5), Transform(7)], hint: 1, map: [2, 0], mask: [0.5f, 0, 1]);
        var result = Mix([Layer([Transform(10), Transform(20), Transform(30)]), child], [Reference(0), Reference(0), Reference(0)]);
        Assert.Equal(new[] { 13.5f, 20, 35 }, result.Select(value => value.Translation.X));
        Assert.Equal(new short[] { 2, 0 }, child.Binding.TransformTrackToBoneIndices);
        Assert.Equal(new[] { 0.5f, 0, 1 }, child.BoneWeights);
        Assert.Equal(new[] { 5f, 7 }, child.Transforms.Select(value => value.Translation.X));
    }

    /// <summary>A short mask leaves later bones unmasked, matching the native mask-length branch.</summary>
    [Fact]
    public void BonesBeyondMaskRemainUnmasked()
    {
        var result = Mix([Layer([Transform(2), Transform(3)]), Layer([Transform(5), Transform(7)], hint: 1, mask: [0])], [Reference(0), Reference(0)]);
        Assert.Equal(new[] { 2f, 10 }, result.Select(value => value.Translation.X));
    }

    /// <summary>The normal pass precedes additions, and additions preserve their authored order.</summary>
    [Fact]
    public void AdditiveChildrenKeepAuthoredOrderAfterNormalPass()
    {
        var half = MathF.Sqrt(0.5f);
        var x = Layer([Transform(0) with { Rotation = new Quaternion(half, 0, 0, half) }], hint: 1);
        var z = Layer([Transform(0) with { Rotation = new Quaternion(0, 0, half, half) }], hint: 1);
        var result = Assert.Single(Mix([x, Layer([Transform(0)]), z]));
        Near(new Quaternion(0.5f, 0.5f, 0.5f, 0.5f), result.Rotation);
        Near(new Quaternion(0.5f, -0.5f, 0.5f, 0.5f), Assert.Single(Mix([z, x, Layer([Transform(0)])])).Rotation);
    }

    /// <summary>Child weights are clamped, and the native epsilon admission threshold suppresses inactive children.</summary>
    [Fact]
    public void ClampsWeightsAndHonorsChildAdmissionThreshold()
    {
        var result = Assert.Single(Mix([Layer([Transform(2)], 4), Layer([Transform(100)], -1),
            Layer([Transform(100)], 1.1920928955078125e-7f, 1), Layer([Transform(3)], 9, 1)]));
        Assert.Equal(5, result.Translation.X);
    }

    /// <summary>Malformed track mappings cannot alias or escape the skeleton.</summary>
    [Theory]
    [InlineData(-1, 0)]
    [InlineData(0, 0)]
    [InlineData(0, 2)]
    public void RejectsInvalidOrDuplicateBoneMappings(short first, short second)
    {
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0), Transform(0)], map: [first, second])], [Reference(0), Reference(0)]));
    }

    /// <summary>A nonempty binding must cover every sampled transform.</summary>
    [Fact]
    public void RejectsIncompleteBinding()
    {
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0), Transform(0)], map: [0])], [Reference(0), Reference(0)]));
    }

    /// <summary>Inactive layers cannot conceal invalid source components.</summary>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void RejectsNonfiniteInputsEvenInInactiveLayers(float invalid)
    {
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)], invalid)]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)]), Layer([Transform(0) with { Translation = new Vector4(0, 0, 0, invalid) }], 0, 1)]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)]), Layer([Transform(0) with { Scale = new Vector4(1, 1, 1, invalid) }], 0, 1)]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0) with { Rotation = new Quaternion(invalid, 0, 0, 1) }])]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)], mask: [invalid])]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)])], threshold: invalid));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)])], [Reference(0) with { TranslationW = invalid }]));
    }

    /// <summary>Malformed masks and negative reference thresholds fail explicitly.</summary>
    [Fact]
    public void RejectsInvalidMaskOrThreshold()
    {
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)], mask: [-0.1f])]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)], mask: [1.1f])]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)], mask: [1, 1])]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0)])], threshold: -1));
    }

    /// <summary>Degenerate rotations and arithmetic overflow cannot become accepted pose data.</summary>
    [Fact]
    public void RejectsDegenerateQuaternionAndComputedOverflow()
    {
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0) with { Rotation = default }])]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(float.MaxValue)]), Layer([Transform(float.MaxValue)])]));
        Assert.Throws<InvalidDataException>(() => Mix([Layer([Transform(0) with { Scale = new Vector4(float.MaxValue) }]),
            Layer([Transform(0) with { Scale = new Vector4(2) }], hint: 1)]));
    }

    /// <summary>Unsupported output semantics are refused rather than approximated with a reference pose.</summary>
    [Fact]
    public void RejectsUnknownHintAndAllAdditiveOutput()
    {
        Assert.Throws<NotSupportedException>(() => Mix([Layer([Transform(0)], hint: 2)]));
        Assert.Throws<NotSupportedException>(() => Mix([Layer([Transform(0)], hint: 1)]));
        Assert.Throws<NotSupportedException>(() => Mix([Layer([Transform(0)], 0), Layer([Transform(0)], hint: 1)]));
    }

    /// <summary>Cancellation is observed before returning any mixed output.</summary>
    [Fact]
    public void HonorsCancellation()
    {
        Assert.Throws<OperationCanceledException>(() => Havok2010PoseMixer.MixTransforms(
            [Reference(0)], [Layer([Transform(0)])], 0, new CancellationToken(true)));
    }

    private static ImmutableArray<Havok2010SplineTransform> Mix(
        ImmutableArray<Havok2010PoseLayer> children,
        ImmutableArray<Havok2010ReferenceTransform> reference = default,
        float threshold = 0) =>
        Havok2010PoseMixer.MixTransforms(reference.IsDefault ? [Reference(0)] : reference,
            children, threshold, TestContext.Current.CancellationToken);

    private static Havok2010PoseLayer Layer(
        ImmutableArray<Havok2010SplineTransform> transforms, float weight = 1, sbyte hint = 0,
        ImmutableArray<short> map = default, ImmutableArray<float> mask = default) =>
        new(transforms, new Havok2010AnimationBinding(new Havok2010Address(2, 16), "fixture",
            new Havok2010Address(2, 64), map.IsDefault ? [] : map, [], hint), weight, mask.IsDefault ? [] : mask);

    private static Havok2010SplineTransform Transform(float x) =>
        new(new Vector4(x, 0, 0, 0), Quaternion.Identity, Vector4.One);

    private static Havok2010ReferenceTransform Reference(float x) =>
        new(new Vector3(x, 0, 0), 0, Quaternion.Identity, Vector3.One, 1);

    private static void Near(Vector4 expected, Vector4 actual) =>
        Assert.InRange(Vector4.Distance(expected, actual), 0, 0.000002f);

    private static void Near(Quaternion expected, Quaternion actual)
    {
        Assert.InRange(MathF.Abs(expected.X - actual.X), 0, 0.000002f);
        Assert.InRange(MathF.Abs(expected.Y - actual.Y), 0, 0.000002f);
        Assert.InRange(MathF.Abs(expected.Z - actual.Z), 0, 0.000002f);
        Assert.InRange(MathF.Abs(expected.W - actual.W), 0, 0.000002f);
    }
}
