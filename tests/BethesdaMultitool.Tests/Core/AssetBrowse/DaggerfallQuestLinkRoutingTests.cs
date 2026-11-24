using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Where a quest page's links go: the Maps entry a place composes and the view it asks for, how the Maps viewer's
///     route, world and catalog decide it, the exact Assets node a movie reveals, what each pane does with each kind,
///     and whether a preview belongs to an opening. Nothing is read: the worlds are opened over a missing install.
/// </summary>
public sealed class DaggerfallQuestLinkRoutingTests
{
    private const string LocationEntry = "daggerfall/location/17/179";
    private const string DungeonEntry = "daggerfall/location/17/179/dungeon";

    private static readonly DaggerfallQuestLinkTarget Exterior = DaggerfallQuestLinkTarget.Map(17, 179, false);
    private static readonly DaggerfallQuestLinkTarget Dungeon = DaggerfallQuestLinkTarget.Map(17, 179, true);

    private static readonly DaggerfallQuestLinkKind[] MapsOnly = [DaggerfallQuestLinkKind.MapLocation];

    private static readonly DaggerfallQuestLinkKind[] SoundsOnly = [DaggerfallQuestLinkKind.Sound];

    private static readonly DaggerfallQuestLinkKind[] RecordsAndAssets =
        [DaggerfallQuestLinkKind.Record, DaggerfallQuestLinkKind.Asset];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>
    ///     An exterior opens its location entry on the world map, a dungeon its dungeon entry in 3D. ⛔ Rival: the
    ///     location's exterior entry (its block grid).
    /// </summary>
    [Fact]
    public void MapEntry_ExteriorOpensTheWorldMap_DungeonItsScene()
    {
        Assert.Equal(LocationEntry, DaggerfallQuestLinkRouting.MapEntryId(Exterior));
        Assert.Equal(WorldCapabilities.Map2D, DaggerfallQuestLinkRouting.RequestedView(Exterior));
        Assert.Equal(DungeonEntry, DaggerfallQuestLinkRouting.MapEntryId(Dungeon));
        Assert.Equal(WorldCapabilities.Scene3D, DaggerfallQuestLinkRouting.RequestedView(Dungeon));
        Assert.Throws<ArgumentException>(() => DaggerfallQuestLinkRouting.MapEntryId(
            DaggerfallQuestLinkTarget.Asset("ANIM0007.VID")));
    }

    /// <summary>
    ///     Nothing opens unless Explore routes Maps to the Assets pane and the viewer shows a Daggerfall world: no
    ///     world or another game's world is no route.
    /// </summary>
    [Fact]
    public async Task ResolveMap_NeedsTheRouteAndADaggerfallWorld()
    {
        await using var daggerfall = World(BethesdaGame.Daggerfall, 3);
        await using var arena = World(BethesdaGame.Arena, 3);
        var catalog = new EnglishQuestCatalog();

        var notRouted = DaggerfallQuestLinkRouting.ResolveMap(Exterior, false, daggerfall, null);
        var noWorld = DaggerfallQuestLinkRouting.ResolveMap(Exterior, true, null, null);
        var otherGame = DaggerfallQuestLinkRouting.ResolveMap(Exterior, true, arena, null);

        Assert.Null(notRouted.EntryId);
        Assert.Equal("The Map Viewer does not show this source.", notRouted.Message!.Resolve(catalog));
        Assert.Null(noWorld.EntryId);
        Assert.Equal("The Map Viewer has no Daggerfall world for this source.", noWorld.Message!.Resolve(catalog));
        Assert.Null(otherGame.EntryId);
        Assert.Equal(noWorld.Message.Resolve(catalog), otherGame.Message!.Resolve(catalog));
        Assert.Empty(catalog.Missing);
    }

