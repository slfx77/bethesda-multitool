using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Daggerfall;
using Xunit;
using Shape = BethesdaMultitool.Tests.Core.Formats.Daggerfall.Daggerfall1995TableBytes.Shape;
using TableBlock = BethesdaMultitool.Tests.Core.Formats.Daggerfall.Daggerfall1995TableBytes.Block;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     The 1995 demos' region tables (DF95-REGION-TABLES) on synthetic tables written by
///     <see cref="Daggerfall1995TableBytes" />: region 7, startMap 5 and keys authored on a 7 x 5 world, so neither the
///     demos' region 58, their startMap 0 nor their 10 x 10 world can be hard-coded. Every field reads as written, each
///     file tiles exactly, and each wrong reading of the format read's controls (C1 to C14) is refused or reads
///     differently; expected values are worked out from the stated layout.
/// </summary>
public sealed class Daggerfall1995RegionTablesTests
{
    private static readonly string[] StandardRdbNames =
        ["N0000005.RDB", "N0000006.RDB", "N0000007.RDB", "B0000000.RDB", "W0000000.RDB", "L0000000.RDB"];

    private static readonly string?[] TesttownRmbNames =
        ["THEFAA00.RMB", "TEMPAA00.RMB", "TVRNBA07.RMB", "WEAPAM42.RMB", null, null];

    private static readonly Daggerfall1995Config StandardConfig = new(7, 5, 'd');

    /// <summary>
    ///     Every field of the standard fixture reads as built: MAPTABLE's three entries (X, Z, W, H, type, bit 25), the
    ///     MAPPITEM records at bytes 12, 200 and 353 (offsets 0, 188 and 341), their headers, doors, buildings, name
    ///     letters and arrays, the MAPINDEX keys, and the one MAPDITEM dungeon at byte 12, 150 bytes long.
    /// </summary>
    [Fact]
    public void Parse_ReadsEveryFieldAsBuilt()
    {
        var tables = Standard();

        Assert.Equal("007", tables.Suffix);
        Assert.Equal(["MAPTABLE.007", "MAPINDEX.007", "MAPPITEM.007", "MAPDITEM.007"], tables.FileNames);
        Assert.Equal(3, tables.Exteriors.Count);
        var town = tables.Exteriors[0];
        Assert.Equal((0x11000, 0x1A000, 2, 3, 2, false),
            (town.Table.X, town.Table.Z, town.Table.BlocksWide, town.Table.BlocksHigh, town.Table.LocationType,
                town.Table.Bit25));
        Assert.Equal(12, town.RecordOffset);
        Assert.Equal("Testtown", town.Header.Name);
        Assert.Equal((1, 0x11000, 0, 0x1A000, 0x8000), ((int)town.Header.Kind, town.Header.X, town.Header.Y,
            town.Header.Z, (int)town.Header.Flags));
        Assert.Equal((0, 0xFFFF, 2001, (2001u << 16) | 1), ((int)town.Header.TableIndex, (int)town.Header.Word29,
            (int)town.Header.LocationId, town.Header.Serial));
        Assert.Equal((2, 3, 2, 40, 2, 0x00442B28u), ((int)town.Header.Width, (int)town.Header.Height,
            (int)town.Header.LocationType, (int)town.Header.NextSerial, (int)town.Header.BuildingCount,
            town.Header.Word104));
        Assert.Equal(
            [
                new Daggerfall1995Building(0x0123, 510, 3, 2001, 6, 4),
                new Daggerfall1995Building(0x0456, 0, 9, 2001, 0, 7)
            ],
            town.Buildings);
        Assert.Equal(0x0042, (int)town.NameLetter);
        Assert.Equal(new byte[] { 37, 13, 0, 3, 40, 16 }, town.Templates.ToArray());
        Assert.Equal(new byte[] { 0, 0, 7, 42, 0, 100 }, town.Numbers.ToArray());
        Assert.Equal(new byte[] { 0x00, 0x03, 0x10, 0x40, 0x00, 0x00 }, town.Characters.ToArray());
        Assert.Equal(9, town.MapIndexKey);
        var shrine = tables.Exteriors[1];
        Assert.Equal((200, 1, 2002, true, 10), (shrine.RecordOffset, shrine.DoorCount, (int)shrine.Header.LocationId,
            shrine.Table.Bit25, shrine.Table.LocationType));
        Assert.Equal(string.Empty, shrine.Header.Name);
        Assert.Equal(26, shrine.MapIndexKey);
        Assert.Equal((353, 6, 26), (tables.Exteriors[2].RecordOffset, tables.Exteriors[2].Table.LocationType,
            tables.Exteriors[2].MapIndexKey));
        Assert.Equal([9, 26], tables.MapIndex.Select(static record => record.Key));
        Assert.Equal(new ushort[] { 1, 2 }, tables.MapIndex[1].TableIndices);

        var dungeon = Assert.Single(tables.Dungeons);
        Assert.Equal((0, 0u, (ushort)1, (ushort)2002, 12, 150, 0),
            (dungeon.TableIndex, dungeon.OffsetWord, dungeon.TableWord4, dungeon.ExteriorLocationId,
                dungeon.RecordOffset, dungeon.RecordBytes.Length, dungeon.DoorCount));
        Assert.Equal((0x2B800, 0xD800, (ushort)2009, (ushort)1, (ushort)2002, (ushort)0),
            (dungeon.Header.X, dungeon.Header.Z, dungeon.Header.LocationId, dungeon.Header.Word39,
                dungeon.Header.Word41, dungeon.Header.Flags));
        Assert.Equal(new byte[] { 0, 0, 0, 6, 0, 0, 0, 0, 0, 0 }, dungeon.DungeonHeader.ToArray());
        Assert.Same(dungeon, tables.DungeonUnder(1));
        Assert.Null(tables.DungeonUnder(0));
        Assert.Empty(tables.OrphanDungeons());
    }

