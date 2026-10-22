using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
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
    ///     render or refuses by name (AssetMusicSource); a sequenced music file this build cannot play (XMIDI) shows
    ///     nothing. Decided by name: nothing is read.
    /// </summary>
    [Theory]
    [InlineData("sound\\a.wav", AssetPreviewSurface.Audio)]
    [InlineData("sound\\b.voc", AssetPreviewSurface.Audio)]
    [InlineData("sound\\c.acm", AssetPreviewSurface.Audio)]
    [InlineData("music\\SONG.HMI", AssetPreviewSurface.Audio)]
    [InlineData("sound\\MUSIC.XMI", AssetPreviewSurface.None)]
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
    ///     A classic 2D target (a source without a world adapter) keeps the probes' render, and a Daggerfall block without
    ///     a target stays with the probes: a block is a building piece, not a map. An actor stays an actor and a folder
    ///     shows nothing, even with a world entry target.
    /// </summary>
    [Fact]
    public async Task Classic2DTargetsAndBlocks_KeepTheirRender()
    {
        await using var mounted = await MountAsync(null, "CITY.MIF", "B0000002.RDB", "FalloutNV.esm");
        var classic2D = new AssetMapTarget(AssetMapTargetKind.Classic2D, null, true, null, false);
        var actor = AssetNode.CreateActor(mounted.Leaf("FalloutNV.esm"), "Craig Boone", "FalloutNV.esm/NPC_/00092BD2");

        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("CITY.MIF"), nativeDocumentAvailable: true, classic2D));
        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Leaf("B0000002.RDB"), nativeDocumentAvailable: true));
        Assert.Equal(AssetPreviewSurface.Actor,
            AssetPreviewRouting.Select(mounted.Snapshot, actor, nativeDocumentAvailable: true, WorldEntry("x/entry")));
        Assert.Equal(AssetPreviewSurface.None,
            AssetPreviewRouting.Select(mounted.Snapshot, mounted.Root, nativeDocumentAvailable: true, WorldEntry("x/entry")));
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
