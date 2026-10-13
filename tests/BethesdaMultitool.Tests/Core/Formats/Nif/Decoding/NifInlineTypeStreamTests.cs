using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     Cut-2 package K8: the decoder measures a NetImmerse 4.0.0.2 stream (no block-type table, no Block Size array; each
///     block preceded by its type name) with its own nif.xml walk. The expected sizes and offsets are the independent
///     Python walk's of the same fixture bytes (TestOutput/cut2-k8-morrowind-reader-20261013/receipts/
///     k8-fixture-mirror.txt), never the decoder's own.
/// </summary>
public sealed class NifInlineTypeStreamTests
{
    private static readonly string[] SceneTypes =
    [
        "NiNode", "NiTriShape", "NiTriShapeData", "NiTexturingProperty", "NiMaterialProperty", "NiSourceTexture"
    ];

    /// <summary>The independent walk's block sizes (a 32-bit bool and inline strings at 4.0.0.2).</summary>
    private static readonly uint[] SceneSizes = [102, 107, 194, 72, 81, 44];

    /// <summary>The independent walk's offsets of each block's type-name length field.</summary>
    private static readonly int[] SceneNameOffsets = [48, 160, 281, 493, 588, 691];

    private static readonly int[] RootZero = [0];

    /// <summary>
    ///     Every block is measured from its inline type name: the synthesized type table, the sizes and the name offsets
    ///     are the independent walk's, the header ends after Num Blocks, the footer follows the last block, and every block
    ///     then decodes strictly to exactly its measured size. Control: the standalone header walk
    ///     (<see cref="NifHeaderLayout.Read" />), which has no block walker, does not read the stream.
    /// </summary>
    [Fact]
    public void StreamIsMeasuredFromItsInlineTypeNames()
    {
        var bytes = NifK8MorrowindFixtures.Scene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);

        Assert.True(decoder.Header.HasInlineBlockTypes);
        Assert.Equal(48, decoder.Header.HeaderEnd);
        Assert.Equal(SceneTypes, decoder.Header.BlockTypeNames);
        Assert.Equal(SceneSizes, decoder.Header.BlockSizes);
        Assert.Equal(SceneNameOffsets, decoder.Header.InlineTypeNameOffsets);
        Assert.Equal(RootZero, decoder.ValidateLayout().Roots);
        for (var i = 0; i < SceneTypes.Length; i++)
        {
            var block = decoder.Decode(i, NifDecodeMode.Strict);
            Assert.Equal(SceneTypes[i], block.Type);
            Assert.Equal((int)SceneSizes[i], block.ConsumedBytes);
            Assert.Equal(SceneNameOffsets[i] + 4 + SceneTypes[i].Length, block.Offset);
        }

        Assert.Throws<NotSupportedException>(() =>
            NifHeaderLayout.Read(bytes, Assert.IsType<NifInfo>(NifParser.Parse(bytes))));
    }

    /// <summary>
    ///     The measured table replaces NifParser's, and the parser's own measure is compared: "agreed" for the plain file.
    ///     Control: with the parser's table emptied first, the comparison says so and the decoder still measures every
    ///     block.
    /// </summary>
    [Fact]
    public void ParserMeasureIsComparedAndReplaced()
    {
        var bytes = NifK8MorrowindFixtures.Scene();
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);
        Assert.Equal("agreed", decoder.Header.ParserMeasure);
        Assert.Equal(SceneTypes, info.BlockTypeNames);
        Assert.Equal(SceneTypes, info.Blocks.Select(static block => block.TypeName));
        Assert.Equal(SceneTypes.Select((_, index) => index), info.Blocks.Select(static block => (int)block.TypeIndex));

        var emptied = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        emptied.Blocks.Clear();
        var control = new NifBlockDecoder(NifSchema.LoadEmbedded(), emptied, bytes);
        Assert.Equal("NifParser sized 0 of 6 blocks", control.Header.ParserMeasure);
        Assert.Equal(SceneSizes, control.Header.BlockSizes);
    }

    /// <summary>
    ///     A block whose fields consume a different number of bytes puts the next type name on unrelated bytes, and the
    ///     whole stream is refused as invalid data: the root's Num Children raised from 1 to 2 (at 0x94: the header line,
    ///     version and Num Blocks, then the root's type name and its NiAVObject fields). Control: the untouched file.
    /// </summary>
    [Fact]
    public void MisSizedBlockRefusesTheStream()
    {
        var bytes = NifK8MorrowindFixtures.Scene();
        const int numChildren = 48 + 4 + 6 + 90;
        Assert.Equal(1u, BitConverter.ToUInt32(bytes, numChildren));
        Assert.Equal(6, new NifBlockDecoder(NifSchema.LoadEmbedded(), Assert.IsType<NifInfo>(NifParser.Parse(bytes)),
            bytes).BlockCount);

        var corrupt = (byte[])bytes.Clone();
        BitConverter.TryWriteBytes(corrupt.AsSpan(numChildren, 4), 2u);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(corrupt));
        Assert.Throws<InvalidDataException>(() => new NifBlockDecoder(NifSchema.LoadEmbedded(), info, corrupt));
    }

    /// <summary>
    ///     The caller's type admission runs before a block is walked: a rejected type stops the measure with its reason,
    ///     even over a body nif.xml could not walk. Control: with no admission the same file is refused as invalid data,
    ///     because that body does not walk.
    /// </summary>
    [Fact]
    public void TypeAdmissionPrecedesTheWalk()
    {
        var bytes = NifK8MorrowindFixtures.WithUnwalkableBlock("NiSpecularProperty", 1);
        var rejected = Assert.Throws<NotSupportedException>(() => new NifBlockDecoder(NifSchema.LoadEmbedded(),
            Assert.IsType<NifInfo>(NifParser.Parse(bytes)), bytes,
            type => type == "NiSpecularProperty" ? "declined by the caller" : null));
        Assert.Equal("declined by the caller", rejected.Message);

        Assert.Throws<InvalidDataException>(() => new NifBlockDecoder(NifSchema.LoadEmbedded(),
            Assert.IsType<NifInfo>(NifParser.Parse(bytes)), bytes));
    }
}
