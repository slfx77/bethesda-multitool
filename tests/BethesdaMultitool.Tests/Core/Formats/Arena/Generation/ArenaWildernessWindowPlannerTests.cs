using System.Buffers.Binary;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena.Generation;

/// <summary>
///     The wilderness window plan (<see cref="ArenaWildernessWindowPlanner" />) over synthetic sites, against expectations
///     computed by the package's independent Python reference (TestOutput/arena-wilderness-windows-20261012,
///     scratch/synth_planner.py, with the rule set of scratch/reference.py, the reference the Bucket-B test's retail digests
///     come from), and the tavern and temple finder (<see cref="ArenaWildernessBuildingFinder" />) over the synthetic
///     executable's tables (<see cref="ArenaSyntheticExecutable" />: wilderness blocks 5, 6 and 9 around the city quarters).
///     A window is described as <c>x,y picks Kind(chunk)#rank shows Kind@(plane column, row)(window cell)</c>.
/// </summary>
public sealed class ArenaWildernessWindowPlannerTests
{
    /// <summary>A wilderness .INF with three MENU walls: house (word 0x0303), tavern (MENU[3], 0x0404), temple (MENU[4], 0x0505).</summary>
    private const string WildernessInf = """
                                         @FLOORS
                                         FLOOR.IMG
                                         @WALLS
                                         WALL.IMG
                                         *MENU 2
                                         HOUSE.IMG
                                         *MENU 3
                                         TAVERN.IMG
                                         *MENU 4
                                         TEMPLE.IMG
                                         """;

    private const ushort TavernWord = 0x0404;
    private const ushort TempleWord = 0x0505;

    /// <summary>
    ///     Scenario A, laid out like Thorkan Park's surroundings: three taverns, three temples, six dungeon doors (one far).
    /// </summary>
    private static readonly ArenaWildernessSite[] ThorkanLike =
    [
        Site(ArenaWildernessSiteKind.Tavern, 31, 29, 17, 15), Site(ArenaWildernessSiteKind.Tavern, 31, 29, 32, 56),
        Site(ArenaWildernessSiteKind.Tavern, 34, 31, 34, 13), Site(ArenaWildernessSiteKind.Temple, 32, 29, 27, 20),
        Site(ArenaWildernessSiteKind.Temple, 32, 29, 27, 24), Site(ArenaWildernessSiteKind.Temple, 30, 30, 52, 31),
        Site(ArenaWildernessSiteKind.DungeonDoor, 32, 33, 40, 12), Site(ArenaWildernessSiteKind.DungeonDoor, 29, 32, 40, 12),
        Site(ArenaWildernessSiteKind.DungeonDoor, 30, 29, 14, 49), Site(ArenaWildernessSiteKind.DungeonDoor, 32, 28, 29, 26),
        Site(ArenaWildernessSiteKind.DungeonDoor, 29, 29, 29, 26), Site(ArenaWildernessSiteKind.DungeonDoor, 20, 20, 29, 26)
    ];

    private static readonly string[] ThorkanLikeWindows =
    [
        "32,32 picks DungeonDoor(32,33)#1 shows DungeonDoor@(40,76)(32,33)",
        "30,29 picks Temple(30,30)#1 shows Tavern@(81,15)(31,29) DungeonDoor@(14,49)(30,29) Tavern@(96,56)(31,29) " +
        "Temple@(52,95)(30,30)",
        "31,29 picks Tavern(31,29)#1 shows Tavern@(17,15)(31,29) Temple@(91,20)(32,29) Temple@(91,24)(32,29) " +
        "Tavern@(32,56)(31,29)",
        "29,31 picks DungeonDoor(29,32)#2 shows DungeonDoor@(40,76)(29,32)",
        "31,28 picks Temple(32,29)#2 shows DungeonDoor@(93,26)(32,28) Tavern@(17,79)(31,29) Temple@(91,84)(32,29) " +
        "Temple@(91,88)(32,29) Tavern@(32,120)(31,29)",
        "34,30 picks Tavern(34,31)#2 shows Tavern@(34,77)(34,31)",
        "29,29 picks DungeonDoor(30,29)#3 shows DungeonDoor@(29,26)(29,29) DungeonDoor@(78,49)(30,29) " +
        "Temple@(116,95)(30,30)",
        "31,27 picks DungeonDoor(32,28)#4 shows DungeonDoor@(93,90)(32,28)"
    ];

    private static readonly string[] ThorkanLikeListedDoors = ["32,33", "29,32", "30,29", "32,28", "29,29"];

