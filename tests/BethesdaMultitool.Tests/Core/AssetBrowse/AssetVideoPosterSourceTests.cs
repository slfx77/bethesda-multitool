using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the poster rule (one tenth of the duration, at most one second, the frame on screen there) with
///     literal tick values, and checks that the poster equals the frame each player shows at that position.
/// </summary>
public sealed class AssetVideoPosterSourceTests
{
    /// <summary>
    ///     Expected ticks are worked by hand: KING.FLC's 90 frames of 114 ms run 10.26 s, so the poster caps at
    ///     one second, inside frame 8 (8 x 114 ms = 912 ms); MAGE.CEL's 15 frames of 71 ms run 1.065 s, so the
    ///     poster sits at 106.5 ms, inside frame 1. A one-frame clip and clips shorter than ten ticks still show
    ///     their first frame.
    /// </summary>
    [Theory]
    [InlineData(90, 1_140_000L, 102_600_000L, 10_000_000L, 8)]
    [InlineData(15, 710_000L, 10_650_000L, 1_065_000L, 1)]
    [InlineData(40, 100_000L, 4_000_000L, 400_000L, 4)]
    [InlineData(1, 1_000_000L, 1_000_000L, 100_000L, 0)]
    [InlineData(1, 5L, 5L, 0L, 0)]
    [InlineData(3, 9L, 27L, 2L, 0)]
    [InlineData(200, 1L, 200L, 20L, 20)]
    public void SelectPosterFollowsTheSharedRule(int frames, long frameTicks, long durationTicks, long positionTicks,
        int frame)
    {
        var (duration, position, index) = AssetVideoPosterSource.SelectPoster(frames, frameTicks);

        Assert.Equal(TimeSpan.FromTicks(durationTicks), duration);
        Assert.Equal(TimeSpan.FromTicks(positionTicks), position);
        Assert.Equal(frame, index);
    }

    /// <summary>A movie that states no rate has no duration and shows its first frame.</summary>
    [Fact]
    public void SelectPosterWithoutARateShowsTheFirstFrame()
    {
        Assert.Equal(((TimeSpan?)null, TimeSpan.Zero, 0), AssetVideoPosterSource.SelectPoster(10, 0));
    }

    /// <summary>A duration that would overflow a TimeSpan is unknown rather than wrapped into a wrong frame.</summary>
    [Fact]
    public void SelectPosterWhoseDurationOverflowsHasNoDuration()
    {
        var (duration, position, frame) = AssetVideoPosterSource.SelectPoster(int.MaxValue, long.MaxValue / 2);

        Assert.Null(duration);
        Assert.Equal(TimeSpan.Zero, position);
        Assert.Equal(0, frame);
    }

