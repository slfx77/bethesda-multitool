using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Bink;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Interplay;
using BethesdaMultitool.Tests.Core.Formats.Smacker;
using Slfx77.Multitool.Core.Browsing;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Exercises the browser's one movie preparation with the formats that gained native adapters: VID, Smacker, Bink
///     and Interplay MVE take the retained decoded session with their audio, a strict decline is stated with the
///     adapter's own reason and no second decoder, and nothing is read twice.
/// </summary>
public sealed class ClassicVideoPreparationTests
{
    private static readonly byte[] Orange = [63, 16, 0];
    private static readonly byte[] Lumas = [0x50, 128];

    /// <summary>Each format prepares a decoded session whose first track is the video and whose audio is selected when decodable.</summary>
    /// <param name="path">The movie's virtual path.</param>
    /// <param name="game">The game the source declares.</param>
    /// <param name="codec">The video codec the session must describe.</param>
    /// <param name="audioSelected">Whether the movie's audio is decoded and selected.</param>
    [Theory]
    [InlineData("ARENA2\\ANIM0000.VID", BethesdaGame.Daggerfall, "Daggerfall.VID", true)]
    [InlineData("Disc 2\\Intro.smk", BethesdaGame.Redguard, "RAD.Smacker", true)]
    [InlineData("movie\\death.bik", BethesdaGame.FalloutTactics, "RAD.Bink", false)]
    [InlineData("Movies\\BISlogo.mve", BethesdaGame.Unknown, "RAD.Bink", false)]
    [InlineData("ART\\CUTS\\IPLOGO.MVE", BethesdaGame.Fallout1, "Interplay.MVE", true)]
    public async Task MoviesPrepareTheNativeSessionWithTheirAudio(string path, BethesdaGame game, string codec,
        bool audioSelected)
    {
        var filesystem = new MovieFileSystem(path, BytesFor(path));
        await using var mounted = await MountAsync(filesystem, game);
        Assert.True(FlicPreviewPreparation.IsCandidate(mounted.Snapshot, mounted.Node));
        Assert.Equal(ClassicVideoRoute.Native, ClassicVideoRouting.Select(mounted.Snapshot, mounted.Node));

        await using var prepared = await FlicPreviewPreparation.OpenAsync(mounted.Snapshot, mounted.Node,
            TestContext.Current.CancellationToken);

        Assert.Null(prepared.StrictDeclineReason);
        var session = Assert.IsAssignableFrom<IDecodedMediaSession>(prepared.DecodedSession);
        Assert.Equal(codec, session.Description.Tracks[0].Codec);
        Assert.Equal(session.Description.Tracks[0].Id, session.Selection.VideoTrackId);
        Assert.Equal(audioSelected, session.Selection.AudioTrackId is not null);
        await using (var sample = Assert.IsType<DecodedVideoSample>(
            await session.ReadVideoAsync(TestContext.Current.CancellationToken)))
        {
            Assert.Equal(TimeSpan.Zero, sample.Timestamp);
        }

        if (audioSelected)
        {
            await using var audio = Assert.IsType<DecodedAudioSample>(
                await session.ReadAudioAsync(16, TestContext.Current.CancellationToken));
            Assert.Equal(0, audio.StartFrame);
        }

        Assert.Equal(1, filesystem.ReadCount);
    }

    /// <summary>
    ///     An SMK4 movie, which the strict profile declines, is a stated decline: the adapter's reason, no session, one
    ///     read, and the source lease released as preparation drains. The SMK2 control, the same frames under the admitted
    ///     revision, prepares a session from the same path, so the revision alone decides.
    /// </summary>
    [Fact]
    public async Task StrictDeclineIsStatedWithItsReasonAndReleasesTheSource()
    {
        SmackerFixtureFrame[] frames = [new(Orange, null), new(null, null)];
        var bytes = SmackerMediaFixture.Create(frames, 0, magic: "SMK4");
        var filesystem = new MovieFileSystem("Disc 2\\scene.smk", bytes);
        await using (var mounted = await MountAsync(filesystem, BethesdaGame.Redguard))
        {
            await using var prepared = await FlicPreviewPreparation.OpenAsync(mounted.Snapshot, mounted.Node,
                TestContext.Current.CancellationToken);

            Assert.Null(prepared.DecodedSession);
            Assert.Contains("SMK4", prepared.StrictDeclineReason, StringComparison.Ordinal);
            Assert.Equal(1, filesystem.ReadCount);
            await mounted.Browser.DisposeAsync();
            Assert.Equal(1, filesystem.DisposalCount);
        }

        var admitted = new MovieFileSystem("Disc 2\\scene.smk", SmackerMediaFixture.Create(frames, 0));
        await using var control = await MountAsync(admitted, BethesdaGame.Redguard);
        await using var played = await FlicPreviewPreparation.OpenAsync(control.Snapshot, control.Node,
            TestContext.Current.CancellationToken);
        Assert.Null(played.StrictDeclineReason);
        Assert.IsAssignableFrom<IDecodedMediaSession>(played.DecodedSession);
    }

    /// <summary>A Bink coding the decoder does not implement declines with its reason, and nothing plays.</summary>
    [Fact]
    public async Task UndecodableBinkCodingLeavesOnlyTheReason()
    {
        var bytes = BinkMediaFixture.Create(Lumas, magic: "BIKf");
        var filesystem = new MovieFileSystem("movie\\old.bik", bytes);
        await using var mounted = await MountAsync(filesystem, BethesdaGame.FalloutTactics);

        await using var prepared = await FlicPreviewPreparation.OpenAsync(mounted.Snapshot, mounted.Node,
            TestContext.Current.CancellationToken);

        Assert.Null(prepared.DecodedSession);
        Assert.Contains("BIKf", prepared.StrictDeclineReason, StringComparison.Ordinal);
        Assert.Equal(1, filesystem.ReadCount);
    }

