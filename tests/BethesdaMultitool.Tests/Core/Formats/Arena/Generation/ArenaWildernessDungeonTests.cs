using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The wilderness dungeon seed and window (0000:0DF2, 217B:0434) against fixed vectors computed from the verified rule
///     set, and the door finder over the synthetic executable's tables (<see cref="ArenaSyntheticExecutable" />: wilderness
///     blocks 5, 6 and 9 around the city quarters) with synthetic chunks.
/// </summary>
public sealed class ArenaWildernessDungeonTests
{
    /// <summary>The door voxel planted in block 5's chunk (WILD010.RMD's spot in the retail files).</summary>
    private static readonly (int X, int Y) BlockFiveDoor = (14, 49);

    /// <summary>The door voxel planted in block 6's chunk (WILD017.RMD's spot).</summary>
    private static readonly (int X, int Y) BlockSixDoor = (40, 12);

    /// <summary>
    ///     A door in the first half of its chunk is entered with the previous chunk as the window corner, else with its
    ///     own; a door in the west half of grid column 0 gives -1 (the verifier's door (0, 48) at (14, 49): window (-1, 48)).
    /// </summary>
    [Theory]
    [InlineData(24, 14, 23)]
    [InlineData(4, 49, 4)]
    [InlineData(0, 14, -1)]
    [InlineData(5, 32, 5)]
    [InlineData(5, 31, 4)]
    public void WindowCorner_KeepsThePlayerInTheMiddleQuarters(int chunk, int local, int corner)
    {
        Assert.Equal(corner, ArenaWildernessDungeonSeed.WindowCorner(chunk, local));
    }

    /// <summary>
    ///     <c>city + (((wy &lt;&lt; 6) + wx) &amp; 0xFFFF)</c>: three retail doors (province 6 local 16's window (23, 4), the province-5 edge
    ///     door at (-1, 48) where 0xFFFF wraps the 16-bit add, a province-0 door with a city word of 0), a -1 row (0xFFC0), both
    ///     corners -1, and a carry out of the low word that the 32-bit add keeps.
    /// </summary>
    [Theory]
    [InlineData(0x039C02E8u, 23, 4, 0x039C03FFu)]
    [InlineData(0x02BC02C1u, -1, 48, 0x02BC0EC0u)]
    [InlineData(0x00000000u, 59, 39, 0x000009FBu)]
    [InlineData(0x00010000u, 5, -1, 0x0001FFC5u)]
    [InlineData(0x00050000u, -1, -1, 0x0005FFBFu)]
    [InlineData(0x1234FFFFu, 1, 0, 0x12350000u)]
    public void Seed_AddsTheSixteenBitWindowWordToTheCityWord(uint cityWord, int windowX, int windowY, uint seed)
    {
        Assert.Equal(seed, ArenaWildernessDungeonSeed.Seed(cityWord, windowX, windowY));
    }

    /// <summary>The verifier's edge door: chunk (0, 48), voxel (14, 49), window (-1, 48), seed 0x02BC0EC0.</summary>
    [Fact]
    public void Door_OnTheWestEdge_IsAnEdgeDoorWithTheGamesSeed()
    {
        var door = new ArenaWildernessDungeonDoor(0, 48, 14, 49, 10);

        Assert.Equal((-1, 48), (door.WindowX, door.WindowY));
        Assert.True(door.IsEdge);
        Assert.Equal(0x02BC0EC0u, door.Seed(0x02BC02C1));
        Assert.False(new ArenaWildernessDungeonDoor(24, 4, 14, 49, 10).IsEdge);
        Assert.Equal(0x8025, ArenaWildernessDungeonSeed.DoorWord(0x25));
    }

    /// <summary>
    ///     The city word is the record's +0x34 dword: (gy * p) in the low word, ((gx &amp; 0xFF) * p) in the high one; the
    ///     synthetic Imperial City at global (110, 80) in province 8 gives 0x03700280.
    /// </summary>
    [Fact]
    public void CityWord_IsTheRecordDwordAt0x34()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var cityData = ArenaCityDataFile.Parse(ArenaSyntheticExecutable.CreateCityData(), "CITYDATA.00");
        var record = ArenaLocationRecord.Build(tables, cityData, ArenaSyntheticExecutable.CreateTerrain(), 8, 0);

