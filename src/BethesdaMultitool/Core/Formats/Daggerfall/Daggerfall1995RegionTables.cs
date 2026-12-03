using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The three keys of a 1995 demo's Z.CFG the region tables need (DAGGER.BAT runs <c>fall.exe z.cfg</c>; FALL.EXE
///     1995-10 parses it at 0x14D43).
/// </summary>
/// <param name="Region">
///     <c>region</c>, the byte at 0x153929 that becomes the <c>%03d</c> suffix of every table name (58 in both demos).
/// </param>
/// <param name="StartMap">
///     <c>startMap</c>, the byte at 0x15392A, which is also the counter that numbers a dungeon's N blocks (0 in both
///     demos).
/// </param>
/// <param name="MapFile">
///     The first character of <c>mapfile</c>, or null without one: <c>d</c> sets 0xBD45E to 3, dungeon mode, in which
///     FALL.EXE reads MAPDITEM only; its initial 1 is exterior mode.
/// </param>
internal sealed record Daggerfall1995Config(int Region, int StartMap, char? MapFile);

/// <summary>One MAPTABLE.nnn entry: two little-endian words (FALL.EXE 1995-10 0x579BC).</summary>
/// <param name="Word0">The first word: X, bit 25 and the location type.</param>
/// <param name="Word1">The second word: Z and the block grid.</param>
internal readonly record struct Daggerfall1995TableEntry(uint Word0, uint Word1)
{
    /// <summary>X in world units, bits 0 to 24 (<c>&amp; 0x1FFFFFF</c> at 0x1750E and 0x35D18).</summary>
    public int X => (int)(Word0 & 0x1FFFFFF);

    /// <summary>Bit 25, set on every demo entry; no reader of it was found.</summary>
    public bool Bit25 => ((Word0 >> 25) & 1) != 0;

    /// <summary>The location type, bits 26 to 31 (equal to the record header's byte +97; no live reader).</summary>
    public int LocationType => (int)(Word0 >> 26);

    /// <summary>Z in world units, bits 0 to 23 (<c>&amp; 0xFFFFFF</c> at 0x17548 and 0x35D44).</summary>
    public int Z => (int)(Word1 & 0xFFFFFF);

    /// <summary>The blocks along X, bits 24 to 27 (0x17520..0x1752A).</summary>
    public int BlocksWide => (int)((Word1 >> 24) & 0xF);

    /// <summary>The blocks along Z, bits 28 to 31 (0x1755D).</summary>
    public int BlocksHigh => (int)(Word1 >> 28);
}

/// <summary>One MAPINDEX.nnn record: a map-pixel key and the MAPTABLE entries on that pixel (0x57876).</summary>
/// <param name="Key">The key, compared signed by FALL.EXE's binary search (0x17416).</param>
/// <param name="TableIndices">The MAPTABLE indices of the list, in stored order, without its 0xFFFF end.</param>
internal sealed record Daggerfall1995MapIndexEntry(int Key, IReadOnlyList<ushort> TableIndices);

/// <summary>
///     The 112-byte location header MAPPITEM and MAPDITEM records share (read as 71 + 41 bytes, 0x57AF8 and 0x57B63),
///     its fields at their offsets from the header's start, little-endian.
/// </summary>
/// <param name="Bytes">Exactly <see cref="Daggerfall1995RegionTables.HeaderBytes" /> bytes.</param>
internal sealed record Daggerfall1995Header(ReadOnlyMemory<byte> Bytes)
{
    /// <summary>Byte +0, the object kind (1; FALL.EXE tests it at 0x5817A).</summary>
    public byte Kind => Bytes.Span[0];

    /// <summary>The i32 at +7, X.</summary>
    public int X => BinaryPrimitives.ReadInt32LittleEndian(Bytes.Span[7..]);

    /// <summary>The i32 at +11, Y (FALL.EXE overwrites it at load).</summary>
    public int Y => BinaryPrimitives.ReadInt32LittleEndian(Bytes.Span[11..]);

    /// <summary>The i32 at +15, Z.</summary>
    public int Z => BinaryPrimitives.ReadInt32LittleEndian(Bytes.Span[15..]);

    /// <summary>The u16 at +19: 0x8000 for an exterior, 0 for a dungeon.</summary>
    public ushort Flags => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[19..]);

    /// <summary>The u16 at +27, the MAPTABLE index (FALL.EXE sets it again at load).</summary>
    public ushort TableIndex => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[27..]);

    /// <summary>The u16 at +29 (0xFFFF in the demos; no reader found).</summary>
    public ushort Word29 => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[29..]);

    /// <summary>The u32 at +31: the location id in its high word and a serial in its low word.</summary>
    public uint Serial => BinaryPrimitives.ReadUInt32LittleEndian(Bytes.Span[31..]);

    /// <summary>The u16 at +33, the location id (0x1778C reads it as the u32 at +31 shifted right by 16).</summary>
    public ushort LocationId => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[33..]);

    /// <summary>The u16 at +39 (1 in the demo dungeon's header, 0 in every exterior's).</summary>
    public ushort Word39 => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[39..]);

    /// <summary>The u16 at +41 (the parent exterior's location id 1002 in the demo dungeon's header).</summary>
    public ushort Word41 => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[41..]);

    /// <summary>
    ///     The name at +71, its 24 bytes read to the first NUL as Latin-1 (empty when the first byte is NUL; the bytes
    ///     after the NUL are residue and are not read).
    /// </summary>
    public string Name
    {
        get
        {
            var raw = Bytes.Span.Slice(Daggerfall1995RegionTables.NameOffset, Daggerfall1995RegionTables.NameBytes);
            var end = raw.IndexOf((byte)0);
            return Encoding.Latin1.GetString(end < 0 ? raw : raw[..end]);
        }
    }

    /// <summary>Byte +95, the blocks along X.</summary>
    public byte Width => Bytes.Span[95];

    /// <summary>Byte +96, the blocks along Z.</summary>
    public byte Height => Bytes.Span[96];

    /// <summary>Byte +97: an exterior's location type; a dungeon's encounter table index (0x5E705).</summary>
    public byte LocationType => Bytes.Span[97];

    /// <summary>The u16 at +100, the next serial; the file's value is stale (FALL.EXE sets it to 2 at load).</summary>
    public ushort NextSerial => BinaryPrimitives.ReadUInt16LittleEndian(Bytes.Span[100..]);

    /// <summary>The i16 at +102, the building count.</summary>
    public short BuildingCount => BinaryPrimitives.ReadInt16LittleEndian(Bytes.Span[102..]);

    /// <summary>The u32 at +104, the building pointer slot: a stale heap word in the file (0x00442B28, ...).</summary>
    public uint Word104 => BinaryPrimitives.ReadUInt32LittleEndian(Bytes.Span[104..]);
}