    /// <summary>Retiring the preparation after the session is taken leaves the source lease with the session.</summary>
    [Fact]
    public async Task TakenSessionOwnsTheSourceLeaseUntilItRetires()
    {
        var filesystem = new MovieFileSystem("Disc 2\\Intro.smk", BytesFor("Intro.smk"));
        await using var mounted = await MountAsync(filesystem, BethesdaGame.Redguard);
        var prepared = await FlicPreviewPreparation.OpenAsync(mounted.Snapshot, mounted.Node,
            TestContext.Current.CancellationToken);
        var session = prepared.TakeDecodedSession();
        await prepared.DisposeAsync();
        await mounted.Browser.DisposeAsync();
        Assert.Equal(0, filesystem.DisposalCount);

        await session.DisposeAsync();
        Assert.Equal(1, filesystem.DisposalCount);
    }

    /// <summary>One synthetic movie for a path's extension.</summary>
    private static byte[] BytesFor(string path)
    {
        var extension = Path.GetExtension(path);
        if (extension.Equals(".vid", StringComparison.OrdinalIgnoreCase))
        {
            return DaggerfallVidFileTests.Movie(1, 2, 1, DaggerfallVidFileTests.AudioStart(new byte[740]),
                DaggerfallVidFileTests.FullFrame(0, 0x82, 200), DaggerfallVidFileTests.EndOfFile);
        }

        if (extension.Equals(".smk", StringComparison.OrdinalIgnoreCase))
        {
            SmackerFixtureFrame[] frames = [new(Orange, SmackerMediaFixture.RawChunk(new byte[100])), new(null, null)];
            return SmackerMediaFixture.Create(frames, SmackerMediaFixture.RawMono8);
        }

        if (extension.Equals(".bik", StringComparison.OrdinalIgnoreCase) || path.Contains("BISlogo", StringComparison.Ordinal))
        {
            // A track word with neither coding's bit: no game has such a sound.
            return BinkMediaFixture.Create(Lumas, audioTracks: 1, descriptor: 0x6000AC44);
        }

        return InterplayMveMediaFixture.Standard();
    }

    /// <summary>Opens one synthetic source through the real Shared source-retirement boundary.</summary>
    private static async Task<Mounted> MountAsync(MovieFileSystem filesystem, BethesdaGame game)
    {
        var browser = new BrowserSession();
        var profile = game == BethesdaGame.Unknown ? null : GameProfiles.For(game);
        var source = new BethesdaBrowseSource(new AssetBrowseSession(filesystem, "synthetic", "synthetic",
            AssetTreeBuilder.Build(filesystem, "synthetic"), profile));
        await browser.ReplaceAsync(source, TestContext.Current.CancellationToken);
        var node = source.Session.Root;
        foreach (var segment in filesystem.Path.Split('\\'))
        {
            node = Assert.Single(node.Children, child => child.Name.Equals(segment, StringComparison.OrdinalIgnoreCase));
        }

        return new Mounted(browser, browser.Current!, node);
    }

    /// <summary>Retains the exact source opening for one test.</summary>
    private sealed record Mounted(BrowserSession Browser, BrowserSnapshot Snapshot, AssetNode Node) : IAsyncDisposable
    {
        /// <inheritdoc />
        public ValueTask DisposeAsync() => Browser.DisposeAsync();
    }

    /// <summary>One movie at one path: counts bounded reads and disposals, and refuses any unbounded read.</summary>
    private sealed class MovieFileSystem(string moviePath, byte[] bytes) : IGameFileSystem
    {
        private readonly string _path = VfsPath.Normalize(moviePath);
        private int _disposals;
        private int _reads;

        /// <summary>The movie's virtual path as the test wrote it.</summary>
        internal string Path { get; } = moviePath;

        /// <summary>Observed bounded reads.</summary>
        internal int ReadCount => Volatile.Read(ref _reads);

        /// <summary>Observed source retirements.</summary>
        internal int DisposalCount => Volatile.Read(ref _disposals);

        /// <inheritdoc />
        public string Label => "movie";

        /// <inheritdoc />
        public bool Exists(string path) => TryStat(path) is not null;

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) =>
            VfsPath.Comparer.Equals(VfsPath.Normalize(path), _path) ? new GameFileEntry(_path, bytes.Length, Label) : null;

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) =>
            throw new InvalidOperationException("The preparation must read through the bounded call.");

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            ObjectDisposedException.ThrowIf(DisposalCount != 0, this);
            Interlocked.Increment(ref _reads);
            return TryStat(path) is { } entry && bytes.Length <= maximumBytes ? new GameFileReadResult(entry, bytes) : null;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null)
        {
            var normalizedPrefix = prefix is null ? null : VfsPath.Normalize(prefix);
            return VfsPath.MatchesPrefix(_path, normalizedPrefix) ? [new GameFileEntry(_path, bytes.Length, Label)] : [];
        }

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
        {
            var entries = EnumerateFiles(prefix).ToArray();
            return new GameFileEnumerationPage(entries.Take(maximumEntries).ToArray(), entries.Length > maximumEntries);
        }

        /// <inheritdoc />
        public void Dispose() => Interlocked.Increment(ref _disposals);
    }
}
