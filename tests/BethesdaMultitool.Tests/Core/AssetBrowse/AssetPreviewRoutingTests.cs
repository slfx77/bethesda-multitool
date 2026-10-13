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

    /// <summary>Playable sounds take the audio surface; a sequenced music file this build cannot play shows nothing.</summary>
    [Theory]
    [InlineData("sound\\a.wav", AssetPreviewSurface.Audio)]
    [InlineData("sound\\b.voc", AssetPreviewSurface.Audio)]
    [InlineData("sound\\c.acm", AssetPreviewSurface.Audio)]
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
    ///     A Brotherhood of Steel level file and its level clump go to the native document preview by their name pair, and only
    ///     while it is attached; the texture clump beside them and the master table have no pair and are not routed there.
    ///     ⛔ Control: without the preview the level file falls to the probes and the clump, an archive, to no preview.
    /// </summary>
    /// <param name="path">The selected leaf.</param>
    /// <param name="attached">The surface with the native document preview attached.</param>
    /// <param name="detached">The surface without it.</param>
    [Theory]
    [InlineData("DATA\\C1\\BAR\\BAR.DDF", AssetPreviewSurface.BosLevel, AssetPreviewSurface.ContentProbe)]
    [InlineData("DATA\\C1\\BAR\\BAR.CLP", AssetPreviewSurface.BosLevel, AssetPreviewSurface.None)]
    [InlineData("DATA\\C1\\BAR\\BAR_T.CLP", AssetPreviewSurface.None, AssetPreviewSurface.None)]
    [InlineData("DATA\\ALL.DDF", AssetPreviewSurface.ContentProbe, AssetPreviewSurface.ContentProbe)]
    internal async Task BosLevelPairsRouteToTheNativeDocumentPreviewOnlyWhenAttached(string path,
        AssetPreviewSurface attached, AssetPreviewSurface detached)
    {
        await using var mounted = await MountAsync(null, "DATA\\C1\\BAR\\BAR.DDF", "DATA\\C1\\BAR\\BAR.CLP",
            "DATA\\C1\\BAR\\BAR_T.CLP", "DATA\\ALL.DDF");
        var node = mounted.Leaf(path);

        Assert.Equal(attached, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(detached, AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: false));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>A level file whose clump is not beside it has no pair, so the name rule leaves it to the probes.</summary>
    [Fact]
    public async Task ALevelFileWithoutItsClumpIsNotRoutedToTheNativeDocumentPreview()
    {
        await using var mounted = await MountAsync(null, "resx\\c1\\BAR\\BAR.ddf", "resx\\c1\\BAR\\BAR_T.clp");

        var node = mounted.Leaf("resx\\c1\\BAR\\BAR.ddf");

        Assert.Equal(AssetPreviewSurface.ContentProbe,
            AssetPreviewRouting.Select(mounted.Snapshot, node, nativeDocumentAvailable: true));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>A null node is rejected before any predicate runs.</summary>
    [Fact]
    public void NullNodeIsRejected()
    {
        Assert.Throws<ArgumentNullException>(() => AssetPreviewRouting.Select(null, null!, nativeDocumentAvailable: false));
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
