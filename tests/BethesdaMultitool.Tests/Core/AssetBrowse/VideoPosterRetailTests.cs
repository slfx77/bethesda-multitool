using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks that retail movies' gallery posters are the frame each movie's player shows at the poster
///     position (<c>RUN_BUCKET_B=1</c>): Arena's FLC/CEL against the native FLC player (or the legacy clip when
///     the strict profile declines), Daggerfall's VIDs, Redguard's and Battlespire's Smacker cutscenes and a
///     Fallout Tactics Bink against their legacy clips, and New Vegas's 353 MB intro refused unread.
///     <para>
///         The position is checked against the rule worked from each player's own frame count and frame time
///         (one tenth of the running time, at most one second), and the poster frame against the slot that
///         contains it, so neither check reuses the poster code's arithmetic.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class VideoPosterRetailTests
{
    private const string ArenaCdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";
    private const string NewVegasVideo = @"Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Video";

    /// <summary>The 20 loose FLC/CEL animations at the Arena CD's root each poster the native player's frame.</summary>
    [Fact]
    public async Task ArenaFlcAndCelPostersAreThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(ArenaCdBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));
        using var session = AssetBrowseSession.OpenFolder(root);
        var movies = TopLevelMovies(session);

        Assert.Equal(20, movies.Count);
        var colorful = 0;
        foreach (var node in movies)
        {
            var bytes = File.ReadAllBytes(Path.Combine(root, node.Name));
            var (movie, poster) = OpenPoster(bytes, node.Name);
            colorful += DistinctColors(poster) > 1 ? 1 : 0;
            Assert.True(GalleryPoster(session, node).Thumbnail.HasValue, $"{node.Name} has no gallery poster.");

            FlicDecodedMediaDecoder? native = null;
            try
            {
                native = new FlicDecodedMediaDecoder(bytes, node.Name, "retail:" + node.Name,
                    cancellationToken: TestContext.Current.CancellationToken);
            }
            catch (Exception decline) when (decline is InvalidDataException or NotSupportedException)
            {
                // The strict profile declined; the browser plays these bytes through the legacy clip instead.
            }

            if (native is null)
            {
                var clip = ClassicVideoClip.TryOpenBytes(bytes, node.Name);
                Assert.NotNull(clip);
                AssertPosterIsTheClipsFrame(movie, poster, clip, node.Name);
                continue;
            }

            await using (native)
            {
                // The header's own delay word, read here rather than through any decoder.
                var frameTicks = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16)) * TimeSpan.TicksPerMillisecond;
                var duration = Assert.NotNull(native.Description.Duration);
                Assert.Equal(duration, movie.Duration);
                Assert.Equal(Math.Min(duration.Ticks / 10, TimeSpan.TicksPerSecond), movie.PosterPosition.Ticks);
                await native.SeekAsync(new DecodedMediaSeekRequest(movie.PosterPosition, native.Selection),
                    TestContext.Current.CancellationToken);
                var shown = Assert.IsType<VideoFrame>(await native.ReadVideoAsync(TestContext.Current.CancellationToken));
                Assert.Equal(movie.PosterFrame * frameTicks, shown.Timestamp.Ticks);
                Assert.True(shown.Image.Pixels.Span.SequenceEqual(poster.Rgba), $"{node.Name} poster differs from the player's frame.");
            }
        }

        Assert.True(colorful > 0, "Every Arena poster is a single color; the comparison proved nothing.");
    }

    /// <summary>All 17 Daggerfall VIDs poster the legacy clip's frame at the poster position.</summary>
    [Fact]
    public void DaggerfallVidPostersAreThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        using var session = AssetBrowseSession.OpenFolder(root);
        var movies = TopLevelMovies(session).Where(node => node.Name.EndsWith(".VID", StringComparison.OrdinalIgnoreCase)).ToList();

        Assert.Equal(17, movies.Count);
        var colorful = 0;
        foreach (var node in movies)
        {
            var bytes = File.ReadAllBytes(Path.Combine(root, node.Name));
            var (movie, poster) = OpenPoster(bytes, node.Name);
            var clip = ClassicVideoClip.TryOpenBytes(bytes, node.Name);
            Assert.NotNull(clip);
            AssertPosterIsTheClipsFrame(movie, poster, clip, node.Name);
            Assert.True(GalleryPoster(session, node).Thumbnail.HasValue, $"{node.Name} has no gallery poster.");
            colorful += DistinctColors(poster) > 1 ? 1 : 0;
        }

        Assert.True(colorful > 0, "Every VID poster is a single color; the comparison proved nothing.");
    }

    /// <summary>
    ///     Redguard's second disc holds eleven Smacker cutscenes. The eight within 64 MiB poster the clip's frame
    ///     at its doubled display height; Intro, Scene7 and Scene10 are larger, refused with the ceiling message
    ///     and never read.
    /// </summary>
    [Fact]
    public void RedguardSmackerPostersAreThePlayersFrameAndTheLargestAreRefused()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.RedguardDiscTwoMovies();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard Disc 2 movies"));
        var fileSystem = new CountingFileSystem(new LooseFileSystem(root));
        using var session = new AssetBrowseSession(fileSystem, "Disc 2", root, AssetTreeBuilder.Build(fileSystem, "Disc 2"));
        var movies = TopLevelMovies(session);

        Assert.Equal(11, movies.Count);
        var refused = movies.Where(node => node.Size > VideoPosterProducer.MaximumSourceBytes)
            .Select(node => node.Name).Order(StringComparer.OrdinalIgnoreCase).ToList();
        Assert.Equal(new[] { "Intro.smk", "Scene10.smk", "Scene7.smk" }, refused, StringComparer.OrdinalIgnoreCase);
        foreach (var node in movies.Where(node => refused.Contains(node.Name)))
        {
            var before = fileSystem.Reads;
            var result = GalleryPoster(session, node);
            Assert.Null(result.Thumbnail);
            Assert.NotNull(result.Diagnostic);
            Assert.Equal(before, fileSystem.Reads);
        }

        AssertSmackerPosters(session, root, movies.Where(node => !refused.Contains(node.Name)).ToList(), 8);
    }

    /// <summary>Battlespire's six CD Smacker movies, all within 64 MiB, poster the clip's frame.</summary>
    [Fact]
    public void BattlespireSmackerPostersAreThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.BattlespireCdMovies();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire CD movies"));
        using var session = AssetBrowseSession.OpenFolder(root);

        AssertSmackerPosters(session, root, TopLevelMovies(session), 6);
    }

    /// <summary>Fallout Tactics' death.bik posters the Bink clip's frame, through the clean-room decoder.</summary>
    [Fact]
    public void FalloutTacticsBinkPosterIsThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var core = RealAssetPaths.Classics.FalloutTactics();
        Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
        var directory = Path.Combine(core, "movie");
        Assert.SkipWhen(!File.Exists(Path.Combine(directory, "death.bik")), RealAssetPaths.SkipMessage("Fallout Tactics death.bik"));
        using var session = AssetBrowseSession.OpenFolder(directory);
        var node = Assert.Single(session.Root.Children, child => child.Name.Equals("death.bik", StringComparison.OrdinalIgnoreCase));

        var bytes = File.ReadAllBytes(Path.Combine(directory, node.Name));
        var (movie, poster) = OpenPoster(bytes, node.Name);
        var clip = BinkVideoClip.TryOpen(bytes, node.Name);
        Assert.NotNull(clip);
        AssertPosterIsTheClipsFrame(movie, poster, clip, node.Name);
        Assert.True(GalleryPoster(session, node).Thumbnail.HasValue);
    }

    /// <summary>New Vegas's intro Bink is far above the ceiling: refused with the ceiling message, never read.</summary>
    [Fact]
    public void NewVegasIntroBinkIsRefusedUnread()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(NewVegasVideo);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Fallout New Vegas Data\\Video"));
        var fileSystem = new CountingFileSystem(new LooseFileSystem(root));
        using var session = new AssetBrowseSession(fileSystem, "Video", root, AssetTreeBuilder.Build(fileSystem, "Video"));
        var node = Assert.Single(session.Root.Children, child => child.Name.Equals("FNVIntro.bik", StringComparison.OrdinalIgnoreCase));

        var result = GalleryPoster(session, node);

        Assert.True(node.Size > VideoPosterProducer.MaximumSourceBytes);
        Assert.Null(result.Thumbnail);
        Assert.Null(result.Media);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal(0, fileSystem.Reads);
    }

    /// <summary>Checks a set of Smacker movies' posters against the clip each plays through.</summary>
    private static void AssertSmackerPosters(AssetBrowseSession session, string root, List<AssetNode> movies, int expected)
    {
        Assert.Equal(expected, movies.Count);
        var colorful = 0;
        foreach (var node in movies)
        {
            var bytes = File.ReadAllBytes(Path.Combine(root, node.Name));
            var (movie, poster) = OpenPoster(bytes, node.Name);
            var clip = SmackerVideoClip.TryOpen(bytes, node.Name);
            Assert.NotNull(clip);
            AssertPosterIsTheClipsFrame(movie, poster, clip, node.Name);
            Assert.True(GalleryPoster(session, node).Thumbnail.HasValue, $"{node.Name} has no gallery poster.");
            colorful += DistinctColors(poster) > 1 ? 1 : 0;
        }

        Assert.True(colorful > 0, "Every Smacker poster is a single color; the comparison proved nothing.");
    }

    /// <summary>
    ///     The poster is the clip's frame at the poster position. The position is worked from the clip's own frame
    ///     count and frame time; the frame must be the one whose slot contains it (to within a microsecond of
    ///     floating-point slack); and its pixels must equal the clip's frame exactly.
    /// </summary>
    private static void AssertPosterIsTheClipsFrame(AssetVideoPosterSource movie, RgbaThumbnail poster,
        IVideoFrameSource clip, string name)
    {
        Assert.Equal((clip.Width, clip.Height, clip.FrameCount), (movie.Width, movie.Height, movie.FrameCount));
        Assert.Equal((clip.Width, clip.Height), (poster.Width, poster.Height));
        Assert.True(clip.SecondsPerFrame > 0, $"{name} states no frame rate.");

        var position = Math.Min(clip.FrameCount * clip.SecondsPerFrame / 10, 1.0);
        const double slack = 1e-4;
        Assert.InRange(movie.PosterPosition.TotalSeconds, position - slack, position + slack);
        Assert.InRange(movie.PosterFrame * clip.SecondsPerFrame, 0, position + 1e-6);
        Assert.True((movie.PosterFrame + 1) * clip.SecondsPerFrame > position - 1e-6,
            $"{name} posters frame {movie.PosterFrame}, which ends before the poster position.");
        Assert.True(clip.GetFrame(movie.PosterFrame).Pixels.AsSpan().SequenceEqual(poster.Rgba),
            $"{name} poster differs from the player's frame {movie.PosterFrame}.");
    }

    /// <summary>Opens a movie for its poster and decodes the poster frame at full size, requiring both.</summary>
    private static (AssetVideoPosterSource Movie, RgbaThumbnail Poster) OpenPoster(byte[] bytes, string name)
    {
        var movie = AssetVideoPosterSource.TryOpen(bytes, name, TestContext.Current.CancellationToken);
        Assert.True(movie is not null, $"{name} did not open for a poster.");
        var poster = movie.TryDecodePoster(TestContext.Current.CancellationToken);
        Assert.True(poster.HasValue, $"{name}'s poster frame {movie.PosterFrame} did not decode.");
        return (movie, poster.Value);
    }

    /// <summary>The gallery's own path, uncached, at the default cell size.</summary>
    private static AssetThumbnailResult GalleryPoster(AssetBrowseSession session, AssetNode node) =>
        AssetThumbnailSource.Render(session, node, 128, null, null, 1, TestContext.Current.CancellationToken);

    /// <summary>The movies directly under the source root, by name.</summary>
    private static List<AssetNode> TopLevelMovies(AssetBrowseSession session) =>
        [.. session.Root.Children.Where(node => node.Kind == AssetNodeKind.Video).OrderBy(node => node.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>Distinct RGBA values, stopping early once there is more than one.</summary>
    private static int DistinctColors(RgbaThumbnail image)
    {
        for (var index = 4; index < image.Rgba.Length; index += 4)
        {
            if (!image.Rgba.AsSpan(index, 4).SequenceEqual(image.Rgba.AsSpan(0, 4)))
            {
                return 2;
            }
        }

        return 1;
    }

    /// <summary>Counts bounded payload reads, so a refusal can prove it read nothing.</summary>
    private sealed class CountingFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        /// <summary>Bounded payload read attempts.</summary>
        internal int Reads { get; private set; }

        /// <inheritdoc />
        public string Label => inner.Label;

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => inner.TryStat(path);

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => inner.TryReadAllBytes(path);

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Reads++;
            return inner.TryReadAllBytesBounded(path, maximumBytes);
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) => inner.EnumerateFiles(prefix);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries) =>
            inner.EnumerateFilesBounded(prefix, maximumEntries);

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();
    }
}
