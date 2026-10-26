// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent numeric and malformed-storage checks for the bounded CPU sampler.</summary>
public sealed class Havok2010SplineSamplerTests
{
    /// <summary>Independent XYZ scale and scalar spline values survive sampling without scale averaging.</summary>
    [Fact]
    public void SamplesIndependentScaleAndFloatChannels()
    {
        var animation = BuildBlock(1, writer =>
        {
            writer.Write(10.0f);
            writer.Write(-2.0f);
            writer.Write(1.0f);
            WriteHeader(writer, 1, 2);
            Align(writer, 4);
            foreach (var value in new[] { 1.0f, 2.0f, 2.0f, 4.0f, 3.0f, 8.0f })
            {
                writer.Write(value);
            }

            writer.Write(new byte[] { 0, 0, 0, 255, 255, 255 });
            Align(writer, 4);
        }, writer =>
        {
            WriteHeader(writer, 1, 2);
            Align(writer, 4);
            writer.Write(-2.0f);
            writer.Write(2.0f);
            writer.Write(new byte[] { 0, 255 });
            Align(writer, 4);
        }, [4, 7, 0, 0x70, 0x10]);
        var sampler = Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken);
        var sample = sampler.Sample(0.5f, TestContext.Current.CancellationToken);
        var transform = Assert.Single(sample.Transforms);
        Assert.Equal(new Vector4(10, -2, 1, 0), transform.Translation);
        Assert.Equal(Quaternion.Identity, transform.Rotation);
        Assert.Equal(new Vector4(1.5f, 3, 5.5f, 0), transform.Scale);
        Assert.Equal(0, Assert.Single(sample.Floats));
        Assert.Equal(new Vector4(2, 4, 8, 0), Assert.Single(sampler.Sample(2, TestContext.Current.CancellationToken).Transforms).Scale);
    }

    /// <summary>Quaternion splines retain component interpolation rather than a normalized or hemisphere-corrected result.</summary>
    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 4)]
    public void QuaternionComponentsAreNotNormalizedOrHemisphereFlipped(int degree, int count)
    {
        var animation = BuildBlock(0, writer =>
        {
            WriteHeader(writer, degree, count);
            for (var index = 0; index < count; index++)
            {
                WriteIdentityQuaternion40(writer, index >= count / 2);
            }

            Align(writer, 4);
        }, null, [0x45, 0, 0xf0, 0]);
        var sample = Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken)
            .Sample(0.5f, TestContext.Current.CancellationToken);
        Assert.Equal(default, Assert.Single(sample.Transforms).Rotation);
    }

    /// <summary>A frame exactly at a compression-block boundary selects the next block's original payload.</summary>
    [Fact]
    public void SelectsNextBlockAndPreservesItsIndependentFloatOffset()
    {
        var first = BuildBlock(1, writer => writer.Write(2.0f), writer => writer.Write(4.0f), [0x45, 1, 0, 0, 3]);
        var second = BuildBlock(1, writer => writer.Write(8.0f), writer => writer.Write(9.0f), [0x45, 1, 0, 0, 3]);
        var joined = first with
        {
            Duration = 2,
            FrameCount = 3,
            BlockCount = 2,
            BlockOffsets = [0, (uint)first.Data.Length],
            FloatBlockOffsets = [first.FloatBlockOffsets[0], second.FloatBlockOffsets[0]],
            Data = first.Data.AddRange(second.Data)
        };
        var sampler = Havok2010SplineSampler.Create(joined, TestContext.Current.CancellationToken);
        Assert.Equal(2, Assert.Single(sampler.Sample(0.999f, TestContext.Current.CancellationToken).Transforms).Translation.X);
        var sample = sampler.Sample(1, TestContext.Current.CancellationToken);
        Assert.Equal(8, Assert.Single(sample.Transforms).Translation.X);
        Assert.Equal(9, Assert.Single(sample.Floats));
    }

    /// <summary>Static 16-bit control values use the declared quantization interval and preserve default lanes.</summary>
    [Fact]
    public void SamplesSixteenBitVectorEndpoints()
    {
        var animation = BuildBlock(0, writer =>
        {
            WriteHeader(writer, 1, 2);
            Align(writer, 4);
            writer.Write(-7.0f);
            writer.Write(13.0f);
            writer.Write((ushort)0);
            writer.Write(ushort.MaxValue);
            Align(writer, 4);
        }, null, [0x45, 0x10, 0, 0]);
        var sampler = Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken);
        Assert.Equal(new Vector4(-7, 0, 0, 0), Assert.Single(sampler.Sample(0, TestContext.Current.CancellationToken).Transforms).Translation);
        Assert.Equal(new Vector4(13, 0, 0, 0), Assert.Single(sampler.Sample(1, TestContext.Current.CancellationToken).Transforms).Translation);
    }

    /// <summary>Finite but invalid topology and an unsupported profile are rejected before sampling.</summary>
    [Theory]
    [InlineData("overlap")]
    [InlineData("float-range")]
    [InlineData("nan-duration")]
    [InlineData("offset-layout")]
    public void RejectsMalformedTopologyOrUnsupportedLayout(string mutation)
    {
        var animation = BuildBlock(1, null, writer => writer.Write(1.0f), [0x45, 0, 0, 0, 3]);
        animation = mutation switch
        {
            "overlap" => animation with { BlockOffsets = [4] },
            "float-range" => animation with { FloatBlockOffsets = [uint.MaxValue] },
            "nan-duration" => animation with { Duration = float.NaN },
            "offset-layout" => animation with { TransformOffsets = [0] },
            _ => throw new InvalidOperationException()
        };
        if (mutation == "offset-layout")
        {
            Assert.Throws<NotSupportedException>(() => Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken));
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken));
        }
    }

    /// <summary>A compressed channel cannot consume the subsequent float stream or accept nonmonotonic knots.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsTruncatedControlsAndReversedKnots(bool reversedKnots)
    {
        var animation = BuildBlock(1, writer =>
        {
            writer.Write((ushort)1);
            writer.Write((byte)1);
            writer.Write(reversedKnots ? new byte[] { 0, 1, 0, 1 } : new byte[] { 0, 0, 1, 1 });
            Align(writer, 4);
            writer.Write(0.0f);
            writer.Write(1.0f);
            // No vector control bytes: a bad reader would consume the following float track instead.
        }, writer => writer.Write(1.0f), [0x45, 0x10, 0, 0, 3]);
        Assert.Throws<InvalidDataException>(() => Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken));
    }

    /// <summary>Unsupported quaternion formats and spline degrees are refused rather than substituted.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsUnqualifiedQuaternionEncodingOrDegree(bool degree)
    {
        var animation = BuildBlock(0, writer =>
        {
            if (degree)
            {
                writer.Write((ushort)2);
                writer.Write((byte)2);
            }
        }, null, degree ? [0x45, 0, 0xf0, 0] : [0x41, 0, 1, 0]);
        Assert.Throws<NotSupportedException>(() => Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken));
    }

    /// <summary>Cancellation and invalid sample time cannot return an apparently valid partial pose.</summary>
    [Fact]
    public void RejectsInvalidTimesAndHonorsCancellation()
    {
        var animation = BuildBlock(0, null, null, [0x45, 0, 0, 0]);
        var sampler = Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken);
        Assert.Throws<ArgumentOutOfRangeException>(() => sampler.Sample(-1, TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>(() => sampler.Sample(float.NaN, TestContext.Current.CancellationToken));
        Assert.Throws<OperationCanceledException>(() => sampler.Sample(0, new CancellationToken(true)));
        Assert.Throws<OperationCanceledException>(() => Havok2010SplineSampler.Create(animation, new CancellationToken(true)));
    }

    /// <summary>Empty tracks cannot evade the budget and many small blocks are charged before allocating their decoded owners.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PreflightsMinimumDecodedStorageAcrossAllBlocks(bool manyBlocks)
    {
        var animation = BuildBlock(0, null, null, [0x45, 0, 0, 0]);
        if (manyBlocks)
        {
            const int count = 350_000;
            animation = animation with
            {
                Duration = count,
                FrameCount = count + 1,
                BlockCount = count,
                BlockOffsets = Enumerable.Range(0, count).Select(index => (uint)(index * 4)).ToImmutableArray(),
                Data = new byte[count * 4].ToImmutableArray()
            };
        }
        else
        {
            animation = animation with { TransformTrackCount = 0 };
        }

        Assert.Throws<NotSupportedException>(() => Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken));
    }

    /// <summary>A finite subnormal time interval must not turn zero-weight endpoint arithmetic into an apparently valid NaN pose.</summary>
    [Fact]
    public void RefusesNonfiniteBasisFromFiniteExtremeTiming()
    {
        var animation = BuildBlock(0, writer =>
        {
            WriteHeader(writer, 1, 2);
            Align(writer, 4);
            writer.Write(0.0f);
            writer.Write(1.0f);
            writer.Write((ushort)0);
            writer.Write(ushort.MaxValue);
            Align(writer, 4);
        }, null, [0x45, 0x10, 0, 0]) with { FrameDuration = float.Epsilon };
        var sampler = Havok2010SplineSampler.Create(animation, TestContext.Current.CancellationToken);
        Assert.Throws<InvalidDataException>(() => sampler.Sample(0, TestContext.Current.CancellationToken));
    }

    /// <summary>Builds one independent two-frame block with explicit source masks and separate float-stream offset.</summary>
    private static Havok2010SplineAnimation BuildBlock(int floatCount, Action<BinaryWriter>? transforms,
        Action<BinaryWriter>? floats, byte[] masks)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write(masks);
        Align(writer, 4);
        var payloadOffset = checked((int)stream.Position);
        transforms?.Invoke(writer);
        Align(writer, 4);
        var floatOffset = checked((uint)stream.Position);
        floats?.Invoke(writer);
        Align(writer, 4);
        return new Havok2010SplineAnimation(default, 5, 1, 1, floatCount, null, [], 2, 1, 2,
            payloadOffset, 1, 1, 1, [0], [floatOffset], [], [], ImmutableArray.Create(stream.ToArray()), 0);
    }

    /// <summary>Writes independent clamped linear or cubic unit-interval knots.</summary>
    private static void WriteHeader(BinaryWriter writer, int degree, int count)
    {
        writer.Write(checked((ushort)(count - 1)));
        writer.Write(checked((byte)degree));
        writer.Write(new byte[degree + 1]);
        for (var index = 0; index <= degree; index++)
        {
            writer.Write((byte)1);
        }
    }

    /// <summary>Writes exactly representable positive or negative identity in the independently specified 40-bit layout.</summary>
    private static void WriteIdentityQuaternion40(BinaryWriter writer, bool negative)
    {
        var packed = 2047UL | (2047UL << 12) | (2047UL << 24) | (3UL << 36) | (negative ? 1UL << 38 : 0);
        for (var index = 0; index < 5; index++)
        {
            writer.Write((byte)(packed >> (index * 8)));
        }
    }

    /// <summary>Adds byte padding without relying on production stream-alignment code.</summary>
    private static void Align(BinaryWriter writer, int alignment)
    {
        while (writer.BaseStream.Position % alignment != 0)
        {
            writer.Write((byte)0);
        }
    }
}
