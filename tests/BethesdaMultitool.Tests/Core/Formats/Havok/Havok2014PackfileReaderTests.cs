// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>
///     Fallout 4's Havok 2014.1 packfiles: a longer header ending in a predicate array, 64-byte section headers, and the
///     animation classes at the signatures and sizes Fallout4.pdb declares. The file is written here field by field,
///     never from the reader's own offsets.
/// </summary>
public sealed class Havok2014PackfileReaderTests
{
    private const int Root = 0, Container = 16, Binding = 112, Skeleton = 208, Frame = 352, Variants = 448;
    private const int ContainerPointers = 480, Tracks = 504, Partitions = 508, Parents = 512, Bones = 528;
    private const int Pose = 560, Samples = 656, Strings = 704, Spline = 752, DataLength = 928;

    /// <summary>Reads the container, the skeleton, the binding with its partitions and the reference frame.</summary>
    [Fact]
    public void ReadsTheAnimationObjectsOfA2014File()
    {
        var file = Havok2010PackfileReader.Read2014(Build(0), TestContext.Current.CancellationToken);
        var container = Assert.Single(file.AnimationContainers);
        Assert.Equal(new Havok2010Address(2, Skeleton), Assert.Single(container.Skeletons));
        Assert.Equal(new Havok2010Address(2, Binding), Assert.Single(container.Bindings));
        Assert.Equal(new Havok2010Address(2, Spline), Assert.Single(container.Animations));
        var spline = Assert.Single(file.SplineAnimations);
        // 2014 numbers the spline kind 3; the reader keeps 2010's number, 5, which the decoder checks.
        Assert.Equal(5, spline.AnimationType);
        Assert.Equal(2, spline.TransformTrackCount);
        Assert.Equal(new Havok2010Address(2, Frame), spline.ExtractedMotion);
        var skeleton = Assert.Single(file.Skeletons);
        Assert.Equal("Root", skeleton.Name);
        Assert.Equal(["Root", "Pelvis"], skeleton.Bones.Select(static bone => bone.Name).ToArray());
        Assert.Equal([(short)-1, (short)0], skeleton.ParentIndices.ToArray());
        Assert.Equal(68.5f, skeleton.ReferencePose[1].Translation.Z);
        Assert.Equal(Quaternion.Identity, skeleton.ReferencePose[0].Rotation);
        var binding = Assert.Single(file.AnimationBindings);
        Assert.Equal("Root", binding.OriginalSkeletonName);
        Assert.Equal(new Havok2010Address(2, Spline), binding.Animation);
        Assert.Equal([(short)0, (short)1], binding.TransformTrackToBoneIndices.ToArray());
        Assert.Empty(binding.FloatTrackToFloatSlotIndices);
        // 2014 puts the partition indices before the blend hint, which is the byte after them.
        Assert.Equal(1, binding.BlendHint);
        var frame = Assert.Single(file.ReferenceFrames);
        Assert.Equal(new Vector4(0, 0, 1, 0), frame.Up);
        Assert.Equal(new Vector4(1, 0, 0, 0), frame.Forward);
        Assert.Equal(2.5f, frame.Duration);
        Assert.Equal(3, frame.Samples.Length);
        Assert.True(frame.StaysStill);
    }

    /// <summary>A reference frame that leaves the origin moves the clip, so it does not count as still.</summary>
    [Fact]
    public void AReferenceFrameThatLeavesTheOriginDoesNotStayStill() =>
        Assert.False(Assert.Single(Havok2010PackfileReader.Read2014(Build(0.01f),
            TestContext.Current.CancellationToken).ReferenceFrames).StaysStill);

