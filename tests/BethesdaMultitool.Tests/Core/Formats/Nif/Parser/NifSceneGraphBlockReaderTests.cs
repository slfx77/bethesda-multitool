using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Parser;

/// <summary>Independent geometry layouts distinguish optional material fields from following vertex streams.</summary>
public sealed class NifSceneGraphBlockReaderTests
{
    /// <summary>BS83 includes a nonzero Material CRC; BS34 reaches the same literal reference without that field.</summary>
    [Theory]
    [InlineData(83u, false, -1)]
    [InlineData(83u, false, 7)]
    [InlineData(83u, true, -1)]
    [InlineData(83u, true, 7)]
    [InlineData(34u, false, -1)]
    [InlineData(34u, false, 7)]
    [InlineData(34u, true, -1)]
    [InlineData(34u, true, 7)]
    public void GeometryAdditionalReferenceFollowsVersionedMaterialCrc(uint bsVersion, bool bigEndian, int expected)
    {
        var builder = new NifTestFileBuilder(bigEndian, bsVersion, bsVersion == 83 ? 12u : 11u);
        builder.AddBlock("NiTriShapeData", writer =>
        {
            // nif.xml NiGeometryData: flags, optional CRC, normals, bound, colors, UVs, consistency, reference.
            writer.I32(0).U16(3).U8(0).U8(0).Bool(true).F32s(0, 0, 0, 4, 0, 0, 0, 4, 0).U16(1);
            if (bsVersion == 83)
            {
                writer.U32(0xA1B2C3D4);
            }
            writer.Bool(true).F32s(0, 0, 1, 0, 0, 1, 0, 0, 1);
            writer.F32s(0, 0, 0, 16).Bool(false).F32s(0, 0, 1, 0, 0, 1).U16(0x4000).Ref(expected);
            NifTestBlockLayouts.TriShapeDataTail(writer, [0, 1, 2]);
        });
        var data = builder.Build();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(data));

        Assert.Equal(expected, NifSceneGraphBlockReader.ParseGeometryAdditionalDataRef(data, info.Blocks[0],
            bsVersion, info.BinaryVersion, bigEndian));
    }

    /// <summary>A partial CRC cannot borrow bytes from a following block to produce an additional-geometry reference.</summary>
    [Fact]
    public void TruncatedMaterialCrcRemainsWithinItsBlock()
    {
        var builder = new NifTestFileBuilder(false, 83, 12);
        builder.AddBlock("NiTriShapeData", writer => writer.I32(0).U16(0).U8(0).U8(0).Bool(false)
            .U16(0).Bytes([0x01, 0x02, 0x03]));
        builder.AddBlock("NiTriShapeData", writer => writer.Bytes(new byte[64]));
        var data = builder.Build();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(data));

        Assert.Equal(-1, NifSceneGraphBlockReader.ParseGeometryAdditionalDataRef(data, info.Blocks[0],
            info.BsVersion, info.BinaryVersion, false));
    }
}
