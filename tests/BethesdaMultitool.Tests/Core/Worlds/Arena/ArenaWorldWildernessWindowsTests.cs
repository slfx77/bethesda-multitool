using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena.Generation;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The world catalog's listed wilderness windows (<see cref="ArenaWorldWildernessWindows" />) over synthetic plans and
///     the synthetic name pools (<see cref="ArenaSyntheticNames.Pools" />: tavern <c>T{a} I{b}</c>, temple
///     <c>P{a} Q{a}.{b}</c>): labels, entries, the document a window's entries share, an edge and an undefined window, and
///     the dungeon doors a loaded window names. Expected names come from the package's Python reference
///     (TestOutput/arena-wilderness-windows-20261012, scratch/synth_planner.py), which takes each on-grid cell's draws from
///     the RE verifier's per-cell table and the edge cell's from its own generator.
/// </summary>
public sealed class ArenaWorldWildernessWindowsTests
{
    private const int Province = 0;
    private const int Local = 9;
    private const string City = "Abcdef";
    private const string Group = "arena.world.province.0";

    /// <summary>Scenario A of the planner tests (Thorkan Park's surroundings, laid out synthetically).</summary>
    private static readonly ArenaWildernessSite[] ThorkanLike =
    [
        Site(ArenaWildernessSiteKind.Tavern, 31, 29, 17, 15), Site(ArenaWildernessSiteKind.Tavern, 31, 29, 32, 56),
        Site(ArenaWildernessSiteKind.Tavern, 34, 31, 34, 13), Site(ArenaWildernessSiteKind.Temple, 32, 29, 27, 20),
        Site(ArenaWildernessSiteKind.Temple, 32, 29, 27, 24), Site(ArenaWildernessSiteKind.Temple, 30, 30, 52, 31),
        Site(ArenaWildernessSiteKind.DungeonDoor, 32, 33, 40, 12), Site(ArenaWildernessSiteKind.DungeonDoor, 29, 32, 40, 12),
        Site(ArenaWildernessSiteKind.DungeonDoor, 30, 29, 14, 49), Site(ArenaWildernessSiteKind.DungeonDoor, 32, 28, 29, 26),
        Site(ArenaWildernessSiteKind.DungeonDoor, 29, 29, 29, 26), Site(ArenaWildernessSiteKind.DungeonDoor, 20, 20, 29, 26)
    ];

    private static readonly string[] ThorkanLikeLabels =
    [
        "Wilderness (32, 32): dungeon door",
        "Wilderness (30, 29): T15 I11, P0 Q0.0, dungeon door",
        "Wilderness (31, 29): T15 I11, P2 Q2.0",
        "Wilderness (29, 31): dungeon door",
        "Wilderness (31, 28): T15 I11, P2 Q2.0, dungeon door",
        "Wilderness (34, 30): T18 I18",
        "Wilderness (29, 29): P0 Q0.0, 2 dungeon doors",
        "Wilderness (31, 27): dungeon door"
    ];

    private static readonly string[] ThorkanLikeEntryIds =
    [
        "arena/location/0:9/wilderness/window/32,32", "arena/location/0:9/wilderness/window/30,29",
        "arena/location/0:9/wilderness/window/31,29", "arena/location/0:9/wilderness/window/29,31",
        "arena/location/0:9/wilderness/window/31,28", "arena/location/0:9/wilderness/window/34,30",
        "arena/location/0:9/wilderness/window/29,29", "arena/location/0:9/wilderness/window/31,27"
    ];

    private static readonly string[] ThorkanLikeEntryLabels =
    [
        "Abcdef wilderness (32, 32)", "Abcdef wilderness (30, 29)", "Abcdef wilderness (31, 29)",
        "Abcdef wilderness (29, 31)", "Abcdef wilderness (31, 28)", "Abcdef wilderness (34, 30)",
        "Abcdef wilderness (29, 29)", "Abcdef wilderness (31, 27)"
    ];

