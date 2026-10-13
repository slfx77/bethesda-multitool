using BethesdaMultitool.Core.Formats.Daggerfall;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Tests.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Playback;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Daggerfall;

/// <summary>
///     Checks the Daggerfall VID adapter on hand-built movies: (header + frame delay) x 185 samples per frame on the
///     11,025 Hz audio clock, audio blocks placed on the frames they precede with silence across a segment gap, frames
///     through the promoted palette, indexed seeks, audio that does not fit described as unsupported, and declines.
/// </summary>
public sealed class DaggerfallVidDecodedMediaDecoderTests
{
    private const string Occurrence = "synthetic:vid";

    // The builder's palette maps index i to the 6-bit gray i / 4: index 200 promotes 50 to 203, index 128 promotes 32 to 130.
    private static readonly byte[] Light = [203, 203, 203, 255];
    private static readonly byte[] Mid = [130, 130, 130, 255];

    // Frame starts floor(S x 10^7 / 11,025) for S = 0, 740, 1,850, 2,590 and the end 3,330.
    private static readonly long[] Starts = [0, 671_201, 1_678_004, 2_349_206, 3_020_408];

    /// <summary>The frames, their palette and their exact sample-clock times, with the frame delays honored.</summary>
    [Fact]
    public async Task FramesShowOnTheAudioClockThroughThePromotedPalette()
    {
        await using var decoder = Open(Movie());
        byte[][] expected = [Pixels(Light, Light), Pixels(Mid, Light), Pixels(Mid, Light), Pixels(Mid, Light)];

        for (var frame = 0; frame < expected.Length; frame++)
        {
            var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
            Assert.Equal(expected[frame], read.Image.Pixels.ToArray());
            Assert.Equal(Starts[frame], read.Timestamp.Ticks);
            Assert.Equal(Starts[frame + 1] - Starts[frame], read.Duration.Ticks);
        }

        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        var video = decoder.Description.Tracks[0];
        Assert.Equal("Daggerfall.VID", video.Codec);
        Assert.Equal(new DecodedVideoFormat(2, 1, 2, 1), video.Video);
        Assert.Equal(TimeSpan.FromTicks(3_020_408), decoder.Description.Duration);
        Assert.Equal(DecodedMediaSeekKind.Indexed, decoder.Description.SeekKind);
    }

    /// <summary>
    ///     Blocks sit on the first sample of the frame they precede: 740 of 0x90, the segment's short last block of 100
    ///     of 0x70, silence to frame 3, then the restarted segment's 740 of 0xB0.
    /// </summary>
    [Fact]
    public async Task AudioBlocksArePlacedOnTheirFramesWithSilenceAcrossTheGap()
    {
        await using var decoder = Open(Movie());
        Assert.Equal(new DecodedAudioFormat(11025, 1), decoder.Description.Tracks[1].Audio);
        var samples = new float[4096];

        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);

