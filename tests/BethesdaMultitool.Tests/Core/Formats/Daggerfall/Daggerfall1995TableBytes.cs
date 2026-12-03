using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     An independent writer of the 1995 demos' region tables (MAPTABLE, MAPINDEX, MAPPITEM and MAPDITEM with a
///     three-digit suffix) and their Z.CFG, for the DF95-REGION-TABLES tests, restated from the layout the format read
///     documents (TestOutput/format-census-20261202/reads/df-1995-map-tables) and sharing no code with the reader: all
///     little-endian; MAPTABLE a u32 count and two u32 words an entry; MAPINDEX a u32 count and per record an i32 key,
///     u16 indices and 0xFFFF; MAPPITEM count x u32 offsets from count x 4, then per record a u32 door count, 6 bytes a
///     door, the 112-byte header (X +7, Z +15, flags +19, table index +27, 0xFFFF +29, serial u32 +31 = location id
///     &lt;&lt; 16 | 1, name +71, W +95, H +96, type +97, next serial +100, buildings i16 +102, heap word +104), 26
///     bytes a building, a u16 name letter and the W x H arrays A, B and C; MAPDITEM a u32 count, 8 bytes an entry (u32
///     offset from the table's end, u16 1, u16 exterior location id), then per record a u32 door count, doors, the
///     header (dungeon flags 0, u16 +39 = 1, u16 +41 the exterior id), a 10-byte dungeon header whose byte +3 is the
///     block count and 4-byte blocks (i8 x, i8 z, u16 word). <see cref="Shape" /> bends one rule at a time for the
///     controls.
/// </summary>
internal static class Daggerfall1995TableBytes
{
    /// <summary>The standard fixture's region (so neither the demos' 58 nor 0 can be hard-coded).</summary>
    public const int Region = 7;

    /// <summary>The standard fixture's startMap (the N block counter starts here).</summary>
    public const int StartMap = 5;

    /// <summary>The standard fixture's dungeon location id.</summary>
    public const ushort DungeonLocationId = 2009;

    /// <summary>One building, 26 bytes.</summary>
    internal sealed record Building(ushort Word0, ushort Word18, short Word20, ushort LocationId, byte Type,
        byte Quality);

    /// <summary>One exterior: its MAPTABLE entry and its MAPPITEM record.</summary>
    internal sealed record Exterior(string Name, int X, int Z, byte Width, byte Height, int Type, bool Bit25,
        ushort LocationId, ushort NameLetter, byte[] Templates, byte[] Numbers, byte[] Characters)
    {
        /// <summary>The doors (six bytes each, 0xD0 + d).</summary>
        public int Doors { get; init; }

        /// <summary>The buildings.</summary>
        public IReadOnlyList<Building> Buildings { get; init; } = [];

        /// <summary>The header's building count when not the list's (a negative count's control).</summary>
        public short? BuildingCount { get; init; }

        /// <summary>The header's 24 name bytes when not the name's (a control byte's test).</summary>
        public byte[]? RawName { get; init; }

        /// <summary>The header's X when not the MAPTABLE entry's (the MAPTABLE position row's test).</summary>
        public int? HeaderX { get; init; }
    }

    /// <summary>One dungeon block.</summary>
    internal sealed record Block(sbyte X, sbyte Z, ushort Word);

    /// <summary>One MAPDITEM dungeon.</summary>
    internal sealed record Dungeon(ushort ExteriorLocationId, int X, int Z, ushort LocationId,
        IReadOnlyList<Block> Blocks);

    /// <summary>
    ///     A shape knob each, the standard shape by default: a control bends one to write the file a wrong reading
    ///     expects, and the reader must refuse it.
    /// </summary>
    internal sealed record Shape
    {
        /// <summary>Counts written big-endian (C1).</summary>
        public bool BigEndianCounts { get; init; }

        /// <summary>Bytes a MAPTABLE entry takes (8; C2's 6 and 10).</summary>
        public int TableStride { get; init; } = 8;

        /// <summary>Bytes the location header takes (112; C9's 111 and 113).</summary>
        public int HeaderLength { get; init; } = 112;

        /// <summary>Bytes a building takes (26; C9's 24 and 28).</summary>
        public int BuildingLength { get; init; } = 26;

        /// <summary>Bytes before the arrays (2, the name letter; C9's 0 and 4).</summary>
        public int TailFixedBytes { get; init; } = 2;