    /// <summary>Scenario B of the planner tests: a tavern at (0, 40), a temple and a dungeon door in cell (63, 39).</summary>
    private static readonly ArenaWildernessSite[] AtTheEdge =
    [
        Site(ArenaWildernessSiteKind.Tavern, 0, 40, 10, 10), Site(ArenaWildernessSiteKind.Temple, 63, 39, 5, 6),
        Site(ArenaWildernessSiteKind.DungeonDoor, 63, 39, 40, 40)
    ];

    private static readonly string[] AtTheEdgeLabels =
    [
        "Wilderness (62, 38): P0 Q0.1, dungeon door",
        "Wilderness (63, 39): P0 Q0.1, T14 I5, dungeon door",
        "Wilderness (-1, 39): P1 Q1.3, T6 I8, dungeon door"
    ];

    /// <summary>
    ///     Each window is labeled with every tavern and temple name it shows, once each in plane order, named by the window
    ///     cell (the tavern at (31, 29) is T15 I11 in every window showing it), then its dungeon doors.
    /// </summary>
    [Fact]
    public void Labels_NameEveryTavernAndTempleTheWindowShows()
    {
        var windows = ArenaWildernessWindowPlanner.Plan(Grid(), ThorkanLike);

        Assert.Equal(ThorkanLikeLabels, windows.Select(static window =>
            ArenaWorldWildernessWindows.Label(window, ArenaSyntheticNames.Pools)));
    }

    /// <summary>
    ///     On window (-1, 39) the temple of cell (63, 39) sits at window cell (-1, 40), which the game seeds with the 16-bit
    ///     word 0xFFFF: P1 Q1.3. A sign-extended 32-bit -1 (seed 0xFFFFFFFF) would draw P2 Q2.0.
    /// </summary>
    [Fact]
    public void Labels_OnAnEdgeWindow_NameAWrappedChunkByItsSixteenBitCell()
    {
        var windows = ArenaWildernessWindowPlanner.Plan(Grid(), AtTheEdge);

        var labels = windows.Select(static window => ArenaWorldWildernessWindows.Label(window, ArenaSyntheticNames.Pools))
            .ToList();

        Assert.Equal(AtTheEdgeLabels, labels);
        Assert.DoesNotContain("P2 Q2.0", labels[2], StringComparison.Ordinal);
    }

