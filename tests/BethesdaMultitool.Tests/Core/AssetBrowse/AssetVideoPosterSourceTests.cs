using System.Buffers.Binary;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Xngine.Flic;
using BethesdaMultitool.Tests.Core.Formats.Bink;
using BethesdaMultitool.Tests.Core.Formats.Daggerfall;
using BethesdaMultitool.Tests.Core.Formats.Interplay;
using BethesdaMultitool.Tests.Core.Formats.Smacker;
using Slfx77.Multitool.Core.Media;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     Pins the gallery poster to the player's own decoder: Shared's rule (one tenth of the decoder's duration, at most
///     one second) and the frame the decoder returns there. Each format whose timing the retired poster code read
///     differently carries a control: the frame that reading chose is a different picture.
/// </summary>
public sealed class AssetVideoPosterSourceTests
{
    /// <summary>
    ///     Expected ticks are worked by hand from the header's whole-millisecond delay: KING.FLC's shape (90 frames of
    ///     114 ms) runs 10.26 s, so the poster caps at one second, inside frame 8 (912 ms); MAGE.CEL's (15 of 71 ms)
    ///     runs 1.065 s, so it sits at 106.5 ms, inside frame 1; 127 frames of 1 ms put it at 12.7 ms, in frame 12. Each
    ///     fixture frame k is a solid fill of palette index k, so the pixels name the frame.
    /// </summary>
    /// <param name="frames">Display frames.</param>
    /// <param name="milliseconds">The header delay.</param>
    /// <param name="durationTicks">The expected duration.</param>
    /// <param name="positionTicks">The expected poster position.</param>
    /// <param name="frame">The frame on screen there.</param>
    [Theory]
    [InlineData(90, 114u, 102_600_000L, 10_000_000L, 8)]
    [InlineData(15, 71u, 10_650_000L, 1_065_000L, 1)]
    [InlineData(40, 10u, 4_000_000L, 400_000L, 4)]
    [InlineData(1, 100u, 1_000_000L, 100_000L, 0)]
    [InlineData(127, 1u, 1_270_000L, 127_000L, 12)]
    public void FlcPosterFollowsTheSharedRuleOnTheNativeClock(int frames, uint milliseconds, long durationTicks,
        long positionTicks, int frame)
    {
        using var movie = Open(VideoPosterFixtures.Flic(frames, milliseconds), "MOVIE.FLC");

        Assert.Equal(TimeSpan.FromTicks(durationTicks), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(positionTicks), movie.PosterPosition);
        Assert.Equal(frames, movie.FrameCount);
        Assert.Equal(VideoPosterFixtures.SolidRgba(frame, 2), Poster(movie));
    }

    /// <summary>
    ///     A 40-frame FLC at 10 ms runs 400 ms, so its poster sits at 40 ms, in frame 4. The poster equals frame 4's
    ///     independently known color, and it equals what the FLC player returns after seeking to the poster position,
    ///     timestamp included.
    /// </summary>
    [Fact]
    public async Task FlcPosterIsTheNativePlayersFrameAtThePosterPosition()
    {
        var bytes = VideoPosterFixtures.Flic(40, 10);
        using var movie = Open(bytes, "MOVIE.FLC");

        Assert.Equal((2, 1, 40), (movie.Width, movie.Height, movie.FrameCount));
        Assert.Equal(new MediaFileMetadata(TimeSpan.FromTicks(4_000_000), 0, 1, 2, 1), movie.Metadata);
        Assert.Equal(new AssetImageInfo(2, 1, 40), movie.ImageInfo);
        var poster = Poster(movie);
        Assert.Equal(VideoPosterFixtures.SolidRgba(4, 2), poster);

        await using var player = new FlicDecodedMediaDecoder(bytes, "MOVIE.FLC", "movie:video:0",
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(movie.Duration, player.Description.Duration);
        await player.SeekAsync(new DecodedMediaSeekRequest(movie.PosterPosition, player.Selection),
            TestContext.Current.CancellationToken);
        var shown = Assert.IsType<VideoFrame>(await player.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.FromTicks(400_000), shown.Timestamp);
        Assert.Equal(shown.Image.Pixels.ToArray(), poster);
    }

    /// <summary>A one-frame clip is the shortest real movie: its poster sits a tenth into its only frame and shows it.</summary>
    [Fact]
    public void OneFrameFlcPostersItsOnlyFrame()
    {
        using var movie = Open(VideoPosterFixtures.Flic(1, 100), "ONE.FLC");

        Assert.Equal(1, movie.FrameCount);
        Assert.Equal(TimeSpan.FromTicks(1_000_000), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(100_000), movie.PosterPosition);
        Assert.Equal(VideoPosterFixtures.SolidRgba(0, 2), Poster(movie));
    }

    /// <summary>
    ///     An FLC whose header states no delay is outside the player's strict profile, so the poster declines it with the
    ///     player's own reason rather than drawing a frame the player would not show. The same movie at 10 ms opens.
    /// </summary>
    [Fact]
    public void FlcWithoutADelayIsDeclinedWithTheDecodersReason()
    {
        var declined = AssetVideoPosterSource.TryOpen(VideoPosterFixtures.Flic(12, 0), "NORATE.FLC",
            TestContext.Current.CancellationToken, out var reason);

        Assert.Null(declined);
        Assert.Contains("no positive FLC millisecond delay", reason, StringComparison.Ordinal);
        using var control = Open(VideoPosterFixtures.Flic(12, 10), "RATE.FLC");
        Assert.Equal(12, control.FrameCount);
    }

    /// <summary>
    ///     A Daggerfall VID's poster sits on the player's clock: every frame shows (header delay 4 + frame delay 11) x 185
    ///     = 2,775 samples at 11,025 Hz, so 50 frames run 138,750 samples (12.585 s), the poster caps at one second and
    ///     frame 3 (samples 8,325 to 11,100) is on screen there. Each frame k after the first paints its first pixel with
    ///     palette index 4k, the 6-bit gray k, so frame 3 shows red 12. The control is the retired reading: the header
    ///     delay as 4 ms put 50 frames at 200 ms and the poster at 20 ms, in frame 5, which shows red 20.
    /// </summary>
    [Fact]
    public async Task VidPosterSitsOnTheDelayClockNotTheMillisecondReading()
    {
        var bytes = Vid(50, frameDelay: 11);
        using var movie = Open(bytes, "ANIM9999.VID");

        Assert.Equal((4, 2, 50), (movie.Width, movie.Height, movie.FrameCount));
        Assert.Equal(TimeSpan.FromTicks(138_750L * TimeSpan.TicksPerSecond / 11_025), movie.Duration);
        Assert.Equal(TimeSpan.FromSeconds(1), movie.PosterPosition);
        Assert.Equal(1, movie.AudioTrackCount);
        var poster = Poster(movie);
        Assert.Equal(12, poster[0]);
        Assert.Equal(4, poster[4]);
        Assert.Equal(await FrameAsync(bytes, "ANIM9999.VID", 3), poster);

        var retiredPosition = Math.Min(50 * 4 * TimeSpan.TicksPerMillisecond / 10, TimeSpan.TicksPerSecond);
        var retiredFrame = (int)(retiredPosition / (4 * TimeSpan.TicksPerMillisecond));
        Assert.Equal(5, retiredFrame);
        var retired = await FrameAsync(bytes, "ANIM9999.VID", retiredFrame);
        Assert.Equal(20, retired[0]);
        Assert.NotEqual(retired, poster);
    }

    /// <summary>
    ///     An Interplay MVE's duration counts the soundtrack that outlasts its last tick, as the player's does. Three
    ///     35 ms ticks end at 105 ms while 400 samples of 1,000 Hz audio end at 400 ms, so the poster sits at 40 ms, in
    ///     tick 1. The control is the retired reading, which timed the video alone: 105 ms put the poster at 10.5 ms, in
    ///     tick 0, a different picture.
    /// </summary>
    [Fact]
    public async Task MvePosterCountsTheSoundtrackThatOutlastsTheLastTick()
    {
        var bytes = InterplayMveMediaFixture.Standard(timerRate: 350);
        using var movie = Open(bytes, "MOVIE.MVE");

        Assert.Equal(3, movie.FrameCount);
        Assert.Equal(TimeSpan.FromTicks(4_000_000), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(400_000), movie.PosterPosition);
        var poster = Poster(movie);
        Assert.Equal(await FrameAsync(bytes, "MOVIE.MVE", 1), poster);
        Assert.NotEqual(await FrameAsync(bytes, "MOVIE.MVE", 0), poster);
    }

    /// <summary>
    ///     A Bink movie's poster frame comes from the exact rational clock. At 15 frames per second, 160 frames run
    ///     10.67 s, the poster caps at one second, and frame 15 starts exactly there. The control is the retired reading,
    ///     which rounded a frame to 666,667 ticks and so chose frame 14 (Van Buren's BISlogo.mve moved the same way).
    ///     Frame 15 alone is luma 0x50 (gray 74); every other frame is luma 128 (gray 130).
    /// </summary>
    [Fact]
    public async Task BinkPosterUsesTheExactRationalClock()
    {
        var lumas = Enumerable.Range(0, 160).Select(frame => frame == 15 ? (byte)0x50 : (byte)128).ToArray();
        var bytes = BinkMediaFixture.Create(lumas, dividend: 15, divisor: 1);
        using var movie = Open(bytes, "LOGO.BIK");

        Assert.Equal(TimeSpan.FromTicks(106_666_666), movie.Duration);
        Assert.Equal(TimeSpan.FromSeconds(1), movie.PosterPosition);
        var poster = Poster(movie);
        Assert.Equal(74, poster[0]);
        var retiredTick = (long)Math.Round(TimeSpan.TicksPerSecond / 15.0, MidpointRounding.AwayFromZero);
        Assert.Equal(14, (int)(TimeSpan.TicksPerSecond / retiredTick));
        Assert.Equal(130, (await FrameAsync(bytes, "LOGO.BIK", 14))[0]);
    }

    /// <summary>The real strict Bink adapter advances a black default to the first useful frame on its exact clock.</summary>
    [Fact]
    public async Task BinkBlackDefaultAdvancesAndRecordsTheActualSelectedTimestamp()
    {
        var lumas = Enumerable.Range(0, 160).Select(index => index < 18 ? (byte)16 : (byte)128).ToArray();
        var bytes = BinkMediaFixture.Create(lumas, dividend: 15, divisor: 1);
        using var movie = Open(bytes, "FADE.BIK");

        Assert.Null(movie.SelectedFrameTimestamp);
        var poster = Poster(movie);

        Assert.Equal(TimeSpan.FromSeconds(1), movie.PosterPosition);
        Assert.Equal(TimeSpan.FromMilliseconds(1200), movie.SelectedFrameTimestamp);
        Assert.Equal(await FrameAsync(bytes, "FADE.BIK", 18), poster);
        Assert.Equal(130, poster[0]);
    }

    /// <summary>Budget exhaustion of a real all-black movie returns the original frame and timestamp.</summary>
    [Fact]
    public void BinkAllBlackSearchKeepsTheOriginalFrame()
    {
        var bytes = BinkMediaFixture.Create(Enumerable.Repeat((byte)16, 160).ToArray(), dividend: 15, divisor: 1);
        using var movie = Open(bytes, "BLACK.BIK");

        var poster = Poster(movie);

        Assert.Equal(TimeSpan.FromSeconds(1), movie.SelectedFrameTimestamp);
        Assert.Equal(8 * 8 * 4, poster.Length);
        Assert.Equal(new byte[] { 0, 0, 0, 255 }, poster[..4]);
    }

    /// <summary>A corrupt successor is no poster even after the real decoder yielded a valid black fallback.</summary>
    [Fact]
    public void BinkDecodeFailureAfterDefaultDoesNotReturnFallback()
    {
        var bytes = BinkMediaFixture.Create(Enumerable.Repeat((byte)16, 160).ToArray(), dividend: 15, divisor: 1);
        // The existing Bink decoder regression uses this in-frame Y length: admission passes, then plane decoding fails.
        var offset = checked((int)(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x2C + 16 * 4)) & ~1u));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(offset), 8);
        using var movie = Open(bytes, "CORRUPT.BIK");

        Assert.Null(movie.TryDecodePoster(TestContext.Current.CancellationToken));
        Assert.Null(movie.SelectedFrameTimestamp);
        Assert.Equal(160, movie.FrameCount);
    }

    /// <summary>A later canceled attempt cannot leave a successful timestamp from an earlier call.</summary>
    [Fact]
    public async Task CanceledDecodeClearsTheEarlierSelectedTimestamp()
    {
        using var movie = Open(VideoPosterFixtures.Flic(40, 10), "MOVIE.FLC");
        Assert.NotEmpty(Poster(movie));
        Assert.NotNull(movie.SelectedFrameTimestamp);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        await canceled.CancelAsync();

        Assert.Throws<OperationCanceledException>(() => movie.TryDecodePoster(canceled.Token));
        Assert.Null(movie.SelectedFrameTimestamp);
    }

    /// <summary>A Smacker poster is the Smacker player's frame at the poster position, described as the player describes it.</summary>
    [Fact]
    public async Task SmackerPosterIsThePlayersFrame()
    {
        byte[] orange = [63, 16, 0];
        var bytes = SmackerMediaFixture.Create([new SmackerFixtureFrame(orange, null), new SmackerFixtureFrame(null, null)], 0);
        using var movie = Open(bytes, "SCENE.SMK");

        Assert.Equal(2, movie.FrameCount);
        Assert.Equal(TimeSpan.FromTicks(2_000_000), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(200_000), movie.PosterPosition);
        Assert.Equal(await FrameAsync(bytes, "SCENE.SMK", 0), Poster(movie));
    }

    /// <summary>
    ///     A position past the last frame has no poster, as Shared's decoded-media poster reader has none there: three
    ///     10 ms ticks end at 30 ms, the 400 ms soundtrack puts the poster at 40 ms. The movie is still described.
    /// </summary>
    [Fact]
    public void PosterPastTheLastFrameIsDescribedButNotDrawn()
    {
        using var movie = Open(InterplayMveMediaFixture.Standard(timerRate: 100), "SHORT.MVE");

        Assert.Equal(TimeSpan.FromTicks(4_000_000), movie.Duration);
        Assert.Equal(TimeSpan.FromTicks(400_000), movie.PosterPosition);
        Assert.Equal(3, movie.FrameCount);
        Assert.Null(movie.TryDecodePoster(TestContext.Current.CancellationToken));
    }

    /// <summary>A retired poster source decodes nothing more.</summary>
    [Fact]
    public void DisposedPosterSourceRefusesToDecode()
    {
        var movie = Open(VideoPosterFixtures.Flic(4, 10), "MOVIE.FLC");
        movie.Dispose();

        Assert.Throws<ObjectDisposedException>(() => movie.TryDecodePoster(TestContext.Current.CancellationToken));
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

    /// <summary>Bytes no decoder accepts, under every movie extension, open nothing and state no decline.</summary>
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

        Assert.Null(AssetVideoPosterSource.TryOpen(garbage, name, TestContext.Current.CancellationToken, out var reason));
        Assert.Null(reason);
    }

    /// <summary>Empty bytes, and a valid movie under a name that is not a movie, open nothing and state no decline.</summary>
    [Fact]
    public void EmptyBytesAndNonMovieNamesOpenNothing()
    {
        Assert.Null(AssetVideoPosterSource.TryOpen([], "EMPTY.FLC", TestContext.Current.CancellationToken, out var empty));
        Assert.Null(empty);
        Assert.Null(AssetVideoPosterSource.TryOpen(VideoPosterFixtures.Flic(4, 10), "MOVIE.TXT",
            TestContext.Current.CancellationToken, out var text));
        Assert.Null(text);
    }

    /// <summary>A canceled token surfaces as cancellation, never as a movie that would not open.</summary>
    [Fact]
    public void PreCanceledOpenThrows()
    {
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            AssetVideoPosterSource.TryOpen(VideoPosterFixtures.Flic(4, 10), "MOVIE.FLC", canceled.Token, out _));
    }

    /// <summary>Opens a movie that must open, with no decline.</summary>
    private static AssetVideoPosterSource Open(byte[] bytes, string name)
    {
        var movie = AssetVideoPosterSource.TryOpen(bytes, name, TestContext.Current.CancellationToken, out var reason);
        Assert.Null(reason);
        Assert.NotNull(movie);
        return movie;
    }

    /// <summary>Decodes the poster, which must decode, and returns its pixels.</summary>
    private static byte[] Poster(AssetVideoPosterSource movie)
    {
        var poster = movie.TryDecodePoster(TestContext.Current.CancellationToken);
        Assert.True(poster.HasValue, "The poster frame did not decode.");
        return poster.Value.Rgba;
    }

    /// <summary>Reads frame <paramref name="frame" /> from a separately opened player decoder, from the origin.</summary>
    private static async Task<byte[]> FrameAsync(byte[] bytes, string name, int frame)
    {
        await using var decoder = ClassicDecodedMediaDecoders.Open(bytes, name, "reference", null,
            TestContext.Current.CancellationToken);
        for (var index = 0; index < frame; index++)
        {
            Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        }

        var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        return read.Image.Pixels.ToArray();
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
}