        /// <summary>W x H arrays written (3; C9's 2 and 4).</summary>
        public int TailArrays { get; init; } = 3;

        /// <summary>MAPPITEM offsets stored from the file's start rather than from count x 4 (C9, C10).</summary>
        public bool OffsetsFromFileStart { get; init; }

        /// <summary>Bytes the dungeon header takes (10; C13's 8, 12 and retail's 17).</summary>
        public int DungeonHeaderLength { get; init; } = 10;

        /// <summary>Bytes a dungeon block takes (4; C13's 3 and 5).</summary>
        public int DungeonBlockLength { get; init; } = 4;
    }

    /// <summary>
    ///     The standard fixture's exteriors (keys authored on a 7 x 5 world): 0 "Testtown" at map pixel (2, 1), 2 x 3
    ///     blocks, type 2, bit 25 clear, two buildings, letter B, its six slots naming THEF (template 37), TEMP
    ///     (template 13, C 0x03), TVRN with the letter (C bit 4, B 7), WEAP with M (C bits 5..6 = 2, B 42), then
    ///     template 40 and number 100; 1 nameless at (5, 3), 1 x 1, type 10, bit 25 set, one door and one building,
    ///     letter 0x0264, SHRI; 2 nameless at (5, 3) too, 1 x 1, type 6, letter 0x0063, TVRN with C 0x8F (bit 7
    ///     ignored).
    /// </summary>
    /// <param name="bit24">Whether exterior 0's X is 0x1009000 (bit 24 set, C5's discriminating case).</param>
    /// <returns>The exteriors in table order.</returns>
    public static List<Exterior> StandardExteriors(bool bit24 = false)
    {
        return
        [
            new Exterior("Testtown", bit24 ? 0x1009000 : 0x11000, 0x1A000, 2, 3, 2, false, 2001, 0x0042,
                [37, 13, 0, 3, 40, 16], [0, 0, 7, 42, 0, 100], [0x00, 0x03, 0x10, 0x40, 0x00, 0x00])
            {
                Buildings = [new Building(0x0123, 510, 3, 2001, 6, 4), new Building(0x0456, 0, 9, 2001, 0, 7)]
            },
            new Exterior("", 0x2B800, 0xD800, 1, 1, 10, true, 2002, 0x0264, [20], [0], [0x0F])
            {
                Doors = 1,
                Buildings = [new Building(0x0789, 0, 5, 2002, 17, 3)]
            },
            new Exterior("", 0x28100, 0xF000, 1, 1, 6, false, 2003, 0x0063, [0], [0], [0x8F])
        ];
    }

    /// <summary>The standard MAPINDEX: key 9 lists [0], key 26 lists [1, 2] (22 bytes).</summary>
    public static List<(int Key, ushort[] Indices)> StandardIndex()
    {
        return [(9, new ushort[] { 0 }), (26, new ushort[] { 1, 2 })];
    }

    /// <summary>
    ///     The standard dungeon under exterior 1 (location id 2002): six blocks, word 0x0400 at (0, 0), 0x0000 at
    ///     (1, 0), 0x0000 at (1, 2), 0x2003 at (-1, 0), 0x0800 at (0, -1) and 0x1000 at (2, 0); with
    ///     <paramref name="extra" /> a seventh block after them.
    /// </summary>
    /// <param name="extra">A seventh block (the "A block" variant writes 0x1800 at (0, 1)), or null.</param>
    /// <returns>The dungeon.</returns>
    public static Dungeon StandardDungeon(Block? extra = null)
    {
        List<Block> blocks =
        [
            new(0, 0, 0x0400), new(1, 0, 0x0000), new(1, 2, 0x0000), new(-1, 0, 0x2003), new(0, -1, 0x0800),
            new(2, 0, 0x1000)
        ];
        if (extra is not null)
        {
            blocks.Add(extra);
        }

        return new Dungeon(2002, 0x2B800, 0xD800, DungeonLocationId, blocks);
    }

    /// <summary>The standard Z.CFG: region 7, startMap 5 (tabs), mapfile d and keys the reader ignores.</summary>
    public static string StandardConfig()
    {
        return "path\t\tarena2\r\nmapfile     d\r\nstartMap\t5\r\nregion\t\t7\r\nerr>err.out\r\n\r\n";
    }