    /// <summary>
    ///     Scenario B, at the grid's west and east ends: a tavern at chunk (0, 40) voxel (10, 10), entered with window
    ///     (-1, 39); a temple and a dungeon door in chunk (63, 39), which window (-1, 39) reads in its third quarter
    ///     (offset 2559) and window (63, 39) in its first.
    /// </summary>
    private static readonly ArenaWildernessSite[] AtTheEdge =
    [
        Site(ArenaWildernessSiteKind.Tavern, 0, 40, 10, 10), Site(ArenaWildernessSiteKind.Temple, 63, 39, 5, 6),
        Site(ArenaWildernessSiteKind.DungeonDoor, 63, 39, 40, 40)
    ];

    private static readonly string[] AtTheEdgeWindows =
    [
        "62,38 picks Temple(63,39)#1 shows Temple@(69,70)(63,39) DungeonDoor@(104,104)(63,39)",
        "63,39 picks DungeonDoor(63,39)#1 shows Temple@(5,6)(63,39) Tavern@(74,10)(64,39) DungeonDoor@(40,40)(63,39)",
        "-1,39 picks Tavern(0,40)#1 shows Temple@(5,70)(-1,40) Tavern@(74,74)(0,40) DungeonDoor@(40,104)(-1,40)"
    ];

    /// <summary>Which scenario B windows are edge windows.</summary>
    private static readonly bool[] AtTheEdgeIsEdge = [false, true, true];

    /// <summary>Which sites window (-1, 39) shows at their own chunk (the cell (63, 39) ones are wrapped).</summary>
    private static readonly bool[] WestEdgeInPlace = [false, true, false];

    /// <summary>The chunk numbers each scenario B window reads (see <see cref="EdgeGrid" />).</summary>
    private static readonly int[][] AtTheEdgeChunks = [[17, 11, 18, 13], [13, 14, 15, 16], [11, 12, 13, 14]];

    /// <summary>Scenario E: five doors near the city, one far in the window of a far tavern, one far in no window.</summary>
    private static readonly ArenaWildernessSite[] DoorsAndAFarTavern =
    [
        Site(ArenaWildernessSiteKind.DungeonDoor, 31, 30, 14, 49), Site(ArenaWildernessSiteKind.DungeonDoor, 32, 30, 29, 26),
        Site(ArenaWildernessSiteKind.DungeonDoor, 32, 34, 29, 26), Site(ArenaWildernessSiteKind.DungeonDoor, 29, 34, 29, 26),
        Site(ArenaWildernessSiteKind.DungeonDoor, 30, 33, 40, 12), Site(ArenaWildernessSiteKind.Tavern, 40, 40, 40, 40),
        Site(ArenaWildernessSiteKind.DungeonDoor, 41, 41, 10, 10), Site(ArenaWildernessSiteKind.DungeonDoor, 50, 50, 10, 10)
    ];

    private static readonly string[] DoorsAndAFarTavernListed = ["31,30", "32,30", "30,33", "32,34", "41,41"];

    /// <summary>
    ///     Scenario A: the two nearest taverns and temples and the four nearest dungeon doors give eight distinct windows,
    ///     each the one the player stands in at its pick (<c>(cx - (lx &lt; 32), cy - (ly &lt; 32))</c>; the door's own chunk
    ///     would give (30, 29) and (32, 28) where the game gives (29, 29) and (31, 27)), nearest pick first; each window
    ///     shows every site of its four chunks in plane order, not only its picks; the third tavern and the far door are
    ///     picked by no window. Every window lies inside the grid.
    /// </summary>
    [Fact]
    public void Plan_ListsTheWindowOfEachNearestSite_OncePerWindow_NearestFirst()
    {
        var windows = ArenaWildernessWindowPlanner.Plan(EdgeGrid(), ThorkanLike);

        Assert.Equal(ThorkanLikeWindows, windows.Select(Describe));
        Assert.All(windows, static window =>
        {
            Assert.False(window.IsEdge);
            Assert.Null(window.UndefinedReason);
            Assert.NotNull(window.Chunks);
        });
        Assert.Equal(ThorkanLikeListedDoors, ArenaWildernessWindowPlanner.ListedDungeonDoors(ThorkanLike, windows)
            .Select(ChunkOf));
    }

    /// <summary>
    ///     Two taverns equally near the city (both 38,690 in doubled voxels squared) are ordered by chunk row, then chunk
    ///     column, whatever their input order, so with one pick the western one is the window's.
    /// </summary>
    [Fact]
    public void Plan_BreaksATieByChunkRowThenColumn()
    {
        var east = Site(ArenaWildernessSiteKind.Tavern, 33, 31, 31, 40);
        var west = Site(ArenaWildernessSiteKind.Tavern, 30, 31, 32, 40);

        var windows = ArenaWildernessWindowPlanner.Plan(EdgeGrid(), [east, west], taverns: 1, temples: 0, dungeonDoors: 0);

        Assert.Equal(38690L, east.CityDistance);
        Assert.Equal(east.CityDistance, west.CityDistance);
        Assert.Equal("30,31 picks Tavern(30,31)#1 shows Tavern@(32,40)(30,31)", Describe(Assert.Single(windows)));
    }