    /// <summary>
    ///     C1 and C2: MAPTABLE's count written big-endian (50,331,648) and entries of 6 or 10 bytes do not tile, and
    ///     one byte more or less is refused, each naming the file and the failed equation.
    /// </summary>
    [Fact]
    public void MapTable_ThatDoesNotTile_IsRefused()
    {
        var exteriors = Daggerfall1995TableBytes.StandardExteriors();
        var table = Daggerfall1995TableBytes.MapTable(exteriors);

        var bigEndian = Refused(table: Daggerfall1995TableBytes.MapTable(exteriors,
            new Shape { BigEndianCounts = true }));
        Assert.Contains("MAPTABLE.007 is 28 bytes; its count 50331648 needs", bigEndian, StringComparison.Ordinal);
        Assert.Contains("MAPTABLE.007 is 22 bytes; its count 3 needs 4 + 8 x 3 = 28",
            Refused(table: Daggerfall1995TableBytes.MapTable(exteriors, new Shape { TableStride = 6 })),
            StringComparison.Ordinal);
        Assert.Contains("MAPTABLE.007 is 34 bytes",
            Refused(table: Daggerfall1995TableBytes.MapTable(exteriors, new Shape { TableStride = 10 })),
            StringComparison.Ordinal);
        Assert.Contains("is 29 bytes", Refused(table: [.. table, 0]), StringComparison.Ordinal);
        Assert.Contains("is 27 bytes", Refused(table: table[..^1]), StringComparison.Ordinal);
    }

