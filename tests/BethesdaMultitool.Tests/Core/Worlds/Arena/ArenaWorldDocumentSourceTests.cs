using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The Arena world source as the world viewer host loads it (<see cref="ArenaWorldDocumentSource" />, slice S5), over
///     the synthetic install (<see cref="ArenaWorldTestData.CreateInstall" />) and in-memory levels: the registry opens it,
///     its presentations carry the catalog entry, a marker bridge and the Inspection text, and a browsed map file names its
///     catalog entry.
/// </summary>
public sealed class ArenaWorldDocumentSourceTests
{
    /// <summary>
    ///     START.MIF through the registry, as Explore &gt; Maps opens it: the catalog carries the source's generation; the map
    ///     presentation pairs the entry with its document and a materialized bridge the host resolves unchanged; the start
    ///     point (native (192, 320) on the 4 x 3 map) is described at voxel column 1, row 2, the game's numbering; the scene
    ///     presentation describes its one geometry element as 4 x 3 voxels with its Background line (an interior keeps the
    ///     viewer's clear color: <see cref="ArenaWorldSky.InteriorReason" />; review R-1), its expected interior Lighting
    ///     line before the model is read, and its element identity; and the browsed
    ///     names START.MIF (loose) and WILD001.RMD (archived) name catalog entries.
    /// </summary>
    [Fact]
    public async Task Registry_OpensTheInstall_AndPresentsStartMifInBothViews()
    {
        using var install = ArenaWorldTestData.CreateInstall();
        var token = TestContext.Current.CancellationToken;
        await using var source = ClassicWorldAdapters.TryOpen(GameProfiles.For(BethesdaGame.Arena), install.Root, 7);
        Assert.NotNull(source);

        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(7, catalog.SourceGeneration);
        Assert.True(catalog.TryGetEntry(source.EntryForAsset("START.MIF")!, out var start));
        Assert.Equal("arena/mif/START.MIF", start.Id);
        Assert.True(catalog.TryGetEntry(source.EntryForAsset("WILD001.RMD")!, out _));

        var map = await source.LoadMapAsync(start, token);

        Assert.NotNull(map);
        Assert.Same(start, map.Entry);
        Assert.NotNull(map.Elements);
        Assert.Same(map.Elements, map.ResolveElements());
        Assert.NotNull(map.ResolveInspection());
        var marker = Assert.Single(map.Document.Layers.SelectMany(static layer => layer.Markers),
            static candidate => candidate.CategoryIndex == ArenaWorldLegend.Start);
        Assert.True(map.Elements.TryGetTarget(marker.Id, out var target));
        var details = map.Describe!(target);
        Assert.Equal("Start point 0", details.DisplayName);
        Assert.Equal(
            new[]
            {
                Property("Category", "Start points"), Property("Voxel (column, row)", "1, 2"),
                Property("Native position (x, z)", "192, 320"), Property("Element ID", "0x0100000000020001")
            },
            details.Properties);
        Assert.Null(details.Bounds);

        var scene = await source.LoadSceneAsync(start, token);

        Assert.NotNull(scene);
        Assert.Same(start, scene.Entry);
        var geometry = scene.DescribeElement!(Assert.Single(scene.Document.Instances).Id);
        Assert.NotNull(geometry);
        Assert.Equal(start.Label, geometry.DisplayName);
        Assert.Equal(
            new[]
            {
                Property("Category", ArenaWorldInspection.GeometryCategory), Property("Size (voxels)", "4 x 3"),
                Property(ArenaWorldSky.PropertyName, "none, the viewer's clear color: " + ArenaWorldSky.InteriorReason),
                Property(ArenaWorldInspection.LightingProperty,
                    "the model is not read yet; expected: ACD.EXE's, by Shared palette light programs: an " +
                    "interior: NORMAL.LGT, fog color 0x70, C8E7 14, C8E9 13, BB02 8, the player's light 320 (no " +
                    "Light effect), the level's S: flats at five eighths of 256 S; the flats' table as the level " +
                    "load builds it, rows 13 and 14 16 zeros then C3C6 (Assumed: the level entered fresh, in " +
                    "clear weather by day; a rebuild the player's history made, 2294:0B8A or 2294:0B78..0B85, " +
                    "would make them all C3C6); palette entries 1 to 8 and 0x71 as PAL.COL stores them (the " +
                    "interior DAC is not traced)"),
                Property("Element ID", "0x4000000000000000")
            },
            geometry.Properties);
        Assert.Null(scene.DescribeElement!(marker.Id));
    }