/// <summary>One 26-byte building of a MAPPITEM record (tiling only: no field of it is read in code).</summary>
/// <param name="Word0">The u16 at +0.</param>
/// <param name="Word18">The u16 at +18 (0 or 510 in the demos).</param>
/// <param name="Word20">The i16 at +20 (ascending within every demo record).</param>
/// <param name="LocationId">The u16 at +22 (the record's location id in the demos).</param>
/// <param name="Type">Byte +24, the building type (a raw number).</param>
/// <param name="Quality">Byte +25.</param>
internal readonly record struct Daggerfall1995Building(ushort Word0, ushort Word18, short Word20,
    ushort LocationId, byte Type, byte Quality);

/// <summary>A block name FALL.EXE 1995 forms, or why it forms none.</summary>
/// <param name="Name">The name, for example <c>N0000000.RDB</c> or <c>TEMPAA00.RMB</c>, or null.</param>
/// <param name="Reason">Why no name forms, or null.</param>
internal readonly record struct Daggerfall1995BlockName(string? Name, string? Reason);

/// <summary>One exterior: a MAPTABLE entry and its MAPPITEM record (0x57A9C).</summary>
/// <param name="TableIndex">The MAPTABLE index, also the MAPPITEM record index.</param>
/// <param name="Table">The MAPTABLE entry.</param>
/// <param name="RecordOffset">The record's first byte in MAPPITEM.</param>
/// <param name="DoorCount">The doors the record carries (six bytes each, kept raw).</param>
/// <param name="Header">The 112-byte location header.</param>
/// <param name="Buildings">The buildings, in stored order.</param>
/// <param name="NameLetter">The u16 after the buildings (FALL.EXE reads its low byte, 0x57EAE).</param>
/// <param name="Templates">Array A, W x H RMB template indices, row-major (slot = row x W + column).</param>
/// <param name="Numbers">Array B, W x H block numbers.</param>
/// <param name="Characters">Array C, W x H block characters.</param>
/// <param name="RmbBlocks">The RMB name of each slot, in slot order.</param>
/// <param name="MapIndexKey">The key of the first MAPINDEX record that lists the entry, or null.</param>
internal sealed record Daggerfall1995Exterior(int TableIndex, Daggerfall1995TableEntry Table, int RecordOffset,
    int DoorCount, Daggerfall1995Header Header, IReadOnlyList<Daggerfall1995Building> Buildings,
    ushort NameLetter, ReadOnlyMemory<byte> Templates, ReadOnlyMemory<byte> Numbers,
    ReadOnlyMemory<byte> Characters, IReadOnlyList<Daggerfall1995BlockName> RmbBlocks, int? MapIndexKey);

/// <summary>One 4-byte block of a MAPDITEM record: i8 x, i8 z, u16 word (0x57D48..0x57D70, 0x64B27).</summary>
/// <param name="X">The stored x.</param>
/// <param name="Z">The stored z.</param>
/// <param name="Word">The stored word.</param>
/// <param name="Number">
///     The number FALL.EXE writes into the name: for an N block the counter's value (from startMap, in table order,
///     mod 256), else 0.
/// </param>
/// <param name="Name">The RDB name, or why none forms.</param>
internal readonly record struct Daggerfall1995DungeonBlock(sbyte X, sbyte Z, ushort Word, int Number,
    Daggerfall1995BlockName Name)
{
    /// <summary>
    ///     The letter index, <c>(word &gt;&gt; 11) &amp; 7</c>, into
    ///     <see cref="Daggerfall1995RegionTables.RdbLetters" />.
    /// </summary>
    public int LetterIndex => (Word >> 11) & 7;

    /// <summary>Word bit 10, the start flag (on (0, 0) only in the demos; object parser 0x64F8F reads it).</summary>
    public bool StartFlag => (Word & 0x400) != 0;
}

/// <summary>One MAPDITEM dungeon: its table entry and its record (0x5803B, 0x57C48).</summary>
/// <param name="TableIndex">The dungeon's index in the MAPDITEM table.</param>
/// <param name="OffsetWord">The table entry's u32 record offset from the table's end.</param>
/// <param name="TableWord4">The table entry's u16 at +4 (1 in the demos; no reader found).</param>
/// <param name="ExteriorLocationId">The table entry's u16 at +6, the location id of the exterior over it.</param>
/// <param name="RecordOffset">The record's first byte in MAPDITEM.</param>
/// <param name="RecordBytes">The record's bytes, from its door count to its last block.</param>
/// <param name="DoorCount">The doors the record carries (six bytes each, kept raw).</param>
/// <param name="Header">The 112-byte location header.</param>
/// <param name="DungeonHeader">The 10-byte dungeon header (its byte +3 is the block count).</param>
/// <param name="Blocks">The blocks, in table order.</param>
internal sealed record Daggerfall1995Dungeon(int TableIndex, uint OffsetWord, ushort TableWord4,
    ushort ExteriorLocationId, int RecordOffset, ReadOnlyMemory<byte> RecordBytes, int DoorCount,
    Daggerfall1995Header Header, ReadOnlyMemory<byte> DungeonHeader, IReadOnlyList<Daggerfall1995DungeonBlock> Blocks);

