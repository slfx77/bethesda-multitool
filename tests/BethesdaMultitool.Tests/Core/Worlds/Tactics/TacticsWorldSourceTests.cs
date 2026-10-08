using System.Globalization;
using BethesdaMultitool.Core.Worlds.Tactics;
using BethesdaMultitool.Tests.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Tactics;

/// <summary>
///     The Fallout Tactics world source over a synthetic install (<see cref="TacticsWorldTestData.CreateInstall" />): the
///     catalog's entries, identities, groups, order, details and reasons, the shadowed copy, the refusals, and disposal.
/// </summary>
public sealed class TacticsWorldSourceTests
{
    private const string Prefix = "tactics/mission/";

    private static readonly string[] CatalogOrder =
    [
        Prefix + "campaigns/missions/core/bunker01.mis",
        Prefix + "campaigns/missions/core/mission01.mis",
        Prefix + "campaigns/missions/core/mission01.mis@mis-core_a.bos",
        Prefix + "campaigns/missions/core/mission02.mis",
        Prefix + "campaigns/missions/special/missionz01.mis",
        Prefix + "missions/broken.mis",
        Prefix + "missions/ctf/flag2.mis",
        Prefix + "missions/ctf/flag10.mis",
        Prefix + "editor/ambientexample.mis",
        "tactics/archive/zz_empty.bos"
    ];

    /// <summary>The CTF maps in natural order (ordinal order would put Flag10 first).</summary>
    private static readonly string[] FlagLabels = ["Flag2", "Flag10"];

    private static readonly string[] RootGroups =
    [
        TacticsWorldIds.CampaignGroup, TacticsWorldIds.SpecialGroup, TacticsWorldIds.MultiplayerGroup,
        TacticsWorldIds.EditorGroup, TacticsWorldIds.UnreadableGroup
    ];

    private static readonly string[] CampaignTopLevel =
    [
        Prefix + "campaigns/missions/core/bunker01.mis", Prefix + "campaigns/missions/core/mission01.mis",
        Prefix + "campaigns/missions/core/mission02.mis"
    ];

    /// <summary>
    ///     Every copy is listed once, by group: the campaign (bunker01, the loose mission01 with the archived copy it shadows
    ///     beneath it, the refused mission02), the special encounter from the second archive, the multiplayer maps (the
    ///     unreadable Broken.mis directly in the group, then the CTF subgroup in natural order, Flag2 before Flag10), the
    ///     editor's example, and the empty archive the mount cannot open. The save is not listed. Each detail names the
    ///     copy's source, container version, size, roster, region grid, tile and placed-entity counts and its shadowing.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsEveryCopy_ByGroup_WithDetailsAndReasons()
    {
        using var install = TacticsWorldTestData.CreateInstall();
        await using var source = TacticsWorldSource.Open(install.Root, 6);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, catalog.SourceGeneration);
        Assert.Equal(CatalogOrder, catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(RootGroups, catalog.RootGroups.Select(static group => group.Id));
        var mode = Assert.Single(catalog.GetSubgroups(TacticsWorldIds.MultiplayerGroup));
        Assert.Equal(("tactics.multiplayer/ctf", "CTF"), (mode.Id, mode.Label));
        Assert.Equal(CampaignTopLevel, catalog.GetEntries(TacticsWorldIds.CampaignGroup).Select(static entry => entry.Id));
        Assert.All(catalog.Entries, static entry => Assert.False(entry.HasScene3D, entry.Id));

        var defaultSize = Size(TacticsWorldTestData.Mission("68", TacticsMissionWorldBuilder.Build()).Length);
        var mission01 = Entry(catalog, CatalogOrder[1]);
        Assert.Equal("mission01", mission01.Label);
        Assert.Equal(WorldEntryKind.Mission, mission01.Kind);
        Assert.Equal(WorldCapabilities.Map2D, mission01.Capabilities);
        Assert.Equal(3L, mission01.ContentCount);
        Assert.Null(mission01.ParentId);
        Assert.Equal(
            "core/campaigns/missions/core/mission01.mis, v69, " +
            Size(install.Size("core/" + TacticsWorldTestData.Mission01)) +
            " bytes, teams 2, regions 4 x 1, tiles 4, placed entities 3, loaded in place of the mis-core_A.bos copy",
            mission01.Detail);
        Assert.Equal(CatalogOrder[1], mission01.Coordinates?.WorldId);
        Assert.Equal("tactics.screen-pixel", mission01.Coordinates?.Units);
        Assert.False(mission01.Coordinates?.HasWorldMapping);

        var shadowed = Entry(catalog, CatalogOrder[2]);
        Assert.Equal("mission01 (mis-core_A.bos copy, shadowed)", shadowed.Label);
        Assert.Equal(CatalogOrder[1], shadowed.ParentId);
        Assert.Equal(WorldCapabilities.Map2D, shadowed.Capabilities);
        Assert.Equal(
            "mis-core_A.bos: campaigns/missions/core/mission01.mis, v68, " + defaultSize +
            " bytes, teams 2, regions 2 x 1, tiles 3, placed entities 0, shadowed by " +
            "core/campaigns/missions/core/mission01.mis, which the game loads", shadowed.Detail);
        Assert.Equal(CatalogOrder[2], Assert.Single(catalog.GetChildren(CatalogOrder[1])).Id);

        Assert.Equal(
            "mis-core_A.bos: campaigns/missions/core/bunker01.mis, v68, " + defaultSize +
            " bytes, teams 2, regions 2 x 1, tiles 3, placed entities 0", Entry(catalog, CatalogOrder[0]).Detail);
        Assert.StartsWith("Mis-Main_0.bos: campaigns/missions/special/MissionZ01.mis, v68, ",
            Entry(catalog, CatalogOrder[4]).Detail, StringComparison.Ordinal);
        Assert.Equal("MissionZ01", Entry(catalog, CatalogOrder[4]).Label);
        Assert.Equal(FlagLabels, catalog.GetEntries("tactics.multiplayer/ctf").Select(static entry => entry.Label));
    }

