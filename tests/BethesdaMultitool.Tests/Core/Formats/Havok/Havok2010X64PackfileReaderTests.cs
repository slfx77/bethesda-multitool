// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;
using Fixture = BethesdaMultitool.Tests.Core.Formats.Havok.Havok2010X64PackfileFixture;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Independent x64 structural admission tests; no behavior evaluation, actor binding or native rendering.</summary>
public sealed class Havok2010X64PackfileReaderTests
{
    /// <summary>Checks 24-byte variants, all five container arrays and nullable 8-byte pointer elements.</summary>
    [Fact]
    public void PreservesRootVariantsAndAllContainerPointerArrays()
    {
        var file = Read(Fixture.Create());
        Assert.Equal(new Havok2010Address(1, 0), file.Root);
        Assert.Equal(6, file.Objects.Length);
        Assert.Equal(2, file.NamedVariants.Length);
        Assert.Equal("animation-set", file.NamedVariants[0].Name);
        Assert.Equal("hkaAnimationContainer", file.NamedVariants[0].ClassName);
        Assert.Equal(new Havok2010Address(1, Fixture.Container), file.NamedVariants[0].Object);
        Assert.Null(file.NamedVariants[1].Name);
        Assert.Equal(string.Empty, file.NamedVariants[1].ClassName);
        Assert.Null(file.NamedVariants[1].Object);
        var container = Assert.Single(file.AnimationContainers);
        AssertPointerPair(container.Skeletons, Fixture.Skeleton, null);
        AssertPointerPair(container.Animations, Fixture.Spline, null);
        AssertPointerPair(container.Bindings, Fixture.Binding, null);
        AssertPointerPair(container.Attachments, Fixture.Opaque, null);
        AssertPointerPair(container.Skins, null, Fixture.Opaque);
        Assert.Contains(file.Objects, item => item.ClassName == "hkSyntheticOpaque" &&
            item.Address == new Havok2010Address(1, Fixture.Opaque));
    }

    /// <summary>Pins every spline field and distinct nested annotation records without interpreting compressed bytes.</summary>
    [Fact]
    public void PreservesSplineFieldsAndNestedAnnotationStrides()
    {
        var animation = Assert.Single(Read(Fixture.Create()).SplineAnimations);
        Assert.Equal(5, animation.AnimationType);
        Assert.Equal(1.75f, animation.Duration);
        Assert.Equal(2, animation.TransformTrackCount);
        Assert.Equal(3, animation.FloatTrackCount);
        Assert.Equal(new Havok2010Address(1, Fixture.Opaque), animation.ExtractedMotion);
        Assert.Equal(11, animation.FrameCount);
        Assert.Equal(2, animation.BlockCount);
        Assert.Equal(7, animation.MaxFramesPerBlock);
        Assert.Equal(13, animation.MaskAndQuantizationSize);
        Assert.Equal(0.75f, animation.BlockDuration);
        Assert.Equal(1.3333334f, animation.BlockInverseDuration);
        Assert.Equal(0.125f, animation.FrameDuration);
        AssertOffsets(animation.BlockOffsets, 17, 29);
        AssertOffsets(animation.FloatBlockOffsets, 36, 52);
        AssertOffsets(animation.TransformOffsets, 55, 75);
        AssertOffsets(animation.FloatOffsets, 74, 98);
        Assert.Equal(24, animation.Data.Length);
        for (var index = 0; index < animation.Data.Length; index++)
        {
            Assert.Equal((byte)(128 + index), animation.Data[index]);
        }
        Assert.Equal(0x1020304, animation.Endian);
        Assert.Equal(2, animation.AnnotationTracks.Length);
        var first = animation.AnnotationTracks[0];
        var second = animation.AnnotationTracks[1];
        Assert.Equal("track-a", first.Name);
        Assert.Equal("track-b", second.Name);
        Assert.Equal(2, first.Annotations.Length);
        Assert.Equal(0.25f, first.Annotations[0].Time);
        Assert.Equal("event-a", first.Annotations[0].Text);
        Assert.Equal(0.75f, first.Annotations[1].Time);
        Assert.Equal("event-b", first.Annotations[1].Text);
        var last = Assert.Single(second.Annotations);
        Assert.Equal(1.25f, last.Time);
        Assert.Equal("event-c", last.Text);
    }