/// <summary>
///     The region tables the 1995 Daggerfall demos ship in place of MAPS.BSA: MAPTABLE, MAPINDEX, MAPPITEM and MAPDITEM
///     with the three-digit suffix of Z.CFG's <c>region</c>, read as FALL.EXE 1995-10 and 1995-11-9 read them (the
///     format census read and its verification, TestOutput/format-census-20261202/reads/df-1995-map-tables), and kept
///     separate from <see cref="DaggerfallMapsFile" />, the retail layout.
/// </summary>
/// <remarks>
///     <para>
///         All four files are little-endian with no magic and no version. MAPTABLE: a u32 count, then count entries of
///         two u32 words (<see cref="Daggerfall1995TableEntry" />). MAPINDEX: a u32 count, then count VARIABLE records,
///         an i32 key and u16 MAPTABLE indices ended by 0xFFFF (6 + 2n bytes; the demos hold n = 1 everywhere, so a
///         fixed 8-byte stride also tiles them and only the code shows the variable length). MAPPITEM: count x u32
///         offsets (count = MAPTABLE's), record i at count x 4 + offset i; a record is a u32 door count, 6 bytes a
///         door, the 112-byte header, header +102 buildings of 26 bytes, a u16 name letter and three W x H byte arrays
///         (2 + 3WH tail bytes, W and H the header's +95 and +96). MAPDITEM: a u32 count, count x 8 table entries (u32
///         record offset from the table's end, u16, u16 exterior location id), then the records: a u32 door count, 6
///         bytes a door, the 112-byte header, a 10-byte dungeon header whose byte +3 is the block count, and that many
///         4-byte blocks. FALL.EXE seeks a dungeon by the low byte of its offset and only dungeon 0 is reachable; this
///         reader takes the whole word and requires every file to tile in order to its end.
///     </para>
///     <para>
///         Names: an RMB slot's template A from the 40-row table <see cref="RmbTemplates" /> (0xCF5E8), its 5th
///         character the name letter when C bit 4 is set, else <c>A</c>, its 6th <c>"ALMS"[(C &gt;&gt; 5) &amp; 3]</c>,
///         its 7th and 8th B as two digits (0x57E7A). The TEMP variant branch is dead in 1995 (it compares the array
///         pointer), so a TEMP block takes the plain digits, and row 37 is THEF where retail's table has THIE. An RDB
///         block's letter is <c>"NWLAB"[(word &gt;&gt; 11) &amp; 7]</c> (0xD3C04); an N block (letter index 0) takes
///         the counter byte that Z.CFG's startMap set, which FALL.EXE then increments (0x64B52..0x64B57), and every
///         other letter takes 0; the name is <c>%c%07d.RDB</c>. The word's bits 0 to 9 (retail's block number) are
///         not read. Every dungeon is numbered as if it were the one loaded, from startMap (FALL.EXE loads only dungeon
///         0 and zeroes the counter after it, 0x58128).
///     </para>
///     <para>
///         Refused, each with an <see cref="InvalidDataException" /> naming the file and the failed equation: a file
///         that does not tile, a MAPTABLE count above <see cref="MaximumTableEntries" />, a MAPINDEX list without its
///         0xFFFF end, keys that do not ascend, an index at or past the MAPTABLE count, a negative building count and a
///         name holding a byte below 0x20 or 0x7F before its NUL. Kept raw and not refused: the header's +27 against
///         the table index, its X, Z, W, H and type against MAPTABLE's, the stale words and C bit 7. A block name that
///         cannot form (a letter index of 5 to 7, a template of 40 or more, a number of 100 or more, a name letter that
///         is no printable character) is a <see cref="Daggerfall1995BlockName" /> with its reason.
///     </para>
/// </remarks>
internal sealed class Daggerfall1995RegionTables
{
    /// <summary>The configuration beside ARENA2 that names the region (DAGGER.BAT: <c>fall.exe z.cfg</c>).</summary>
    public const string ConfigFileName = "Z.CFG";

    /// <summary>The dungeon's name: FALL.EXE copies it from 0xB8E31 at 0x580E9 (1995-10); MAPDITEM has none.</summary>
    public const string DungeonName = "Jagadha";

    /// <summary>The RDB letters, indexed by <c>(word &gt;&gt; 11) &amp; 7</c> (the table at 0xD3C04).</summary>
    public const string RdbLetters = "NWLAB";

    /// <summary>The MAPTABLE table name's prefix.</summary>
    public const string MapTablePrefix = "MAPTABLE.";

    /// <summary>The MAPINDEX table name's prefix.</summary>
    public const string MapIndexPrefix = "MAPINDEX.";

    /// <summary>The MAPPITEM table name's prefix.</summary>
    public const string MapPItemPrefix = "MAPPITEM.";

    /// <summary>The MAPDITEM table name's prefix.</summary>
    public const string MapDItemPrefix = "MAPDITEM.";

    /// <summary>Bytes a MAPTABLE entry takes: two u32 words (0x579BC reads count x 8).</summary>
    public const int TableEntryBytes = 8;

    /// <summary>Bytes a door takes in a MAPPITEM or MAPDITEM record (0x57ABF..0x57AE0).</summary>
    public const int DoorBytes = 6;

    /// <summary>Bytes of the location header (read as 71 + 41, 0x57AF8 and 0x57B63).</summary>
    public const int HeaderBytes = 112;

    /// <summary>The name's offset in the location header (VERIFY C11: +70 and +72 misread it).</summary>
    public const int NameOffset = 71;

    /// <summary>The name's field length in the location header.</summary>
    public const int NameBytes = 24;

    /// <summary>Bytes a building takes in a MAPPITEM record (0x57B9B..0x57BCD).</summary>
    public const int BuildingBytes = 26;

    /// <summary>Bytes of a MAPDITEM record's dungeon header (0x57D23).</summary>
    public const int DungeonHeaderBytes = 10;

    /// <summary>Bytes a MAPDITEM block takes (0x57D48..0x57D70).</summary>
    public const int DungeonBlockBytes = 4;

    /// <summary>The shift from world units to map pixels in the MAPINDEX key (0x8268B; 32,768 units a pixel).</summary>
    public const int MapPixelShift = 15;

    /// <summary>World units one exterior block spans (0x174E3; block (r, c) sits at X + 4096 c, Z + 4096 r).</summary>
    public const int ExteriorBlockUnits = 4096;

