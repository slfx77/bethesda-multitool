using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio.Wwise;
using BethesdaMultitool.Core.Utils;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio.Wwise;

/// <summary>A Wwise sound decoded to a WAV, over hand-built ones (<see cref="WwiseFixture" />).</summary>
public sealed class WwiseAudioTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("bmt-wwise-audio-").FullName;

    /// <inheritdoc />
    public void Dispose()
    {
        Directory.Delete(_folder, true);
    }

    /// <summary>PCM needs neither the program nor FFmpeg: its samples under a canonical header.</summary>
    [Fact]
    public async Task PcmIsWrittenAsItIs()
    {
        var wave = await WwiseAudio.DecodeAsync(WwiseFixture.Pcm(2, 44_100, 50), "1.wem", [],
            TestContext.Current.CancellationToken);

        Assert.Equal(44 + 200, wave.Length);
        Assert.Equal("RIFF"u8.ToArray(), wave[..4]);
        Assert.Equal((1, 2, 44_100, 16), (BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(20)),
            BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(22)),
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24)),
            BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(34))));
        Assert.Equal(WwiseFixture.PcmData(100), wave[44..]);
    }

    /// <summary>
    ///     A Vorbis sound whose packets hold no floor is silence of exactly the frames its header states, mono and
    ///     stereo: FFmpeg reads the rebuilt headers and the last page's count.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task VorbisDecodesToItsFrames(int channels)
    {
        Assert.SkipUnless(FfmpegLocator.IsAvailable, "FFmpeg is required to decode Vorbis.");
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(_folder, "Starfield.exe"), WwiseFixture.Program(), token);

        var wave = await WwiseAudio.DecodeAsync(WwiseFixture.Vorbis(channels, 2_076, 100, [0], [1], [1], [0]),
            "x.wem", ["Loose", Path.Combine(_folder, "Data", "x.ba2")], token);

        Assert.Equal((channels, 48_000), (BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(22)),
            BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(24))));
        Assert.Equal(new byte[2_076 * 2 * channels], wave[44..]);
    }

    /// <summary>Without the game's program a Vorbis sound says what is missing, by name.</summary>
    [Fact]
    public async Task VorbisWithoutTheProgramSaysWhatIsMissing()
    {
        var refused = await Assert.ThrowsAsync<InvalidDataException>(() => WwiseAudio.DecodeAsync(
            WwiseFixture.Vorbis(1, 576, 0, [0], [1]), "0000487f.wem", [_folder],
            TestContext.Current.CancellationToken));

        Assert.Equal("'0000487f.wem' is Wwise Vorbis, and the codebooks that decode it are in the game's " +
                     "Starfield.exe, which was not found in the folders above it.", refused.Message);
    }

    /// <summary>A sound is weighed by what it decodes to before anything is decoded; one at the limit passes.</summary>
    [Fact]
    public async Task ASoundOverTheLimitIsRefused()
    {
        var token = TestContext.Current.CancellationToken;
        var pcm = WwiseFixture.Pcm(1, 48_000, 100);

        Assert.Equal(244, (await WwiseAudio.DecodeAsync(pcm, "x.wem", [], token, 200)).Length);
        await Assert.ThrowsAsync<NotSupportedException>(() => WwiseAudio.DecodeAsync(pcm, "x.wem", [], token, 199));
        await Assert.ThrowsAsync<NotSupportedException>(() => WwiseAudio.DecodeAsync(
            WwiseFixture.Vorbis(1, 576, 0, [0], [1]), "x.wem", [], token, 1_151));
    }
}
