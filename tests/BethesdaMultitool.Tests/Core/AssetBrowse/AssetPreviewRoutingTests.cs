using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Formats.Arena.Generation;
using BethesdaMultitool.Core.Formats.Bsa;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Pins the byte-free surface decision the preview pane makes per selection; routing never reads a file.</summary>
public sealed class AssetPreviewRoutingTests
{
    /// <summary>Folders show nothing, whatever the source or presenter state.</summary>
    [Fact]
    public async Task FoldersRouteNone()
    {
        await using var mounted = await MountAsync(null, "sub\\x.dds");
        var root = mounted.Root;
        Assert.Equal(AssetNodeKind.Folder, root.Kind);

        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(mounted.Snapshot, root, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("sub\\x.dds").Parent!, false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>Textures and sprites take the image surface; a sky set outranks the sprite it also is.</summary>
    [Theory]
    [InlineData("x.dds", AssetPreviewSurface.Image)]
    [InlineData("y.frm", AssetPreviewSurface.Image)]
    [InlineData("TEXTURE.001", AssetPreviewSurface.Image)]
    [InlineData("SKY00.DAT", AssetPreviewSurface.Sky)]
    internal async Task PicturesRouteImageAndSkySetsRouteSky(string path, AssetPreviewSurface expected)
    {
        await using var mounted = await MountAsync(null, path);
        var node = mounted.Leaf(path);
        Assert.True(AssetThumbnailSource.CanRender(node));

        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>Every movie this build plays takes the native surface in an unclassified source.</summary>
    [Theory]
    [InlineData("movies\\same.flc", AssetPreviewSurface.NativeVideo)]
    [InlineData("movies\\intro.bik", AssetPreviewSurface.NativeVideo)]
    [InlineData("movies\\cutscene.smk", AssetPreviewSurface.NativeVideo)]
    [InlineData("movies\\DAG1.VID", AssetPreviewSurface.NativeVideo)]
    [InlineData("movies\\iplogo.mve", AssetPreviewSurface.NativeVideo)]
    [InlineData("fointro.m2v", AssetPreviewSurface.NativeVideo)]
    [InlineData("fointro.smg", AssetPreviewSurface.NativeVideo)]
    internal async Task MoviesFollowTheVideoRoute(string path, AssetPreviewSurface expected)
    {
        await using var mounted = await MountAsync(null, path);

        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf(path), nativeDocumentAvailable: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     Without a source opening a movie has no preview surface: the frame-timer preview that once played it is retired.
    ///     The same leaf with its opening takes the native surface, so the absence is the snapshot's alone.
    /// </summary>
    [Fact]
    public async Task MovieWithNullSnapshotRoutesNone()
    {
        await using var mounted = await MountAsync(null, "movies\\same.flc");
        var node = mounted.Leaf("movies\\same.flc");

        Assert.Equal(ClassicVideoRoute.None, ClassicVideoRouting.Select(null, node));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(null, node, nativeDocumentAvailable: false));
        Assert.Equal(AssetPreviewSurface.NativeVideo, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>A Daggerfall source's FLC, CEL and VID all take the native surface.</summary>
    /// <param name="path">The selected movie leaf in a Daggerfall-profiled source.</param>
    /// <param name="expected">The surface the byte-free route must choose for that leaf.</param>
    [Theory]
    [InlineData("movies\\same.flc", AssetPreviewSurface.NativeVideo)]
    [InlineData("movies\\same.CEL", AssetPreviewSurface.NativeVideo)]
    [InlineData("movies\\DAG1.VID", AssetPreviewSurface.NativeVideo)]
    internal async Task DaggerfallFlcCelAndVidRouteNativeVideo(string path, AssetPreviewSurface expected)
    {
        await using var mounted = await MountAsync(GameProfiles.For(BethesdaGame.Daggerfall), path);

        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf(path), nativeDocumentAvailable: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     Playable sounds take the audio surface, and so does a Daggerfall song, which the pane plays as its General MIDI
    ///     render or refuses by name (AssetMusicSource), and an Arena song's General MIDI arrangement; a bare MIDI
    ///     file, which the pane does not play, shows nothing. Decided by name: nothing is read.
    /// </summary>
    [Theory]
    [InlineData("sound\\a.wav", AssetPreviewSurface.Audio)]
    [InlineData("sound\\b.voc", AssetPreviewSurface.Audio)]
    [InlineData("sound\\c.acm", AssetPreviewSurface.Audio)]
    [InlineData("music\\SONG.HMI", AssetPreviewSurface.Audio)]
    [InlineData("sound\\MUSIC.XMI", AssetPreviewSurface.Audio)]
    [InlineData("music\\SONG.MID", AssetPreviewSurface.None)]
    internal async Task SoundsRouteAudioOnlyWhenPlayable(string path, AssetPreviewSurface expected)
    {
        await using var mounted = await MountAsync(null, path);
        var node = mounted.Leaf(path);
        Assert.Equal(AssetNodeKind.Audio, node.Kind);

        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>Shadowkey's pack goes to its presenter only while one is attached; otherwise the probes decide.</summary>
    [Fact]
    public async Task ModelsHugeRoutesToTheShadowkeyPresenterOnlyWhenAvailable()
    {
        await using var mounted = await MountAsync(null, "models.huge");
        var node = mounted.Leaf("models.huge");
        Assert.True(ShadowkeyPackPreviewSource.IsCandidate(node));

        Assert.Equal(AssetPreviewSurface.ShadowkeyPack, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>Meshes, maps and the extension-less Daggerfall ARCH3D records are settled by the probes, not by name.</summary>
    [Theory]
    [InlineData("meshes\\a.nif", AssetNodeKind.Model)]
    [InlineData("MONSTER.3D", AssetNodeKind.Model)]
    [InlineData("CITY.MIF", AssetNodeKind.Map)]
    [InlineData("44005", AssetNodeKind.Raw)]
    internal async Task ModelsMapsAndRawLeavesRouteToTheContentProbe(string path, AssetNodeKind kind)
    {
        await using var mounted = await MountAsync(null, path);
        var node = mounted.Leaf(path);
        Assert.Equal(kind, node.Kind);

        Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>Text, plugins, archives and saves have no preview surface.</summary>
    [Theory]
    [InlineData("readme.txt", AssetNodeKind.Text)]
    [InlineData("FalloutNV.esm", AssetNodeKind.Plugin)]
    [InlineData("Meshes.bsa", AssetNodeKind.Archive)]
    [InlineData("Save1.fos", AssetNodeKind.Save)]
    internal async Task TextPluginsArchivesAndSavesRouteNone(string path, AssetNodeKind kind)
    {
        await using var mounted = await MountAsync(null, path);
        var node = mounted.Leaf(path);
        Assert.Equal(kind, node.Kind);

        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     A file that opens an entry of the Map Viewer shows the map card instead of any render, whatever its kind: a BoS
    ///     level's .DDF (Raw) and level clump (Archive), Daggerfall's MAPS.BSA (Archive), an Arena .MIF (Map). ⛔ Control:
    ///     without the target the same leaves go to the probes or to no preview, as before.
    /// </summary>
    /// <param name="path">The selected leaf.</param>
    /// <param name="kind">Its classified kind.</param>
    /// <param name="untargeted">Its surface without a target.</param>
    [Theory]
    [InlineData("DATA\\C1\\BAR\\BAR.DDF", AssetNodeKind.Raw, AssetPreviewSurface.ContentProbe)]
    [InlineData("DATA\\C1\\BAR\\BAR.CLP", AssetNodeKind.Archive, AssetPreviewSurface.None)]
    [InlineData("ARENA2\\MAPS.BSA", AssetNodeKind.Archive, AssetPreviewSurface.None)]
    [InlineData("IMPERIAL.MIF", AssetNodeKind.Map, AssetPreviewSurface.ContentProbe)]
    internal async Task AWorldEntryTarget_RoutesToTheMapCard(string path, AssetNodeKind kind,
        AssetPreviewSurface untargeted)
    {
        await using var mounted = await MountAsync(null, path);
        var node = mounted.Leaf(path);
        Assert.Equal(kind, node.Kind);

        Assert.Equal(AssetPreviewSurface.MapCard,
            AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true, WorldEntry("x/entry")));
        Assert.Equal(AssetPreviewSurface.MapCard,
            AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false, WorldEntry("x/entry")));
        Assert.Equal(untargeted, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     The card never replaces a file's own preview: a zone's texture keeps its image, a movie its player, a sound its
    ///     panel and Shadowkey's pack its native preview even with a world entry target; an entry that offers no view is
    ///     still a card. ⛔ Control: the same target makes a level file a card.
    /// </summary>
    /// <param name="path">The selected leaf.</param>
    /// <param name="expected">Its own surface, kept with a target.</param>
    [Theory]
    [InlineData("AZRA.ztx", AssetPreviewSurface.Image)]
    [InlineData("movies\\intro.smk", AssetPreviewSurface.NativeVideo)]
    [InlineData("sound\\a.wav", AssetPreviewSurface.Audio)]
    [InlineData("models.huge", AssetPreviewSurface.ShadowkeyPack)]
    [InlineData("SKY00.DAT", AssetPreviewSurface.Sky)]
    internal async Task AWorldEntryTarget_NeverReplacesAnOwnPreview(string path, AssetPreviewSurface expected)
    {
        await using var mounted = await MountAsync(null, path, "AZRA.zmp");

        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf(path),
            nativeDocumentAvailable: true, WorldEntry("shadowkey/zone/azra")));
        Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("AZRA.zmp"),
            nativeDocumentAvailable: true,
            new AssetMapTarget(AssetMapTargetKind.WorldEntry, "shadowkey/zone/azra", false, null, false)));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     Outside an installed game (no world adapter) a file the classic 2D pane opens shows the map card too: while the
    ///     pane's load is unfinished (a provisional target) and once it opened the file. A file it could not open has no
    ///     target and goes to the probes, as does a Daggerfall block without a target (a building piece, not a map). An
    ///     actor stays an actor and a folder shows nothing, whatever the target. ⛔ Control: the same zone without a target
    ///     goes to the probes. An Arena level is the one exception
    ///     (<see cref="AnArenaLevelOutsideAnInstall_KeepsItsPreview" />).
    /// </summary>
    [Fact]
    public async Task AClassic2DTarget_RoutesToTheMapCard()
    {
        await using var mounted = await MountAsync(null, "AZRA.ZMP", "ARENA2\\WOODS.WLD", "B0000002.RDB",
            "FalloutNV.esm");
        var actor = AssetNode.CreateActor(mounted.Leaf("FalloutNV.esm"), "Craig Boone", "FalloutNV.esm/NPC_/00092BD2");

        Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("AZRA.ZMP"),
            nativeDocumentAvailable: true, Classic2D(provisional: true)));
        Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(mounted.Snapshot,
            mounted.Leaf("ARENA2\\WOODS.WLD"), nativeDocumentAvailable: false, Classic2D(provisional: false)));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("AZRA.ZMP"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("B0000002.RDB"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.Actor,
            AssetPreviewRouting.Select(mounted.Snapshot, actor, nativeDocumentAvailable: true, WorldEntry("x/entry")));
        Assert.Equal(AssetPreviewSurface.Actor, AssetPreviewRouting.Select(mounted.Snapshot, actor,
            nativeDocumentAvailable: true, Classic2D(provisional: false)));
        Assert.Equal(AssetPreviewSurface.None,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Root, nativeDocumentAvailable: true, WorldEntry("x/entry")));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Root,
            nativeDocumentAvailable: true, Classic2D(provisional: false)));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     A Classic2D target never replaces a file's own preview: a picture keeps its image, a sky set its backdrop, a
    ///     sound its panel and a movie its player. ⛔ Control: the same target makes a Shadowkey zone a card.
    /// </summary>
    /// <param name="path">The selected leaf.</param>
    /// <param name="expected">Its own surface, kept with the target.</param>
    [Theory]
    [InlineData("x.dds", AssetPreviewSurface.Image)]
    [InlineData("SKY00.DAT", AssetPreviewSurface.Sky)]
    [InlineData("sound\\a.wav", AssetPreviewSurface.Audio)]
    [InlineData("movies\\intro.smk", AssetPreviewSurface.NativeVideo)]
    internal async Task AClassic2DTarget_NeverReplacesAnOwnPreview(string path, AssetPreviewSurface expected)
    {
        await using var mounted = await MountAsync(null, path, "AZRA.ZMP");

        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf(path),
            nativeDocumentAvailable: true, Classic2D(provisional: false)));
        Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("AZRA.ZMP"),
            nativeDocumentAvailable: true, Classic2D(provisional: false)));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     The owner's exception of 2026-10-28: outside an installed game (a Classic2D target, provisional or final) an
    ///     Arena .MIF level or .RMD wilderness block keeps the probes, which build its 3D view, instead of the map card,
    ///     decided by name in any case and without a read; the status row's button stands for it
    ///     (<see cref="AssetPreviewRouting.KeepsArenaLevelPreview" />). ⛔ Near miss: without the exception every one of
    ///     these is a card, as a Shadowkey zone with the same target is here.
    /// </summary>
    /// <param name="path">The Arena level's virtual path.</param>
    /// <param name="provisional">Whether the classic 2D pane's load of it is unfinished.</param>
    [Theory]
    [InlineData("CITY.MIF", true)]
    [InlineData("CITY.MIF", false)]
    [InlineData(@"ARENA\start.mif", false)]
    [InlineData("WILD010.RMD", true)]
    [InlineData("wild001.rmd", false)]
    public async Task AnArenaLevelOutsideAnInstall_KeepsItsPreview(string path, bool provisional)
    {
        await using var mounted = await MountAsync(null, path, "AZRA.ZMP");
        var level = mounted.Leaf(path);
        Assert.Equal(AssetNodeKind.Map, level.Kind);
        var target = Classic2D(provisional);

        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, level, nativeDocumentAvailable: true, target));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, level, nativeDocumentAvailable: false, target));
        Assert.True(AssetPreviewRouting.KeepsArenaLevelPreview(level, target));
        Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("AZRA.ZMP"),
            nativeDocumentAvailable: true, target));
        Assert.False(AssetPreviewRouting.KeepsArenaLevelPreview(mounted.Leaf("AZRA.ZMP"), target));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     Inside an installed game the same Arena level is a world entry and shows the map card, as before the
    ///     exception; with no target it goes to the probes, as before. ⛔ Near miss: an exception decided by the name alone
    ///     would keep the probes here too; the same leaf with a Classic2D target does keep them.
    /// </summary>
    /// <param name="path">The Arena level's virtual path.</param>
    [Theory]
    [InlineData("IMPERIAL.MIF")]
    [InlineData("WILD010.RMD")]
    public async Task AnArenaLevelInsideAnInstall_IsStillACard(string path)
    {
        await using var mounted = await MountAsync(GameProfiles.For(BethesdaGame.Arena), path);
        var level = mounted.Leaf(path);
        var entry = WorldEntry("arena/level");

        Assert.Equal(AssetPreviewSurface.MapCard,
            AssetPreviewRouting.Select(mounted.Snapshot, level, nativeDocumentAvailable: true, entry));
        Assert.False(AssetPreviewRouting.KeepsArenaLevelPreview(level, entry));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.WhenProbesDecline(level, entry));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, level, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(mounted.Snapshot, level,
            nativeDocumentAvailable: true, Classic2D(provisional: false)));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     Every other map file outside an installed game still shows the card, the exception notwithstanding: Daggerfall's
    ///     world maps, a Fallout map, a Tactics mission, a Shadowkey zone, an Oblivion mobile level and a Van Buren map,
    ///     including a name that holds MIF elsewhere than its extension. ⛔ Near miss: an Arena .MIF beside it, with the same
    ///     target, keeps the probes.
    /// </summary>
    /// <param name="path">The map file's virtual path.</param>
    [Theory]
    [InlineData(@"ARENA2\WOODS.WLD")]
    [InlineData(@"ARENA2\CLIMATE.PAK")]
    [InlineData(@"MAPS\ARTEMPLE.MAP")]
    [InlineData(@"campaigns\missions\core\mission01.mis")]
    [InlineData("AZRA.ZMP")]
    [InlineData("MIF.ZMP")]
    [InlineData("L01_1.JTM")]
    [InlineData(@"maps\00001.EMAP")]
    public async Task ANonArenaMapOutsideAnInstall_StillShowsTheCard(string path)
    {
        await using var mounted = await MountAsync(null, path, "CITY.MIF");
        var map = mounted.Leaf(path);
        Assert.Equal(AssetNodeKind.Map, map.Kind);
        var target = Classic2D(provisional: true);

        Assert.Equal(AssetPreviewSurface.MapCard,
            AssetPreviewRouting.Select(mounted.Snapshot, map, nativeDocumentAvailable: true, target));
        Assert.False(AssetPreviewRouting.KeepsArenaLevelPreview(map, target));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.WhenProbesDecline(map, target));
        Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(mounted.Snapshot,
            mounted.Leaf("CITY.MIF"), nativeDocumentAvailable: true, target));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     The .RMD case the design names: by name a compressed wilderness block and a raw city quarter are the same, so
    ///     both keep the probes outside an installed game; the level probe builds a 3D view for the compressed one only,
    ///     and the raw one, which it declines, shows the card (<see cref="AssetPreviewRouting.WhenProbesDecline" />), as the
    ///     plan has every map file the Map Viewer opens do. ⛔ Near misses: the raw quarter with no target (the 2D pane
    ///     refused it) keeps the ordinary no-preview line, and a probe that claimed the raw quarter, or a routing that made
    ///     both cards, fails here. The bytes are the game's own encoder's (<see cref="ArenaRmdWordEncoder" />).
    /// </summary>
    [Fact]
    public void AnArenaRmdOutsideAnInstall_KeepsItsThreeDView_OnlyWhenCompressed()
    {
        var words = new ushort[ArenaLevelPreview.RmdWordCount];
        for (var i = 0; i < ArenaRmdFile.VoxelsPerLayer; i++)
        {
            words[i] = 0x0100;
            words[ArenaRmdFile.VoxelsPerLayer + i] = (ushort)(i % 7 == 0 ? 0x1111 : 0);
        }

        var raw = new byte[ArenaRmdFile.UncompressedFileLength];
        raw[2] = 0x11;
        var fileSystem = new MemoryGameFileSystem("fixture", ("WILD010.RMD", ArenaRmdWordEncoder.Encode(words)),
            ("WILD001.RMD", raw));
        using var session = new AssetBrowseSession(fileSystem, "fixture", "fixture",
            AssetTreeBuilder.Build(fileSystem, "fixture", cancellationToken: TestContext.Current.CancellationToken));
        var compressed = Assert.Single(session.Root.Children, node => node.Name == "WILD010.RMD");
        var quarter = Assert.Single(session.Root.Children, node => node.Name == "WILD001.RMD");
        var target = Classic2D(provisional: false);

        Assert.True(AssetLevel2DSource.CanOpen(compressed));
        Assert.True(AssetLevel2DSource.CanOpen(quarter));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(null, compressed, nativeDocumentAvailable: true, target));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(null, quarter, nativeDocumentAvailable: true, target));

        Assert.True(ClassicLevelPreviewSource.CanPreview(session, compressed));
        Assert.False(ClassicLevelPreviewSource.CanPreview(session, quarter));
        Assert.Equal(AssetPreviewSurface.MapCard, AssetPreviewRouting.WhenProbesDecline(quarter, target));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.WhenProbesDecline(quarter, null));
    }

    /// <summary>
    ///     What the pane does when an Arena level's target is resolved again across the classic 2D pane's load
    ///     (provisional, then opens, then refused): kept for its 3D view, it stays on the probes' view with the compact
    ///     button while it has a target and loses only the button when the pane refuses it; declined by the probes (the
    ///     card shown), it stays on the card while it has a target and moves to the no-preview line, and back, in place,
    ///     never routed to the probes again. The compact button never stands beside the card, nor for another map file.
    ///     ⛔ Near misses: without the declined state the refused level with its card shown is routed again (a second read
    ///     and probe), and a declined level with a target goes back to the probes; an ordinary map file (a Shadowkey zone)
    ///     is routed again whenever its card appears or leaves.
    /// </summary>
    [Fact]
    public async Task AnArenaLevel_ReresolvedAcrossTheTwoDLoad_IsNeverProbedTwice()
    {
        await using var mounted = await MountAsync(null, "CITY.MIF", "AZRA.ZMP");
        var level = mounted.Leaf("CITY.MIF");
        var zone = mounted.Leaf("AZRA.ZMP");
        var withTarget = new[] { Classic2D(provisional: true), Classic2D(provisional: false) };

        // Kept for its 3D view: no card, so the button stands while there is a target.
        foreach (var target in withTarget)
        {
            var surface = AssetPreviewRouting.AfterReresolve(mounted.Snapshot, level, true, target, probesDeclined: false);
            Assert.Equal(AssetPreviewSurface.ContentProbe, surface);
            Assert.False(AssetPreviewRouting.RoutesAgain(surface, mapCardShown: false, probesDeclined: false));
            Assert.True(AssetPreviewRouting.ShowsCompactButton(level, target, mapCardShown: false));
            Assert.False(AssetPreviewRouting.ShowsCompactButton(level, target, mapCardShown: true));
        }

        var kept = AssetPreviewRouting.AfterReresolve(mounted.Snapshot, level, true, null, probesDeclined: false);
        Assert.Equal(AssetPreviewSurface.ContentProbe, kept);
        Assert.False(AssetPreviewRouting.RoutesAgain(kept, mapCardShown: false, probesDeclined: false));
        Assert.False(AssetPreviewRouting.ShowsCompactButton(level, null, mapCardShown: false));

        // Declined by the probes: the card while there is a target, then the no-preview line, then the card again.
        foreach (var target in withTarget)
        {
            var surface = AssetPreviewRouting.AfterReresolve(mounted.Snapshot, level, true, target, probesDeclined: true);
            Assert.Equal(AssetPreviewSurface.MapCard, surface);
            Assert.False(AssetPreviewRouting.RoutesAgain(surface, mapCardShown: true, probesDeclined: true));
            Assert.False(AssetPreviewRouting.RoutesAgain(surface, mapCardShown: false, probesDeclined: true));
        }

        var refused = AssetPreviewRouting.AfterReresolve(mounted.Snapshot, level, true, null, probesDeclined: true);
        Assert.Equal(AssetPreviewSurface.None, refused);
        Assert.False(AssetPreviewRouting.RoutesAgain(refused, mapCardShown: true, probesDeclined: true));
        Assert.False(AssetPreviewRouting.ShowsCompactButton(level, null, mapCardShown: false));

        // Near misses.
        Assert.True(AssetPreviewRouting.RoutesAgain(kept, mapCardShown: true, probesDeclined: false));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.AfterReresolve(mounted.Snapshot, level, true, withTarget[1], probesDeclined: false));
        var zoneRefused = AssetPreviewRouting.AfterReresolve(mounted.Snapshot, zone, true, null, probesDeclined: false);
        Assert.Equal(AssetPreviewSurface.ContentProbe, zoneRefused);
        Assert.True(AssetPreviewRouting.RoutesAgain(zoneRefused, mapCardShown: true, probesDeclined: false));
        var zoneOpens = AssetPreviewRouting.AfterReresolve(mounted.Snapshot, zone, true, withTarget[1],
            probesDeclined: false);
        Assert.Equal(AssetPreviewSurface.MapCard, zoneOpens);
        Assert.True(AssetPreviewRouting.RoutesAgain(zoneOpens, mapCardShown: false, probesDeclined: false));
        Assert.False(AssetPreviewRouting.ShowsCompactButton(zone, withTarget[1], mapCardShown: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     A Daggerfall source's .QBN and .QRC, at the root or in a folder and in any case, are their quest page,
    ///     decided without a read, whether or not the native document preview is attached.
    /// </summary>
    /// <param name="path">The quest leaf.</param>
    [Theory]
    [InlineData("S0000002.QBN")]
    [InlineData("s0000977.qrc")]
    [InlineData("ARENA2\\P0B10L08.QRC")]
    public async Task DaggerfallQuestFilesRouteToTheQuestPage(string path)
    {
        await using var mounted = await MountAsync(GameProfiles.For(BethesdaGame.Daggerfall), path);
        var node = mounted.Leaf(path);
        Assert.Equal(AssetNodeKind.Text, node.Kind);

        Assert.Equal(AssetPreviewSurface.Quest,
            AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false));
        Assert.Equal(AssetPreviewSurface.Quest,
            AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     The same extensions in an unclassified or an Arena source, or with no source opening, keep the Text fallback
    ///     (nothing to show), as do a Daggerfall source's other text and a folder named like a quest; a quest leaf's
    ///     own page wins over a world entry target's card. ⛔ Rivals: claiming another game's same-extension files, or
    ///     the card replacing the page.
    /// </summary>
    [Fact]
    public async Task QuestExtensionsElsewhereKeepTheTextFallback()
    {
        await using var unclassified = await MountAsync(null, "S0000002.QBN", "s0000977.qrc");
        await using var arena = await MountAsync(GameProfiles.For(BethesdaGame.Arena), "S0000002.QBN");
        await using var daggerfall = await MountAsync(GameProfiles.For(BethesdaGame.Daggerfall), "S0000002.QBN",
            "readme.txt", "S0000003.QBN\\inner.txt");
        var quest = daggerfall.Leaf("S0000002.QBN");

        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(unclassified.Snapshot,
            unclassified.Leaf("S0000002.QBN"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(unclassified.Snapshot,
            unclassified.Leaf("s0000977.qrc"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(arena.Snapshot, arena.Leaf("S0000002.QBN"),
            nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(null, quest, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(daggerfall.Snapshot,
            daggerfall.Leaf("readme.txt"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None, AssetPreviewRouting.Select(daggerfall.Snapshot,
            daggerfall.Leaf("S0000003.QBN\\inner.txt").Parent!, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.Quest, AssetPreviewRouting.Select(daggerfall.Snapshot, quest,
            nativeDocumentAvailable: true, WorldEntry("daggerfall/world")));
        Assert.Equal(0,
            unclassified.FileSystem.ReadCount + arena.FileSystem.ReadCount + daggerfall.FileSystem.ReadCount);
    }

    /// <summary>
    ///     A Fallout install's .MSG files are their table and its .INT scripts their listing (F12-TEXT), at any depth and
    ///     in any case, decided without a read and before the Text and probe fallbacks their kinds would take.
    /// </summary>
    /// <param name="game">The install's game.</param>
    /// <param name="path">The leaf.</param>
    /// <param name="kind">The leaf's kind by its name.</param>
    /// <param name="expected">Its surface.</param>
    [Theory]
    [InlineData(BethesdaGame.Fallout1, "TEXT\\ENGLISH\\DIALOG\\KILLIAN.MSG", AssetNodeKind.Text,
        AssetPreviewSurface.Messages)]
    [InlineData(BethesdaGame.Fallout2, "text\\english\\game\\combatai.msg", AssetNodeKind.Text,
        AssetPreviewSurface.Messages)]
    [InlineData(BethesdaGame.Fallout1, "SCRIPTS\\KILLIAN.INT", AssetNodeKind.Raw, AssetPreviewSurface.ScriptListing)]
    [InlineData(BethesdaGame.Fallout2, "scripts\\acnagor.int", AssetNodeKind.Raw, AssetPreviewSurface.ScriptListing)]
    internal async Task FalloutTextFilesRouteToTheirSurfaces(BethesdaGame game, string path, AssetNodeKind kind,
        AssetPreviewSurface expected)
    {
        await using var mounted = await MountAsync(GameProfiles.For(game), path);
        var node = mounted.Leaf(path);
        Assert.Equal(kind, node.Kind);

        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false));
        Assert.Equal(expected, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     A source opened without a classic profile (a plain folder, an archive opened by itself, a modern Data folder; a
    ///     Fallout install's loose DATA folder opens that way) routes both extensions to the surfaces too, byte-free; the
    ///     surfaces decide after their read (FalloutTextPreviewSourceTests): the install around the source's path, a file
    ///     of another kind under the name.
    /// </summary>
    [Fact]
    public async Task FalloutTextFilesOfASourceWithNoGameTakeTheirSurfaces()
    {
        await using var mounted = await MountAsync(null, "KILLIAN.MSG", "SCRIPTS\\KILLIAN.INT");

        Assert.Equal(AssetPreviewSurface.Messages, AssetPreviewRouting.Select(mounted.Snapshot,
            mounted.Leaf("KILLIAN.MSG"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.ScriptListing, AssetPreviewRouting.Select(mounted.Snapshot,
            mounted.Leaf("SCRIPTS\\KILLIAN.INT"), nativeDocumentAvailable: true));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     The same extensions keep their routes in another game's source and with no source opening (a .MSG the Text
    ///     fallback, a .INT the probes), and so do a bare ".MSG" with no stem and a longer extension; a folder named like
    ///     one is no candidate of either surface (Select returns None for every folder before asking them, so the
    ///     candidates are asked directly). Rivals: claiming another game's files, matching an extension by its start, or a
    ///     folder taken for a file.
    /// </summary>
    [Fact]
    public async Task FalloutTextExtensionsElsewhereKeepTheirRoutes()
    {
        await using var daggerfall = await MountAsync(GameProfiles.For(BethesdaGame.Daggerfall), "X.MSG", "X.INT");
        await using var fallout = await MountAsync(GameProfiles.For(BethesdaGame.Fallout2), "X.MSG\\inner.txt",
            "X.INT\\inner.txt", "TEXT\\.MSG", "SCRIPTS\\X.INTX", "readme.txt");
        var messageFolder = fallout.Leaf("X.MSG\\inner.txt").Parent!;
        var scriptFolder = fallout.Leaf("X.INT\\inner.txt").Parent!;
        var message = daggerfall.Leaf("X.MSG");
        var script = daggerfall.Leaf("X.INT");

        Assert.Equal(AssetPreviewSurface.None,
            AssetPreviewRouting.Select(daggerfall.Snapshot, message, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(daggerfall.Snapshot, script, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None,
            AssetPreviewRouting.Select(null, message, nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(null, script, nativeDocumentAvailable: true));
        Assert.Equal(AssetNodeKind.Folder, messageFolder.Kind);
        Assert.False(FalloutMessagePreviewSource.IsCandidate(fallout.Snapshot, messageFolder));
        Assert.False(FalloutScriptPreviewSource.IsCandidate(fallout.Snapshot, scriptFolder));
        Assert.True(FalloutMessagePreviewSource.TakesSource(fallout.Snapshot));
        Assert.Equal(AssetPreviewSurface.None,
            AssetPreviewRouting.Select(fallout.Snapshot, fallout.Leaf("TEXT\\.MSG"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.ContentProbe, AssetPreviewRouting.Select(fallout.Snapshot,
            fallout.Leaf("SCRIPTS\\X.INTX"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.None,
            AssetPreviewRouting.Select(fallout.Snapshot, fallout.Leaf("readme.txt"), nativeDocumentAvailable: true));
        Assert.Equal(0, daggerfall.FileSystem.ReadCount + fallout.FileSystem.ReadCount);
    }

    /// <summary>
    ///     A compiled Papyrus script (<c>.pex</c>, in any case) is its source text in any source, decided by its name with
    ///     no read; a Papyrus source file (<c>.psc</c>) and a backup whose name only holds <c>.pex</c> keep their routes, and
    ///     a folder named like a script is no candidate. Rivals: matching the extension by its start, reading the file to
    ///     decide, or a folder taken for a file.
    /// </summary>
    [Fact]
    public async Task CompiledPapyrusScriptsRoutePapyrusByNameAlone()
    {
        await using var mounted = await MountAsync(null, "scripts\\qf_x.pex", "scripts\\UPPER.PEX",
            "scripts\\source\\qf_x.psc", "scripts\\qf_x.pex.bak", "scripts\\named.pex\\inner.txt");
        var folder = mounted.Leaf("scripts\\named.pex\\inner.txt").Parent!;

        Assert.Equal(AssetPreviewSurface.Papyrus,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("scripts\\qf_x.pex"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.Papyrus,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("scripts\\UPPER.PEX"), nativeDocumentAvailable: false));
        Assert.NotEqual(AssetPreviewSurface.Papyrus, AssetPreviewRouting.Select(mounted.Snapshot,
            mounted.Leaf("scripts\\source\\qf_x.psc"), nativeDocumentAvailable: true));
        Assert.NotEqual(AssetPreviewSurface.Papyrus, AssetPreviewRouting.Select(mounted.Snapshot,
            mounted.Leaf("scripts\\qf_x.pex.bak"), nativeDocumentAvailable: true));
        Assert.Equal(AssetNodeKind.Folder, folder.Kind);
        Assert.False(AssetPapyrusPreviewSource.IsCandidate(folder));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     The same rule in a real archive and a real loose folder: the script routes to the Papyrus surface, its
    ///     <c>.psc</c> source and its <c>.pex.bak</c> backup do not. Rival: a rule that held only for a synthetic tree.
    /// </summary>
    /// <param name="archived">Whether the files are packed in a BSA or lie in a loose folder.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CompiledPapyrusScriptsRoutePapyrusInAnArchiveAndALooseFolder(bool archived)
    {
        var root = Directory.CreateTempSubdirectory("bmt-routing-pex-");
        try
        {
            string[] names = [@"scripts\qf_x.pex", @"scripts\source\qf_x.psc", @"scripts\qf_x.pex.bak"];
            byte[] payload = [0xFA, 0x57, 0xC0, 0xDE];
            string source;
            if (archived)
            {
                source = Path.Combine(root.FullName, "Misc.bsa");
                using var writer = new BsaWriter();
                foreach (var name in names)
                {
                    writer.AddFile(name, payload);
                }

                writer.Write(source);
            }
            else
            {
                source = root.CreateSubdirectory("Data").FullName;
                foreach (var name in names)
                {
                    var path = Path.Combine(source, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    File.WriteAllBytes(path, payload);
                }
            }

            using var session = archived ? AssetBrowseSession.OpenArchive(source) : AssetBrowseSession.OpenFolder(source);

            Assert.Equal(AssetPreviewSurface.Papyrus,
                AssetPreviewRouting.Select(null, LeafOf(session.Root, names[0]), nativeDocumentAvailable: true));
            Assert.NotEqual(AssetPreviewSurface.Papyrus,
                AssetPreviewRouting.Select(null, LeafOf(session.Root, names[1]), nativeDocumentAvailable: true));
            Assert.NotEqual(AssetPreviewSurface.Papyrus,
                AssetPreviewRouting.Select(null, LeafOf(session.Root, names[2]), nativeDocumentAvailable: true));
        }
        finally
        {
            root.Delete(true);
        }
    }

    /// <summary>A null node is rejected before any predicate runs.</summary>
    [Fact]
    public void NullNodeIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => AssetPreviewRouting.Select(null, null!, nativeDocumentAvailable: false));
    }

    /// <summary>A final world entry target that offers a view.</summary>
    /// <param name="entryId">The entry.</param>
    /// <returns>The target.</returns>
    private static AssetMapTarget WorldEntry(string entryId)
    {
        return new AssetMapTarget(AssetMapTargetKind.WorldEntry, entryId, true, null, false);
    }

    /// <summary>A Classic2D target (a source without a world adapter), which offers its view.</summary>
    /// <param name="provisional">Whether the classic 2D pane's load of the file is unfinished.</param>
    /// <returns>The target.</returns>
    private static AssetMapTarget Classic2D(bool provisional)
    {
        return new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, provisional);
    }

    /// <summary>Finds the leaf for a backslash-separated virtual path by walking a tree from its root.</summary>
    /// <param name="root">The source's tree root.</param>
    /// <param name="path">The virtual path of the leaf.</param>
    private static AssetNode LeafOf(AssetNode root, string path)
    {
        var node = root;
        foreach (var segment in path.Split('\\'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        Assert.NotEqual(AssetNodeKind.Folder, node.Kind);
        return node;
    }

    /// <summary>Opens one synthetic source through the real Shared source-retirement boundary.</summary>
    /// <param name="profile">The game profile the source declares, or null for an unclassified source.</param>
    /// <param name="paths">The virtual paths the source lists; routing must never read one.</param>
    private static async Task<Mounted> MountAsync(GameProfile? profile, params string[] paths)
    {
        var filesystem = new CountingFileSystem(paths);
        var browser = new BrowserSession();
        var source = new BethesdaBrowseSource(new AssetBrowseSession(filesystem, "routing", "routing",
            AssetTreeBuilder.Build(filesystem, "routing"), profile));
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        return new Mounted(browser, browser.Current!, filesystem);
    }

    /// <summary>Retains the exact source opening for one routing test.</summary>
    private sealed record Mounted(BrowserSession Browser, BrowserSnapshot Snapshot, CountingFileSystem FileSystem) : IAsyncDisposable
    {
        /// <summary>The source's own tree root.</summary>
        internal AssetNode Root => ((BethesdaBrowseSource)Snapshot.Source).Session.Root;

        /// <summary>Finds the builder-owned leaf for a virtual path by walking the source's own tree.</summary>
        /// <param name="path">The backslash-separated virtual path of the leaf.</param>
        internal AssetNode Leaf(string path)
        {
            var node = Root;
            foreach (var segment in path.Split('\\'))
            {
                node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
            }

            Assert.NotEqual(AssetNodeKind.Folder, node.Kind);
            return node;
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync() => Browser.DisposeAsync();
    }

    /// <summary>Lists virtual paths and counts every payload read attempt, which routing must never make.</summary>
    private sealed class CountingFileSystem(string[] paths) : IGameFileSystem
    {
        private readonly FakeGameFileSystem _inner = new(paths.Select(path => (path, 16L)).ToArray());
        private int _reads;

        /// <inheritdoc />
        public string Label => _inner.Label;

        /// <summary>Observed payload read attempts, bounded or not.</summary>
        internal int ReadCount => Volatile.Read(ref _reads);

        /// <inheritdoc />
        public bool Exists(string path) => _inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => _inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Interlocked.Increment(ref _reads);
            return _inner.TryReadAllBytes(path);
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Interlocked.Increment(ref _reads);
            return _inner.TryReadAllBytesBounded(path, maximumBytes);
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => _inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            _inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose() => _inner.Dispose();
    }
}
