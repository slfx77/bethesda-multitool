using System.Buffers.Binary;
using System.Security.Cryptography;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Opt-in checks that retail movies' gallery posters are the frame each movie's player shows at the poster position
///     (<c>RUN_BUCKET_B=1</c>): Arena's FLC/CEL, Daggerfall's VIDs, Redguard's and Battlespire's Smacker cutscenes, a
///     Fallout Tactics Bink and Van Buren's Bink-under-<c>.mve</c>, each against a separately opened player decoder, and
///     New Vegas's 353 MB intro refused unread.
///     <para>
///         The position is checked against Shared's rule worked from the player's duration (one tenth of it, at most one
///         second), and the poster against the frame the player shows there. The figures pinned for the VIDs and the
///         Bink were measured 2026-10-12 by the P58b package's <c>scripts/measure/poster_timing.py</c>, an independent
///         Python walk, before the poster moved: they show where the retired millisecond and rounded-tick readings put
///         the poster instead.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class VideoPosterRetailTests
{
    private const string ArenaCdBuild = @"Builds\The Elder Scrolls - Arena (1994-10-18, PC - Final)";
    private const string NewVegasVideo = @"Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Video";
    private static readonly string[] ChangedArenaPosters =
        ["AFLC2.FLC", "CHAOSVSN.FLC", "SCROLL.FLC", "STAFF.FLC", "VISION.FLC"];
    private static readonly string[] LargeRedguardPosters =
        ["Intro.smk", "Scene10.smk", "Scene7.smk"];

    /// <summary>
    ///     Per retail VID: the poster position in ticks and the frame on screen there on the player's 185-sample clock,
    ///     and the frame the retired millisecond reading of the header delay chose. Every one moves.
    /// </summary>
    private static readonly Dictionary<string, (long Position, int Frame, int RetiredFrame)> VidPosters =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["ANIM0000.VID"] = (10_000_000, 13, 63),
            ["ANIM0001.VID"] = (10_000_000, 13, 19),
            ["ANIM0002.VID"] = (5_436_734, 3, 4),
            ["ANIM0003.VID"] = (10_000_000, 8, 20),
            ["ANIM0004.VID"] = (10_000_000, 2, 7),
            ["ANIM0005.VID"] = (10_000_000, 12, 59),
            ["ANIM0006.VID"] = (10_000_000, 11, 20),
            ["ANIM0007.VID"] = (10_000_000, 8, 13),
            ["ANIM0008.VID"] = (10_000_000, 11, 24),
            ["ANIM0009.VID"] = (10_000_000, 9, 20),
            ["ANIM0010.VID"] = (10_000_000, 12, 19),
            ["ANIM0011.VID"] = (6_208_616, 4, 3),
            ["ANIM0012.VID"] = (10_000_000, 7, 13),
            ["ANIM0013.VID"] = (10_000_000, 11, 15),
            ["ANIM0014.VID"] = (10_000_000, 12, 21),
            ["ANIM0015.VID"] = (10_000_000, 10, 24),
            ["DAG2.VID"] = (10_000_000, 0, 116)
        };

    /// <summary>
    ///     The 20 loose FLC/CEL animations at the Arena CD's root, opened as the Arena install the browser opens, each
    ///     poster the FLC player's frame as Arena's player draws it (<see cref="FlicPlayback.ArenaAcd" />, the playback
    ///     <see cref="FlicPlaybackRouting" /> gives a root entry of an Arena source), and the gallery's own path shows the
    ///     same pixels. The control is the format's poster: five differ from it, AFLC2.FLC, CHAOSVSN.FLC, SCROLL.FLC,
    ///     STAFF.FLC and VISION.FLC, whose poster frames hold pixels Arena's fill draws differently (measured 2026-10-13
    ///     by the arena-flic-pairfill-20261013 package's independent Python decoder).
    /// </summary>
    [Fact]
    public async Task ArenaFlcAndCelPostersAreThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.SampleDirectory(ArenaCdBuild);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Arena 1994-10-18 CD build"));
        using var session = AssetBrowseSession.TryOpenGameRoot(root);
        Assert.NotNull(session);
        Assert.Equal(BethesdaGame.Arena, session.Profile?.Game);
        var movies = TopLevelMovies(session);

        Assert.Equal(20, movies.Count);
        var colorful = 0;
        var changed = new List<string>();
        foreach (var node in movies)
        {
            var playback = FlicPlaybackRouting.Select(session.Profile?.Game, node.VirtualPath);
            Assert.Equal(FlicPlayback.ArenaAcd, playback);
            var bytes = await File.ReadAllBytesAsync(Path.Combine(root, node.Name), TestContext.Current.CancellationToken);
            using var movie = OpenPoster(bytes, node.Name, playback, out var poster);
            colorful += DistinctColors(poster) > 1 ? 1 : 0;

            // The gallery's own path, at the movie's own size, where the scaler hands the frame back unchanged.
            var gallery = GalleryPoster(session, node, Math.Max(movie.Width, movie.Height)).Thumbnail;
            Assert.True(gallery is { } shown && shown.Rgba.AsSpan().SequenceEqual(poster.Rgba),
                $"{node.Name}: the gallery's poster is missing or is not the player's frame.");

            // The header's own frame count and delay word, read here rather than through any decoder.
            var duration = BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(6)) *
                           (BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(16)) * TimeSpan.TicksPerMillisecond);
            Assert.Equal(TimeSpan.FromTicks(duration), movie.Duration);
            await AssertPosterIsThePlayersFrameAsync(bytes, node.Name, movie, poster, playback);

            using var formatMovie = OpenPoster(bytes, node.Name, FlicPlayback.Format, out var formatPoster);
            if (!formatPoster.Rgba.AsSpan().SequenceEqual(poster.Rgba))
            {
                changed.Add(node.Name);
            }
        }

        Assert.True(colorful > 0, "Every Arena poster is a single color; the comparison proved nothing.");
        Assert.Equal(ChangedArenaPosters, changed,
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     All 17 Daggerfall VIDs poster the VID player's frame at the poster position on the 185-sample clock: the
    ///     measured position and frame, and never the frame the retired millisecond reading chose.
    /// </summary>
    [Fact]
    public async Task DaggerfallVidPostersAreThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Daggerfall();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Daggerfall (ARENA2)"));
        using var session = AssetBrowseSession.OpenFolder(root);
        var movies = TopLevelMovies(session).Where(node => node.Name.EndsWith(".VID", StringComparison.OrdinalIgnoreCase)).ToList();

        Assert.Equal(VidPosters.Keys.Order(StringComparer.OrdinalIgnoreCase),
            movies.Select(node => node.Name).Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
        var colorful = 0;
        var moved = 0;
        foreach (var node in movies)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(root, node.Name), TestContext.Current.CancellationToken);
            using var movie = OpenPoster(bytes, node.Name, out var poster);
            var (position, frame, retiredFrame) = VidPosters[node.Name];
            Assert.Equal(position, movie.PosterPosition.Ticks);
            Assert.NotEqual(frame, retiredFrame);
            var shownThere = await FrameAsync(bytes, node.Name, frame);
            var advances = node.Name.Equals("DAG2.VID", StringComparison.OrdinalIgnoreCase);
            if (advances)
            {
                // The initial player frame remains zero; v5 selects the measured successor.
                Assert.Equal(0, frame);
                Assert.Equal("AB8148D237BDE8B666FA74A59771D2DCC7C157EF5EC07BCDACEA353F80391184",
                    Convert.ToHexString(SHA256.HashData(shownThere)));
                await AssertMeasuredPosterAdvanceAsync(bytes, node.Name, movie, poster,
                [
                    (0L, "AB8148D237BDE8B666FA74A59771D2DCC7C157EF5EC07BCDACEA353F80391184"),
                    (10068027L, "5FBAB0109B8386DA11472FE5E9B28CEECB81AFA4FB90973CD2D8E236B24F919C")
                ]);
            }
            else
            {
                Assert.True(poster.Rgba.AsSpan().SequenceEqual(shownThere), $"{node.Name}: the poster is not the player's frame {frame}.");
            }
            var retired = await FrameAsync(bytes, node.Name, retiredFrame);
            moved += poster.Rgba.AsSpan().SequenceEqual(retired) ? 0 : 1;
            await AssertPosterIsThePlayersFrameAsync(bytes, node.Name, movie, poster, allowAdvance: advances);
            Assert.True(GalleryPoster(session, node).Thumbnail.HasValue, $"{node.Name} has no gallery poster.");
            colorful += DistinctColors(poster) > 1 ? 1 : 0;
        }

        Assert.True(colorful > 0, "Every VID poster is a single color; the comparison proved nothing.");
        Assert.True(moved > 0, "No VID poster differs from the retired reading's frame; the control proved nothing.");
    }

    /// <summary>
    ///     Redguard's second disc holds eleven Smacker cutscenes, all within 256 MiB, which poster a Smacker player's frame
    ///     at its doubled display height, shown as RG.EXE shows them with the SYSTEM.INI of Disc 1's extracted install
    ///     beside the disc (smk_interlace=1: black lines), the gallery's own poster equal to it. The selected timestamp is
    ///     bounded and Scene7 advances past its black default; exact new pixels still require the owner review gate.
    /// </summary>
    [Fact]
    public async Task AllElevenRedguardSmackerPostersAreBoundedPlayerFrames()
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
        Assert.Empty(refused);
        Assert.Equal(LargeRedguardPosters,
            movies.Where(node => node.Size > 64 * 1024 * 1024).Select(node => node.Name).Order(StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

        await AssertSmackerPostersAsync(session, root, movies, 11, 480,
            SmackerDisplayMode.BlackLineInterlaced, allowAdvance: true);
    }

    /// <summary>A newly admitted movie above 64 MiB persists under the caller cap and reopens without a second decoder.</summary>
    [Fact]
    public void RedguardLargePosterPersistsAcrossFreshProducers()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.RedguardDiscTwoMovies();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard Disc 2 movies"));
        var cacheRoot = Directory.CreateTempSubdirectory("bmt-large-poster-").FullName;
        try
        {
            var fileSystem = new CountingFileSystem(new LooseFileSystem(root));
            using var session = new AssetBrowseSession(fileSystem, "Disc 2", root, AssetTreeBuilder.Build(fileSystem, "Disc 2"));
            var node = Assert.Single(TopLevelMovies(session), item => item.Name.Equals("Scene7.smk", StringComparison.OrdinalIgnoreCase));
            Assert.InRange(node.Size, 64L * 1024 * 1024 + 1, VideoPosterProducer.MaximumSourceBytes);
            var opens = 0;
            AssetVideoPosterSource? Open(byte[] bytes, string name, FlicPlayback flic, SmackerPlayback smacker,
                CancellationToken token, out string? reason)
            {
                opens++;
                return AssetVideoPosterSource.TryOpen(bytes, name, flic, smacker, token, out reason);
            }
            VideoPosterProducer Producer() => new(new ApplicationThumbnailCache("BmtLargePosterTest", Path.Combine(cacheRoot, "pixels")),
                new VideoPosterDescriptionStore(Path.Combine(cacheRoot, "descriptions")), VideoPosterProducer.MaximumSourceBytes, Open);

            var first = Producer().TryRender(session, node, 128, 1, TestContext.Current.CancellationToken);
            var hit = Producer().TryRender(session, node, 128, 1, TestContext.Current.CancellationToken);

            Assert.False(first.CacheHit);
            Assert.True(hit.CacheHit);
            Assert.Equal(1, opens);
            Assert.Equal(2, fileSystem.Reads);
            Assert.Equal(Assert.NotNull(first.Thumbnail).Rgba, Assert.NotNull(hit.Thumbnail).Rgba);
            Assert.Equal(first.ImageInfo, hit.ImageInfo);
            Assert.Equal(first.Media, hit.Media);
        }
        finally
        {
            Directory.Delete(cacheRoot, recursive: true);
        }
    }

    /// <summary>
    ///     Battlespire's six CD Smacker movies, all within 64 MiB, poster the Smacker player's frame as GAME.EXE shows them
    ///     (the batspire install beside the videos folder): chop2 and the three Y-doubled movies line-doubled, JUMP and
    ///     ANCHORS as stored at 640x480.
    /// </summary>
    [Fact]
    public async Task BattlespireSmackerPostersAreThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.BattlespireCdMovies();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Battlespire CD movies"));
        using var session = AssetBrowseSession.OpenFolder(root);

        await AssertSmackerPostersAsync(session, root, TopLevelMovies(session), 6, 480, null);
    }

    /// <summary>Fallout Tactics' death.bik posters the Bink player's frame, through the clean-room decoder.</summary>
    [Fact]
    public async Task FalloutTacticsBinkPosterIsThePlayersFrame()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var core = RealAssetPaths.Classics.FalloutTactics();
        Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
        var directory = Path.Combine(core, "movie");
        Assert.SkipWhen(!File.Exists(Path.Combine(directory, "death.bik")), RealAssetPaths.SkipMessage("Fallout Tactics death.bik"));
        using var session = AssetBrowseSession.OpenFolder(directory);
        var node = Assert.Single(session.Root.Children, child => child.Name.Equals("death.bik", StringComparison.OrdinalIgnoreCase));

        var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, node.Name), TestContext.Current.CancellationToken);
        using var movie = OpenPoster(bytes, node.Name, out var poster);
        Assert.Equal((800, 600, 270), (movie.Width, movie.Height, movie.FrameCount));
        Assert.Equal(TimeSpan.FromSeconds(9), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(9_000_000), movie.PosterPosition);
        await AssertMeasuredPosterAdvanceAsync(bytes, node.Name, movie, poster,
        [
            (9000000L, "A7AFF0F8E3F44663C369E1E75A981B90B66949586D71035771921871D67E334E"),
            (9333333L, "A7AFF0F8E3F44663C369E1E75A981B90B66949586D71035771921871D67E334E"),
            (9666666L, "A7AFF0F8E3F44663C369E1E75A981B90B66949586D71035771921871D67E334E"),
            (10000000L, "A7AFF0F8E3F44663C369E1E75A981B90B66949586D71035771921871D67E334E"),
            (10333333L, "8AFE52B3FDF78E6F1A282278E58EF32FA64F72AF3CE5F4F4F715EAA6E1568613"),
            (10666666L, "46E4C7415DA50584ED574E6F146ED96FC019E34AC5690C047730E0E5B275701A")
        ]);
        await AssertPosterIsThePlayersFrameAsync(bytes, node.Name, movie, poster, allowAdvance: true);
        Assert.True(GalleryPoster(session, node).Thumbnail.HasValue);
    }

    /// <summary>
    ///     Van Buren's BISlogo.mve, Bink at 15 frames per second, is the one retail Bink whose poster moved: 185 frames
    ///     run 12.33 s, the poster caps at one second, and frame 15 starts exactly there on the exact clock. The retired
    ///     reading rounded a frame to 666,667 ticks and so chose frame 14.
    /// </summary>
    [Fact]
    public async Task VanBurenBinkLogoPostersTheFrameStartingAtOneSecond()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Van Buren"));
        var path = Path.Combine(root, "Movies", "BISlogo.mve");
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage("Van Buren's BISlogo.mve"));
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        using var movie = OpenPoster(bytes, "BISlogo.mve", out var poster);
        Assert.Equal(185, movie.FrameCount);
        Assert.Equal(TimeSpan.FromTicks(123_333_333), movie.Duration);
        Assert.Equal(TimeSpan.FromSeconds(1), movie.PosterPosition);
        var retiredTick = (long)Math.Round(TimeSpan.TicksPerSecond / 15.0, MidpointRounding.AwayFromZero);
        Assert.Equal(14, (int)(TimeSpan.TicksPerSecond / retiredTick));
        var shown = await AssertPosterIsThePlayersFrameAsync(bytes, "BISlogo.mve", movie, poster);
        Assert.Equal(TimeSpan.FromSeconds(1), shown);
        var frame15 = await FrameAsync(bytes, "BISlogo.mve", 15);
        Assert.True(poster.Rgba.AsSpan().SequenceEqual(frame15));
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

    /// <summary>
    ///     Checks a set of Smacker movies' posters against the player each plays through, at the display height: the
    ///     player the session routes the movie to (<see cref="SmackerPlaybackRouting" />), the mode it resolves (every movie
    ///     <paramref name="mode" /> when one is given, else Battlespire's rule by header), and the gallery's own poster at
    ///     the movie's size equal to the player's frame.
    /// </summary>
    private static async Task AssertSmackerPostersAsync(AssetBrowseSession session, string root, List<AssetNode> movies,
        int expected, int displayHeight, SmackerDisplayMode? mode, bool allowAdvance = false)
    {
        Assert.Equal(expected, movies.Count);
        var colorful = 0;
        foreach (var node in movies)
        {
            var bytes = await File.ReadAllBytesAsync(Path.Combine(root, node.Name), TestContext.Current.CancellationToken);
            var playback = SmackerPlaybackRouting.Select(session.Profile, session.SourcePath, node.VirtualPath,
                session.FileSystem);
            var flags = SmackerFile.ReadFlags(bytes);
            Assert.Equal(mode ?? BattlespireMode(flags), SmackerPresentation.Resolve(playback, flags).Mode);
            using var movie = OpenPoster(bytes, node.Name, playback, out var poster);
            Assert.Equal((640, displayHeight), (movie.Width, movie.Height));
            await AssertPosterIsThePlayersFrameAsync(bytes, node.Name, movie, poster, FlicPlayback.Format, playback, allowAdvance);
            if (allowAdvance && node.Name.Equals("Scene7.smk", StringComparison.OrdinalIgnoreCase))
            {
                Assert.True(movie.SelectedFrameTimestamp > movie.PosterPosition, "Scene7 kept its black default poster.");
            }
            var gallery = GalleryPoster(session, node, Math.Max(movie.Width, movie.Height)).Thumbnail;
            Assert.True(gallery is { } shown && shown.Rgba.AsSpan().SequenceEqual(poster.Rgba),
                $"{node.Name}: the gallery's poster is missing or is not the routed player's frame.");
            colorful += DistinctColors(poster) > 1 ? 1 : 0;
        }

        Assert.True(colorful > 0, "Every Smacker poster is a single color; the comparison proved nothing.");
    }

    /// <summary>GAME.EXE's rule, stated here from the census rather than through the resolver: Y bits 2 or 4 doubled.</summary>
    private static SmackerDisplayMode BattlespireMode(uint flags) =>
        (flags & 6) is 2 or 4 ? SmackerDisplayMode.LineDoubled : SmackerDisplayMode.AsStored;

    /// <summary>
    ///     The poster is the frame a separately opened player shows at the poster position: the same duration and frame
    ///     count, Shared's rule restated over that duration, a frame whose display slot holds the position, and equal
    ///     pixels.
    /// </summary>
    /// <returns>The shown frame's timestamp.</returns>
    private static async Task<TimeSpan> AssertPosterIsThePlayersFrameAsync(byte[] bytes, string name,
        AssetVideoPosterSource movie, RgbaThumbnail poster, FlicPlayback flicPlayback = FlicPlayback.Format,
        SmackerPlayback? smackerPlayback = null, bool allowAdvance = false)
    {
        var token = TestContext.Current.CancellationToken;
        await using var player = ClassicDecodedMediaDecoders.Open(bytes, name, "retail:" + name, flicPlayback,
            smackerPlayback ?? SmackerPlayback.Format, null, token);
        var duration = Assert.NotNull(player.Description.Duration);
        Assert.Equal(duration, movie.Duration);
        Assert.Equal(player.FrameCount, movie.FrameCount);
        Assert.Equal(Math.Min(duration.Ticks / 10, TimeSpan.TicksPerSecond), movie.PosterPosition.Ticks);
        Assert.Equal((movie.Width, movie.Height), (poster.Width, poster.Height));

        var selected = Assert.NotNull(movie.SelectedFrameTimestamp);
        var comparisonPosition = allowAdvance ? selected : movie.PosterPosition;
        Assert.InRange(selected, TimeSpan.Zero, movie.PosterPosition + TimeSpan.FromSeconds(2));
        await player.SeekAsync(new DecodedMediaSeekRequest(comparisonPosition, player.Selection), token);
        var shown = Assert.IsType<VideoFrame>(await player.ReadVideoAsync(token));
        Assert.Equal(selected, shown.Timestamp);
        Assert.InRange(shown.Timestamp, TimeSpan.Zero, comparisonPosition);
        Assert.True(shown.Timestamp + shown.Duration > comparisonPosition,
            $"{name}: the shown frame ends before the poster position.");
        Assert.True(shown.Image.Pixels.Span.SequenceEqual(poster.Rgba), $"{name}: the poster differs from the player's frame.");
        return shown.Timestamp;
    }

    /// <summary>Checks the complete measured initial-to-selected sequence for DAG2 and death.bik only.</summary>
    private static async Task AssertMeasuredPosterAdvanceAsync(byte[] bytes, string name,
        AssetVideoPosterSource movie, RgbaThumbnail poster, (long Timestamp, string RgbaHash)[] expected)
    {
        var token = TestContext.Current.CancellationToken;
        Assert.InRange(expected.Length, 2, 32);
        Assert.Equal(TimeSpan.FromTicks(expected[^1].Timestamp), movie.SelectedFrameTimestamp);
        Assert.InRange(expected[^1].Timestamp, movie.PosterPosition.Ticks + 1,
            movie.PosterPosition.Ticks + 2 * TimeSpan.TicksPerSecond);
        await using var player = ClassicDecodedMediaDecoders.Open(bytes, name, "measured:" + name, null, token);
        await player.SeekAsync(new DecodedMediaSeekRequest(movie.PosterPosition, player.Selection), token);
        for (var index = 0; index < expected.Length; index++)
        {
            var shown = Assert.IsType<VideoFrame>(await player.ReadVideoAsync(token));
            Assert.Equal(expected[index].Timestamp, shown.Timestamp.Ticks);
            Assert.Equal(expected[index].RgbaHash, Convert.ToHexString(SHA256.HashData(shown.Image.Pixels.Span)));
            Assert.True(shown.Timestamp + shown.Duration > movie.PosterPosition);
            Assert.Equal(index == expected.Length - 1, shown.Image.Pixels.Span.SequenceEqual(poster.Rgba));
        }
    }

    /// <summary>Opens a movie for its poster and decodes the poster frame at full size, requiring both.</summary>
    private static AssetVideoPosterSource OpenPoster(byte[] bytes, string name, out RgbaThumbnail poster) =>
        OpenPoster(bytes, name, FlicPlayback.Format, out poster);

    /// <summary>Opens a Smacker movie for its poster under a routed player and decodes the poster frame, requiring both.</summary>
    private static AssetVideoPosterSource OpenPoster(byte[] bytes, string name, SmackerPlayback smackerPlayback,
        out RgbaThumbnail poster) =>
        OpenPoster(bytes, name, FlicPlayback.Format, smackerPlayback, out poster);

    /// <summary>Opens a movie for its poster under a FLIC playback and decodes the poster frame, requiring both.</summary>
    private static AssetVideoPosterSource OpenPoster(byte[] bytes, string name, FlicPlayback flicPlayback,
        out RgbaThumbnail poster) =>
        OpenPoster(bytes, name, flicPlayback, SmackerPlayback.Format, out poster);

    /// <summary>Opens a movie for its poster under both players and decodes the poster frame, requiring both.</summary>
    private static AssetVideoPosterSource OpenPoster(byte[] bytes, string name, FlicPlayback flicPlayback,
        SmackerPlayback smackerPlayback, out RgbaThumbnail poster)
    {
        var movie = AssetVideoPosterSource.TryOpen(bytes, name, flicPlayback, smackerPlayback,
            TestContext.Current.CancellationToken, out var declined);
        Assert.True(movie is not null, $"{name} did not open for a poster: {declined}");
        var decoded = movie.TryDecodePoster(TestContext.Current.CancellationToken);
        if (!decoded.HasValue)
        {
            movie.Dispose();
            Assert.Fail($"{name}'s poster frame did not decode.");
        }

        poster = decoded.Value;
        return movie;
    }

    /// <summary>Reads frame <paramref name="frame" /> from a separately opened player decoder, from the origin.</summary>
    private static async Task<byte[]> FrameAsync(byte[] bytes, string name, int frame)
    {
        var token = TestContext.Current.CancellationToken;
        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, name, "reference:" + name, null, token);
        for (var index = 0; index < frame; index++)
        {
            Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        }

        var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        return read.Image.Pixels.ToArray();
    }

    /// <summary>The gallery's own path, uncached, at the default cell size or <paramref name="cellPixels" />.</summary>
    private static AssetThumbnailResult GalleryPoster(AssetBrowseSession session, AssetNode node, int cellPixels = 128) =>
        AssetThumbnailSource.Render(session, node, cellPixels, null, null, 1, TestContext.Current.CancellationToken);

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