    /// <summary>MAPTABLE: a u32 count and per exterior its two words, written at the shape's stride.</summary>
    public static byte[] MapTable(IReadOnlyList<Exterior> exteriors, Shape? shape = null)
    {
        shape ??= new Shape();
        using var stream = new MemoryStream();
        WriteCount(stream, exteriors.Count, shape);
        foreach (var exterior in exteriors)
        {
            var entry = new byte[Math.Max(8, shape.TableStride)];
            var word0 = (uint)exterior.X | (exterior.Bit25 ? 1u << 25 : 0) | ((uint)exterior.Type << 26);
            var word1 = (uint)exterior.Z | ((uint)exterior.Width << 24) | ((uint)exterior.Height << 28);
            BinaryPrimitives.WriteUInt32LittleEndian(entry, word0);
            BinaryPrimitives.WriteUInt32LittleEndian(entry.AsSpan(4), word1);
            stream.Write(entry, 0, shape.TableStride);
        }

        return stream.ToArray();
    }

    /// <summary>MAPINDEX: a u32 count, then per record its i32 key and u16 indices ended by 0xFFFF.</summary>
    public static byte[] MapIndex(IReadOnlyList<(int Key, ushort[] Indices)> records, Shape? shape = null)
    {
        shape ??= new Shape();
        using var stream = new MemoryStream();
        WriteCount(stream, records.Count, shape);
        foreach (var (key, indices) in records)
        {
            WriteInt32(stream, key);
            foreach (var index in indices)
            {
                WriteUInt16(stream, index);
            }

            WriteUInt16(stream, 0xFFFF);
        }

        return stream.ToArray();
    }

    /// <summary>MAPPITEM: the offsets (from count x 4, or from the file's start) and one record per exterior.</summary>
    public static byte[] MapPItem(IReadOnlyList<Exterior> exteriors, Shape? shape = null)
    {
        var knobs = shape ?? new Shape();
        var records = exteriors.Select((exterior, index) => PItemRecord(exterior, index, knobs)).ToList();
        var tableBytes = 4 * exteriors.Count;
        using var stream = new MemoryStream();
        var offset = 0;
        foreach (var record in records)
        {
            WriteInt32(stream, knobs.OffsetsFromFileStart ? tableBytes + offset : offset);
            offset += record.Length;
        }

        foreach (var record in records)
        {
            stream.Write(record);
        }

        return stream.ToArray();
    }

    /// <summary>MAPDITEM: a u32 count, the 8-byte entries, then the records in table order.</summary>
    public static byte[] MapDItem(IReadOnlyList<Dungeon> dungeons, Shape? shape = null)
    {
        var knobs = shape ?? new Shape();
        var records = dungeons.Select(dungeon => DItemRecord(dungeon, knobs)).ToList();
        using var stream = new MemoryStream();
        WriteCount(stream, dungeons.Count, knobs);
        var offset = 0;
        for (var i = 0; i < dungeons.Count; i++)
        {
            WriteInt32(stream, offset);
            WriteUInt16(stream, 1);
            WriteUInt16(stream, dungeons[i].ExteriorLocationId);
            offset += records[i].Length;
        }

        foreach (var record in records)
        {
            stream.Write(record);
        }

        return stream.ToArray();
    }

