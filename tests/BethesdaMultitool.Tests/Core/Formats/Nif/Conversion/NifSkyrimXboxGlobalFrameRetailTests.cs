// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Geometry;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class NifSkyrimXboxGlobalFrameRetailTests
{
    private const string Xbox = "Builds/The Elder Scrolls V - Skyrim (2011-9-27, X360 - Final)/extracted/Data";
    private const string Pc = "Builds/The Elder Scrolls V - Skyrim (2011-10-6, Steam Disc - Final)/Game/Data";

    [Theory]
    [InlineData("meshes/actors/character/facegendata/facegeom/skyrim.esm/000551b1.nif", "HairMaleNord16", 1071, 705)]
    [InlineData("meshes/actors/character/character assets/childhead.nif", "ChildHead", 1211, 1211)]
    public void OmitsGlobalFrameWhoseRawBitangentsDisagreeWithPcTwin(string member, string shape, int vertices, int badRows)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var reference = ReadShape(ReadMember(Pc, member), shape);
        // The array the file stores second, which runs along U: the reader hands it over as the tangents.
        var pcBitangents = Assert.IsType<float[]>(reference.Tangents);
        Assert.Equal(vertices * 3, pcBitangents.Length);
        var xbox = ReadMember(Xbox, member);
        var source = Assert.IsType<NifInfo>(NifParser.Parse(xbox));
        var (_, geometry) = FindShape(xbox, source, shape);
        var packedId = NifSceneGraphBlockReader.ParseGeometryAdditionalDataRef(xbox, source.Blocks[geometry],
            source.BsVersion, source.BinaryVersion, true);
        var block = source.Blocks[packedId];
        var packed = xbox.AsSpan(block.DataOffset, block.Size);
        var stride = checked((int)BinaryPrimitives.ReadUInt32BigEndian(packed[^4..]));
        Assert.Equal(vertices, (int)BinaryPrimitives.ReadUInt16BigEndian(packed));
        var rows = packed.Slice(packed.Length - 8 - vertices * stride, vertices * stride);
        var disagreements = 0;
        for (var v = 0; v < vertices; v++)
        {
            var row = rows.Slice(v * stride, stride);
            var x = 2 * (float)BitConverter.UInt16BitsToHalf(BinaryPrimitives.ReadUInt16BigEndian(row[6..])) - 1;
            var y = row[20] / 127.5f - 1;
            var z = row[^4] / 127.5f - 1;
            if (Math.Abs(x - pcBitangents[3 * v]) > .02f ||
                Math.Abs(y - pcBitangents[3 * v + 1]) > .02f || Math.Abs(z - pcBitangents[3 * v + 2]) > .02f)
            {
                disagreements++;
            }
        }
        Assert.Equal(badRows, disagreements);

        var conversion = NifConverter.Convert(xbox);
        Assert.True(conversion.Success, conversion.ErrorMessage);
        Assert.True(conversion.IsPartial);
        Assert.Contains($"block {packedId}: tangent frame omitted", conversion.Notes, StringComparison.Ordinal);
        var actual = ReadShape(Assert.IsType<byte[]>(conversion.OutputData), shape);
        Assert.Null(actual.Tangents);
        Assert.Null(actual.Bitangents);
        Assert.Equal(reference.VertexCount, actual.VertexCount);
        Assert.Equal(reference.TriangleCount, actual.TriangleCount);
        var normals = Assert.IsType<float[]>(actual.Normals);
        var pcNormals = Assert.IsType<float[]>(reference.Normals);
        Assert.Equal(pcNormals.Length, normals.Length);
        for (var i = 0; i < normals.Length; i++)
        {
            Assert.InRange(Math.Abs(normals[i] - pcNormals[i]), 0f, .004f);
        }
    }

    private static byte[] ReadMember(string folder, string member)
    {
        var root = RealAssetPaths.SampleDirectory(folder);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage(folder));
        using var files = GameFileSystem.OpenDataFolder(root!);
        return Assert.IsType<byte[]>(files.TryReadAllBytes(member));
    }

    private static (int Shape, int Geometry) FindShape(byte[] bytes, NifInfo info, string name)
    {
        var shape = Assert.Single(info.Blocks, b => b.TypeName == "NiTriShape" &&
            NifObjectBlockReader.ReadBlockName(bytes, b, info) == name);
        var geometry = NifSceneGraphBlockReader.ParseShapeDataRef(bytes, shape, info.BsVersion, info.BinaryVersion,
            info.IsBigEndian);
        return (shape.Index, geometry);
    }

    private static RenderableSubmesh ReadShape(byte[] bytes, string name)
    {
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var (shape, geometry) = FindShape(bytes, info, name);
        return Assert.IsType<RenderableSubmesh>(NifSubmeshExtractor.ExtractSubmesh(bytes, info, shape, geometry, new()));
    }
}
