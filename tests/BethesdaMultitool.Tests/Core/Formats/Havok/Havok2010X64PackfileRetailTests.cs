// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Bsa.Extraction;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Checks original SSE packfile structure against independently read archive-member bytes.</summary>
/// <remarks>
///     Values were read with Python struct at pinned serde-hkx field offsets on 2026-11-14,
///     retained in TestOutput/sse-havok-x64-20261114/original-fields.json. The tests read the
///     original archive directly; they do not consume inspection copies or prove sampling,
///     behavior evaluation, NIF binding, or actor-rendering parity.
/// </remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Havok2010X64PackfileRetailTests
{
    /// <summary>Requires explicit real-asset opt-in before resolving or opening an installed archive.</summary>
    public Havok2010X64PackfileRetailTests() => BucketBTestGuard.SkipUnlessEnabled();

    /// <summary>Preserves both original skeletons and their independent array-count witnesses.</summary>
    [Fact]
    public void OriginalSseSkeletonRetainsBothSkeletonsAndCompleteArrays()
    {
        var file = ReadOriginalMember(
            @"meshes\actors\character\character assets\skeleton.hkx", 85408,
            "2a0bfeb030b9f1ff0c31d0d28de470ea74ddbafb199edb78f1735589f0b97d21");

        Assert.Single(file.AnimationContainers);
        Assert.Collection(file.Skeletons,
            skeleton => AssertSkeletonCounts(skeleton, 99, 8),
            skeleton => AssertSkeletonCounts(skeleton, 18, 0));
    }

    /// <summary>Reads the original male idle's spline storage and binding without evaluating its pose.</summary>
    [Fact]
    public void OriginalSseMaleIdleRetainsSplineStorageAndBinding()
    {
        var file = ReadOriginalMember(
            @"meshes\actors\character\animations\male\mt_idle.hkx", 30944,
            "18acc5a60644a5a9d3b10c6bfa1d35ce891c7687869084893ab1cc602433c18c");

        Assert.Single(file.AnimationContainers);
        var animation = Assert.Single(file.SplineAnimations);
        Assert.Equal(5, animation.AnimationType);
        Assert.Equal(9.133333206176758f, animation.Duration);
        Assert.Equal(99, animation.TransformTrackCount);
        Assert.Equal(4, animation.FloatTrackCount);
        Assert.Equal(275, animation.FrameCount);
        Assert.Equal(2, animation.BlockCount);
        Assert.Equal(256, animation.MaxFramesPerBlock);
        Assert.Equal(24816, animation.Data.Length);
        var binding = Assert.Single(file.AnimationBindings);
        Assert.Empty(binding.TransformTrackToBoneIndices);
        Assert.Equal(4, binding.FloatTrackToFloatSlotIndices.Length);
    }

    /// <summary>Checks complete typed skeleton arrays against the independently inspected counts.</summary>
    /// <param name="skeleton">Original skeleton decoded by the production reader.</param>
    /// <param name="boneCount">Original parent, bone and reference-pose count.</param>
    /// <param name="floatCount">Original reference-float and named-slot count.</param>
    private static void AssertSkeletonCounts(Havok2010Skeleton skeleton, int boneCount, int floatCount)
    {
        Assert.Equal(boneCount, skeleton.ParentIndices.Length);
        Assert.Equal(boneCount, skeleton.Bones.Length);
        Assert.Equal(boneCount, skeleton.ReferencePose.Length);
        Assert.Equal(floatCount, skeleton.ReferenceFloats.Length);
        Assert.Equal(floatCount, skeleton.FloatSlots.Length);
        Assert.Empty(skeleton.LocalFrames);
    }

    /// <summary>Reads one hash-pinned original member into memory and invokes the production reader.</summary>
    /// <param name="member">Exact virtual member in the original SSE animation archive.</param>
    /// <param name="expectedLength">Independently measured uncompressed member length.</param>
    /// <param name="expectedSha256">Independently measured SHA-256 of the original member.</param>
    /// <returns>The immutable structurally decoded packfile.</returns>
    private static Havok2010Packfile ReadOriginalMember(string member, int expectedLength, string expectedSha256)
    {
        var token = TestContext.Current.CancellationToken;
        token.ThrowIfCancellationRequested();
        var archive = RealAssetPaths.SteamGameFile("Skyrim Special Edition",
            Path.Combine("Data", "Skyrim - Animations.bsa"));
        Assert.SkipWhen(archive is null, RealAssetPaths.SkipMessage("Skyrim Special Edition animation archive"));

        using var extractor = new BsaExtractor(archive!);
        var entry = extractor.Archive.FindFile(member);
        Assert.NotNull(entry);
        var original = extractor.ExtractFile(entry);
        token.ThrowIfCancellationRequested();
        Assert.Equal(expectedLength, original.Length);
        Assert.Equal(expectedSha256, Convert.ToHexStringLower(SHA256.HashData(original)));
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(original.AsSpan(12, 4)));
        Assert.Equal(0x01000108u, BinaryPrimitives.ReadUInt32LittleEndian(original.AsSpan(16, 4)));
        return Havok2010PackfileReader.Read(original, token);
    }
}
