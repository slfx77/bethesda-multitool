// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

/// <summary>The original Skyrim Xbox GPU layout and its ordinary native conversion.</summary>
public sealed class NifSkyrimXboxPackedSkinTests
{
    /// <summary>The three byte frames have separate semantics from the palette and biased half component.</summary>
    [Fact]
    public void ReadsPartitionLocalPaletteAndSplitFrame()
    {
        var packed = NifSkyrimXboxPackedSkin.Read(OneVertex());
        Assert.Equal(new[] { -2.041015625f, 39.625f, 156.625f }, packed.Positions);
        Assert.Equal(new byte[] { 28, 23, 0, 0 }, packed.BoneIndices);
        Assert.Equal([.86181640625f, .1380615234375f, 0, 0], packed.BoneWeights);
        Assert.Equal(new[] { .7705078125f, .3896484375f }, packed.UVs);
        Assert.Equal(new[] { Signed(0x4B), Signed(0xCB), Signed(0xD8) }, packed.Normals);
        Assert.Equal(new[] { Signed(0x0F), Signed(0x77), Signed(0x45) }, packed.Tangents);
        Assert.Equal(new[] { -.2236328125f, Signed(0x19), Signed(0xC6) }, packed.Bitangents);
        Assert.Null(packed.VertexColors);
    }

    /// <summary>A mismatched channel, unreachable data table, or payload overrun must fail before reading vertices.</summary>
    [Theory]
    [InlineData(6 + 3 * 25 + 23)]
    [InlineData(156 + 20)]
    [InlineData(156 + 8)]
    public void RejectsUnknownOrOutOfBoundsLayout(int changedOffset)
    {
        var bytes = OneVertex();
        bytes[changedOffset] ^= 1;
        Assert.Throws<InvalidDataException>(() => NifSkyrimXboxPackedSkin.Read(bytes));
    }

    /// <summary>Rebuilds both shapes, the two-part body map, topology and the two independently pinned native influences.</summary>
    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void ConvertsXboxBearIntoTwoDrawableSkinnedParts()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string source = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
        var root = RealAssetPaths.SampleDirectory(source);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(source));
        using var files = GameFileSystem.OpenDataFolder(root!);
        var bytes = Assert.IsType<byte[]>(files.TryReadAllBytes("meshes/actors/bear/character assets/bear.nif"));
        Assert.Equal("76d27485d379597178b1cba1c63d15ad313af7dca785f6d7adc07d6fe759218f",
            Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var converted = NifConverter.Convert(bytes);
        Assert.True(converted.Success, converted.ErrorMessage);
        var output = Assert.IsType<byte[]>(converted.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(output));
        var scene = NifExportExtractor.Extract(output, info);
        Assert.Equal(2, scene.MeshParts.Count);
        var teeth = Assert.Single(scene.MeshParts, part => part.Submesh.VertexCount == 50);
        Assert.Equal(64, teeth.Submesh.TriangleCount);
        Assert.NotNull(teeth.Skin);
        var body = Assert.Single(scene.MeshParts, part => part.Submesh.VertexCount == 3734);
        Assert.Equal(5640, body.Submesh.TriangleCount);
        var skin = Assert.IsType<NifExportExtractor.ExtractedSkinBinding>(body.Skin);
        Assert.Equal(3734, skin.PerVertexInfluences.Length);
        Assert.All(skin.PerVertexInfluences, influences => Assert.NotEmpty(influences));
        Assert.Equal(65, Assert.Single(skin.PerVertexInfluences[105]).BoneIdx);
        Assert.Equal(46, Assert.Single(skin.PerVertexInfluences[0]).BoneIdx);
        Assert.Contains(skin.PerVertexInfluences[2575], influence =>
            influence.BoneIdx == 30 && MathF.Abs(influence.Weight - .8618164f) < .0001f);
    }

    /// <summary>One file can carry a matched skin, an unskinned lookalike, and a different GPU layout.</summary>
    [Fact]
    public void SelectsOnlyPackedBlocksWithMatchingChannelsAndSkinOwner()
    {
        var info = new NifInfo { BinaryVersion = NifVersions.Gamebryo202007, BsVersion = 83, UserVersion = 12, IsBigEndian = true };
        var bytes = new List<byte>();
        void Add(string type, byte[] block)
        {
            info.Blocks.Add(new BlockInfo { Index = info.Blocks.Count, TypeName = type, DataOffset = bytes.Count, Size = block.Length });
            bytes.AddRange(block);
        }
        for (var i = 0; i < 3; i++)
        {
            var shape = new byte[80];
            BinaryPrimitives.WriteInt32BigEndian(shape.AsSpan(72), 3 + i);
            BinaryPrimitives.WriteInt32BigEndian(shape.AsSpan(76), i == 1 ? -1 : 6);
            Add("NiTriShape", shape);
        }
        for (var i = 0; i < 3; i++)
        {
            var data = new byte[48];
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), 1);
            BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(35), 9 + i);
            Add("NiTriShapeData", data);
        }
        var skin = new byte[20];
        BinaryPrimitives.WriteInt32BigEndian(skin, 7);
        BinaryPrimitives.WriteInt32BigEndian(skin.AsSpan(4), 8);
        Add("NiSkinInstance", skin);
        Add("NiSkinData", []);
        Add("NiSkinPartition", []);
        Add("BSPackedAdditionalGeometryData", OneVertex());
        Add("BSPackedAdditionalGeometryData", OneVertex());
        var otherLayout = OneVertex();
        BinaryPrimitives.WriteUInt32BigEndian(otherLayout.AsSpan(6 + 3 * 25 + 20), 19);
        Add("BSPackedAdditionalGeometryData", otherLayout);
        info.BlockCount = info.Blocks.Count;
        var state = new NifConversionState();
        new NifDiscovery(state).FindAndExtractPackedGeometry([.. bytes], info, NifPackedPlatform.X360);
        Assert.True(state.PackedGeometryByBlock[9].IsSkyrimXboxPackedSkin);
        Assert.False(state.PackedGeometryByBlock[10].IsSkyrimXboxPackedSkin);
        Assert.False(state.PackedGeometryByBlock[11].IsSkyrimXboxPackedSkin);
        Assert.Equal(8, Assert.Single(state.GeometryToSkinPartition).Value);
        Assert.Equal(9, Assert.Single(state.SkyrimXboxGeometryToPacked).Value);
    }

    private static float Signed(byte value) => value / 127.5f - 1f;

    private static byte[] OneVertex()
    {
        const int header = 156;
        var bytes = new byte[header + 21 + 32 + 8];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, 1);
        void Word(int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at), value);
        Word(2, 6);
        (uint Type, uint Size, uint Offset)[] channels =
            [(16, 8, 0), (16, 8, 8), (28, 4, 16), (28, 4, 20), (14, 4, 24), (28, 4, 28)];
        for (var i = 0; i < channels.Length; i++)
        {
            var start = 6 + i * 25;
            var channel = channels[i];
            Word(start, channel.Type);
            Word(start + 4, channel.Size);
            Word(start + 8, channel.Size);
            Word(start + 12, 32);
            Word(start + 20, channel.Offset);
            bytes[start + 24] = 2;
        }
        Word(header, 1);
        bytes[header + 4] = 1;
        Word(header + 5, 32);
        Word(header + 9, 1);
        Convert.FromHexString("C01550F458E536363AE5306B000000000000171C194BCBD83A2A363CC60F7745")
            .CopyTo(bytes, header + 21);
        Word(bytes.Length - 4, 32);
        return bytes;
    }
}
