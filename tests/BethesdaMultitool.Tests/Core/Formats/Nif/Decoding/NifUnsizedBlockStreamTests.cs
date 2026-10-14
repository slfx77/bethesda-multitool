using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Nif.Decoding;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Schema;
using BethesdaMultitool.Tests.Core.Modeling.Nif;
using Xunit;
using static BethesdaMultitool.Tests.Core.Modeling.Nif.NifK9OblivionTenFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Decoding;

/// <summary>
///     Cut-2 package K9: the decoder measures a Gamebryo 10.x stream (Oblivion's 10.0.1.0 to 10.2.0.0 meshes: a block-type
///     table and one type index per block, no Block Size array, inline strings, and below 10.2.0.0 a 4-byte word before
///     every block) with its own nif.xml walk. The expected header ends, sizes and offsets are the independent Python
///     walk's of the same fixture bytes (TestOutput/cut2-k9-oblivion-10x-reader-20261013/receipts/k9-fixture-mirror.txt),
///     never the decoder's own.
/// </summary>
public sealed class NifUnsizedBlockStreamTests
{
    private static readonly string[] SceneTypes =
    [
        "NiNode", "NiTriShape", "NiTriShapeData", "NiTexturingProperty", "NiMaterialProperty", "NiSourceTexture",
        "NiTriStrips", "NiTriStripsData"
    ];

    private static readonly string[] StripSceneTypes =
    [
        "NiNode", "NiTexturingProperty", "NiMaterialProperty", "NiSourceTexture", "NiTriStrips", "NiTriStripsData"
    ];

    /// <summary>The independent walk's sizes of <see cref="NifK9OblivionTenFixtures.Scene" /> at 10.1.0.106.</summary>
    private static readonly uint[] Scene101106Sizes = [94, 96, 138, 61, 76, 55, 97, 170];

    /// <summary>The words stored before the blocks of that scene with block 1's planted as 7.</summary>
    private static readonly uint[] PlantedWords = [0, 7, 0, 0, 0, 0, 0, 0];

    private static readonly int[] RootZero = [0];

    /// <summary>
    ///     Every block is measured from the header's type table: the types, the header end, the sizes and the body offsets
    ///     are the independent walk's, a 4-byte word (0 here) precedes every body below 10.2.0.0 and none at 10.2.0.0, the
    ///     footer follows the last block, and every block then decodes strictly to exactly its measured size. Control: the
    ///     standalone header walk (<see cref="NifHeaderLayout.Read" />), which has no block walker, does not read the
    ///     stream.
    /// </summary>
    [Theory]
    [InlineData("10.0.1.0", 211, new[] { 94, 96, 135, 62, 78, 50, 97, 167 },
        new[] { 215, 313, 413, 552, 618, 700, 754, 855 })]
    [InlineData("10.0.1.2 BS 1", 221, new[] { 94, 96, 135, 62, 78, 50, 97, 167 },
        new[] { 225, 323, 423, 562, 628, 710, 764, 865 })]
    [InlineData("10.0.1.2 BS 3", 221, new[] { 94, 96, 135, 62, 78, 50, 97, 167 },
        new[] { 225, 323, 423, 562, 628, 710, 764, 865 })]
    [InlineData("10.1.0.101", 189, new[] { 90, 61, 76, 54, 97, 170 }, new[] { 193, 287, 352, 432, 490, 591 })]
    [InlineData("10.1.0.106", 225, new[] { 94, 96, 138, 61, 76, 55, 97, 170 },
        new[] { 229, 327, 427, 569, 634, 714, 773, 874 })]
    [InlineData("10.2.0.0 BS 9", 223, new[] { 94, 96, 142, 61, 76, 55, 97, 174 },
        new[] { 223, 317, 413, 555, 616, 692, 747, 844 })]
    [InlineData("10.2.0.0 BS 11", 187, new[] { 90, 61, 76, 55, 97, 174 }, new[] { 187, 277, 338, 414, 469, 566 })]
    public void StreamIsMeasuredFromItsTypeTable(string key, int headerEnd, int[] sizes, int[] offsets)
    {
        var bytes = SceneAt(key);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);
        var header = decoder.Header;
        var types = sizes.Length == SceneTypes.Length ? SceneTypes : StripSceneTypes;
        var separated = info.BinaryVersion < V10200;

