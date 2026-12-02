using System.Globalization;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif;

/// <summary>
///     The legacy measure walk over an <c>NiAGDDataBlock</c> (NifParser sizes every block of a 20.0.0.x file by walking
///     its fields, there being no Block Size array): the payload is Block Size bytes, the nif.xml erratum the strict
///     decoder already reads (NifDecodeQuirks quirk 3), not nif.xml's Num Data x Block Size. On the Oblivion Xbox 360
///     final the Block Size reading tiles 7,936 of its 8,025 20.0.0.5 files and the literal one 0 of the 7,778
///     holding a packed or an NiAdditionalGeometryData block (OB-X360-PACKED-NIF design/out/control.txt), so before
///     this reading no such file had a block list on either route.
/// </summary>
/// <remarks>
///     The files are hand-laid (<see cref="SyntheticOblivionXboxPackedNif" />) and each expected block size is counted
///     from nif.xml by hand. Near miss: the literal reading wants Num Data x Block Size bytes for the payload, which
///     runs past the end of every file here (asserted), so it leaves no block list and the count assertion fails.
/// </remarks>
public sealed class NifAgdPayloadMeasureTests
{
    /// <summary>
    ///     Every block of a packed file is sized and block 3, the BSPackedAdditionalGeometryData, ends exactly where
    ///     the footer starts: 393 bytes on L1, 340 on L2, 458 on L3 and 511 on L4, the strip form included.
    /// </summary>
    [Theory]
    [InlineData("L1", false, 22)]
    [InlineData("L2", true, 18)]
    [InlineData("L3", false, 26)]
    [InlineData("L4", true, 30)]
    public void PackedBlock_IsMeasuredAsBlockSizeBytes(string layout, bool strips, int numData)
    {
        var data = SyntheticOblivionXboxPackedNif.Build(layout, strips);

        var nif = NifParser.Parse(data);

        Assert.NotNull(nif);
        Assert.Equal(4, nif.Blocks.Count);
        var packed = nif.Blocks[SyntheticOblivionXboxPackedNif.PackedBlock];
        Assert.Equal("BSPackedAdditionalGeometryData", packed.TypeName);
        Assert.Equal(SyntheticOblivionXboxPackedNif.PackedBlockBytes(layout), packed.Size);
        Assert.Equal(data.Length - SyntheticOblivionXboxPackedNif.FooterBytes, packed.DataOffset + packed.Size);

        // Near miss: the literal payload (Num Data x Block Size) runs past the end of the file.
        var blockSize = 3 * SyntheticOblivionXboxPackedNif.Stride(layout);
        var literal = packed.Size - blockSize + numData * blockSize;
        Assert.True(packed.DataOffset + literal > data.Length,
            $"the literal reading ({literal} bytes) would fit; the fixture cannot tell the readings apart");
    }

    /// <summary>
    ///     An NiAdditionalGeometryData (argument 0: no Shader Index or Total Size after the payload) takes the same
    ///     reading: two float3 streams (Block Size 72, Num Data 12) measure 197 bytes, and one 6-byte stream (Block
    ///     Size 18, Num Data 3) 82 bytes; the second payload is not a multiple of four, which the walk used to hand to
    ///     the literal reading.
    /// </summary>
    [Theory]
    [InlineData("12,12", 197, 72, 12)]
    [InlineData("6", 82, 18, 3)]
    public void AdditionalGeometryData_IsMeasuredAsBlockSizeBytes(string units, int expectedSize, int blockSize,
        int numData)
    {
        ArgumentNullException.ThrowIfNull(units);
        var unitSizes = units.Split(',').Select(unit => uint.Parse(unit, CultureInfo.InvariantCulture)).ToArray();
        var data = SyntheticOblivionXboxPackedNif.Build(inlineVertices: SyntheticOblivionXboxPackedNif.Positions,
            additionalGeometry: true, additionalStreams: unitSizes);

        var nif = NifParser.Parse(data);

        Assert.NotNull(nif);
        Assert.Equal(4, nif.Blocks.Count);
        var additional = nif.Blocks[SyntheticOblivionXboxPackedNif.PackedBlock];
        Assert.Equal("NiAdditionalGeometryData", additional.TypeName);
        Assert.Equal(expectedSize, additional.Size);
        Assert.Equal(data.Length - SyntheticOblivionXboxPackedNif.FooterBytes, additional.DataOffset + additional.Size);
        Assert.True(additional.DataOffset + expectedSize - blockSize + numData * blockSize > data.Length,
            "the literal reading would fit; the fixture cannot tell the readings apart");
    }
}