    /// <summary>
    ///     Scenario B: window (-1, 39) and window (63, 39) are edge windows the game's arithmetic wraps (y * 64 + x), so
    ///     (-1, 39) reads cells (63, 38), (0, 39), (63, 39) and (0, 40), and shows the temple and door of cell (63, 39) at
    ///     window cell (-1, 40), not in place; (62, 38) is not an edge window. Only the door's own chunk lists its dungeon.
    /// </summary>
    [Fact]
    public void EdgeWindows_WrapToTheNeighboringRow_AndAreFlagged()
    {
        var windows = ArenaWildernessWindowPlanner.Plan(EdgeGrid(), AtTheEdge);

        Assert.Equal(AtTheEdgeWindows, windows.Select(Describe));
        Assert.Equal(AtTheEdgeChunks, windows.Select(static window => window.Chunks!.ToArray()));
        Assert.Equal(AtTheEdgeIsEdge, windows.Select(static window => window.IsEdge));
        Assert.All(windows, static window => Assert.Null(window.UndefinedReason));
        var west = windows[2];
        Assert.Equal(WestEdgeInPlace, west.Contents.Select(static shown => shown.InPlace));
        var listed = Assert.Single(ArenaWildernessWindowPlanner.ListedDungeonDoors(AtTheEdge, windows));
        Assert.Equal((63, 39, 40, 40), (listed.ChunkX, listed.ChunkY, listed.LocalX, listed.LocalY));
    }