    /// <summary>
    ///     The refusals carry the readers' own messages: mission02's world walks one byte short of its end (the world
    ///     reader's check), Broken.mis is not a <c>&lt;world&gt;</c> at all (the container reader's probe), and the empty
    ///     archive does not open. The editor's example reads its two WIDE roster names (an ASCII-only roster reader would
    ///     count none), and the two container versions both read.
    /// </summary>
    [Fact]
    public async Task Catalog_SaysWhyACopyOpensNothing_AndReadsWideRostersAndBothVersions()
    {
        using var install = TacticsWorldTestData.CreateInstall();
        await using var source = TacticsWorldSource.Open(install.Root);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        var length = TacticsWorldTestData.DefaultWorldLength;
        var mission02 = Entry(catalog, CatalogOrder[3]);
        Assert.Equal(WorldCapabilities.None, mission02.Capabilities);
        Assert.Equal(string.Create(CultureInfo.InvariantCulture,
                $"mis-core_A.bos: campaigns/missions/core/mission02.mis @{length}: the mission world ends at {length} of {length + 1} bytes."),
            mission02.UnavailableReason);
        Assert.StartsWith("mis-core_A.bos: campaigns/missions/core/mission02.mis, v68, ", mission02.Detail,
            StringComparison.Ordinal);
        Assert.Null(mission02.Coordinates);
        Assert.Null(mission02.ContentCount);

        var broken = Entry(catalog, CatalogOrder[5]);
        Assert.Equal(TacticsWorldIds.MultiplayerGroup, broken.GroupId);
        Assert.Equal(WorldCapabilities.None, broken.Capabilities);
        Assert.Equal("core/missions/Broken.mis: does not open with the '<world>' tag.", broken.UnavailableReason);
        Assert.Equal("core/missions/Broken.mis, 14 bytes", broken.Detail);

        var archive = Entry(catalog, CatalogOrder[9]);
        Assert.Equal(("zz_empty.bos", WorldEntryKind.Other, WorldCapabilities.None),
            (archive.Label, archive.Kind, archive.Capabilities));
        Assert.Equal(
            "the archive does not open, so the mount treats it as empty and any mission in it is missing here",
            archive.UnavailableReason);

        var example = Entry(catalog, CatalogOrder[8]);
        Assert.Equal("ambientExample", example.Label);
        Assert.Equal(TacticsWorldIds.EditorGroup, example.GroupId);
        Assert.Equal(
            "core/editor/ambientExample.mis, v69, " + Size(install.Size("core/" + TacticsWorldTestData.AmbientExample)) +
            " bytes, teams 2, regions 2 x 1, tiles 3, placed entities 0", example.Detail);
        Assert.Contains(", v68, ", Entry(catalog, CatalogOrder[6]).Detail, StringComparison.Ordinal);
    }

