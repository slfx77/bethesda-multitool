// ORIGINAL CLEAN-ROOM TESTS for the adapter over the ORIGINAL CLEAN-ROOM Interplay MVE decoder. NO FFmpeg- or
// libav-derived code or other third-party MVE implementation was consulted.

using BethesdaMultitool.Core.Formats.Interplay;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Tests.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Playback;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Interplay;

/// <summary>
///     Checks the Interplay MVE adapter against hand-built retail-shaped movies: display ticks with a repeat, the
///     timer's exact period, the audio from the origin including its preroll, seeks into the audio tail and backwards,
///     re-initialized audio described as unsupported, declines and ownership.
/// </summary>
public sealed class InterplayMveDecodedMediaDecoderTests
{
    private const string Occurrence = "synthetic:mve";
    private static readonly byte[] Red = [255, 0, 0, 255];
    private static readonly byte[] Green = [0, 255, 0, 255];
    private static readonly byte[] Blue = [0, 0, 130, 255];

    /// <summary>One video track per display tick at 10 fps and the supported raw audio track, both selected; audio sets the duration.</summary>
    [Fact]
    public async Task DescriptionStatesTicksTimerAndAudio()
    {
        await using var decoder = Open(InterplayMveMediaFixture.Standard());

        var description = decoder.Description;
        Assert.Equal(2, description.Tracks.Count);
        var video = description.Tracks[0];
        Assert.Equal("Interplay.MVE", video.Codec);
        Assert.Equal(new DecodedVideoFormat(16, 8, 16, 8, NominalFrameRate: (10, 1)), video.Video);
        var audio = description.Tracks[1];
        Assert.True(audio.IsSupported);
        Assert.Equal("Interplay.MVE.Audio", audio.Codec);
        Assert.Equal("pcm/8-bit", audio.Revision);
        Assert.Equal(new DecodedAudioFormat(1000, 1), audio.Audio);
        Assert.Equal(new DecodedMediaTrackSelection(Occurrence + "#video:0", Occurrence + "#audio:0"), decoder.Selection);
        Assert.Equal(TimeSpan.FromTicks(4_000_000), description.Duration);
        Assert.Equal(DecodedMediaSeekKind.Replay, description.SeekKind);
    }

    /// <summary>Each tick shows the latest decode through the VGA-promoted palette; the third tick repeats the second.</summary>
    [Fact]
    public async Task TicksShowTheLatestDecodeAtExactTimes()
    {
        await using var decoder = Open(InterplayMveMediaFixture.Standard());
        byte[][] expected = [Frame(Red, Green), Frame(Blue, Red), Frame(Blue, Red)];

        for (var tick = 0; tick < expected.Length; tick++)
        {
            var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
            Assert.Equal(expected[tick], read.Image.Pixels.ToArray());
            Assert.Equal(tick * 1_000_000L, read.Timestamp.Ticks);
            Assert.Equal(1_000_000L, read.Duration.Ticks);
        }

        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The audio starts with the preroll at the origin and runs a tick past the last display.</summary>
    [Fact]
    public async Task AudioIncludesThePrerollFromTheOrigin()
    {
        await using var decoder = Open(InterplayMveMediaFixture.Standard());
        var samples = new float[512];

        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);

        Assert.Equal((0L, 400), (read.StartFrame, read.FrameCount));
        Assert.All(samples[..100], sample => Assert.Equal(0.5f, sample));
        Assert.All(samples[100..200], sample => Assert.Equal(-0.5f, sample));
        Assert.All(samples[200..300], sample => Assert.Equal(0f, sample));
        Assert.All(samples[300..400], sample => Assert.Equal(0.5f, sample));
    }

    /// <summary>A seek into the audio tail ends the video and keeps the position for the audio; backward seeks replay.</summary>
    [Fact]
    public async Task SeeksReachTheAudioTailAndReplayBackwards()
    {
        await using var decoder = Open(InterplayMveMediaFixture.Standard());
        for (var tick = 0; tick < 3; tick++)
        {
            await decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
        }

        var position = await decoder.SeekAsync(Request(decoder, 3_500_000), TestContext.Current.CancellationToken);
        Assert.Equal(3_500_000, position.Position.Ticks);
        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        var samples = new float[50];
        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);
        Assert.Equal(350, read.StartFrame);
        Assert.Equal(TimeSpan.FromMilliseconds(350), read.Timestamp);
        Assert.All(samples, sample => Assert.Equal(0.5f, sample));

