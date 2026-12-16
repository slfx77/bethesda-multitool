// ORIGINAL CLEAN-ROOM TESTS for the adapter over the ORIGINAL CLEAN-ROOM Bink decoder. NO FFmpeg- or libav-derived code
// or other third-party Bink implementation was consulted.

using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Bink;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Core.Utils;
using BethesdaMultitool.Tests.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Playback;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Bink;

/// <summary>
///     Checks the Bink adapter against hand-built flat-color movies: the exact rational clock, the DLL-table grays,
///     the sound track and one this build does not decode, replaying seeks, cancellation, failure recovery and
///     ownership.
/// </summary>
public sealed class BinkDecodedMediaDecoderTests
{
    private const string Occurrence = "synthetic:bink";

    /// <summary>A track word with neither coding's bit.</summary>
    private const uint UnusedDescriptor = 0x6000AC44;

    private static readonly byte[] Lumas = [0x50, 128, 16];
    private static readonly byte[] Grays = [74, 130, 0];
    private static readonly int[] KeyFrames = [0, 2];
    private static readonly long[] Starts = [0, 333_666, 667_333];
    private static readonly long[] Lengths = [333_666, 333_667, 333_667];

    /// <summary>One video track at 30000/1001, and a sound track of a kind no game uses is not selected.</summary>
    [Fact]
    public async Task DescriptionStatesVideoTimingAndUnsupportedAudio()
    {
        await using var decoder = Open(BinkMediaFixture.Create(Lumas, keyFrames: KeyFrames, audioTracks: 1,
            descriptor: UnusedDescriptor));

        var description = decoder.Description;
        Assert.Equal(2, description.Tracks.Count);
        var video = description.Tracks[0];
        Assert.Equal(Occurrence + "#video:0", video.Id);
        Assert.Equal(DecodedMediaKind.Video, video.Kind);
        Assert.Equal("RAD.Bink", video.Codec);
        Assert.True(video.IsSupported);
        Assert.Equal("BIKi", video.Revision);
        Assert.Equal(new DecodedVideoFormat(8, 8, 8, 8, NominalFrameRate: (30000, 1001)), video.Video);
        var audio = description.Tracks[1];
        Assert.Equal(Occurrence + "#audio:0", audio.Id);
        Assert.Equal(DecodedMediaKind.Audio, audio.Kind);
        Assert.False(audio.IsSupported);
        Assert.Null(audio.Audio);
        Assert.Contains("44100 Hz", audio.UnsupportedReason, StringComparison.Ordinal);
        Assert.Contains("0x6000AC44", audio.UnsupportedReason, StringComparison.Ordinal);
        Assert.Equal(new DecodedMediaTrackSelection(video.Id, null), decoder.Selection);
        Assert.Equal(TimeSpan.Zero, description.TimelineOrigin);
        Assert.Equal(TimeSpan.FromTicks(1_001_000), description.Duration);
        Assert.Equal(DecodedMediaSeekKind.Replay, description.SeekKind);
    }

