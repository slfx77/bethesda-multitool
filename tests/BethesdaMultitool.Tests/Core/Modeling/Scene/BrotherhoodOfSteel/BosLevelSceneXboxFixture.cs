using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     A minimal synthetic Xbox level for the S5 scene reader, laid out as docs/formats/bos-level-worlds.md describes the
///     Xbox disc's (sections 1 to 14, the Xbox rows): <c>resx/c1/TSX/TSX.ddf</c> (a class-8 level record keyed by
///     <see cref="LongName" /> and the S4 fixture's class-0 record), <c>TSX.clp</c> (256-byte pages: the world, the S4
///     fixture's placement list, a script, a voice directory and a 16 x 16 Xbox P8 water texture) and <c>TSX_T.clp</c>
///     (4,096-byte pages: the texture pack <c>testx_1a.tex</c> with two 0x38-stride descriptors). File names are spelled
///     the Xbox way (lower-case extensions) while the reader asks for <c>TSX.CLP</c>, so companion lookup must ignore
///     case. Every byte is written here from the spec's layouts, never read back from the code under test.
/// </summary>
/// <remarks>
///     <para>
///         The world holds four elements, placed and boxed exactly as the S4 fixture's (rule 5.1 R (v + p) / 4):
///         <see cref="TexturedElement" /> (rotation code 0, descriptor 0x40, a 24 x 16 texture), <see cref="MirroredElement" />
///         (rotation code 1, x mirrored, descriptor 0x78, a 16 x 16 texture; both name mesh record A),
///         <see cref="UntexturedElement" /> (texture cell 0, a quarter turn in the cosine/sine form, record B, whose vertex
///         2 stores a zero normal) and <see cref="WaterElement" /> (flags 0x0081). Every non-water element stores 1 at
///         <c>+0x08</c>, which is what makes the world an Xbox one (spec 4).
///     </para>
///     <para>
///         Each record is a 64 x 64 quad of four 16-byte vertices (spec 7.2: SHORT3 position, NORMSHORT3 normal (0, 0,
///         32767), NORMSHORT2 UV) under the five-index strip 0, 1, 2, 3, 3: triangle (0, 1, 2) agrees with the +Z normals,
///         (1, 2, 3) is wound against them and (2, 3, 3) repeats an index, a stitch (spec 7.3). A triangle-list reading of
///         the same buffer keeps only (0, 1, 2). Vertex 1 stores U = <see cref="ProbeU" />, so its document u is
///         <see cref="ProbeU" /> x 32 / (32767 x 24) on the 24-wide texture (spec 7.4: the power-of-two texture is 32
///         wide) and <see cref="ProbeU" /> / 32767 on the 16-wide one.
///     </para>
///     <para>
///         The world is tiled with zero padding only and ends where the last vertex block ends: the header, 16 raw bytes
///         at 0xB8, a one-leaf kd-tree, the elements, the two 128-byte-aligned mesh records, the water record, the texture
///         cell table, the two index buffers and the two vertex blocks (spec 3.2's Xbox order).
///     </para>
/// </remarks>
internal static class BosLevelSceneXboxFixture
{
    /// <summary>The directory code and file stem.</summary>
    public const string Code = "TSX";

    /// <summary>The long name: the level record's key is its name hash, and its pack is <c>testx_1a.tex</c>.</summary>
    public const string LongName = "TESTX_1a";

    /// <summary>The element named by rotation code 0, textured 24 x 16.</summary>
    public const int TexturedElement = 0;

    /// <summary>The element whose rotation code 1 mirrors x, textured 16 x 16.</summary>
    public const int MirroredElement = 1;

    /// <summary>The element naming texture cell 0.</summary>
    public const int UntexturedElement = 2;

    /// <summary>The water element.</summary>
    public const int WaterElement = 3;

    /// <summary>The first texture cell.</summary>
    public const int Cell = BosWorldTextureFixture.FirstCell;

    /// <summary>The first descriptor's offset in the chunk (0x40).</summary>
    public const int FirstDescriptor = 0x40;

    /// <summary>The second descriptor's offset: 0x40 + the Xbox stride 0x38.</summary>
    public const int SecondDescriptor = 0x78;

    /// <summary>The first texture's width (not a power of two: the engine's texture is 32 wide).</summary>
    public const int FirstWidth = 24;

    /// <summary>The stored u of record vertex 1.</summary>
    public const int ProbeU = 12288;