        Assert.Equal(3_330, read.FrameCount);
        Assert.All(samples[..740], sample => Assert.Equal(0.125f, sample));
        Assert.All(samples[740..840], sample => Assert.Equal(-0.125f, sample));
        Assert.All(samples[840..2_590], sample => Assert.Equal(0f, sample));
        Assert.All(samples[2_590..3_330], sample => Assert.Equal(0.375f, sample));
    }

    /// <summary>A seek lands on the frame's start and the audio on that frame's own first sample, not one before it.</summary>
    [Fact]
    public async Task SeeksPutTheAudioOnTheFramesFirstSample()
    {
        await using var decoder = Open(Movie());

        var position = await decoder.SeekAsync(Request(decoder, 2_349_300), TestContext.Current.CancellationToken);
        Assert.Equal(2_349_206, position.Position.Ticks);
        var samples = new float[16];
        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);
        Assert.Equal(2_590, read.StartFrame);
        Assert.Equal(2_349_206, read.Timestamp.Ticks);
        Assert.All(samples, sample => Assert.Equal(0.375f, sample));

        await decoder.SeekAsync(Request(decoder, 671_201), TestContext.Current.CancellationToken);
        Assert.Equal(Pixels(Mid, Light), await PixelsAsync(decoder));
        read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);
        Assert.Equal(740, read.StartFrame);
        Assert.All(samples, sample => Assert.Equal(-0.125f, sample));
    }

    /// <summary>Equal spans state the rate they imply: 11,025 / 740 reduces to 2205/148 frames per second.</summary>
    [Fact]
    public async Task EqualFrameDelaysStateTheirRate()
    {
        var bytes = DaggerfallVidFileTests.Movie(2, 2, 1,
            DaggerfallVidFileTests.FullFrame(0, 0x82, 200),
            DaggerfallVidFileTests.IncrementalFrame(0, 0x00),
            DaggerfallVidFileTests.EndOfFile);
        await using var decoder = Open(bytes);

        Assert.Equal((2205, 148), decoder.Description.Tracks[0].Video!.NominalFrameRate);
        Assert.Single(decoder.Description.Tracks);
        Assert.Null(decoder.Selection.AudioTrackId);
    }

    /// <summary>Audio longer than its frame, or after the last frame, is described as unsupported; the video still plays.</summary>
    /// <param name="variant">Where the audio does not fit.</param>
    [Theory]
    [InlineData("overflow")]
    [InlineData("after-last-frame")]
    public async Task AudioThatDoesNotFitTheClockIsUnsupported(string variant)
    {
        byte[] bytes = variant == "overflow"
            ? DaggerfallVidFileTests.Movie(1, 2, 1,
                DaggerfallVidFileTests.AudioStart(Filled(741, 0x90)),
                DaggerfallVidFileTests.FullFrame(0, 0x82, 200),
                DaggerfallVidFileTests.EndOfFile)
            : DaggerfallVidFileTests.Movie(1, 2, 1,
                DaggerfallVidFileTests.FullFrame(0, 0x82, 200),
                DaggerfallVidFileTests.AudioStart(Filled(10, 0x90)),
                DaggerfallVidFileTests.EndOfFile);
        await using var decoder = Open(bytes);

        var audio = decoder.Description.Tracks[1];
        Assert.False(audio.IsSupported);
        Assert.False(string.IsNullOrWhiteSpace(audio.UnsupportedReason));
        Assert.Null(decoder.Selection.AudioTrackId);
        Assert.Equal(Pixels(Light, Light), await PixelsAsync(decoder));
    }

    /// <summary>A missing end block, a declared count it does not decode, a zero-length frame and foreign bytes decline.</summary>
    /// <param name="variant">The defect.</param>
    /// <param name="notSupported">Whether the decline is NotSupported (else InvalidData).</param>
    [Theory]
    [InlineData("no-end", true)]
    [InlineData("declared-count", true)]
    [InlineData("zero-delay", true)]
    [InlineData("not-vid", false)]
    public void StrictProfileDeclinesBeforeTakingOwnership(string variant, bool notSupported)
    {
        var bytes = variant switch
        {
            "no-end" => DaggerfallVidFileTests.Movie(1, 2, 1, DaggerfallVidFileTests.FullFrame(0, 0x82, 200)),
            "declared-count" => DaggerfallVidFileTests.Movie(2, 2, 1, DaggerfallVidFileTests.FullFrame(0, 0x82, 200),
                DaggerfallVidFileTests.EndOfFile),
            _ => DaggerfallVidFileTests.Movie(1, 2, 1, DaggerfallVidFileTests.FullFrame(0, 0x82, 200),
                DaggerfallVidFileTests.EndOfFile)
        };
        if (variant == "zero-delay")
        {
            // The header delay word at +11; with the frame's own delay 0 the frame lasts no time at all.
            bytes[11] = 0;
            bytes[12] = 0;
        }
        else if (variant == "not-vid")
        {
            bytes[0] = (byte)'X';
        }

        var owner = new RetainedInputProbe();
        var failure = Assert.ThrowsAny<Exception>(() => new DaggerfallVidDecodedMediaDecoder(bytes, "bad.vid", Occurrence,
            retainedInput: owner, cancellationToken: TestContext.Current.CancellationToken));

        Assert.IsType(notSupported ? typeof(NotSupportedException) : typeof(InvalidDataException), failure);
        Assert.Equal(0, owner.Calls);
    }

    /// <summary>Shared's session copies a frame and an audio segment; disposal releases the retained input once.</summary>
    [Fact]
    public async Task SessionDeliversSamplesAndRetirementReleasesTheInputOnce()
    {
        var owner = new RetainedInputProbe();
        var session = new DecodedMediaSession(new DaggerfallVidDecodedMediaDecoder(Movie(), "movie.vid", Occurrence,
            retainedInput: owner, cancellationToken: TestContext.Current.CancellationToken));
        await using (var video = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(TestContext.Current.CancellationToken)))
        {
            Assert.Equal(Pixels(Light, Light), video.Image.Pixels.ToArray());
        }

        await using (var audio = Assert.IsType<DecodedAudioSample>(await session.ReadAudioAsync(800, TestContext.Current.CancellationToken)))
        {
            Assert.Equal(-0.125f, audio.Samples.Span[799]);
        }

        await session.DisposeAsync();
        Assert.Equal(1, owner.Calls);
    }

    /// <summary>
    ///     Four 2x1 frames under header delay 4: frame 0 full (index 200 twice, delay 0), frame 1 sets pixel 0 to index
    ///     128 (delay 2, so 6 units), frames 2 and 3 change nothing; audio-start 740 of 0x90 before frame 0, 100 of 0x70
    ///     before frame 1, none before frame 2, audio-start 740 of 0xB0 before frame 3.
    /// </summary>
    private static byte[] Movie() =>
        DaggerfallVidFileTests.Movie(4, 2, 1,
            DaggerfallVidFileTests.AudioStart(Filled(740, 0x90)),
            DaggerfallVidFileTests.FullFrame(0, 0x82, 200),
            DaggerfallVidFileTests.AudioMore(Filled(100, 0x70)),
            DaggerfallVidFileTests.IncrementalFrame(2, 0x01, 128, 0x00),
            DaggerfallVidFileTests.IncrementalFrame(0, 0x00),
            DaggerfallVidFileTests.AudioStart(Filled(740, 0xB0)),
            DaggerfallVidFileTests.IncrementalFrame(0, 0x00),
            DaggerfallVidFileTests.EndOfFile);

    /// <summary>Opens the adapter with the test's cancellation token.</summary>
    private static DaggerfallVidDecodedMediaDecoder Open(byte[] bytes) =>
        new(bytes, "movie.vid", Occurrence, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>A seek to a tick position with the decoder's own selection.</summary>
    private static DecodedMediaSeekRequest Request(DaggerfallVidDecodedMediaDecoder decoder, long ticks) =>
        new(TimeSpan.FromTicks(ticks), decoder.Selection);

    /// <summary>Reads the next frame's pixels, requiring a frame.</summary>
    private static async Task<byte[]> PixelsAsync(DaggerfallVidDecodedMediaDecoder decoder) =>
        Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken)).Image.Pixels.ToArray();

    /// <summary>A run of one byte value.</summary>
    private static byte[] Filled(int count, byte value)
    {
        var bytes = new byte[count];
        Array.Fill(bytes, value);
        return bytes;
    }

    /// <summary>A 2x1 frame from its two pixels.</summary>
    private static byte[] Pixels(byte[] left, byte[] right) => [.. left, .. right];
}
