// SPDX-License-Identifier: 0BSD
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Compares the CPU sampler to retained original 2010.2 output before export normalization or scale averaging.</summary>
/// <param name="output">Receives complete maximum component errors, including a failing comparison.</param>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Havok2010SplineSamplerRetailTests(ITestOutputHelper output)
{
    /// <summary>Checks all twelve TRS lanes and four float tracks at the original observer's exact 275 Float32 times.</summary>
    [Fact]
    public async Task OriginalIdleMatchesRawRuntimeTransformAndFloatSamples()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = Environment.GetEnvironmentVariable("BMT_HAVOK2010_ORACLE_DIR");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory),
            "Set BMT_HAVOK2010_ORACLE_DIR to the retained original idle and raw-runtime oracle directory.");
        var sourcePath = Path.Combine(directory!, "meshes", "actors", "character", "animations", "female", "mt_idle.hkx");
        var oraclePath = Path.Combine(directory!, "hkxcmd-raw-samples-r3.bin");
        var token = TestContext.Current.CancellationToken;
        Assert.Equal(29328, new FileInfo(sourcePath).Length);
        Assert.Equal(1313428, new FileInfo(oraclePath).Length);
        var source = await File.ReadAllBytesAsync(sourcePath, token);
        var raw = await File.ReadAllBytesAsync(oraclePath, token);
        Assert.Equal("348e928bc36a4410f61157d8110666ab8d7e4d684fa49c5ced22954c8b4ff835",
            Convert.ToHexStringLower(SHA256.HashData(source)));
        Assert.Equal("890467cc7aeb6821cfa376dcbdc69f8636d234a8449e6b21b36bce5a9abc9c22",
            Convert.ToHexStringLower(SHA256.HashData(raw)));
        var file = Havok2010PackfileReader.Read(source, token);
        var animation = Assert.Single(file.SplineAnimations);
        Assert.Equal(99, animation.TransformTrackCount);
        Assert.Equal(4, animation.FloatTrackCount);
        Assert.Empty(Assert.Single(file.AnimationBindings).TransformTrackToBoneIndices);
        var sampler = Havok2010SplineSampler.Create(animation, token);
        using var stream = new MemoryStream(raw, writable: false);
        using var reader = new BinaryReader(stream);
        Assert.Equal("HKXSMP01"u8.ToArray(), reader.ReadBytes(8));
        Assert.Equal(1u, reader.ReadUInt32());
        Assert.Equal(275u, reader.ReadUInt32());
        Assert.Equal(99u, reader.ReadUInt32());
        Assert.Equal(4u, reader.ReadUInt32());
        Assert.Equal(4776u, reader.ReadUInt32());
        var maximumUlps = new long[3];
        var maximumAbsolute = new double[3];
        var overLimit = 0;
        string? firstFailure = null;
        for (var ordinal = 0; ordinal < 275; ordinal++)
        {
            token.ThrowIfCancellationRequested();
            Assert.Equal((uint)ordinal, reader.ReadUInt32());
            var time = reader.ReadSingle();
            var sample = sampler.Sample(time, token);
            Assert.Equal(99, sample.Transforms.Length);
            Assert.Equal(4, sample.Floats.Length);
            for (var track = 0; track < 99; track++)
            {
                var transform = sample.Transforms[track];
                var rotation = transform.Rotation;
                var lanes = new[] { transform.Translation, new Vector4(rotation.X, rotation.Y, rotation.Z, rotation.W), transform.Scale };
                for (var group = 0; group < 3; group++)
                {
                    for (var component = 0; component < 4; component++)
                    {
                        var expected = reader.ReadSingle();
                        var actual = lanes[group][component];
                        Assert.True(float.IsFinite(expected) && float.IsFinite(actual));
                        var ulps = UlpDistance(expected, actual);
                        maximumUlps[group] = Math.Max(maximumUlps[group], ulps);
                        maximumAbsolute[group] = Math.Max(maximumAbsolute[group], Math.Abs((double)expected - actual));
                        if (ulps > 4)
                        {
                            overLimit++;
                            firstFailure ??= $"sample={ordinal}, time={time:R}, track={track}, group={group}, lane={component}, " +
                                $"expected={expected:R}, actual={actual:R}, ULP={ulps}";
                        }

                        if (group == 2)
                        {
                            // This exact source has constant scale; retain a stronger exact check than dynamic TRS.
                            Assert.Equal(BitConverter.SingleToInt32Bits(expected), BitConverter.SingleToInt32Bits(actual));
                        }
                    }
                }
            }

            foreach (var actual in sample.Floats)
            {
                Assert.Equal(BitConverter.SingleToInt32Bits(reader.ReadSingle()), BitConverter.SingleToInt32Bits(actual));
            }
        }

        Assert.Equal(stream.Length, stream.Position);
        output.WriteLine($"All 275 samples: maximum T/R/S ULP = {string.Join(", ", maximumUlps)}; " +
            $"absolute = {string.Join(", ", maximumAbsolute.Select(value => value.ToString("R", System.Globalization.CultureInfo.InvariantCulture)))}.");
        Assert.True(overLimit == 0, $"{overLimit} components exceeded the unchanged 4-ULP gate. First: {firstFailure}");
    }

    /// <summary>Measures representable Float32 steps while treating the two signed zero values as numerically equal.</summary>
    private static long UlpDistance(float left, float right)
    {
        var leftBits = BitConverter.SingleToInt32Bits(left);
        var rightBits = BitConverter.SingleToInt32Bits(right);
        var leftOrdered = leftBits < 0 ? (long)int.MinValue - leftBits : leftBits;
        var rightOrdered = rightBits < 0 ? (long)int.MinValue - rightBits : rightBits;
        return Math.Abs(leftOrdered - rightOrdered);
    }
}
