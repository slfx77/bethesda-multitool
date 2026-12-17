// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using BethesdaMultitool.Core.Formats.Havok;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>
///     Fallout 76's Havok 2015.1 tag files: nested sections, types named by packed indices and pinned by hashes, objects
///     in their native layout whose pointer and array fields hold item indices. The file is written here field by
///     field, never from the reader's own offsets: a root container, its one named variant, an animation container and
///     a two-bone skeleton.
/// </summary>
public sealed class Havok2015TagFileTests
{
    private const int Root = 0, Variants = 16, Container = 48, SkeletonPointers = 144, Skeleton = 152;
    private const int Parents = 288, Bones = 296, Pose = 336, Strings = 432;
    private const uint RootHash = 0x96071661, ContainerHash = 0xc4632a19, SkeletonHash = 0x174baeb5;

    private static readonly string[] Texts = ["Merged Animation Container", "hkaAnimationContainer", "Root", "Pelvis"];

    /// <summary>The skeleton reads as the 2014.1 class: name, parents, bones and reference pose; the container points at it.</summary>
    [Fact]
    public void ReadsTheSkeletonOfATagFile()
    {
        var bytes = Build(SkeletonHash, "20150100");
        Assert.True(Havok2015TagFile.Recognizes(bytes));
        var file = Havok2010PackfileReader.ReadModern(bytes, TestContext.Current.CancellationToken);
        var variant = Assert.Single(file.NamedVariants);
        Assert.Equal("Merged Animation Container", variant.Name);
        Assert.Equal("hkaAnimationContainer", variant.ClassName);
        Assert.Equal(new Havok2010Address(0, Container), variant.Object);
        var container = Assert.Single(file.AnimationContainers);
        Assert.Equal(new Havok2010Address(0, Skeleton), Assert.Single(container.Skeletons));
        Assert.Empty(container.Animations);
        var skeleton = Assert.Single(file.Skeletons);
        Assert.Equal("Root", skeleton.Name);
        Assert.Equal(["Root", "Pelvis"], skeleton.Bones.Select(static bone => bone.Name).ToArray());
        Assert.Equal([(short)-1, (short)0], skeleton.ParentIndices.ToArray());
        Assert.Equal(68.5f, skeleton.ReferencePose[1].Translation.Z);
        Assert.Equal(Quaternion.Identity, skeleton.ReferencePose[0].Rotation);
    }