    /// <summary>Pins signed binding maps, 16-byte bones/local frames and every unchanged 48-byte transform lane.</summary>
    [Fact]
    public void PreservesBindingAndAllNestedSkeletonFields()
    {
        var file = Read(Fixture.Create());
        var binding = Assert.Single(file.AnimationBindings);
        Assert.Equal("rig-x64", binding.OriginalSkeletonName);
        Assert.Equal(new Havok2010Address(1, Fixture.Spline), binding.Animation);
        Assert.Equal(2, binding.TransformTrackToBoneIndices.Length);
        Assert.Equal((short)-1, binding.TransformTrackToBoneIndices[0]);
        Assert.Equal((short)37, binding.TransformTrackToBoneIndices[1]);
        Assert.Equal(3, binding.FloatTrackToFloatSlotIndices.Length);
        Assert.Equal((short)-7, binding.FloatTrackToFloatSlotIndices[0]);
        Assert.Equal((short)1, binding.FloatTrackToFloatSlotIndices[1]);
        Assert.Equal((short)99, binding.FloatTrackToFloatSlotIndices[2]);
        Assert.Equal((sbyte)-2, binding.BlendHint);
        var skeleton = Assert.Single(file.Skeletons);
        Assert.Equal("rig-x64", skeleton.Name);
        Assert.Equal(3, skeleton.ParentIndices.Length);
        Assert.Equal((short)-1, skeleton.ParentIndices[0]);
        Assert.Equal((short)0, skeleton.ParentIndices[1]);
        Assert.Equal((short)1, skeleton.ParentIndices[2]);
        Assert.Equal(3, skeleton.Bones.Length);
        Assert.Equal(new Havok2010Bone("root-bone", true), skeleton.Bones[0]);
        Assert.Equal(new Havok2010Bone("child-bone", false), skeleton.Bones[1]);
        Assert.Equal(new Havok2010Bone("tip-bone", true), skeleton.Bones[2]);
        Assert.Equal(3, skeleton.ReferencePose.Length);
        for (var index = 0; index < skeleton.ReferencePose.Length; index++)
        {
            var first = 101 + index * 12;
            var pose = skeleton.ReferencePose[index];
            Assert.Equal(new Vector3(first, first + 1, first + 2), pose.Translation);
            Assert.Equal((float)(first + 3), pose.TranslationW);
            Assert.Equal(new Quaternion(first + 4, first + 5, first + 6, first + 7), pose.Rotation);
            Assert.Equal(new Vector3(first + 8, first + 9, first + 10), pose.Scale);
            Assert.Equal((float)(first + 11), pose.ScaleW);
        }
        Assert.Equal(3, skeleton.ReferenceFloats.Length);
        Assert.Equal(-2.5f, skeleton.ReferenceFloats[0]);
        Assert.Equal(3.25f, skeleton.ReferenceFloats[1]);
        Assert.Equal(8.5f, skeleton.ReferenceFloats[2]);
        Assert.Equal(3, skeleton.FloatSlots.Length);
        Assert.Equal("slot-a", skeleton.FloatSlots[0]);
        Assert.Null(skeleton.FloatSlots[1]);
        Assert.Equal("slot-c", skeleton.FloatSlots[2]);
        Assert.Equal(2, skeleton.LocalFrames.Length);
        Assert.Equal(new Havok2010Address(1, Fixture.Opaque), skeleton.LocalFrames[0].LocalFrame);
        Assert.Equal(70000, skeleton.LocalFrames[0].BoneIndex);
        Assert.Null(skeleton.LocalFrames[1].LocalFrame);
        Assert.Equal(-3, skeleton.LocalFrames[1].BoneIndex);
    }

