// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010PackfileFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent structural and hostile-input checks; no spline sampler or rig mapping is exercised.</summary>
public sealed class Havok2010PackfileReaderTests
{
    /// <summary>Checks that preserves spline storage bindings and every reference transform lane.</summary>
    [Fact]
    public void PreservesSplineStorageBindingsAndEveryReferenceTransformLane()
    {
        var fixture = Fixture.Create();
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        var animation = Assert.Single(file.SplineAnimations);
        Assert.Equal(2, animation.TransformTrackCount);
        Assert.Equal(2, animation.FloatTrackCount);
        Assert.Equal(new uint[] { 0, 12 }, animation.BlockOffsets.ToArray());
        Assert.Equal(new uint[] { 8, 20 }, animation.FloatBlockOffsets.ToArray());
        Assert.Equal(new uint[] { 1, 2 }, animation.TransformOffsets.ToArray());
        Assert.Equal(new uint[] { 3, 4 }, animation.FloatOffsets.ToArray());
        Assert.Equal(Enumerable.Range(0, 24).Select(value => (byte)value).ToArray(), animation.Data.ToArray());
        Assert.Equal("event", Assert.Single(Assert.Single(animation.AnnotationTracks).Annotations).Text);
        var binding = Assert.Single(file.AnimationBindings);
        Assert.Empty(binding.TransformTrackToBoneIndices);
        Assert.Equal(new short[] { -1, 7 }, binding.FloatTrackToFloatSlotIndices.ToArray());
        Assert.Equal((sbyte)-1, binding.BlendHint);
        Assert.Equal(animation.Address, binding.Animation);
        Assert.Equal("rig", binding.OriginalSkeletonName);
        var skeleton = Assert.Single(file.Skeletons);
        Assert.Equal(new short[] { -1, 0 }, skeleton.ParentIndices.ToArray());
        Assert.Equal(new Vector3(1, 2, 3), skeleton.ReferencePose[0].Translation);
        Assert.Equal(4, skeleton.ReferencePose[0].TranslationW);
        Assert.Equal(new Quaternion(5, 6, 7, 8), skeleton.ReferencePose[0].Rotation);
        Assert.Equal(new Vector3(9, 10, 11), skeleton.ReferencePose[0].Scale);
        Assert.Equal(12, skeleton.ReferencePose[0].ScaleW);
        Assert.Equal(new float[] { -2.5f, 3.25f }, skeleton.ReferenceFloats.ToArray());
        Assert.Equal("rig", skeleton.FloatSlots[0]);
        Assert.Null(skeleton.FloatSlots[1]);
        Assert.Equal(70000, Assert.Single(skeleton.LocalFrames).BoneIndex);
        Assert.Equal(skeleton.Address, Assert.Single(Assert.Single(file.AnimationContainers).Skeletons));
        Assert.Equal(5, file.Objects.Length);
    }