    /// <summary>Each reader admits only its own release, and a 2014 animation of another kind is refused.</summary>
    [Fact]
    public void EachReaderRefusesTheOtherRelease()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read(Build(0), token));
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.Read2014(Build(0, splineType: 5), token));
        Assert.Throws<NotSupportedException>(() =>
            Havok2010PackfileReader.Read2014(Havok2010X64PackfileFixture.Create().Bytes, token));
    }

    /// <summary>Writes the class names, an empty types section and the data, the frame's middle sample moved by drift.</summary>
    private static byte[] Build(float drift, int splineType = 3)
    {
        (string Name, uint Signature)[] classes =
        [
            ("hkRootLevelContainer", 0x2772c11e), ("hkaAnimationContainer", 0x26859f4c),
            ("hkaAnimationBinding", 0x0faf9150), ("hkaSkeleton", 0xfec1cedb),
            ("hkaDefaultAnimatedReferenceFrame", 0x60f8e0b8), ("hkaSplineCompressedAnimation", 0x8c3b5f7e)
        ];
        int[] objects = [Root, Container, Binding, Skeleton, Frame, Spline];
        var names = new byte[256];
        var nameOffsets = new Dictionary<string, int>();
        var cursor = 0;
        foreach (var (name, signature) in classes)
        {
            Put(names, cursor, signature);
            names[cursor + 4] = 9;
            nameOffsets.Add(name, cursor + 5);
            cursor += 5 + Encoding.ASCII.GetBytes(name + "\0", names.AsSpan(cursor + 5));
        }
        var namesLength = (cursor + 15) & ~15;

        var data = new byte[DataLength];
        var local = new List<(int Source, int Target)>();
        Array(data, local, Root, Variants, 1);
        local.Add((Variants, Strings + 12));
        local.Add((Variants + 16, Container));
        Array(data, local, Container + 16, ContainerPointers, 1);
        Array(data, local, Container + 48, ContainerPointers + 8, 1);
        Array(data, local, Container + 32, ContainerPointers + 16, 1);
        local.Add((ContainerPointers, Skeleton));
        local.Add((ContainerPointers + 8, Binding));
        local.Add((ContainerPointers + 16, Spline));

        Put(data, Spline + 16, (uint)splineType);
        Float(data, Spline + 20, 2.5f);
        Put(data, Spline + 24, 2);
        local.Add((Spline + 32, Frame));

        local.Add((Binding + 16, Strings));
        local.Add((Binding + 24, Spline));
        Array(data, local, Binding + 32, Tracks, 2);
        Short(data, Tracks + 2, 1);
        Array(data, local, Binding + 64, Partitions, 1);
        Short(data, Partitions, 7);
        data[Binding + 80] = 1;

        local.Add((Skeleton + 16, Strings));
        Array(data, local, Skeleton + 24, Parents, 2);
        Short(data, Parents, -1);
        Array(data, local, Skeleton + 40, Bones, 2);
        local.Add((Bones, Strings));
        local.Add((Bones + 16, Strings + 5));
        data[Bones + 24] = 1;
        Array(data, local, Skeleton + 56, Pose, 2);
        for (var bone = 0; bone < 2; bone++)
        {
            Float(data, Pose + bone * 48 + 28, 1);
            for (var lane = 0; lane < 4; lane++)
            {
                Float(data, Pose + bone * 48 + 32 + lane * 4, 1);
            }
        }
        Float(data, Pose + 48 + 8, 68.5f);

        Float(data, Frame + 40, 1);
        Float(data, Frame + 48, 1);
        Float(data, Frame + 64, 2.5f);
        Array(data, local, Frame + 72, Samples, 3);
        Float(data, Samples + 16, drift);
        Float(data, Samples + 32 + 12, -5e-5f);
        Encoding.ASCII.GetBytes("Root\0Pelvis\0Merged Animation Container\0", data.AsSpan(Strings));

        const int classStart = 80 + 3 * 64;
        var dataStart = classStart + namesLength;
        var globalStart = DataLength + local.Count * 8;
        var virtualStart = globalStart + 12 + 4;
        var end = virtualStart + objects.Length * 12 + 4;
        var bytes = new byte[dataStart + end];
        Put(bytes, 0, 0x57e0e057);
        Put(bytes, 4, 0x10c0c010);
        Put(bytes, 12, 11);
        bytes[16] = 8;
        bytes[17] = 1;
        bytes[19] = 1;
        Put(bytes, 20, 3);
        Put(bytes, 24, 2);
        Put(bytes, 36, (uint)nameOffsets["hkRootLevelContainer"]);
        Encoding.ASCII.GetBytes("hk_2014.1.0-r1\0", bytes.AsSpan(40));
        Short(bytes, 62, 16);
        Section(bytes, 0, "__classnames__", classStart, namesLength, namesLength, namesLength, namesLength);
        Section(bytes, 1, "__types__", dataStart, 0, 0, 0, 0);
        Section(bytes, 2, "__data__", dataStart, DataLength, globalStart, virtualStart, end);
        names.AsSpan(0, namesLength).CopyTo(bytes.AsSpan(classStart));
        data.CopyTo(bytes, dataStart);
        var at = dataStart + DataLength;
        foreach (var (source, target) in local)
        {
            Put(bytes, at, (uint)source);
            Put(bytes, at + 4, (uint)target);
            at += 8;
        }
        Put(bytes, at, Variants + 8);
        Put(bytes, at + 8, (uint)nameOffsets["hkaAnimationContainer"]);
        bytes.AsSpan(at + 12, 4).Fill(0xff);
        at += 16;
        for (var index = 0; index < objects.Length; index++)
        {
            Put(bytes, at, (uint)objects[index]);
            Put(bytes, at + 8, (uint)nameOffsets[classes[index].Name]);
            at += 12;
        }
        bytes.AsSpan(at, 4).Fill(0xff);
        return bytes;
    }

    /// <summary>Writes an hkArray: an eight-byte pointer with its local fixup, then the count and the capacity.</summary>
    private static void Array(byte[] data, List<(int Source, int Target)> local, int field, int target, int count)
    {
        Put(data, field + 8, (uint)count);
        Put(data, field + 12, (uint)count | 0x80000000);
        local.Add((field, target));
    }

    /// <summary>Writes a 2014 section header: the tag, seven offsets, then sixteen padding bytes.</summary>
    private static void Section(byte[] bytes, int index, string name, int start, int payload, int globals, int virtuals,
        int end)
    {
        var header = 80 + index * 64;
        Encoding.ASCII.GetBytes(name + "\0", bytes.AsSpan(header, 19));
        bytes[header + 19] = 0xff;
        Put(bytes, header + 20, (uint)start);
        Put(bytes, header + 24, (uint)payload);
        Put(bytes, header + 28, (uint)globals);
        Put(bytes, header + 32, (uint)virtuals);
        Put(bytes, header + 36, (uint)end);
        Put(bytes, header + 40, (uint)end);
        Put(bytes, header + 44, (uint)end);
        bytes.AsSpan(header + 48, 16).Fill(0xff);
    }

    private static void Put(byte[] bytes, int offset, uint value) =>
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset, 4), value);

    private static void Short(byte[] bytes, int offset, short value) =>
        BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(offset, 2), value);

    private static void Float(byte[] bytes, int offset, float value) =>
        Put(bytes, offset, BitConverter.SingleToUInt32Bits(value));
}