        Assert.Equal((110u * 8 << 16) | (80u * 8), ArenaWildernessDungeonSeed.CityWord(record));
    }

    /// <summary>
    ///     The finder walks the city's grid: every block-5 and block-6 cell yields its chunk's door word (0x8000 | ITEM[15] of
    ///     the city's clear-weather wilderness .INF, w00.inf for climate 1), block 9 none, and the four city quarters are not
    ///     read at all although their chunks would hold the word; each door is entered from the window its half gives.
    /// </summary>
    [Fact]
    public void Finder_FindsTheDoorFlatInEveryGridChunk_AndSkipsTheCityQuarters()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var cityData = ArenaCityDataFile.Parse(ArenaSyntheticExecutable.CreateCityData(), "CITYDATA.00");
        var inf = ArenaInfFile.ParseText(ArenaSceneTestData.InfWithFlats("TREE.IMG", "*ITEM 15", "DENT.IMG"), "W00.INF");
        const ushort door = 0x8001;
        var requested = new List<string>();
        var chunks = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [tables.WildernessChunkName(5)] = Chunk(BlockFiveDoor, door),
            [tables.WildernessChunkName(6)] = Chunk(BlockSixDoor, door),
            [tables.WildernessChunkName(9)] = Chunk(null, door)
        };
        for (var quarter = 1; quarter <= ArenaGenerationTables.QuarterCount; quarter++)
        {
            chunks[tables.WildernessChunkName(quarter)] = Chunk((1, 1), door);
        }

        byte[]? ReadFile(string name)
        {
            requested.Add(name);
            return chunks.GetValueOrDefault(name);
        }

        ArenaInfFile? ReadInf(string name)
        {
            return string.Equals(name, "w00.inf", StringComparison.OrdinalIgnoreCase) ? inf : null;
        }

        var cities = new ArenaCityGenerator(tables, cityData, ArenaSyntheticExecutable.CreateTerrain(), ReadFile, ReadInf);
        var finder = new ArenaWildernessDungeonFinder(cities, ReadFile, ReadInf);

        var found = finder.Find(0, 9);

        var record = cities.Record(0, 9);
        var grid = ArenaWildernessGrid.Generate(record.WildernessSeed, tables.WildernessLists);
        Assert.Equal("w00.inf", found.InfName);
        Assert.Equal(door, found.DoorWord);
        Assert.Equal(0u, found.CityWord);
        Assert.Equal(grid.Count(static block => block is 5 or 6), found.Doors.Count);
        Assert.NotEmpty(found.Doors);
        foreach (var hit in found.Doors)
        {
            Assert.Equal(grid[hit.ChunkY * ArenaWildernessGrid.Size + hit.ChunkX], hit.Block);
            var expected = hit.Block == 5 ? BlockFiveDoor : BlockSixDoor;
            Assert.Equal(expected, (hit.LocalX, hit.LocalY));
            Assert.Equal(hit.Block == 5 ? (hit.ChunkX - 1, hit.ChunkY) : (hit.ChunkX, hit.ChunkY - 1),
                (hit.WindowX, hit.WindowY));
        }

        Assert.Equal(found.Doors.Count(static hit => hit.WindowX < 0 || hit.WindowY < 0), found.EdgeDoors);
        Assert.Equal(found.Doors.OrderBy(static hit => hit.ChunkY).ThenBy(static hit => hit.ChunkX), found.Doors);
        for (var quarter = 1; quarter <= ArenaGenerationTables.QuarterCount; quarter++)
        {
            Assert.DoesNotContain(tables.WildernessChunkName(quarter), requested);
        }

        Assert.Throws<ArgumentException>(() => finder.Find(8, 0));
    }

    /// <summary>A raw chunk (24,576 bytes: FLOR, MAP1, MAP2) with <paramref name="word" /> in MAP1 at one voxel, or nowhere.</summary>
    private static byte[] Chunk((int X, int Y)? at, ushort word)
    {
        var bytes = new byte[ArenaRmdFile.UncompressedFileLength];
        if (at is { } voxel)
        {
            var offset = ArenaRmdFile.BytesPerLayer + 2 * (voxel.Y * ArenaRmdFile.Width + voxel.X);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), word);
        }

        return bytes;
    }
}