    /// <summary>
    ///     Identities come from paths: a second install written the same way yields the same entries, a second load of one
    ///     install is the same catalog object, and a browsed mission maps to its path's entry whatever its case or separator
    ///     while anything else maps to nothing.
    /// </summary>
    [Fact]
    public async Task Catalog_IsStable_AndBrowsedMissionsOpenTheirEntries()
    {
        using var first = TacticsWorldTestData.CreateInstall();
        using var second = TacticsWorldTestData.CreateInstall();
        await using var a = TacticsWorldSource.Open(first.Root);
        await using var b = TacticsWorldSource.Open(second.Root);
        var token = TestContext.Current.CancellationToken;

        var left = await a.LoadCatalogAsync(token);
        var right = await b.LoadCatalogAsync(token);

        Assert.Equal(left.Entries.Select(static entry => entry.Id), right.Entries.Select(static entry => entry.Id));
        Assert.Same(left, await a.LoadCatalogAsync(token));
        Assert.Equal(CatalogOrder[1],
            TacticsWorldDocumentSource.EntryForAsset(@"campaigns\missions\core\MISSION01.mis"));
        Assert.Equal(CatalogOrder[4],
            TacticsWorldDocumentSource.EntryForAsset("/campaigns/missions/special/MissionZ01.mis"));
        Assert.True(left.TryGetEntry(TacticsWorldDocumentSource.EntryForAsset(@"missions\CTF\Flag10.mis")!, out _));
        Assert.Null(TacticsWorldDocumentSource.EntryForAsset(@"user\save\Snake.sav"));
        Assert.Null(TacticsWorldDocumentSource.EntryForAsset(@"tiles\test\floor.til"));
        Assert.Null(TacticsWorldDocumentSource.EntryForAsset("mis-core_A.bos"));
        Assert.Null(TacticsWorldDocumentSource.EntryForAsset(".mis"));
        Assert.Null(TacticsWorldDocumentSource.EntryForAsset(string.Empty));
    }

    /// <summary>
    ///     A map loads only for a copy that parses, each from its own layer: the shadowed copy's map is the archived world's
    ///     (2 regions, no entities), not the loose winner's (4 regions, 3 entities). No entry has a scene. An entry of another
    ///     generation, or one the catalog does not hold, is refused by every load.
    /// </summary>
    [Fact]
    public async Task Loads_FollowTheCapabilities_ReadEachCopyFromItsLayer_AndRefuseForeignEntries()
    {
        using var install = TacticsWorldTestData.CreateInstall();
        await using var document = TacticsWorldDocumentSource.Open(install.Root, 2);
        var source = document.Source;
        var token = TestContext.Current.CancellationToken;
        var catalog = await document.LoadCatalogAsync(token);

        var winner = await source.LoadMapAsync(Entry(catalog, CatalogOrder[1]), token);
        var shadowed = await source.LoadMapAsync(Entry(catalog, CatalogOrder[2]), token);

        Assert.NotNull(winner);
        Assert.NotNull(shadowed);
        Assert.Equal((4, 3), Counts(winner));
        Assert.Equal((2, 0), Counts(shadowed));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, CatalogOrder[3]), token));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, CatalogOrder[5]), token));
        Assert.Null(await source.LoadMapAsync(Entry(catalog, CatalogOrder[9]), token));
        Assert.Null(await document.LoadSceneAsync(Entry(catalog, CatalogOrder[1]), token));

        var mission01 = Entry(catalog, CatalogOrder[1]);
        var stale = new WorldEntry(mission01.Id, mission01.Label, mission01.Kind, mission01.GroupId,
            mission01.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await document.LoadMapAsync(stale, token));
        var foreign = new WorldEntry(Prefix + "elsewhere.mis", "elsewhere", WorldEntryKind.Mission,
            TacticsWorldIds.CampaignGroup, WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await document.LoadMapAsync(foreign, token));
        await Assert.ThrowsAsync<ArgumentException>(async () => await document.LoadSceneAsync(foreign, token));
    }

    /// <summary>
    ///     A missing directory is refused when opened, an install without <c>core</c> by its catalog load; a disposed source
    ///     refuses every later load, and disposing twice is harmless.
    /// </summary>
    [Fact]
    public async Task Open_RefusesAMissingInstall_AndDisposalRefusesLaterLoads()
    {
        Assert.Throws<DirectoryNotFoundException>(() =>
            TacticsWorldSource.Open(Path.Combine(Path.GetTempPath(), "bmt-no-tactics-" + Guid.NewGuid().ToString("N"))));
        var token = TestContext.Current.CancellationToken;
        using (var empty = new TacticsWorldTestData.Install())
        {
            await using var coreless = TacticsWorldSource.Open(empty.Root);
            await Assert.ThrowsAsync<DirectoryNotFoundException>(async () => await coreless.LoadCatalogAsync(token));
        }

        using var install = TacticsWorldTestData.CreateInstall();
        await using var document = TacticsWorldDocumentSource.Open(install.Root, 0);
        var catalog = await document.LoadCatalogAsync(token);
        var entry = Entry(catalog, CatalogOrder[1]);

        await document.DisposeAsync();
        await document.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await document.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await document.LoadMapAsync(entry, token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await document.LoadSceneAsync(entry, token));
    }

    private static (int Regions, int Entities) Counts(TacticsWorldMapResult map)
    {
        var layers = map.Document.Layers;
        return (layers.Single(static layer => layer.Id == TacticsWorldMapBuilder.RegionsLayerId).Markers.Count,
            layers.Single(static layer => layer.Id == TacticsWorldMapBuilder.EntitiesLayerId).Markers.Count);
    }

    private static string Size(long bytes)
    {
        return bytes.ToString("N0", CultureInfo.InvariantCulture);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }
}