    /// <summary>
    ///     A door at voxel column 1, row 0 of a 4 x 3 level is described at that voxel, its native position (x 192 runs west,
    ///     z 64) and its voxel as the highlight (map x 256 to 384, the game's automap orientation, east right). The near
    ///     miss, the unmirrored reading, would name column 2 and native x 320. An occurrence of another domain is refused.
    /// </summary>
    [Fact]
    public void Describe_NamesTheGamesVoxel_NotItsMirror()
    {
        var planes = ArenaWorldTestData.Planes(4, 3);
        ArenaWorldTestData.Set(planes.Map1, 4, 1, 0, 0xB001);
        var document = ArenaWorldMapBuilder.Build(ArenaWorldTestData.Level(planes), new object(), 3).Document;
        var entry = new WorldEntry("arena/mif/TEST.MIF", "TEST", WorldEntryKind.Interior, "arena.maps",
            WorldCapabilities.Map2D, 3);

        var presentation = ArenaWorldInspection.MapPresentation(entry, document);

        var door = Assert.Single(document.Layers.SelectMany(static layer => layer.Markers));
        Assert.Equal(ArenaWorldLegend.Door, door.CategoryIndex);
        Assert.True(presentation.ResolveElements()!.TryGetTarget(door.Id, out var target));
        var details = presentation.Describe!(target);
        Assert.Equal("Door", details.DisplayName);
        Assert.Equal(
            new[]
            {
                Property("Category", "Doors"), Property("Voxel (column, row)", "1, 0"),
                Property("Native position (x, z)", "192, 64"), Property("Element ID", "0x0200000000000001")
            },
            details.Properties);
        Assert.Equal(new MapRectangle(256, 0, 128, 128), details.Bounds);
        var foreign = new InspectionTarget(new InspectionDomain(new object(), 3, "other", typeof(object), "marker", 1), 0);
        Assert.Throws<ArgumentException>(() => presentation.Describe(foreign));
    }

    /// <summary>
    ///     A browsed .MIF opens its map's entry and a .RMD its chunk's, by upper-case file name with either separator;
    ///     everything else, and a bare extension or folder, opens nothing. The registry's adapter maps names the same way.
    /// </summary>
    [Theory]
    [InlineData("START.MIF", "arena/mif/START.MIF")]
    [InlineData("start.mif", "arena/mif/START.MIF")]
    [InlineData(@"ARENA\Mage6.Mif", "arena/mif/MAGE6.MIF")]
    [InlineData("maps/WILD001.RMD", "arena/rmd/WILD001.RMD")]
    [InlineData("PAL.COL", null)]
    [InlineData("TEMPLATE.DAT", null)]
    [InlineData("START.MIF.BAK", null)]
    [InlineData(".MIF", null)]
    [InlineData(@"MIFS\", null)]
    [InlineData("", null)]
    public void EntryForAsset_MapsMapFilesToTheirEntries(string path, string? expected)
    {
        Assert.Equal(expected, ArenaWorldDocumentSource.EntryForAsset(path));
        Assert.Equal(expected, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Arena))!.EntryForAsset(path));
    }

    private static KeyValuePair<string, string> Property(string name, string value)
    {
        return new KeyValuePair<string, string>(name, value);
    }
}
