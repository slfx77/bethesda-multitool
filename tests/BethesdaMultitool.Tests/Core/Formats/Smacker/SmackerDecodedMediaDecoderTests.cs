// ORIGINAL CLEAN-ROOM TESTS for the adapter over the ORIGINAL CLEAN-ROOM Smacker decoder. NO FFmpeg- or libav-derived
// code or other third-party Smacker implementation was consulted.

using BethesdaMultitool.Core.Formats.Smacker;
using BethesdaMultitool.Core.Media.Video;
using BethesdaMultitool.Tests.Core.Media.Video;
using Slfx77.Multitool.Core.Media;
using Slfx77.Multitool.Media.Playback;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Smacker;

/// <summary>
///     Checks the Smacker adapter against hand-built one-block movies: the persistent palette, the header's exact clock,
///     the audio track from the origin through its chunks (raw, Huffman/DPCM, 16-bit stereo), replaying seeks with the
///     audio aligned, each player's presentation of the rows, unsupported layouts, declines and ownership.
/// </summary>
public sealed class SmackerDecodedMediaDecoderTests
{
    private const string Occurrence = "synthetic:smacker";

    // Entry 5 at 6-bit (63, 16, 0) and (0, 32, 48): the executable's ramp gives (0xFF, 0x41, 0x00) and (0x00, 0x82, 0xC3).
    private static readonly byte[] Orange = [63, 16, 0];
    private static readonly byte[] Teal = [0, 32, 48];
    private static readonly byte[] OrangeRgba = [0xFF, 0x41, 0x00, 0xFF];
    private static readonly byte[] TealRgba = [0x00, 0x82, 0xC3, 0xFF];

    /// <summary>Opaque black: what the odd lines would be if the expansion wrote literal black instead of index 0.</summary>
    private static readonly byte[] BlackRgba = [0x00, 0x00, 0x00, 0xFF];

    /// <summary>Four orange rows, each followed by a row of palette entry 0, which <see cref="EntryZeroMovie" /> sets to teal.</summary>
    private static readonly byte[] InterlacedOrangeOverTeal = Interlaced(OrangeRgba, TealRgba);

    // (0x7C .. 0x83 - 128) / 128: base 0x7C, delta 1, eight samples.
    private static readonly float[] Ramp = [-4f / 128, -3f / 128, -2f / 128, -1f / 128, 0f, 1f / 128, 2f / 128, 3f / 128];

    // Two stereo frames, little-endian: (16384, -32768) then (-16384, 32767).
    private static readonly byte[] StereoPcm = [0x00, 0x40, 0x00, 0x80, 0x00, 0xC0, 0xFF, 0x7F];
    private static readonly float[] StereoFloats = [0.5f, -1f, -0.5f, 32767f / 32768f];

    /// <summary>One video track at the header's 10 fps and one supported raw audio track, both selected.</summary>
    [Fact]
    public async Task DescriptionStatesVideoTimingAndTheSelectedAudio()
    {
        await using var decoder = Open(Movie());

        var description = decoder.Description;
        Assert.Equal(2, description.Tracks.Count);
        var video = description.Tracks[0];
        Assert.Equal(Occurrence + "#video:0", video.Id);
        Assert.Equal("RAD.Smacker", video.Codec);
        Assert.Equal("SMK2", video.Revision);
        Assert.Equal(new DecodedVideoFormat(4, 4, 4, 4, NominalFrameRate: (10, 1)), video.Video);
        var audio = description.Tracks[1];
        Assert.Equal(Occurrence + "#audio:0", audio.Id);
        Assert.True(audio.IsSupported);
        Assert.Equal("RAD.SmackerAudio", audio.Codec);
        Assert.Equal("raw/8-bit", audio.Revision);
        Assert.Equal(new DecodedAudioFormat(1000, 1), audio.Audio);
        Assert.Equal(new DecodedMediaTrackSelection(video.Id, audio.Id), decoder.Selection);
        Assert.Equal(TimeSpan.FromTicks(3_000_000), description.Duration);
        Assert.Equal(DecodedMediaSeekKind.Replay, description.SeekKind);
    }