    /// <summary>
    ///     A city's listed windows are children of its wilderness entry, each opening the window's own document, keyed by
    ///     the city and the corner (<c>arena/city/0:9/wilderness/x,y</c>), its frame the document's. An entry reaching the
    ///     default window (31, 31) opens the very document the wilderness entry opens, and entries listed twice reach one
    ///     document per window: the key is the window.
    /// </summary>
    [Fact]
    public void Entries_OpenOneDocumentPerWindow_KeyedByTheWindow()
    {
        var grid = Grid();
        var windows = ArenaWildernessWindowPlanner.Plan(grid, ThorkanLike);
        windows.Add(ArenaWildernessWindowPlanner.Contents(grid, ThorkanLike, 31, 31));
        var registry = new Dictionary<string, ArenaWorldDocument>(StringComparer.Ordinal);
        var registered = 0;
        ArenaWorldDocument Register(ArenaWorldDocument document)
        {
            registered++;
            if (registry.TryGetValue(document.Id, out var existing))
            {
                return existing;
            }

            registry.Add(document.Id, document);
            return document;
        }

        var wilderness = Register(ArenaWorldDocument.ForWilderness(Province, Local, City + " wilderness"));
        var parent = ArenaWorldIds.LocationWilderness(Province, Local);

        var entries = Entries(windows, parent, Register);
        var again = Entries(windows, parent, Register);

        Assert.Equal(ThorkanLikeEntryIds, entries.Take(8).Select(static entry => entry.Entry.Id));
        Assert.Equal(ThorkanLikeEntryLabels, entries.Take(8).Select(static entry => entry.Entry.Label));
        for (var index = 0; index < ThorkanLikeLabels.Length; index++)
        {
            Assert.StartsWith(ThorkanLikeLabels[index] + "; ", entries[index].Entry.Detail, StringComparison.Ordinal);
        }
        Assert.True(WorldCatalogFilter.IsMatch(entries[2].Entry, ["P2", "Q2.0"]));
        Assert.All(entries, entry =>
        {
            Assert.Equal(parent, entry.Entry.ParentId);
            Assert.Equal(Group, entry.Entry.GroupId);
            Assert.Equal(WorldEntryKind.Wilderness, entry.Entry.Kind);
            Assert.True(entry.Entry.HasMap2D && entry.Entry.HasScene3D, entry.Entry.Id);
            var document = Assert.IsType<ArenaWorldDocument>(entry.Document);
            Assert.Equal(ArenaWorldDocumentKind.Wilderness, document.Kind);
            var (x, y) = Assert.NotNull(document.Window);
            Assert.Equal(ArenaWorldIds.Wilderness(Province, Local, x, y), document.Id);
            Assert.Equal(document.Id, entry.Entry.Coordinates?.WorldId);
        });
        var defaultWindow = entries[^1];
        Assert.Equal("arena/location/0:9/wilderness/window/31,31", defaultWindow.Entry.Id);
        Assert.Same(wilderness, defaultWindow.Document);
        Assert.Equal<(int X, int Y)?>((31, 31), wilderness.Window);
        Assert.All(entries.Zip(again), static pair => Assert.Same(pair.First.Document, pair.Second.Document));
        Assert.Equal(1 + 2 * entries.Count, registered);
        Assert.Equal(1 + 8, registry.Count);
        Assert.Contains("listed for temple #1 'P0 Q0.0' (chunk 30, 30)", entries[1].Entry.Detail, StringComparison.Ordinal);
        Assert.Contains("listed beside this window", entries[1].Entry.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    ///     An edge window that wraps opens, its detail stating the grid offsets and cells the game reads; a window read
    ///     before the grid is listed with no view, no document and the reason, and is flagged as an edge window too.
    /// </summary>
    [Fact]
    public void Entries_FlagEdgeWindows_AndListAnUndefinedOneWithItsReason()
    {
        var grid = Grid();
        var wrapped = ArenaWildernessWindowPlanner.Plan(grid, AtTheEdge)[2];
        var undefined = Assert.Single(ArenaWildernessWindowPlanner.Plan(grid,
            [Site(ArenaWildernessSiteKind.Temple, 5, 0, 40, 10)]));

        var entries = Entries([wrapped, undefined], ArenaWorldIds.LocationWilderness(Province, Local), static d => d);

        var open = entries[0];
        Assert.Equal("arena/location/0:9/wilderness/window/-1,39", open.Entry.Id);
        Assert.True(open.Entry.HasMap2D && open.Entry.HasScene3D);
        Assert.Equal("arena/city/0:9/wilderness/-1,39", open.Document?.Id);
        Assert.Contains("edge window: the game reads its chunks at grid offsets 2495 = (63, 38), 2496 = (0, 39), " +
                        "2559 = (63, 39), 2560 = (0, 40)", open.Entry.Detail, StringComparison.Ordinal);
        var refused = entries[1];
        Assert.Equal("Abcdef wilderness (5, -1)", refused.Entry.Label);
        Assert.StartsWith("Wilderness (5, -1): P2 Q2.0; ", refused.Entry.Detail, StringComparison.Ordinal);
        Assert.Equal(WorldCapabilities.None, refused.Entry.Capabilities);
        Assert.Null(refused.Document);
        Assert.Contains("before the 4,096-byte wilderness grid", refused.Entry.UnavailableReason, StringComparison.Ordinal);
        Assert.Contains("edge window", refused.Entry.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A loaded window's dungeon doors (word 0x8000 | ITEM[15] = 0x8001 here) name the dungeon behind them as the
    ///     catalog lists it: the door at plane (93, 90) of window (31, 29) lies in chunk (32, 30) at (29, 26), entered from
    ///     window (31, 29) (seed 0x02C100E1 + 0x075F = 0x02C10840, one level); the one at (14, 113) in chunk (31, 30) at
    ///     (14, 49), entered from window (30, 30), not the window shown (seed 0x02C1087F, two levels). Only the first is
    ///     opened by the catalog here. A door in an edge window's wrapped chunk sits off the grid.
    /// </summary>
    [Fact]
    public void DungeonDoors_NameTheirDungeonAndWhereTheCatalogOpensIt()
    {
        var inf = ArenaInfFile.ParseText(ArenaSceneTestData.InfWithFlats("TREE.IMG", "*ITEM 15", "DENT.IMG"), "W00.INF");
        var planes = ArenaWorldTestData.Planes(ArenaMemoryPlanes.Pitch, ArenaMemoryPlanes.Pitch);
        ArenaWorldTestData.Set(planes.Map1, ArenaMemoryPlanes.Pitch, 93, 90, 0x8001);
        ArenaWorldTestData.Set(planes.Map1, ArenaMemoryPlanes.Pitch, 14, 113, 0x8001);
        ArenaWorldTestData.Set(planes.Map1, ArenaMemoryPlanes.Pitch, 20, 20, 0x8002);

        var doors = ArenaWorldWildernessWindows.DungeonDoors(planes, inf, 31, 29, 0x02C100E1, City,
            static (x, y) => (x, y) == (32, 30));

        Assert.Equal(2, doors.Count);
        Assert.Equal(new ArenaWorldCityDoor(93, 90, ArenaDoorAction.EnterInterior,
            "Dungeon entrance: Wilderness dungeon (chunk 32, 30), seed 0x02C10840, 1 level(s), entered from window " +
            "(31, 29); open it from its catalog entry under Abcdef wilderness"), doors[0]);
        Assert.Equal(new ArenaWorldCityDoor(14, 113, ArenaDoorAction.EnterInterior,
            "Dungeon entrance: Wilderness dungeon (chunk 31, 30), seed 0x02C1087F, 2 level(s), entered from window " +
            "(30, 30); the catalog does not open it"), doors[1]);
        Assert.Equal("Dungeon entrance: a dungeon door at window cell (-1, 40) of the edge window (-1, 39), off the " +
                     "wilderness grid: the window the game would enter it from is not established",
            ArenaWorldWildernessWindows.DungeonDoorLabel(-1, 39, 40, 104, 0x02C100E1, City, static (_, _) => true));
    }

    /// <summary>Without the .INF, or with an .INF that declares no ITEM[15], no dungeon door is named.</summary>
    [Fact]
    public void DungeonDoors_WithoutTheDoorItem_NameNothing()
    {
        var planes = ArenaWorldTestData.Planes(ArenaMemoryPlanes.Pitch, ArenaMemoryPlanes.Pitch);
        ArenaWorldTestData.Set(planes.Map1, ArenaMemoryPlanes.Pitch, 93, 90, 0x8001);
        var noItem = ArenaInfFile.ParseText(ArenaSceneTestData.InfWithFlats("TREE.IMG", "DENT.IMG"), "W00.INF");

        Assert.Empty(ArenaWorldWildernessWindows.DungeonDoors(planes, null, 31, 29, 0, City, static (_, _) => true));
        Assert.Empty(ArenaWorldWildernessWindows.DungeonDoors(planes, noItem, 31, 29, 0, City, static (_, _) => true));
    }

    private static List<ArenaWorldWindowEntry> Entries(IReadOnlyList<ArenaWildernessWindowPick> windows, string parent,
        Func<ArenaWorldDocument, ArenaWorldDocument> register)
    {
        return ArenaWorldWildernessWindows.Entries(new ArenaWorldWindowCity(Province, Local, City, Group, parent, 1), windows,
            ArenaSyntheticNames.Pools, register);
    }

    private static ArenaWildernessSite Site(ArenaWildernessSiteKind kind, int chunkX, int chunkY, int localX, int localY)
    {
        return new ArenaWildernessSite(kind, chunkX, chunkY, localX, localY, 9);
    }

    private static byte[] Grid()
    {
        var grid = new byte[ArenaWildernessWindow.GridLength];
        Array.Fill(grid, (byte)9);
        return grid;
    }
}