    /// <summary>A movie with no frame has no poster, and a negative frame time is a caller error.</summary>
    [Fact]
    public void SelectPosterRejectsAnEmptyClipAndNegativeTicks()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetVideoPosterSource.SelectPoster(0, 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetVideoPosterSource.SelectPoster(5, -1));
    }

    /// <summary>Seconds per frame round to the nearest tick; a missing, invalid or unrepresentable rate is zero.</summary>
    [Theory]
    [InlineData(0.1, 1_000_000L)]
    [InlineData(1.0 / 15.0, 666_667L)]
    [InlineData(0.0, 0L)]
    [InlineData(-1.0, 0L)]
    [InlineData(double.NaN, 0L)]
    [InlineData(double.PositiveInfinity, 0L)]
    [InlineData(1e300, 0L)]
    [InlineData(1e-9, 1L)]
    public void TicksPerFrameRoundsToWholeTicks(double secondsPerFrame, long expected)
    {
        Assert.Equal(expected, AssetVideoPosterSource.TicksPerFrame(secondsPerFrame));
    }

    /// <summary>Captions round up to a tenth of a second, so even a one-tick clip never reads as zero.</summary>
    [Theory]
    [InlineData(0L, 0L)]
    [InlineData(1L, 1_000_000L)]
    [InlineData(5L, 1_000_000L)]
    [InlineData(10_000_000L, 10_000_000L)]
    [InlineData(10_650_000L, 11_000_000L)]
    [InlineData(102_600_000L, 103_000_000L)]
    public void CaptionDurationRoundsUpToATenth(long ticks, long expected)
    {
        Assert.Equal(TimeSpan.FromTicks(expected), AssetVideoPosterSource.CaptionDuration(TimeSpan.FromTicks(ticks)));
    }

    /// <summary>
    ///     A 40-frame FLC at 10 ms runs 400 ms, so its poster sits at 40 ms, in frame 4. The poster equals frame
    ///     4's independently known color, and it equals what the native FLC player returns after seeking to the
    ///     poster position, timestamp included.
    /// </summary>
    [Fact]
    public async Task FlcPosterIsTheNativePlayersFrameAtThePosterPosition()
    {
        var bytes = VideoPosterFixtures.Flic(40, 10);
        var movie = AssetVideoPosterSource.TryOpen(bytes, "MOVIE.FLC", TestContext.Current.CancellationToken);

        Assert.NotNull(movie);
        Assert.Equal((2, 1, 40), (movie.Width, movie.Height, movie.FrameCount));
        Assert.Equal(TimeSpan.FromTicks(4_000_000), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(400_000), movie.PosterPosition);
        Assert.Equal(4, movie.PosterFrame);
        Assert.Equal(new MediaFileMetadata(TimeSpan.FromTicks(4_000_000), 0, 1, 2, 1), movie.Metadata);
        Assert.Equal(new AssetImageInfo(2, 1, 40), movie.ImageInfo);

        var poster = movie.TryDecodePoster(TestContext.Current.CancellationToken);
        Assert.True(poster.HasValue);
        Assert.Equal((2, 1), (poster.Value.Width, poster.Value.Height));
        Assert.Equal(VideoPosterFixtures.SolidRgba(4, 2), poster.Value.Rgba);

        await using var player = new FlicDecodedMediaDecoder(bytes, "MOVIE.FLC", "movie:video:0",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(movie.Duration, player.Description.Duration);
        await player.SeekAsync(new DecodedMediaSeekRequest(movie.PosterPosition, player.Selection),
            TestContext.Current.CancellationToken);
        var shown = Assert.IsType<VideoFrame>(await player.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.FromTicks(400_000), shown.Timestamp);
        Assert.Equal(shown.Image.Pixels.ToArray(), poster.Value.Rgba);
    }

    /// <summary>The same poster equals the legacy clip's frame, the route a strict FLC decline plays through.</summary>
    [Fact]
    public void FlcPosterEqualsTheLegacyClipsFrame()
    {
        var bytes = VideoPosterFixtures.Flic(40, 10);
        var movie = AssetVideoPosterSource.TryOpen(bytes, "MOVIE.CEL", TestContext.Current.CancellationToken);
        var clip = ClassicVideoClip.TryOpenBytes(bytes, "MOVIE.CEL");

        Assert.NotNull(movie);
        Assert.NotNull(clip);
        Assert.Equal(clip.GetFrame(movie.PosterFrame).Pixels, Assert.NotNull(movie.TryDecodePoster(TestContext.Current.CancellationToken)).Rgba);
    }

    /// <summary>
    ///     A one-frame clip is the shortest real movie: its poster position is a tenth of its only frame, and the
    ///     poster is that frame.
    /// </summary>
    [Fact]
    public void OneFrameFlcPostersItsOnlyFrame()
    {
        var movie = AssetVideoPosterSource.TryOpen(VideoPosterFixtures.Flic(1, 100), "ONE.FLC",
            TestContext.Current.CancellationToken);

        Assert.NotNull(movie);
        Assert.Equal(1, movie.FrameCount);
        Assert.Equal(TimeSpan.FromTicks(1_000_000), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(100_000), movie.PosterPosition);
        Assert.Equal(0, movie.PosterFrame);
        Assert.Equal(VideoPosterFixtures.SolidRgba(0, 2), Assert.NotNull(movie.TryDecodePoster(TestContext.Current.CancellationToken)).Rgba);
    }

    /// <summary>An FLC whose header states no delay has no duration, and its poster is its first frame.</summary>
    [Fact]
    public void FlcWithoutADelayPostersItsFirstFrameWithNoDuration()
    {
        var movie = AssetVideoPosterSource.TryOpen(VideoPosterFixtures.Flic(12, 0), "NORATE.FLC",
            TestContext.Current.CancellationToken);

        Assert.NotNull(movie);
        Assert.Null(movie.Duration);
        Assert.Null(movie.Metadata.Duration);
        Assert.Equal(0, movie.PosterFrame);
        Assert.Equal(VideoPosterFixtures.SolidRgba(0, 2), Assert.NotNull(movie.TryDecodePoster(TestContext.Current.CancellationToken)).Rgba);
    }

    /// <summary>
    ///     A 20-frame VID at the header's 4 ms runs 80 ms, so the poster sits at 8 ms, in frame 2, whose first
    ///     pixel the incremental block set to index 8 over a canvas of 7s. The fixture palette maps index i to
    ///     the 6-bit grey i/4, so frames 1, 2 and 3 show greys 1, 2 and 3 there and differ. The poster equals
    ///     the legacy clip's frame 2 (which decodes every frame at open), and the interleaved audio counts as
    ///     one track.
    /// </summary>
    [Fact]
    public void VidPosterIsTheLegacyClipsFrameAtThePosterPosition()
    {
        var blocks = new List<byte[]> { DaggerfallVidFileTests.AudioStart(1, 2, 3), DaggerfallVidFileTests.FullFrame(4, 0x88, 0x07) };
        for (var index = 1; index < 20; index++)
        {
            blocks.Add(DaggerfallVidFileTests.IncrementalFrame(4, 0x01, (byte)(index * 4), 0x00));
        }
        blocks.Add(DaggerfallVidFileTests.EndOfFile);
        var bytes = DaggerfallVidFileTests.Movie(20, 4, 2, [.. blocks]);

        var movie = AssetVideoPosterSource.TryOpen(bytes, "ANIM9999.VID", TestContext.Current.CancellationToken);
        var clip = ClassicVideoClip.TryOpenBytes(bytes, "ANIM9999.VID");

        Assert.NotNull(movie);
        Assert.NotNull(clip);
        Assert.Equal((4, 2, 20), (movie.Width, movie.Height, movie.FrameCount));
        Assert.Equal(40_000, movie.FrameTicks);
        Assert.Equal(TimeSpan.FromTicks(800_000), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(80_000), movie.PosterPosition);
        Assert.Equal(2, movie.PosterFrame);
        Assert.Equal(1, movie.AudioTrackCount);
        var poster = movie.TryDecodePoster(TestContext.Current.CancellationToken);
        Assert.True(poster.HasValue);
        Assert.Equal(clip.GetFrame(2).Pixels, poster.Value.Rgba);
        Assert.NotEqual(clip.GetFrame(1).Pixels, poster.Value.Rgba);
        Assert.NotEqual(clip.GetFrame(3).Pixels, poster.Value.Rgba);
    }

    /// <summary>Bytes no decoder accepts, under every movie extension, open nothing rather than throwing.</summary>
    [Theory]
    [InlineData("junk.flc")]
    [InlineData("junk.cel")]
    [InlineData("junk.vid")]
    [InlineData("junk.bik")]
    [InlineData("junk.mve")]
    [InlineData("junk.smk")]
    public void UnrecognizedBytesOpenNothing(string name)
    {
        var garbage = new byte[256];
        for (var index = 0; index < garbage.Length; index++)
        {
            garbage[index] = unchecked((byte)(index * 37 + 11));
        }

        Assert.Null(AssetVideoPosterSource.TryOpen(garbage, name, TestContext.Current.CancellationToken));
    }

    /// <summary>Empty bytes, and a valid movie under a name that is not a movie, open nothing.</summary>
    [Fact]
    public void EmptyBytesAndNonMovieNamesOpenNothing()
    {
        Assert.Null(AssetVideoPosterSource.TryOpen([], "EMPTY.FLC", TestContext.Current.CancellationToken));
        Assert.Null(AssetVideoPosterSource.TryOpen(VideoPosterFixtures.Flic(4, 10), "MOVIE.TXT",
            TestContext.Current.CancellationToken));
    }

    /// <summary>A canceled token surfaces as cancellation, never as a movie that would not open.</summary>
    [Fact]
    public void PreCanceledOpenThrows()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            AssetVideoPosterSource.TryOpen(VideoPosterFixtures.Flic(4, 10), "MOVIE.FLC", canceled.Token));
    }
}
