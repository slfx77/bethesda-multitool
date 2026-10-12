using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel;
using static BethesdaMultitool.Tests.Core.Formats.BrotherhoodOfSteel.BosWorldTextureFixture;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     A minimal synthetic PS2 level for the S4 scene reader, laid out as docs/formats/bos-level-worlds.md describes a
///     disc's (sections 1 to 14): <c>DATA/C1/TST/TST.DDF</c> (a class-8 level record keyed by the long name
///     <see cref="LongName" /> and a class-0 record keyed by <see cref="ActorName" />), <c>TST.CLP</c> (256-byte pages:
///     the world, the placement list, a script, a voice directory and a decodable 16 x 16 PS2 water <c>.tex</c>) and
///     <c>TST_T.CLP</c> (4,096-byte pages: the texture pack <c>test_1a.tex</c> and the authoring strings naming the long
///     name). Every byte is written here from the spec's layouts and the S1 to S3 fixtures, never read back from the code
///     under test.
/// </summary>
/// <remarks>
///     The world holds four elements: <see cref="TexturedElement" /> (rotation code 0, descriptor 0x40),
///     <see cref="MirroredElement" /> (rotation code 1, x mirrored, determinant -1, descriptor 0x80; both name packet A),
///     <see cref="UntexturedElement" /> (texture cell 0, the cosine/sine form of a quarter turn, packet B, whose pool vertex
///     2 stores a zero normal) and <see cref="WaterElement" /> (flags 0x0081, bounds (100.2, 200.4) to (220.2, 320.4),
///     position z 120). Each packet is the retail prologue and one program-70 batch: a 64 x 64 quad of four pool vertices
///     whose strip keeps two triangles, the first agreeing with the +Z normals and the second wound against them. The
///     placement list names Player1, charAmbient_Light, the class-0 record and a name that keys nothing.
/// </remarks>
internal static class BosLevelSceneFixture
{
    /// <summary>The directory code and file stem.</summary>
    public const string Code = "TST";

    /// <summary>The chapter directory.</summary>
    public const string Chapter = "C1";

    /// <summary>The long name: the level record's key is its name hash.</summary>
    public const string LongName = "TEST_1a";

    /// <summary>The class-0 record's name.</summary>
    public const string ActorName = "test_actor";

    /// <summary>The element named by rotation code 0, textured.</summary>
    public const int TexturedElement = 0;

    /// <summary>The element whose rotation code 1 mirrors x.</summary>
    public const int MirroredElement = 1;

    /// <summary>The element naming texture cell 0.</summary>
    public const int UntexturedElement = 2;

    /// <summary>The water element.</summary>
    public const int WaterElement = 3;

    /// <summary>The first texture cell.</summary>
    public const int Cell = BosWorldTextureFixture.FirstCell;

    /// <summary>The textured elements' descriptor offsets in the chunk (0x40 stride on the PS2).</summary>
    public const int FirstDescriptor = 0x40;

    /// <summary>The second descriptor.</summary>
    public const int SecondDescriptor = 0x80;

    /// <summary>The water element's stored z (quarter units): the quad lies at 120 / 4 = 30.</summary>
    public const short WaterZ = 120;

    /// <summary>The level file's path.</summary>
    public const string DataFilePath = "DATA/" + Chapter + "/" + Code + "/" + Code + ".DDF";

    /// <summary>The level clump's path.</summary>
    public const string LevelClumpPath = "DATA/" + Chapter + "/" + Code + "/" + Code + ".CLP";

    /// <summary>The texture clump's path.</summary>
    public const string TextureClumpPath = "DATA/" + Chapter + "/" + Code + "/" + Code + "_T.CLP";

    /// <summary>The placement list's entries (name, angle, x, y, z, properties), in list order.</summary>
    public static IReadOnlyList<Placement> Placements { get; } =
    [
        new("Player1", 1024, 10f, 20f, 30f, ["team=1"]),
        new("charAmbient_Light", 0, 0.5f, 0.25f, 0.125f, []),
        new(ActorName, -2048, 40f, 50f, 60f, ["weapon=none", "}"]),
        new("nowhere_name", 0, 1f, 2f, 3f, [])
    ];

