// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Numeric and malformed-source oracles for the original Skyrim fresh sparse offset operation.</summary>
public sealed class Havok2010OffsetPoseTests
{
    /// <summary>The offset variable selects an authored frame interval rather than elapsed time or blend weight.</summary>
    [Theory]
    [InlineData(-1f, 1f)]
    [InlineData(0f, 1f)]
    [InlineData(0.5f, 1.5f)]
    [InlineData(1f, 2f)]
    [InlineData(2f, 2f)]
    public void FreshOffsetSamplesFirstIntervalThroughLastEndpoint(float variable, float expected)
    {
        var source = LinearTranslation();
        var prepared = Prepare(source);
        var result = Assert.Single(Apply(prepared, [Transform(0)], [true], variable));
        Assert.Equal(new Vector4(expected, 0, 0, 0), result.Translation);
        Assert.Equal(Quaternion.Identity, result.Rotation);
    }

    /// <summary>Immutable calls represent fresh activations; they cannot inherit a live wrapper's previous-frame cache.</summary>
    [Fact]
    public void SameFrameValuesAreIndependentFreshSamples()
    {
        var prepared = Prepare(LinearTranslation());
        Assert.Equal(1.25f, Assert.Single(Apply(prepared, [Transform(0)], [true], 0.25f)).Translation.X);
        Assert.Equal(1.375f, Assert.Single(Apply(prepared, [Transform(0)], [true], 0.375f)).Translation.X);
        Assert.Equal(1.25f, Assert.Single(Apply(prepared, [Transform(0)], [true], 0.25f)).Translation.X);
    }

    /// <summary>Raw component interpolation reaches composition without an invented normalization or weighted blend.</summary>
    [Fact]
    public void RawQuaternionMagnitudeAndFourthLanesSurviveComposition()
    {
        var source = Animation([0x45, 7, 0xF0, 7], writer =>
        {
            writer.Write(1f); writer.Write(2f); writer.Write(3f);
            LinearHeader(writer, 4);
            PackedAxisQuaternion(writer, 3, false);
            PackedAxisQuaternion(writer, 3, true);
            Align(writer);
            writer.Write(3f); writer.Write(5f); writer.Write(7f);
        }, frames: 5);
        var basis = new Havok2010SplineTransform(new Vector4(2, 4, 6, 8), Quaternion.Identity, new Vector4(2, 4, 6, 8));
        var result = Assert.Single(Apply(Prepare(source), [basis], [true], 0));

        Assert.Equal(new Quaternion(0, 0, 0, 0.5f), result.Rotation);
        Assert.Equal(0.25f, result.Rotation.LengthSquared());
        Assert.Equal(new Vector4(0, 0, 0, -4), result.Translation);
        Assert.Equal(new Vector4(6, 20, 42, 0), result.Scale);
        Assert.Equal(new Vector4(2, 4, 6, 8), basis.Translation);
    }

    /// <summary>Noncommuting rotations establish delta-before-child order and scale does not multiply child translation.</summary>
    [Fact]
    public void DeltaRotationPrecedesChildWithoutScalingItsTranslation()
    {
        var source = Animation([0x45, 1, 1, 7], writer =>
        {
            writer.Write(2f);
            PackedAxisQuaternion(writer, 0, false);
            Align(writer);
            writer.Write(5f); writer.Write(6f); writer.Write(7f);
        });
        const float half = 0.70710677f;
        var basis = new Havok2010SplineTransform(new Vector4(0, 1, 0, 4), new Quaternion(0, 0, half, half), new Vector4(2, 3, 4, 8));
        var result = Assert.Single(Apply(Prepare(source), [basis], [true], 0));

        Assert.Equal(new Vector4(2, -1, 0, -4), result.Translation);
        Assert.Equal(new Quaternion(half, -half, 0, 0), result.Rotation);
        Assert.Equal(new Vector4(10, 18, 28, 0), result.Scale);
    }

    /// <summary>Positive and negative identity rotations are both pruned, preserving the child's untouched fourth lanes.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IdentityPruningIgnoresQuaternionHemisphereAndFourthLaneDifferences(bool negative)
    {
        var source = Animation([0x45, 0, 1, 0], writer => PackedAxisQuaternion(writer, 3, negative));
        var basis = Transform(9) with { Translation = new Vector4(9, 8, 7, 6), Scale = new Vector4(2, 3, 4, 5) };
        Assert.Equal(basis, Assert.Single(Apply(Prepare(source), [basis], [true])));
    }

