using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Stormhold and Dawnstar world source over synthetic installs (<see cref="TravelsWorldTestData" />), as a JAR
///     and as the directory it was unpacked into: the catalog's entries, identities, order, labels, details and
///     reasons, the loads, the refusals and disposal, the records it agrees with, and Explore's own path through the
///     registry. Every expected layout figure is the independent Python mirror's
///     (<c>scratch/travels-world/out_synthetic.txt</c>).
/// </summary>
public sealed class TravelsWorldSourceTests
{
    private const string Layout = "travels/dungeons";

    // The store's refusal for an install without Stormhold's pictures, its period trimmed (the catalog's detail form).
    private const string NoPictures = "Stormhold draws its view from floor3.png, which the install does not hold";

    // A map name with a leading, a doubled inner and a trailing space, which BMT shows exactly as stored.
    private const string SpacedName = " Frost  Town ";

    // A class list of 37 names: SpacedName for the hub, then "Ice Cave 2" to "Ice Cave 37".
    private static readonly List<string> SpacedNames =
    [
        SpacedName, .. Enumerable.Range(2, 36).Select(static id => "Ice Cave " + id.ToString(CultureInfo.InvariantCulture))
    ];

    /// <summary>
    ///     The catalog is the layout and, nested under it, the 37 maps in id order, all 2D (the install holds no view
    ///     pictures, so each map's detail says why it has no 3D view): Stormhold's labeled by
    ///     <c>dungnamesin.dat</c> (two lines joined; a pair of empty lines falls back to the number, a pair with one
    ///     empty line keeps the other), each detail giving its size, slot, doorways, passages from the hub and SGEO
    ///     FormID; the layout counts 37 maps, 37 links (36 passages) and 2 x 19 slots and frames every footprint.
    /// </summary>
    [Fact]
    public async Task Catalog_ListsTheLayoutAndEveryMap()
    {
        using var install = TravelsWorldTestData.StormholdJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root, 6);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, catalog.SourceGeneration);
        Assert.Equal([Layout, .. Enumerable.Range(1, 37).Select(static id => MapId(id))],
            catalog.Entries.Select(static entry => entry.Id));
        Assert.Equal(["travels.dungeons"], catalog.RootGroups.Select(static group => group.Id));
        Assert.All(catalog.Entries, static entry => Assert.Equal(WorldCapabilities.Map2D, entry.Capabilities));

        var layout = Entry(catalog, Layout);
        Assert.Equal("All maps (geomin.dat)", layout.Label);
        Assert.Equal(WorldEntryKind.Other, layout.Kind);
        Assert.Equal(37L, layout.ContentCount);
        Assert.Equal(
            "geomin.dat: 37 maps (the hub and 36 dungeons), 37 links (36 passages), 2 x 19 slots, names from " +
            "dungnamesin.dat, floor plans and people generated from the game's rules (no monsters or chests: an " +
            "object table is missing or does not read)", layout.Detail);
        Assert.Equal(new MapRectangle(0, -630, 70, 665), layout.DefaultFrame);
        Assert.Equal(Layout, layout.Coordinates?.WorldId);
        Assert.Equal(Enumerable.Range(1, 37).Select(static id => MapId(id)),
            catalog.GetChildren(Layout).Select(static entry => entry.Id));

        Assert.Equal(["Base Camp", "Hall 2", "Hall 3"],
            catalog.Entries.Skip(1).Take(3).Select(static entry => entry.Label));
        Assert.Equal("Hall 35", Entry(catalog, MapId(35)).Label);
        Assert.Equal("Dungeon 36", Entry(catalog, MapId(36)).Label);
        Assert.Equal("Last", Entry(catalog, MapId(37)).Label);

        var hub = Entry(catalog, MapId(1));
        Assert.Equal(WorldEntryKind.Level, hub.Kind);
        Assert.Equal(Layout, hub.ParentId);
        Assert.Equal("map 1, the hub, 19 x 19 cells, slot (0, 0), openings north to 2, east to 20, south to no map, " +
                     "west to no map, no 3D: " + NoPictures + ", SGEO 0x40080000", hub.Detail);
        Assert.Equal(new MapRectangle(4, 4, 27, 27), hub.DefaultFrame);
        Assert.Equal(new MapGridCell(0, 0), hub.GridCell);

        var second = Entry(catalog, MapId(2));
        Assert.Equal("map 2, 35 x 35 cells, slot (0, -1), onward north to 3, return south to 1, 1 step from the hub, " +
                     "no 3D: " + NoPictures + ", SGEO 0x40080001", second.Detail);
        Assert.Equal(new MapRectangle(-4, -39, 43, 43), second.DefaultFrame);
        Assert.Equal(new MapGridCell(0, -1), second.GridCell);
        Assert.Equal("map 19, 35 x 35 cells, slot (0, -18), no onward doorway, return south to 18, 18 steps from the " +
                     "hub, no 3D: " + NoPictures + ", SGEO 0x40080012", Entry(catalog, MapId(19)).Detail);
        Assert.Equal("map 20, 35 x 35 cells, slot (1, 0), onward north to 21, return west to 1, 1 step from the hub, " +
                     "no 3D: " + NoPictures + ", SGEO 0x40080013", Entry(catalog, MapId(20)).Detail);
    }

    /// <summary>
    ///     Dawnstar reads its graph out of <c>datfiles.lmp</c> (its JAR mounts the lump, not its members), and its
    ///     placeholder class holds no list of names, so its maps are numbered (the hub "Dungeon 1 (hub)") and the
    ///     layout says why no names were read; the layout itself is the same as Stormhold's over the same graph, and
    ///     the FormIDs are DGEO's.
    /// </summary>
    [Fact]
    public async Task Dawnstar_ReadsTheLump_AndNumbersItsMaps()
    {
        using var dawnstar = TravelsWorldTestData.DawnstarJar();
        using var stormhold = TravelsWorldTestData.StormholdJar();
        await using var fromDawnstar = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, dawnstar.Root);
        await using var fromStormhold = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, stormhold.Root);
        var token = TestContext.Current.CancellationToken;

        var catalog = await fromDawnstar.LoadCatalogAsync(token);
        var reference = await fromStormhold.LoadCatalogAsync(token);

        Assert.Equal("Dungeon 1 (hub)", Entry(catalog, MapId(1)).Label);
        Assert.Equal(
            Enumerable.Range(2, 36).Select(static id => "Dungeon " + id.ToString(CultureInfo.InvariantCulture)),
            catalog.Entries.Skip(2).Select(static entry => entry.Label));
        Assert.Equal(
            "geomin.dat: 37 maps (the hub and 36 dungeons), 37 links (36 passages), 2 x 19 slots, no map names read " +
            "(no class file of the MIDlet holds a list of 37 names; ESGame.class does not read as a class file), " +
            "floor plans and people generated from the game's rules (no monsters or chests: an object table is " +
            "missing or does not read)",
            Entry(catalog, Layout).Detail);
        Assert.EndsWith(", DGEO 0x44080001", Entry(catalog, MapId(2)).Detail, StringComparison.Ordinal);
        Assert.Equal(reference.Entries.Select(static entry => (entry.Id, entry.DefaultFrame, entry.GridCell)),
            catalog.Entries.Select(static entry => (entry.Id, entry.DefaultFrame, entry.GridCell)));
    }

    /// <summary>
    ///     A Dawnstar install whose classes hold one stored list of 37 names (<c>zz.class</c>, field <c>q</c>: not the
    ///     retail names, so only the shape finds it) names its maps from it: the hub "Frost Town", map k "Ice Cave k",
    ///     map 36's empty entry falling back to "Dungeon 36", map 37 "Last Hall"; the layout says where the names come
    ///     from. Control: the placeholder-only install of <see cref="Dawnstar_ReadsTheLump_AndNumbersItsMaps" />.
    /// </summary>
    [Fact]
    public async Task Dawnstar_NamesItsMapsFromTheClassLiteral()
    {
        using var install = TravelsWorldTestData.DawnstarJar(NamedClasses());
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Frost Town", Entry(catalog, MapId(1)).Label);
        for (var id = 2; id <= 35; id++)
        {
            Assert.Equal("Ice Cave " + id.ToString(CultureInfo.InvariantCulture), Entry(catalog, MapId(id)).Label);
        }

        Assert.Equal("Dungeon 36", Entry(catalog, MapId(36)).Label);
        Assert.Equal("Last Hall", Entry(catalog, MapId(37)).Label);
        Assert.Equal(
            "geomin.dat: 37 maps (the hub and 36 dungeons), 37 links (36 passages), 2 x 19 slots, names from zz.class " +
            "(compiled into the MIDlet), floor plans and people generated from the game's rules (no monsters or " +
            "chests: an object table is missing or does not read)", Entry(catalog, Layout).Detail);
        Assert.EndsWith(", DGEO 0x44080001", Entry(catalog, MapId(2)).Detail, StringComparison.Ordinal);
    }

    /// <summary>The named JAR and the directory it was unpacked into list the same catalog, and it is named.</summary>
    [Fact]
    public async Task Dawnstar_NamedJarAndDirectory_GiveTheSameCatalog()
    {
        var token = TestContext.Current.CancellationToken;
        using var jar = TravelsWorldTestData.DawnstarJar(NamedClasses());
        using var directory = TravelsWorldTestData.DawnstarDirectory(NamedClasses());
        await using var fromJar = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, jar.Root);
        await using var fromDirectory = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, directory.Root);

        var catalog = await fromJar.LoadCatalogAsync(token);

        Assert.Equal("Frost Town", Entry(catalog, MapId(1)).Label);
        Assert.Equal(Summary(catalog), Summary(await fromDirectory.LoadCatalogAsync(token)));
    }

    /// <summary>
    ///     Two classes hold a stored list of 37 names (<c>yy.class</c> and <c>zz.class</c>): neither is taken, the maps
    ///     keep their numbers, and the layout says why.
    /// </summary>
    [Fact]
    public async Task Dawnstar_TwoLists_NumberTheMapsAndSayWhy()
    {
        var classes = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["yy.class"] = TravelsWorldTestData.NameClass("yy", "p"),
            ["zz.class"] = TravelsWorldTestData.NameClass()
        };
        using var install = TravelsWorldTestData.DawnstarJar(classes);
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Dungeon 1 (hub)", Entry(catalog, MapId(1)).Label);
        Assert.Equal(
            Enumerable.Range(2, 36).Select(static id => "Dungeon " + id.ToString(CultureInfo.InvariantCulture)),
            catalog.Entries.Skip(2).Select(static entry => entry.Label));
        Assert.Equal(
            "geomin.dat: 37 maps (the hub and 36 dungeons), 37 links (36 passages), 2 x 19 slots, no map names read " +
            "(2 lists of 37 names are held by the MIDlet's classes, in yy.class and zz.class, so none was taken), " +
            "floor plans and people generated from the game's rules (no monsters or chests: an object table is " +
            "missing or does not read)", Entry(catalog, Layout).Detail);
    }

    /// <summary>
    ///     The named records are the labels: over a directory of <c>geomin.dat</c> and <c>zz.class</c>, Dawnstar's
    ///     record source names its DGEO records from the class (field <c>Name</c>, <c>NameSource</c> the class file, no
    ///     <c>NameLine1</c>; map 36's empty entry gives no full name), and every record's full name, or "Dungeon N", is
    ///     the named JAR's label.
    /// </summary>
    [Fact]
    public async Task Dawnstar_NamedRecords_AreTheLabels()
    {
        var token = TestContext.Current.CancellationToken;
        using var tables = TravelsWorldTestData.WriteDirectory(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["geomin.dat"] = TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()),
            ["zz.class"] = TravelsWorldTestData.NameClass()
        });
        var records = new RecordCollection();
        using (var files = new LooseFileSystem(tables.Root))
        {
            DawnstarRecordSource.Populate(files, records, token);
        }

        var dungeons = records.GenericRecords.Where(static candidate =>
            candidate.RecordType == DawnstarRecordSource.DungeonRecordType).ToList();
        Assert.Equal(37, dungeons.Count);
        var second = Assert.Single(dungeons, static candidate => candidate.FormId == 0x4408_0001u);
        Assert.Equal("DUNGEON02_Ice_Cave_2", second.EditorId);
        Assert.Equal("Ice Cave 2", second.FullName);
        Assert.Equal("Ice Cave 2", second.Fields["Name"]);
        Assert.Equal("zz.class", second.Fields["NameSource"]);
        Assert.DoesNotContain("NameLine1", second.Fields.Keys, StringComparer.Ordinal);
        var unnamed = Assert.Single(dungeons, static candidate => candidate.FormId == 0x4408_0023u);
        Assert.Equal("DUNGEON36", unnamed.EditorId);
        Assert.Null(unnamed.FullName);
        Assert.Equal(string.Empty, unnamed.Fields["Name"]);

        using var install = TravelsWorldTestData.DawnstarJar(NamedClasses());
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);
        var catalog = await source.LoadCatalogAsync(token);
        for (var id = 1; id <= 37; id++)
        {
            var formId = TravelsWorldGame.Dawnstar.DungeonFormId(id);
            var dungeon = Assert.Single(dungeons, candidate => candidate.FormId == formId);
            Assert.Equal(dungeon.FullName ?? "Dungeon " + id.ToString(CultureInfo.InvariantCulture),
                Entry(catalog, MapId(id)).Label);
        }
    }

    /// <summary>
    ///     A map name is shown exactly as stored (DAWN-NAMES review S3): a class list whose hub entry is " Frost  Town " (a
    ///     leading, a doubled inner and a trailing space; then "Ice Cave 2" to "Ice Cave 37") gives the hub that label in
    ///     the catalog and that full name and <c>Name</c> on its DGEO record (FormID 0x44080000, one below map 2's
    ///     0x44080001). Control: a Trim or a collapse of the inner spaces on either path gives "Frost Town" or
    ///     "Frost  Town".
    /// </summary>
    [Fact]
    public async Task Dawnstar_ShowsAMapNameExactlyAsStored()
    {
        var token = TestContext.Current.CancellationToken;
        var classes = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["zz.class"] = TravelsWorldTestData.NameClassOf(SpacedNames)
        };
        using var install = TravelsWorldTestData.DawnstarJar(classes);
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, install.Root);

        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(" Frost  Town ", Entry(catalog, MapId(1)).Label);
        Assert.Equal("Ice Cave 2", Entry(catalog, MapId(2)).Label);

        using var tables = TravelsWorldTestData.WriteDirectory(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["geomin.dat"] = TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()),
            ["zz.class"] = TravelsWorldTestData.NameClassOf(SpacedNames)
        });
        using var files = new LooseFileSystem(tables.Root);
        var records = new RecordCollection();
        DawnstarRecordSource.Populate(files, records, token);

        var hub = Assert.Single(records.GenericRecords, static candidate =>
            candidate.RecordType == DawnstarRecordSource.DungeonRecordType && candidate.FormId == 0x4408_0000u);
        Assert.Equal(" Frost  Town ", hub.FullName);
        Assert.Equal(" Frost  Town ", hub.Fields["Name"]);
    }

    /// <summary>
    ///     Stormhold never takes names from a class (DAWN-NAMES review S4): an install without <c>dungnamesin.dat</c> but
    ///     with <c>zz.class</c>, a stored list of 37 names, keeps its maps numbered and the no-names text as the tree
    ///     writes them (TravelsWorldCatalogBuilder.cs lines 126 and 225; the whole detail is the text the tree's
    ///     TravelsWorldSourceTests.cs lines 110 to 112 pin for Dawnstar today). Control: a Stormhold that searched the
    ///     classes would label the hub "Frost Town" and say "names from zz.class (compiled into the MIDlet)".
    /// </summary>
    [Fact]
    public async Task Stormhold_WithoutItsNameFile_TakesNoNamesFromAClass()
    {
        var files = TravelsWorldTestData.StormholdFiles(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()), names: false);
        files["zz.class"] = TravelsWorldTestData.NameClass();
        using var install = TravelsWorldTestData.WriteJar(files);
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Dungeon 1 (hub)", Entry(catalog, MapId(1)).Label);
        Assert.Equal(
            Enumerable.Range(2, 36).Select(static id => "Dungeon " + id.ToString(CultureInfo.InvariantCulture)),
            catalog.Entries.Skip(2).Select(static entry => entry.Label));
        Assert.Equal(
            "geomin.dat: 37 maps (the hub and 36 dungeons), 37 links (36 passages), 2 x 19 slots, no names in the " +
            "data (the game's names are compiled into the MIDlet), floor plans and people generated from the game's " +
            "rules (no monsters or chests: an object table is missing or does not read)",
            Entry(catalog, Layout).Detail);
    }

    /// <summary>
    ///     Stormhold's <c>dungnamesin.dat</c> names its maps with a class list of 37 names beside it (DAWN-NAMES review
    ///     S4): the labels and the layout's detail are those <see cref="Catalog_ListsTheLayoutAndEveryMap" /> pins (the
    ///     tree's TravelsWorldSourceTests.cs lines 55 to 57 and 63 to 67). Control: a class search ahead of the name file
    ///     would label the hub "Frost Town".
    /// </summary>
    [Fact]
    public async Task Stormhold_WithItsNameFile_IgnoresAClassList()
    {
        var files = TravelsWorldTestData.StormholdFiles(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()), names: true);
        files["zz.class"] = TravelsWorldTestData.NameClass();
        using var install = TravelsWorldTestData.WriteJar(files);
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);

        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Base Camp", Entry(catalog, MapId(1)).Label);
        Assert.Equal("Hall 2", Entry(catalog, MapId(2)).Label);
        Assert.Equal("Dungeon 36", Entry(catalog, MapId(36)).Label);
        Assert.Equal("Last", Entry(catalog, MapId(37)).Label);
        Assert.Equal(
            "geomin.dat: 37 maps (the hub and 36 dungeons), 37 links (36 passages), 2 x 19 slots, names from " +
            "dungnamesin.dat, floor plans and people generated from the game's rules (no monsters or chests: an " +
            "object table is missing or does not read)", Entry(catalog, Layout).Detail);
    }

    /// <summary>
    ///     A J2ME title IS its JAR, and the directory it was unpacked into reads the same, for both games (an unpacked
    ///     Dawnstar mounts <c>datfiles.lmp</c> as a layer); a second load of one source is the same catalog object.
    /// </summary>
    [Fact]
    public async Task JarAndUnpackedDirectory_GiveTheSameCatalog()
    {
        var token = TestContext.Current.CancellationToken;
        using var stormholdJar = TravelsWorldTestData.StormholdJar();
        using var stormholdDirectory = TravelsWorldTestData.StormholdDirectory();
        using var dawnstarJar = TravelsWorldTestData.DawnstarJar();
        using var dawnstarDirectory = TravelsWorldTestData.DawnstarDirectory();
        await using var a = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, stormholdJar.Root);
        await using var b = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, stormholdDirectory.Root);
        await using var c = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, dawnstarJar.Root);
        await using var d = TravelsWorldSource.Open(TravelsWorldGame.Dawnstar, dawnstarDirectory.Root);

        var left = await a.LoadCatalogAsync(token);
        Assert.Equal(Summary(left), Summary(await b.LoadCatalogAsync(token)));
        Assert.Equal(Summary(await c.LoadCatalogAsync(token)), Summary(await d.LoadCatalogAsync(token)));
        Assert.Same(left, await a.LoadCatalogAsync(token));
    }

    /// <summary>
    ///     The labels and FormIDs are the records' own: over the same two tables, Stormhold's record source builds 37
    ///     SGEO records whose FormIDs the details carry and whose full names are the labels (map 36's empty pair has
    ///     none, and the label falls back to its number). Control: the FormIDs differ map to map, so an off-by-one row
    ///     would fail.
    /// </summary>
    [Fact]
    public async Task LabelsAndFormIds_AreTheRecords()
    {
        using var tables = TravelsWorldTestData.WriteDirectory(new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["geomin.dat"] = TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows()),
            ["dungnamesin.dat"] = TravelsWorldTestData.DungeonNames()
        });
        var records = new RecordCollection();
        using (var files = new LooseFileSystem(tables.Root))
        {
            StormholdRecordSource.Populate(files, records, TestContext.Current.CancellationToken);
        }

        var dungeons = records.GenericRecords.Where(static candidate =>
            candidate.RecordType == StormholdRecordSource.DungeonRecordType).ToList();
        Assert.Equal(37, dungeons.Count);
        Assert.Equal(37, dungeons.Select(static record => record.FormId).Distinct().Count());

        using var install = TravelsWorldTestData.StormholdJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var catalog = await source.LoadCatalogAsync(TestContext.Current.CancellationToken);
        for (var id = 1; id <= 37; id++)
        {
            var prefix = "DUNGEON" + id.ToString("D2", CultureInfo.InvariantCulture);
            var dungeon = dungeons.Single(candidate =>
                candidate.EditorId!.StartsWith(prefix, StringComparison.Ordinal));
            var entry = Entry(catalog, MapId(id));
            Assert.EndsWith(string.Create(CultureInfo.InvariantCulture, $", SGEO 0x{dungeon.FormId:X8}"), entry.Detail,
                StringComparison.Ordinal);
            Assert.Equal(TravelsWorldGame.Stormhold.DungeonFormId(id), dungeon.FormId);
            Assert.Equal(dungeon.FullName ?? "Dungeon " + id.ToString(CultureInfo.InvariantCulture), entry.Label);
        }
    }

    /// <summary>
    ///     Loads follow the capabilities: every entry loads the one layout document (the same instance), no entry loads
    ///     a scene (the install holds no view pictures); an entry of another generation, or one the catalog does not
    ///     hold, is refused for both views.
    /// </summary>
    [Fact]
    public async Task Loads_ShareOneDocument_AndRefuseForeignEntries()
    {
        using var install = TravelsWorldTestData.StormholdDirectory();
        await using var source = TravelsWorldDocumentSource.OpenStormhold(install.Root, 2);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        MapDocument? first = null;
        foreach (var entry in catalog.Entries)
        {
            var map = await source.LoadMapAsync(entry, token);
            Assert.NotNull(map);
            Assert.Same(entry, map.Entry);
            first ??= map.Document;
            Assert.Same(first, map.Document);
            Assert.Null(await source.LoadSceneAsync(entry, token));
        }

        var second = Entry(catalog, MapId(2));
        var stale = new WorldEntry(second.Id, second.Label, second.Kind, second.GroupId, second.Capabilities, 3);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(stale, token));
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadSceneAsync(stale, token));
        var foreign = new WorldEntry("travels/dungeon/38", "elsewhere", WorldEntryKind.Level, "travels.dungeons",
            WorldCapabilities.Map2D, 2);
        await Assert.ThrowsAsync<ArgumentException>(async () => await source.LoadMapAsync(foreign, token));
    }

    /// <summary>
    ///     The interiors are generated once per source, with the document: two entries' loads return the same map and
    ///     the same interiors, every map generated. Control: a source that regenerates per load.
    /// </summary>
    [Fact]
    public async Task Interiors_AreBuiltOnceWithTheDocument()
    {
        using var install = TravelsWorldTestData.StormholdJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        var first = await source.LoadMapAsync(Entry(catalog, Layout), token);
        var second = await source.LoadMapAsync(Entry(catalog, MapId(2)), token);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Same(first, second);
        Assert.Same(first.Interiors, second.Interiors);
        Assert.Equal(37, first.Interiors.GeneratedCount);
    }

    /// <summary>
    ///     An install without <c>geomin.dat</c> lists the layout alone, with no view and the reason (naming the lump a
    ///     Dawnstar install should hold it in); a graph one byte short gives the reader's own refusal.
    /// </summary>
    [Fact]
    public async Task UnreadableTables_ListTheLayoutWithTheReason()
    {
        var token = TestContext.Current.CancellationToken;
        using var missing = TravelsWorldTestData.WriteJar(TravelsWorldTestData.StormholdFiles(null));
        await using var noGraph = TravelsWorldDocumentSource.OpenStormhold(missing.Root, 1);
        var catalog = await noGraph.LoadCatalogAsync(token);
        var layout = Assert.Single(catalog.Entries);
        Assert.Equal(Layout, layout.Id);
        Assert.Equal(WorldCapabilities.None, layout.Capabilities);
        Assert.Equal("the install holds no geomin.dat, the map graph the layout is placed from",
            layout.UnavailableReason);
        Assert.Null(await noGraph.LoadMapAsync(layout, token));

        var lumpWithoutGraph = TravelsWorldTestData.DawnstarFiles([]);
        lumpWithoutGraph["datfiles.lmp"] = TravelsWorldTestData.Lump([("charin.dat", [0x50, 0x48])]);
        using var dawnstar = TravelsWorldTestData.WriteJar(lumpWithoutGraph);
        await using var noLumpGraph = TravelsWorldDocumentSource.OpenDawnstar(dawnstar.Root, 1);
        var lumpReason = Assert.Single((await noLumpGraph.LoadCatalogAsync(token)).Entries).UnavailableReason;
        Assert.Equal("the install holds no geomin.dat (neither loose nor in datfiles.lmp), the map graph the layout " +
                     "is placed from", lumpReason);

        using var shortGraph = TravelsWorldTestData.StormholdJar(
            TravelsWorldTestData.Geomin(TravelsWorldTestData.TwoArmRows())[..^1]);
        await using var truncated = TravelsWorldDocumentSource.OpenStormhold(shortGraph.Root, 1);
        var reason = Assert.Single((await truncated.LoadCatalogAsync(token)).Entries).UnavailableReason;
        Assert.Equal("the map tables do not read: 'geomin.dat': the dungeon graph is a fixed 37x6 grid of 222 bytes; " +
                     "this payload is 221 bytes.", reason);
    }

    /// <summary>
    ///     A graph that does not place on one plane lists the layout and every map with no view: the layout names the
    ///     problem (map 2 linked east to map 3, which its north link already placed) and drops the slot count, each map
    ///     points at it and keeps its record. Arm B cut off quotes three problems and counts the other 15.
    /// </summary>
    [Fact]
    public async Task AGraphOffThePlane_OpensNothing_AndSaysWhy()
    {
        var token = TestContext.Current.CancellationToken;
        var rows = TravelsWorldTestData.TwoArmRows();
        rows[1][1] = 3;
        using var install = TravelsWorldTestData.StormholdJar(TravelsWorldTestData.Geomin(rows));
        await using var source = TravelsWorldDocumentSource.OpenStormhold(install.Root, 1);
        var catalog = await source.LoadCatalogAsync(token);

        Assert.Equal(38, catalog.Entries.Count);
        Assert.All(catalog.Entries, static entry => Assert.Equal(WorldCapabilities.None, entry.Capabilities));
        var layout = Entry(catalog, Layout);
        Assert.Equal("geomin.dat does not place on one plane: map 3, beyond map 2's east edge, would lie in slot " +
                     "(1, -1) but another link already put it in (0, -2)", layout.UnavailableReason);
        Assert.Equal("geomin.dat: 37 maps (the hub and 36 dungeons), 38 links (36 passages), names from " +
                     "dungnamesin.dat", layout.Detail);
        var second = Entry(catalog, MapId(2));
        Assert.Equal("the layout does not place on one plane (All maps (geomin.dat) says why)",
            second.UnavailableReason);
        Assert.Equal("SGEO 0x40080001", second.Detail);
        Assert.Null(await source.LoadMapAsync(layout, token));

        var cut = TravelsWorldTestData.TwoArmRows();
        cut[0][1] = -1;
        cut[19][3] = -1;
        cut[1][1] = -1;
        cut[20][3] = -1;
        using var cutInstall = TravelsWorldTestData.StormholdJar(TravelsWorldTestData.Geomin(cut));
        await using var cutSource = TravelsWorldDocumentSource.OpenStormhold(cutInstall.Root, 1);
        Assert.EndsWith("so the edge rule cannot place it; and 15 more",
            Entry(await cutSource.LoadCatalogAsync(token), Layout).UnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A browsed <c>geomin.dat</c> or <c>dungnamesin.dat</c> opens the layout, whatever its case or folder (an
    ///     unpacked Dawnstar's lump member included); every other table, the lump itself, a sprite and a bare name that
    ///     only starts like one open nothing.
    /// </summary>
    [Fact]
    public void EntryForAsset_OpensTheLayoutFromItsTablesOnly()
    {
        Assert.Equal(Layout, TravelsWorldDocumentSource.EntryForAsset("geomin.dat"));
        Assert.Equal(Layout, TravelsWorldDocumentSource.EntryForAsset("GEOMIN.DAT"));
        Assert.Equal(Layout, TravelsWorldDocumentSource.EntryForAsset(@"datfiles.lmp\geomin.dat"));
        Assert.Equal(Layout, TravelsWorldDocumentSource.EntryForAsset("unpacked/dungnamesin.dat"));
        Assert.Null(TravelsWorldDocumentSource.EntryForAsset("charin.dat"));
        Assert.Null(TravelsWorldDocumentSource.EntryForAsset("datfiles.lmp"));
        Assert.Null(TravelsWorldDocumentSource.EntryForAsset("baglarge.cus"));
        Assert.Null(TravelsWorldDocumentSource.EntryForAsset("geomin.dat.bak"));
        Assert.Null(TravelsWorldDocumentSource.EntryForAsset(string.Empty));
    }

    /// <summary>
    ///     A path that is neither a file nor a directory is refused when opened, for either game; a disposed source
    ///     refuses every later load, and disposing twice is harmless.
    /// </summary>
    [Fact]
    public async Task Open_RefusesAMissingInstall_AndDisposalRefusesLaterLoads()
    {
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-travels-" + Guid.NewGuid().ToString("N") + ".jar");
        Assert.Throws<FileNotFoundException>(() => TravelsWorldSource.Open(TravelsWorldGame.Stormhold, missing));
        Assert.Throws<FileNotFoundException>(() => TravelsWorldDocumentSource.OpenDawnstar(missing, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsWorldGame.For(BethesdaGame.OblivionMobile));
        Assert.Same(TravelsWorldGame.Dawnstar, TravelsWorldGame.For(BethesdaGame.Dawnstar));

        using var install = TravelsWorldTestData.StormholdJar();
        await using var source = TravelsWorldSource.Open(TravelsWorldGame.Stormhold, install.Root);
        var token = TestContext.Current.CancellationToken;
        var catalog = await source.LoadCatalogAsync(token);

        await source.DisposeAsync();
        await source.DisposeAsync();

        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadMapAsync(Entry(catalog, Layout), token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () =>
            await source.LoadSceneResultAsync(Entry(catalog, Layout), token));
    }

    /// <summary>
    ///     Explore's own path, for both games: <c>AssetBrowseSession.TryOpenGameArchive</c> names the synthetic JAR
    ///     from its markers, and the registry's source over the session's path (the JAR) may offer 3D views (its
    ///     entries offer none: the synthetic JAR holds no view pictures), lists the
    ///     layout and the 37 maps, and loads the layout from a browsed <c>geomin.dat</c>.
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold)]
    [InlineData(BethesdaGame.Dawnstar)]
    public async Task ExploreSession_OpensTheJarThroughTheRegistry(BethesdaGame game)
    {
        using var install = game == BethesdaGame.Stormhold
            ? TravelsWorldTestData.StormholdJar()
            : TravelsWorldTestData.DawnstarJar();
        var token = TestContext.Current.CancellationToken;
        using var session = AssetBrowseSession.TryOpenGameArchive(install.Root);
        Assert.NotNull(session);
        Assert.Equal(game, session.Profile?.Game);

        await using var source = ClassicWorldAdapters.TryOpen(session.Profile, session.SourcePath, 1);
        Assert.NotNull(source);
        Assert.True(source.OffersScenes);
        Assert.Equal("travels.fog.plain", Assert.Single(source.HiddenLayerSets));
        var catalog = await source.LoadCatalogAsync(token);
        Assert.All(catalog.Entries, static entry => Assert.False(entry.HasScene3D));

        Assert.Equal(38, catalog.Entries.Count);
        Assert.True(catalog.TryGetEntry(source.EntryForAsset("geomin.dat")!, out var layout));
        var map = await source.LoadMapAsync(layout, token);
        Assert.NotNull(map);
        Assert.Equal(37, map.Document.Layers.Single(static layer =>
            layer.Id == TravelsWorldMapBuilder.MapsLayerId).Markers.Count);
    }

    private static string MapId(int id)
    {
        return "travels/dungeon/" + id.ToString(CultureInfo.InvariantCulture);
    }

    private static WorldEntry Entry(WorldCatalog catalog, string id)
    {
        Assert.True(catalog.TryGetEntry(id, out var entry), "the catalog lists " + id);
        return entry;
    }

    /// <summary>The extra file of a named Dawnstar install: <c>zz.class</c> with the 37 test names.</summary>
    private static Dictionary<string, byte[]> NamedClasses()
    {
        return new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["zz.class"] = TravelsWorldTestData.NameClass() };
    }

    private static List<(string Id, string Label, string? Detail, string? Reason)> Summary(WorldCatalog catalog)
    {
        return catalog.Entries.Select(static entry => (entry.Id, entry.Label, entry.Detail, entry.UnavailableReason))
            .ToList();
    }
}