    /// <summary>
    ///     A temple at chunk (5, 0) voxel (40, 10) is entered with window (5, -1), whose first row the game reads before the
    ///     grid: the window keeps its temple and its reason, and has no chunks.
    /// </summary>
    [Fact]
    public void UndefinedWindow_KeepsItsSitesAndItsReason()
    {
        var window = Assert.Single(ArenaWildernessWindowPlanner.Plan(EdgeGrid(),
            [Site(ArenaWildernessSiteKind.Temple, 5, 0, 40, 10)]));

        Assert.Equal("5,-1 picks Temple(5,0)#1 shows Temple@(40,74)(5,0)", Describe(window));
        Assert.True(window.IsEdge);
        Assert.Null(window.Chunks);
        Assert.Contains("-59, -58, before", window.UndefinedReason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Scenario E: the dungeons listed are the four nearest doors' and the far door a listed window (the far tavern's)
    ///     shows, nearest first; the fifth near door and the door in no listed window are not listed.
    /// </summary>
    [Fact]
    public void ListedDungeonDoors_AreTheNearestFourAndEveryDoorAListedWindowShows()
    {
        var windows = ArenaWildernessWindowPlanner.Plan(EdgeGrid(), DoorsAndAFarTavern);

        Assert.Equal("40,40 picks Tavern(40,40)#1 shows Tavern@(40,40)(40,40) DungeonDoor@(74,74)(41,41)",
            Describe(windows[^1]));
        Assert.Equal(DoorsAndAFarTavernListed,
            ArenaWildernessWindowPlanner.ListedDungeonDoors(DoorsAndAFarTavern, windows).Select(ChunkOf));
    }

    /// <summary>
    ///     The finder walks the city's grid without generating anything: every block-5 cell yields its chunk's tavern and
    ///     temple, every block-6 cell its temple, block 9 (a house and a bit-15 word) nothing; only the WILD blocks the grid
    ///     names are read, each once, never a city quarter (whose chunks hold a tavern word here) and never a .MIF (a city
    ///     would read its skeleton). A second search and the plan over its sites read nothing more.
    /// </summary>
    [Fact]
    public void BuildingFinder_FindsTheTavernsAndTemples_ReadingOnlyTheWildBlocksOnce()
    {
        var tables = ArenaGenerationTables.Read(ArenaSyntheticExecutable.CreateLoadImage());
        var cityData = ArenaCityDataFile.Parse(ArenaSyntheticExecutable.CreateCityData(), "CITYDATA.00");
        var inf = ArenaInfFile.ParseText(WildernessInf, "W00.INF");
        var requested = new List<string>();
        var chunks = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            [tables.WildernessChunkName(5)] = ChunkFile(((14, 49), TavernWord), ((40, 12), TempleWord)),
            [tables.WildernessChunkName(6)] = ChunkFile(((20, 30), TempleWord)),
            [tables.WildernessChunkName(9)] = ChunkFile(((1, 1), 0x0303), ((2, 2), 0x8404))
        };
        for (var quarter = 1; quarter <= ArenaGenerationTables.QuarterCount; quarter++)
        {
            chunks[tables.WildernessChunkName(quarter)] = ChunkFile(((1, 1), TavernWord));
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
        var finder = new ArenaWildernessBuildingFinder(cities, ReadFile, ReadInf);

        var found = finder.Find(0, 9);

        var grid = ArenaWildernessGrid.Generate(cities.Record(0, 9).WildernessSeed, tables.WildernessLists);
        Assert.Equal("w00.inf", found.InfName);
        Assert.Equal((TavernWord, TempleWord), (found.TavernWord, found.TempleWord));
        Assert.Equal(grid, found.Grid);
        var fives = grid.Count(static block => block == 5);
        var sixes = grid.Count(static block => block == 6);
        Assert.True(fives > 0 && sixes > 0);
        Assert.Equal(fives, found.Sites.Count(static site => site.Kind == ArenaWildernessSiteKind.Tavern));
        Assert.Equal(fives + sixes, found.Sites.Count(static site => site.Kind == ArenaWildernessSiteKind.Temple));
        foreach (var site in found.Sites)
        {
            Assert.Equal(grid[site.ChunkY * ArenaWildernessGrid.Size + site.ChunkX], site.Block);
            var expected = (site.Block, site.Kind) switch
            {
                (5, ArenaWildernessSiteKind.Tavern) => (14, 49),
                (5, ArenaWildernessSiteKind.Temple) => (40, 12),
                _ => (20, 30)
            };
            Assert.Equal(expected, (site.LocalX, site.LocalY));
        }

        Assert.Equal(requested.Distinct(StringComparer.OrdinalIgnoreCase).Count(), requested.Count);
        Assert.All(requested, name => Assert.Contains(name, chunks.Keys));
        Assert.DoesNotContain(requested, static name => name.EndsWith(".MIF", StringComparison.OrdinalIgnoreCase));
        for (var quarter = 1; quarter <= ArenaGenerationTables.QuarterCount; quarter++)
        {
            Assert.DoesNotContain(tables.WildernessChunkName(quarter), requested);
        }

        var reads = requested.Count;
        finder.Find(0, 9);
        var windows = ArenaWildernessWindowPlanner.Plan(found.Grid, found.Sites);
        Assert.NotEmpty(windows);
        Assert.Equal(reads, requested.Count);
        Assert.Throws<ArgumentException>(() => finder.Find(8, 0));
    }

    /// <summary>A site in block 9 (the block number does not enter the plan).</summary>
    private static ArenaWildernessSite Site(ArenaWildernessSiteKind kind, int chunkX, int chunkY, int localX, int localY)
    {
        return new ArenaWildernessSite(kind, chunkX, chunkY, localX, localY, 9);
    }

    /// <summary>
    ///     A grid of block 9 with distinct chunk numbers where scenario B's windows read: (62, 38) 17, (63, 38) 11,
    ///     (0, 39) 12, (62, 39) 18, (63, 39) 13, (0, 40) 14, (63, 40) 15, (0, 41) 16.
    /// </summary>
    private static byte[] EdgeGrid()
    {
        var grid = new byte[ArenaWildernessWindow.GridLength];
        Array.Fill(grid, (byte)9);
        foreach (var (x, y, block) in new[]
                 {
                     (62, 38, 17), (63, 38, 11), (0, 39, 12), (62, 39, 18), (63, 39, 13), (0, 40, 14), (63, 40, 15),
                     (0, 41, 16)
                 })
        {
            grid[y * ArenaWildernessGrid.Size + x] = (byte)block;
        }

        return grid;
    }

    /// <summary>A raw chunk (FLOR, MAP1, MAP2) with the given MAP1 words at their voxels.</summary>
    private static byte[] ChunkFile(params ((int X, int Y) At, ushort Word)[] words)
    {
        var bytes = new byte[ArenaRmdFile.UncompressedFileLength];
        foreach (var ((x, y), word) in words)
        {
            var offset = ArenaRmdFile.BytesPerLayer + 2 * (y * ArenaRmdFile.Width + x);
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(offset), word);
        }

        return bytes;
    }

    private static string ChunkOf(ArenaWildernessSite site)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{site.ChunkX},{site.ChunkY}");
    }

    private static string Describe(ArenaWildernessWindowPick window)
    {
        var picks = string.Join(" ", window.Picks.Select(static pick => string.Create(CultureInfo.InvariantCulture,
            $"{pick.Site.Kind}({pick.Site.ChunkX},{pick.Site.ChunkY})#{pick.Rank}")));
        var shows = string.Join(" ", window.Contents.Select(static shown => string.Create(CultureInfo.InvariantCulture,
            $"{shown.Kind}@({shown.Column},{shown.Row})({shown.CellX},{shown.CellY})")));
        return string.Create(CultureInfo.InvariantCulture, $"{window.X},{window.Y} picks {picks} shows {shows}");
    }
}
