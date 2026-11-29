using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Fallout;
using BethesdaMultitool.Core.Worlds.Tactics;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     What counts as a map in the Assets pane (assets preview rework D1): a file the attached source's world adapter maps
///     to a catalog entry, listed once a catalog is known and provisionally before that for an exact adapter; when the
///     source has no adapter (outside an installed game), a file the classic 2D pane draws by its name, provisionally
///     until the pane's load of it finishes, then as long as the last finished load opened it, and not at all once it
///     could not; nothing while Explore does not route Maps to the pane, and never a folder. No source is opened and
///     nothing is read.
/// </summary>
public sealed class AssetMapTargetTests
{
    /// <summary>A classic 2D state that admits nothing, for sources with an adapter (where it is never asked).</summary>
    private static readonly Func<AssetNode, AssetLevel2DOpenState> NoClassic2D =
        static _ => AssetLevel2DOpenState.NotAMap;

    /// <summary>A classic 2D state that says every file opens, for the cases that must not consult it.</summary>
    private static readonly Func<AssetNode, AssetLevel2DOpenState> EveryFileOpens =
        static _ => AssetLevel2DOpenState.Opens;

    /// <summary>
    ///     A Brotherhood of Steel level's .DDF and level clump map to their level; the master table and a texture clump do
    ///     not. ⛔ Control: a rule of "a .DDF is a level" would claim ALL.DDF.
    /// </summary>
    /// <param name="path">The leaf's virtual path.</param>
    /// <param name="kind">Its classified kind.</param>
    /// <param name="entryId">The entry it opens, or null.</param>
    [Theory]
    [InlineData(@"DATA\C1\BAR\BAR.DDF", AssetNodeKind.Raw, "bos/level/data/c1/bar")]
    [InlineData(@"DATA\C1\BAR\BAR.CLP", AssetNodeKind.Archive, "bos/level/data/c1/bar")]
    [InlineData(@"DATA\ALL.DDF", AssetNodeKind.Raw, null)]
    [InlineData(@"DATA\C1\BAR\BAR_T.CLP", AssetNodeKind.Archive, null)]
    internal async Task BrotherhoodOfSteel_LevelFilesMapToTheirLevel(string path, AssetNodeKind kind, string? entryId)
    {
        await using var world = Open(BethesdaGame.FalloutBrotherhoodOfSteel, 4);

        var target = AssetMapTarget.Resolve(Leaf(path, kind), true, world, null, NoClassic2D);

        Assert.Equal(entryId, target?.EntryId);
        if (entryId is not null)
        {
            Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, entryId, true, null, true), target);
        }
    }

    /// <summary>
    ///     A map is what the game's adapter opens, not what the file's kind says: a Daggerfall block is a Map leaf and maps to
    ///     nothing (a building piece many locations place), while MAPS.BSA, an Archive leaf, opens the world. Every other
    ///     adapter's map files map to their entries, and its look-alikes (Battlespire's mesh archive 3D.BS6, a Redguard
    ///     terrain) to nothing.
    /// </summary>
    [Fact]
    public async Task EachAdapter_MapsItsOwnMapFilesOnly()
    {
        Assert.Null(await ResolveAsync(BethesdaGame.Daggerfall, @"ARENA2\BLOCKS.BSA\B0000002.RDB", AssetNodeKind.Map));
        Assert.Equal("daggerfall/world", await ResolveAsync(BethesdaGame.Daggerfall, @"ARENA2\MAPS.BSA", AssetNodeKind.Archive));
        // A MAPS.BSA member as the tree lists it: its bare name, the archive's path its source (DF-MAPTABLE-LOOSE).
        Assert.Equal("daggerfall/region/17", await ResolveAsync(BethesdaGame.Daggerfall, "MAPNAMES.017", AssetNodeKind.Raw,
            @"C:\install\ARENA2\MAPS.BSA"));
        Assert.Equal("arena/mif/IMPERIAL.MIF", await ResolveAsync(BethesdaGame.Arena, "IMPERIAL.MIF", AssetNodeKind.Map));
        Assert.Equal("arena/rmd/WILD010.RMD", await ResolveAsync(BethesdaGame.Arena, "wild010.rmd", AssetNodeKind.Map));
        Assert.Equal("battlespire/level/L1", await ResolveAsync(BethesdaGame.Battlespire, @"GAMEDATA\L1.BS6", AssetNodeKind.Map));
        Assert.Null(await ResolveAsync(BethesdaGame.Battlespire, @"GAMEDATA\3D.BS6", AssetNodeKind.Archive));
        Assert.Equal("redguard/map/ISLAND", await ResolveAsync(BethesdaGame.Redguard, @"maps\ISLAND.RGM", AssetNodeKind.Map));
        Assert.Null(await ResolveAsync(BethesdaGame.Redguard, @"maps\ISLAND.WLD", AssetNodeKind.Map));
        Assert.Equal(FalloutWorldIds.Map("ARTEMPLE"),
            await ResolveAsync(BethesdaGame.Fallout2, @"MAPS\ARTEMPLE.MAP", AssetNodeKind.Map));
        Assert.Equal(TacticsWorldIds.Mission(@"campaigns\missions\core\mission01.mis"),
            await ResolveAsync(BethesdaGame.FalloutTactics, @"campaigns\missions\core\mission01.mis", AssetNodeKind.Map));
        Assert.Equal("travels/dungeons", await ResolveAsync(BethesdaGame.Stormhold, "geomin.dat", AssetNodeKind.Raw));
        Assert.Equal("oblivion-mobile/level/l01_1", await ResolveAsync(BethesdaGame.OblivionMobile, "L01_1.JTM", AssetNodeKind.Map));
        Assert.Equal("shadowkey/zone/azra", await ResolveAsync(BethesdaGame.Shadowkey, "AZRA.ZMP", AssetNodeKind.Map));
        Assert.Null(await ResolveAsync(BethesdaGame.Shadowkey, "models.huge", AssetNodeKind.Model));
    }

    /// <summary>
    ///     An exact adapter's entry is a provisional target until a catalog is known, then final when the catalog lists it
    ///     and none when it does not; a catalog another source generation published is no catalog. ⛔ Control: nothing at all
    ///     while Explore does not route Maps to the pane.
    /// </summary>
    [Fact]
    public async Task AnExactAdapter_IsProvisionalUntilTheCatalogDecides()
    {
        await using var world = Open(BethesdaGame.Arena, 6);
        var node = Leaf("IMPERIAL.MIF", AssetNodeKind.Map);
        const string Entry = "arena/mif/IMPERIAL.MIF";

        Assert.True(world.AssetEntriesAreExact);
        Assert.Null(AssetMapTarget.Resolve(node, false, world, null, NoClassic2D));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Entry, true, null, true),
            AssetMapTarget.Resolve(node, true, world, null, NoClassic2D));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Entry, true, null, false),
            AssetMapTarget.Resolve(node, true, world, Catalog(6, (Entry, WorldCapabilities.Map2D, null)), NoClassic2D));
        Assert.Null(AssetMapTarget.Resolve(node, true, world, Catalog(6, ("arena/mif/OTHER.MIF", WorldCapabilities.Map2D, null)),
            NoClassic2D));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Entry, true, null, true),
            AssetMapTarget.Resolve(node, true, world, Catalog(5, ("arena/mif/OTHER.MIF", WorldCapabilities.Map2D, null)),
                NoClassic2D));
    }

    /// <summary>
    ///     Oblivion PSP's mapping names every pack member, so without a catalog no member is a map; with one, only a listed
    ///     zone is. A member is found by its layer source at the tree root. ⛔ Control: the same name from the loose root
    ///     maps to nothing.
    /// </summary>
    [Fact]
    public async Task ANonExactAdapter_WaitsForTheCatalog()
    {
        await using var world = Open(BethesdaGame.OblivionPsp, 2);
        const string Pack = @"C:\psp\PSP_GAME\USRDIR\GR.ARC";
        var zone = Leaf("Rhalta_2", AssetNodeKind.Raw, Pack);
        var boot = Leaf("BootSequence", AssetNodeKind.Raw, Pack);
        var catalog = Catalog(2, ("oblivion-psp/zone/rhalta_2", WorldCapabilities.Map2D | WorldCapabilities.Scene3D, null));

        Assert.False(world.AssetEntriesAreExact);
        Assert.Null(AssetMapTarget.Resolve(zone, true, world, null, NoClassic2D));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, "oblivion-psp/zone/rhalta_2", true, null, false),
            AssetMapTarget.Resolve(zone, true, world, catalog, NoClassic2D));
        Assert.Null(AssetMapTarget.Resolve(boot, true, world, catalog, NoClassic2D));
        Assert.Null(AssetMapTarget.Resolve(Leaf("Rhalta_2", AssetNodeKind.Raw, @"C:\psp\PSP_GAME\USRDIR"), true, world,
            catalog, NoClassic2D));
    }

    /// <summary>
    ///     A listed entry that offers no view is still a target, offering none, with its adapter's reason, or none stated.
    ///     ⛔ Control: an entry with a view states no reason.
    /// </summary>
    [Fact]
    public async Task AListedEntryWithoutAView_KeepsItsReason()
    {
        await using var world = Open(BethesdaGame.FalloutBrotherhoodOfSteel, 3);
        var node = Leaf(@"resx\c3\LAB_2b\LAB_2b.ddf", AssetNodeKind.Raw);
        const string Entry = "bos/level/resx/c3/lab_2b";

        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Entry, false, "The Xbox disc ships no world.", false),
            AssetMapTarget.Resolve(node, true, world,
                Catalog(3, (Entry, WorldCapabilities.None, "The Xbox disc ships no world.")), NoClassic2D));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Entry, false, null, false),
            AssetMapTarget.Resolve(node, true, world, Catalog(3, (Entry, WorldCapabilities.None, null)), NoClassic2D));
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, Entry, true, null, false),
            AssetMapTarget.Resolve(node, true, world, Catalog(3, (Entry, WorldCapabilities.Scene3D, "ignored")), NoClassic2D));
    }

    /// <summary>
    ///     Without a world adapter (a source opened outside an installed game), a file the classic 2D pane draws by its name
    ///     is a provisional Classic2D target until the pane's load of it finishes, a final one once that load opened it, and
    ///     none once the last load could not, so the file keeps its own preview (the owner's rule of 2026-10-27).
    ///     ⛔ Control: every step is the same file through the same store, and the last finished load decides.
    /// </summary>
    /// <param name="path">The leaf's virtual path.</param>
    [Theory]
    [InlineData("CITY.MIF")]
    [InlineData(@"maps\a.emap")]
    [InlineData(@"ARENA2\WOODS.WLD")]
    public void WithoutAnAdapter_TheClassic2DPanesLoadDecides(string path)
    {
        var states = new AssetLevel2DOpenStates();
        var node = Leaf(path, AssetNodeKind.Map);
        var provisional = new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, true);
        var opens = new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, false);

        Assert.Equal(provisional, AssetMapTarget.Resolve(node, true, null, null, states.StateOf));
        states.Record(node, true);
        Assert.Equal(opens, AssetMapTarget.Resolve(node, true, null, null, states.StateOf));
        states.Record(node, false);
        Assert.Null(AssetMapTarget.Resolve(node, true, null, null, states.StateOf));
        states.Record(node, true);
        Assert.Equal(opens, AssetMapTarget.Resolve(node, true, null, null, states.StateOf));
    }

    /// <summary>
    ///     A file the pane does not draw by its name (a Redguard .RGM) has no target whatever the store recorded for it; a
    ///     2D state that says every file opens gives nothing while Explore does not route Maps to the pane, for a folder or
    ///     for an actor named like a map; and with a world adapter (inside an installed game) the 2D state is never asked.
    ///     ⛔ Control: the .MIF recorded beside the .RGM gets the final target.
    /// </summary>
    [Fact]
    public async Task WithoutAnAdapter_OnlyAFileThePaneOpensIsAMap()
    {
        var states = new AssetLevel2DOpenStates();
        var city = Leaf("CITY.MIF", AssetNodeKind.Map);
        var island = Leaf("ISLAND.RGM", AssetNodeKind.Map);
        var actor = AssetNode.CreateActor(Leaf("FalloutNV.esm", AssetNodeKind.Plugin), "CITY.MIF",
            "FalloutNV.esm/NPC_/00092BD2");
        states.Record(city, true);
        states.Record(island, true);

        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, false),
            AssetMapTarget.Resolve(city, true, null, null, states.StateOf));
        Assert.Null(AssetMapTarget.Resolve(island, true, null, null, states.StateOf));
        Assert.Null(AssetMapTarget.Resolve(city, false, null, null, EveryFileOpens));
        Assert.Null(AssetMapTarget.Resolve(new AssetNode("maps", "maps", AssetNodeKind.Folder, 0), true, null, null,
            EveryFileOpens));
        Assert.Null(AssetMapTarget.Resolve(actor, true, null, null, EveryFileOpens));

        await using var world = Open(BethesdaGame.Arena, 7);
        Assert.Equal(new AssetMapTarget(AssetMapTargetKind.WorldEntry, "arena/mif/IMPERIAL.MIF", true, null, true),
            AssetMapTarget.Resolve(Leaf("IMPERIAL.MIF", AssetNodeKind.Map), true, world, null,
                static _ => throw new InvalidOperationException("The 2D state was asked with a world adapter.")));
        Assert.Throws<ArgumentNullException>(() => AssetMapTarget.Resolve(null!, true, null, null, states.StateOf));
        Assert.Throws<ArgumentNullException>(() => AssetMapTarget.Resolve(city, true, null, null, null!));
    }

    /// <summary>
    ///     A map view request is made only for a current file of the published source whose target offers a view.
    ///     ⛔ Control: the same file with no target, with a target that offers no view, and from a replaced source yields none.
    /// </summary>
    [Fact]
    public async Task AMapViewRequest_NeedsACurrentFileWithAView()
    {
        await using var browser = new BrowserSession();
        var filesystem = new FakeGameFileSystem(("IMPERIAL.MIF", 16));
        var session = new AssetBrowseSession(filesystem, "fixture", "fixture", AssetTreeBuilder.Build(filesystem, "fixture"));
        await browser.ReplaceAsync(new BethesdaBrowseSource(session), TestContext.Current.CancellationToken);
        var snapshot = browser.Current!;
        var selection = new AssetTreeSelection(snapshot);
        var leaf = Assert.Single(session.Root.Children);
        var view = new AssetMapTarget(AssetMapTargetKind.WorldEntry, "arena/mif/IMPERIAL.MIF", true, null, false);

        var request = AssetMapViewRequest.TryCreate(selection, snapshot, leaf, view);

        Assert.NotNull(request);
        Assert.Same(snapshot, request.Snapshot);
        Assert.Same(leaf, request.Node);
        Assert.Same(view, request.Target);
        Assert.Null(AssetMapViewRequest.TryCreate(selection, snapshot, leaf, null));
        Assert.Null(AssetMapViewRequest.TryCreate(selection, snapshot, leaf, view with { OffersView = false }));
        Assert.Null(AssetMapViewRequest.TryCreate(selection, snapshot, session.Root, view));
        Assert.Null(AssetMapViewRequest.TryCreate(selection, snapshot, Leaf("IMPERIAL.MIF", AssetNodeKind.Map), view));

        var otherFiles = new FakeGameFileSystem(("IMPERIAL.MIF", 16));
        await browser.ReplaceAsync(new BethesdaBrowseSource(new AssetBrowseSession(otherFiles, "next", "next",
            AssetTreeBuilder.Build(otherFiles, "next"))), TestContext.Current.CancellationToken);
        Assert.Null(AssetMapViewRequest.TryCreate(selection, browser.Current!, leaf, view));
    }

    /// <summary>The mapping of one leaf through a game's real adapter, with no catalog.</summary>
    /// <param name="game">The game.</param>
    /// <param name="path">The leaf's virtual path.</param>
    /// <param name="kind">The leaf's kind.</param>
    /// <returns>The entry the provisional target names, or null.</returns>
    private static async Task<string?> ResolveAsync(BethesdaGame game, string path, AssetNodeKind kind,
        string source = @"C:\install")
    {
        await using var world = Open(game, 1);
        return AssetMapTarget.Resolve(Leaf(path, kind, source), true, world, null, NoClassic2D)?.EntryId;
    }

    /// <summary>A game's registered world over a missing install; nothing is read until a load.</summary>
    /// <param name="game">The game.</param>
    /// <param name="generation">The source generation.</param>
    /// <returns>The world source.</returns>
    private static ClassicWorldSource Open(BethesdaGame game, long generation)
    {
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-install-" + Guid.NewGuid().ToString("N"));
        var world = ClassicWorldAdapters.TryOpen(GameProfiles.For(game), missing, generation);
        Assert.NotNull(world);
        return world;
    }

    /// <summary>A leaf as the tree builder makes it.</summary>
    /// <param name="path">The virtual path.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="source">The layer that supplies it.</param>
    /// <returns>The node.</returns>
    private static AssetNode Leaf(string path, AssetNodeKind kind, string source = @"C:\install")
    {
        return new AssetNode(path[(path.LastIndexOf('\\') + 1)..], path, kind, 16, source);
    }

    /// <summary>A one-group catalog of the given entries.</summary>
    /// <param name="generation">The source generation.</param>
    /// <param name="entries">Each entry's identity, views and unavailable reason.</param>
    /// <returns>The catalog.</returns>
    private static WorldCatalog Catalog(long generation,
        params (string Id, WorldCapabilities Capabilities, string? Reason)[] entries)
    {
        return new WorldCatalog(generation, [new WorldCatalogGroup("test", "Test")],
            entries.Select(entry => new WorldEntry(entry.Id, entry.Id, WorldEntryKind.Level, "test", entry.Capabilities,
                generation) { UnavailableReason = entry.Reason }).ToArray());
    }
}
