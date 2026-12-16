// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

public sealed class NifSkyrimXboxLocalMapOrderTests
{
    /// <summary>
    ///     A vertex that no partition maps has no row of its own: what the file holds after the mapped rows is not read
    ///     (here a weight of 2, which a mapped row may not have), and the converted vertex is 0.
    /// </summary>
    [Fact]
    public void ARowAfterTheMappedOnes_IsNotRead()
    {
        var result = NifConverter.Convert(Model([0, 1]));

        Assert.True(result.Success, result.ErrorMessage);
        var bytes = result.OutputData!;
        var shape = Assert.Single(NifParser.Parse(bytes)!.Blocks, static block => block.TypeName == "NiTriShapeData");
        Assert.Equal(3, BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(shape.DataOffset + 4)));
        Assert.Equal([1f, 2f, 0f], Enumerable.Range(0, 3).Select(vertex =>
            BinaryPrimitives.ReadSingleLittleEndian(bytes.AsSpan(shape.DataOffset + 9 + vertex * 12))));
    }

    /// <summary>Still refused: more mapped rows than the buffer has, a vertex beyond the shape, extra bytes.</summary>
    [Theory]
    [InlineData(new ushort[] { 0, 1, 2, 0 }, false, "4 mapped rows for 3 packed rows")]
    [InlineData(new ushort[] { 0, 3 }, false, "exceeds the shape vertex count")]
    [InlineData(new ushort[] { 0, 1 }, true, "Invalid Skyrim Xbox packed skin partition")]
    public void AMapThatTheBufferCannotServe_IsRefused(ushort[] map, bool trailingPartitionByte, string expected)
    {
        var result = NifConverter.Convert(Model(map, trailingPartitionByte));

        Assert.False(result.Success);
        Assert.Contains(expected, result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(result.OutputData);
    }

    /// <summary>A shape of three vertices and three rows; its one partition has this map and one triangle.</summary>
    private static byte[] Model(ushort[] map, bool trailingPartitionByte = false)
    {
        var source = NifSkyrimXboxGeometryProfilesTests.GlobalSkinFile();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(source));
        var file = new NifTestFileBuilder(true, 83, 12);
        foreach (var text in info.Strings)
        {
            file.AddString(text);
        }
        foreach (var block in info.Blocks)
        {
            if (block.TypeName == "NiSkinPartition")
            {
                file.AddBlock(block.TypeName, writer =>
                {
                    writer.U32(1).U16((ushort)map.Length).U16(1).U16(2).U16(0).U16(4).U16(1).U16(0).Bool(true);
                    foreach (var vertex in map)
                    {
                        writer.U16(vertex);
                    }

                    writer.Bool(false).Bool(true).U16(0).U16(1).U16(1).Bool(false).U8(0).U8(0);
                    if (trailingPartitionByte)
                    {
                        writer.U8(0);
                    }
                });
                continue;
            }

            var bytes = source.AsSpan(block.DataOffset, block.Size).ToArray();
            if (block.TypeName == "BSPackedAdditionalGeometryData")
            {
                // The source has 24-byte PWiU rows and an eight-byte footer. This is the weight of row 2.
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(bytes.Length - 8 - 24 + 8), 0x4000);
            }
            file.AddBlock(block.TypeName, writer => writer.Bytes(bytes));
        }

        return file.Build();
    }
}