    [Fact]
    public void XboxAnimationUsesBigEndianEnvelopeAndLeavesPackedSplineBytesInSourceOrder()
    {
        var fixture = Fixture.Create(bigEndian: true);
        var token = TestContext.Current.CancellationToken;
        var file = Havok2010PackfileReader.ReadAssetAnimation(fixture.Bytes, true, token);
        var animation = Assert.Single(file.SplineAnimations);
        Assert.Equal(1.5f, animation.Duration);
        Assert.Equal(new uint[] { 0, 12 }, animation.BlockOffsets.ToArray());
        Assert.Equal(Enumerable.Range(0, 24).Select(x => (byte)x), animation.Data);
        var rig = Assert.Single(file.Skeletons);
        Assert.Equal(new short[] { -1, 0 }, rig.ParentIndices.ToArray());
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.ReadAssetAnimation(fixture.Bytes, false, token));
    }

    /// <summary>The byte order comes from the file's own header: the Xbox 360 file reads as the PC one.</summary>
    [Fact]
    public void ReadTakesTheByteOrderFromTheHeader()
    {
        var token = TestContext.Current.CancellationToken;
        var pc = Havok2010PackfileReader.Read(Fixture.Create().Bytes, token);
        var xbox = Havok2010PackfileReader.Read(Fixture.Create(bigEndian: true).Bytes, token);

        Assert.Equal(pc.Objects.ToArray(), xbox.Objects.ToArray());
        Assert.Equal(Assert.Single(pc.Skeletons).ReferencePose.ToArray(),
            Assert.Single(xbox.Skeletons).ReferencePose.ToArray());
        Assert.Equal(Assert.Single(pc.AnimationBindings).FloatTrackToFloatSlotIndices.ToArray(),
            Assert.Single(xbox.AnimationBindings).FloatTrackToFloatSlotIndices.ToArray());
    }

    /// <summary>Checks that rejects unsupported profile before object reads.</summary>
    [Theory]
    [InlineData(12, 9)]
    [InlineData(16, 16)]
    [InlineData(17, 0)]
    public void RejectsUnsupportedProfileBeforeObjectReads(int offset, byte value)
    {
        var fixture = Fixture.Create();
        fixture.Bytes[offset] = value;
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that rejects invalid section count range or overlap.</summary>
    [Theory]
    [InlineData(20, uint.MaxValue)]
    [InlineData(84, uint.MaxValue)]
    [InlineData(132, 208u)]
    public void RejectsInvalidSectionCountRangeOrOverlap(int offset, uint value)
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, offset, value);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that rejects invalid array count capacity or extent.</summary>
    [Theory]
    [InlineData(-1, 2u)]
    [InlineData(3, 2u)]
    [InlineData(0x3fffffff, 0x3fffffffu)]
    public void RejectsInvalidArrayCountCapacityOrExtent(int count, uint capacity)
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, fixture.DataStart + 112 + 68 + 4, unchecked((uint)count));
        Put(fixture.Bytes, fixture.DataStart + 112 + 68 + 8, capacity);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that rejects nonempty binding array without fixup instead of inventing indices.</summary>
    [Fact]
    public void RejectsNonemptyBindingArrayWithoutFixupInsteadOfInventingIndices()
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, fixture.DataStart + 256 + 16 + 4, 1);
        Put(fixture.Bytes, fixture.DataStart + 256 + 16 + 8, 1);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that rejects duplicate pointer fixup including local global collision.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsDuplicatePointerFixupIncludingLocalGlobalCollision(bool global)
    {
        var fixture = Fixture.Create();
        var firstSource = BinaryPrimitives.ReadUInt32LittleEndian(fixture.Bytes.AsSpan(fixture.LocalStart, 4));
        Put(fixture.Bytes, global ? fixture.GlobalStart : fixture.LocalStart + 8, firstSource);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that rejects binding reference to undeclared object missing section or out of range.</summary>
    [Theory]
    [InlineData(1u, 113u)]
    [InlineData(3u, 0u)]
    [InlineData(1u, 1025u)]
    public void RejectsBindingReferenceToUndeclaredObjectMissingSectionOrOutOfRange(uint section, uint offset)
    {
        var fixture = Fixture.Create();
        // First global record is binding.animation, distinct from the local array pointers.
        Put(fixture.Bytes, fixture.GlobalStart + 4, section);
        Put(fixture.Bytes, fixture.GlobalStart + 8, offset);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that rejects known class with different serialized layout.</summary>
    [Fact]
    public void RejectsKnownClassWithDifferentSerializedLayout()
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, fixture.BindingSignature, 1);
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that accepts only ff fixup padding.</summary>
    [Fact]
    public void AcceptsOnlyFfFixupPadding()
    {
        var fixture = Fixture.Create();
        _ = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        fixture.Bytes[fixture.VirtualStart - 1] = 0;
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that returned storage does not alias caller bytes.</summary>
    [Fact]
    public void ReturnedStorageDoesNotAliasCallerBytes()
    {
        var fixture = Fixture.Create();
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        fixture.Bytes.AsSpan().Fill(0);
        Assert.Equal((byte)0x57, file.SourceBytes[0]);
        Assert.Equal((byte)23, Assert.Single(file.SplineAnimations).Data[23]);
    }

    /// <summary>Small shared arrays preserve all entries, while excessive nested aliases refuse before large materialization.</summary>
    [Fact]
    public void AliasedAnnotationArrays_AllowBoundedSharingAndRejectExcessiveDecodedExpansion()
    {
        var bounded = Fixture.Create(aliasedAnnotationTracks: 2, annotationsPerTrack: 2);
        var decoded = Havok2010PackfileReader.Read(bounded.Bytes, TestContext.Current.CancellationToken);
        var tracks = Assert.Single(decoded.SplineAnimations).AnnotationTracks;
        Assert.Equal(2, tracks.Length);
        foreach (var track in tracks)
        {
            Assert.Equal(2, track.Annotations.Length);
            Assert.All(track.Annotations, annotation =>
            {
                Assert.Equal(0, annotation.Time);
                Assert.Null(annotation.Text);
            });
        }

        // About 36 KiB encoded, but a full expansion would retain 262,144 annotation structs.
        // Every individual array fits in its section; only the cumulative decoded budget refuses it.
        var excessive = Fixture.Create(aliasedAnnotationTracks: 64, annotationsPerTrack: 4096);
        Assert.InRange(excessive.Bytes.Length, 1, 40 * 1024);
        var error = Assert.Throws<InvalidDataException>(() =>
            Havok2010PackfileReader.Read(excessive.Bytes, TestContext.Current.CancellationToken));
        Assert.Contains("decoded", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("budget", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Checks that many empty sections may share an adjacent boundary but nonempty overlap is rejected.</summary>
    [Fact]
    public void ManyEmptySectionsMayShareAnAdjacentBoundaryButNonemptyOverlapIsRejected()
    {
        const int emptySections = 2048;
        var fixture = Fixture.Create(emptySections);
        var file = Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);
        Assert.Equal(3 + emptySections, file.Sections.Length);
        Assert.Single(file.SplineAnimations);
        var lastHeader = 64 + (2 + emptySections) * 48;
        // The empty range was at the class/data boundary; one byte now overlaps the data section.
        for (var offset = 24; offset <= 44; offset += 4)
        {
            Put(fixture.Bytes, lastHeader + offset, 1);
        }

        Assert.Throws<InvalidDataException>(() =>
            Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Checks that cancellation is observed before copying input.</summary>
    [Fact]
    public void CancellationIsObservedBeforeCopyingInput()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => Havok2010PackfileReader.Read(Array.Empty<byte>(), cancellation.Token));
    }

    /// <summary>Changes one serialized field for an independent malformed-input case.</summary>
    private static void Put(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);

}