    /// <summary>The native translation pruning boundary is inclusive and is not an arbitrary renderer tolerance.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TranslationPruningUsesTheExactInclusiveBoundary(bool outside)
    {
        const float threshold = 0.0010000000474974513f;
        var offset = outside ? MathF.BitIncrement(threshold) : threshold;
        var basis = Transform(0) with { Scale = new Vector4(1, 1, 1, 7) };
        var result = Assert.Single(Apply(Prepare(StaticTranslations(offset)), [basis], [true]));
        Assert.Equal(outside ? offset : 0, result.Translation.X);
        Assert.Equal(outside ? 0 : 7, result.Scale.W);
    }

    /// <summary>Quaternion components near identity use the same native threshold without normalization.</summary>
    [Theory]
    [InlineData(2, true)]
    [InlineData(3, false)]
    public void QuaternionPruningUsesAllFourComponents(int quantizedX, bool pruned)
    {
        var source = Animation([0x45, 0, 1, 0], writer =>
            PackedQuaternion(writer, (ulong)(2047 + quantizedX) | (2047UL << 12) | (2047UL << 24) | (3UL << 36)));
        var basis = Transform(0) with { Scale = new Vector4(1, 1, 1, 7) };
        var result = Assert.Single(Apply(Prepare(source), [basis], [true]));
        if (pruned)
        {
            Assert.Equal(basis, result);
        }
        else
        {
            Assert.InRange(result.Rotation.X, 0.001f, 0.002f);
            Assert.Equal(0, result.Scale.W);
        }
    }

    /// <summary>Independent XYZ scale is checked against identity even when translation and rotation are identities.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScalePruningDoesNotIgnoreAnAuthoredScaleOffset(bool outside)
    {
        var scale = outside ? 1.001f : MathF.BitDecrement(1.001f);
        var source = Animation([0x45, 0, 0, 1], writer => writer.Write(scale));
        var basis = Transform(0) with { Scale = new Vector4(1, 1, 1, 7) };
        var result = Assert.Single(Apply(Prepare(source), [basis], [true]));
        Assert.Equal(outside ? scale : 1, result.Scale.X);
        Assert.Equal(outside ? 0 : 7, result.Scale.W);
    }

    /// <summary>Sparse maps address skeleton bones, while absent child bones and every negative signed map remain untouched.</summary>
    [Fact]
    public void SparseMappingsRespectExplicitChildPresence()
    {
        var source = StaticTranslations(5, 7, 100, 200);
        var binding = Binding(source) with { TransformTrackToBoneIndices = [2, 0, -1, short.MinValue] };
        var child = ImmutableArray.Create(Transform(10), Transform(20), Transform(30));
        var presence = ImmutableArray.Create(true, true, false);
        var result = Apply(Havok2010OffsetPose.Create(source, binding), child, presence);

        Assert.Equal(new[] { 17f, 20, 30 }, result.Select(value => value.Translation.X));
        Assert.Equal(new[] { 10f, 20, 30 }, child.Select(value => value.Translation.X));
        Assert.Equal(new short[] { 2, 0, -1, short.MinValue }, binding.TransformTrackToBoneIndices);
        Assert.Equal(new[] { true, true, false }, presence);
    }

    /// <summary>An empty map uses original track order without synthesizing or modifying the source map.</summary>
    [Fact]
    public void EmptyMapPreservesIdentityTrackOrder()
    {
        var source = StaticTranslations(5, 7);
        var binding = Binding(source);
        var result = Apply(Havok2010OffsetPose.Create(source, binding), [Transform(10), Transform(20)], [true, true]);
        Assert.Equal(new[] { 15f, 27 }, result.Select(value => value.Translation.X));
        Assert.Empty(binding.TransformTrackToBoneIndices);
    }

    /// <summary>An unrelated binding, malformed map or alias cannot produce a partially qualified source.</summary>
    [Theory]
    [InlineData("missing-animation")]
    [InlineData("other-animation")]
    [InlineData("default-map")]
    [InlineData("default-float-map")]
    [InlineData("short-map")]
    [InlineData("aliased-map")]
    public void RefusesInvalidBindingIdentityOrStorage(string kind)
    {
        var source = StaticTranslations(5, 7);
        var binding = Binding(source);
        binding = kind switch
        {
            "missing-animation" => binding with { Animation = null },
            "other-animation" => binding with { Animation = new Havok2010Address(2, 999) },
            "default-map" => binding with { TransformTrackToBoneIndices = default },
            "default-float-map" => binding with { FloatTrackToFloatSlotIndices = default },
            "short-map" => binding with { TransformTrackToBoneIndices = [0] },
            _ => binding with { TransformTrackToBoneIndices = [0, 0] }
        };
        Assert.Throws<InvalidDataException>(() => Havok2010OffsetPose.Create(source, binding));
    }