        await decoder.SeekAsync(Request(decoder, 1_200_000), TestContext.Current.CancellationToken);
        Assert.Equal(Frame(Blue, Red), await PixelsAsync(decoder));
        await decoder.SeekAsync(Request(decoder, 0), TestContext.Current.CancellationToken);
        Assert.Equal(Frame(Red, Green), await PixelsAsync(decoder));
    }

    /// <summary>A second audio initialization leaves the track described with its reason and the video playing alone.</summary>
    [Fact]
    public async Task ReinitializedAudioIsDescribedButNotPlayed()
    {
        await using var decoder = Open(InterplayMveMediaFixture.Standard(secondAudioInit: true));

        var audio = decoder.Description.Tracks[1];
        Assert.False(audio.IsSupported);
        Assert.Contains("initializes its audio 2 times", audio.UnsupportedReason, StringComparison.Ordinal);
        Assert.Null(decoder.Selection.AudioTrackId);
        Assert.Equal(TimeSpan.FromTicks(3_000_000), decoder.Description.Duration);
        Assert.Equal(Frame(Red, Green), await PixelsAsync(decoder));
    }

    /// <summary>A silent movie has one track and no audio to read; a repeated identical timer is accepted.</summary>
    [Fact]
    public async Task SilentMovieHasOnlyItsVideoTrack()
    {
        await using var decoder = Open(InterplayMveMediaFixture.Standard(secondTimerRate: 1000, audio: false));

        Assert.Single(decoder.Description.Tracks);
        Assert.Null(decoder.Selection.AudioTrackId);
        var read = await decoder.ReadAudioAsync(new float[4], TestContext.Current.CancellationToken);
        Assert.Equal(0, read.FrameCount);
    }

    /// <summary>Shared's session copies a frame and an audio segment.</summary>
    [Fact]
    public async Task SessionDeliversVideoAndAudioSamples()
    {
        await using var session = new DecodedMediaSession(Open(InterplayMveMediaFixture.Standard()));

        await using (var video = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(TestContext.Current.CancellationToken)))
        {
            Assert.Equal(Frame(Red, Green), video.Image.Pixels.ToArray());
        }

        await using var audio = Assert.IsType<DecodedAudioSample>(
            await session.ReadAudioAsync(150, TestContext.Current.CancellationToken));
        Assert.Equal(150, audio.FrameCount);
        Assert.Equal(-0.5f, audio.Samples.Span[149]);
    }

    /// <summary>A changed timer, a palette change before a repeat, no display, foreign bytes and the limits decline.</summary>
    /// <param name="variant">The defect.</param>
    /// <param name="notSupported">Whether the decline is NotSupported (else InvalidData).</param>
    [Theory]
    [InlineData("timer-change", true)]
    [InlineData("palette-before-repeat", true)]
    [InlineData("no-display", true)]
    [InlineData("not-mve", false)]
    [InlineData("canvas-limit", true)]
    public void StrictProfileDeclinesBeforeTakingOwnership(string variant, bool notSupported)
    {
        var bytes = variant switch
        {
            "timer-change" => InterplayMveMediaFixture.Standard(secondTimerRate: 2000),
            "palette-before-repeat" => InterplayMveMediaFixture.Standard(paletteBeforeRepeat: true),
            "no-display" => InterplayMveMediaFixture.Standard(displays: false),
            _ => InterplayMveMediaFixture.Standard()
        };
        if (variant == "not-mve")
        {
            bytes[0] = (byte)'X';
        }

        var limits = variant == "canvas-limit" ? new ClassicVideoDecodeLimits { MaximumCanvasPixels = 127 } : null;
        var owner = new RetainedInputProbe();
        var failure = Assert.ThrowsAny<Exception>(() => new InterplayMveDecodedMediaDecoder(bytes, "bad.mve", Occurrence,
            limits, owner, TestContext.Current.CancellationToken));

        Assert.IsType(notSupported ? typeof(NotSupportedException) : typeof(InvalidDataException), failure);
        Assert.Equal(0, owner.Calls);
    }

    /// <summary>A canceled construction keeps the input with the caller; disposal releases it once and rejects calls.</summary>
    [Fact]
    public async Task OwnershipTransfersOnlyOnSuccessAndRetiresOnce()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var owner = new RetainedInputProbe();
        var bytes = InterplayMveMediaFixture.Standard();
        Assert.Throws<OperationCanceledException>(() => new InterplayMveDecodedMediaDecoder(bytes, "a.mve", Occurrence,
            retainedInput: owner, cancellationToken: canceled.Token));
        Assert.Equal(0, owner.Calls);

        var decoder = new InterplayMveDecodedMediaDecoder(bytes, "a.mve", Occurrence, retainedInput: owner,
            cancellationToken: TestContext.Current.CancellationToken);
        var retirementRequest = decoder.DisposeAsync();
        var retirement = retirementRequest.AsTask();
        await retirement;
        var repeatedRequest = decoder.DisposeAsync();
        Assert.Same(retirement, repeatedRequest.AsTask());
        Assert.Equal(1, owner.Calls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            decoder.SeekAsync(Request(decoder, 0), TestContext.Current.CancellationToken).AsTask());
    }

    /// <summary>Opens the adapter with the test's cancellation token.</summary>
    private static InterplayMveDecodedMediaDecoder Open(byte[] bytes) =>
        new(bytes, "movie.mve", Occurrence, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>A seek to a tick position with the decoder's own selection.</summary>
    private static DecodedMediaSeekRequest Request(InterplayMveDecodedMediaDecoder decoder, long ticks) =>
        new(TimeSpan.FromTicks(ticks), decoder.Selection);

    /// <summary>Reads the next frame's pixels, requiring a frame.</summary>
    private static async Task<byte[]> PixelsAsync(InterplayMveDecodedMediaDecoder decoder) =>
        Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken)).Image.Pixels.ToArray();

    /// <summary>A 16x8 frame: the left 8x8 block one color, the right another.</summary>
    private static byte[] Frame(byte[] left, byte[] right)
    {
        var rgba = new byte[16 * 8 * 4];
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                (x < 8 ? left : right).AsSpan().CopyTo(rgba.AsSpan((y * 16 + x) * 4));
            }
        }

        return rgba;
    }
}