    /// <summary>The water element's stored z (quarter units): the quad lies at 120 / 4 = 30.</summary>
    public const short WaterZ = 120;

    /// <summary>The water palette entry 0's stored alpha (the tRNS the water PNG carries).</summary>
    public const byte WaterAlpha = 240;

    /// <summary>
    ///     The water texture's header flags: palettized (0x4000), bit 0x08 clear, so the loader boosts its palette.
    /// </summary>
    public const uint WaterFlags = 0x4044;

    /// <summary>The level file's path.</summary>
    public const string DataFilePath = "resx/c1/" + Code + "/" + Code + ".ddf";

    /// <summary>The level clump's path.</summary>
    public const string LevelClumpPath = "resx/c1/" + Code + "/" + Code + ".clp";

    /// <summary>The texture clump's path.</summary>
    public const string TextureClumpPath = "resx/c1/" + Code + "/" + Code + "_T.clp";

    /// <summary>The strip both records draw: (0, 1, 2), (1, 2, 3), and the stitch (2, 3, 3).</summary>
    public static IReadOnlyList<ushort> Strip { get; } = [0, 1, 2, 3, 3];

    /// <summary>The level record's key.</summary>
    public static uint LevelKey => BosNameHash.Compute(LongName);

    /// <summary>The level as path to bytes, the paths spelled as the Xbox disc spells them.</summary>
    /// <param name="withWorld">False leaves the world out of the level clump, as the Xbox disc does for LAB_2b.</param>
    /// <param name="waterFlags">
    ///     The water texture's header flags (<see cref="WaterFlags" />; with bit 0x08 the loader keeps its colors).
    /// </param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files(bool withWorld = true, uint waterFlags = WaterFlags)
    {
        var (pack, cells) = Pack(Chunk());
        var level = new List<BosClumpFixture.Entry>
        {
            new(BosLevelFixture.PlacementTag, BosLevelSceneFixture.PlacementList(BosLevelSceneFixture.Placements)),
            new(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
            new(BosLevelFixture.VoiceTag, [13, 14]),
            new(BosLevelFixture.WaterTag, WaterTexture(waterFlags))
        };
        if (withWorld)
        {
            level.Insert(0, new BosClumpFixture.Entry(BosLevelFixture.WorldTag, World(cells)));
        }

        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [DataFilePath] = DataFile(),
            [LevelClumpPath] = BosClumpFixture.Build(256, level, "c1/" + Code + "/" + Code + ".clp"),
            [TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("testx_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("testx_1a.tex"), pack)
            ], "testx_1a.vat\0ets/levels/TESTX_1a/TESTX_1a.vat")
        };
    }

