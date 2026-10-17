using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Localization;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Exercises the poster producer over real loose sources and real shared disk persistence: the source
///     ceiling, the persistent identity's invalidation, and the description a hit still carries.
/// </summary>
public sealed class VideoPosterProducerTests
{
    /// <summary>The owner-selected source admission ceiling is 256 MiB; it does not bound decoder peak memory.</summary>
    [Fact]
    public void TheDefaultCeilingIs256MiB()
    {
        Assert.Equal(268_435_456, VideoPosterProducer.MaximumSourceBytes);
    }

    /// <summary>
    ///     A fresh producer over a reopened source hits the stored poster, returns independent pixels, and still
    ///     describes the movie (its size, frame count and duration come from opening it, not from storage).
    /// </summary>
    [Fact]
    public void ReopenedSourceHitsAndStillDescribesTheMovie()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        AssetThumbnailResult first;
        using (var session = fixture.Open())
        {
            first = Render(fixture.Producer(), session, "MOVIE.FLC");
        }

        Assert.False(first.CacheHit);
        Assert.Single(Directory.EnumerateFiles(fixture.CachePath, "*.thumb", SearchOption.AllDirectories));
        using (var reopened = fixture.Open())
        {
            var hit = Render(fixture.Producer(), reopened, "MOVIE.FLC");
            Assert.True(hit.CacheHit);
            var firstPixels = Assert.NotNull(first.Thumbnail).Rgba;
            var hitPixels = Assert.NotNull(hit.Thumbnail).Rgba;
            Assert.Equal(firstPixels, hitPixels);
            Assert.NotSame(firstPixels, hitPixels);
            Assert.Equal(new AssetImageInfo(2, 1, 40), hit.ImageInfo);
            Assert.Equal(new MediaFileMetadata(TimeSpan.FromTicks(4_000_000), 0, 1, 2, 1), hit.Media);
        }
    }

    /// <summary>
    ///     The poster is frame 4 of the 40-frame fixture, scaled by the whole-number rule: a 2x1 frame in an
    ///     8-pixel cell is drawn four times over, 8x4, every pixel frame 4's color.
    /// </summary>
    [Fact]
    public void PosterIsThePosterFrameScaledToTheCell()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        using var session = fixture.Open();

        var result = Render(fixture.Producer(), session, "MOVIE.FLC", cellPixels: 8);

        var poster = Assert.NotNull(result.Thumbnail);
        Assert.Equal((8, 4), (poster.Width, poster.Height));
        Assert.Equal(VideoPosterFixtures.SolidRgba(4, 32), poster.Rgba);
        Assert.Null(result.Diagnostic);
    }

    /// <summary>
    ///     Equal-length replacement with an unchanged timestamp, a different cell size and a different device
    ///     scale each have their own identity; repeating a request hits.
    /// </summary>
    [Fact]
    public void ContentCellSizeAndScaleInvalidate()
    {
        using var fixture = new Fixture();
        var path = fixture.Write("source", "MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        using var session = fixture.Open();
        var producer = fixture.Producer();
        Assert.False(Render(producer, session, "MOVIE.FLC").CacheHit);
        Assert.True(Render(producer, session, "MOVIE.FLC").CacheHit);

        // Same length and timestamp, different bytes: only the delay word changes (10 ms to 20 ms). The poster is
        // still frame 4, so only the content hash in the identity can make this a miss.
        var time = File.GetLastWriteTimeUtc(path);
        var replaced = VideoPosterFixtures.Flic(40, 20);
        Assert.Equal(new FileInfo(path).Length, replaced.Length);
        File.WriteAllBytes(path, replaced);
        File.SetLastWriteTimeUtc(path, time);
        var changed = Render(producer, session, "MOVIE.FLC");
        Assert.False(changed.CacheHit);
        Assert.Equal(TimeSpan.FromTicks(8_000_000), changed.Media!.Duration);

        Assert.False(Render(producer, session, "MOVIE.FLC", cellPixels: 2).CacheHit);
        Assert.False(Render(producer, session, "MOVIE.FLC", cellPixels: 2, deviceScale: 1.5).CacheHit);
        Assert.True(Render(fixture.Producer(), session, "MOVIE.FLC", cellPixels: 2, deviceScale: 1.5).CacheHit);
    }

    /// <summary>Distinct physical roots and distinct paths stay distinct entries even for identical bytes.</summary>
    [Fact]
    public void SourceRootAndOccurrenceDoNotAlias()
    {
        using var fixture = new Fixture();
        var bytes = VideoPosterFixtures.Flic(40, 10);
        fixture.Write("source", "A.FLC", bytes);
        fixture.Write("source", "B.FLC", bytes);
        fixture.Write("other", "A.FLC", bytes);
        using (var first = fixture.Open())
        {
            Assert.False(Render(fixture.Producer(), first, "A.FLC").CacheHit);
            Assert.False(Render(fixture.Producer(), first, "B.FLC").CacheHit);
        }
        using (var other = fixture.Open(directory: "other"))
        {
            Assert.False(Render(fixture.Producer(), other, "A.FLC").CacheHit);
        }

        Assert.Equal(3, Directory.EnumerateFiles(fixture.CachePath, "*.thumb", SearchOption.AllDirectories).Count());
    }

    /// <summary>
    ///     A movie whose listed size exceeds the ceiling is refused with the ceiling diagnostic and never read; one
    ///     exactly at the ceiling is decoded. Nothing refused is stored.
    /// </summary>
    [Fact]
    public void ListedSizeAboveTheCeilingIsRefusedWithoutReading()
    {
        using var fixture = new Fixture();
        var bytes = VideoPosterFixtures.Flic(40, 10);
        fixture.Write("source", "MOVIE.FLC", bytes);
        var observed = new ObservedFileSystem(new LooseFileSystem(fixture.Directory("source")));
        using var session = fixture.OpenWith(observed);
        var node = Node(session, "MOVIE.FLC");

        var refused = new VideoPosterProducer(fixture.CacheOwner(), bytes.Length - 1L).TryRender(session, node, 4, 1,
            TestContext.Current.CancellationToken);

        Assert.Null(refused.Thumbnail);
        Assert.Null(refused.ImageInfo);
        Assert.Null(refused.Media);
        Assert.NotNull(refused.Diagnostic);
        Assert.StartsWith(VideoPosterProducer.TooLargeKey + "|", refused.Diagnostic.Resolve(new KeyEchoCatalog()));
        Assert.Equal(0, observed.Reads);
        Assert.False(Directory.Exists(fixture.CachePath));

        var admitted = new VideoPosterProducer(fixture.CacheOwner(), bytes.Length).TryRender(session, node, 4, 1,
            TestContext.Current.CancellationToken);
        Assert.NotNull(admitted.Thumbnail);
        Assert.Equal(1, observed.Reads);
    }

    /// <summary>A read larger than the listed size (as a compressed archive entry can be) is refused after the read.</summary>
    [Fact]
    public void ReadAboveTheCeilingIsRefusedAfterReading()
    {
        using var fixture = new Fixture();
        var bytes = VideoPosterFixtures.Flic(40, 10);
        fixture.Write("source", "MOVIE.FLC", bytes);
        var observed = new ObservedFileSystem(new LooseFileSystem(fixture.Directory("source")))
        {
            ReplacePayload = [.. bytes, .. new byte[16]]
        };
        using var session = fixture.OpenWith(observed);

        var refused = new VideoPosterProducer(fixture.CacheOwner(), bytes.Length).TryRender(session,
            Node(session, "MOVIE.FLC"), 4, 1, TestContext.Current.CancellationToken);

        Assert.Null(refused.Thumbnail);
        Assert.StartsWith(VideoPosterProducer.TooLargeKey + "|", refused.Diagnostic!.Resolve(new KeyEchoCatalog()));
        Assert.Equal(1, observed.Reads);
        Assert.False(Directory.Exists(fixture.CachePath));
    }

    /// <summary>
    ///     Under the default ceiling a movie listed one byte above 256 MiB is refused unread, and the diagnostic
    ///     names the ceiling as 256 (MiB) for its message; one listed at exactly 256 MiB is read.
    /// </summary>
    [Fact]
    public void DefaultCeilingRefusesAListingOneByteOver256MiB()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "BIG.BIK", VideoPosterFixtures.Flic(4, 10));
        fixture.Write("other", "EDGE.BIK", VideoPosterFixtures.Flic(4, 10));
        var over = new ObservedFileSystem(new LooseFileSystem(fixture.Directory("source")))
        {
            ListedSize = VideoPosterProducer.MaximumSourceBytes + 1L
        };
        var edge = new ObservedFileSystem(new LooseFileSystem(fixture.Directory("other")))
        {
            ListedSize = VideoPosterProducer.MaximumSourceBytes
        };
        using var big = fixture.OpenWith(over, fixture.Directory("source"));
        using var exact = fixture.OpenWith(edge, fixture.Directory("other"));

        var refused = VideoPosterProducer.Uncached.TryRender(big, Node(big, "BIG.BIK"), 4, 1,
            TestContext.Current.CancellationToken);
        var read = VideoPosterProducer.Uncached.TryRender(exact, Node(exact, "EDGE.BIK"), 4, 1,
            TestContext.Current.CancellationToken);

        Assert.Equal(VideoPosterProducer.TooLargeKey + "|256", refused.Diagnostic!.Resolve(new KeyEchoCatalog()));
        Assert.Equal(0, over.Reads);
        // The edge file is read; its FLC bytes are no Bink, so it opens as nothing, which is not a refusal.
        Assert.Equal(1, edge.Reads);
        Assert.Same(AssetThumbnailResult.None, read);
    }

    /// <summary>A movie no decoder accepts produces nothing, describes nothing and stores nothing.</summary>
    [Fact]
    public void UndecodableMovieProducesNothing()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "JUNK.FLC", new byte[300]);
        using var session = fixture.Open();

        var result = fixture.Producer().TryRender(session, Node(session, "JUNK.FLC"), 4, 1,
            TestContext.Current.CancellationToken);

        Assert.Same(AssetThumbnailResult.None, result);
        Assert.False(Directory.Exists(fixture.CachePath));
    }

    /// <summary>The uncached producer renders the same poster and never creates a storage directory.</summary>
    [Fact]
    public void UncachedProducerRendersWithoutStorage()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "MOVIE.FLC", VideoPosterFixtures.Flic(40, 10));
        using var session = fixture.Open();

        var result = Render(VideoPosterProducer.Uncached, session, "MOVIE.FLC", cellPixels: 2);

        Assert.False(result.CacheHit);
        Assert.Equal(VideoPosterFixtures.SolidRgba(4, 2), Assert.NotNull(result.Thumbnail).Rgba);
        Assert.False(Directory.Exists(fixture.CachePath));
    }

    /// <summary>An equal path from another opening, and a node that is not a movie, are rejected before reading.</summary>
    [Fact]
    public void ForeignOrNonMovieNodeIsRejectedBeforeReading()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "MOVIE.FLC", VideoPosterFixtures.Flic(4, 10));
        fixture.Write("source", "notes.txt", [1, 2, 3]);
        var observed = new ObservedFileSystem(new LooseFileSystem(fixture.Directory("source")));
        using var first = fixture.OpenWith(observed);
        using var other = fixture.Open();

        Assert.Throws<ArgumentException>(() => fixture.Producer().TryRender(first, Node(other, "MOVIE.FLC"), 4, 1,
            TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentException>(() => fixture.Producer().TryRender(first, Node(first, "notes.txt"), 4, 1,
            TestContext.Current.CancellationToken));
        Assert.Equal(0, observed.Reads);
    }

    /// <summary>Pre-canceled work reads nothing and opens no storage.</summary>
    [Fact]
    public async Task PreCancellationPropagatesWithoutSourceOrCacheIo()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "MOVIE.FLC", VideoPosterFixtures.Flic(4, 10));
        var observed = new ObservedFileSystem(new LooseFileSystem(fixture.Directory("source")));
        using var session = fixture.OpenWith(observed);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await canceled.CancelAsync();

        var error = Assert.Throws<OperationCanceledException>(() => fixture.Producer().TryRender(session,
            Node(session, "MOVIE.FLC"), 4, 1, canceled.Token));

        Assert.Equal(canceled.Token, error.CancellationToken);
        Assert.Equal(0, observed.Reads);
        Assert.False(Directory.Exists(fixture.CachePath));
    }

    /// <summary>Cancellation arriving during the read is observed before opening, decoding or storing.</summary>
    [Fact]
    public void CancellationAfterReadDoesNotStore()
    {
        using var fixture = new Fixture();
        fixture.Write("source", "MOVIE.FLC", VideoPosterFixtures.Flic(4, 10));
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var observed = new ObservedFileSystem(new LooseFileSystem(fixture.Directory("source")))
        {
            AfterRead = canceled.Cancel
        };
        using var session = fixture.OpenWith(observed);

        Assert.Throws<OperationCanceledException>(() => fixture.Producer().TryRender(session,
            Node(session, "MOVIE.FLC"), 4, 1, canceled.Token));
        Assert.Equal(1, observed.Reads);
        Assert.False(Directory.Exists(fixture.CachePath));
    }

    /// <summary>Runs a producer with the current test token and requires a poster.</summary>
    private static AssetThumbnailResult Render(VideoPosterProducer producer, AssetBrowseSession session, string name,
        int cellPixels = 4, double deviceScale = 1)
    {
        var result = producer.TryRender(session, Node(session, name), cellPixels, deviceScale,
            TestContext.Current.CancellationToken);
        Assert.True(result.Thumbnail.HasValue, $"{name} produced no poster.");
        return result;
    }

    /// <summary>Returns one exact builder-owned occurrence, not a reconstructed path-only node.</summary>
    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);

    /// <summary>Owns only this test's temporary synthetic files and optional shared cache directory.</summary>
    private sealed class Fixture : IDisposable
    {
        private readonly string _root = System.IO.Directory.CreateTempSubdirectory("bmt-video-poster-").FullName;

        /// <summary>The dedicated optional storage path, separate from all synthetic sources.</summary>
        internal string CachePath => Path.Combine(_root, "cache");

        /// <summary>Locates a test-owned source layer.</summary>
        internal string Directory(string name) => Path.Combine(_root, name);

        /// <summary>Writes one bounded synthetic source and returns its path.</summary>
        internal string Write(string directory, string name, byte[] bytes)
        {
            System.IO.Directory.CreateDirectory(Directory(directory));
            var path = Path.Combine(Directory(directory), name);
            File.WriteAllBytes(path, bytes);
            return path;
        }

        /// <summary>Creates a fresh application owner using the shared default quotas.</summary>
        internal ApplicationThumbnailCache CacheOwner() => new("BmtVideoPosterTests", CachePath);

        /// <summary>Creates a persistent producer without opening its storage.</summary>
        internal VideoPosterProducer Producer() => new(CacheOwner());

        /// <summary>Opens one real loose source with a stable source path.</summary>
        internal AssetBrowseSession Open(string directory = "source") =>
            OpenWith(new LooseFileSystem(Directory(directory)), Directory(directory));

        /// <summary>Owns the supplied filesystem and builds real source-tree occurrences.</summary>
        internal AssetBrowseSession OpenWith(IGameFileSystem fileSystem, string? sourcePath = null) =>
            new(fileSystem, "source", sourcePath ?? _root, AssetTreeBuilder.Build(fileSystem, "source"));

        /// <summary>Deletes only the fresh temporary directory owned by this fixture.</summary>
        public void Dispose() => System.IO.Directory.Delete(_root, recursive: true);
    }

    /// <summary>Counts real bounded reads, and can lengthen the payload a read returns or cancel after it.</summary>
    private sealed class ObservedFileSystem(IGameFileSystem inner) : IGameFileSystem
    {
        /// <summary>Bounded payload read attempts.</summary>
        internal int Reads { get; private set; }

        /// <summary>When set, a successful read returns these bytes with the real entry, as an understated listing would.</summary>
        internal byte[]? ReplacePayload { get; init; }

        /// <summary>When set, every listed and stat entry reports this size instead of the real one.</summary>
        internal long? ListedSize { get; init; }

        /// <summary>Runs after each read, for deterministic cancellation.</summary>
        internal Action? AfterRead { get; init; }

        /// <inheritdoc />
        public string Label => inner.Label;

        /// <inheritdoc />
        public bool Exists(string path) => inner.Exists(path);

        /// <inheritdoc />
        public GameFileEntry? TryStat(string path) => List(inner.TryStat(path));

        /// <inheritdoc />
        public byte[]? TryReadAllBytes(string path) => inner.TryReadAllBytes(path);

        /// <inheritdoc />
        public GameFileReadResult? TryReadAllBytesBounded(string path, long maximumBytes)
        {
            Reads++;
            var read = inner.TryReadAllBytesBounded(path, maximumBytes);
            AfterRead?.Invoke();
            return read is not null && ReplacePayload is not null ? read with { Data = ReplacePayload } : read;
        }

        /// <inheritdoc />
        public IEnumerable<GameFileEntry> EnumerateFiles(string? prefix = null) =>
            inner.EnumerateFiles(prefix).Select(entry => List(entry)!);

        /// <inheritdoc />
        public GameFileEnumerationPage EnumerateFilesBounded(string? prefix, int maximumEntries)
        {
            var page = inner.EnumerateFilesBounded(prefix, maximumEntries);
            return page with { Entries = [.. page.Entries.Select(entry => List(entry)!)] };
        }

        /// <inheritdoc />
        public void Dispose() => inner.Dispose();

        /// <summary>Applies <see cref="ListedSize" /> to one listing entry.</summary>
        private GameFileEntry? List(GameFileEntry? entry) =>
            entry is not null && ListedSize is { } size ? entry with { Size = size } : entry;
    }

    /// <summary>Resolves a message to its key and its arguments in invariant form, so a test can read both.</summary>
    private sealed class KeyEchoCatalog : IStringCatalog
    {
        /// <inheritdoc />
        public CultureInfo Culture => CultureInfo.InvariantCulture;

        /// <inheritdoc />
        public string GetString(string key) => key;

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) =>
            key + "|" + string.Join("|", arguments.Select(argument => Convert.ToString(argument, CultureInfo.InvariantCulture)));
    }
}
