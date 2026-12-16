using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Worlds.Daggerfall;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The classic world adapter registry and the source Explore &gt; Maps hands the world viewer host (slice S5): which
///     games get the viewer, that a source reads nothing until its first load and reports a failed open from that load,
///     that a two-dimensional game's catalog may not offer a 3D view, and that disposal releases the adapter once.
/// </summary>
public sealed class ClassicWorldAdaptersTests
{
    /// <summary>The registered games, in enum order.</summary>
    private static readonly BethesdaGame[] RegisteredGames =
    [
        BethesdaGame.Arena, BethesdaGame.Daggerfall, BethesdaGame.Battlespire, BethesdaGame.Redguard,
        BethesdaGame.Fallout1, BethesdaGame.Fallout2, BethesdaGame.FalloutTactics, BethesdaGame.Stormhold,
        BethesdaGame.Dawnstar, BethesdaGame.Shadowkey, BethesdaGame.OblivionMobile, BethesdaGame.OblivionPsp,
        BethesdaGame.FalloutBrotherhoodOfSteel, BethesdaGame.VanBuren
    ];

    /// <summary>
    ///     Arena, Daggerfall, Battlespire, Redguard, Fallout 1, Fallout 2, Fallout Tactics, Stormhold, Dawnstar, Shadowkey,
    ///     Oblivion mobile, Oblivion PSP, Fallout: Brotherhood of Steel and Van Buren are the registered games (every
    ///     classic game), each finding its own adapter, and every registered game is a classic one (no plugin stream).
    /// </summary>
    [Fact]
    public void Registry_HoldsTheFourteenClassicWorldGames()
    {
        Assert.Equal(RegisteredGames, ClassicWorldAdapters.Games.Order());
        Assert.All(ClassicWorldAdapters.Games,
            static game => Assert.False(GameProfiles.For(game).HasPluginRecordStream));
        Assert.Equal(BethesdaGame.Arena, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Arena))?.Game);
        Assert.Equal(BethesdaGame.Redguard, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Redguard))?.Game);
        Assert.Equal(BethesdaGame.Daggerfall,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Daggerfall))?.Game);
        Assert.Equal(BethesdaGame.Battlespire,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Battlespire))?.Game);
        Assert.Equal(BethesdaGame.Shadowkey,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Shadowkey))?.Game);
        Assert.Equal(BethesdaGame.OblivionMobile,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.OblivionMobile))?.Game);
        Assert.Equal(BethesdaGame.OblivionPsp,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.OblivionPsp))?.Game);
        Assert.Equal(BethesdaGame.Fallout1, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Fallout1))?.Game);
        Assert.Equal(BethesdaGame.Fallout2, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Fallout2))?.Game);
        Assert.Equal(BethesdaGame.FalloutTactics,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.FalloutTactics))?.Game);
        Assert.Equal(BethesdaGame.Stormhold,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Stormhold))?.Game);
        Assert.Equal(BethesdaGame.Dawnstar, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Dawnstar))?.Game);
        Assert.Equal(BethesdaGame.FalloutBrotherhoodOfSteel,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.FalloutBrotherhoodOfSteel))?.Game);
        Assert.Equal(BethesdaGame.VanBuren, ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.VanBuren))?.Game);
        Assert.Null(ClassicWorldAdapters.Find(null));
    }

    /// <summary>
    ///     Only Brotherhood of Steel's, Daggerfall's, Oblivion PSP's, Stormhold's, Dawnstar's and Van Buren's adapters
    ///     name a layer set their scenes open with turned off: the BoS scene reader's collision terraces,
    ///     <c>scene.collision</c>,
    ///     which the world view would otherwise draw over every floor; the Daggerfall dungeon reader's editor layer,
    ///     <c>scene.editor</c>, the models FALL.EXE never loads or deletes off the grid origin (owner ruling
    ///     2026-10-14); the Oblivion PSP zones' editor layer, <c>scene.editor</c>, the placed objects the game hides at
    ///     load; Stormhold's and Dawnstar's, <c>travels.fog.plain</c>, the unshaded copy of every picture, so the fog
    ///     shows (D9); and Van Buren's cutaways, which the game shows only while a roof is off. Every other adapter
    ///     names none, so nothing changes for its scenes or its captures. Control
    ///     that must fail: a Travels adapter that forgets its set, which would draw both copies in one place.
    /// </summary>
    [Fact]
    public void OnlyTheseAdapters_OpenTheirScenesWithALayerSetTurnedOff()
    {
        foreach (var game in ClassicWorldAdapters.Games)
        {
            var adapter = ClassicWorldAdapters.Find(GameProfiles.For(game));
            Assert.NotNull(adapter);
            if (game == BethesdaGame.FalloutBrotherhoodOfSteel)
            {
                Assert.Equal(["scene.collision"], adapter.HiddenLayerSets);
            }
            else if (game is BethesdaGame.Daggerfall or BethesdaGame.OblivionPsp)
            {
                Assert.Equal(["scene.editor"], adapter.HiddenLayerSets);
            }
            else if (game is BethesdaGame.Stormhold or BethesdaGame.Dawnstar)
            {
                Assert.Equal("travels.fog.plain", Assert.Single(adapter.HiddenLayerSets));
            }
            else if (game == BethesdaGame.VanBuren)
            {
                Assert.Equal("van-buren.cutaways", Assert.Single(adapter.HiddenLayerSets));
            }
            else
            {
                Assert.Empty(adapter.HiddenLayerSets);
            }
        }

        Assert.Equal(BosLevelWorldDocumentSource.HiddenLayerSets,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.FalloutBrotherhoodOfSteel))!.HiddenLayerSets);
        Assert.Equal(DaggerfallWorldDocumentSource.HiddenLayerSets,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Daggerfall))!.HiddenLayerSets);
        Assert.Equal(OblivionPspWorldDocumentSource.HiddenLayerSets,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.OblivionPsp))!.HiddenLayerSets);
        Assert.Equal(TravelsWorldDocumentSource.HiddenLayerSets,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Stormhold))!.HiddenLayerSets);
        Assert.Equal(TravelsWorldDocumentSource.HiddenLayerSets,
            ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Dawnstar))!.HiddenLayerSets);
        Assert.Throws<ArgumentException>(() => new ClassicWorldAdapter(BethesdaGame.Arena, static (_, _) => null!,
            static _ => null, ["scene.collision", "scene.collision"]));
        Assert.Throws<ArgumentException>(() => new ClassicWorldAdapter(BethesdaGame.Arena, static (_, _) => null!,
            static _ => null, [" "]));
    }

    /// <summary>
    ///     A plugin-era game keeps the World tab and an unrecognized source the classic 2D map pane (every classic game
    ///     has an adapter): no adapter, no source, whatever the install root.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.Unknown)]
    public void UnregisteredGames_GetNoWorldSource(BethesdaGame game)
    {
        var profile = GameProfiles.For(game);

        Assert.Null(ClassicWorldAdapters.Find(profile));
        Assert.Null(ClassicWorldAdapters.TryOpen(profile, Path.GetTempPath(), 1));
    }

    /// <summary>
    ///     Opening Arena's source reads nothing: a directory that does not exist yields a source (generation, profile and 3D
    ///     capability as given) whose catalog load reports the missing directory, which the host shows in its status line.
    ///     No profile or a blank root yields none; a negative generation is refused.
    /// </summary>
    [Fact]
    public async Task TryOpen_ReadsNothing_AndReportsAFailedOpenFromTheFirstLoad()
    {
        var arena = GameProfiles.For(BethesdaGame.Arena);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-arena-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(arena, missing, 4);

        Assert.NotNull(source);
        Assert.Same(arena, source.Profile);
        Assert.Equal(missing, source.InstallRoot);
        Assert.Equal(4, source.CurrentGeneration);
        Assert.True(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Null(ClassicWorldAdapters.TryOpen(null, missing, 0));
        Assert.Null(ClassicWorldAdapters.TryOpen(arena, " ", 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClassicWorldAdapters.TryOpen(arena, missing, -1));
    }

    /// <summary>
    ///     Redguard's source reads nothing when opened either: a missing directory yields a source (with 3D views, Redguard
    ///     being a three-dimensional game) whose catalog load reports it; a browsed map file opens its map entry by name,
    ///     whatever its case, and a terrain or an archive opens nothing.
    /// </summary>
    [Fact]
    public async Task Redguard_OpensLazily_AndMapsItsBrowsedFiles()
    {
        var redguard = GameProfiles.For(BethesdaGame.Redguard);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-redguard-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(redguard, missing, 2);

        Assert.NotNull(source);
        Assert.Same(redguard, source.Profile);
        Assert.True(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("redguard/map/ISLAND", source.EntryForAsset(@"maps\island.rgm"));
        Assert.Null(source.EntryForAsset(@"maps\ISLAND.WLD"));
        Assert.Null(source.EntryForAsset(@"3dart\ISLAND.ROB"));
    }

    /// <summary>
    ///     Daggerfall's source reads nothing when opened either: a missing directory yields a source (with 3D views,
    ///     Daggerfall being a three-dimensional game) whose catalog load reports it; MAPS.BSA and the world rasters open the
    ///     world map and a MAPS.BSA region entry its region, whatever the case or separator, while a block or a region index
    ///     past 61 opens nothing.
    /// </summary>
    [Fact]
    public async Task Daggerfall_OpensLazily_AndMapsItsBrowsedFiles()
    {
        var daggerfall = GameProfiles.For(BethesdaGame.Daggerfall);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-daggerfall-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(daggerfall, missing, 3);

        Assert.NotNull(source);
        Assert.Same(daggerfall, source.Profile);
        Assert.True(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("daggerfall/world", source.EntryForAsset(@"ARENA2\MAPS.BSA"));
        Assert.Equal("daggerfall/world", source.EntryForAsset("arena2/woods.wld"));
        Assert.Equal("daggerfall/region/17", source.EntryForAsset(@"ARENA2\MAPS.BSA\MAPPITEM.017"));
        Assert.Null(source.EntryForAsset(@"ARENA2\BLOCKS.BSA\N0000002.RDB"));
        Assert.Null(source.EntryForAsset(@"ARENA2\MAPS.BSA\MAPNAMES.062"));
    }

    /// <summary>
    ///     Battlespire's source reads nothing when opened either: a missing directory yields a source (with 3D views,
    ///     Battlespire being a three-dimensional game) whose catalog load reports it; a browsed level, a BS6.BSA entry or a
    ///     loose file, opens its level entry by name whatever its case, while the mesh archive 3D.BS6 (a BSA despite its
    ///     extension), BS6.BSA itself and LEVELS.TXT open nothing.
    /// </summary>
    [Fact]
    public async Task Battlespire_OpensLazily_AndMapsItsBrowsedFiles()
    {
        var battlespire = GameProfiles.For(BethesdaGame.Battlespire);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-battlespire-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(battlespire, missing, 3);

        Assert.NotNull(source);
        Assert.Same(battlespire, source.Profile);
        Assert.True(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("battlespire/level/L1", source.EntryForAsset(@"GAMEDATA\BS6.BSA\l1.bs6"));
        Assert.Equal("battlespire/level/DMKA", source.EntryForAsset("GAMEDATA/DMKA.BS6"));
        Assert.Null(source.EntryForAsset(@"GAMEDATA\3D.BS6"));
        Assert.Null(source.EntryForAsset(@"GAMEDATA\BS6.BSA"));
        Assert.Null(source.EntryForAsset(@"GAMEDATA\LEVELS.TXT"));
    }

    /// <summary>
    ///     Shadowkey's source reads nothing when opened either: a missing application directory yields a source (with 3D
    ///     views, Shadowkey being a three-dimensional game) whose catalog load reports it; a browsed zone file opens its
    ///     zone entry by stem, whatever its case, and a zone's model list, a script or a pack opens nothing.
    /// </summary>
    [Fact]
    public async Task Shadowkey_OpensLazily_AndMapsItsBrowsedFiles()
    {
        var shadowkey = GameProfiles.For(BethesdaGame.Shadowkey);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-shadowkey-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(shadowkey, missing, 5);

        Assert.NotNull(source);
        Assert.Same(shadowkey, source.Profile);
        Assert.True(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("shadowkey/zone/azra", source.EntryForAsset("AZRA.ZMP"));
        Assert.Equal("shadowkey/zone/ghstpass", source.EntryForAsset(@"6R51\ghstpass.ent"));
        Assert.Null(source.EntryForAsset("azra_models.txt"));
        Assert.Null(source.EntryForAsset("azra.s"));
        Assert.Null(source.EntryForAsset("models.huge"));
    }

    /// <summary>
    ///     Oblivion PSP's source reads nothing when opened either: a missing install root yields a source (with 3D views,
    ///     Oblivion PSP being a three-dimensional game) whose catalog load reports it; a browsed pack entry opens the zone of
    ///     its name, whatever its case or separator, the June 2006 build's loose <c>NAME.txd</c> opens its zone, and a file
    ///     outside the pack, the pack itself and a bare entry name open nothing.
    /// </summary>
    [Fact]
    public async Task OblivionPsp_OpensLazily_AndMapsItsBrowsedPackEntries()
    {
        var oblivionPsp = GameProfiles.For(BethesdaGame.OblivionPsp);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-oblivion-psp-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(oblivionPsp, missing, 7);

        Assert.NotNull(source);
        Assert.Same(oblivionPsp, source.Profile);
        Assert.True(source.OffersScenes);
        Assert.Equal("scene.editor", Assert.Single(source.HiddenLayerSets));
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("oblivion-psp/zone/rhalta_2", source.EntryForAsset(@"PSP_GAME\USRDIR\GR.ARC\Rhalta_2"));
        Assert.Equal("oblivion-psp/zone/hub_1", source.EntryForAsset("PSP_GAME/USRDIR/gr.arc/HUB_1"));
        Assert.Equal("oblivion-psp/zone/1_1_prison", source.EntryForAsset(@"GR.ARC\1_1_Prison.txd"));
        Assert.Null(source.EntryForAsset(@"PSP_GAME\USRDIR\GR.ARC"));
        Assert.Null(source.EntryForAsset(@"PSP_GAME\USRDIR\DATA\MUSTITLE.RWS"));
        Assert.Null(source.EntryForAsset("Rhalta_2"));
    }

    /// <summary>
    ///     A build tree mounts GR.ARC at the tree root, so its members' Assets leaves carry no pack segment: with the leaf's
    ///     layer source naming GR.ARC, a bare member opens the zone of its name (a loose dictionary's extension stripped),
    ///     whatever the separator in the source. ⛔ Control: the same bare name from the loose root, or with no layer source,
    ///     opens nothing, and a path with a separator maps exactly as without a layer source.
    /// </summary>
    [Fact]
    public async Task OblivionPsp_MapsRootPackMembersByTheirLayerSource()
    {
        var oblivionPsp = GameProfiles.For(BethesdaGame.OblivionPsp);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-oblivion-psp-" + Guid.NewGuid().ToString("N"));
        const string Pack = @"C:\builds\psp\PSP_GAME\USRDIR\GR.ARC";

        await using var source = ClassicWorldAdapters.TryOpen(oblivionPsp, missing, 8);

        Assert.NotNull(source);
        Assert.Equal("oblivion-psp/zone/rhalta_2", source.EntryForAsset("Rhalta_2", Pack));
        Assert.Equal("oblivion-psp/zone/delta", source.EntryForAsset("Delta.txd", Pack));
        Assert.Equal("oblivion-psp/zone/bootsequence", source.EntryForAsset("BootSequence", "/builds/psp/gr.arc"));
        Assert.Null(source.EntryForAsset("Rhalta_2", @"C:\builds\psp\PSP_GAME\USRDIR"));
        Assert.Null(source.EntryForAsset("Rhalta_2", null));
        Assert.Null(source.EntryForAsset("Rhalta_2"));
        Assert.Null(source.EntryForAsset(@"DATA\MUSTITLE.RWS", Pack));
        Assert.Null(source.EntryForAsset("GR.ARC", @"C:\builds\psp\PSP_GAME\USRDIR"));
        Assert.Equal("oblivion-psp/zone/rhalta_2", source.EntryForAsset(@"PSP_GAME\USRDIR\GR.ARC\Rhalta_2", null));
        Assert.False(source.AssetEntriesAreExact);
    }

    /// <summary>
    ///     Every adapter's asset mapping names only entries its catalog lists, except Oblivion PSP's, which names every pack
    ///     member, zone or not. ⛔ Control: the thirteen others are exact, and a layer source changes nothing for them
    ///     but Daggerfall's region tables, which open their region only as MAPS.BSA entries (DF-MAPTABLE-LOOSE).
    /// </summary>
    [Fact]
    public void AssetEntriesAreExact_ForEveryAdapterButOblivionPsp()
    {
        foreach (var game in RegisteredGames)
        {
            var adapter = ClassicWorldAdapters.Find(GameProfiles.For(game));
            Assert.NotNull(adapter);
            Assert.Equal(game != BethesdaGame.OblivionPsp, adapter.AssetEntriesAreExact);
        }

        var arena = ClassicWorldAdapters.Find(GameProfiles.For(BethesdaGame.Arena))!;
        Assert.Equal("arena/mif/IMPERIAL.MIF", arena.EntryForAsset("IMPERIAL.MIF", @"C:\arena\GLOBAL.BSA"));
        Assert.Equal(arena.EntryForAsset("IMPERIAL.MIF"), arena.EntryForAsset("IMPERIAL.MIF", @"C:\arena\GLOBAL.BSA"));
    }

    /// <summary>
    ///     Oblivion mobile's source reads nothing when opened either: a missing install (a JAR or the directory it was
    ///     unpacked into) yields a source without 3D views, Oblivion mobile being a two-dimensional game, whose catalog load
    ///     reports it; a browsed <c>.jtm</c> opens its level entry by stem, whatever its case or folder, while an atlas, a
    ///     script, a PNG sheet, a lang table and the manifest open nothing.
    /// </summary>
    [Fact]
    public async Task OblivionMobile_OpensLazily_AndMapsItsBrowsedFiles()
    {
        var oblivionMobile = GameProfiles.For(BethesdaGame.OblivionMobile);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-oblivion-mobile-" + Guid.NewGuid().ToString("N") + ".jar");

        await using var source = ClassicWorldAdapters.TryOpen(oblivionMobile, missing, 6);

        Assert.NotNull(source);
        Assert.Same(oblivionMobile, source.Profile);
        Assert.False(source.OffersScenes);
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("oblivion-mobile/level/l01_1", source.EntryForAsset("L01_1.JTM"));
        Assert.Equal("oblivion-mobile/level/l13_clrl", source.EntryForAsset(@"unpacked\l13_clrl.jtm"));
        Assert.Null(source.EntryForAsset("l01_1.cml"));
        Assert.Null(source.EntryForAsset("l01_1.scr"));
        Assert.Null(source.EntryForAsset("ts_lvl1.png"));
        Assert.Null(source.EntryForAsset("lang_0.txt"));
        Assert.Null(source.EntryForAsset(@"META-INF\MANIFEST.MF"));
    }

    /// <summary>
    ///     Stormhold's and Dawnstar's sources read nothing when opened either: a missing install (a JAR or the directory it
    ///     was unpacked into) yields a source that may offer 3D views (both profiles are three-dimensional), whose
    ///     catalog load
    ///     reports it; a browsed <c>geomin.dat</c> or <c>dungnamesin.dat</c> opens the layout of every map, whatever its case
    ///     or folder (an unpacked Dawnstar's lump member included), while another table, the lump, a sprite and the manifest
    ///     open nothing.
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    [Theory]
    [InlineData(BethesdaGame.Stormhold)]
    [InlineData(BethesdaGame.Dawnstar)]
    public async Task Travels_OpenLazily_AndMapTheirBrowsedTables(BethesdaGame game)
    {
        var profile = GameProfiles.For(game);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-travels-" + Guid.NewGuid().ToString("N") + ".jar");

        await using var source = ClassicWorldAdapters.TryOpen(profile, missing, 6);

        Assert.NotNull(source);
        Assert.Same(profile, source.Profile);
        Assert.True(source.OffersScenes);
        Assert.Equal("travels.fog.plain", Assert.Single(source.HiddenLayerSets));
        await Assert.ThrowsAsync<FileNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("travels/dungeons", source.EntryForAsset("GEOMIN.DAT"));
        Assert.Equal("travels/dungeons", source.EntryForAsset(@"datfiles.lmp\geomin.dat"));
        Assert.Equal("travels/dungeons", source.EntryForAsset("unpacked/dungnamesin.dat"));
        Assert.Null(source.EntryForAsset("charin.dat"));
        Assert.Null(source.EntryForAsset("datfiles.lmp"));
        Assert.Null(source.EntryForAsset("baglarge.cus"));
        Assert.Null(source.EntryForAsset(@"META-INF\MANIFEST.MF"));
    }

    /// <summary>
    ///     Fallout 1's and Fallout 2's sources read nothing when opened either: a missing install root yields a source with no
    ///     3D views (both games are two-dimensional) whose catalog load reports it; a browsed map file opens its map entry by
    ///     stem, whatever its case or separator, while a save's .SAV sidecar, the high-resolution patch's .edg file and a tile
    ///     list open nothing.
    /// </summary>
    /// <param name="game">Fallout 1 or Fallout 2.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2)]
    public async Task Fallout_OpensLazily_AndMapsItsBrowsedFiles(BethesdaGame game)
    {
        var profile = GameProfiles.For(game);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-fallout-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(profile, missing, 6);

        Assert.NotNull(source);
        Assert.Same(profile, source.Profile);
        Assert.False(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("fallout/map/hallded", source.EntryForAsset(@"MAPS\HALLDED.MAP"));
        Assert.Equal("fallout/map/arcaves", source.EntryForAsset("maps/arcaves.map"));
        Assert.Null(source.EntryForAsset(@"SAVEGAME\SLOT01\ARCAVES.SAV"));
        Assert.Null(source.EntryForAsset(@"MAPS\HALLDED.edg"));
        Assert.Null(source.EntryForAsset(@"ART\TILES\TILES.LST"));
    }

    /// <summary>
    ///     Fallout Tactics' source reads nothing when opened either: a missing install yields a source (with no 3D views,
    ///     Fallout Tactics being a two-dimensional game) whose catalog load reports it; a browsed mission opens the entry of
    ///     its virtual path, lower-cased with forward slashes whatever its case or separator, while a save, a tile, an
    ///     archive, the campaign file and a bare extension open nothing.
    /// </summary>
    [Fact]
    public async Task FalloutTactics_OpensLazily_AndMapsItsBrowsedMissions()
    {
        var tactics = GameProfiles.For(BethesdaGame.FalloutTactics);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-tactics-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(tactics, missing, 7);

        Assert.NotNull(source);
        Assert.Same(tactics, source.Profile);
        Assert.Equal(7, source.CurrentGeneration);
        Assert.False(source.OffersScenes);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("tactics/mission/campaigns/missions/core/mission01.mis",
            source.EntryForAsset(@"campaigns\missions\core\mission01.mis"));
        Assert.Equal("tactics/mission/missions/ctf/motor sports.mis",
            source.EntryForAsset("missions/CTF/Motor Sports.MIS"));
        Assert.Null(source.EntryForAsset(@"user\save\Snake.sav"));
        Assert.Null(source.EntryForAsset(@"tiles\generic\floor.til"));
        Assert.Null(source.EntryForAsset("Mis-Main_0.bos"));
        Assert.Null(source.EntryForAsset("campaigns/bos.cam"));
        Assert.Null(source.EntryForAsset(@"missions\.mis"));
    }

    /// <summary>
    ///     Brotherhood of Steel's source reads nothing when opened either: a missing install yields a source (with 3D views,
    ///     Brotherhood of Steel being a three-dimensional game) whose catalog load reports it; a browsed level file or level
    ///     clump opens its level entry by its directory path, lower-cased whatever its case or separator, while ALL.DDF, a
    ///     level's <c>_T</c> and <c>_S</c> clumps, its string database, a global clump and a file outside a level directory open
    ///     nothing.
    /// </summary>
    [Fact]
    public async Task BrotherhoodOfSteel_OpensLazily_AndMapsItsBrowsedFiles()
    {
        var bos = GameProfiles.For(BethesdaGame.FalloutBrotherhoodOfSteel);
        var missing = Path.Combine(Path.GetTempPath(), "bmt-no-bos-" + Guid.NewGuid().ToString("N"));

        await using var source = ClassicWorldAdapters.TryOpen(bos, missing, 8);

        Assert.NotNull(source);
        Assert.Same(bos, source.Profile);
        Assert.True(source.OffersScenes);
        Assert.Equal(["scene.collision"], source.HiddenLayerSets);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () =>
            await source.LoadCatalogAsync(TestContext.Current.CancellationToken));
        Assert.Equal("bos/level/data/c1/bar", source.EntryForAsset(@"DATA\C1\BAR\BAR.DDF"));
        Assert.Equal("bos/level/data/c1/bar", source.EntryForAsset("DATA/C1/BAR/bar.clp"));
        Assert.Equal("bos/level/resx/c1/crb_1a", source.EntryForAsset(@"resx\c1\CRB_1a\CRB_1a.ddf"));
        Assert.Null(source.EntryForAsset(@"DATA\ALL.DDF"));
        Assert.Null(source.EntryForAsset(@"DATA\C1\BAR\BAR_T.CLP"));
        Assert.Null(source.EntryForAsset(@"DATA\C1\BAR\BAR_S.CLP"));
        Assert.Null(source.EntryForAsset(@"DATA\C1\BAR\BAR.SDB"));
        Assert.Null(source.EntryForAsset(@"DATA\GLOBAL.CLP"));
        Assert.Null(source.EntryForAsset("BAR.DDF"));
    }

    /// <summary>
    ///     The adapter opens on the first load only, with the source's root and generation; a failed open is tried again by
    ///     the next load and then kept.
    /// </summary>
    [Fact]
    public async Task Source_OpensItsAdapterOnce_RetryingAFailedOpen()
    {
        var token = TestContext.Current.CancellationToken;
        var opens = new List<(string Root, long Generation)>();
        var inner = new FakeSource(9, WorldCapabilities.Map2D | WorldCapabilities.Scene3D);
        var fail = true;
        var adapter = new ClassicWorldAdapter(BethesdaGame.Arena, (root, generation) =>
        {
            opens.Add((root, generation));
            if (!fail)
            {
                return inner;
            }

            fail = false;
            throw new DirectoryNotFoundException("not yet");
        }, static _ => null);
        await using var source = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "root", 9);

        Assert.Empty(opens);
        await Assert.ThrowsAsync<DirectoryNotFoundException>(async () => await source.LoadCatalogAsync(token));
        var catalog = await source.LoadCatalogAsync(token);
        await source.LoadCatalogAsync(token);

        Assert.Equal([("root", 9L), ("root", 9L)], opens);
        Assert.Equal(2, inner.CatalogLoads);
        Assert.Equal(9, catalog.SourceGeneration);
    }

    /// <summary>
    ///     A two-dimensional game's catalog offering a 3D view is refused, naming the entry; the control: the same game's
    ///     2D-only catalog passes, and so does the 3D catalog for a three-dimensional game.
    /// </summary>
    [Fact]
    public async Task TwoDimensionalGame_RefusesACatalogOfferingA3DView()
    {
        var token = TestContext.Current.CancellationToken;
        var fallout2 = GameProfiles.For(BethesdaGame.Fallout2);
        var both = WorldCapabilities.Map2D | WorldCapabilities.Scene3D;

        await using var refused = Source(fallout2, new FakeSource(1, both));
        await using var flat = Source(fallout2, new FakeSource(1, WorldCapabilities.Map2D));
        await using var arena = Source(GameProfiles.For(BethesdaGame.Arena), new FakeSource(1, both));

        Assert.False(refused.OffersScenes);
        var failure = await Assert.ThrowsAsync<InvalidDataException>(async () => await refused.LoadCatalogAsync(token));
        Assert.Contains("'fake/entry'", failure.Message, StringComparison.Ordinal);
        Assert.Contains("Fallout2", failure.Message, StringComparison.Ordinal);
        Assert.Single((await flat.LoadCatalogAsync(token)).Entries);
        Assert.True(arena.OffersScenes);
        Assert.True(Assert.Single((await arena.LoadCatalogAsync(token)).Entries).HasScene3D);
    }

    /// <summary>
    ///     Disposal disposes the opened adapter once, however often it is called, and later loads are refused without
    ///     opening the adapter again; a source never loaded disposes nothing. An adapter of another game is refused.
    /// </summary>
    [Fact]
    public async Task Dispose_ReleasesTheAdapterOnce_AndRefusesLaterLoads()
    {
        var token = TestContext.Current.CancellationToken;
        var inner = new FakeSource(2, WorldCapabilities.Map2D);
        var opens = 0;
        var adapter = new ClassicWorldAdapter(BethesdaGame.Arena, (_, _) =>
        {
            opens++;
            return inner;
        }, static _ => null);
        await using var source = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "root", 2);
        var entry = (await source.LoadCatalogAsync(token)).Entries[0];

        await source.DisposeAsync();
        await source.DisposeAsync();

        Assert.Equal(1, inner.Disposals);
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadCatalogAsync(token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadMapAsync(entry, token));
        await Assert.ThrowsAsync<ObjectDisposedException>(async () => await source.LoadSceneAsync(entry, token));
        Assert.Equal(1, opens);

        await using var unopened = new ClassicWorldSource(GameProfiles.For(BethesdaGame.Arena), adapter, "root", 3);
        await unopened.DisposeAsync();
        Assert.Equal(1, opens);
        Assert.Equal(1, inner.Disposals);
        Assert.Throws<ArgumentException>(() =>
            new ClassicWorldSource(GameProfiles.For(BethesdaGame.Daggerfall), adapter, "root", 0));
    }

    private static ClassicWorldSource Source(GameProfile profile, FakeSource inner)
    {
        return new ClassicWorldSource(profile, new ClassicWorldAdapter(profile.Game, (_, _) => inner, static _ => null),
            "root", inner.CurrentGeneration);
    }

    /// <summary>A one-entry adapter source that counts its catalog loads and disposals.</summary>
    private sealed class FakeSource(long generation, WorldCapabilities capabilities) : IClassicWorldDocumentSource
    {
        public int CatalogLoads { get; private set; }

        public int Disposals { get; private set; }

        public long CurrentGeneration => generation;

        public ValueTask<WorldCatalog> LoadCatalogAsync(CancellationToken cancellationToken = default)
        {
            CatalogLoads++;
            return ValueTask.FromResult(new WorldCatalog(generation, [new WorldCatalogGroup("fake", "Fake")],
                [new WorldEntry("fake/entry", "Entry", WorldEntryKind.Level, "fake", capabilities, generation)]));
        }

        public ValueTask<WorldMapPresentation?> LoadMapAsync(WorldEntry entry,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<WorldMapPresentation?>(null);
        }

        public ValueTask<WorldScenePresentation?> LoadSceneAsync(WorldEntry entry,
            CancellationToken cancellationToken = default)
        {
            return ValueTask.FromResult<WorldScenePresentation?>(null);
        }

        public ValueTask DisposeAsync()
        {
            Disposals++;
            return ValueTask.CompletedTask;
        }
    }
}
