using BethesdaMultitool.Core.AssetBrowse;
using Slfx77.Multitool.Core.Caching;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the store that keeps each movie poster's description beside it: a description round-trips exactly under its
///     poster's identity and never under another, its key is the rule and the poster identity's digest, a corrupt or
///     out-of-range entry reads as a miss and is deleted, storage that cannot be written never throws, and clearing
///     removes every description. A temporary directory stands in for the per-user cache. In the Logger collection,
///     because the unwritable store logs a warning that a logger test capturing the shared output must not see.
/// </summary>
[Collection("Logger")]
public sealed class VideoPosterDescriptionStoreTests : IDisposable
{
    private static readonly ThumbnailCacheKey PosterA = new("bmt-video-poster-description-test;a"u8);
    private static readonly ThumbnailCacheKey PosterB = new("bmt-video-poster-description-test;b"u8);

    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "BMT-VideoPosterDescriptions-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>
    ///     Every field survives a store and a load, through a second store instance over the same directory: a long
    ///     movie with one audio track and a duration that is no whole number of milliseconds, a silent movie of zero
    ///     length, and a movie whose decoder states no duration (null, not zero).
    /// </summary>
    [Fact]
    public void ADescriptionRoundTripsExactly()
    {
        var keys = new[] { PosterA, PosterB, new ThumbnailCacheKey("bmt-video-poster-description-test;c"u8) };
        var described = new[]
        {
            new VideoPosterDescription(320, 200, 1_175, TimeSpan.FromTicks(1_158_843_537), 1),
            new VideoPosterDescription(640, 480, 2, TimeSpan.Zero, 0),
            new VideoPosterDescription(2, 1, 40, null, 3)
        };
        var store = new VideoPosterDescriptionStore(_root);
        for (var index = 0; index < keys.Length; index++)
        {
            store.Store(keys[index], described[index]);
        }

        var reopened = new VideoPosterDescriptionStore(_root);
        for (var index = 0; index < keys.Length; index++)
        {
            var loaded = reopened.TryLoad(keys[index]);
            Assert.Equal(described[index], loaded);
        }

        var vid = reopened.TryLoad(PosterA);
        Assert.NotNull(vid);
        Assert.Equal(new AssetImageInfo(320, 200, 1_175), vid.ImageInfo);
        Assert.Equal(new MediaFileMetadata(TimeSpan.FromTicks(1_158_843_537), 1, 1, 320, 200), vid.Metadata);
        var undated = reopened.TryLoad(keys[2]);
        Assert.NotNull(undated);
        Assert.Null(undated.Duration);
        Assert.Null(undated.Metadata.Duration);
    }

    /// <summary>A key never stored misses; another poster's description is never returned.</summary>
    [Fact]
    public void ADescriptionIsFoundOnlyUnderItsPostersIdentity()
    {
        var store = new VideoPosterDescriptionStore(_root);
        store.Store(PosterA, new VideoPosterDescription(4, 2, 50, TimeSpan.FromSeconds(1), 1));

        Assert.Null(store.TryLoad(PosterB));
        Assert.NotNull(store.TryLoad(PosterA));
    }

    /// <summary>The key is the rule, a semicolon and the poster identity's lowercase SHA-256 digest.</summary>
    [Fact]
    public void TheKeyIsTheRuleAndThePosterIdentityDigest()
    {
        Assert.Equal("bmt-video-poster-description/v1", VideoPosterDescriptionStore.Rule);
        Assert.Equal("bmt-video-poster-description/v1;" + PosterA.Digest, VideoPosterDescriptionStore.KeyText(PosterA));
        Assert.NotEqual(VideoPosterDescriptionStore.KeyText(PosterA), VideoPosterDescriptionStore.KeyText(PosterB));
    }