    /// <summary>The level record's key.</summary>
    public static uint LevelKey => BosNameHash.Compute(LongName);

    /// <summary>The class-0 record's key.</summary>
    public static uint ActorKey => BosNameHash.Compute(ActorName);

    /// <summary>The level as path to bytes, the paths spelled as the PS2 disc spells them.</summary>
    /// <param name="levelRecords">How many class-8 records the <c>.DDF</c> holds (2 makes it a master table).</param>
    /// <returns>The files.</returns>
    public static Dictionary<string, byte[]> Files(int levelRecords = 1)
    {
        var (pack, cells) = Pack(Chunk());
        return new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [DataFilePath] = DataFile(levelRecords),
            [LevelClumpPath] = BosClumpFixture.Build(256,
            [
                new BosClumpFixture.Entry(BosLevelFixture.WorldTag, World(cells)),
                new BosClumpFixture.Entry(BosLevelFixture.PlacementTag, PlacementList(Placements)),
                new BosClumpFixture.Entry(BosLevelFixture.ScriptTag, [9, 10, 11, 12]),
                new BosClumpFixture.Entry(BosLevelFixture.VoiceTag, [13, 14]),
                new BosClumpFixture.Entry(BosLevelFixture.WaterTag, WaterTexture())
            ], "c1/" + Code + "/" + Code + ".clp"),
            [TextureClumpPath] = BosClumpFixture.Build(4096,
            [
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.hsh"), [1, 0, 0, 0]),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.tex"), pack),
                new BosClumpFixture.Entry(BosAssetHash.Compute("test_1a.vat"), new byte[16])
            ], "test_1a.vat\0ets/levels/TEST_1a/TEST_1a.vat")
        };
    }

    /// <summary>The level file: the level record(s), then the class-0 record.</summary>
    /// <param name="levelRecords">The number of class-8 records.</param>
    /// <returns>The <c>.DDF</c> bytes.</returns>
    public static byte[] DataFile(int levelRecords = 1)
    {
        var records = new List<(uint Key, byte[] Payload)>
        {
            BosLevelFixture.Record(BosLevelFixture.LevelRecord(LevelKey, []))
        };
        for (var extra = 1; extra < levelRecords; extra++)
        {
            records.Add(BosLevelFixture.Record(
                BosLevelFixture.LevelRecord(BosNameHash.Compute("OTHER_" + extra), [])));
        }

        records.Add(BosLevelFixture.Record(BosLevelFixture.Plain(0, ActorKey, 24)));
        return BosLevelFixture.DataFile([.. records]);
    }

    /// <summary>
    ///     A placement list (spec 14.1): s16 count, u16 flags, u32 pool offset; per entry a pool-relative name offset (or
    ///     -1), its s16 size 20 + 4 x (properties + 1), an s16 angle, three floats and the zero-terminated property
    ///     offsets; then the NUL-terminated strings, names first (the first at pool offset 0), the last byte a NUL.
    /// </summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The section bytes.</returns>
    public static byte[] PlacementList(IReadOnlyList<Placement> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var pool = new List<byte>();
        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);

        int Offset(string text)
        {
            if (!offsets.TryGetValue(text, out var at))
            {
                at = pool.Count;
                offsets[text] = at;
                pool.AddRange(Encoding.Latin1.GetBytes(text));
                pool.Add(0);
            }

            return at;
        }

        var names = entries.Select(entry => entry.Name is null ? -1 : Offset(entry.Name)).ToList();
        var properties = entries.Select(entry => entry.Properties.Select(Offset).ToList()).ToList();
        var body = new List<byte>();
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = new byte[20 + 4 * (properties[i].Count + 1)];
            BinaryPrimitives.WriteInt32LittleEndian(entry, names[i]);
            BinaryPrimitives.WriteInt16LittleEndian(entry.AsSpan(4), (short)entry.Length);
            BinaryPrimitives.WriteInt16LittleEndian(entry.AsSpan(6), entries[i].Angle);
            BinaryPrimitives.WriteSingleLittleEndian(entry.AsSpan(8), entries[i].X);
            BinaryPrimitives.WriteSingleLittleEndian(entry.AsSpan(12), entries[i].Y);
            BinaryPrimitives.WriteSingleLittleEndian(entry.AsSpan(16), entries[i].Z);
            for (var k = 0; k < properties[i].Count; k++)
            {
                BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(20 + 4 * k), properties[i][k]);
            }

            body.AddRange(entry);
        }

        var header = new byte[8];
        BinaryPrimitives.WriteInt16LittleEndian(header, (short)entries.Count);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), 0x0001);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), 8 + body.Count);
        return [.. header, .. body, .. pool];
    }

    /// <summary>
    ///     The texture chunk: two 16 x 16 descriptors (0x40 and 0x80) over one palette block of 256 distinct colors (alpha
    ///     0x80) under the raw-byte code, the first holding texels i, the second 255 - i.
    /// </summary>
    /// <returns>The chunk bytes.</returns>
    public static byte[] Chunk()
    {
        var b = new ChunkBuilder(BosPlatform.Ps2, 2);
        b.SetDescriptor(0, 16, 16);
        b.SetDescriptor(1, 16, 16);
        var palette = b.Append(PaletteBlock(DistinctColours(_ => 0x80),
            new byte[BosWorldTexturePalette.ContextTableLength], RawByteCode));
        var first = b.Append(RawBlock(i => i));
        var second = b.Append(RawBlock(i => 255 - i));
        b.AppendDataArea(0, palette, new Group(0, 0, 0, 0, first));
        b.AppendDataArea(1, palette, new Group(0, 0, 0, 0, second));
        return b.Build();
    }

    /// <summary>One packet: the retail prologue and one program-70 batch over a 64 x 64 quad (see the type remarks).</summary>
    /// <param name="normals">The four stored normals, or null for (0, 0, 127) each.</param>
    /// <returns>The packet bytes, whole qwords.</returns>
    public static byte[] Packet(IReadOnlyList<int[]>? normals = null)
    {
        return new BosVifPacketBuilder().Prologue().WorldBatch(new BosVifTestBatch
        {
            Positions = [[0, 0, 0], [64, 0, 0], [0, 64, 0], [64, 64, 0]],
            Normals = normals,
            Triples = [[0, 0, 0], [3, 3, 3], [6, 6, 6], [9, 9, 9]],
            Nloop = 4
        }).Build();
    }

    /// <summary>
    ///     The world section: the header, 16 raw bytes at 0xB8, a one-leaf kd-tree naming all four elements, the elements,
    ///     packet A, packet B, the water record and the texture cell table; no ground, shadow mask, groups or automap.
    /// </summary>
    /// <param name="cells">The pack's cells (<see cref="BosWorldTextureFixture.Pack" />).</param>
    /// <returns>The section bytes.</returns>
    public static byte[] World(IReadOnlyList<BosWorldTextureCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        var packetA = Packet();
        var packetB = Packet([[0, 0, 127], [0, 0, 127], [0, 0, 0], [0, 0, 127]]);
        var at = BosWorldHeader.AreaLength;
        var regionB8 = at;
        at += 16;
        var kd = at;
        at += 2 + 2 * 4;
        var elements = Align(at, 16);
        at = elements + 4 * BosWorldElement.Length;
        var a = Align(at, 16);
        at = a + packetA.Length;
        var bPacket = Align(at, 16);
        at = bPacket + packetB.Length;
        var water = Align(at, 16);
        at = water + BosWorldWaterRecord.Length;
        var cellTable = Align(at, 4);
        at = cellTable + cells.Count * BosWorldFile.TextureCellEntryLength;
        var w = new byte[at];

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
        BosWorldFixture.WriteI32(w, 0x60, 2);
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

        var quads = packetA.Length / 16;
        WriteElement(w, elements, new ElementFields
        {
            Payload = a, Qwords = quads, Min = [10, 20, 3], Max = [26, 36, 3], Descriptor = FirstDescriptor,
            CellIndex = Cell, Position = [40, 80, 12], Flags = BosWorldElement.AxisAlignedFlag
        });
        WriteElement(w, elements + BosWorldElement.Length, new ElementFields
        {
            Payload = a, Qwords = quads, Min = [-66, 10, 2], Max = [-50, 26, 2], Descriptor = SecondDescriptor,
            CellIndex = Cell, Position = [200, 40, 8], Flags = BosWorldElement.AxisAlignedFlag, Word3E = 1
        });
        WriteElement(w, elements + 2 * BosWorldElement.Length, new ElementFields
        {
            Payload = bPacket, Qwords = packetB.Length / 16, Min = [-24, 4, 1], Max = [-8, 20, 1],
            Position = [16, 32, 4], Flags = BosWorldElement.CosineSineFlag, Word40 = 32767
        });
        WriteElement(w, elements + 3 * BosWorldElement.Length, new ElementFields
        {
            Payload = water, Qwords = 0, Min = [100.2f, 200.4f, 30f], Max = [220.2f, 320.4f, 30f],
            Position = [0, 0, WaterZ], Flags = BosWorldElement.WaterFlag | BosWorldElement.AxisAlignedFlag
        });
        packetA.CopyTo(w, a);
        packetB.CopyTo(w, bPacket);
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

    /// <summary>
    ///     A decodable PS2 <c>.tex</c> (the S0 texture shape): 16 x 16 PSMT8, flags 0x14, the GIF offset 0x80, a CLUT
    ///     transfer (16 x 16 PSMCT32, logical entry i at its CSM1 slot) and an index transfer (8 x 8 PSMCT32) of zeros, so
    ///     every texel is logical entry 0: (10, 20, 30) with alpha 0x40 (half of the GS's 0x80).
    /// </summary>
    /// <returns>The texture bytes.</returns>
    public static byte[] WaterTexture()
    {
        var clut = new byte[1024];
        for (var i = 0; i < 256; i++)
        {
            var slot = (i & ~0x18) | ((i & 8) << 1) | ((i & 16) >> 1);
            var color = i == 0 ? 0x401E140Au : 0x80000000u | (uint)i;
            BinaryPrimitives.WriteUInt32LittleEndian(clut.AsSpan(slot * 4), color);
        }

        byte[] payload = [.. Transfer(16, 16, clut), .. Transfer(8, 8, new byte[256])];
        var b = new byte[BosTexture.HeaderLength + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(b, 16);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), 20);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(6), (ushort)(payload.Length / 16));
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x0C), 0x7664C2);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0x10), 0x80);
        payload.CopyTo(b, BosTexture.HeaderLength);
        return b;
    }

    /// <summary>A GS upload: an A+D packet (BITBLTBUF DBW 1 PSMCT32, TRXPOS 0, TRXREG w x h, TRXDIR 0) and an IMAGE packet.</summary>
    private static byte[] Transfer(int width, int height, byte[] data)
    {
        var registers = new (int Register, ulong Value)[]
        {
            (0x50, 1UL << 48), (0x51, 0), (0x52, (uint)width | ((ulong)(uint)height << 32)), (0x53, 0)
        };
        var ad = new byte[16 + 16 * registers.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(ad, (ulong)registers.Length | (1UL << 15) | (1UL << 60));
        BinaryPrimitives.WriteUInt64LittleEndian(ad.AsSpan(8), 0xE);
        for (var i = 0; i < registers.Length; i++)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(ad.AsSpan(16 + 16 * i), registers[i].Value);
            ad[16 + 16 * i + 8] = (byte)registers[i].Register;
        }

        var image = new byte[16 + data.Length];
        BinaryPrimitives.WriteUInt64LittleEndian(image, (ulong)(data.Length / 16) | (1UL << 15) | (2UL << 58));
        data.CopyTo(image, 16);
        return [.. ad, .. image];
    }

    private static int Align(int value, int unit)
    {
        return (value + unit - 1) / unit * unit;
    }

    private static void WriteElement(byte[] w, int at, ElementFields e)
    {
        BosWorldFixture.WriteI32(w, at, e.Payload);
        BosWorldFixture.WriteI32(w, at + 8, e.Qwords);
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

    /// <summary>One placement-list entry.</summary>
    internal sealed record Placement(string? Name, short Angle, float X, float Y, float Z, string[] Properties);

    /// <summary>An element's stored fields.</summary>
    private sealed class ElementFields
    {
        public required int Payload { get; init; }

        public required int Qwords { get; init; }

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