    /// <summary>The prepared operation requires the original additive, transform-only binding contract.</summary>
    [Theory]
    [InlineData("normal")]
    [InlineData("unknown-hint")]
    [InlineData("float-track")]
    [InlineData("float-binding")]
    public void RefusesUnqualifiedBindingProfiles(string kind)
    {
        var source = StaticTranslations(1);
        var binding = Binding(source);
        if (kind == "float-track") source = source with { FloatTrackCount = 1 };
        else if (kind == "float-binding") binding = binding with { FloatTrackToFloatSlotIndices = [0] };
        else binding = binding with { BlendHint = kind == "normal" ? (sbyte)0 : (sbyte)2 };
        Assert.Throws<NotSupportedException>(() => Havok2010OffsetPose.Create(source, binding));
    }

    /// <summary>The original decoder still rejects invalid time fields, truncated source bytes and nonfinite controls.</summary>
    [Theory]
    [InlineData("duration")]
    [InlineData("frames")]
    [InlineData("truncated")]
    [InlineData("nonfinite")]
    public void KeepsExistingSourceAdmission(string kind)
    {
        var source = StaticTranslations(kind == "nonfinite" ? float.NaN : 1);
        source = kind switch
        {
            "duration" => source with { Duration = 0 },
            "frames" => source with { FrameCount = 1 },
            "truncated" => source with { Data = source.Data.RemoveAt(source.Data.Length - 1) },
            _ => source
        };
        Assert.Throws<InvalidDataException>(() => Prepare(source));
    }

    /// <summary>Presence is not inferred from dense storage, and even pruned tracks must have valid skeleton bounds.</summary>
    [Fact]
    public void RefusesMissingPresenceAndOutOfRangeMappings()
    {
        var source = StaticTranslations(0);
        var prepared = Prepare(source);
        Assert.Throws<InvalidDataException>(() => Apply(prepared, default, []));
        Assert.Throws<InvalidDataException>(() => Apply(prepared, [Transform(0)], default));
        Assert.Throws<InvalidDataException>(() => Apply(prepared, [Transform(0)], []));
        var outside = Havok2010OffsetPose.Create(source, Binding(source) with { TransformTrackToBoneIndices = [1] });
        Assert.Throws<InvalidDataException>(() => Apply(outside, [Transform(0)], [false]));
        Assert.Throws<InvalidDataException>(() => Apply(Prepare(StaticTranslations(0, 0)), [Transform(0)], [true]));
    }

    /// <summary>Other ranges remain explicit unsupported profiles rather than extrapolated source semantics.</summary>
    [Theory]
    [InlineData(-1f, 1f)]
    [InlineData(0f, 2f)]
    [InlineData(1f, 0f)]
    public void RefusesUnqualifiedAuthoredRanges(float start, float end)
    {
        var prepared = Prepare(StaticTranslations(1));
        Assert.Throws<NotSupportedException>(() => prepared.ApplyFresh([Transform(0)], [true], 0.5f, start, end));
    }

    /// <summary>Nonfinite values cannot hide in absent child bones or unused fourth lanes.</summary>
    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void RefusesNonfiniteInputs(float invalid)
    {
        var prepared = Prepare(StaticTranslations(1));
        Assert.Throws<InvalidDataException>(() => Apply(prepared, [Transform(0)], [true], invalid));
        Assert.Throws<InvalidDataException>(() => prepared.ApplyFresh([Transform(0)], [true], 0, invalid, 1));
        Assert.Throws<InvalidDataException>(() => prepared.ApplyFresh([Transform(0)], [true], 0, 0, invalid));
        Assert.Throws<InvalidDataException>(() => Apply(prepared,
            [Transform(0) with { Translation = new Vector4(0, 0, 0, invalid) }], [false]));
        Assert.Throws<InvalidDataException>(() => Apply(prepared,
            [Transform(0) with { Scale = new Vector4(1, 1, 1, invalid) }], [false]));
        Assert.Throws<InvalidDataException>(() => Apply(prepared,
            [Transform(0) with { Rotation = new Quaternion(invalid, 0, 0, 1) }], [false]));
    }