    /// <summary>
    ///     A MAPTABLE that tiles with 65,536 entries (524,292 bytes) is refused: a MAPINDEX list names an entry by a
    ///     u16 below the 0xFFFF that ends it, so entry 65,535 could never be named, and no DLOC FormID's 16-bit slot
    ///     would hold it. Control: 65,535 entries pass MAPTABLE and are refused only by the standard three-record
    ///     MAPPITEM, too short for 65,535 offsets.
    /// </summary>
    [Fact]
    public void MapTable_WithMoreEntriesThanMapIndexCanName_IsRefused()
    {
        Assert.Equal("MAPTABLE.007's count 65536 is above 65535: a MAPINDEX list names an entry by a u16 below the " +
                     "0xFFFF that ends it, so only entries 0 to 65534 can be named",
            Refused(table: EmptyEntries(65536)));
        var control = Refused(table: EmptyEntries(65535));
        Assert.StartsWith("MAPPITEM.007 is ", control, StringComparison.Ordinal);
        Assert.EndsWith("fewer than its 65535 x 4 offset bytes", control, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The MAPTABLE bit fields: on the "bit 24" variant X reads 0x1009000 (a 24-bit mask reads 0x9000: C5
    ///     discriminates only here); type 10 with bit 25 set (a 7-bit read gives 21: C4); Testtown 2 wide and 3 high,
    ///     equal to its header's +95 and +96 (swapped nibbles give 3 and 2: C3).
    /// </summary>
    [Fact]
    public void MapTable_BitFields_ReadAsTheProgramMasksThem()
    {
        var exteriors = Daggerfall1995TableBytes.StandardExteriors(bit24: true);
        var tables = Daggerfall1995RegionTables.Parse(StandardConfig, Daggerfall1995TableBytes.MapTable(exteriors),
            Daggerfall1995TableBytes.MapIndex(Daggerfall1995TableBytes.StandardIndex()),
            Daggerfall1995TableBytes.MapPItem(exteriors),
            Daggerfall1995TableBytes.MapDItem([Daggerfall1995TableBytes.StandardDungeon()]));

        var town = tables.Exteriors[0].Table;
        Assert.Equal(0x1009000, town.X);
        Assert.Equal(0x9000u, town.Word0 & 0xFFFFFF);
        var shrine = Standard().Exteriors[1].Table;
        Assert.Equal(10, shrine.LocationType);
        Assert.True(shrine.Bit25);
        Assert.Equal(21u, shrine.Word0 >> 25);
        var standardTown = Standard().Exteriors[0];
        Assert.Equal((2, 3), (standardTown.Table.BlocksWide, standardTown.Table.BlocksHigh));
        Assert.Equal((2, 3), ((int)standardTown.Header.Width, (int)standardTown.Header.Height));
        Assert.Equal((3u, 2u), (standardTown.Table.Word1 >> 28, (standardTown.Table.Word1 >> 24) & 0xF));
    }

    /// <summary>
    ///     MAPINDEX records are 6 + 2n bytes: the lists [0] and [1, 2] read from 22 bytes, where a fixed 8-byte reader
    ///     expects 20 and a fixed 6-byte reader 16 for the count of 2, so neither tiles the file (C6, which the demos
    ///     cannot show); a list without its 0xFFFF, a key not above the one before, an index of 3 with a count of 3 and
    ///     a big-endian count are each refused.
    /// </summary>
    [Fact]
    public void MapIndex_IsVariableLength_AndRefusesWhatTheSearchCannotUse()
    {
        var index = Daggerfall1995TableBytes.MapIndex(Daggerfall1995TableBytes.StandardIndex());
        var count = BinaryPrimitives.ReadInt32LittleEndian(index);

        Assert.Equal(22, index.Length);
        var lists = Standard().MapIndex;
        Assert.Equal(new ushort[] { 0 }, lists[0].TableIndices);
        Assert.Equal(new ushort[] { 1, 2 }, lists[1].TableIndices);
        Assert.NotEqual(index.Length, 4 + 8 * count);
        Assert.NotEqual(index.Length, 4 + 6 * count);
        Assert.Contains("before its 0xFFFF", Refused(index: index[..^2]), StringComparison.Ordinal);
        Assert.Contains("record 1's key 9 is not above the previous 26", Refused(index:
            Daggerfall1995TableBytes.MapIndex([(26, new ushort[] { 1, 2 }), (9, new ushort[] { 0 })])),
            StringComparison.Ordinal);
        Assert.Contains("names MAPTABLE entry 3, not below the count 3", Refused(index:
            Daggerfall1995TableBytes.MapIndex([(9, new ushort[] { 0 }), (26, new ushort[] { 1, 3 })])),
            StringComparison.Ordinal);
        Assert.Contains("MAPINDEX.007 is 22 bytes; its count 33554432", Refused(index:
            Daggerfall1995TableBytes.MapIndex(Daggerfall1995TableBytes.StandardIndex(),
                new Shape { BigEndianCounts = true })), StringComparison.Ordinal);
    }

    /// <summary>
    ///     MAPPITEM tiles only as written: a 111- or 113-byte header, 24- or 28-byte buildings, 0 or 4 bytes before the
    ///     arrays, 2 or 4 arrays, and offsets stored from the file's start (C9, C10) are each refused where the next
    ///     record should start; a negative building count and a name holding byte 0x01 are refused.
    /// </summary>
    /// <param name="header">The header's length.</param>
    /// <param name="building">A building's length.</param>
    /// <param name="fixedBytes">The bytes before the arrays.</param>
    /// <param name="arrays">The arrays written.</param>
    /// <param name="fromStart">Whether offsets count from the file's start.</param>
    /// <param name="expected">The refusal's text.</param>
    [Theory]
    [InlineData(111, 26, 2, 3, false, "record 1 starts at 199 (3 x 4 + offset 187), not at 200")]
    [InlineData(113, 26, 2, 3, false, "record 1 starts at 201 (3 x 4 + offset 189), not at 200")]
    [InlineData(112, 24, 2, 3, false, "record 1 starts at 196 (3 x 4 + offset 184), not at 200")]
    [InlineData(112, 28, 2, 3, false, "record 1 starts at 204 (3 x 4 + offset 192), not at 200")]
    [InlineData(112, 26, 0, 3, false, "record 1 starts at 198 (3 x 4 + offset 186), not at 200")]
    [InlineData(112, 26, 4, 3, false, "record 1 starts at 202 (3 x 4 + offset 190), not at 200")]
    [InlineData(112, 26, 2, 2, false, "record 1 starts at 194 (3 x 4 + offset 182), not at 200")]
    [InlineData(112, 26, 2, 4, false, "record 1 starts at 206 (3 x 4 + offset 194), not at 200")]
    [InlineData(112, 26, 2, 3, true, "record 0 starts at 24 (3 x 4 + offset 12), not at 12")]
    public void MapPItem_OfAnotherShape_IsRefused(int header, int building, int fixedBytes, int arrays, bool fromStart,
        string expected)
    {
        var shape = new Shape
        {
            HeaderLength = header,
            BuildingLength = building,
            TailFixedBytes = fixedBytes,
            TailArrays = arrays,
            OffsetsFromFileStart = fromStart
        };

        Assert.Equal("MAPPITEM.007 " + expected,
            Refused(pItem: Daggerfall1995TableBytes.MapPItem(Daggerfall1995TableBytes.StandardExteriors(), shape)));
    }

    /// <summary>A negative building count and a name holding a control byte before its NUL are refused.</summary>
    [Fact]
    public void MapPItem_NegativeBuildingsAndControlCharacters_AreRefused()
    {
        var negative = Daggerfall1995TableBytes.StandardExteriors();
        negative[1] = negative[1] with { BuildingCount = -1 };
        var control = Daggerfall1995TableBytes.StandardExteriors();
        control[0] = control[0] with { RawName = "Test\u0001town"u8.ToArray() };

        Assert.Equal("MAPPITEM.007 record 1 declares -1 buildings",
            Refused(pItem: Daggerfall1995TableBytes.MapPItem(negative)));
        Assert.Equal("MAPPITEM.007 record 0's name holds byte 0x01 before its NUL",
            Refused(pItem: Daggerfall1995TableBytes.MapPItem(control)));
    }

    /// <summary>
    ///     MAPDITEM tiles only as written (C13): a dungeon header of 8, 12 or 17 bytes (retail's) and blocks of 3 or 5
    ///     bytes are refused; two dungeons tiling in order read, the second at offset 150, and its offset one past that
    ///     is refused.
    /// </summary>
    [Fact]
    public void MapDItem_TilesInOrder_OrIsRefused()
    {
        var dungeon = Daggerfall1995TableBytes.StandardDungeon();

        Assert.Contains("need 150, 148 remain",
            Refused(dItem: Daggerfall1995TableBytes.MapDItem([dungeon], new Shape { DungeonHeaderLength = 8 })),
            StringComparison.Ordinal);
        Assert.Contains("end at byte 162 of 164",
            Refused(dItem: Daggerfall1995TableBytes.MapDItem([dungeon], new Shape { DungeonHeaderLength = 12 })),
            StringComparison.Ordinal);
        Assert.Contains("end at byte 162 of 169",
            Refused(dItem: Daggerfall1995TableBytes.MapDItem([dungeon], new Shape { DungeonHeaderLength = 17 })),
            StringComparison.Ordinal);
        Assert.Contains("need 150, 144 remain",
            Refused(dItem: Daggerfall1995TableBytes.MapDItem([dungeon], new Shape { DungeonBlockLength = 3 })),
            StringComparison.Ordinal);
        Assert.Contains("end at byte 162 of 168",
            Refused(dItem: Daggerfall1995TableBytes.MapDItem([dungeon], new Shape { DungeonBlockLength = 5 })),
            StringComparison.Ordinal);

        var second = new Daggerfall1995TableBytes.Dungeon(2003, 0x28100, 0xF000, 2010, [new TableBlock(0, 0, 0x0400)]);
        var two = Daggerfall1995TableBytes.MapDItem([dungeon, second]);
        var tables = Parse(dItem: two);
        Assert.Equal([0u, 150u], tables.Dungeons.Select(static read => read.OffsetWord));
        Assert.Equal((ushort)2003, tables.Dungeons[1].ExteriorLocationId);
        Assert.Same(tables.Dungeons[1], tables.DungeonUnder(2));

        BinaryPrimitives.WriteUInt32LittleEndian(two.AsSpan(12), 151);
        Assert.Equal("MAPDITEM.007 dungeon 1 starts at offset 151, not at 150, where dungeon 0 ends",
            Refused(dItem: two));
    }

    /// <summary>
    ///     RDB names are FALL.EXE 1995's: "NWLAB"[(word &gt;&gt; 11) &amp; 7], an N block numbered by the counter from
    ///     startMap 5 in table order (N0000005, N0000006, N0000007), every other letter 0, word bits 0 to 9 ignored
    ///     (0x2003 names B0000000.RDB where retail's namer asks B0000003.RDB). The list is literal, so a shift of 10
    ///     or 12 (C14) or a counter from 0 fails it. The "A block" variant adds A0000000.RDB; a letter index of 5 names
    ///     nothing, with the reason.
    /// </summary>
    [Fact]
    public void RdbNames_FollowTheCounterAndTheFiveLetters()
    {
        var blocks = Assert.Single(Standard().Dungeons).Blocks;

        Assert.Equal(StandardRdbNames, blocks.Select(static block => block.Name.Name));
        Assert.Equal([5, 6, 7, 0, 0, 0], blocks.Select(static block => block.Number));
        Assert.Equal([true, false, false, false, false, false], blocks.Select(static block => block.StartFlag));
        Assert.Equal([0, 0, 0, 4, 1, 2], blocks.Select(static block => block.LetterIndex));
        Assert.Equal("B0000003.RDB", DaggerfallDungeonBlockName.Resolve(4, 3));
        Assert.Equal(((sbyte)1, (sbyte)2), (blocks[2].X, blocks[2].Z));

        var withA = Parse(dItem: Daggerfall1995TableBytes.MapDItem(
            [Daggerfall1995TableBytes.StandardDungeon(new TableBlock(0, 1, 0x1800))]));
        Assert.Equal("A0000000.RDB", withA.Dungeons[0].Blocks[6].Name.Name);
        var pastLetters = Parse(dItem: Daggerfall1995TableBytes.MapDItem(
            [Daggerfall1995TableBytes.StandardDungeon(new TableBlock(0, 1, 0x2800))]));
        var unnamed = pastLetters.Dungeons[0].Blocks[6].Name;
        Assert.Null(unnamed.Name);
        Assert.Equal("letter index 5 reads past FALL.EXE 1995's five letters NWLAB", unnamed.Reason);
    }

    /// <summary>
    ///     RMB names are FALL.EXE 1995's: template 37 is THEF (retail's table says THIE), template 13 with C 0x03 is
    ///     TEMPAA00.RMB (retail's temple rule writes TEMPAAD0), C bit 4 puts the name letter B in the 5th place, C bits
    ///     5 and 6 = 2 give M, number 7 is "07" and 42 "42"; template 40 and number 100 name nothing, with the reason;
    ///     C bit 7 (0x8F) is not read.
    /// </summary>
    [Fact]
    public void RmbNames_FollowThe1995Template()
    {
        var tables = Standard();
        var town = tables.Exteriors[0].RmbBlocks;

        Assert.Equal(TesttownRmbNames, town.Select(static block => block.Name));
        Assert.Equal("THIEAA00.RMB", DaggerfallRmbBlockName.Build(37, 0, 0x00, 0x42));
        Assert.Equal("TEMPAAD0.RMB", DaggerfallRmbBlockName.Build(13, 0, 0x03, 0x42));
        Assert.Equal("template 40 is past FALL.EXE 1995's 40-row table", town[4].Reason);
        Assert.Equal("block number 100 has more than the two digits the name holds (unread)", town[5].Reason);
        Assert.Equal("SHRIAA00.RMB", Assert.Single(tables.Exteriors[1].RmbBlocks).Name);
        Assert.Equal("TVRNAA00.RMB", Assert.Single(tables.Exteriors[2].RmbBlocks).Name);
        Assert.Null(Daggerfall1995RegionTables.RmbName(0, 0, 0x10, 0x00).Name);
        Assert.Equal(40, Daggerfall1995RegionTables.RmbTemplates.Count);
    }

    /// <summary>
    ///     The keys solve to the 7 x 5 world they were written on, and the pixels are those built: Testtown (2, 1), the
    ///     other two (5, 3). Keys written without the north-south flip (C8), with X and Z swapped (C8b) or one off by
    ///     one solve to nothing.
    /// </summary>
    [Fact]
    public void AuthoredWorld_IsTheUniqueSolutionOfTheKeys()
    {
        var tables = Standard();

        Assert.Equal((7, 5), tables.AuthoredWorld);
        Assert.Equal([(2, 1), (5, 3), (5, 3)],
            tables.Exteriors.Select(exterior => tables.AuthoredPixel(exterior)!.Value));
        Assert.Null(Parse(index: Daggerfall1995TableBytes.MapIndex(
            [(12, new ushort[] { 1, 2 }), (23, new ushort[] { 0 })])).AuthoredWorld);
        Assert.Null(Parse(index: Daggerfall1995TableBytes.MapIndex(
            [(-6, new ushort[] { 1, 2 }), (17, new ushort[] { 0 })])).AuthoredWorld);
        Assert.Null(Parse(index: Daggerfall1995TableBytes.MapIndex(
            [(10, new ushort[] { 0 }), (26, new ushort[] { 1, 2 })])).AuthoredWorld);
    }

    /// <summary>
    ///     Z.CFG: keys separated by spaces or tabs, any case, the last line of a key winning, a line with no value
    ///     skipped; a missing region, 256 and "x" are refused.
    /// </summary>
    [Fact]
    public void ParseConfig_ReadsRegionStartMapAndMapFile()
    {
        Assert.Equal(new Daggerfall1995Config(7, 5, 'd'),
            Daggerfall1995RegionTables.ParseConfig(Daggerfall1995TableBytes.StandardConfig()));
        Assert.Equal(new Daggerfall1995Config(9, 0, null),
            Daggerfall1995RegionTables.ParseConfig("REGION 3\nregion\t9\nhelmet 0\n"));
        Assert.Equal("Z.CFG names no region",
            Assert.Throws<InvalidDataException>(() => Daggerfall1995RegionTables.ParseConfig("startMap 1\n")).Message);
        Assert.Contains("'256' is not a number from 0 to 255",
            Assert.Throws<InvalidDataException>(() => Daggerfall1995RegionTables.ParseConfig("region 256\n")).Message,
            StringComparison.Ordinal);
        Assert.Contains("'x' is not a number",
            Assert.Throws<InvalidDataException>(() => Daggerfall1995RegionTables.ParseConfig("region x\n")).Message,
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     TryOpen: a data root holding no table gives null and no reason; tables with no Z.CFG beside the data root
    ///     give the "no Z.CFG beside ARENA2" reason; a Z.CFG naming region 8 against the .007 tables names the missing
    ///     file; the standard install opens.
    /// </summary>
    [Fact]
    public void TryOpen_ReadsTheInstallOrSaysWhy()
    {
        var root = Directory.CreateTempSubdirectory("bmt-df95-tables-").FullName;
        try
        {
            var arena2 = Path.Combine(root, "ARENA2");
            Directory.CreateDirectory(arena2);
            File.WriteAllBytes(Path.Combine(arena2, "B0000000.RDB"), [1, 2, 3]);
            Assert.Null(Daggerfall1995RegionTables.TryOpen(arena2, out var none));
            Assert.Null(none);

            Daggerfall1995TableBytes.Write(arena2, null);
            Assert.Null(Daggerfall1995RegionTables.TryOpen(arena2, out var noConfig));
            Assert.Equal("no Z.CFG beside ARENA2 names their region", noConfig);

            File.WriteAllText(Path.Combine(root, "Z.CFG"), "region 8\r\n");
            Assert.Null(Daggerfall1995RegionTables.TryOpen(arena2, out var missing));
            Assert.Equal("Z.CFG's region 8 needs MAPTABLE.008, which the install does not hold", missing);

            File.WriteAllText(Path.Combine(root, "Z.CFG"), Daggerfall1995TableBytes.StandardConfig());
            var tables = Daggerfall1995RegionTables.TryOpen(arena2, out var reason);
            Assert.Null(reason);
            Assert.NotNull(tables);
            Assert.Equal(StandardConfig, tables.Config);
            Assert.Equal(3, tables.Exteriors.Count);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>The standard fixture's tables.</summary>
    internal static Daggerfall1995RegionTables Standard()
    {
        return Parse();
    }

    /// <summary>The standard fixture with any of its four files replaced.</summary>
    private static Daggerfall1995RegionTables Parse(byte[]? table = null, byte[]? index = null, byte[]? pItem = null,
        byte[]? dItem = null)
    {
        var exteriors = Daggerfall1995TableBytes.StandardExteriors();
        return Daggerfall1995RegionTables.Parse(StandardConfig, table ?? Daggerfall1995TableBytes.MapTable(exteriors),
            index ?? Daggerfall1995TableBytes.MapIndex(Daggerfall1995TableBytes.StandardIndex()),
            pItem ?? Daggerfall1995TableBytes.MapPItem(exteriors),
            dItem ?? Daggerfall1995TableBytes.MapDItem([Daggerfall1995TableBytes.StandardDungeon()]));
    }

    /// <summary>A MAPTABLE of <paramref name="count" /> zeroed entries, 4 + 8 x count bytes, which tiles.</summary>
    private static byte[] EmptyEntries(int count)
    {
        var bytes = new byte[4 + (8 * count)];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, count);
        return bytes;
    }

    /// <summary>The refusal's message for the standard fixture with any of its files replaced.</summary>
    private static string Refused(byte[]? table = null, byte[]? index = null, byte[]? pItem = null,
        byte[]? dItem = null)
    {
        return Assert.Throws<InvalidDataException>(() => Parse(table, index, pItem, dItem)).Message;
    }
}
