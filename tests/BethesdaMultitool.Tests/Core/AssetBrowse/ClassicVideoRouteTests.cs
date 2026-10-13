using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>Pins the one routing decision the asset browser makes for movies; routing never reads a byte.</summary>
public sealed class ClassicVideoRouteTests
{
    /// <summary>Every route there is: the frame-timer route is retired.</summary>
    private static readonly ClassicVideoRoute[] Routes = [ClassicVideoRoute.None, ClassicVideoRoute.Native];

    /// <summary>
    ///     Arena's FLC and CEL leaves take the native route, and so do VID, Bink, Smacker and MVE leaves, even inside
    ///     an Arena source.
    /// </summary>
    /// <param name="path">The virtual path of the selected leaf.</param>
    [Theory]
    [InlineData("movies\\KING.FLC")]
    [InlineData("movies\\MAGE.CEL")]
    [InlineData("movies\\DAG1.VID")]
    [InlineData("movies\\intro.bik")]
    [InlineData("movies\\cutscene.smk")]
    [InlineData("movies\\iplogo.mve")]
    public async Task ArenaSourceMovieLeavesRouteNative(string path)
    {
        await using var mounted = await MountAsync(GameProfiles.For(BethesdaGame.Arena), path);
        Assert.Equal(ClassicVideoRoute.Native, ClassicVideoRouting.Select(mounted.Snapshot, mounted.Leaf(path)));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>A source with no profile, a loose folder or a plain archive, admits its FLC leaves natively.</summary>
    [Fact]
    public async Task UnclassifiedSourceFlcRoutesNative()
    {
        await using var mounted = await MountAsync(null, "movies\\same.flc");
        Assert.Equal(ClassicVideoRoute.Native, ClassicVideoRouting.Select(mounted.Snapshot, mounted.Leaf("movies\\same.flc")));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     Game identity cannot keep an FLC or CEL leaf off the native route before its content is examined, and each
    ///     game's own movies take the native route by name alone; their content is examined only when prepared.
    /// </summary>
    /// <param name="game">A classic or plugin-era source profile.</param>
    /// <param name="path">
    ///     A case-varied FLC or CEL leaf under a non-Arena profile, or a case-varied VID, Smacker, Interplay MVE or
    ///     Bink leaf, each with a decoded-media adapter.
    /// </param>
    [Theory]
    [InlineData(BethesdaGame.Daggerfall, "movies\\same.flc")]
    [InlineData(BethesdaGame.Daggerfall, "movies\\same.CeL")]
    [InlineData(BethesdaGame.Battlespire, "movies\\same.FlC")]
    [InlineData(BethesdaGame.Redguard, "movies\\same.CEL")]
    [InlineData(BethesdaGame.Fallout1, "movies\\same.flc")]
    [InlineData(BethesdaGame.Starfield, "movies\\same.CEL")]
    [InlineData(BethesdaGame.Daggerfall, "movies\\DAG1.VID")]
    [InlineData(BethesdaGame.Daggerfall, "movies\\anim0001.vid")]
    [InlineData(BethesdaGame.Redguard, "movies\\intro.smk")]
    [InlineData(BethesdaGame.Battlespire, "movies\\STORY.SMK")]
    [InlineData(BethesdaGame.Fallout1, "movies\\iplogo.mve")]
    [InlineData(BethesdaGame.Fallout2, "movies\\TANKER.MVE")]
    [InlineData(BethesdaGame.FalloutTactics, "movies\\intro.bik")]
    [InlineData(BethesdaGame.FalloutNewVegas, "video\\FNVIntro.BIK")]
    public async Task ProfileMovieLeavesRouteNativeWithoutRead(BethesdaGame game, string path)
    {
        await using var mounted = await MountAsync(GameProfiles.For(game), path);
        Assert.Equal(ClassicVideoRoute.Native, ClassicVideoRouting.Select(mounted.Snapshot, mounted.Leaf(path)));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>Folders and non-movie leaves hide every video surface.</summary>
    [Fact]
    public async Task FoldersAndNonMoviesRouteNone()
    {
        await using var mounted = await MountAsync(GameProfiles.For(BethesdaGame.Arena), "movies\\same.flc", "text\\readme.txt");
        var root = ((BethesdaBrowseSource)mounted.Snapshot.Source).Session.Root;
        Assert.Equal(AssetNodeKind.Folder, root.Kind);
        Assert.Equal(ClassicVideoRoute.None, ClassicVideoRouting.Select(mounted.Snapshot, root));
        var folder = mounted.Leaf("movies\\same.flc").Parent!;
        Assert.Equal(AssetNodeKind.Folder, folder.Kind);
        Assert.Equal(ClassicVideoRoute.None, ClassicVideoRouting.Select(mounted.Snapshot, folder));
        Assert.Equal(ClassicVideoRoute.None, ClassicVideoRouting.Select(mounted.Snapshot, mounted.Leaf("text\\readme.txt")));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>
    ///     Without a source opening nothing is admitted, and no second route plays the movie instead: the frame-timer
    ///     route is retired. The same leaf with its opening routes native, so the snapshot alone decides.
    /// </summary>
    [Fact]
    public async Task NullSnapshotRoutesNone()
    {
        await using var mounted = await MountAsync(GameProfiles.For(BethesdaGame.Arena), "movies\\same.flc", "text\\readme.txt");
        Assert.Equal(ClassicVideoRoute.None, ClassicVideoRouting.Select(null, mounted.Leaf("movies\\same.flc")));
        Assert.Equal(ClassicVideoRoute.Native, ClassicVideoRouting.Select(mounted.Snapshot, mounted.Leaf("movies\\same.flc")));
        Assert.Equal(ClassicVideoRoute.None, ClassicVideoRouting.Select(null, mounted.Leaf("text\\readme.txt")));
        Assert.Equal(0, mounted.FileSystem.ReadCount);
    }

    /// <summary>The route has exactly two outcomes: the retired frame-timer route is gone from the enumeration.</summary>
    [Fact]
    public void TheRouteIsNativeOrNone()
    {
        Assert.Equal(Routes, Enum.GetValues<ClassicVideoRoute>());
    }

    /// <summary>Opens one synthetic source through the real Shared source-retirement boundary.</summary>
    /// <param name="profile">The game profile the source declares, or null for an unclassified source.</param>
    /// <param name="paths">The virtual paths the source lists; none is ever read.</param>
    private static async Task<Mounted> MountAsync(GameProfile? profile, params string[] paths)
    {
        var filesystem = new RoutingFileSystem(paths);
        var browser = new BrowserSession();
        var source = new BethesdaBrowseSource(new AssetBrowseSession(filesystem, "synthetic", "synthetic",
            AssetTreeBuilder.Build(filesystem, "synthetic"), profile));
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        return new Mounted(browser, browser.Current!, filesystem);
    }

    /// <summary>Retains the exact source opening for one routing test.</summary>
    private sealed record Mounted(BrowserSession Browser, BrowserSnapshot Snapshot, RoutingFileSystem FileSystem)
        : IAsyncDisposable
    {
        /// <summary>Finds the builder-owned leaf for a virtual path by walking the source's own tree.</summary>
        /// <param name="path">The backslash-separated virtual path of the leaf.</param>
        internal AssetNode Leaf(string path)
        {
            var node = ((BethesdaBrowseSource)Snapshot.Source).Session.Root;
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

    /// <summary>Lists virtual paths without payloads and counts every read attempt, which routing must never make.</summary>
    private sealed class RoutingFileSystem(string[] paths) : IGameFileSystem
    {
        private readonly string[] _paths = [.. paths.Select(VfsPath.Normalize)];
        private int _reads;

        /// <inheritdoc />
        public string Label => "routing";

        /// <summary>Observed payload read attempts, bounded or not.</summary>
        internal int ReadCount => Volatile.Read(ref _reads);

        /// <inheritdoc />
        public bool Exists(string path) => TryStat(path) is not null;

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path)
        {
            var normalized = VfsPath.Normalize(path);
            var match = _paths.FirstOrDefault(candidate => VfsPath.Comparer.Equals(candidate, normalized));
            return match is null ? null : new GameFileEntry(match, 16, Label);
        }

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path)
        {
            Interlocked.Increment(ref _reads);
            return null;
        }

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Interlocked.Increment(ref _reads);
            return null;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
        {
            var normalizedPrefix = prefix is null ? null : VfsPath.Normalize(prefix);
            return _paths.Where(path => VfsPath.MatchesPrefix(path, normalizedPrefix))
                .Select(path => new GameFileEntry(path, 16, Label));
        }

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
        {
            var entries = EnumerateFiles(prefix).ToArray();
            return new GameFileEnumerationPage(entries.Take(maximumEntries).ToArray(), entries.Length > maximumEntries);
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