    /// <summary>Finite sources that overflow composition fail without modifying the caller's pose.</summary>
    [Fact]
    public void RefusesNonfiniteCompositionAndPreservesInputs()
    {
        var child = ImmutableArray.Create(Transform(float.MaxValue));
        Assert.Throws<InvalidDataException>(() => Apply(Prepare(StaticTranslations(float.MaxValue)), child, [true]));
        Assert.Equal(float.MaxValue, child[0].Translation.X);
        var source = Animation([0x45, 0, 0, 1], writer => writer.Write(2f));
        Assert.Throws<InvalidDataException>(() => Apply(Prepare(source),
            [Transform(0) with { Scale = new Vector4(float.MaxValue, 1, 1, 0) }], [true]));
    }

    /// <summary>Cancellation prevents source preparation and pose publication without changing immutable inputs.</summary>
    [Fact]
    public void HonorsCancellation()
    {
        var source = LinearTranslation();
        var token = new CancellationToken(true);
        Assert.Throws<OperationCanceledException>(() => Havok2010OffsetPose.Create(source, Binding(source), token));
        var prepared = Prepare(source);
        Assert.Throws<OperationCanceledException>(() => prepared.ApplyFresh([Transform(0)], [true], 0, 0, 1, token));
    }

    private static Havok2010OffsetPose Prepare(Havok2010SplineAnimation source) =>
        Havok2010OffsetPose.Create(source, Binding(source), TestContext.Current.CancellationToken);

    private static ImmutableArray<Havok2010SplineTransform> Apply(Havok2010OffsetPose prepared,
        ImmutableArray<Havok2010SplineTransform> child, ImmutableArray<bool> present, float variable = 0) =>
        prepared.ApplyFresh(child, present, variable, 0, 1, TestContext.Current.CancellationToken);

    private static Havok2010AnimationBinding Binding(Havok2010SplineAnimation source) =>
        new(new Havok2010Address(2, 200), "OriginalSkeleton", source.Address, [], [], 1);

    private static Havok2010SplineTransform Transform(float x) =>
        new(new Vector4(x, 0, 0, 0), Quaternion.Identity, new Vector4(1, 1, 1, 0));

    /// <summary>Literal quantized controls describe translation X equal to time over the two-second source interval.</summary>
    private static Havok2010SplineAnimation LinearTranslation() => Animation([0x45, 0x10, 0, 0], writer =>
    {
        LinearHeader(writer, 2);
        Align(writer);
        writer.Write(0f); writer.Write(2f);
        writer.Write((ushort)0); writer.Write(ushort.MaxValue);
    });

    /// <summary>Writes one independent static source track per offset without invoking production encoders.</summary>
    private static Havok2010SplineAnimation StaticTranslations(params float[] values) =>
        Animation(values.SelectMany(_ => new byte[] { 0x45, 1, 0, 0 }).ToArray(), writer =>
        {
            foreach (var value in values) writer.Write(value);
        });

    /// <summary>Builds one bounded three-or-five-frame block with authored masks and no float stream.</summary>
    private static Havok2010SplineAnimation Animation(byte[] masks, Action<BinaryWriter> payload, int frames = 3)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(masks);
        Align(writer);
        var maskBytes = checked((int)stream.Position);
        payload(writer);
        Align(writer);
        return new Havok2010SplineAnimation(new Havok2010Address(2, 100), 5, 2, masks.Length / 4, 0,
            null, [], frames, 1, frames, maskBytes, 2, 0.5f, 2f / (frames - 1), [0], [], [], [],
            stream.ToArray().ToImmutableArray(), 0);
    }

    private static void LinearHeader(BinaryWriter writer, byte lastFrame)
    {
        writer.Write((ushort)1);
        writer.Write((byte)1);
        writer.Write(new byte[] { 0, 0, lastFrame, lastFrame });
    }

    /// <summary>Writes exactly representable positive or negative unit-axis quaternions in the stored 40-bit layout.</summary>
    private static void PackedAxisQuaternion(BinaryWriter writer, int missing, bool negative) =>
        PackedQuaternion(writer, 2047UL | (2047UL << 12) | (2047UL << 24) |
            ((ulong)missing << 36) | (negative ? 1UL << 38 : 0));

    private static void PackedQuaternion(BinaryWriter writer, ulong packed)
    {
        for (var index = 0; index < 5; index++) writer.Write((byte)(packed >> (index * 8)));
    }

    private static void Align(BinaryWriter writer)
    {
        while (writer.BaseStream.Position % 4 != 0) writer.Write((byte)0);
    }
}