    /// <summary>A frame without a palette chunk keeps the previous palette; frames last exactly 100 ms.</summary>
    [Fact]
    public async Task FramesFollowThePersistentPaletteAtExactTimes()
    {
        await using var decoder = Open(Movie());
        byte[][] expected = [OrangeRgba, TealRgba, TealRgba];

        for (var frame = 0; frame < expected.Length; frame++)
        {
            var read = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
            Assert.Equal(Flat(expected[frame], 16), read.Image.Pixels.ToArray());
            Assert.Equal(frame * 1_000_000L, read.Timestamp.Ticks);
            Assert.Equal(1_000_000L, read.Duration.Ticks);
        }

        Assert.Null(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
    }

    /// <summary>The audio starts at the origin and runs through the lead chunk and the later chunk with no gap.</summary>
    [Fact]
    public async Task AudioRunsFromTheOriginThroughItsChunks()
    {
        await using var decoder = Open(Movie());
        var samples = new float[512];

        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);

        Assert.Equal(0, read.StartFrame);
        Assert.Equal(300, read.FrameCount);
        Assert.Equal(TimeSpan.Zero, read.Timestamp);
        Assert.All(samples[..200], sample => Assert.Equal(0.5f, sample));
        Assert.All(samples[200..300], sample => Assert.Equal(-0.5f, sample));
        var end = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);
        Assert.Equal(300, end.StartFrame);
        Assert.Equal(0, end.FrameCount);
    }

    /// <summary>A seek floors to the frame on screen, puts the audio on that frame's first sample, and replays backwards.</summary>
    [Fact]
    public async Task SeeksAlignTheAudioAndReplayTheVideo()
    {
        await using var decoder = Open(Movie());
        await decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
        await decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
        await decoder.ReadVideoAsync(TestContext.Current.CancellationToken);

        var position = await decoder.SeekAsync(Request(decoder, 1_500_000), TestContext.Current.CancellationToken);
        Assert.Equal(1_000_000, position.Position.Ticks);
        Assert.Equal(Flat(TealRgba, 16), await PixelsAsync(decoder));
        var samples = new float[50];
        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);
        Assert.Equal(100, read.StartFrame);
        Assert.Equal(TimeSpan.FromMilliseconds(100), read.Timestamp);
        Assert.All(samples, sample => Assert.Equal(0.5f, sample));

        await decoder.SeekAsync(Request(decoder, 0), TestContext.Current.CancellationToken);
        Assert.Equal(Flat(OrangeRgba, 16), await PixelsAsync(decoder));
    }

    /// <summary>A Huffman/DPCM chunk decodes through the clean-room decoder: base 0x7C plus one per sample.</summary>
    [Fact]
    public async Task CompressedChunksDecodeThroughTheDpcmDecoder()
    {
        SmackerFixtureFrame[] frames =
        [
            new(Orange, SmackerMediaFixture.CompressedChunk(0x7C, 1, 8, false)),
            new(Teal, null)
        ];
        await using var decoder = Open(SmackerMediaFixture.Create(frames, SmackerMediaFixture.CompressedMono8));
        var samples = new float[8];

        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);

        Assert.Equal(8, read.FrameCount);
        Assert.Equal(Ramp, samples);
        Assert.Equal("huffman-dpcm/8-bit", decoder.Description.Tracks[1].Revision);
        Assert.Equal(TimeSpan.FromTicks(2_000_000), decoder.Description.Duration);
    }

    /// <summary>Raw 16-bit stereo keeps left-then-right order and converts as signed little-endian.</summary>
    [Fact]
    public async Task SixteenBitStereoConvertsInChannelOrder()
    {
        SmackerFixtureFrame[] frames = [new(Orange, SmackerMediaFixture.RawChunk(StereoPcm))];
        await using var decoder = Open(SmackerMediaFixture.Create(frames, SmackerMediaFixture.RawStereo16));
        var samples = new float[4];

        var read = await decoder.ReadAudioAsync(samples, TestContext.Current.CancellationToken);

        Assert.Equal(2, read.FrameCount);
        Assert.Equal(StereoFloats, samples);
        Assert.Equal(new DecodedAudioFormat(1000, 2), decoder.Description.Tracks[1].Audio);
    }

    /// <summary>
    ///     Header flag 4 (Y-doubled) under RAD's header rule repeats each stored row, as Smacker's doubled writers do, so
    ///     frames are 4x8 and every row is orange.
    /// </summary>
    [Fact]
    public async Task YDoubledFramesRepeatEachStoredRow()
    {
        await using var decoder = Open(Movie(flags: SmackerFile.FlagYDoubled));

        Assert.Equal(new DecodedVideoFormat(4, 8, 4, 8, NominalFrameRate: (10, 1)), decoder.Description.Tracks[0].Video);
        Assert.Equal(SmackerDisplayMode.LineDoubled, decoder.Presentation.Mode);
        Assert.Equal(Flat(OrangeRgba, 32), await PixelsAsync(decoder));
    }

    /// <summary>
    ///     Header flag 2 (Y-interlaced) under RAD's header rule puts the stored rows on the even lines and palette index 0
    ///     on the odd ones. The movie sets entry 0 to teal, so the odd lines are entry 0's color, not literal black; the
    ///     near misses, the line-doubled frame (every row orange) and black odd lines, both differ.
    /// </summary>
    [Fact]
    public async Task YInterlacedFramesShowPaletteIndexZeroOnTheOddLines()
    {
        await using var decoder = Open(EntryZeroMovie(SmackerFile.FlagYInterlaced));

        var pixels = await PixelsAsync(decoder);

        Assert.Equal(new DecodedVideoFormat(4, 8, 4, 8, NominalFrameRate: (10, 1)), decoder.Description.Tracks[0].Video);
        Assert.Equal(SmackerDisplayMode.BlackLineInterlaced, decoder.Presentation.Mode);
        Assert.Equal(InterlacedOrangeOverTeal, pixels);
        Assert.NotEqual(Flat(OrangeRgba, 32), pixels);
        Assert.NotEqual(Interlaced(OrangeRgba, BlackRgba), pixels);
    }

    /// <summary>
    ///     Redguard's player ignores the header: SMK_interlace 1 shows a Y-doubled (header 4) movie black-line interlaced,
    ///     0 shows a Y-interlaced (header 2) one line-doubled, and a movie with no Y flag still opens at the doubled height,
    ///     as RG.EXE forces a Y mode on every movie. The header rule gives the opposite pictures for the first two.
    /// </summary>
    [Fact]
    public async Task RedguardsSettingDecidesWhateverTheHeaderSays()
    {
        await using var interlaced = Open(EntryZeroMovie(SmackerFile.FlagYDoubled), Redguard(1));
        Assert.Equal(InterlacedOrangeOverTeal, await PixelsAsync(interlaced));

        await using var doubled = Open(EntryZeroMovie(SmackerFile.FlagYInterlaced), Redguard(0));
        Assert.Equal(Flat(OrangeRgba, 32), await PixelsAsync(doubled));

        await using var unflagged = Open(EntryZeroMovie(0), Redguard(0));
        Assert.Equal(new DecodedVideoFormat(4, 8, 4, 8, NominalFrameRate: (10, 1)), unflagged.Description.Tracks[0].Video);
        Assert.Equal(SmackerPlayer.Redguard, unflagged.Presentation.Playback.Player);
    }

    /// <summary>
    ///     Battlespire's player line-doubles header 2 (chop2's row copy) as well as header 4, and shows a movie with no Y
    ///     flag (JUMP, ANCHORS) as stored at its own height. The header rule would interlace the first.
    /// </summary>
    [Fact]
    public async Task BattlespireDoublesBothFlagsAndShowsTheRestAsStored()
    {
        var battlespire = SmackerPlayback.ForBattlespire("synthetic");

        await using var chop2 = Open(EntryZeroMovie(SmackerFile.FlagYInterlaced), battlespire);
        Assert.Equal(Flat(OrangeRgba, 32), await PixelsAsync(chop2));

        await using var female = Open(EntryZeroMovie(SmackerFile.FlagYDoubled), battlespire);
        Assert.Equal(Flat(OrangeRgba, 32), await PixelsAsync(female));

        await using var jump = Open(EntryZeroMovie(0), battlespire);
        Assert.Equal(new DecodedVideoFormat(4, 4, 4, 4, NominalFrameRate: (10, 1)), jump.Description.Tracks[0].Video);
        Assert.Equal(Flat(OrangeRgba, 16), await PixelsAsync(jump));
    }

    /// <summary>A negative rate field is -field x 100 ticks a frame: -6666 gives 666,600 and 50000/3333 fps.</summary>
    [Fact]
    public async Task NegativeRateFieldIsExactHundredthsOfAMillisecond()
    {
        await using var decoder = Open(Movie(rateField: -6666));

        Assert.Equal((50000, 3333), decoder.Description.Tracks[0].Video!.NominalFrameRate);
        await decoder.ReadVideoAsync(TestContext.Current.CancellationToken);
        var second = Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken));
        Assert.Equal(666_600, second.Timestamp.Ticks);
        Assert.Equal(666_600, second.Duration.Ticks);
    }

    /// <summary>A chunk whose own layout bits disagree with the header leaves the track described but not selected.</summary>
    [Fact]
    public async Task ChunkLayoutChangeMakesTheTrackUnsupported()
    {
        SmackerFixtureFrame[] frames =
        [
            new(Orange, SmackerMediaFixture.CompressedChunk(0x80, 0, 8, false)),
            new(Teal, null)
        ];
        await using var decoder = Open(SmackerMediaFixture.Create(frames, SmackerMediaFixture.CompressedStereo8));

        var audio = decoder.Description.Tracks[1];
        Assert.False(audio.IsSupported);
        Assert.Contains("channel layout", audio.UnsupportedReason, StringComparison.Ordinal);
        Assert.Null(decoder.Selection.AudioTrackId);
        Assert.Equal(TimeSpan.FromTicks(2_000_000), decoder.Description.Duration);
        Assert.Equal(Flat(OrangeRgba, 16), await PixelsAsync(decoder));
    }

    /// <summary>Shared's session copies a frame and an audio segment at their exact positions.</summary>
    [Fact]
    public async Task SessionDeliversVideoAndAudioSamples()
    {
        await using var session = new DecodedMediaSession(Open(Movie()));

        await using (var video = Assert.IsType<DecodedVideoSample>(await session.ReadVideoAsync(TestContext.Current.CancellationToken)))
        {
            Assert.Equal(Flat(OrangeRgba, 16), video.Image.Pixels.ToArray());
        }

        await using var audio = Assert.IsType<DecodedAudioSample>(
            await session.ReadAudioAsync(64, TestContext.Current.CancellationToken));
        Assert.Equal((0L, 64, 1000, 1), (audio.StartFrame, audio.FrameCount, audio.SampleRate, audio.Channels));
        Assert.Equal(0.5f, audio.Samples.Span[63]);
    }

    /// <summary>Unrecognized bytes, SMK4, a zero rate field and the limits decline without taking ownership.</summary>
    /// <param name="variant">The defect.</param>
    /// <param name="notSupported">Whether the decline is NotSupported (else InvalidData).</param>
    [Theory]
    [InlineData("not-smacker", false)]
    [InlineData("smk4", true)]
    [InlineData("no-rate", true)]
    [InlineData("canvas-limit", true)]
    public void StrictProfileDeclinesBeforeTakingOwnership(string variant, bool notSupported)
    {
        var bytes = variant switch
        {
            "smk4" => Movie(magic: "SMK4"),
            "no-rate" => Movie(rateField: 0),
            _ => Movie()
        };
        if (variant == "not-smacker")
        {
            bytes[0] = (byte)'X';
        }

        var limits = variant == "canvas-limit" ? new ClassicVideoDecodeLimits { MaximumCanvasPixels = 15 } : null;
        var owner = new RetainedInputProbe();
        var failure = Assert.ThrowsAny<Exception>(() => new SmackerDecodedMediaDecoder(bytes, "bad.smk", Occurrence,
            limits, owner, TestContext.Current.CancellationToken));

        Assert.IsType(notSupported ? typeof(NotSupportedException) : typeof(InvalidDataException), failure);
        Assert.Equal(0, owner.Calls);
    }

    /// <summary>A canceled construction keeps the input with the caller; disposal releases it once.</summary>
    [Fact]
    public async Task OwnershipTransfersOnlyOnSuccessAndRetiresOnce()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();
        var owner = new RetainedInputProbe();
        var bytes = Movie();
        Assert.Throws<OperationCanceledException>(() => new SmackerDecodedMediaDecoder(bytes, "a.smk", Occurrence,
            retainedInput: owner, cancellationToken: canceled.Token));
        Assert.Equal(0, owner.Calls);

        var decoder = new SmackerDecodedMediaDecoder(bytes, "a.smk", Occurrence, retainedInput: owner,
            cancellationToken: TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
        {
            var canceledRead = decoder.ReadAudioAsync(new float[4], canceled.Token);
            return canceledRead.AsTask();
        });
        var retirementRequest = decoder.DisposeAsync();
        await retirementRequest;
        Assert.Equal(1, owner.Calls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            decoder.ReadAudioAsync(new float[4], TestContext.Current.CancellationToken).AsTask());
    }

    /// <summary>Three frames: orange with a 200-sample lead of 0xC0, teal with no audio, then 100 samples of 0x40.</summary>
    private static byte[] Movie(int rateField = 100, uint flags = 0, string magic = "SMK2")
    {
        SmackerFixtureFrame[] frames =
        [
            new(Orange, SmackerMediaFixture.RawChunk(Filled(200, 0xC0))),
            new(Teal, null),
            new(null, SmackerMediaFixture.RawChunk(Filled(100, 0x40)))
        ];
        return SmackerMediaFixture.Create(frames, SmackerMediaFixture.RawMono8, rateField, flags, magic);
    }

    /// <summary>One frame of index 5 orange whose palette chunk sets entry 0 to teal, under <paramref name="flags" />.</summary>
    private static byte[] EntryZeroMovie(uint flags)
    {
        SmackerFixtureFrame[] frames = [new(Orange, null, Teal)];
        return SmackerMediaFixture.Create(frames, 0, flags: flags);
    }

    /// <summary>Redguard's player with an SMK_interlace value and no SYSTEM.INI behind it.</summary>
    private static SmackerPlayback Redguard(int smkInterlace) =>
        SmackerPlayback.ForRedguard(smkInterlace, null, null, "synthetic");

    /// <summary>Opens the adapter with the test's cancellation token, under RAD's header rule.</summary>
    private static SmackerDecodedMediaDecoder Open(byte[] bytes) =>
        new(bytes, "movie.smk", Occurrence, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>Opens the adapter with the test's cancellation token, under <paramref name="playback" />.</summary>
    private static SmackerDecodedMediaDecoder Open(byte[] bytes, SmackerPlayback playback) =>
        new(bytes, "movie.smk", Occurrence, playback, cancellationToken: TestContext.Current.CancellationToken);

    /// <summary>A seek to a tick position with the decoder's own selection.</summary>
    private static DecodedMediaSeekRequest Request(SmackerDecodedMediaDecoder decoder, long ticks) =>
        new(TimeSpan.FromTicks(ticks), decoder.Selection);

    /// <summary>Reads the next frame's pixels, requiring a frame.</summary>
    private static async Task<byte[]> PixelsAsync(SmackerDecodedMediaDecoder decoder) =>
        Assert.IsType<VideoFrame>(await decoder.ReadVideoAsync(TestContext.Current.CancellationToken)).Image.Pixels.ToArray();

    /// <summary>A run of one byte value.</summary>
    private static byte[] Filled(int count, byte value)
    {
        var bytes = new byte[count];
        Array.Fill(bytes, value);
        return bytes;
    }

    /// <summary>Repeats one RGBA pixel over a frame.</summary>
    private static byte[] Flat(byte[] pixel, int pixels)
    {
        var rgba = new byte[pixels * 4];
        for (var index = 0; index < pixels; index++)
        {
            pixel.AsSpan().CopyTo(rgba.AsSpan(index * 4));
        }

        return rgba;
    }

    /// <summary>A 4x8 frame whose even rows are <paramref name="even" /> and odd rows <paramref name="odd" />.</summary>
    private static byte[] Interlaced(byte[] even, byte[] odd)
    {
        var rgba = new byte[4 * 8 * 4];
        for (var row = 0; row < 8; row++)
        {
            var pixel = row % 2 == 0 ? even : odd;
            for (var column = 0; column < 4; column++)
            {
                pixel.AsSpan().CopyTo(rgba.AsSpan((row * 4 + column) * 4));
            }
        }

        return rgba;
    }
}
