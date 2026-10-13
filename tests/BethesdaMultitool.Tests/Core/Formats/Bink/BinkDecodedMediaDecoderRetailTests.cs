// ORIGINAL CLEAN-ROOM TESTS for the adapter over the ORIGINAL CLEAN-ROOM Bink decoder. NO FFmpeg- or libav-derived code
// or other third-party Bink implementation was consulted.

using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink;

/// <summary>
///     Opt-in (<c>RUN_BUCKET_B=1</c>) comparison of the native Bink adapter with the legacy clip on every shipped movie
///     the decoder was built against: Fallout Tactics' 20 and Brotherhood of Steel Xbox's 39 (BinkRetailCorpusTests'
///     census), plus Van Buren's two Bink movies under <c>.mve</c>, which the native route must open as Bink.
/// </summary>
/// <remarks>
///     The legacy clip's frame count and floating-point frame time are the reference for the timeline (agreement within
///     one tick on every boundary checked); its pixels are the reference for the first frames and for frame 0 after a
///     backward seek, which replays from the keyframe. Audio tracks are described, never decoded: BMT has no Bink audio
///     decoder, and the adapter must say so for every track rather than drop the track.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class BinkDecodedMediaDecoderRetailTests
{
    private const int ComparedFrames = 24;

    /// <summary>Every Fallout Tactics movie matches its legacy clip.</summary>
    [Fact]
    public async Task EveryFalloutTacticsMovieMatchesTheLegacyClip()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var core = RealAssetPaths.Classics.FalloutTactics();
        Assert.SkipWhen(core is null, RealAssetPaths.SkipMessage("Fallout Tactics"));
        var movies = BikFilesUnder(core);

        Assert.Equal(20, movies.Count);
        foreach (var path in movies)
        {
            await CompareWithLegacyAsync(path, Path.GetFileName(path));
        }
    }

    /// <summary>Every Brotherhood of Steel Xbox movie matches its legacy clip.</summary>
    [Fact]
    public async Task EveryBrotherhoodOfSteelXboxMovieMatchesTheLegacyClip()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var extracted = RealAssetPaths.Consoles.BrotherhoodOfSteelXboxExtracted();
        Assert.SkipWhen(extracted is null, RealAssetPaths.SkipMessage("the extracted Brotherhood of Steel Xbox disc"));
        var movies = BikFilesUnder(extracted);

        Assert.Equal(39, movies.Count);
        foreach (var path in movies)
        {
            await CompareWithLegacyAsync(path, Path.GetFileName(path));
        }
    }

    /// <summary>Van Buren's <c>.mve</c> movies are Bink by content, so the native route opens the Bink adapter for them.</summary>
    /// <param name="movie">The movie's file name.</param>
    /// <param name="frames">ffprobe's frame count, pinned by BinkRetailCorpusTests.</param>
    [Theory]
    [InlineData("BISlogo.mve", 185)]
    [InlineData("IPlogo.mve", 230)]
    public async Task VanBurensMveMoviesOpenTheBinkAdapter(string movie, int frames)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.VanBuren();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Van Buren"));
        var path = Path.Combine(root, "Movies", movie);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage($"the Van Buren movie {movie}"));
        var bytes = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);

        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, movie, "retail:" + movie, null,
            TestContext.Current.CancellationToken);

        Assert.IsType<BinkDecodedMediaDecoder>(decoder);
        var file = BinkFile.Parse(bytes, movie);
        Assert.Equal(frames, file.FrameCount);
        Assert.Equal(ExpectedEnd(file.FrameCount, file.FrameRateDividend, file.FrameRateDivisor), decoder.Description.Duration);
        var audio = Assert.Single(decoder.Description.Tracks, track => track.Kind == DecodedMediaKind.Audio);
        Assert.False(audio.IsSupported);
        await CompareWithLegacyAsync(path, movie);
    }

    /// <summary>
    ///     Opens one movie both ways: the description against the container, the timeline against the legacy clip's
    ///     frame time, and the first frames' pixels, read in order and then frame 0 again after a backward seek.
    /// </summary>
    private static async Task CompareWithLegacyAsync(string path, string name)
    {
        var token = TestContext.Current.CancellationToken;
        var bytes = await File.ReadAllBytesAsync(path, token);
        var clip = BinkVideoClip.TryOpen(bytes, name);
        Assert.NotNull(clip);
        await using var decoder = new BinkDecodedMediaDecoder(bytes, name, "retail:" + name, cancellationToken: token);

        var description = decoder.Description;
        var file = clip.File;
        var video = Assert.IsType<DecodedVideoFormat>(description.Tracks[0].Video);
        Assert.Equal((clip.Width, clip.Height, clip.Width, clip.Height),
            (video.StoredWidth, video.StoredHeight, video.DisplayWidth, video.DisplayHeight));
        Assert.Equal(Reduced(file.FrameRateDividend, file.FrameRateDivisor), video.NominalFrameRate);
        Assert.Equal(file.AudioTracks.Count + 1, description.Tracks.Count);
        Assert.All(description.Tracks.Skip(1), track => Assert.False(track.IsSupported, $"{name}: a Bink audio track claims support."));
        Assert.Null(decoder.Selection.AudioTrackId);
        var duration = Assert.NotNull(description.Duration);
        Assert.Equal(ExpectedEnd(file.FrameCount, file.FrameRateDividend, file.FrameRateDivisor), duration);
        var legacyEnd = clip.FrameCount * clip.SecondsPerFrame * TimeSpan.TicksPerSecond;
        Assert.InRange((double)duration.Ticks, legacyEnd - 1, legacyEnd + 1);

        var compared = Math.Min(ComparedFrames, clip.FrameCount);
        byte[]? first = null;
        for (var frame = 0; frame < compared; frame++)
        {
            var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
            var expected = clip.GetFrame(frame).Pixels;
            Assert.True(read.Image.Pixels.Span.SequenceEqual(expected), $"{name}: frame {frame} differs from the legacy clip.");
            var legacyStart = frame * clip.SecondsPerFrame * TimeSpan.TicksPerSecond;
            Assert.InRange((double)read.Timestamp.Ticks, legacyStart - 1, legacyStart + 1);
            first ??= expected;
        }

        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.Zero, decoder.Selection), token);
        var replayed = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(token));
        Assert.True(replayed.Image.Pixels.Span.SequenceEqual(first), $"{name}: frame 0 differs after a backward seek.");
    }

    /// <summary>The header's rate as a reduced ratio of frames per second.</summary>
    private static (int Numerator, int Denominator) Reduced(uint dividend, uint divisor)
    {
        var (a, b) = (dividend, divisor);
        while (b != 0)
        {
            (a, b) = (b, a % b);
        }

        return ((int)(dividend / a), (int)(divisor / a));
    }

    /// <summary>floor(frames x divisor x 10^7 / dividend) ticks: the exact end of the header's rational clock.</summary>
    private static TimeSpan ExpectedEnd(int frames, uint dividend, uint divisor) =>
        TimeSpan.FromTicks((long)((Int128)frames * divisor * TimeSpan.TicksPerSecond / dividend));

    /// <summary>
    ///     Every <c>.bik</c> under a root, the extension re-checked because the Windows wildcard also matches longer
    ///     extensions.
    /// </summary>
    private static List<string> BikFilesUnder(string root) =>
        [.. Directory.GetFiles(root, "*.bik", SearchOption.AllDirectories)
            .Where(path => path.EndsWith(".bik", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase)];
}
