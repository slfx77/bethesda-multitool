// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.GeometryAnalysis;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

public sealed class NifSkyrimXboxGeometryProfilesTests
{
    private static readonly byte[] Rgba = [19, 41, 145, 208];
    private static readonly byte[] Bones = [4, 3, 2, 1];
    private static readonly byte[] Indices = [2, 0, 0, 0, 1, 0];

    // Each row names the original channel table in physical order. Lowercase n/t are byte-frame lanes.
    [Theory]
    [InlineData(0x276, "PncUt")]
    [InlineData(0x274, "PnUt")]
    [InlineData(0x1ee, "PNcUBT")]
    [InlineData(0x1ec, "PNUBT")]
    [InlineData(0x066, "PcU")]
    [InlineData(0x064, "PU")]
    [InlineData(0x06e, "PNcx")]
    [InlineData(0x06c, "PNx")]
    [InlineData(0x677, "PWincUt")]
    [InlineData(0x675, "PWinUt")]
    [InlineData(0x467, "PWicU")]
    [InlineData(0x465, "PWiU")]
    [InlineData(0x5ef, "PWiNcUBT")]
    [InlineData(0x5ed, "PWiNUBT")]
    [InlineData(0x46f, "PWiNcx")]
    [InlineData(0x46d, "PWiNx")]
    public void DecodesEachVerifiedShaderAndChannelTable(int shader, string fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        var block = Payload((uint)shader, fields, 1);
        var skinned = fields.Contains('W');
        var layout = NifSkyrimXboxPackedGeometry.Match(block, skinned);
        Assert.NotNull(layout);
        Assert.Null(NifSkyrimXboxPackedGeometry.Match(block, !skinned));
        var data = layout.Read(block);
        Assert.Equal([1f, -2f, 3f], Assert.IsType<float[]>(data.Positions));
        Assert.Equal(skinned, data.IsSkyrimXboxPackedSkin);
        if (fields.Contains('U'))
        {
            Assert.Equal([.25f, .75f], Assert.IsType<float[]>(data.UVs));
        }
        else
        {
            Assert.Null(data.UVs);
        }
        if (fields.Contains('c'))
        {
            Assert.Equal(Rgba, data.VertexColors);
        }
        else
        {
            Assert.Null(data.VertexColors);
        }
        if (fields.Contains('n'))
        {
            Assert.Equal([1f, -1f, Signed(128)], Assert.IsType<float[]>(data.Normals));
            Assert.Equal([Signed(128), 1f, -1f], Assert.IsType<float[]>(data.Tangents));
            Assert.Equal([.5f, Signed(128), 1f], Assert.IsType<float[]>(data.Bitangents));
        }
        else
        {
            if (fields.Contains('N'))
            {
                Assert.Equal([0f, 0f, 1f], Assert.IsType<float[]>(data.Normals));
            }
            else
            {
                Assert.Null(data.Normals);
            }
            if (fields.Contains('B'))
            {
                Assert.Equal([0f, 1f, 0f], Assert.IsType<float[]>(data.Tangents));
                Assert.Equal([1f, 0f, 0f], Assert.IsType<float[]>(data.Bitangents));
            }
            else
            {
                Assert.Null(data.Tangents);
                Assert.Null(data.Bitangents);
            }
        }
        if (skinned)
        {
            Assert.Equal([.75f, .25f, 0f, 0f], Assert.IsType<float[]>(data.BoneWeights));
            Assert.Equal(Bones, data.BoneIndices);
        }
    }

