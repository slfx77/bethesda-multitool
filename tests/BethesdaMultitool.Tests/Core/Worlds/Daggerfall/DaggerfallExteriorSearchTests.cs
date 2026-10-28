using BethesdaMultitool.Core.Worlds.Daggerfall;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Daggerfall;

/// <summary>
///     A Daggerfall exterior is found by its location's name (GUI review 2026-10-12, B9 finding 2): every exterior entry's
///     detail opens with the location's name, as the dungeon entry's opens with the dungeon's, so the Worlds pane's search
///     (Shared's <see cref="WorldCatalogFilter" />, which matches an entry's label or detail and keeps a match's children
///     hidden unless they match) returns the exterior with its location. Synthetic install only
///     (<see cref="DaggerfallWorldTestData.CreateInstall" />).
/// </summary>
public sealed class DaggerfallExteriorSearchTests
{
    private const string Hold = "daggerfall/location/17/0";
    private const string HoldExterior = "daggerfall/location/17/0/exterior";
    private const string HoldDungeon = "daggerfall/location/17/0/dungeon";
    private const string City = "daggerfall/location/17/1";
    private const string CityExterior = "daggerfall/location/17/1/exterior";
    private const string HoldWilderness = "daggerfall/location/17/0/wilderness";
    private const string CityWilderness = "daggerfall/location/17/1/wilderness";

    /// <summary>The four exteriors, in catalog order: Test Manor's, Test Ruin's, Test Hold's and Test City's.</summary>
    private static readonly string[] ExteriorIds =
    [
        "daggerfall/location/0/0/exterior", "daggerfall/location/0/1/exterior", HoldExterior, CityExterior
    ];

    /// <summary>
    ///     Their details: the location's name, then the header grid (Test Manor and Test Hold leave it 0 x 0), the distinct
    ///     resolved blocks and the slots BLOCKS.BSA lacks (Test Ruin's GRVEAA05.RMB, Test City's TVRNGL03.RMB).
    /// </summary>
    private static readonly string[] ExteriorDetails =
    [
        "Test Manor: 0 x 0 RMB blocks (record header bytes 103 and 104)",
        "Test Ruin: 1 x 1 RMB blocks, 0 distinct, 1 not in BLOCKS.BSA",
        "Test Hold: 0 x 0 RMB blocks (record header bytes 103 and 104)",
        "Test City: 2 x 2 RMB blocks, 3 distinct, 1 not in BLOCKS.BSA"
    ];

    /// <summary>
    ///     What "Test City" matches, in catalog order: the city by its label, its exterior and its wilderness by their
    ///     details.
    /// </summary>
    private static readonly string[] CityMatches = [City, CityExterior, CityWilderness];

    /// <summary>
    ///     What "Test Hold" matches, in catalog order: the keep by its label, its exterior, its dungeon and its wilderness by
    ///     their details.
    /// </summary>
    private static readonly string[] HoldMatches = [Hold, HoldExterior, HoldDungeon, HoldWilderness];

    /// <summary>Test City's children, both shown by the search because both match.</summary>
    private static readonly string[] CityChildren = [CityExterior, CityWilderness];

    /// <summary>Test Hold's children, all shown by the search because all match.</summary>
    private static readonly string[] HoldChildren = [HoldExterior, HoldDungeon, HoldWilderness];

    /// <summary>
    ///     Every exterior keeps the label "Exterior" and its detail opens with its location entry's label and a colon, the
    ///     dungeon detail's form; the four details are pinned whole.
    /// </summary>
    [Fact]
    public async Task EveryExteriorDetail_OpensWithItsLocationsName()
    {
        var catalog = await LoadCatalogAsync();

        var exteriors = catalog.Entries
            .Where(static entry => entry.Label == DaggerfallWorldCatalogBuilder.ExteriorLabel).ToList();

        Assert.Equal(ExteriorIds, exteriors.Select(static entry => entry.Id));
        foreach (var exterior in exteriors)
        {
            var parentId = exterior.ParentId;
            Assert.NotNull(parentId);
            var location = Entry(catalog, parentId);
            Assert.StartsWith(location.Label + ": ", exterior.Detail, StringComparison.Ordinal);
        }

        Assert.Equal(ExteriorDetails, exteriors.Select(static entry => entry.Detail));
    }

    /// <summary>
    ///     Searching a location's name returns its exterior, a child the search shows only because it matches: "Test City"
    ///     matches the city, its exterior and its wilderness, and "Test Hold" the keep, its exterior, its dungeon and its
    ///     wilderness, the GUI's "Daggerfall" case. With the old detail (the grid alone) "Test City" matched the city only and hid its exterior, so this fails
    ///     there; and "Test Hold" leaves Test City's exterior hidden, so a filter that showed every entry fails too.
    /// </summary>
    [Fact]
    public async Task SearchingALocationsName_FindsItsExterior()
    {
        var catalog = await LoadCatalogAsync();

        var cityFilter = new WorldCatalogFilter(catalog, "Test City");
        var holdFilter = new WorldCatalogFilter(catalog, "Test Hold");

        Assert.DoesNotContain("City", Entry(catalog, CityExterior).Label, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(CityMatches, catalog.Entries.Where(cityFilter.Matches).Select(static entry => entry.Id));
        Assert.Equal(CityChildren, cityFilter.GetVisibleChildren(City).Select(static entry => entry.Id));
        Assert.Equal(HoldMatches, catalog.Entries.Where(holdFilter.Matches).Select(static entry => entry.Id));
        Assert.Equal(HoldChildren, holdFilter.GetVisibleChildren(Hold).Select(static entry => entry.Id));
        Assert.False(holdFilter.IsVisible(Entry(catalog, CityExterior)));
    }

    private static async Task<WorldCatalog> LoadCatalogAsync()
    {
        using var install = DaggerfallWorldTestData.CreateInstall();
        await using var source = DaggerfallWorldSource.Open(install.Root);
        return await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