    /// <summary>
    ///     The sound plays with the pictures: of two tracks the first, its samples from the start and after a jump, and
    ///     then its end. Its packets hold zero bytes, which decode to silence.
    /// </summary>
    [Fact]
    public async Task SoundPlaysWithThePictures()
    {
        Assert.SkipWhen(FfmpegLocator.FfmpegPath is null, "FFmpeg is not installed.");
        var token = TestContext.Current.CancellationToken;
        var packet = new byte[4 + 356];
        BitConverter.GetBytes(7680).CopyTo(packet, 0);
        await using var decoder = Open(BinkMediaFixture.Create(Lumas, keyFrames: KeyFrames, audioTracks: 2,
            sounds: [[packet, packet, []], [[], [], []]]));

        var audio = decoder.Description.Tracks[1];
        Assert.True(audio.IsSupported, audio.UnsupportedReason);
        Assert.Equal(new DecodedAudioFormat(44100, 2), audio.Audio);
        Assert.Equal(new DecodedMediaTrackSelection(decoder.Description.Tracks[0].Id, audio.Id), decoder.Selection);
        Assert.Equal(3840, await SilentFramesAsync());
        // 80 ms lands on the third picture, at 66.73 ms, and the sound goes on from there: 2,943 sample frames in.
        await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.FromMilliseconds(80), decoder.Selection), token);
        Assert.Equal(3840 - 2943, await SilentFramesAsync());
        await decoder.SeekAsync(Request(decoder, 0), token);
        Assert.Equal(Flat(74), await PixelsAsync(decoder));

        async Task<int> SilentFramesAsync()
        {
            var total = 0;
            var buffer = new float[2000];
            while (true)
            {
                Array.Fill(buffer, 1f);
                var read = await decoder.ReadAudioAsync(buffer, token);
                if (read.FrameCount == 0)
                {
                    return total;
                }

                Assert.All(buffer[..(read.FrameCount * 2)], value => Assert.Equal(0f, value));
                total += read.FrameCount;
            }
        }
    }

    /// <summary>Each frame is its flat gray with opaque alpha at floor(k x 10,010,000,000 / 30,000) ticks; then the end.</summary>
    [Fact]
    public async Task FramesAreTheTableGraysAtExactTimestamps()
    {
        await using var decoder = Open(BinkMediaFixture.Create(Lumas, keyFrames: KeyFrames));

        for (var frame = 0; frame < Grays.Length; frame++)
        {
            var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
            Assert.Equal(Flat(Grays[frame]), read.Image.Pixels.ToArray());
            Assert.Equal(Starts[frame], read.Timestamp.Ticks);
            Assert.Equal(Lengths[frame], read.Duration.Ticks);
        }

        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        var audio = await decoder.ReadAudioAsync(new float[2], TestContext.Current.CancellationToken);
        Assert.Equal(0, audio.FrameCount);
    }

    /// <summary>Seeks floor to the frame on screen, replay backwards from the keyframe, and clamp past the end.</summary>
    [Fact]
    public async Task SeeksReplayToTheFrameOnScreen()
    {
        await using var decoder = Open(BinkMediaFixture.Create(Lumas, keyFrames: KeyFrames));
        await decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
        await decoder.ReadVideoAsync(TestContext.Current.CancellationToken);

        var position = await decoder.SeekAsync(Request(decoder, 667_340), TestContext.Current.CancellationToken);
        Assert.Equal(667_333, position.Position.Ticks);
        Assert.Equal(Flat(0), await PixelsAsync(decoder));

        position = await decoder.SeekAsync(Request(decoder, 333_700), TestContext.Current.CancellationToken);
        Assert.Equal(333_666, position.Position.Ticks);
        Assert.Equal(Flat(130), await PixelsAsync(decoder));

        position = await decoder.SeekAsync(Request(decoder, 0), TestContext.Current.CancellationToken);
        Assert.Equal(TimeSpan.Zero, position.Position);
        Assert.Equal(Flat(74), await PixelsAsync(decoder));

        position = await decoder.SeekAsync(new DecodedMediaSeekRequest(TimeSpan.MaxValue, decoder.Selection),
            TestContext.Current.CancellationToken);
        Assert.Equal(decoder.Description.Duration, position.Position);
        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>Shared's session copies the frames and refuses to select the unsupported audio track.</summary>
    [Fact]
    public async Task SessionPlaysTheVideoAndRefusesTheUnsupportedAudio()
    {
        await using var session = new DecodedMediaSession(
            Open(BinkMediaFixture.Create(Lumas, audioTracks: 1, descriptor: UnusedDescriptor)));

        await using (var sample = Assert.IsType<DecodedVideoSample>(
            await session.ReadVideoAsync(TestContext.Current.CancellationToken)))
        {
            Assert.Equal(Flat(74), sample.Image.Pixels.ToArray());
        }

        Assert.Null(await session.ReadAudioAsync(64, TestContext.Current.CancellationToken));
        var withAudio = new DecodedMediaTrackSelection(session.Selection.VideoTrackId, Occurrence + "#audio:0");
        await Assert.ThrowsAsync<ArgumentException>(() => session.SeekAsync(
            new DecodedMediaSeekRequest(TimeSpan.Zero, withAudio), TestContext.Current.CancellationToken).AsTask());
    }

    /// <summary>A plane that desyncs fails its read, refuses further reads until a seek, and the seek starts afresh.</summary>
    [Fact]
    public async Task DecodeFailureRequiresASeekThatDiscardsTheDecoderState()
    {
        var bytes = BinkMediaFixture.Create(Lumas, keyFrames: KeyFrames);
        // Frame 1's Y length still lands inside the frame, so admission passes; the plane itself ends elsewhere.
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(FrameStart(bytes, 1)), 8);
        await using var decoder = Open(bytes);

        Assert.Equal(Flat(74), await PixelsAsync(decoder));
        await Assert.ThrowsAsync<InvalidDataException>(() =>
        {
            var desynced = decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
            return desynced.AsTask();
        });
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
        {
            var refused = decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
            return refused.AsTask();
        });

        await decoder.SeekAsync(Request(decoder, 0), TestContext.Current.CancellationToken);
        Assert.Equal(Flat(74), await PixelsAsync(decoder));
    }

    /// <summary>Unrecognized bytes, unimplemented codings, a missing rate, a frame that does not tile and the limits decline.</summary>
    /// <param name="variant">The defect.</param>
    /// <param name="notSupported">Whether the decline is NotSupported (else InvalidData).</param>
    [Theory]
    [InlineData("not-bink", false)]
    [InlineData("bikf", true)]
    [InlineData("alpha", true)]
    [InlineData("no-rate", true)]
    [InlineData("y-length", false)]
    [InlineData("canvas-limit", true)]
    [InlineData("encoded-limit", true)]
    public void StrictProfileDeclinesBeforeTakingOwnership(string variant, bool notSupported)
    {
        var bytes = variant switch
        {
            "bikf" => BinkMediaFixture.Create(Lumas, magic: "BIKf"),
            "alpha" => BinkMediaFixture.Create(Lumas, flags: BinkFile.FlagAlphaPlane),
            "no-rate" => BinkMediaFixture.Create(Lumas, divisor: 0),
            _ => BinkMediaFixture.Create(Lumas)
        };
        if (variant == "not-bink")
        {
            bytes[0] = (byte)'X';
        }
        else if (variant == "y-length")
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(FrameStart(bytes, 0)), 0xFFFF);
        }

        var limits = variant switch
        {
            "canvas-limit" => new ClassicVideoDecodeLimits { MaximumCanvasPixels = 63 },
            "encoded-limit" => new ClassicVideoDecodeLimits { MaximumEncodedBytes = bytes.Length - 1 },
            _ => null
        };
        var owner = new RetainedInputProbe();
        var failure = Assert.ThrowsAny<Exception>(() => new BinkDecodedMediaDecoder(bytes, "bad.bik", Occurrence, limits,
            owner, TestContext.Current.CancellationToken));

        Assert.IsType(notSupported ? typeof(NotSupportedException) : typeof(InvalidDataException), failure);
        Assert.Equal(0, owner.Calls);
    }

    /// <summary>A canceled construction leaves the input with the caller; canceled calls consume nothing.</summary>
    [Fact]
    public async Task CancellationNeitherTransfersOwnershipNorConsumesFrames()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var owner = new RetainedInputProbe();
        var bytes = BinkMediaFixture.Create(Lumas);
        Assert.Throws<OperationCanceledException>(() => new BinkDecodedMediaDecoder(bytes, "a.bik", Occurrence,
            retainedInput: owner, cancellationToken: canceled.Token));
        Assert.Equal(0, owner.Calls);

        await using var decoder = new BinkDecodedMediaDecoder(bytes, "a.bik", Occurrence, retainedInput: owner,
            cancellationToken: TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
        {
            var canceledRead = decoder.ReadVideoAsync(canceled.Token);
            return canceledRead.AsTask();
        });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            decoder.SeekAsync(Request(decoder, 667_333), canceled.Token).AsTask());
        var first = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(TimeSpan.Zero, first.Timestamp);
    }

    /// <summary>Retirement rejects calls, releases the input once after the decoder state, and keeps a failure without retrying.</summary>
    [Fact]
    public async Task RetirementReleasesTheInputOnceAndKeepsItsFailure()
    {
        var failure = new IOException("synthetic input retirement failure");
        var owner = new RetainedInputProbe(Task.FromException(failure));
        var decoder = new BinkDecodedMediaDecoder(BinkMediaFixture.Create(Lumas), "a.bik", Occurrence,
            retainedInput: owner, cancellationToken: TestContext.Current.CancellationToken);

        var retirementRequest = decoder.DisposeAsync();
        var retirement = retirementRequest.AsTask();
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => retirement));
        var repeatedRequest = decoder.DisposeAsync();
        Assert.Same(retirement, repeatedRequest.AsTask());
        Assert.Equal(1, owner.Calls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            decoder.ReadVideoAsync(TestContext.Current.CancellationToken).AsTask());
    }

    /// <summary>Opens the adapter with the test's cancellation token.</summary>
    private static BinkDecodedMediaDecoder Open(byte[] bytes) =>
        new(bytes, "movie.bik", Occurrence, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>A seek to a tick position with the decoder's own selection.</summary>
    private static DecodedMediaSeekRequest Request(BinkDecodedMediaDecoder decoder, long ticks) =>
        new(TimeSpan.FromTicks(ticks), decoder.Selection);

    /// <summary>Reads the next frame's pixels, requiring a frame.</summary>
    private static async Task<byte[]> PixelsAsync(BinkDecodedMediaDecoder decoder) =>
        Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken)).Image.Pixels.ToArray();

    /// <summary>An 8x8 frame of one opaque gray.</summary>
    private static byte[] Flat(byte gray)
    {
        var rgba = new byte[8 * 8 * 4];
        for (var pixel = 0; pixel < 64; pixel++)
        {
            rgba[pixel * 4] = gray;
            rgba[pixel * 4 + 1] = gray;
            rgba[pixel * 4 + 2] = gray;
            rgba[pixel * 4 + 3] = 255;
        }

        return rgba;
    }

    /// <summary>The byte a frame's data starts at, from the offset table after the 0x2C header (no audio tracks).</summary>
    private static int FrameStart(byte[] bytes, int frame) =>
        (int)(BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(0x2C + frame * 4)) & ~1u);
}