    /// <summary>Rejects nonzero upper pointer bits where the low half alone would falsely appear null.</summary>
    /// <param name="field">A section-relative field that has no relocation and is ordinarily null.</param>
    [Theory]
    [InlineData(Fixture.Variants + 24 + 16)]
    [InlineData(Fixture.ContainerPointers + 16 + 8)]
    [InlineData(Fixture.FloatSlots + 8)]
    [InlineData(Fixture.LocalFrames + 16)]
    public void RejectsUnresolvedPointersWhoseOnlyNonzeroBitsAreInTheUpperHalf(int field)
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, fixture.DataStart + field + 4, 1);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Both 32-bit relocation record forms must address a complete 8-byte serialized pointer.</summary>
    /// <param name="global">Whether to corrupt the global rather than local relocation source.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectsFixupSourceWithOnlyFourPayloadBytesRemaining(bool global)
    {
        var fixture = Fixture.Create();
        // Move an optional object pointer, so accepting a four-byte extent cannot fail later
        // merely because the original field lost a required nonempty-array relocation.
        var record = global ? fixture.GlobalStart : fixture.LocalFixupFor(Fixture.Spline + 32);
        Put(fixture.Bytes, record, (uint)(fixture.DataLength - 4));
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Uses count/capacity at bytes 8/12 and refuses negative counts, undersized capacity and target overflow.</summary>
    /// <param name="count">Malformed signed count.</param>
    /// <param name="capacity">Independent raw capacity and flag word.</param>
    [Theory]
    [InlineData(-1, 2u)]
    [InlineData(3, 2u)]
    [InlineData(0x3fffffff, 0x3fffffffu)]
    public void RejectsInvalidArrayCountCapacityOrExtent(int count, uint capacity)
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, fixture.DataStart + Fixture.Spline + 88 + 8, unchecked((uint)count));
        Put(fixture.Bytes, fixture.DataStart + Fixture.Spline + 88 + 12, capacity);
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>A one-element object-pointer array still requires eight target bytes, even for a null element.</summary>
    [Fact]
    public void RejectsPointerArrayElementWithOnlyFourPayloadBytesRemaining()
    {
        var fixture = Fixture.Create();
        var field = Fixture.Container + 16;
        Put(fixture.Bytes, fixture.DataStart + field + 8, 1);
        Put(fixture.Bytes, fixture.LocalFixupFor(field) + 4, (uint)(fixture.DataLength - 4));
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>A validly relocated spare field cannot substitute for a nonempty array's missing relocation.</summary>
    [Fact]
    public void RejectsNonemptyArrayWithoutItsOwnFixup()
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, fixture.LocalFixupFor(Fixture.Binding + 32), (uint)(fixture.DataLength - 8));
        Assert.Throws<InvalidDataException>(() => Read(fixture));
    }

    /// <summary>Unknown behavior classes retain only their original identity, equally with other uninterpreted objects.</summary>
    /// <param name="className">A behavior class outside the explicitly supported structural set.</param>
    /// <param name="signature">The original signature retained without inferring a decoded layout.</param>
    [Theory]
    [InlineData("hkbSyntheticUnsupported", 0x13a39ba7u)]
    [InlineData("BSSyntheticUnsupported", 0xf33d3eeau)]
    public void RetainsUnknownBehaviorIdentitiesWithoutDecodingTheirFields(string className, uint signature)
    {
        var fixture = Fixture.Create(opaqueClass: className, opaqueSignature: signature);
        var file = Read(fixture);
        Assert.Contains(file.Objects, item => item.ClassName == className && item.Signature == signature &&
            item.Address == new Havok2010Address(1, Fixture.Opaque));
        Assert.Empty(file.Projects);
        Assert.Empty(file.BoneSwitchGenerators);
        Assert.Empty(file.BehaviorGraphs);
    }

    /// <summary>Known animation classes retain signature validation independently of pointer width.</summary>
    [Fact]
    public void RejectsChangedKnownClassSignature()
    {
        var fixture = Fixture.Create();
        Put(fixture.Bytes, fixture.BindingSignature, 1);
        Assert.Throws<NotSupportedException>(() => Read(fixture));
    }

    /// <summary>Changing only an x86 header to a recognized x64 layout does not make its payload valid.</summary>
    [Fact]
    public void RejectsX86PayloadWithAnX64Header()
    {
        var fixture = Havok2010PackfileFixture.Create();
        fixture.Bytes[16] = 8;
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.Read(
            fixture.Bytes, TestContext.Current.CancellationToken));
    }

    /// <summary>Successful decoding owns both original bytes and compressed animation storage.</summary>
    [Fact]
    public void ReturnedStorageDoesNotAliasTheCaller()
    {
        var fixture = Fixture.Create();
        var decoded = Read(fixture);
        fixture.Bytes.AsSpan().Clear();
        Assert.Equal((byte)0x57, decoded.SourceBytes[0]);
        Assert.Equal((byte)151, Assert.Single(decoded.SplineAnimations).Data[23]);
        Assert.Equal("event-c", decoded.SplineAnimations[0].AnnotationTracks[1].Annotations[0].Text);
    }

    /// <summary>Small aliases preserve every entry; encoded-valid excessive nested expansion still hits the shared budget.</summary>
    [Fact]
    public void AliasedAnnotationsRetainTheExistingDecodedStorageBudget()
    {
        var bounded = Read(Fixture.Create(aliasedTracks: 2, annotationsPerTrack: 2));
        var tracks = Assert.Single(bounded.SplineAnimations).AnnotationTracks;
        Assert.Equal(2, tracks.Length);
        foreach (var track in tracks)
        {
            Assert.Null(track.Name);
            Assert.Equal(2, track.Annotations.Length);
            foreach (var annotation in track.Annotations)
            {
                Assert.Equal(0, annotation.Time);
                Assert.Null(annotation.Text);
            }
        }
        var excessive = Fixture.Create(aliasedTracks: 64, annotationsPerTrack: 4096);
        Assert.InRange(excessive.Bytes.Length, 1, 80 * 1024);
        var error = Assert.Throws<InvalidDataException>(() => Read(excessive));
        Assert.Contains("decoded", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("budget", error.Message, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Cancellation remains observable before malformed-profile admission or input copying.</summary>
    [Fact]
    public void CancellationPrecedesX64InputCopyAndParsing()
    {
        var fixture = Fixture.Create();
        fixture.Bytes[0] = 0;
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancellation.Cancel();
        var error = Assert.Throws<OperationCanceledException>(() =>
            Havok2010PackfileReader.Read(fixture.Bytes, cancellation.Token));
        Assert.Equal(cancellation.Token, error.CancellationToken);
    }

    /// <summary>Reads with the test lifetime without granting any native or corpus execution.</summary>
    /// <param name="fixture">Independent source bytes to decode.</param>
    /// <returns>The reader's owned structural result.</returns>
    private static Havok2010Packfile Read(Fixture fixture) =>
        Havok2010PackfileReader.Read(fixture.Bytes, TestContext.Current.CancellationToken);

    /// <summary>Checks exact pointer order and nulls independently of the fixture writer.</summary>
    /// <param name="values">Decoded two-element pointer array.</param>
    /// <param name="first">Expected first section-one offset, or null.</param>
    /// <param name="second">Expected second section-one offset, or null.</param>
    private static void AssertPointerPair(System.Collections.Immutable.ImmutableArray<Havok2010Address?> values,
        int? first, int? second)
    {
        Assert.Equal(2, values.Length);
        Assert.Equal(first is { } a ? new Havok2010Address(1, a) : (Havok2010Address?)null, values[0]);
        Assert.Equal(second is { } b ? new Havok2010Address(1, b) : (Havok2010Address?)null, values[1]);
    }

    /// <summary>Checks both entries so adjacent spline array offsets cannot accidentally share an expected value.</summary>
    /// <param name="values">Decoded pair of unchanged unsigned offsets.</param>
    /// <param name="first">Expected first offset.</param>
    /// <param name="second">Expected second offset.</param>
    private static void AssertOffsets(System.Collections.Immutable.ImmutableArray<uint> values, uint first, uint second)
    {
        Assert.Equal(2, values.Length);
        Assert.Equal(first, values[0]);
        Assert.Equal(second, values[1]);
    }

    /// <summary>Mutates one explicit serialized field without a reader-derived offset.</summary>
    /// <param name="bytes">Fixture storage to corrupt.</param>
    /// <param name="offset">Absolute field position.</param>
    /// <param name="value">Raw replacement bits.</param>
    private static void Put(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);
}