    /// <summary>
    ///     Once a catalog of the world's own generation is known it decides: the requested view when the listed entry
    ///     offers it, else the one it offers; an entry offering none says why, with its adapter's reason when it states
    ///     one.
    /// </summary>
    /// <param name="dungeon">Whether the place is a dungeon.</param>
    /// <param name="listed">The views the catalog's entry offers.</param>
    /// <param name="reason">The entry's unavailable reason, or null.</param>
    /// <param name="view">The view the route opens (None for no route).</param>
    /// <param name="message">The message of a route that opens nothing, or null.</param>
    [Theory]
    [InlineData(false, WorldCapabilities.Map2D, null, WorldCapabilities.Map2D, null)]
    [InlineData(false, WorldCapabilities.Scene3D, null, WorldCapabilities.Scene3D, null)]
    [InlineData(true, WorldCapabilities.Map2D, null, WorldCapabilities.Map2D, null)]
    [InlineData(true, WorldCapabilities.Map2D | WorldCapabilities.Scene3D, null, WorldCapabilities.Scene3D, null)]
    [InlineData(true, WorldCapabilities.None, "random dungeons are not generated", WorldCapabilities.None,
        "Castle 179 has no map or scene to show: random dungeons are not generated")]
    [InlineData(true, WorldCapabilities.None, null, WorldCapabilities.None, "Castle 179 has no map or scene to show.")]
    public async Task ResolveMap_TheCatalogDecidesOnceKnown(bool dungeon, WorldCapabilities listed, string? reason,
        WorldCapabilities view, string? message)
    {
        await using var world = World(BethesdaGame.Daggerfall, 5);
        var target = dungeon ? Dungeon : Exterior;
        var entryId = dungeon ? DungeonEntry : LocationEntry;

        var route = DaggerfallQuestLinkRouting.ResolveMap(target, true, world, Catalog(5, entryId, listed, reason));

        Assert.False(route.Provisional);
        Assert.Equal(view, route.View);
        Assert.Equal(message is null ? entryId : null, route.EntryId);
        Assert.Equal(message, route.Message?.Resolve(new EnglishQuestCatalog()));
    }

    /// <summary>
    ///     A catalog that does not list the composed entry opens nothing and names the entry; another generation's
    ///     catalog is no catalog, so the route is provisional with the requested view. ⛔ Rivals: ignoring the catalog,
    ///     or trusting another generation's.
    /// </summary>
    [Fact]
    public async Task ResolveMap_AnUnlistedEntryOpensNothing_AndAnotherGenerationsCatalogIsNone()
    {
        await using var world = World(BethesdaGame.Daggerfall, 5);
        var catalog = new EnglishQuestCatalog();

        var unlisted = DaggerfallQuestLinkRouting.ResolveMap(Exterior, true, world,
            Catalog(5, "daggerfall/location/17/180", WorldCapabilities.Map2D, null));
        var stale = DaggerfallQuestLinkRouting.ResolveMap(Dungeon, true, world,
            Catalog(4, DungeonEntry, WorldCapabilities.Map2D, null));
        var unknown = DaggerfallQuestLinkRouting.ResolveMap(Exterior, true, world, null);

        Assert.Null(unlisted.EntryId);
        Assert.Equal("The Map Viewer's catalog does not list daggerfall/location/17/179.",
            unlisted.Message!.Resolve(catalog));
        Assert.Equal(new DaggerfallQuestMapRoute(DungeonEntry, WorldCapabilities.Scene3D, true, null), stale);
        Assert.Equal(new DaggerfallQuestMapRoute(LocationEntry, WorldCapabilities.Map2D, true, null), unknown);
    }

    /// <summary>
    ///     A movie resolves to the exact node of the opening the selection belongs to, in the quest's folder; a movie
    ///     elsewhere does not, and once the same tree is opened again neither the old selection nor the old opening
    ///     resolves. ⛔ Rival: a path-equal node of another opening.
    /// </summary>
    [Fact]
    public async Task ResolveAsset_IsTheExactNodeOfTheCurrentSnapshot()
    {
        var movie = DaggerfallQuestLinkTarget.Asset("ANIM0007.VID");
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(Source(), Token);
        var first = browser.Current!;
        var selection = new AssetTreeSelection(first);

        var node = DaggerfallQuestLinkRouting.ResolveAsset(selection, first, "S0000002.QBN", movie);

        Assert.Equal("ANIM0007.VID", node!.VirtualPath);
        var root = ((BethesdaBrowseSource)first.Source).Session.Root;
        Assert.Same(root.Children.Single(child => child.Name == "ANIM0007.VID"), node);
        Assert.Null(DaggerfallQuestLinkRouting.ResolveAsset(selection, first, "S0000002.QBN",
            DaggerfallQuestLinkTarget.Asset("ANIM0008.VID")));

        await browser.ReplaceAsync(Source(), Token);
        var second = browser.Current!;
        var current = new AssetTreeSelection(second);

        Assert.Null(DaggerfallQuestLinkRouting.ResolveAsset(selection, second, "S0000002.QBN", movie));
        Assert.Null(DaggerfallQuestLinkRouting.ResolveAsset(selection, first, "S0000002.QBN", movie));
        var again = DaggerfallQuestLinkRouting.ResolveAsset(current, second, "S0000002.QBN", movie);
        Assert.Equal("ANIM0007.VID", again!.VirtualPath);
        Assert.NotSame(node, again);
        Assert.Throws<ArgumentException>(() => DaggerfallQuestLinkRouting.ResolveAsset(current, second, "S0000002.QBN",
            Exterior));
    }

