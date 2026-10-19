using System.Globalization;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Core.Vfs;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     A movie above the poster ceiling is declined, not failed (plan slice A8): its result is marked declined and its
///     reason names the ceiling, so the gallery keeps the movie glyph instead of showing the failure marker. A movie the
///     player's strict decoder declines is declined too, with the decoder's own reason. A poster that decodes, and bytes
///     that are no movie of the format their name selects, are not declines.
/// </summary>
public sealed class VideoPosterDeclineTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("bmt-video-decline-").FullName;

    /// <summary>Deletes only this test's temporary source directory.</summary>
    public void Dispose() => Directory.Delete(_root, recursive: true);

    /// <summary>A movie listed one byte above the 256 MiB ceiling is declined unread, and its English reason names 256 MiB.</summary>
    [Fact]
    public void AMovieAboveTheCeilingIsDeclinedWithAReasonNamingIt()
    {
        File.WriteAllBytes(Path.Combine(_root, "INTRO.BIK"), VideoPosterFixtures.Flic(4, 10));
        var listed = new ListedSizeFileSystem(new LooseFileSystem(_root), VideoPosterProducer.MaximumSourceBytes + 1L);
        using var session = new AssetBrowseSession(listed, "source", _root, AssetTreeBuilder.Build(listed, "source"));

        var result = VideoPosterProducer.Uncached.TryRender(session, Node(session, "INTRO.BIK"), 4, 1,
            TestContext.Current.CancellationToken);

        Assert.True(result.Declined);
        Assert.False(result.Thumbnail.HasValue);
        Assert.Null(result.Media);
        Assert.Equal(0, listed.Reads);
        Assert.NotNull(result.Diagnostic);
        Assert.Equal("No poster frame: thumbnails decode movies of up to 256 MiB, and this one is larger.",
            result.Diagnostic.Resolve(new EnglishCatalog()));
    }

    /// <summary>A poster that decodes, and a movie no decoder opens, are not declines.</summary>
    [Fact]
    public void DecodedPostersAndUnopenableMoviesAreNotDeclined()
    {
        File.WriteAllBytes(Path.Combine(_root, "MOVIE.FLC"), VideoPosterFixtures.Flic(40, 10));
        File.WriteAllBytes(Path.Combine(_root, "JUNK.FLC"), new byte[300]);
        var loose = new LooseFileSystem(_root);
        using var session = new AssetBrowseSession(loose, "source", _root, AssetTreeBuilder.Build(loose, "source"));

        var poster = VideoPosterProducer.Uncached.TryRender(session, Node(session, "MOVIE.FLC"), 4, 1,
            TestContext.Current.CancellationToken);
        var junk = VideoPosterProducer.Uncached.TryRender(session, Node(session, "JUNK.FLC"), 4, 1,
            TestContext.Current.CancellationToken);

        Assert.True(poster.Thumbnail.HasValue);
        Assert.False(poster.Declined);
        Assert.Same(AssetThumbnailResult.None, junk);
        Assert.False(junk.Declined);
    }

    /// <summary>
    ///     An FLC that states no delay is outside the player's strict profile: the poster is declined with the decoder's
    ///     reason, not drawn from a decoder the player no longer has. The same movie at 10 ms is drawn and not declined.
    /// </summary>
    [Fact]
    public void AMovieTheStrictDecoderDeclinesIsDeclinedWithItsReason()
    {
        File.WriteAllBytes(Path.Combine(_root, "NORATE.FLC"), VideoPosterFixtures.Flic(12, 0));
        File.WriteAllBytes(Path.Combine(_root, "RATE.FLC"), VideoPosterFixtures.Flic(12, 10));
        var loose = new LooseFileSystem(_root);
        using var session = new AssetBrowseSession(loose, "source", _root, AssetTreeBuilder.Build(loose, "source"));

        var declined = VideoPosterProducer.Uncached.TryRender(session, Node(session, "NORATE.FLC"), 4, 1,
            TestContext.Current.CancellationToken);
        var drawn = VideoPosterProducer.Uncached.TryRender(session, Node(session, "RATE.FLC"), 4, 1,
            TestContext.Current.CancellationToken);

        Assert.True(declined.Declined);
        Assert.False(declined.Thumbnail.HasValue);
        Assert.Null(declined.Media);
        Assert.NotNull(declined.Diagnostic);
        Assert.Contains("no positive FLC millisecond delay", declined.Diagnostic.Resolve(new EnglishCatalog()),
            StringComparison.Ordinal);
        Assert.True(drawn.Thumbnail.HasValue);
        Assert.False(drawn.Declined);
    }

    /// <summary>Returns one exact builder-owned occurrence, not a reconstructed path-only node.</summary>
    private static AssetNode Node(AssetBrowseSession session, string name) =>
        Assert.Single(session.Root.Children, node => node.Name == name);

    /// <summary>Resolves messages through the English resources the GUI compiles, in the en-US culture.</summary>
    private sealed class EnglishCatalog : IStringCatalog
    {
        /// <inheritdoc />
        public CultureInfo Culture => CultureInfo.GetCultureInfo("en-US");

        /// <inheritdoc />
        public string GetString(string key) => EnglishResources.All[key];

        /// <inheritdoc />
        public string Format(string key, params object?[] arguments) =>
            string.Format(Culture, EnglishResources.All[key], arguments);
    }

    /// <summary>Lists every file at one fixed size, as an archive listing can, and counts the producer's payload reads.</summary>
    private sealed class ListedSizeFileSystem(IGameFileSystem inner, long listedSize) : IGameFileSystem
    {
        /// <summary>Bounded payload reads, the only read the poster producer makes.</summary>
        internal int Reads { get; private set; }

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
            return inner.TryReadAllBytesBounded(path, maximumBytes);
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

        /// <summary>Applies the fixed listed size to one entry.</summary>
        private GameFileEntry? List(GameFileEntry? entry) => entry is null ? null : entry with { Size = listedSize };
    }
}