    /// <summary>World units a dungeon block spans (0x64C92..0x64CF3: X + 2,048 x, Z - 2,048 z).</summary>
    public const int DungeonBlockUnits = 2048;

    /// <summary>The largest table this reader opens: 4 MiB (Assumed; the largest demo table is 4,506 bytes).</summary>
    public const int MaximumTableBytes = 4 * 1024 * 1024;

    /// <summary>
    ///     The most MAPTABLE entries a MAPINDEX list can name: its u16 indices sit below the 0xFFFF that ends a list,
    ///     so they name entries 0 to 65,534 (the demos hold 6). A larger count is refused, which also keeps every
    ///     table index inside the 16-bit slot of a DLOC FormID.
    /// </summary>
    public const int MaximumTableEntries = 0xFFFF;

    /// <summary>The largest Z.CFG this reader opens: 64 KiB (Assumed; the demos' are 307 and 277 bytes).</summary>
    public const int MaximumConfigBytes = 64 * 1024;

    /// <summary>The search range of <see cref="AuthoredWorld" />, for width and height (VERIFY 38's range).</summary>
    public const int AuthoredWorldLimit = 2048;

    /// <summary>The size letters of an RMB name's 6th character, indexed by <c>(C &gt;&gt; 5) &amp; 3</c>.</summary>
    public const string SizeLetters = "ALMS";

    private const int DungeonBlockCountOffset = 3;
    private const int BuildingCountOffset = 102;
    private const int WidthOffset = 95;
    private const int HeightOffset = 96;
    private const byte NameLetterBit = 0x10;

    /// <summary>What separates a Z.CFG key from its value (the 1995-11-9 file uses tabs for three keys).</summary>
    private static readonly char[] ConfigSeparators = [' ', '\t', '\r'];

    private Daggerfall1995RegionTables(Daggerfall1995Config config, IReadOnlyList<Daggerfall1995Exterior> exteriors,
        IReadOnlyList<Daggerfall1995MapIndexEntry> mapIndex, IReadOnlyList<Daggerfall1995Dungeon> dungeons,
        (int Width, int Height)? authoredWorld)
    {
        Config = config;
        Exteriors = exteriors;
        MapIndex = mapIndex;
        Dungeons = dungeons;
        AuthoredWorld = authoredWorld;
    }

    /// <summary>The 40 RMB template prefixes in template order (FALL.EXE 1995 0xCF5E8, 13 bytes a row).</summary>
    public static IReadOnlyList<string> RmbTemplates { get; } =
    [
        "TVRN", "GENR", "RESI", "WEAP", "ARMR", "ALCH", "BANK", "BOOK", "CLOT", "FURN", "GEMS", "LIBR", "PAWN", "TEMP",
        "TEMP", "PALA", "FARM", "DUNG", "CAST", "MANR", "SHRI", "RUIN", "SHCK", "GRVE", "FILL", "KRAV", "KDRA", "KOWL",
        "KMOO", "KCAN", "KFLA", "KHOR", "KROS", "KWHE", "KSCA", "KHAW", "MAGE", "THEF", "DARK", "FIGH"
    ];

    /// <summary>The Z.CFG keys the tables were read under.</summary>
    public Daggerfall1995Config Config { get; }

    /// <summary>The tables' suffix, the region in three digits ("058").</summary>
    public string Suffix => Config.Region.ToString("D3", CultureInfo.InvariantCulture);

    /// <summary>The MAPTABLE file name, for example <c>MAPTABLE.058</c>.</summary>
    public string MapTableName => MapTablePrefix + Suffix;

    /// <summary>The MAPINDEX file name.</summary>
    public string MapIndexName => MapIndexPrefix + Suffix;

    /// <summary>The MAPPITEM file name.</summary>
    public string MapPItemName => MapPItemPrefix + Suffix;

    /// <summary>The MAPDITEM file name.</summary>
    public string MapDItemName => MapDItemPrefix + Suffix;

    /// <summary>The four file names, in the order MAPTABLE, MAPINDEX, MAPPITEM, MAPDITEM.</summary>
    public IReadOnlyList<string> FileNames => [MapTableName, MapIndexName, MapPItemName, MapDItemName];

    /// <summary>One exterior per MAPTABLE entry, in table order.</summary>
    public IReadOnlyList<Daggerfall1995Exterior> Exteriors { get; }

    /// <summary>The MAPINDEX records, in stored (ascending key) order.</summary>
    public IReadOnlyList<Daggerfall1995MapIndexEntry> MapIndex { get; }

    /// <summary>The MAPDITEM dungeons, in table order.</summary>
    public IReadOnlyList<Daggerfall1995Dungeon> Dungeons { get; }

    /// <summary>
    ///     The map-pixel world the MAPINDEX keys were authored on, (width, height), the unique solution of the key
    ///     equation <c>((height &lt;&lt; 15) - Z) &gt;&gt; 15) x width + (X &gt;&gt; 15) = key</c> over 1 to
    ///     <see cref="AuthoredWorldLimit" /> for both, with every keyed exterior's column below the width and its row
    ///     below the height; null when no exterior is keyed, or when no pair or several pairs solve (10 x 10 in the
    ///     demos, VERIFY 38).
    /// </summary>
    public (int Width, int Height)? AuthoredWorld { get; }

    /// <summary>
    ///     Parses Z.CFG: one <c>key value</c> pair a line, separated by spaces or tabs; keys matched without regard to
    ///     case, the last line of a key winning (Assumed: 0x14D43's comparison and order were not read); a line with no
    ///     value is skipped. <c>region</c> is required and <c>startMap</c> optional (0 without one, Assumed), each a
    ///     decimal number from 0 to 255 (both are bytes); <c>mapfile</c> gives its first character. Every other key
    ///     (<c>path arena2</c> among them) is ignored.
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <returns>The three keys.</returns>
    /// <exception cref="InvalidDataException">No region, or a region or startMap that is no byte value.</exception>
    public static Daggerfall1995Config ParseConfig(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string? region = null;
        string? startMap = null;
        string? mapFile = null;
        foreach (var line in text.Split('\n'))
        {
            var parts = line.Split(ConfigSeparators, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2)
            {
                continue;
            }

            if (parts[0].Equals("region", StringComparison.OrdinalIgnoreCase))
            {
                region = parts[1];
            }
            else if (parts[0].Equals("startMap", StringComparison.OrdinalIgnoreCase))
            {
                startMap = parts[1];
            }
            else if (parts[0].Equals("mapfile", StringComparison.OrdinalIgnoreCase))
            {
                mapFile = parts[1];
            }
        }

        if (region is null)
        {
            throw new InvalidDataException(ConfigFileName + " names no region");
        }

        return new Daggerfall1995Config(ByteValue("region", region),
            startMap is null ? 0 : ByteValue("startMap", startMap), mapFile is null ? null : mapFile[0]);
    }