    /// <summary>
    ///     Writes the standard fixture's four tables (with the given dungeon and exteriors) into
    ///     <paramref name="arena2" /> as MAPTABLE.007 and siblings, and Z.CFG into its parent when
    ///     <paramref name="config" /> is not null.
    /// </summary>
    /// <param name="arena2">The data directory, created when missing.</param>
    /// <param name="config">Z.CFG's text, or null to write none.</param>
    /// <param name="exteriors">The exteriors, or null for the standard ones.</param>
    /// <param name="dungeon">The dungeon, or null for the standard one.</param>
    /// <param name="mapTable">MAPTABLE's bytes when not the exteriors' own (a refused table's test), or null.</param>
    public static void Write(string arena2, string? config, IReadOnlyList<Exterior>? exteriors = null,
        Dungeon? dungeon = null, byte[]? mapTable = null)
    {
        exteriors ??= StandardExteriors();
        Directory.CreateDirectory(arena2);
        File.WriteAllBytes(Path.Combine(arena2, "MAPTABLE.007"), mapTable ?? MapTable(exteriors));
        File.WriteAllBytes(Path.Combine(arena2, "MAPINDEX.007"), MapIndex(StandardIndex()));
        File.WriteAllBytes(Path.Combine(arena2, "MAPPITEM.007"), MapPItem(exteriors));
        File.WriteAllBytes(Path.Combine(arena2, "MAPDITEM.007"), MapDItem([dungeon ?? StandardDungeon()]));
        if (config is not null)
        {
            var parent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(Path.GetFullPath(arena2)))!;
            File.WriteAllText(Path.Combine(parent, "Z.CFG"), config, Encoding.ASCII);
        }
    }

    /// <summary>The 112-byte header of an exterior (see the type remarks), resized to the shape's length.</summary>
    private static byte[] Header(int x, int z, ushort flags, int tableIndex, ushort locationId, byte[] name,
        byte width, byte height, byte type, ushort nextSerial, short buildings, uint heapWord, int length)
    {
        var header = new byte[112];
        header[0] = 1;
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(7), x);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(15), z);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(19), flags);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(27), (ushort)tableIndex);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(29), 0xFFFF);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(31), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(33), locationId);
        name.AsSpan(0, Math.Min(24, name.Length)).CopyTo(header.AsSpan(71));
        header[95] = width;
        header[96] = height;
        header[97] = type;
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(100), nextSerial);
        BinaryPrimitives.WriteInt16LittleEndian(header.AsSpan(102), buildings);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(104), heapWord);
        var resized = new byte[length];
        header.AsSpan(0, Math.Min(length, header.Length)).CopyTo(resized);
        return resized;
    }

    private static byte[] PItemRecord(Exterior exterior, int index, Shape shape)
    {
        using var stream = new MemoryStream();
        WriteInt32(stream, exterior.Doors);
        for (var door = 0; door < exterior.Doors; door++)
        {
            stream.Write(Enumerable.Repeat((byte)(0xD0 + door), 6).ToArray());
        }

        var name = exterior.RawName ?? Encoding.ASCII.GetBytes(exterior.Name);
        stream.Write(Header(exterior.HeaderX ?? exterior.X, exterior.Z, 0x8000, index, exterior.LocationId, name,
            exterior.Width, exterior.Height, (byte)exterior.Type, (ushort)(40 + index),
            exterior.BuildingCount ?? (short)exterior.Buildings.Count, 0x00442B28u + (uint)index, shape.HeaderLength));
        foreach (var building in exterior.Buildings)
        {
            var bytes = new byte[Math.Max(26, shape.BuildingLength)];
            BinaryPrimitives.WriteUInt16LittleEndian(bytes, building.Word0);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(18), building.Word18);
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(20), building.Word20);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), building.LocationId);
            bytes[24] = building.Type;
            bytes[25] = building.Quality;
            stream.Write(bytes, 0, shape.BuildingLength);
        }

        var letter = new byte[Math.Max(2, shape.TailFixedBytes)];
        BinaryPrimitives.WriteUInt16LittleEndian(letter, exterior.NameLetter);
        stream.Write(letter, 0, shape.TailFixedBytes);
        byte[][] arrays = [exterior.Templates, exterior.Numbers, exterior.Characters, exterior.Characters];
        for (var array = 0; array < shape.TailArrays; array++)
        {
            stream.Write(arrays[array]);
        }

        return stream.ToArray();
    }

    private static byte[] DItemRecord(Dungeon dungeon, Shape shape)
    {
        using var stream = new MemoryStream();
        WriteInt32(stream, 0);
        var header = Header(dungeon.X, dungeon.Z, 0, 0, dungeon.LocationId, [], 0, 0, 0, 898, 0, 0x00442B28u, 112);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(39), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(41), dungeon.ExteriorLocationId);
        stream.Write(header);
        var dungeonHeader = new byte[shape.DungeonHeaderLength];
        dungeonHeader[3] = (byte)dungeon.Blocks.Count;
        stream.Write(dungeonHeader);
        foreach (var block in dungeon.Blocks)
        {
            var bytes = new byte[Math.Max(4, shape.DungeonBlockLength)];
            bytes[0] = (byte)block.X;
            bytes[1] = (byte)block.Z;
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), block.Word);
            stream.Write(bytes, 0, shape.DungeonBlockLength);
        }

        return stream.ToArray();
    }

    private static void WriteCount(Stream stream, int count, Shape shape)
    {
        var bytes = new byte[4];
        if (shape.BigEndianCounts)
        {
            BinaryPrimitives.WriteInt32BigEndian(bytes, count);
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes, count);
        }

        stream.Write(bytes);
    }

    private static void WriteInt32(Stream stream, int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        stream.Write(bytes);
    }

    private static void WriteUInt16(Stream stream, ushort value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, value);
        stream.Write(bytes);
    }
}