    /// <summary>
    ///     Data opens a record through its history and Assets shows it only; both relay a place or a movie; a sound
    ///     opens its DSND record as a record does (DF-AUDIO-1), so Data opens it and Assets does not.
    /// </summary>
    /// <param name="host">The pane.</param>
    /// <param name="kind">The link's kind.</param>
    /// <param name="expected">What the pane does.</param>
    [Theory]
    [InlineData(DaggerfallQuestPageHostKind.Data, DaggerfallQuestLinkKind.Record,
        DaggerfallQuestLinkAction.NavigateRecord)]
    [InlineData(DaggerfallQuestPageHostKind.Assets, DaggerfallQuestLinkKind.Record,
        DaggerfallQuestLinkAction.NotAvailable)]
    [InlineData(DaggerfallQuestPageHostKind.Data, DaggerfallQuestLinkKind.MapLocation,
        DaggerfallQuestLinkAction.Relay)]
    [InlineData(DaggerfallQuestPageHostKind.Assets, DaggerfallQuestLinkKind.MapLocation,
        DaggerfallQuestLinkAction.Relay)]
    [InlineData(DaggerfallQuestPageHostKind.Data, DaggerfallQuestLinkKind.Asset, DaggerfallQuestLinkAction.Relay)]
    [InlineData(DaggerfallQuestPageHostKind.Assets, DaggerfallQuestLinkKind.Asset, DaggerfallQuestLinkAction.Relay)]
    [InlineData(DaggerfallQuestPageHostKind.Data, DaggerfallQuestLinkKind.Sound,
        DaggerfallQuestLinkAction.NavigateRecord)]
    [InlineData(DaggerfallQuestPageHostKind.Assets, DaggerfallQuestLinkKind.Sound,
        DaggerfallQuestLinkAction.NotAvailable)]
    internal void Classify_FollowsHostAndKind(DaggerfallQuestPageHostKind host, DaggerfallQuestLinkKind kind,
        DaggerfallQuestLinkAction expected)
    {
        var target = kind switch
        {
            DaggerfallQuestLinkKind.Record =>
                DaggerfallQuestLinkTarget.Record(DaggerfallRecordSource.QuestRecordType, 1),
            DaggerfallQuestLinkKind.MapLocation => Exterior,
            DaggerfallQuestLinkKind.Asset => DaggerfallQuestLinkTarget.Asset("ANIM0007.VID"),
            _ => DaggerfallQuestLinkTarget.Sound(0)
        };

        Assert.Equal(expected, DaggerfallQuestLinkRouting.Classify(host, target));
    }

    /// <summary>
    ///     A sound link carries its DSND record's FormID (the records analysis numbers DSND records by DAGGER.SND
    ///     directory index), so the record navigation a Data page already does opens the record, where the sound plays.
    ///     Near miss: HEAD's sound target, whose FormID was 0 and would have opened nothing.
    /// </summary>
    [Fact]
    public void SoundLink_CarriesItsDsndRecordsFormId()
    {
        var sound = DaggerfallQuestLinkTarget.Sound(17);

        Assert.Equal((DaggerfallQuestLinkKind.Sound, 17, DaggerfallRecordSource.SoundRecordType),
            (sound.Kind, sound.SoundIndex, sound.RecordType));
        // Domain 0x17 (DSND), index 17.
        Assert.Equal(0x1700_0011u, sound.FormId);
    }