    /// <summary>
    ///     Opens the region tables of a data root (the ARENA2 directory) that holds no MAPS.BSA: Z.CFG from the data
    ///     root's parent (the install root, beside FALL.EXE and DAGGER.BAT), then the four tables of its region from
    ///     the data root, file names matched without regard to case.
    /// </summary>
    /// <param name="dataRoot">The data root.</param>
    /// <param name="reason">Why tables that are present do not read, or null.</param>
    /// <returns>
    ///     The tables; null with a null reason when the data root holds no MAPTABLE, MAPINDEX, MAPPITEM or MAPDITEM
    ///     with a three-digit suffix (nothing to read); null with the reason when Z.CFG is absent or refused, a table
    ///     of its region is missing or above <see cref="MaximumTableBytes" />, <see cref="Parse" /> refuses the
    ///     tables, or the data root, its parent or a file cannot be listed or read.
    /// </returns>
    public static Daggerfall1995RegionTables? TryOpen(string dataRoot, out string? reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        reason = null;
        if (!Directory.Exists(dataRoot))
        {
            return null;
        }

        try
        {
            var files = Directory.EnumerateFiles(dataRoot).ToList();
            if (!files.Any(static path => IsTableName(Path.GetFileName(path))))
            {
                return null;
            }

            var trimmed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataRoot));
            var folder = Path.GetFileName(trimmed);
            var parent = Path.GetDirectoryName(trimmed);
            var configPath = parent is null ? null : FindFile(Directory.EnumerateFiles(parent), ConfigFileName);
            if (configPath is null)
            {
                reason = "no " + ConfigFileName + " beside " + folder + " names their region";
                return null;
            }

            var config = ParseConfig(Encoding.Latin1.GetString(ReadBounded(configPath, MaximumConfigBytes)));
            var suffix = config.Region.ToString("D3", CultureInfo.InvariantCulture);
            var tables = new byte[4][];
            string[] prefixes = [MapTablePrefix, MapIndexPrefix, MapPItemPrefix, MapDItemPrefix];
            for (var i = 0; i < prefixes.Length; i++)
            {
                var name = prefixes[i] + suffix;
                if (FindFile(files, name) is not { } path)
                {
                    reason = string.Create(CultureInfo.InvariantCulture,
                        $"{ConfigFileName}'s region {config.Region} needs {name}, which the install does not hold");
                    return null;
                }

                tables[i] = ReadBounded(path, MaximumTableBytes);
            }

