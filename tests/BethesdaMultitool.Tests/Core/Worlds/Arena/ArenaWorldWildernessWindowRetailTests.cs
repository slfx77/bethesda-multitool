using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the listed wilderness windows on the retail install, against the package's
///     independent Python reference (TestOutput/arena-wilderness-windows-20261012, scratch/reference.py: the grid of every
///     city from the v1.07 tables and CITYDATA.00, checked against the RE verifier's emulated grid hashes 256 of 256; the
///     tavern, temple and dungeon door voxels of every WILD block and the names of every cell from the two RE verifiers'
///     tables, which the game's own code produced in emulation).
/// </summary>
/// <remarks>
///     Two of the building-names verifier's cell vectors are found on the maps a player meets just north of two cities:
///     cell (31, 29) Queen's Dagger / Brotherhood of Mercy and cell (32, 29) Haunted Griffin / Conclave of Mercy (the
///     verifier's window (31, 31) vectors name cells of the city's own quarters, which hold no tavern or temple in retail,
///     so no catalog window can carry them).
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class ArenaWorldWildernessWindowRetailTests
{
    private const int Cities = 256;
    private const int Windows = 1886;
    private const int ListedDungeons = 1059;
    private const int Taverns = 297678;
    private const int Temples = 255358;

    /// <summary>SHA-256 of "p:l x,y full-label\n" retained in entry details, in city and catalog order.</summary>
    private const string WindowsSha256 = "da64463b31d7b03e31fa09142fdcf544ac39d620cc1120c34a40c451051c434f";

    /// <summary>SHA-256 of "p:l cx,cy\n" over every wilderness dungeon entry, in the same order.</summary>
    private const string DungeonsSha256 = "1b5c29580bc4b4a78dd086099015df0244d6eca38433e2c8b4b4b48f8e2507c8";

    private const string WindowChild = "/wilderness/window/";
    private const string DungeonChild = "/wilderness/dungeon/";

    /// <summary>
    ///     Every city's wilderness lists the windows of its two nearest taverns, two nearest temples and four nearest dungeon
    ///     doors, retaining the reference labels in their details (1,886 windows, no edge window, each opening its own
    ///     document at its corner), and the dungeons of the doors those windows show (1,059, including the nearest 1,024).
    /// </summary>
    [Fact]
    public async Task EveryCity_ListsItsWindowsAndDoors_AsTheReferenceDoes()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var result = await source.LoadCatalogResultAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        var catalog = result.Catalog;

        Assert.Equal(Cities, result.WindowCensus.Count);
        Assert.All(result.WindowCensus, static census => Assert.Null(census.Reason));
        Assert.Equal(Taverns, result.WindowCensus.Sum(static census => census.Taverns));
        Assert.Equal(Temples, result.WindowCensus.Sum(static census => census.Temples));
        Assert.Equal(Windows, result.WindowCensus.Sum(static census => census.Windows));
        Assert.Equal(0, result.WindowCensus.Sum(static census => census.EdgeWindows + census.UndefinedWindows));
        Assert.Equal(ListedDungeons, result.DoorCensus.Sum(static census => census.Listed));

        var windowLines = new StringBuilder();
        var dungeonLines = new StringBuilder();
        foreach (var city in result.WindowCensus)
        {
            var prefix = string.Create(CultureInfo.InvariantCulture, $"{city.Province}:{city.Local} ");
            foreach (var child in catalog.GetChildren(ArenaWorldIds.LocationWilderness(city.Province, city.Local)))
            {
                var tail = child.Id[(child.Id.LastIndexOf('/') + 1)..];
                if (child.Id.Contains(WindowChild, StringComparison.Ordinal))
                {
                    Assert.True(child.HasMap2D && child.HasScene3D, child.Id);
                    Assert.Equal(WorldEntryKind.Wilderness, child.Kind);
                    Assert.True(source.TryGetTarget(child.Id, out var target));
                    var (x, y) = Assert.NotNull(target.Document?.Window);
                    Assert.Equal(ArenaWorldIds.Wilderness(city.Province, city.Local, x, y), target.Document.Id);
                    Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"{x},{y}"), tail);
                    var detail = child.Detail;
                    Assert.NotNull(detail);
                    var explanation = detail.IndexOf("; the 2 x 2 chunk window at ", StringComparison.Ordinal);
                    Assert.True(explanation > 0, child.Id);
                    windowLines.Append(prefix).Append(tail).Append(' ').Append(detail.AsSpan(0, explanation)).Append('\n');
                }
                else if (child.Id.Contains(DungeonChild, StringComparison.Ordinal))
                {
                    dungeonLines.Append(prefix).Append(tail).Append('\n');
                }
            }
        }

        Assert.Equal(WindowsSha256, Sha256(windowLines));
        Assert.Equal(DungeonsSha256, Sha256(dungeonLines));
    }

    /// <summary>
    ///     Thorkan Park (province 0, local 24): the window just north of the city, (31, 29), is listed for its nearest tavern
    ///     and retains "Queen's Dagger, Conclave of Mercy, Haunted Griffin" in its details. Its map marks the two
    ///     Queen's Dagger doors of cell (31, 29) and the Conclave of Mercy and Haunted Griffin doors of cell (32, 29), using
    ///     the verifier's names for those cells, and its scene shares the map's frame. The city's default window, (31, 31),
    ///     holds only the city's quarters and marks no tavern or temple.
    /// </summary>
    [Fact]
    public async Task ThorkanPark_WindowNorthOfTheCity_NamesItsTavernsAndTemples()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.LocationWildernessWindow(0, 24, 31, 29), out var entry));
        Assert.Equal("Thorkan Park wilderness (31, 29)", entry.Label);
        Assert.StartsWith("Wilderness (31, 29): Queen's Dagger, Conclave of Mercy, Haunted Griffin; ", entry.Detail,
            StringComparison.Ordinal);
        Assert.True(new WorldCatalogFilter(catalog, "Haunted Griffin").Matches(entry));
        Assert.Equal(ArenaWorldIds.LocationWilderness(0, 24), entry.ParentId);

        var map = await source.LoadMapAsync(entry, token);
        var scene = await source.LoadSceneAsync(entry, token);

        Assert.NotNull(map);
        Assert.NotNull(scene);
        Assert.Equal(new MapRectangle(0, 0, 128 * 128, 128 * 128), map.Document.Bounds);
        Assert.Equal("arena/city/0:24/wilderness/31,29", map.Document.Coordinates.WorldId);
        Assert.True(scene.Coordinates.HasSameFrame(map.Document.Coordinates));
        var doors = BuildingDoorLabels(map);
        Assert.Equal(2, doors.Count(static label => label == "Tavern 'Queen's Dagger' (wilderness cell 31,29)"));
        Assert.Equal(2, doors.Count(static label => label == "Temple 'Conclave of Mercy' (wilderness cell 32,29)"));
        Assert.Single(doors, static label => label == "Tavern 'Haunted Griffin' (wilderness cell 32,29)");
        Assert.Equal(5, doors.Count);

        Assert.True(catalog.TryGetEntry(ArenaWorldIds.LocationWilderness(0, 24), out var outside));
        var outsideMap = await source.LoadMapAsync(outside, token);
        Assert.NotNull(outsideMap);
        Assert.DoesNotContain(BuildingDoorLabels(outsideMap),
            static label => label.StartsWith("Tavern", StringComparison.Ordinal) ||
                            label.StartsWith("Temple", StringComparison.Ordinal));
    }

    /// <summary>
    ///     Ebon Wastes (province 0, local 18): window (31, 29) shows Queen's Dagger and Brotherhood of Mercy (cell (31, 29))
    ///     and two dungeon doors. Each door's marker names its dungeon, keyed by the door's own window (one is entered from
    ///     (30, 30), not the window shown), and both dungeons are listed beside the window, opening those documents.
    ///     Ebonheart (province 3, local 0) draws the same grid (its name starts with the same four bytes, the grid's seed),
    ///     so its window retains the same details under its own city label, and its doors' seeds add its city word
    ///     0x02C100E1: the key and the seed are the city's.
    /// </summary>
    [Fact]
    public async Task EbonWastes_WindowNamesItsDungeonDoors_AndTheirDungeonsAreListedBeside()
    {
        await using var source = OpenRetail();
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);
        Assert.SkipWhen(source.GeneratorUnavailableReason is not null,
            "The Arena city generator is unavailable: " + source.GeneratorUnavailableReason);
        Assert.SkipWhen(source.RandomDungeonsUnavailableReason is not null,
            "Random dungeons are unavailable: " + source.RandomDungeonsUnavailableReason);
        const string label = "Wilderness (31, 29): Queen's Dagger, Brotherhood of Mercy, 2 dungeon doors";
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.LocationWildernessWindow(0, 18, 31, 29), out var wastes));
        Assert.True(catalog.TryGetEntry(ArenaWorldIds.LocationWildernessWindow(3, 0, 31, 29), out var heart));
        Assert.Equal("Ebon Wastes wilderness (31, 29)", wastes.Label);
        Assert.Equal("Ebonheart wilderness (31, 29)", heart.Label);
        Assert.StartsWith(label + "; ", wastes.Detail, StringComparison.Ordinal);
        Assert.StartsWith(label + "; ", heart.Detail, StringComparison.Ordinal);

        var doors = BuildingDoorLabels(await source.LoadMapAsync(wastes, token));
        var heartDoors = BuildingDoorLabels(await source.LoadMapAsync(heart, token));

        Assert.Contains("Tavern 'Queen's Dagger' (wilderness cell 31,29)", doors);
        Assert.Contains("Temple 'Brotherhood of Mercy' (wilderness cell 31,29)", doors);
        Assert.Contains("Dungeon entrance: Wilderness dungeon (chunk 32, 30), seed 0x0000075F, 1 level(s), entered from " +
                        "window (31, 29); open it from its catalog entry under Ebon Wastes wilderness", doors);
        Assert.Contains("Dungeon entrance: Wilderness dungeon (chunk 31, 30), seed 0x0000079E, 2 level(s), entered from " +
                        "window (30, 30); open it from its catalog entry under Ebon Wastes wilderness", doors);
        Assert.Contains("Dungeon entrance: Wilderness dungeon (chunk 32, 30), seed 0x02C10840, 1 level(s), entered from " +
                        "window (31, 29); open it from its catalog entry under Ebonheart wilderness", heartDoors);
        Assert.True(source.TryGetTarget(wastes.Id, out var wastesTarget));
        Assert.True(source.TryGetTarget(heart.Id, out var heartTarget));
        Assert.Equal("arena/city/0:18/wilderness/31,29", wastesTarget.Document?.Id);
        Assert.Equal("arena/city/3:0/wilderness/31,29", heartTarget.Document?.Id);

        foreach (var (chunk, document) in new[]
                 {
                     ("32,30", "arena/city/0:18/dungeon/31,29/L00"), ("31,30", "arena/city/0:18/dungeon/30,30/L00")
                 })
        {
            Assert.True(catalog.TryGetEntry(ArenaWorldIds.LocationWilderness(0, 18) + "/dungeon/" + chunk, out var dungeon));
            Assert.Equal(wastes.ParentId, dungeon.ParentId);
            Assert.True(source.TryGetTarget(dungeon.Id, out var target));
            Assert.Equal(document, target.Document?.Id);
        }
    }

    private static List<string> BuildingDoorLabels(ArenaWorldMapResult? map)
    {
        Assert.NotNull(map);
        return
        [
            .. map.Document.Layers.SelectMany(static layer => layer.Markers)
                .Where(static marker => marker.CategoryIndex == ArenaWorldLegend.BuildingDoor)
                .Select(static marker => marker.Label)
        ];
    }

    private static string Sha256(StringBuilder lines)
    {
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(lines.ToString())));
    }

    private static ArenaWorldSource OpenRetail()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Arena();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("The Elder Scrolls: Arena"));
        Assert.SkipWhen(!File.Exists(Path.Combine(root, ArenaLevelLibrary.GlobalArchiveName)),
            RealAssetPaths.SkipMessage("GLOBAL.BSA"));
        return ArenaWorldSource.Open(root);
    }
}