    [Theory]
    [InlineData("NiTriShape")]
    [InlineData("NiTriStrips")]
    [InlineData("BSLODTriShape")]
    public void ConvertsStaticGeometryAndPreservesTopologyAndMaterialCrc(string shape)
    {
        var converted = NifConverter.Convert(StaticFile(shape));
        Assert.True(converted.Success, converted.ErrorMessage);
        var bytes = Assert.IsType<byte[]>(converted.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.False(info.IsBigEndian);
        Assert.Equal(2, info.BlockCount);
        var block = info.Blocks[1];
        var geometry = bytes.AsSpan(block.DataOffset, block.Size);
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(geometry[9..]));
        Assert.Equal(0x1001, BinaryPrimitives.ReadUInt16LittleEndian(geometry[45..]));
        Assert.Equal(0x12345678u, BinaryPrimitives.ReadUInt32LittleEndian(geometry[47..]));
        Assert.Equal(19 / 255f, BinaryPrimitives.ReadSingleLittleEndian(geometry[177..]));
        Assert.Equal(-1, BinaryPrimitives.ReadInt32LittleEndian(geometry[251..]));
        var tail = geometry[255..];
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(tail));
        var indices = shape == "NiTriStrips" ? tail[7..] : tail[7..^2];
        Assert.Equal(Indices, indices.ToArray());
    }

    [Fact]
    public void RefusesAnOutOfRangeStaticIndexBeforeWriting()
    {
        var result = NifConverter.Convert(StaticFile("NiTriShape", finalIndex: 3));
        Assert.False(result.Success);
        Assert.Contains("static index", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Null(result.OutputData);
    }

    [Fact]
    public void RefusesAPackedFileWithDataPastItsDeclaredRootFooter()
    {
        var source = StaticFile("NiTriShape");
        var result = NifConverter.Convert([.. source, 0]);
        Assert.False(result.Success);
        Assert.Contains("footer", result.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.Null(result.OutputData);
    }

    [Fact]
    public void ReplacesOnlyNonfiniteUvComponentsAndReportsTheCount()
    {
        var payload = Payload(0x276, "PncUt", 3);
        var firstRow = payload.Length - 8 - 3 * 24;
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(firstRow + 16), 0x7e00); // NaN in U
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(firstRow + 24 + 18), 0xfc00); // -infinity in V
        var result = NifConverter.Convert(StaticFile("NiTriShape", payload: payload));
        Assert.True(result.Success, result.ErrorMessage);
        Assert.True(result.IsPartial);
        Assert.Contains("block 2", result.Notes, StringComparison.Ordinal);
        Assert.Contains("2 nonfinite UV component(s) replaced with zero", result.Notes, StringComparison.Ordinal);
        var bytes = Assert.IsType<byte[]>(result.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var data = bytes.AsSpan(info.Blocks[1].DataOffset, info.Blocks[1].Size);
        Assert.Equal(0x1001, BinaryPrimitives.ReadUInt16LittleEndian(data[45..]));
        Assert.Equal(0f, BinaryPrimitives.ReadSingleLittleEndian(data[225..]));
        Assert.Equal(.75f, BinaryPrimitives.ReadSingleLittleEndian(data[229..]));
        Assert.Equal(.25f, BinaryPrimitives.ReadSingleLittleEndian(data[233..]));
        Assert.Equal(0f, BinaryPrimitives.ReadSingleLittleEndian(data[237..]));
        Assert.Equal(.25f, BinaryPrimitives.ReadSingleLittleEndian(data[241..]));
        Assert.Equal(.75f, BinaryPrimitives.ReadSingleLittleEndian(data[245..]));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(data[255..]));
    }

    [Fact]
    public void RetainsNonfiniteComponentsInStaticPositionAndNormalArrays()
    {
        var payload = Payload(0x1ec, "PNUBT", 3);
        var first = payload.Length - 8 - 3 * 36;
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(first), 0x7e00);
        BinaryPrimitives.WriteUInt16BigEndian(payload.AsSpan(first + 8 + 2), 0x7e00);
        var result = NifConverter.Convert(StaticFile("NiTriShape", payload: payload));
        Assert.True(result.Success, result.ErrorMessage);
        var bytes = Assert.IsType<byte[]>(result.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var data = bytes.AsSpan(info.Blocks[1].DataOffset, info.Blocks[1].Size);
        Assert.True(float.IsNaN(BinaryPrimitives.ReadSingleLittleEndian(data[9..])));
        Assert.Equal(-2f, BinaryPrimitives.ReadSingleLittleEndian(data[13..]));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(data[21..]));
        Assert.True(float.IsNaN(BinaryPrimitives.ReadSingleLittleEndian(data[56..])));
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(data[60..]));
    }

    [Theory]
    [InlineData("NiTriStrips", true)]
    [InlineData("NiTriShape", false)]
    public void UsesTheOwnerToResolveUvsInTheWideEffectTemplate(string shape, bool hasUv)
    {
        var payload = Payload(0x1ee, "PNcUBT", 3);
        const int stride = 40;
        var rows = payload.AsSpan(payload.Length - 8 - 3 * stride, 3 * stride);
        for (var offset = 0; offset < rows.Length; offset += stride)
        {
            // Inactive tangent rows can contain arbitrary bits, even when the strip UVs are authored.
            rows.Slice(offset + 24, 16).Fill(0xff);
        }
        var result = NifConverter.Convert(StaticFile(shape, payload: payload));
        Assert.True(result.Success, result.ErrorMessage);
        Assert.Equal(!hasUv, result.IsPartial);
        var bytes = Assert.IsType<byte[]>(result.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var data = bytes.AsSpan(info.Blocks[1].DataOffset, info.Blocks[1].Size);
        Assert.Equal(hasUv ? 1 : 0, BinaryPrimitives.ReadUInt16LittleEndian(data[45..]));
        Assert.Equal(1, data[51]); // normals retained
        if (hasUv)
        {
            Assert.Equal(.25f, BinaryPrimitives.ReadSingleLittleEndian(data[153..]));
            Assert.Equal(.75f, BinaryPrimitives.ReadSingleLittleEndian(data[157..]));
        }
        else
        {
            Assert.Contains("UV", result.Notes, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void PreservesBothShapesSharingStaticGeometry()
    {
        var result = NifConverter.Convert(StaticFile("NiTriShape", secondOwnerSkin: -1));
        Assert.True(result.Success, result.ErrorMessage);
        var bytes = Assert.IsType<byte[]>(result.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.Equal(3, info.BlockCount);
        foreach (var block in info.Blocks.Where(block => block.TypeName == "NiTriShape"))
        {
            Assert.Equal(1, NifSceneGraphBlockReader.ParseShapeDataRef(bytes, block, info.BsVersion, info.BinaryVersion, false));
        }
        Assert.Equal("NiTriShape", info.GetBlockTypeName(2));
    }

    [Fact]
    public void RefusesASecondOwnerWithAnInvalidSkinReference()
    {
        var result = NifConverter.Convert(StaticFile("NiTriShape", secondOwnerSkin: 0));
        Assert.False(result.Success);
        Assert.Contains("owner of packed block 2", result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(result.OutputData);
    }

    [Fact]
    public void ConvertsShapeGlobalRowsAndFacesIntoTwoLocalPcPartitions()
    {
        var result = NifConverter.Convert(GlobalSkinFile());
        Assert.True(result.Success, result.ErrorMessage);
        Assert.False(result.IsPartial);
        var bytes = Assert.IsType<byte[]>(result.OutputData);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var geometry = info.Blocks[1];
        var data = bytes.AsSpan(geometry.DataOffset, geometry.Size);
        Assert.Equal(1f, BinaryPrimitives.ReadSingleLittleEndian(data[9..]));
        Assert.Equal(2f, BinaryPrimitives.ReadSingleLittleEndian(data[21..]));
        Assert.Equal(3f, BinaryPrimitives.ReadSingleLittleEndian(data[33..]));
        // Three original shape rows supply six partition entries in different orders.
        var block = Assert.Single(info.Blocks, candidate => candidate.TypeName == "NiSkinPartition");
        var skin = Assert.IsType<NifSkinPartitionExpander.SkinPartitionData>(
            NifSkinPartitionExpander.Parse(bytes, block.DataOffset, block.Size, false, info.BsVersion, requireExactSize: true));
        var a = skin.Partitions[0];
        var b = skin.Partitions[1];
        Assert.Equal(0, a.GlobalVertexBuffer);
        Assert.Equal(0, b.GlobalVertexBuffer);
        Assert.Equal([2, 0, 1], a.VertexMap.Select(value => (int)value));
        Assert.Equal([1, 2, 0], b.VertexMap.Select(value => (int)value));
        Assert.Equal([2, 0, 1], a.Triangles!.Cast<ushort>().Select(value => (int)value));
        Assert.Equal([1, 2, 0], b.Triangles!.Cast<ushort>().Select(value => (int)value));
        Assert.Equal(.5f, a.VertexWeights![0, 0]); // shape vertex 2
        Assert.Equal(.75f, a.VertexWeights[1, 0]); // shape vertex 0
        Assert.Equal(.25f, b.VertexWeights![0, 0]); // shape vertex 1
        Assert.Equal(1, b.BoneIndices![0, 0]);
        Assert.Equal(0, b.BoneIndices[0, 1]);
        Assert.Equal([1, 2, 0, 2, 0, 1], Enumerable.Range(0, 6)
            .Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(geometry.DataOffset + geometry.Size - 14 + 2 * i))));
    }

    private static float Signed(byte b) => b / 127.5f - 1f;

    [Theory]
    [InlineData(0, 2, "mixed partition storage")]
    [InlineData(1, 3, "outside its partition")]
    public void RefusesInconsistentGlobalPartitionStorage(int secondFooter, int firstCorner, string reason)
    {
        var result = NifConverter.Convert(GlobalSkinFile((byte)secondFooter, (ushort)firstCorner));
        Assert.False(result.Success);
        Assert.Contains(reason, result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(result.OutputData);
    }

    internal static byte[] GlobalSkinFile(byte secondFooter = 1, ushort firstCorner = 2, byte[]? packedRows = null)
    {
        var file = new NifTestFileBuilder(true, 83, 12);
        var name = file.AddString("Face");
        file.AddBlock("NiTriShape", writer =>
        {
            NifTestBlockLayouts.ObjectNet(writer, name);
            writer.U32(0x0e).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1)
                .Ref(1).Ref(3).U32(0).I32(-1).Bool(false).Ref(-1).Ref(-1);
        });
        file.AddBlock("NiTriShapeData", writer => writer.U32(0).U16(3).U8(0).U8(0).Bool(false).U16(0)
            .U32(0x1234abcd).Bool(false).F32s(0, 0, 0, 4).Bool(false).U16(0).Ref(2)
            .U16(2).U32(6).Bool(false).U16(0));
        var packed = packedRows ?? Payload(0x465, "PWiU", 3);
        var stride = checked((int)BinaryPrimitives.ReadUInt32BigEndian(packed.AsSpan(packed.Length - 4)));
        var rows = packed.AsSpan(packed.Length - 8 - 3 * stride, 3 * stride);
        for (var i = 0; i < 3; i++)
        {
            var row = rows[(i * stride)..];
            var weight = i switch { 0 => .75f, 1 => .25f, _ => .5f };
            BinaryPrimitives.WriteUInt16BigEndian(row, BitConverter.HalfToUInt16Bits((Half)(i + 1)));
            BinaryPrimitives.WriteUInt16BigEndian(row[8..], BitConverter.HalfToUInt16Bits((Half)weight));
            BinaryPrimitives.WriteUInt16BigEndian(row[10..], BitConverter.HalfToUInt16Bits((Half)(1 - weight)));
            BinaryPrimitives.WriteUInt32BigEndian(row[16..], 1); // reversed local bone slots 1,0,0,0
        }
        file.AddBlock("BSPackedAdditionalGeometryData", writer => writer.Bytes(packed));
        file.AddBlock("NiSkinInstance", writer => NifTestBlockLayouts.SkinInstance(writer, 4, 5, 6, [6, 7]));
        var bone = new NifTestSkinBone();
        file.AddBlock("NiSkinData", writer => NifTestBlockLayouts.SkinData(writer, NifTestBlockLayouts.Identity,
            (0, 0, 0), 1, false, [bone, bone]));
        file.AddBlock("NiSkinPartition", writer =>
        {
            writer.U32(2);
            WritePartition(writer, [2, 0, 1], [1, 2, 0], 1);
            WritePartition(writer, [1, 2, 0], [firstCorner, 0, 1], secondFooter);
        });
        for (var i = 0; i < 2; i++)
        {
            file.AddBlock("NiNode", writer =>
            {
                NifTestBlockLayouts.ObjectNet(writer, -1);
                writer.U32(0x0e).F32s(0, 0, 0).F32s(NifTestBlockLayouts.Identity).F32(1).Ref(-1).U32(0).U32(0);
            });
        }
        return file.Build();

        static void WritePartition(NifTestBlockWriter writer, ushort[] map, ushort[] shapeFace, byte footer)
        {
            writer.U16(3).U16(1).U16(2).U16(0).U16(4).U16(1).U16(0).Bool(true);
            foreach (var vertex in map)
            {
                writer.U16(vertex);
            }
            writer.Bool(false).Bool(true);
            foreach (var vertex in shapeFace)
            {
                writer.U16(vertex);
            }
            writer.Bool(false).U8(0).U8(footer);
        }
    }

    internal static byte[] StaticFile(string shape, ushort finalIndex = 1, byte[]? payload = null,
        int? secondOwnerSkin = null, bool lighting = false)
    {
        var file = new NifTestFileBuilder(true, 83, 12);
        var name = file.AddString("Mesh");
        var strips = shape == "NiTriStrips";
        void AddShape(int skin) => file.AddBlock(shape, w =>
        {
            NifTestBlockLayouts.ObjectNet(w, name);
            w.U32(0x0e).F32s(0, 0, 0).F32s(1, 0, 0, 0, 1, 0, 0, 0, 1).F32(1).Ref(-1);
            w.Ref(1).Ref(skin).U32(0).I32(-1).Bool(false).Ref(lighting ? 3 : -1).Ref(-1);
            if (shape == "BSLODTriShape")
            {
                w.U32(0).U32(0).U32(1);
            }
        });
        AddShape(-1);
        file.AddBlock(strips ? "NiTriStripsData" : "NiTriShapeData", w =>
        {
            w.U32(0).U16(3).U8(0).U8(0).Bool(false).U16(0).U32(0x12345678).Bool(false)
                .F32s(0, 0, 0, 4).Bool(false).U16(0).Ref(2).U16(1);
            if (strips)
            {
                w.U16(1).U16(3);
            }
            else
            {
                w.U32(3);
            }
            w.Bool(true).U16(2).U16(0).U16(finalIndex);
            if (!strips)
            {
                w.U16(0);
            }
        });
        file.AddBlock("BSPackedAdditionalGeometryData", w => w.Bytes(payload ?? Payload(0x276, "PncUt", 3)));
        if (lighting)
        {
            // A shaderless BS83 shape is a nonvisual helper in the browser. Give this shape a default
            // lighting shader so the browser and exported GLB tests exercise drawable geometry.
            file.AddBlock("BSLightingShaderProperty", w =>
            {
                w.U32(0);
                NifTestBlockLayouts.ObjectNet(w, -1);
                // The Xbox 360 stores Shader Flags 2 (here Vertex_Colors) before Shader Flags 1.
                w.U32(0x20).U32(0).F32s(0, 0, 1, 1).Ref(-1);
                w.F32s(0, 0, 0, 1).U32(3).F32s(1, 0, 1);
                w.F32s(1, 1, 1, 1).F32s(0, 0);
            });
        }
        if (secondOwnerSkin is { } skin)
        {
            AddShape(skin);
        }
        return file.Build();
    }

    internal static byte[] Payload(uint shader, string fields, ushort count)
    {
        var row = new NifTestBlockWriter(true);
        var table = new NifTestBlockWriter(true);
        var stride = (uint)fields.Sum(field => "PWNBT".Contains(field) ? 8 : 4);
        foreach (var field in fields)
        {
            var offset = (uint)row.Length;
            var (type, value) = field switch
            {
                'P' => (16u, "3C00C00042003A00"),
                'W' => (16u, "3A00340000000000"),
                'N' => (16u, "000000003C003C00"),
                'B' => (16u, "3C00000000003C00"),
                'T' => (16u, "00003C0000003C00"),
                'i' => (28u, "01020304"),
                'c' => (28u, "D0132991"),
                'n' => (28u, "80FF0080"),
                't' => (28u, "FF80FF00"),
                'U' => (14u, "34003A00"),
                'x' => (14u, "7E00FC00"), // unused half2 contains NaN and -infinity on native files
                _ => throw new ArgumentOutOfRangeException(nameof(fields))
            };
            row.Bytes(Convert.FromHexString(value));
            var size = (uint)row.Length - offset;
            table.U32(type).U32(size).U32(count * size).U32(stride).U32(0).U32(offset).U8(2);
        }
        var body = new NifTestBlockWriter(true);
        body.U16(count).U32((uint)fields.Length).Bytes(table.ToArray())
            .U32(1).Bool(true).U32(count * stride).U32(1).U32(0).U32(0);
        var vertex = row.ToArray();
        for (var i = 0; i < count; i++)
        {
            body.Bytes(vertex);
        }
        return body.U32(shader).U32(stride).ToArray();
    }
}