    /// <summary>A preview belongs only to the live opening whose source identity and generation it carries.</summary>
    [Fact]
    public async Task BelongsTo_MatchesOpeningAndGeneration()
    {
        await using var browser = new BrowserSession();
        await browser.ReplaceAsync(Source(), Token);
        var snapshot = browser.Current!;
        var id = ((BethesdaBrowseSource)snapshot.Source).Id;
        var preview = Preview(id, snapshot.Generation);

        Assert.True(DaggerfallQuestLinkRouting.BelongsTo(preview, snapshot));
        Assert.False(DaggerfallQuestLinkRouting.BelongsTo(Preview("another opening", snapshot.Generation), snapshot));
        Assert.False(DaggerfallQuestLinkRouting.BelongsTo(Preview(id, snapshot.Generation + 1), snapshot));
        Assert.False(DaggerfallQuestLinkRouting.BelongsTo(preview, null));
        await browser.DisposeAsync();
        Assert.False(DaggerfallQuestLinkRouting.BelongsTo(preview, snapshot));
    }

    /// <summary>A policy allows exactly the kinds it names; All allows every kind.</summary>
    [Fact]
    public void Policy_AllowsExactlyItsKinds()
    {
        var kinds = Enum.GetValues<DaggerfallQuestLinkKind>();
        var maps = new DaggerfallQuestLinkPolicy(Records: false, Maps: true, Assets: false, Sounds: false);
        var sounds = new DaggerfallQuestLinkPolicy(Records: false, Maps: false, Assets: false, Sounds: true);
        var data = new DaggerfallQuestLinkPolicy(Records: true, Maps: false, Assets: true, Sounds: false);

        Assert.All(kinds, kind => Assert.True(DaggerfallQuestLinkPolicy.All.Allows(kind)));
        Assert.Equal(MapsOnly, kinds.Where(maps.Allows));
        Assert.Equal(SoundsOnly, kinds.Where(sounds.Allows));
        Assert.Equal(RecordsAndAssets, kinds.Where(data.Allows));
    }

    /// <summary>
    ///     Each pane's policy: Data opens records and sounds (a sound opens its record) and Assets shows both only,
    ///     both open places only while Maps shows the source's world, and both open movies. ⛔ Rival: an Assets page
    ///     opening records or sounds (it would start the records analysis).
    /// </summary>
    [Fact]
    public void ForHost_IsEachPanesPolicy()
    {
        Assert.Equal(new DaggerfallQuestLinkPolicy(Records: true, Maps: true, Assets: true, Sounds: true),
            DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Data, mapsAvailable: true));
        Assert.Equal(new DaggerfallQuestLinkPolicy(Records: true, Maps: false, Assets: true, Sounds: true),
            DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Data, mapsAvailable: false));
        Assert.Equal(new DaggerfallQuestLinkPolicy(Records: false, Maps: true, Assets: true, Sounds: false),
            DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Assets, mapsAvailable: true));
        Assert.Equal(new DaggerfallQuestLinkPolicy(Records: false, Maps: false, Assets: true, Sounds: false),
            DaggerfallQuestLinkPolicy.ForHost(DaggerfallQuestPageHostKind.Assets, mapsAvailable: false));
    }

    /// <summary>A game's registered world over a missing install; nothing is read until a load.</summary>
    private static ClassicWorldSource World(BethesdaGame game, long generation)
    {
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-install-" + Guid.NewGuid().ToString("N"));
        var world = ClassicWorldAdapters.TryOpen(GameProfiles.For(game), missing, generation);
        Assert.NotNull(world);
        return world;
    }

    /// <summary>A one-group catalog holding one entry.</summary>
    private static WorldCatalog Catalog(long generation, string entryId, WorldCapabilities capabilities, string? reason)
    {
        WorldEntry[] entries =
        [
            new(entryId, "Castle 179", WorldEntryKind.Level, "test", capabilities, generation)
            {
                UnavailableReason = reason
            }
        ];
        return new WorldCatalog(generation, [new WorldCatalogGroup("test", "Test")], entries);
    }

    /// <summary>A Daggerfall-profiled opening of a quest, a movie beside it and one in another folder.</summary>
    private static BethesdaBrowseSource Source()
    {
        var files = new FakeGameFileSystem(("S0000002.QBN", 1), ("ANIM0007.VID", 2), (@"MOVIES\ANIM0008.VID", 3));
        return new BethesdaBrowseSource(new AssetBrowseSession(files, "routing", "routing",
            AssetTreeBuilder.Build(files, "routing"), GameProfiles.For(BethesdaGame.Daggerfall)));
    }

    private static DaggerfallQuestPreview Preview(string sourceId, long generation)
    {
        return new DaggerfallQuestPreview(Guid.NewGuid(), sourceId, generation, 0,
            DaggerfallQuestPreparationStatus.Prepared, "test", "S0000002.QBN", null, null, null, null, null, null, []);
    }
}
