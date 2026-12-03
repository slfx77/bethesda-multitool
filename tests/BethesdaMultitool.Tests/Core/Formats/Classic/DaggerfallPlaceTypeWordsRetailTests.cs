using System.Globalization;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Bsa.Index;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) checks of DF-PLACE-TYPE-WORDS on the Steam install's ARENA2: the record views'
///     words add up to counts measured before this code by independent walks. The location type totals are
///     DaggerfallMapsRetailTests' (an independent Python walk of MAPS.BSA, 2026-09-02: 15,251 locations, 410 cities,
///     1,841 farms, 2 ships); the building census is DF-QUEST-VALUES' (verify/out/v15_maps_buildings.txt: 328,499
///     MAPS.BSA buildings, 31,050 of type 23); the book tiers and quest marker selectors are Foundation-aux's
///     (record-labels/classic/DAGGERFALL.md: +0xE4 values 1, 2, 3 and 4 on 54, 17, 7 and 13 of the 91 books; 258
///     dynamic places in the 232 programs, every one -1, 0 or 1, and the five places it names by quest and file
///     offset).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class DaggerfallPlaceTypeWordsRetailTests
{
    private static readonly string[] KnownTypeWords =
    [
        "Dungeon (Labyrinth)", "Dungeon (Keep)", "Dungeon (Ruin)", "Dungeon (Graveyard)", "Dungeon (Coven)",
        "Home (Farm)", "Home (Wealthy)", "Home (Poor)", "Temple", "Temple (Cult)", "Town (City)", "Town (Hamlet)",
        "Town (Village)", "Town (Tavern)", "Your ship"
    ];

    // How a local or remote place row ends for the three selectors the game reads (+8 = 0, 1 and -1).
    private static readonly string[] MarkerEnds = [", Quest marker", ", Quest item marker", ", Any quest marker"];

    /// <summary>
    ///     Every region's types list, summed over the 62 regions by its words: 15,251 locations, 410 "Town (City)",
    ///     1,841 "Home (Farm)" and 2 "Your ship", every word one of the fifteen, each region's list in the travel map's
    ///     group order; the city of Daggerfall (region 17) reads "Town (City)". A type in the wrong words or group
    ///     moves a total or breaks the order.
    /// </summary>
    [Fact]
    public void Steam_RegionTypeLists_AddUpToTheMeasuredTypes()
    {
        var maps = OpenMaps();
        var regions = maps.Regions.Select(DaggerfallRecordSource.BuildRegionRecord).ToList();
        var records = Collection(regions);

        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var region in regions)
        {
            var byType = Rows(region, records).SingleOrDefault(row => row.Name == "By type");
            if (byType is null)
            {
                continue;
            }

            var order = byType.SubItems!.Select(item => Array.IndexOf(KnownTypeWords, item.Name)).ToList();
            Assert.DoesNotContain(-1, order);
            Assert.Equal(order.Order(), order);
            foreach (var item in byType.SubItems!)
            {
                totals[item.Name] = totals.GetValueOrDefault(item.Name) + Count(item.Value);
            }
        }

        Assert.Equal(15_251, totals.Values.Sum());
        Assert.Equal(15, totals.Count);
        Assert.Equal(410, totals["Town (City)"]);
        Assert.Equal(1_841, totals["Home (Farm)"]);
        Assert.Equal(2, totals["Your ship"]);

        var daggerfall = maps.Regions[17];
        var city = Assert.Single(daggerfall.Locations, location => location.Name == "Daggerfall");
        var cityRecord = DaggerfallRecordSource.BuildLocationRecord(daggerfall, city);
        Assert.Equal("Town (City)",
            Assert.Single(Rows(cityRecord, Collection([cityRecord])), row => row.Name == "Type").Value);
    }

    /// <summary>
    ///     Every location's buildings list, summed over the 15,251 locations: 328,499 buildings, 31,050 of them "City
    ///     Wall" (type 23), and no "Town 23" left. Near miss: a label on the wrong type moves the City Wall total.
    /// </summary>
    [Fact]
    public void Steam_LocationBuildingLists_CountTheCensusCityWalls()
    {
        var maps = OpenMaps();
        var locations = maps.Regions
            .SelectMany(region => region.Locations.Select(location =>
                DaggerfallRecordSource.BuildLocationRecord(region, location)))
            .ToList();
        var records = Collection(locations);

        long buildings = 0;
        long walls = 0;
        foreach (var location in locations)
        {
            var list = Rows(location, records)
                .SingleOrDefault(row => row.Name == "Buildings" && row.SubItems is not null);
            if (list is null)
            {
                continue;
            }

            Assert.DoesNotContain(list.SubItems!, item => item.Name == "Town 23");
            buildings += list.SubItems!.Sum(item => Count(item.Value));
            walls += list.SubItems!.Where(item => item.Name == "City Wall").Sum(item => Count(item.Value));
        }

        Assert.Equal(15_251, locations.Count);
        Assert.Equal(328_499, buildings);
        Assert.Equal(31_050, walls);
    }

    /// <summary>
    ///     The 91 books' minimum random-book tiers: 1 on 54, 2 on 17, 3 on 7 and 4 on 13, every row in Advanced.
    /// </summary>
    [Fact]
    public void Steam_Books_ShowTheirMinimumRandomBookTiers()
    {
        var directory = Path.Combine(RequireArena2(), "BOOKS");
        Assert.SkipWhen(!Directory.Exists(directory), RealAssetPaths.SkipMessage("BOOKS"));
        var books = Directory.EnumerateFiles(directory)
            .Where(path => DaggerfallBookFile.IsBookFileName(Path.GetFileName(path)))
            .Select(path => DaggerfallRecordSource.BuildBookRecord(
                DaggerfallBookFile.Parse(File.ReadAllBytes(path), Path.GetFileName(path))))
            .ToList();
        var records = Collection(books);

        var tiers = books
            .Select(book => Assert.Single(Rows(book, records), row => row.Name == "Minimum random-book tier"))
            .ToList();

        Assert.Equal(91, tiers.Count);
        Assert.All(tiers, tier => Assert.True(tier.IsAdvanced));
        var histogram = tiers.GroupBy(tier => tier.Value, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        Assert.Equal(4, histogram.Count);
        Assert.Equal(54, histogram["1"]);
        Assert.Equal(17, histogram["2"]);
        Assert.Equal(7, histogram["3"]);
        Assert.Equal(13, histogram["4"]);
    }

    /// <summary>
    ///     The quest pages of the 232 programs: 258 local or remote place rows, each naming its marker, none as stored;
    ///     $CUREVAM's dungeon place a quest marker, $CUREWER's dungeon place a quest item marker and its building place
    ///     a quest marker, B0C00Y05's dungeon place any quest marker and A0C00Y00's building place a quest item marker
    ///     (the places Foundation-aux read by file offset: 0x6A, 0x90, 0xC0, 0x5C and 0x102).
    /// </summary>
    [Fact]
    public void Steam_QuestPlaces_NameTheirMarkers()
    {
        var arena2 = RequireArena2();
        var catalog = new EnglishCatalog();
        var rows = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var name in DaggerfallQuestFile.EnumerateNames(arena2))
        {
            var quest = DaggerfallQuestFile.Load(arena2, name);
            if (quest.Program is null)
            {
                continue;
            }

            var document = DaggerfallQuestDocument.Build(DaggerfallQuestView.Build(quest), new object(), 0).Document;
            rows[quest.Name] = document.Sections
                .Where(section => section.Title.Resolve(catalog) == "Places")
                .SelectMany(section => section.Properties)
                .Select(property => property.Value.Resolve(catalog))
                .Where(value => value.StartsWith("local ", StringComparison.Ordinal) ||
                                value.StartsWith("remote ", StringComparison.Ordinal))
                .ToList();
        }

        Assert.Equal(232, rows.Count);
        Assert.Equal(258, rows.Values.Sum(list => list.Count));
        Assert.All(rows.Values.SelectMany(list => list), value =>
        {
            Assert.DoesNotContain("marker selector", value, StringComparison.Ordinal);
            Assert.Contains(MarkerEnds, end => value.EndsWith(end, StringComparison.Ordinal));
        });
        Assert.Contains(rows["$CUREVAM"], value => IsPlace(value, "dungeon", "Quest marker"));
        Assert.Contains(rows["$CUREWER"], value => IsPlace(value, "dungeon", "Quest item marker"));
        Assert.Contains(rows["$CUREWER"], value => IsPlace(value, "building", "Quest marker"));
        Assert.Contains(rows["B0C00Y05"], value => IsPlace(value, "dungeon", "Any quest marker"));
        Assert.Contains(rows["A0C00Y00"], value => IsPlace(value, "building", "Quest item marker"));
        Assert.Empty(catalog.Missing);
    }

    private static bool IsPlace(string value, string kind, string marker)
    {
        return value.Contains(" " + kind + ", type ", StringComparison.Ordinal) &&
               value.EndsWith(", " + marker, StringComparison.Ordinal);
    }

    private static string RequireArena2()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        return root;
    }

    private static DaggerfallMapsFile OpenMaps()
    {
        var path = Path.Combine(RequireArena2(), "MAPS.BSA");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("MAPS.BSA"));
        return DaggerfallMapsFile.Open(ArchiveReader.Opener, path);
    }

    private static RecordCollection Collection(IEnumerable<GenericEsmRecord> records)
    {
        var collection = new RecordCollection { Game = BethesdaGame.Daggerfall };
        collection.GenericRecords.AddRange(records);
        return collection;
    }

    private static List<EsmPropertyEntry> Rows(GenericEsmRecord record, RecordCollection records)
    {
        Assert.True(ClassicRecordViews.TryBuild(record, records, out var model));
        return RecordDetailPropertyAdapter.Convert(model!);
    }

    private static long Count(string? value)
    {
        return long.Parse(value!, NumberStyles.AllowThousands, CultureInfo.InvariantCulture);
    }

    private sealed class EnglishCatalog : IStringCatalog
    {
        public SortedSet<string> Missing { get; } = new(StringComparer.Ordinal);

        public CultureInfo Culture => CultureInfo.InvariantCulture;

        public string GetString(string key)
        {
            if (EnglishResources.All.TryGetValue(key, out var text))
            {
                return text;
            }

            Missing.Add(key);
            return key;
        }

        public string Format(string key, params object?[] arguments)
        {
            return string.Format(CultureInfo.InvariantCulture, GetString(key), arguments);
        }
    }
}
