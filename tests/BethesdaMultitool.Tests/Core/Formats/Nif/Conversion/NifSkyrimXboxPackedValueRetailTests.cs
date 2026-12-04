// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifSkyrimXboxPackedValueRetailTests
{
    private const string XboxData = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
    private const string PcData = "Builds/The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)/Game/Data";

    [Theory]
    [InlineData("meshes/magic/explosionatronachstormattack.nif", "lightRays:0", 297, false, 891)]
    [InlineData("meshes/effects/fxambblowingfogmenu.nif", "fog01", 670, true, 99)]
    public void EffectKeepsThePcTwinsNanComponents(string member, string shapeName, int count, bool normal,
        int expectedNanComponents)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var result = NifConverter.Convert(ReadMember(XboxData, member));
        Assert.True(result.Success, result.ErrorMessage);
        var converted = ShapeData(Assert.IsType<byte[]>(result.OutputData), shapeName);
        var pc = ShapeData(ReadMember(PcData, member), shapeName);
        Assert.Equal(count, BinaryPrimitives.ReadUInt16LittleEndian(converted[4..]));
        Assert.Equal(count, BinaryPrimitives.ReadUInt16LittleEndian(pc[4..]));
        var start = normal ? 9 + count * 12 + 7 : 9;
        var counted = 0;
        for (var i = 0; i < count * 3; i++)
        {
            var at = start + i * 4;
            var expectedNan = float.IsNaN(BinaryPrimitives.ReadSingleLittleEndian(pc[at..]));
            var actual = BinaryPrimitives.ReadSingleLittleEndian(converted[at..]);
            Assert.Equal(expectedNan, float.IsNaN(actual));
            if (expectedNan)
            {
                counted++;
            }
            else
            {
                Assert.True(float.IsFinite(actual));
            }
        }
        Assert.Equal(expectedNanComponents, counted);
    }

    [Fact]
    public void WhiterunThroneKeepsEveryFiniteUvComponent()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const string member = "meshes/architecture/whiterun/wrclutter/wrthrone01.nif";
        var result = NifConverter.Convert(ReadMember(XboxData, member));
        Assert.True(result.Success, result.ErrorMessage);
        Assert.Contains("3 nonfinite UV component(s) replaced with zero", result.Notes, StringComparison.Ordinal);
        var data = ShapeData(Assert.IsType<byte[]>(result.OutputData), "WRThrone01:0");
        const int count = 3758;
        Assert.Equal(count, BinaryPrimitives.ReadUInt16LittleEndian(data[4..]));
        var afterPositions = 9 + count * 12;
        Assert.Equal(0x1001, BinaryPrimitives.ReadUInt16LittleEndian(data[afterPositions..]));
        Assert.Equal(1, data[afterPositions + 6]);
        var colorFlag = afterPositions + 7 + count * 36 + 16;
        var uvOffset = colorFlag + 1 + (data[colorFlag] != 0 ? count * 16 : 0);
        var uvs = data.Slice(uvOffset, count * 8);
        // Independent Xbox half stream expanded to little-endian float32 with its three bad U values set to zero.
        Assert.Equal("f3debee0cec985e68c301fdb59fbcc763090a0d381c6c695a5adf2e0434900f5",
            Convert.ToHexStringLower(SHA256.HashData(uvs)));
    }

    private static ReadOnlySpan<byte> ShapeData(byte[] bytes, string shapeName)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.False(info.IsBigEndian);
        var shape = Assert.Single(info.Blocks, block => (block.TypeName is "NiTriShape" or "NiTriStrips") &&
            NifObjectBlockReader.ReadBlockName(bytes, block, info) == shapeName);
        var owner = bytes.AsSpan(shape.DataOffset, shape.Size);
        var extraData = BinaryPrimitives.ReadInt32LittleEndian(owner[4..]);
        var refOffset = 72 + extraData * 4;
        var data = info.Blocks[BinaryPrimitives.ReadInt32LittleEndian(owner[refOffset..])];
        Assert.True(data.TypeName is "NiTriShapeData" or "NiTriStripsData");
        return bytes.AsSpan(data.DataOffset, data.Size);
    }

    private static byte[] ReadMember(string folder, string member)
    {
        var root = RealAssetPaths.SampleDirectory(folder);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(folder));
        using var files = GameFileSystem.OpenDataFolder(root!);
        return Assert.IsType<byte[]>(files.TryReadAllBytes(member));
    }
}
