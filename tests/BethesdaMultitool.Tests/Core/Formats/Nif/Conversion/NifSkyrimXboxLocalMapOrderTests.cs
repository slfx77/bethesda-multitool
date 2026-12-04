// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Conversion;

public sealed class NifSkyrimXboxLocalMapOrderTests
{
    [Theory]
    [InlineData(false, "2 mapped rows for 3 packed rows")]
    [InlineData(true, "Invalid Skyrim Xbox packed skin partition")]
    public void ReportsPartitionFramingOrCoverageBeforeUnmappedWeight(bool trailingPartitionByte, string expected)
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
                    // Two local rows are mapped to shape vertices 0 and 1. Shape and buffer contain three.
                    writer.U32(1).U16(2).U16(1).U16(2).U16(0).U16(4).U16(1).U16(0);
                    writer.Bool(true).U16(0).U16(1).Bool(false).Bool(true).U16(0).U16(1).U16(1);
                    writer.Bool(false).U8(0).U8(0);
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
                // The source has 24-byte PWiU rows and an eight-byte footer. Only row 2 is unowned.
                BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(bytes.Length - 8 - 24 + 8), 0x4000);
            }
            file.AddBlock(block.TypeName, writer => writer.Bytes(bytes));
        }

        var result = NifConverter.Convert(file.Build());
        Assert.False(result.Success);
        Assert.Contains(expected, result.ErrorMessage, StringComparison.Ordinal);
        Assert.Null(result.OutputData);
    }
}
