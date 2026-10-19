using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Core.Formats.Bink;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Xngine.Flic;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A stored poster with its stored description is the whole gallery tile: a later visit reads and hashes the movie
///     (its bytes are part of the identity) and opens nothing. Every producer here opens movies through a counting opener
///     that wraps the production one, over real loose sources and real shared and description storage, so "opens
///     nothing" is a count. The control is the same visit with no description store, which opens the movie once more:
///     the behavior before the description was stored, which the main test's count would catch. The description a hit
///     returns equals what opening the movie says, for an FLC and for a VID with audio on its sample clock.
/// </summary>
public sealed class VideoPosterCacheHitTests : IDisposable
{
    private readonly CountingOpener _opener = new();
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-poster-hit-").FullName;

    private string SourcePath => Path.Combine(_root, "source");

    private string PixelPath => Path.Combine(_root, "pixels");

    private string DescriptionPath => Path.Combine(_root, "descriptions");

    /// <summary>Deletes only this test's temporary directory.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>
    ///     The first visit opens the movie once and stores the poster and its description; a fresh producer over a
    ///     reopened source then hits both and opens nothing, with the same pixels and the same description.
    /// </summary>
    [Fact]
    public void AHitWithItsStoredDescriptionOpensNothing()
    {
        Write("MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));

        var first = Render(Producer(withDescriptions: true), "MOVIE.FLC");

        Assert.False(first.CacheHit);
        Assert.Equal(1, _opener.Opens);
        Assert.Single(Directory.EnumerateFiles(PixelPath, "*.thumb", SearchOption.AllDirectories));
        Assert.Single(Directory.EnumerateFiles(DescriptionPath, "*.bvpd", SearchOption.AllDirectories));

        var hit = Render(Producer(withDescriptions: true), "MOVIE.FLC");

        Assert.True(hit.CacheHit);
        Assert.Equal(1, _opener.Opens);
        Assert.Equal(Assert.NotNull(first.Thumbnail).Rgba, Assert.NotNull(hit.Thumbnail).Rgba);
        Assert.Equal(new AssetImageInfo(2, 1, 40), hit.ImageInfo);
        Assert.Equal(new MediaFileMetadata(TimeSpan.FromTicks(4_000_000), 0, 1, 2, 1), hit.Media);
        Assert.Equal(first.ImageInfo, hit.ImageInfo);
        Assert.Equal(first.Media, hit.Media);
    }

    /// <summary>The selected successor survives a warm hit with its description and no new decoder opening.</summary>
    [Fact]
    public void ASelectedSuccessorIsCachedWithItsDescription()
    {
        var lumas = Enumerable.Range(0, 160).Select(index => index < 18 ? (byte)16 : (byte)128).ToArray();
        Write("FADE.BIK", BinkMediaFixture.Create(lumas, dividend: 15, divisor: 1));

        var first = Render(Producer(withDescriptions: true), "FADE.BIK");
        var hit = Render(Producer(withDescriptions: true), "FADE.BIK");

        Assert.False(first.CacheHit);
        Assert.True(hit.CacheHit);
        Assert.Equal(1, _opener.Opens);
        var selected = Assert.NotNull(first.Thumbnail).Rgba;
        Assert.Equal(new byte[] { 130, 130, 130, 255 }, selected[..4]);
        Assert.Equal(selected, Assert.NotNull(hit.Thumbnail).Rgba);
        Assert.Equal(first.ImageInfo, hit.ImageInfo);
        Assert.Equal(first.Media, hit.Media);
    }

    /// <summary>A real v4 pixel/description entry cannot bypass v5 selection, then the new entry becomes a normal hit.</summary>
    [Fact]
    public void V4PosterAndDescriptionCannotHitV5()
    {
        const string legacyRecipe =
            "bmt-video-poster/v4;VideoPosterPosition(tenth,cap-1s,frame-at-position);" +
            "ClassicDecodedMediaDecoders(FlicDecodedMediaDecoder,DaggerfallVidDecodedMediaDecoder,SmackerDecodedMediaDecoder," +
            "BinkDecodedMediaDecoder,InterplayMveDecodedMediaDecoder);FlicPlaybackRouting(source-game,root-entry);" +
            "SmackerPlaybackRouting(source-game,holding-install,disc-contents,same-game-search);" +
            "SmackerPresentation(as-stored,line-doubled,black-line-interlaced);" +
            "seek-then-read;rgba8;whole-nearest-up;alpha-weighted-box-down;flic-playback=format";
        Write("MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        using var fileSystem = new LooseFileSystem(SourcePath);
        var read = fileSystem.TryReadAllBytesBounded("MOVIE.FLC", int.MaxValue);
        Assert.NotNull(read);
        var legacy = PersistentThumbnailKey.TryCreate(legacyRecipe, SourcePath, "MOVIE.FLC", read, 4, 1);
        Assert.NotNull(legacy);
        var current = PersistentThumbnailKey.TryCreate(VideoPosterProducer.RecipeFor(FlicPlayback.Format, null),
            SourcePath, "MOVIE.FLC", read, 4, 1, VideoPosterProducer.MaximumSourceBytes);
        Assert.NotNull(current);
        Assert.NotEqual(legacy, current);
        var storage = PixelOwner().TryOpen(TestContext.Current.CancellationToken);
        Assert.NotNull(storage);
        Assert.True(storage.TryStore(legacy, new DecodedImage(1, 1, new byte[] { 1, 2, 3, 255 }), TestContext.Current.CancellationToken));
        new VideoPosterDescriptionStore(DescriptionPath).Store(legacy, new VideoPosterDescription(9, 9, 9, TimeSpan.FromSeconds(9), 0));

        var miss = Render(Producer(withDescriptions: true), "MOVIE.FLC");
        var hit = Render(Producer(withDescriptions: true), "MOVIE.FLC");

        Assert.False(miss.CacheHit);
        Assert.True(hit.CacheHit);
        Assert.Equal(1, _opener.Opens);
        Assert.Equal(new AssetImageInfo(2, 1, 40), miss.ImageInfo);
        Assert.Equal(VideoPosterFixtures.SolidRgba(4, 8), Assert.NotNull(miss.Thumbnail).Rgba);
        Assert.Equal(Assert.NotNull(miss.Thumbnail).Rgba, Assert.NotNull(hit.Thumbnail).Rgba);
    }

    /// <summary>
    ///     The control: the same two visits with no description store. The second still hits the stored poster, but
    ///     opens the movie to describe the tile, so the counter sees a hit's opening and the main test's count of one
    ///     can fail.
    /// </summary>
    [Fact]
    public void WithoutTheDescriptionStoreTheSameHitOpensTheMovie()
    {
        Write("MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));

        Assert.False(Render(Producer(withDescriptions: false), "MOVIE.FLC").CacheHit);
        var hit = Render(Producer(withDescriptions: false), "MOVIE.FLC");

        Assert.True(hit.CacheHit);
        Assert.Equal(2, _opener.Opens);
        Assert.Equal(new AssetImageInfo(2, 1, 40), hit.ImageInfo);
        Assert.Equal(new MediaFileMetadata(TimeSpan.FromTicks(4_000_000), 0, 1, 2, 1), hit.Media);
        Assert.False(Directory.Exists(DescriptionPath));
    }

    /// <summary>
    ///     A Daggerfall VID's description round-trips: 50 frames of (header delay 4 + frame delay 11) x 185 samples run
    ///     138,750 samples at 11,025 Hz, with one audio track, on a 4x2 canvas. The hit carries exactly what the miss
    ///     carried and what opening the movie directly says, and opens nothing.
    /// </summary>
    [Fact]
    public void AVidsDescriptionRoundTripsOnItsSampleClock()
    {
        var bytes = Vid(50, frameDelay: 11);
        Write("ANIM9999.VID", bytes);
        var expected = new MediaFileMetadata(TimeSpan.FromTicks(138_750L * TimeSpan.TicksPerSecond / 11_025), 1, 1, 4, 2);

        var miss = Render(Producer(withDescriptions: true), "ANIM9999.VID");
        var hit = Render(Producer(withDescriptions: true), "ANIM9999.VID");

        Assert.False(miss.CacheHit);
        Assert.True(hit.CacheHit);
        Assert.Equal(1, _opener.Opens);
        Assert.Equal(expected, miss.Media);
        Assert.Equal(expected, hit.Media);
        Assert.Equal(new AssetImageInfo(4, 2, 50), hit.ImageInfo);
        using var movie = AssetVideoPosterSource.TryOpen(bytes, "ANIM9999.VID", TestContext.Current.CancellationToken,
            out var reason);
        Assert.Null(reason);
        Assert.NotNull(movie);
        Assert.Equal(movie.Metadata, hit.Media);
        Assert.Equal(movie.ImageInfo, hit.ImageInfo);
    }

    /// <summary>
    ///     A poster stored by a producer with no description store hits on the next visit with one, which opens the
    ///     movie once to describe it (decoding no frame) and stores the description; the visit after opens nothing.
    /// </summary>
    [Fact]
    public void APosterStoredWithoutItsDescriptionIsDescribedOnceThenOpensNothing()
    {
        Write("MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        Assert.False(Render(Producer(withDescriptions: false), "MOVIE.FLC").CacheHit);
        Assert.False(Directory.Exists(DescriptionPath));

        var described = Render(Producer(withDescriptions: true), "MOVIE.FLC");

        Assert.True(described.CacheHit);
        Assert.Equal(2, _opener.Opens);
        Assert.Single(Directory.EnumerateFiles(DescriptionPath, "*.bvpd", SearchOption.AllDirectories));
        Assert.Equal(new AssetImageInfo(2, 1, 40), described.ImageInfo);

        var hit = Render(Producer(withDescriptions: true), "MOVIE.FLC");

        Assert.True(hit.CacheHit);
        Assert.Equal(2, _opener.Opens);
        Assert.Equal(described.ImageInfo, hit.ImageInfo);
        Assert.Equal(described.Media, hit.Media);
    }

    /// <summary>
    ///     A description whose poster is gone (the pixel cache cleared alone) is no hit: the movie is opened, the poster
    ///     drawn and stored again with the same pixels, and the visit after opens nothing.
    /// </summary>
    [Fact]
    public void ADescriptionWithoutItsPosterDrawsThePosterAgain()
    {
        Write("MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        var first = Render(Producer(withDescriptions: true), "MOVIE.FLC");
        Assert.True(PixelOwner().Clear(TestContext.Current.CancellationToken));
        Assert.Single(Directory.EnumerateFiles(DescriptionPath, "*.bvpd", SearchOption.AllDirectories));

        var redrawn = Render(Producer(withDescriptions: true), "MOVIE.FLC");

        Assert.False(redrawn.CacheHit);
        Assert.Equal(2, _opener.Opens);
        Assert.Equal(Assert.NotNull(first.Thumbnail).Rgba, Assert.NotNull(redrawn.Thumbnail).Rgba);
        var hit = Render(Producer(withDescriptions: true), "MOVIE.FLC");
        Assert.True(hit.CacheHit);
        Assert.Equal(2, _opener.Opens);
    }

    /// <summary>
    ///     Bytes that are no movie, and a movie the strict decoder declines, are opened every visit and store nothing:
    ///     neither the pixel store nor the description store is created.
    /// </summary>
    [Fact]
    public void MoviesWithoutAPosterStoreNothing()
    {
        Write("JUNK.FLC", new byte[300]);
        Write("NORATE.FLC", VideoPosterFixtures.Flic(12, 0));

        var junk = Render(Producer(withDescriptions: true), "JUNK.FLC");
        var declined = Render(Producer(withDescriptions: true), "NORATE.FLC");

        Assert.Same(AssetThumbnailResult.None, junk);
        Assert.True(declined.Declined);
        Assert.Equal(2, _opener.Opens);
        Assert.False(Directory.Exists(PixelPath));
        Assert.False(Directory.Exists(DescriptionPath));
    }

    /// <summary>
    ///     One movie at one path, posted from a source that declares Arena and from one that declares no game, is two
    ///     entries: each poster is its own player's frame (Arena's repeat-pair fill against the format's), each is stored
    ///     under its own identity, and each later visit hits its own entry and opens nothing. Keyed by bytes and path
    ///     alone, the second source would have been handed the first one's poster.
    /// </summary>
    [Fact]
    public void TheSameMovieUnderTwoPlaybacksIsTwoEntries()
    {
        Write("PAIR.FLC", FlicPairFillFixture.Create());
        var arena = GameProfiles.For(BethesdaGame.Arena);

        var arenaMiss = Render(Producer(withDescriptions: true), "PAIR.FLC", arena);
        var formatMiss = Render(Producer(withDescriptions: true), "PAIR.FLC");

        Assert.False(arenaMiss.CacheHit);
        Assert.False(formatMiss.CacheHit);
        Assert.Equal(2, _opener.Opens);
        Assert.Equal(FlicPairFillFixture.ArenaFrame1(), Assert.NotNull(arenaMiss.Thumbnail).Rgba);
        Assert.Equal(FlicPairFillFixture.FormatFrame1(), Assert.NotNull(formatMiss.Thumbnail).Rgba);
        Assert.Equal(2, Directory.EnumerateFiles(PixelPath, "*.thumb", SearchOption.AllDirectories).Count());

        var arenaHit = Render(Producer(withDescriptions: true), "PAIR.FLC", arena);
        var formatHit = Render(Producer(withDescriptions: true), "PAIR.FLC");

        Assert.True(arenaHit.CacheHit);
        Assert.True(formatHit.CacheHit);
        Assert.Equal(2, _opener.Opens);
        Assert.Equal(FlicPairFillFixture.ArenaFrame1(), Assert.NotNull(arenaHit.Thumbnail).Rgba);
        Assert.Equal(FlicPairFillFixture.FormatFrame1(), Assert.NotNull(formatHit.Thumbnail).Rgba);
    }

    /// <summary>Writes one synthetic source file.</summary>
    private void Write(string name, byte[] bytes)
    {
        Directory.CreateDirectory(SourcePath);
        File.WriteAllBytes(Path.Combine(SourcePath, name), bytes);
    }

    /// <summary>A fresh owner of this test's pixel store, as a new application session would have.</summary>
    private ApplicationThumbnailCache PixelOwner() => new("BmtPosterHitTests", PixelPath);

    /// <summary>A fresh persistent producer that opens movies through the counting opener.</summary>
    private VideoPosterProducer Producer(bool withDescriptions) =>
        new(PixelOwner(), withDescriptions ? new VideoPosterDescriptionStore(DescriptionPath) : null,
            VideoPosterProducer.MaximumSourceBytes, _opener.Open);

    /// <summary>
    ///     Opens the source afresh, as a reopened browser does, declaring <paramref name="profile" />'s game (none by
    ///     default), and renders one movie's tile.
    /// </summary>
    private AssetThumbnailResult Render(VideoPosterProducer producer, string name, GameProfile? profile = null)
    {
        var loose = new LooseFileSystem(SourcePath);
        using var session = new AssetBrowseSession(loose, "source", SourcePath, AssetTreeBuilder.Build(loose, "source"),
            profile);
        var node = Assert.Single(session.Root.Children, child => child.Name == name);
        return producer.TryRender(session, node, 4, 1, TestContext.Current.CancellationToken);
    }

    /// <summary>
    ///     A 4x2 VID: three audio samples, a full frame of palette index 7, then incremental frames k = 1.. that paint
    ///     their first pixel with index 4k; every frame carries <paramref name="frameDelay" /> beside the header's 4.
    /// </summary>
    private static byte[] Vid(int frames, ushort frameDelay)
    {
        var blocks = new List<byte[]>
        {
            DaggerfallVidFileTests.AudioStart(1, 2, 3),
            DaggerfallVidFileTests.FullFrame(frameDelay, 0x88, 0x07)
        };
        for (var index = 1; index < frames; index++)
        {
            blocks.Add(DaggerfallVidFileTests.IncrementalFrame(frameDelay, 0x01, (byte)(index * 4), 0x00));
        }

        blocks.Add(DaggerfallVidFileTests.EndOfFile);
        return DaggerfallVidFileTests.Movie(frames, 4, 2, [.. blocks]);
    }

    /// <summary>Counts every movie the producer opens, then opens it as production does.</summary>
    private sealed class CountingOpener
    {
        /// <summary>Movies opened so far, across every producer of the test.</summary>
        internal int Opens { get; private set; }

        /// <summary>The production opener, counted.</summary>
        internal AssetVideoPosterSource? Open(byte[] bytes, string fileName, FlicPlayback flicPlayback,
            SmackerPlayback smackerPlayback, CancellationToken cancellationToken, out string? declineReason)
        {
            Opens++;
            return AssetVideoPosterSource.TryOpen(bytes, fileName, flicPlayback, smackerPlayback, cancellationToken,
                out declineReason);
        }
    }
}