            return Parse(config, tables[0], tables[1], tables[2], tables[3]);
        }
        catch (InvalidDataException error)
        {
            reason = error.Message;
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            reason = "the region tables could not be read: " + error.Message;
            return null;
        }
    }

    /// <summary>Parses the four tables of one region (see the type remarks).</summary>
    /// <param name="config">The Z.CFG keys (the region names the files; startMap numbers the N blocks).</param>
    /// <param name="mapTable">MAPTABLE's bytes.</param>
    /// <param name="mapIndex">MAPINDEX's bytes.</param>
    /// <param name="mapPItem">MAPPITEM's bytes.</param>
    /// <param name="mapDItem">MAPDITEM's bytes.</param>
    /// <returns>The tables.</returns>
    /// <exception cref="InvalidDataException">A file does not tile or holds a refused value (type remarks).</exception>
    public static Daggerfall1995RegionTables Parse(Daggerfall1995Config config, byte[] mapTable, byte[] mapIndex,
        byte[] mapPItem, byte[] mapDItem)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(mapTable);
        ArgumentNullException.ThrowIfNull(mapIndex);
        ArgumentNullException.ThrowIfNull(mapPItem);
        ArgumentNullException.ThrowIfNull(mapDItem);
        if (config.Region is < 0 or > byte.MaxValue || config.StartMap is < 0 or > byte.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(config), config, "Z.CFG's region and startMap are bytes.");
        }

        var suffix = config.Region.ToString("D3", CultureInfo.InvariantCulture);
        var table = ReadMapTable(MapTablePrefix + suffix, mapTable);
        var index = ReadMapIndex(MapIndexPrefix + suffix, mapIndex, table.Count);
        var exteriors = ReadMapPItem(MapPItemPrefix + suffix, mapPItem, table, index);
        var dungeons = ReadMapDItem(MapDItemPrefix + suffix, mapDItem, config.StartMap);
        return new Daggerfall1995RegionTables(config, exteriors, index, dungeons, SolveWorld(table, index));
    }

    /// <summary>
    ///     The map pixel (column, row) an exterior's MAPTABLE X and Z name on <see cref="AuthoredWorld" />:
    ///     <c>X &gt;&gt; 15</c> and <c>((height &lt;&lt; 15) - Z) &gt;&gt; 15</c>, the key equation's own terms; null
    ///     when the world is not solved or the pixel lies outside it.
    /// </summary>
    /// <param name="exterior">An exterior of these tables.</param>
    /// <returns>The pixel, or null.</returns>
    public (int Column, int Row)? AuthoredPixel(Daggerfall1995Exterior exterior)
    {
        ArgumentNullException.ThrowIfNull(exterior);
        if (AuthoredWorld is not { } world)
        {
            return null;
        }

        var column = exterior.Table.X >> MapPixelShift;
        var row = (((long)world.Height << MapPixelShift) - exterior.Table.Z) >> MapPixelShift;
        return column < world.Width && row >= 0 && row < world.Height ? (column, (int)row) : null;
    }

    /// <summary>The first exterior, in table order, whose header holds a location id, or null.</summary>
    /// <param name="locationId">The location id.</param>
    /// <returns>The exterior, or null.</returns>
    public Daggerfall1995Exterior? ExteriorWithLocationId(ushort locationId)
    {
        return Exteriors.FirstOrDefault(exterior => exterior.Header.LocationId == locationId);
    }

    /// <summary>
    ///     The dungeon an exterior holds: the first MAPDITEM dungeon whose table entry names that exterior's location
    ///     id, when that exterior is the first holding the id (retail attaches dungeons the same way); null otherwise.
    /// </summary>
    /// <param name="tableIndex">The exterior's MAPTABLE index.</param>
    /// <returns>The dungeon, or null.</returns>
    public Daggerfall1995Dungeon? DungeonUnder(int tableIndex)
    {
        foreach (var dungeon in Dungeons)
        {
            if (ExteriorWithLocationId(dungeon.ExteriorLocationId) is { } exterior && exterior.TableIndex == tableIndex)
            {
                return dungeon;
            }
        }

        return null;
    }

    /// <summary>The dungeons whose table entry names no exterior's location id (none in the demos).</summary>
    /// <returns>The dungeons, in table order.</returns>
    public IReadOnlyList<Daggerfall1995Dungeon> OrphanDungeons()
    {
        return [.. Dungeons.Where(dungeon => ExteriorWithLocationId(dungeon.ExteriorLocationId) is null)];
    }

    /// <summary>
    ///     The RMB name FALL.EXE 1995 forms for one exterior slot (0x57E7A; see the type remarks), or why it forms
    ///     none.
    /// </summary>
    /// <param name="template">Array A's byte, the template index.</param>
    /// <param name="number">Array B's byte, the block number.</param>
    /// <param name="character">Array C's byte, the block character.</param>
    /// <param name="letter">The low byte of the record's name letter.</param>
    /// <returns>The name, or its reason.</returns>
    public static Daggerfall1995BlockName RmbName(byte template, byte number, byte character, byte letter)
    {
        var culture = CultureInfo.InvariantCulture;
        if (template >= RmbTemplates.Count)
        {
            return new Daggerfall1995BlockName(null, string.Create(culture,
                $"template {template} is past FALL.EXE 1995's {RmbTemplates.Count}-row table"));
        }

        if (number >= 100)
        {
            return new Daggerfall1995BlockName(null, string.Create(culture,
                $"block number {number} has more than the two digits the name holds (unread)"));
        }

        if ((character & NameLetterBit) != 0 && letter is <= 0x20 or >= 0x7F)
        {
            return new Daggerfall1995BlockName(null, string.Create(culture,
                $"the block character 0x{character:X2} takes the name letter, byte 0x{letter:X2}, " +
                $"which is not a printable character"));
        }

        var fifth = (character & NameLetterBit) != 0 ? (char)letter : 'A';
        var sixth = SizeLetters[(character >> 5) & 3];
        return new Daggerfall1995BlockName(string.Create(culture,
            $"{RmbTemplates[template]}{fifth}{sixth}{(char)('0' + number / 10)}{(char)('0' + number % 10)}.RMB"), null);
    }

    /// <summary>
    ///     The RDB name FALL.EXE 1995 forms for one dungeon block (0x64B27; see the type remarks), or why it forms
    ///     none.
    /// </summary>
    /// <param name="letterIndex">The block's <c>(word &gt;&gt; 11) &amp; 7</c>.</param>
    /// <param name="number">The number FALL.EXE writes (the counter for an N block, else 0).</param>
    /// <returns>The name, or its reason.</returns>
    public static Daggerfall1995BlockName RdbName(int letterIndex, int number)
    {
        if (letterIndex < 0 || letterIndex >= RdbLetters.Length)
        {
            return new Daggerfall1995BlockName(null, string.Create(CultureInfo.InvariantCulture,
                $"letter index {letterIndex} reads past FALL.EXE 1995's five letters {RdbLetters}"));
        }

        return new Daggerfall1995BlockName(string.Create(CultureInfo.InvariantCulture,
            $"{RdbLetters[letterIndex]}{number.ToString("D7", CultureInfo.InvariantCulture)}.RDB"), null);
    }

    /// <summary>Whether a file name is one of the four tables with a three-digit suffix.</summary>
    private static bool IsTableName(string name)
    {
        foreach (var prefix in new[] { MapTablePrefix, MapIndexPrefix, MapPItemPrefix, MapDItemPrefix })
        {
            if (name.Length == prefix.Length + 3 && name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) &&
                name.AsSpan(prefix.Length).IndexOfAnyExceptInRange('0', '9') < 0)
            {
                return true;
            }
        }

        return false;
    }

    private static string? FindFile(IEnumerable<string> paths, string name)
    {
        return paths.FirstOrDefault(path => string.Equals(Path.GetFileName(path), name,
            StringComparison.OrdinalIgnoreCase));
    }

    private static byte[] ReadBounded(string path, int bound)
    {
        var length = new FileInfo(path).Length;
        if (length > bound)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"{Path.GetFileName(path)} is {length} bytes, more than the {bound}-byte bound"));
        }

        return File.ReadAllBytes(path);
    }

    private static int ByteValue(string key, string value)
    {
        if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var number) ||
            number > byte.MaxValue)
        {
            throw new InvalidDataException(ConfigFileName + "'s " + key + " '" + value +
                                           "' is not a number from 0 to 255");
        }

        return number;
    }

    private static List<Daggerfall1995TableEntry> ReadMapTable(string name, byte[] bytes)
    {
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length < 4)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name} is {bytes.Length} bytes, shorter than its 4-byte count"));
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var need = 4 + (long)TableEntryBytes * count;
        if (need != bytes.Length)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name} is {bytes.Length} bytes; its count {count} needs 4 + 8 x {count} = {need}"));
        }

        if (count > MaximumTableEntries)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name}'s count {count} is above {MaximumTableEntries}: a MAPINDEX list names an entry by a u16 " +
                $"below the 0xFFFF that ends it, so only entries 0 to {MaximumTableEntries - 1} can be named"));
        }

        var entries = new List<Daggerfall1995TableEntry>((int)count);
        for (var i = 0; i < (int)count; i++)
        {
            var at = 4 + i * TableEntryBytes;
            entries.Add(new Daggerfall1995TableEntry(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at)),
                BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(at + 4))));
        }

        return entries;
    }

    private static List<Daggerfall1995MapIndexEntry> ReadMapIndex(string name, byte[] bytes, int tableCount)
    {
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length < 4)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name} is {bytes.Length} bytes, shorter than its 4-byte count"));
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        if (4 + 6L * count > bytes.Length)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name} is {bytes.Length} bytes; its count {count} needs at least 4 + 6 x {count} = " +
                $"{4 + 6L * count}"));
        }

        var records = new List<Daggerfall1995MapIndexEntry>((int)count);
        var position = 4;
        for (var record = 0; record < (int)count; record++)
        {
            if (position + 4 > bytes.Length)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} record {record} of {count} starts at byte {position}, past the end ({bytes.Length})"));
            }

            var key = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(position));
            position += 4;
            var list = new List<ushort>();
            while (true)
            {
                if (position + 2 > bytes.Length)
                {
                    throw new InvalidDataException(string.Create(culture,
                        $"{name} record {record}'s list runs past the end ({bytes.Length}) before its 0xFFFF"));
                }

                var value = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(position));
                position += 2;
                if (value == 0xFFFF)
                {
                    break;
                }

                if (value >= tableCount)
                {
                    throw new InvalidDataException(string.Create(culture,
                        $"{name} record {record} names MAPTABLE entry {value}, not below the count {tableCount}"));
                }

                list.Add(value);
            }

            if (records.Count > 0 && key <= records[^1].Key)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} record {record}'s key {key} is not above the previous {records[^1].Key} " +
                    $"(the binary search needs ascending keys)"));
            }

            records.Add(new Daggerfall1995MapIndexEntry(key, list.AsReadOnly()));
        }

        if (position != bytes.Length)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name}'s {count} records of 6 + 2n bytes end at byte {position} of {bytes.Length}"));
        }

        return records;
    }

    private static List<Daggerfall1995Exterior> ReadMapPItem(string name, byte[] bytes,
        List<Daggerfall1995TableEntry> table, IReadOnlyList<Daggerfall1995MapIndexEntry> index)
    {
        var culture = CultureInfo.InvariantCulture;
        var count = table.Count;
        long offsets = 4L * count;
        if (bytes.Length < offsets)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name} is {bytes.Length} bytes, fewer than its {count} x 4 offset bytes"));
        }

        var exteriors = new List<Daggerfall1995Exterior>(count);
        var expected = offsets;
        for (var i = 0; i < count; i++)
        {
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(4 * i));
            var start = offsets + offset;
            if (start != expected)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} record {i} starts at {start} ({count} x 4 + offset {offset}), not at {expected}"));
            }

            var have = bytes.Length - start;
            if (have < 4)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} record {i}'s door count needs 4 bytes, {have} remain"));
            }

            var doors = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)start));
            var headerNeed = 4 + (long)DoorBytes * doors + HeaderBytes;
            if (headerNeed > have)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} record {i}: {doors} doors and a 112-byte header need {headerNeed}, {have} remain"));
            }

            var headerAt = (int)(start + 4 + DoorBytes * doors);
            var header = bytes.AsSpan(headerAt, HeaderBytes);
            var buildings = BinaryPrimitives.ReadInt16LittleEndian(header[BuildingCountOffset..]);
            if (buildings < 0)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} record {i} declares {buildings} buildings"));
            }

            var width = header[WidthOffset];
            var height = header[HeightOffset];
            var slots = width * height;
            var need = headerNeed + (long)BuildingBytes * buildings + 2 + 3L * slots;
            if (need > have)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} record {i}: {doors} doors, a 112-byte header, {buildings} 26-byte buildings and " +
                    $"2 + 3 x {width} x {height} tail bytes need {need}, {have} remain"));
            }

            RequireName(name + " record " + i.ToString(culture), header);
            var position = headerAt + HeaderBytes;
            var list = new List<Daggerfall1995Building>(buildings);
            for (var b = 0; b < buildings; b++)
            {
                var building = bytes.AsSpan(position, BuildingBytes);
                list.Add(new Daggerfall1995Building(BinaryPrimitives.ReadUInt16LittleEndian(building),
                    BinaryPrimitives.ReadUInt16LittleEndian(building[18..]),
                    BinaryPrimitives.ReadInt16LittleEndian(building[20..]),
                    BinaryPrimitives.ReadUInt16LittleEndian(building[22..]), building[24], building[25]));
                position += BuildingBytes;
            }

            var letter = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(position));
            position += 2;
            var templates = new ReadOnlyMemory<byte>(bytes, position, slots);
            var numbers = new ReadOnlyMemory<byte>(bytes, position + slots, slots);
            var characters = new ReadOnlyMemory<byte>(bytes, position + 2 * slots, slots);
            var names = new Daggerfall1995BlockName[slots];
            for (var slot = 0; slot < slots; slot++)
            {
                names[slot] = RmbName(templates.Span[slot], numbers.Span[slot], characters.Span[slot], (byte)letter);
            }

            var key = index.FirstOrDefault(record => record.TableIndices.Contains((ushort)i));
            exteriors.Add(new Daggerfall1995Exterior(i, table[i], (int)start, (int)doors,
                new Daggerfall1995Header(new ReadOnlyMemory<byte>(bytes, headerAt, HeaderBytes)), list.AsReadOnly(),
                letter, templates, numbers, characters, names, key?.Key));
            expected = start + need;
        }

        if (expected != bytes.Length)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name}'s {count} records end at byte {expected} of {bytes.Length}"));
        }

        return exteriors;
    }

    private static List<Daggerfall1995Dungeon> ReadMapDItem(string name, byte[] bytes, int startMap)
    {
        var culture = CultureInfo.InvariantCulture;
        if (bytes.Length < 4)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name} is {bytes.Length} bytes, shorter than its 4-byte count"));
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        var tableEnd = 4 + 8L * count;
        if (tableEnd > bytes.Length)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name} is {bytes.Length} bytes; its count {count} needs a 4 + 8 x {count} = {tableEnd}-byte table"));
        }

        var dungeons = new List<Daggerfall1995Dungeon>((int)count);
        long expected = 0;
        for (var i = 0; i < (int)count; i++)
        {
            var entry = bytes.AsSpan(4 + 8 * i, 8);
            var offset = BinaryPrimitives.ReadUInt32LittleEndian(entry);
            if (offset != expected)
            {
                throw new InvalidDataException(i == 0
                    ? string.Create(culture, $"{name} dungeon 0 starts at offset {offset}, not at 0")
                    : string.Create(culture,
                        $"{name} dungeon {i} starts at offset {offset}, not at {expected}, " +
                        $"where dungeon {i - 1} ends"));
            }

            var start = tableEnd + offset;
            var have = bytes.Length - start;
            if (have < 4)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} dungeon {i}'s door count needs 4 bytes, {have} remain"));
            }

            var doors = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan((int)start));
            var fixedNeed = 4 + (long)DoorBytes * doors + HeaderBytes + DungeonHeaderBytes;
            if (fixedNeed > have)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} dungeon {i}: {doors} doors, a 112-byte header and a 10-byte dungeon header need " +
                    $"{fixedNeed}, {have} remain"));
            }

            var headerAt = (int)(start + 4 + DoorBytes * doors);
            var dungeonHeaderAt = headerAt + HeaderBytes;
            var blockCount = bytes[dungeonHeaderAt + DungeonBlockCountOffset];
            var need = fixedNeed + (long)DungeonBlockBytes * blockCount;
            if (need > have)
            {
                throw new InvalidDataException(string.Create(culture,
                    $"{name} dungeon {i}: {doors} doors, a 112-byte header, a 10-byte dungeon header and " +
                    $"{blockCount} 4-byte blocks need {need}, {have} remain"));
            }

            RequireName(name + " dungeon " + i.ToString(culture), bytes.AsSpan(headerAt, HeaderBytes));
            var blocks = new Daggerfall1995DungeonBlock[blockCount];
            var counter = startMap;
            for (var k = 0; k < blockCount; k++)
            {
                var block = bytes.AsSpan(dungeonHeaderAt + DungeonHeaderBytes + k * DungeonBlockBytes,
                    DungeonBlockBytes);
                var word = BinaryPrimitives.ReadUInt16LittleEndian(block[2..]);
                var letterIndex = (word >> 11) & 7;
                var number = 0;
                if (letterIndex == 0)
                {
                    number = counter;
                    counter = (counter + 1) & 0xFF;
                }

                blocks[k] = new Daggerfall1995DungeonBlock((sbyte)block[0], (sbyte)block[1], word, number,
                    RdbName(letterIndex, number));
            }

            dungeons.Add(new Daggerfall1995Dungeon(i, offset, BinaryPrimitives.ReadUInt16LittleEndian(entry[4..]),
                BinaryPrimitives.ReadUInt16LittleEndian(entry[6..]), (int)start,
                new ReadOnlyMemory<byte>(bytes, (int)start, (int)need), (int)doors,
                new Daggerfall1995Header(new ReadOnlyMemory<byte>(bytes, headerAt, HeaderBytes)),
                new ReadOnlyMemory<byte>(bytes, dungeonHeaderAt, DungeonHeaderBytes), blocks));
            expected = offset + need;
        }

        if (tableEnd + expected != bytes.Length)
        {
            throw new InvalidDataException(string.Create(culture,
                $"{name}'s {count} dungeons end at byte {tableEnd + expected} of {bytes.Length}"));
        }

        return dungeons;
    }

    /// <summary>Refuses a header whose name holds a byte below 0x20 or 0x7F before its NUL.</summary>
    private static void RequireName(string where, ReadOnlySpan<byte> header)
    {
        var raw = header.Slice(NameOffset, NameBytes);
        var end = raw.IndexOf((byte)0);
        foreach (var value in end < 0 ? raw : raw[..end])
        {
            if (value is < 0x20 or 0x7F)
            {
                throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                    $"{where}'s name holds byte 0x{value:X2} before its NUL"));
            }
        }
    }

    /// <summary>The unique authored world of the MAPINDEX keys (see <see cref="AuthoredWorld" />), or null.</summary>
    private static (int Width, int Height)? SolveWorld(List<Daggerfall1995TableEntry> table,
        IReadOnlyList<Daggerfall1995MapIndexEntry> index)
    {
        const long pixel = 1L << MapPixelShift;
        var keyed = new List<(int Key, int X, int Z)>();
        foreach (var record in index)
        {
            foreach (var entry in record.TableIndices)
            {
                keyed.Add((record.Key, table[entry].X, table[entry].Z));
            }
        }

        if (keyed.Count == 0)
        {
            return null;
        }

        // The admitted widths; a second one means several pairs solve, so the world is null.
        var solutions = new List<(int Width, int Height)>(2);
        for (var width = 1; width <= AuthoredWorldLimit; width++)
        {
            long? height = null;
            var admitted = true;
            foreach (var (key, x, z) in keyed)
            {
                var column = x >> MapPixelShift;
                var rest = (long)key - column;
                if (column >= width || rest < 0 || rest % width != 0)
                {
                    admitted = false;
                    break;
                }

                // ((h << 15) - z) >> 15 == row holds for exactly one h: row x 32,768 + z <= h x 32,768 < that + 32,768.
                var row = rest / width;
                var candidate = (row * pixel + z + pixel - 1) / pixel;
                if (row >= candidate || candidate > AuthoredWorldLimit || (height is { } agreed && agreed != candidate))
                {
                    admitted = false;
                    break;
                }

                height = candidate;
            }

            if (!admitted || height is not { } solved)
            {
                continue;
            }

            solutions.Add((width, (int)solved));
            if (solutions.Count == 2)
            {
                return null;
            }
        }

        return solutions.Count == 1 ? solutions[0] : null;
    }
}