    /// <summary>The level file: the level record, then the S4 fixture's class-0 record.</summary>
    /// <returns>The <c>.ddf</c> bytes.</returns>
    public static byte[] DataFile()
    {
        return BosLevelFixture.DataFile(
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(LevelKey, [])),
            BosLevelFixture.Record(BosLevelFixture.Plain(0, BosLevelSceneFixture.ActorKey, 24)));
    }

    /// <summary>
    ///     The texture chunk at the Xbox stride: a 24 x 16 descriptor (two blocks) and a 16 x 16 one over one palette block
    ///     of 256 distinct colors (alpha 0xFE) under the raw-byte code.
    /// </summary>
    /// <returns>The chunk bytes.</returns>
    public static byte[] Chunk()
    {
        var b = new ChunkBuilder(BosPlatform.Xbox, 2);
        b.SetDescriptor(0, FirstWidth, 16);
        b.SetDescriptor(1, 16, 16);
        var palette = b.Append(PaletteBlock(DistinctColours(_ => 0xFE),
            new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode));
        var left = b.Append(RawBlock(i => i));
        var right = b.Append(RawBlock(i => 255 - i));
        var single = b.Append(RawBlock(i => i ^ 0x55));
        b.AppendDataArea(0, palette, new Group(0, 0, 1, 0, left, right));
        b.AppendDataArea(1, palette, new Group(0, 0, 0, 0, single));
        return b.Build();
    }

    /// <summary>
    ///     A 16 x 16 Xbox P8 texture (BosXboxTexture: u16 width, height, u32 flags (<see cref="WaterFlags" /> unless given),
    ///     u32 data offset 0x38, a 1,024-byte RGBA palette, then the indices): every texel is entry 0, (10, 20, 30) with alpha
    ///     <see cref="WaterAlpha" />; entry i above 0 is (i, 0, 0) with alpha 0xFE.
    /// </summary>
    /// <param name="flags">The header flags.</param>
    /// <returns>The texture bytes.</returns>
    public static byte[] WaterTexture(uint flags = WaterFlags)
    {
        var b = new byte[0x38 + 1024 + 16 * 16];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 16);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 16);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), flags);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 0x38);
        for (var i = 0; i < 256; i++)
        {
            var color = i == 0 ? ((uint)WaterAlpha << 24) | 0x1E140Au : 0xFE000000u | (uint)i;
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x38 + 4 * i), color);
        }

        return b;
    }

    /// <summary>One record's four vertices (see the type remarks), with vertex <paramref name="zeroNormal" /> storing a zero normal.</summary>
    /// <param name="zeroNormal">The vertex whose normal is zero, or -1 for none.</param>
    /// <returns>The vertex block: the u32 length 64, then 4 x 16 bytes.</returns>
    public static byte[] VertexBlock(int zeroNormal = -1)
    {
        short[][] positions = [[0, 0, 0], [64, 0, 0], [0, 64, 0], [64, 64, 0]];
        short[][] uvs = [[0, 0], [ProbeU, 0], [0, 32767], [ProbeU, 32767]];
        var b = new byte[4 + 16 * positions.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)(16 * positions.Length));
        for (var v = 0; v < positions.Length; v++)
        {
            var at = 4 + 16 * v;
            for (var k = 0; k < 3; k++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at + 2 * k), positions[v][k]);
            }

            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at + 10), (short)(v == zeroNormal ? 0 : 32767));
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at + 12), uvs[v][0]);
            BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(at + 14), uvs[v][1]);
        }

        return b;
    }

    /// <summary>The world section (see the type remarks).</summary>
    /// <param name="cells">The pack's cells (<see cref="BosWorldTextureFixture.Pack" />).</param>
    /// <returns>The section bytes.</returns>
    public static byte[] World(IReadOnlyList<BosWorldTextureCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var blockA = VertexBlock();
        var blockB = VertexBlock(2);
        var at = BosWorldHeader.AreaLength;
        var regionB8 = at;
        at += 16;
        var kd = at;
        at += 2 + 2 * 4;
        var elements = Align(at, 16);
        at = elements + 4 * BosWorldElement.Length;
        var recordA = Align(at, 128);
        var recordB = recordA + 128;
        at = recordB + BosWorldPayloads.XboxMeshRecordLength;
        var water = Align(at, 16);
        at = water + BosWorldWaterRecord.Length;
        var cellTable = Align(at, 4);
        at = cellTable + cells.Count * BosWorldFile.TextureCellEntryLength;
        var indicesA = Align(at, 4);
        var indicesB = indicesA + 2 * Strip.Count + 2;
        var verticesA = Align(indicesB + 2 * Strip.Count, 4);
        var verticesB = verticesA + blockA.Length;
        var w = new byte[verticesB + blockB.Length];

        BosWorldFixture.WriteI32(w, 0x00, 4);
        BosWorldFixture.WriteI32(w, 0x04, kd);
        BosWorldFixture.WriteI32(w, 0x18, regionB8);
        BosWorldFixture.WriteI32(w, 0x20, regionB8);
        BosWorldFixture.WriteI32(w, 0x24, elements);
        BosWorldFixture.WriteI32(w, 0x28, -1);
        BosWorldFixture.WriteI32(w, 0x2C, -1);
        BosWorldFixture.WriteI32(w, 0x38, regionB8);
        BosWorldFixture.WriteI32(w, 0x4C, regionB8);
        BosWorldFixture.WriteI32(w, 0x54, regionB8);
        BosWorldFixture.WriteI32(w, 0x58, cells[0].CellNumber);
        BosWorldFixture.WriteI32(w, 0x5C, cells[^1].CellNumber);
        BosWorldFixture.WriteI32(w, 0x60, 3);
        BosWorldFixture.WriteI32(w, 0x64, cellTable);
        BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(0x68), 720f);
        for (var i = 0; i < 16; i++)
        {
            w[regionB8 + i] = (byte)(0xA0 + i);
        }

        BosWorldFixture.WriteU16(w, kd, 4);
        for (var i = 0; i < 4; i++)
        {
            BosWorldFixture.WriteU16(w, kd + 2 + 2 * i, (ushort)i);
        }

        WriteElement(w, elements, new ElementFields
        {
            Payload = recordA, Word08 = 1, Min = [10, 20, 3], Max = [26, 36, 3], Descriptor = FirstDescriptor,
            CellIndex = Cell, Position = [40, 80, 12], Flags = BosWorldElement.AxisAlignedFlag
        });
        WriteElement(w, elements + BosWorldElement.Length, new ElementFields
        {
            Payload = recordA, Word08 = 1, Min = [-66, 10, 2], Max = [-50, 26, 2], Descriptor = SecondDescriptor,
            CellIndex = Cell, Position = [200, 40, 8], Flags = BosWorldElement.AxisAlignedFlag, Word3E = 1
        });
        WriteElement(w, elements + 2 * BosWorldElement.Length, new ElementFields
        {
            Payload = recordB, Word08 = 1, Min = [-24, 4, 1], Max = [-8, 20, 1], Position = [16, 32, 4],
            Flags = BosWorldElement.CosineSineFlag, Word40 = 32767
        });
        WriteElement(w, elements + 3 * BosWorldElement.Length, new ElementFields
        {
            Payload = water, Word08 = 0, Min = [100.2f, 200.4f, 30f], Max = [220.2f, 320.4f, 30f],
            Position = [0, 0, WaterZ], Flags = BosWorldElement.WaterFlag | BosWorldElement.AxisAlignedFlag
        });
        WriteRecord(w, recordA, verticesA, indicesA);
        WriteRecord(w, recordB, verticesB, indicesB);
        for (var i = 0; i < Strip.Count; i++)
        {
            BosWorldFixture.WriteU16(w, indicesA + 2 * i, Strip[i]);
            BosWorldFixture.WriteU16(w, indicesB + 2 * i, Strip[i]);
        }

        blockA.CopyTo(w, verticesA);
        blockB.CopyTo(w, verticesB);
        for (var k = 0; k < 4; k++)
        {
            BosWorldFixture.WriteU16(w, water + 2 * k, 0xFFFF);
        }

        w.AsSpan(water + 16, BosWorldWaterRecord.Length - 16).Fill(0x77);
        for (var i = 0; i < cells.Count; i++)
        {
            BosWorldFixture.WriteI32(w, cellTable + 8 * i, cells[i].Offset);
            BosWorldFixture.WriteI32(w, cellTable + 8 * i + 4, cells[i].Size);
        }

        return w;
    }

    private static void WriteRecord(byte[] w, int at, int vertices, int indices)
    {
        BosWorldFixture.WriteI32(w, at, vertices);
        BosWorldFixture.WriteI32(w, at + 4, 4);
        BosWorldFixture.WriteI32(w, at + 8, indices);
        BosWorldFixture.WriteI32(w, at + 12, Strip.Count);
    }

    private static int Align(int value, int unit)
    {
        return (value + unit - 1) / unit * unit;
    }

    private static void WriteElement(byte[] w, int at, ElementFields e)
    {
        BosWorldFixture.WriteI32(w, at, e.Payload);
        BosWorldFixture.WriteI32(w, at + 8, e.Word08);
        for (var k = 0; k < 3; k++)
        {
            BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(at + 0x10 + 4 * k), e.Min[k]);
            BinaryPrimitives.WriteSingleLittleEndian(w.AsSpan(at + 0x20 + 4 * k), e.Max[k]);
            BinaryPrimitives.WriteInt16LittleEndian(w.AsSpan(at + 0x36 + 2 * k), e.Position[k]);
        }

        BosWorldFixture.WriteI32(w, at + 0x30, e.Descriptor);
        BinaryPrimitives.WriteInt16LittleEndian(w.AsSpan(at + 0x34), e.CellIndex);
        BosWorldFixture.WriteU16(w, at + 0x3C, e.Flags);
        BosWorldFixture.WriteU16(w, at + 0x3E, e.Word3E);
        BosWorldFixture.WriteU16(w, at + 0x40, e.Word40);
    }

    /// <summary>An element's stored fields.</summary>
    private sealed class ElementFields
    {
        public required int Payload { get; init; }

        public required int Word08 { get; init; }

        public required float[] Min { get; init; }

        public required float[] Max { get; init; }

        public int Descriptor { get; init; }

        public short CellIndex { get; init; }

        public required short[] Position { get; init; }

        public required ushort Flags { get; init; }

        public ushort Word3E { get; init; }

        public ushort Word40 { get; init; }
    }
}