    /// <summary>A class whose hash is not pinned, another SDK version and a section that overruns are each refused.</summary>
    [Fact]
    public void RefusesAnotherDeclarationVersionOrOverrun()
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.ReadTag2015(Build(SkeletonHash ^ 1, "20150100"), token));
        Assert.Throws<NotSupportedException>(() => Havok2010PackfileReader.ReadTag2015(Build(SkeletonHash, "20160100"), token));
        var overrun = Build(SkeletonHash, "20150100");
        BinaryPrimitives.WriteUInt32BigEndian(overrun.AsSpan(8), 0x40000000 | 4096);
        Assert.Throws<InvalidDataException>(() => Havok2010PackfileReader.ReadTag2015(overrun, token));
        Assert.False(Havok2015TagFile.Recognizes(Havok2010X64PackfileFixture.Create().Bytes));
    }

    private static byte[] Build(uint skeletonHash, string version)
    {
        var data = new byte[Strings + Texts.Sum(static text => text.Length + 1)];
        // Items: 0 is null, then the objects (flag 0x10) and the arrays and strings (flag 0x20), by type index.
        List<(uint Kind, int Offset, int Count)> items =
        [
            (0, 0, 0), (0x10000000 | 1, Root, 1), (0x20000000 | 2, Variants, 1), (0x10000000 | 3, Container, 1),
            (0x20000000 | 4, SkeletonPointers, 1), (0x10000000 | 5, Skeleton, 1), (0x20000000 | 6, Parents, 2),
            (0x20000000 | 7, Bones, 2), (0x20000000 | 8, Pose, 2)
        ];
        var text = Strings;
        var textItems = new List<int>();
        foreach (var value in Texts)
        {
            Encoding.ASCII.GetBytes(value, data.AsSpan(text));
            textItems.Add(items.Count);
            items.Add((0x20000000 | 9, text, value.Length + 1));
            text += value.Length + 1;
        }
        List<int> patched = [];
        void Point(int field, int item)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(data.AsSpan(field), (ulong)item);
            patched.Add(field);
        }
        Point(Root, 2);
        Point(Variants, textItems[0]);
        Point(Variants + 8, textItems[1]);
        Point(Variants + 16, 3);
        Point(Container + 16, 4);
        Point(SkeletonPointers, 5);
        Point(Skeleton + 16, textItems[2]);
        Point(Skeleton + 24, 6);
        Point(Skeleton + 40, 7);
        Point(Skeleton + 56, 8);
        Point(Bones, textItems[2]);
        Point(Bones + 16, textItems[3]);
        BinaryPrimitives.WriteInt16LittleEndian(data.AsSpan(Parents), -1);
        for (var bone = 0; bone < 2; bone++)
        {
            var transform = Pose + bone * 48;
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(transform + 8), bone * 68.5f);
            BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(transform + 28), 1);
            for (var axis = 0; axis < 3; axis++)
            {
                BinaryPrimitives.WriteSingleLittleEndian(data.AsSpan(transform + 32 + axis * 4), 1);
            }
        }
        string[] names = ["hkRootLevelContainer", "hkRootLevelContainer::NamedVariant", "hkaAnimationContainer", "hkRefPtr",
            "hkaSkeleton", "hkInt16", "hkaBone", "hkQsTransform", "char", "vLimit"];
        var typeNames = new List<byte> { 0x80, 10 };
        for (var type = 1; type < 10; type++)
        {
            typeNames.Add((byte)(type - 1));
            // hkRefPtr carries a template whose value takes the five-byte form.
            typeNames.AddRange(type == 4 ? [1, 9, 0xe8, 0x7f, 0xff, 0xff, 0xff] : [0]);
        }
        var hashes = new List<byte> { 3 };
        foreach (var (type, hash) in new[] { (1, RootHash), (3, ContainerHash), (5, skeletonHash) })
        {
            hashes.Add((byte)type);
            hashes.AddRange(BitConverter.GetBytes(hash));
        }
        var itemTable = items.SelectMany(static item => BitConverter.GetBytes(item.Kind).Concat(BitConverter.GetBytes(item.Offset))
            .Concat(BitConverter.GetBytes(item.Count))).ToArray();
        var patches = new[] { 1u, (uint)patched.Count }.Concat(patched.Select(static field => (uint)field))
            .SelectMany(BitConverter.GetBytes).ToArray();
        return Node("TAG0",
            Leaf("SDKV", Encoding.ASCII.GetBytes(version)),
            Leaf("DATA", data),
            Node("TYPE", Leaf("TSTR", Encoding.ASCII.GetBytes(string.Join('\0', names) + '\0')), Leaf("TNAM", [.. typeNames]),
                Leaf("THSH", [.. hashes])),
            Node("INDX", Leaf("ITEM", itemTable), Leaf("PTCH", patches)));
    }

    private static byte[] Leaf(string tag, byte[] payload) => Section(tag, 0x40000000, payload);

    private static byte[] Node(string tag, params byte[][] children) => Section(tag, 0, [.. children.SelectMany(static child => child)]);

    private static byte[] Section(string tag, uint flags, byte[] payload)
    {
        var padded = (payload.Length + 3) & ~3;
        var bytes = new byte[8 + padded];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, flags | (uint)bytes.Length);
        Encoding.ASCII.GetBytes(tag, bytes.AsSpan(4));
        payload.CopyTo(bytes, 8);
        return bytes;
    }
}