        Assert.True(header.HasUnsizedTypeTable);
        Assert.False(header.HasInlineBlockTypes);
        Assert.Equal(headerEnd, header.HeaderEnd);
        Assert.Equal(types, header.BlockTypeNames);
        Assert.Equal(sizes, header.BlockSizes.Select(static size => (int)size));
        Assert.Equal(separated, header.HasBlockSeparators);
        uint[] words = separated ? new uint[sizes.Length] : [];
        Assert.Equal(words, header.BlockSeparators);
        Assert.Equal(offsets, info.Blocks.Select(static block => block.DataOffset));
        Assert.Equal(RootZero, decoder.ValidateLayout().Roots);
        for (var i = 0; i < types.Length; i++)
        {
            var block = decoder.Decode(i, NifDecodeMode.Strict);
            Assert.Equal(types[i], block.Type);
            Assert.Equal(sizes[i], block.ConsumedBytes);
            Assert.Equal(offsets[i], block.Offset);
        }

        Assert.Throws<NotSupportedException>(() =>
            NifHeaderLayout.Read(bytes, Assert.IsType<NifInfo>(NifParser.Parse(bytes))));
    }

    /// <summary>
    ///     The measured table replaces NifParser's, and the parser's own measure is compared (the value is recorded, not
    ///     asserted: NifParser's measure is the renderer's fail-open walk). Control: with the parser's table emptied first,
    ///     the comparison says so and the decoder still measures every block.
    /// </summary>
    [Fact]
    public void ParserMeasureIsComparedAndReplaced()
    {
        var bytes = Scene(Key101106);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes);
        Assert.False(string.IsNullOrEmpty(decoder.Header.ParserMeasure));
        Assert.Equal(SceneTypes, info.Blocks.Select(static block => block.TypeName));
        Assert.Equal(Scene101106Sizes.Select(static size => (int)size), info.Blocks.Select(static block => block.Size));

        var emptied = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        emptied.Blocks.Clear();
        var control = new NifBlockDecoder(NifSchema.LoadEmbedded(), emptied, bytes);
        Assert.Equal("NifParser sized 0 of 8 blocks", control.Header.ParserMeasure);
        Assert.Equal(Scene101106Sizes, control.Header.BlockSizes);
    }

    /// <summary>
    ///     The word before a block is recorded as stored and not interpreted: block 1's planted 7 is kept and every size is
    ///     unchanged. Control: the same word changed after the measure fails the layout check, which re-reads every word
    ///     (block 1's word sits at 0x143, four bytes before its body at 0x147).
    /// </summary>
    [Fact]
    public void BlockWordsAreRecordedAndChecked()
    {
        var bytes = Scene(Key101106, new NifK9SceneOptions { Separators = new Dictionary<int, uint> { [1] = 7 } });
        var decoder = new NifBlockDecoder(NifSchema.LoadEmbedded(), Assert.IsType<NifInfo>(NifParser.Parse(bytes)),
            bytes);
        Assert.Equal(PlantedWords, decoder.Header.BlockSeparators);
        Assert.Equal(Scene101106Sizes, decoder.Header.BlockSizes);
        Assert.Equal(RootZero, decoder.ValidateLayout().Roots);

        const int blockOneWord = 327 - 4;
        Assert.Equal(7u, BitConverter.ToUInt32(bytes, blockOneWord));
        bytes[blockOneWord] = 8;
        Assert.Throws<InvalidDataException>(() => decoder.ValidateLayout());
    }

    /// <summary>
    ///     A block whose fields consume a different number of bytes puts the next block's word on unrelated bytes, and the
    ///     stream is refused as invalid data: the root's Num Children raised from 2 to 3 (at 0x133: block 0's body at 0xE5,
    ///     then its 16 NiObjectNET and 62 NiAVObject bytes). Control: the untouched file.
    /// </summary>
    [Fact]
    public void MisSizedBlockRefusesTheStream()
    {
        var bytes = Scene(Key101106);
        const int numChildren = 229 + 16 + 62;
        Assert.Equal(2u, BitConverter.ToUInt32(bytes, numChildren));
        Assert.Equal(8, Decoder(bytes).BlockCount);

        var corrupt = (byte[])bytes.Clone();
        BitConverter.TryWriteBytes(corrupt.AsSpan(numChildren, 4), 3u);
        Assert.Throws<InvalidDataException>(() => Decoder(corrupt).ValidateLayout());
    }

    /// <summary>
    ///     The words exist below 10.2.0.0 only, by the version: the 10.1.0.106 scene with its Version patched to 10.2.0.0
    ///     (the header is otherwise identical: user 10 and a BSStreamHeader at both) is read without them and does not
    ///     walk. Control: the unpatched file.
    /// </summary>
    [Fact]
    public void WordsFollowTheVersion()
    {
        var bytes = Scene(Key101106);
        Assert.Equal(RootZero, Decoder(bytes).ValidateLayout().Roots);

        var newline = Array.IndexOf(bytes, (byte)0x0A);
        BitConverter.TryWriteBytes(bytes.AsSpan(newline + 1, 4), V10200);
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.Equal(V10200, info.BinaryVersion);
        Assert.Equal(5u, info.BsVersion);
        Assert.Throws<InvalidDataException>(() => new NifBlockDecoder(NifSchema.LoadEmbedded(), info, bytes)
            .ValidateLayout());
    }

    /// <summary>
    ///     The field versions are nif.xml's at each key: NiGeometryData's Group ID from 10.1.0.114 (10.2.0.0 only), Keep
    ///     Flags and Has Triangles from 10.1.0.0, NiTriStripsData's Has Points from 10.0.1.3, and the Flags of
    ///     NiTexturingProperty and NiMaterialProperty through 10.0.1.2. Each key is the others' control.
    /// </summary>
    [Theory]
    [InlineData("10.0.1.0", false, false, false, false, true)]
    [InlineData("10.0.1.2 BS 1", false, false, false, false, true)]
    [InlineData("10.1.0.106", false, true, true, true, false)]
    [InlineData("10.2.0.0 BS 9", true, true, true, true, false)]
    public void FieldVersionsFollowNifXml(string key, bool groupId, bool keepFlags, bool hasTriangles, bool hasPoints,
        bool propertyFlags)
    {
        var decoder = Decoder(SceneAt(key));
        var shapeData = decoder.Decode(2, NifDecodeMode.Strict).Root;
        Assert.Equal(groupId, shapeData.Contains("Group ID"));
        Assert.Equal(keepFlags, shapeData.Contains("Keep Flags"));
        Assert.Equal(hasTriangles, shapeData.Contains("Has Triangles"));
        Assert.True(shapeData.Contains("Triangles"));
        var stripsData = decoder.Decode(7, NifDecodeMode.Strict).Root;
        Assert.Equal(hasPoints, stripsData.Contains("Has Points"));
        Assert.True(stripsData.Contains("Points"));
        Assert.Equal(propertyFlags, decoder.Decode(3, NifDecodeMode.Strict).Root.Contains("Flags"));
        Assert.Equal(propertyFlags, decoder.Decode(4, NifDecodeMode.Strict).Root.Contains("Flags"));
    }

    /// <summary>
    ///     NiInterpController's Manager Controlled bool is stored from 10.1.0.104 to 10.1.0.108 and NiTransformInterpolator's
    ///     TRS Valid flags until 10.1.0.109: the 10.1.0.106 controller is 31 bytes and its interpolator 39, the 10.2.0.0
    ///     ones 30 and 36 (the independent walk's sizes), and only the 10.1.0.106 controller has the bool. Both link their
    ///     interpolator.
    /// </summary>
    [Fact]
    public void ManagerControlledIsStoredOnlyAt10106()
    {
        var at106 = Decoder(AnimatedScene(Key101106));
        var controller106 = at106.Decode(1, NifDecodeMode.Strict);
        Assert.Equal(31, controller106.ConsumedBytes);
        Assert.True(controller106.Root.Contains("Manager Controlled"));
        Assert.True(controller106.Root.Contains("Interpolator"));
        Assert.Equal(39, at106.Decode(2, NifDecodeMode.Strict).ConsumedBytes);

        var at10200 = Decoder(AnimatedScene(Key10200Bs9));
        var controller10200 = at10200.Decode(1, NifDecodeMode.Strict);
        Assert.Equal(30, controller10200.ConsumedBytes);
        Assert.False(controller10200.Root.Contains("Manager Controlled"));
        Assert.True(controller10200.Root.Contains("Interpolator"));
        Assert.Equal(36, at10200.Decode(2, NifDecodeMode.Strict).ConsumedBytes);
    }

    /// <summary>
    ///     Every fixture the K9 tests read is byte for byte the one the independent Python mirror builds and walks under
    ///     nif.xml (receipts/k9-fixture-mirror.txt: each read fixture tiles at its key, each near miss does not), so a
    ///     transcription slip in either is caught here rather than read as a decoder or reader fault.
    /// </summary>
    [Theory]
    [InlineData("Scene 10.0.1.0", "70b8e1b55c31868deb56b993b4d08571cd06e56d618959677dd72fecbb18d741")]
    [InlineData("Scene 10.0.1.2 BS 1", "b4359ebc3be1d37c7690f92ab95674f8e59f2a05a5ce5bd84a5306409b056470")]
    [InlineData("Scene 10.0.1.2 BS 3", "168072ba77043ec9f7df5b461e5a74661c817903ddc690422929692946f35883")]
    [InlineData("Scene 10.1.0.101", "6646c39ba3ad5dbde4daea695a81743b4f5f249412c384d0d1f25ee28a32f81d")]
    [InlineData("Scene 10.1.0.106", "8866df4970ef6f2690449928dd94f371602c7784e282c9995630715f24f0d8eb")]
    [InlineData("Scene 10.2.0.0 BS 9", "b445bd01f0be17d816dc845577810d8da2f8c9ae5c8eee9f6d2a0ca7f68f4b86")]
    [InlineData("Scene 10.2.0.0 BS 11", "44937de4930bf244a7043000a9f7ffc7adcea547e8c49dca090eb07849662d96")]
    [InlineData("Billboard 4", "7da0b07bb7b0c937995e0663ece62cd73f773ac329b3344ceb59118e636a6d10")]
    [InlineData("Billboard 2", "b31ed760bc4178096ca6f04422ea39152bccd9da7b4374acbe87cc0d42273a4a")]
    [InlineData("BSXFlags 10.0.1.0", "cd53fcd2dc4b92bb9bcbe69cfc520c9b2f301d6bc7110d1a6a27968d5b514361")]
    [InlineData("BSXFlags 10.2.0.0 BS 9", "194c8ce95039fe50809eaabef9d1d9a4c02f2058d442762959430458aa74e475")]
    [InlineData("Word 7 before block 1", "7bbce22eae67a2afbfa84268d3495531b8bf5c7949973b9ff0ef4a75fe7364f2")]
    [InlineData("10.1.0.106 data in 10.0.1.0", "cf8f2a0a6b50e55bccf5954219a5e3009ebbc6691bf9f7da1349c7fdb4d22709")]
    [InlineData("10.1.0.106 data in 10.0.1.2", "f9092900145c38afd26e2a72979d3ee13337cf92308906a7d59a6d4b78dd767a")]
    [InlineData("10.2.0.0 data in 10.1.0.106", "96a5a9e6cc306c5b47d280c3ddd7ee165e442ff989aa89578989c30f8f7d3335")]
    [InlineData("10.1.0.106 properties in 10.0.1.0", "ce8d6dac31caac5a0adfafdecac2bd56e65545a6f4f9e269b70c9f52fbb6e1a2")]
    [InlineData("Skinned 10.0.1.2 BS 3", "8d7be56f6272897883135817e48e7d879ecdfca441e987b9e3aa0ae2eea6285e")]
    [InlineData("Skinned 10.1.0.106", "6dc3d9e20e0b6ab845c972eeb3422244cc451fd0505777c28fe15b4d4a005c68")]
    [InlineData("Skinned unlinked", "586e6ba762447626406ef23a8387c5fc1f43338ce3d22cf786982c9d9b7beda8")]
    [InlineData("Animated 10.1.0.106", "5721f26efaf2b40b1c427844b10f45c55bee47d963c63bf7fc588584161a85fa")]
    [InlineData("Animated 10.2.0.0 BS 9", "204592be456d02a1211fca2adf26a406ca329972d65710776181036b3f9a727c")]
    [InlineData("Kf 10.2.0.0 BS 9", "d64e25201961138df55d6e72ecdd309fb287b6a833dcac3efc7b55416c8804a9")]
    public void FixturesAreTheMirrorsBytes(string fixture, string sha256)
    {
        Assert.Equal(sha256, Convert.ToHexStringLower(SHA256.HashData(FixtureOf(fixture))));
    }

    /// <summary>One fixture of <see cref="FixturesAreTheMirrorsBytes" /> by its label.</summary>
    private static byte[] FixtureOf(string fixture)
    {
        return fixture switch
        {
            "Billboard 4" => Scene(Key10200Bs9, new NifK9SceneOptions { BillboardMode = 4, BillboardFlags = 0x004E }),
            "Billboard 2" => Scene(Key10200Bs9, new NifK9SceneOptions { BillboardMode = 2, BillboardFlags = 0x000E }),
            "BSXFlags 10.0.1.0" => Scene(Key10010, new NifK9SceneOptions { BsxFlags = true }),
            "BSXFlags 10.2.0.0 BS 9" => Scene(Key10200Bs9, new NifK9SceneOptions { BsxFlags = true }),
            "Word 7 before block 1" => Scene(Key101106,
                new NifK9SceneOptions { Separators = new Dictionary<int, uint> { [1] = 7 } }),
            "10.1.0.106 data in 10.0.1.0" => Scene(Key10010, new NifK9SceneOptions { DataLayout = Key101106 }),
            "10.1.0.106 data in 10.0.1.2" => Scene(Key10012Bs1, new NifK9SceneOptions { DataLayout = Key101106 }),
            "10.2.0.0 data in 10.1.0.106" => Scene(Key101106, new NifK9SceneOptions { DataLayout = Key10200Bs9 }),
            "10.1.0.106 properties in 10.0.1.0" => Scene(Key10010,
                new NifK9SceneOptions { PropertyLayout = Key101106 }),
            "Skinned 10.0.1.2 BS 3" => SkinnedScene(Key10012Bs3),
            "Skinned 10.1.0.106" => SkinnedScene(Key101106),
            "Skinned unlinked" => SkinnedScene(Key10012Bs3, false),
            "Animated 10.1.0.106" => AnimatedScene(Key101106),
            "Animated 10.2.0.0 BS 9" => AnimatedScene(Key10200Bs9),
            "Kf 10.2.0.0 BS 9" => KfStream(Key10200Bs9),
            _ when fixture.StartsWith("Scene ", StringComparison.Ordinal) => SceneAt(fixture["Scene ".Length..]),
            _ => throw new ArgumentOutOfRangeException(nameof(fixture), fixture, "No K9 fixture has this label.")
        };
    }

    /// <summary>The scene fixture of one key label (the 10.1.0.101 and 10.2.0.0 BS 11 bounds have no NiTriShape).</summary>
    private static byte[] SceneAt(string key)
    {
        return key switch
        {
            "10.0.1.0" => Scene(Key10010),
            "10.0.1.2 BS 1" => Scene(Key10012Bs1),
            "10.0.1.2 BS 3" => Scene(Key10012Bs3),
            "10.1.0.101" => Scene(Key101101, new NifK9SceneOptions { Shape = false }),
            "10.1.0.106" => Scene(Key101106),
            "10.2.0.0 BS 9" => Scene(Key10200Bs9),
            "10.2.0.0 BS 11" => Scene(Key10200Bs11, new NifK9SceneOptions { Shape = false }),
            _ => throw new ArgumentOutOfRangeException(nameof(key), key, "No K9 fixture key has this label.")
        };
    }

    private static NifBlockDecoder Decoder(byte[] bytes)
    {
        return new NifBlockDecoder(NifSchema.LoadEmbedded(), Assert.IsType<NifInfo>(NifParser.Parse(bytes)), bytes);
    }
}