    /// <summary>
    ///     An entry that is truncated, carries a trailing byte, flags its duration with neither 0 nor 1, or states a zero
    ///     width is a miss and is deleted. The payload is the last 25 bytes of an entry with a duration: width, height and
    ///     frame count (4 bytes each), the flag (1), the ticks (8) and the audio track count (4).
    /// </summary>
    /// <param name="defect">Which defect to plant.</param>
    [Theory]
    [InlineData("truncated")]
    [InlineData("trailing")]
    [InlineData("flag")]
    [InlineData("width")]
    public void ACorruptDescriptionIsAMissAndIsDeleted(string defect)
    {
        var store = new VideoPosterDescriptionStore(_root);
        store.Store(PosterA, new VideoPosterDescription(4, 2, 50, TimeSpan.FromSeconds(1), 1));
        var file = Assert.Single(Directory.EnumerateFiles(_root, "*.bvpd", SearchOption.AllDirectories));
        var bytes = File.ReadAllBytes(file);
        var payload = bytes.Length - 25;
        switch (defect)
        {
            case "truncated":
                bytes = bytes[..^3];
                break;
            case "trailing":
                bytes = [.. bytes, 0];
                break;
            case "flag":
                bytes[payload + 12] = 2;
                break;
            default:
                bytes[payload] = 0;
                break;
        }

        File.WriteAllBytes(file, bytes);

        Assert.Null(store.TryLoad(PosterA));
        Assert.False(File.Exists(file));
    }

    /// <summary>The control for the corruption theory: the untouched entry's payload sits where the theory plants.</summary>
    [Fact]
    public void TheCorruptionTheoryPlantsInsideThePayload()
    {
        var store = new VideoPosterDescriptionStore(_root);
        store.Store(PosterA, new VideoPosterDescription(4, 2, 50, TimeSpan.FromSeconds(1), 1));
        var bytes = File.ReadAllBytes(
            Assert.Single(Directory.EnumerateFiles(_root, "*.bvpd", SearchOption.AllDirectories)));
        var payload = bytes.Length - 25;

        Assert.Equal(4, BitConverter.ToInt32(bytes, payload));
        Assert.Equal(2, BitConverter.ToInt32(bytes, payload + 4));
        Assert.Equal(50, BitConverter.ToInt32(bytes, payload + 8));
        Assert.Equal(1, bytes[payload + 12]);
        Assert.Equal(TimeSpan.TicksPerSecond, BitConverter.ToInt64(bytes, payload + 13));
        Assert.Equal(1, BitConverter.ToInt32(bytes, payload + 21));
        Assert.NotNull(store.TryLoad(PosterA));
    }

    /// <summary>A store whose directory is a file cannot write; storing logs and returns, and loading misses.</summary>
    [Fact]
    public void AnUnwritableStoreNeverThrows()
    {
        Directory.CreateDirectory(_root);
        var blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "not a directory");
        var store = new VideoPosterDescriptionStore(blocked);

        store.Store(PosterA, new VideoPosterDescription(4, 2, 50, TimeSpan.FromSeconds(1), 1));

        Assert.Null(store.TryLoad(PosterA));
    }

    /// <summary>Clearing deletes every description and reports success; a store that never stored clears trivially.</summary>
    [Fact]
    public void ClearingDeletesEveryDescription()
    {
        var store = new VideoPosterDescriptionStore(_root);
        store.Store(PosterA, new VideoPosterDescription(4, 2, 50, TimeSpan.FromSeconds(1), 1));
        store.Store(PosterB, new VideoPosterDescription(2, 1, 40, null, 0));

        Assert.True(store.Clear(TestContext.Current.CancellationToken));

        Assert.Empty(Directory.EnumerateFiles(_root, "*.bvpd", SearchOption.AllDirectories));
        Assert.Null(store.TryLoad(PosterA));
        Assert.Null(store.TryLoad(PosterB));
        Assert.True(new VideoPosterDescriptionStore(Path.Combine(_root, "never")).Clear(
            TestContext.Current.CancellationToken));
    }

    /// <summary>A description no tile can show is refused when it is made, so none is ever stored.</summary>
    /// <param name="width">Stored width.</param>
    /// <param name="height">Stored height.</param>
    /// <param name="frames">Display frames.</param>
    /// <param name="ticks">Running time in ticks.</param>
    /// <param name="audio">Audio tracks.</param>
    [Theory]
    [InlineData(0, 2, 50, 0L, 0)]
    [InlineData(4, 0, 50, 0L, 0)]
    [InlineData(4, 2, 0, 0L, 0)]
    [InlineData(4, 2, 50, -1L, 0)]
    [InlineData(4, 2, 50, 0L, -1)]
    public void ADescriptionNoTileCanShowIsRefused(int width, int height, int frames, long ticks, int audio)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new VideoPosterDescription(width, height, frames, TimeSpan.FromTicks(ticks), audio));
    }
}
