using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Utils;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     Microsoft IMA ADPCM RIFF/WAVE (format 0x0011), the New Vegas PlayStation 3 sounds: the route by the first fmt
///     chunk, the layout read and its refusals, and FFmpeg's decode against a reference decoder written here from the
///     standard IMA ADPCM step and index tables (every input hand-built).
/// </summary>
public sealed class ImaAdpcmWaveTests
{
    private static readonly int[] Steps =
    [
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107,
        118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876,
        963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358,
        5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086,
        29794, 32767
    ];

    private static readonly int[] IndexSteps = [-1, -1, -1, -1, 2, 4, 6, 8, -1, -1, -1, -1, 2, 4, 6, 8];

    /// <summary>
    ///     An IMA ADPCM RIFF/WAVE as the PS3 disc lays it out (a 20-byte fmt chunk, then fact when given, then data):
    ///     <paramref name="wholeBlocks" /> blocks and <paramref name="partialBytes" /> bytes of one more, every block
    ///     opening with a header per channel (a sample, a step index from 0 to 88, a zero byte) and the rest codes from a
    ///     fixed generator; <paramref name="trailing" /> bytes after the RIFF's declared end.
    /// </summary>
    internal static byte[] Wave(int channels, int rate, int blockAlign, int wholeBlocks, int partialBytes = 0,
        long? fact = null, int trailing = 0, int bits = 4, int? framesPerBlock = null, uint seed = 1)
    {
        var state = seed;
        byte Next()
        {
            state = unchecked(state * 1_103_515_245 + 12_345);
            return (byte)(state >> 16);
        }

        var data = new List<byte>();
        foreach (var size in Enumerable.Repeat(blockAlign, wholeBlocks).Append(partialBytes).Where(length => length > 0))
        {
            var block = new byte[size];
            for (var i = 0; i < size; i++)
            {
                block[i] = Next();
            }

            for (var channel = 0; channel < channels && 4 * channel + 3 < size; channel++)
            {
                BinaryPrimitives.WriteInt16LittleEndian(block.AsSpan(4 * channel),
                    (short)(((Next() << 8) | Next()) - 32_768));
                block[4 * channel + 2] = (byte)(Next() % 89);
                block[4 * channel + 3] = 0;
            }

            data.AddRange(block);
        }

        var perBlock = framesPerBlock ?? (blockAlign - 4 * channels) * 2 / channels + 1;
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVEfmt "u8);
        writer.Write(20);
        writer.Write((ushort)0x0011);
        writer.Write((ushort)channels);
        writer.Write(rate);
        writer.Write(rate * blockAlign / perBlock);
        writer.Write((ushort)blockAlign);
        writer.Write((ushort)bits);
        writer.Write((ushort)2);
        writer.Write((ushort)perBlock);
        if (fact is { } frames)
        {
            writer.Write("fact"u8);
            writer.Write(4);
            writer.Write((uint)frames);
        }

        writer.Write("data"u8);
        writer.Write(data.Count);
        writer.Write(data.ToArray());
        if ((data.Count & 1) != 0)
        {
            writer.Write((byte)0);
        }

        writer.Flush();
        var riffLength = (int)output.Length;
        for (var i = 0; i < trailing; i++)
        {
            writer.Write(Next());
        }

        var wave = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), riffLength - 8);
        return wave;
    }

    /// <summary>The data chunk's bytes, found by walking the chunks inside the RIFF.</summary>
    internal static byte[] Data(byte[] wave)
    {
        var end = 8 + BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(4));
        for (var position = 12; position + 8 <= end;)
        {
            var size = BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(position + 4));
            if (wave.AsSpan(position, 4).SequenceEqual("data"u8))
            {
                return wave.AsSpan(position + 8, size).ToArray();
            }

            position += 8 + size + (size & 1);
        }

        throw new InvalidDataException("No data chunk.");
    }

    /// <summary>
    ///     Decodes IMA ADPCM blocks the standard way, independently of the code under test: per block and channel the
    ///     header sample, then each 4-byte word's eight codes, low nibble first; a short last block as far as its whole
    ///     words go. Samples are interleaved.
    /// </summary>
    internal static short[] Reference(ReadOnlySpan<byte> data, int channels, int blockAlign)
    {
        var decoded = Enumerable.Range(0, channels).Select(_ => new List<short>()).ToArray();
        for (var offset = 0; offset + 4 * channels <= data.Length; offset += blockAlign)
        {
            var block = data.Slice(offset, Math.Min(blockAlign, data.Length - offset));
            var predictors = new int[channels];
            var indexes = new int[channels];
            for (var channel = 0; channel < channels; channel++)
            {
                predictors[channel] = BinaryPrimitives.ReadInt16LittleEndian(block[(4 * channel)..]);
                indexes[channel] = block[4 * channel + 2];
                decoded[channel].Add((short)predictors[channel]);
            }

            var words = (block.Length - 4 * channels) / (4 * channels);
            for (var word = 0; word < words; word++)
            {
                for (var channel = 0; channel < channels; channel++)
                {
                    foreach (var value in block.Slice(4 * channels + (word * channels + channel) * 4, 4))
                    {
                        foreach (var code in new[] { value & 15, value >> 4 })
                        {
                            var step = Steps[indexes[channel]];
                            var difference = step >> 3;
                            difference += (code & 4) != 0 ? step : 0;
                            difference += (code & 2) != 0 ? step >> 1 : 0;
                            difference += (code & 1) != 0 ? step >> 2 : 0;
                            predictors[channel] = Math.Clamp(
                                predictors[channel] + ((code & 8) != 0 ? -difference : difference), short.MinValue,
                                short.MaxValue);
                            indexes[channel] = Math.Clamp(indexes[channel] + IndexSteps[code], 0, 88);
                            decoded[channel].Add((short)predictors[channel]);
                        }
                    }
                }
            }
        }

        var frames = decoded[0].Count;
        var samples = new short[frames * channels];
        for (var frame = 0; frame < frames; frame++)
        {
            for (var channel = 0; channel < channels; channel++)
            {
                samples[frame * channels + channel] = decoded[channel][frame];
            }
        }

        return samples;
    }

    /// <summary>The canonical PCM WAV the reference decode gives, cut to <paramref name="frames" />.</summary>
    internal static byte[] ExpectedPcm(byte[] wave, int channels, int rate, int blockAlign, long frames)
    {
        var samples = Reference(Data(wave), channels, blockAlign);
        var pcm = new byte[frames * channels * 2];
        for (var i = 0; i < frames * channels; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), samples[i]);
        }

        return WavWriter.BuildPcm(pcm, rate, 16, channels);
    }

    /// <summary>
    ///     The first fmt chunk decides the route, from a head as short as the chunk's tag: IMA ADPCM is not PCM, not Xbox
    ///     IMA ADPCM, and is neither of those readers' formats.
    /// </summary>
    [Fact]
    public void TheFirstFormatChunkDecidesTheRoute()
    {
        var wave = Wave(1, 48_000, 1_024, 1);
        var pcm = WavWriter.BuildPcm([0, 0], 48_000, 16, 1);
        var xbox = wave.ToArray();
        BinaryPrimitives.WriteUInt16LittleEndian(xbox.AsSpan(20), 0x0069);

        Assert.True(RiffWaveFile.IsImaAdpcm(wave.AsSpan(0, 22)));
        Assert.False(RiffWaveFile.IsImaAdpcm(wave.AsSpan(0, 21)));
        Assert.False(RiffWaveFile.IsPcm(wave));
        Assert.False(RiffWaveFile.IsXboxAdpcm(wave));
        Assert.False(RiffWaveFile.IsImaAdpcm(pcm));
        Assert.False(RiffWaveFile.IsImaAdpcm(xbox));
        Assert.True(RiffWaveFile.IsXboxAdpcm(xbox));
        Assert.Throws<NotSupportedException>(() => RiffWaveFile.Parse(wave, "line.adp"));
    }

    /// <summary>
    ///     A mono file of two 1,024-byte blocks and 12 bytes of a third decodes to 2 x 2,041 + 1 + 2 x 8 = 4,099 frames,
    ///     cut to its fact count of 4,095; a fact count past the blocks, or none, leaves the blocks' frames. A stereo
    ///     2,048-byte block of 2,041 frames is read alike, and bytes after the RIFF's end are counted, not read.
    /// </summary>
    [Fact]
    public void TheLayoutCountsWholeBlocksThePartialBlockAndTheFactFrames()
    {
        var layout = ImaAdpcmWave.Read(Wave(1, 48_000, 1_024, 2, 12, fact: 4_095), "line.adp");
        Assert.Equal((48_000, 1, 1_024, 2_041, 2_060, 2, 12), (layout.SampleRate, layout.Channels, layout.BlockAlign,
            layout.FramesPerBlock, layout.DataLength, layout.WholeBlocks, layout.PartialBlockBytes));
        Assert.Equal((4_099L, 4_095L, 0), (layout.DecodedFrames, layout.Frames, layout.TrailingBytes));
        Assert.Equal(4_095 / 48_000d, layout.DurationSeconds);

        Assert.Equal(4_099L, ImaAdpcmWave.Read(Wave(1, 48_000, 1_024, 2, 12, fact: 4_100), "x").Frames);
        Assert.Equal(4_099L, ImaAdpcmWave.Read(Wave(1, 48_000, 1_024, 2, 12), "x").Frames);

        var stereo = Wave(2, 32_000, 2_048, 1, 24, fact: 2_050, trailing: 2_048);
        var read = ImaAdpcmWave.Read(stereo, "loop_lp.wav");
        Assert.Equal((2_041, 2_041L + 1 + 2 * 8, 2_050L, 2_048), (read.FramesPerBlock, read.DecodedFrames, read.Frames,
            read.TrailingBytes));
        Assert.Equal(stereo.Length - 2_048, read.RiffLength);
    }

    /// <summary>Each layout IMA ADPCM cannot hold, or a file that does not tile, is refused by name.</summary>
    /// <param name="defect">The one thing wrong with the file.</param>
    /// <param name="message">A part of the refusal's message.</param>
    [Theory]
    [InlineData("three-bit codes", "at 3 bits")]
    [InlineData("frames per block", "which IMA ADPCM cannot hold")]
    [InlineData("block not in words", "which IMA ADPCM cannot hold")]
    [InlineData("cut file", "declares")]
    [InlineData("data past the end", "runs past the RIFF's end")]
    [InlineData("short last block", "short of its 4-byte header")]
    [InlineData("two data chunks", "two data chunks")]
    [InlineData("no data", "no audio data")]
    [InlineData("pcm", "format 0x0001")]
    public void ALayoutTheFormatCannotHoldIsRefused(string defect, string message)
    {
        ArgumentNullException.ThrowIfNull(defect);
        var wave = defect switch
        {
            "three-bit codes" => Wave(1, 48_000, 1_024, 1, bits: 3),
            "frames per block" => Wave(1, 48_000, 1_024, 1, framesPerBlock: 2_040),
            "block not in words" => Wave(1, 48_000, 1_022, 1, framesPerBlock: 2_037),
            "cut file" => Wave(1, 48_000, 1_024, 1)[..^1],
            "data past the end" => Patched(Wave(1, 48_000, 1_024, 1), wave =>
                BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(44), 1_028)),
            "short last block" => Wave(1, 48_000, 1_024, 1, 2),
            "two data chunks" => TwoDataChunks(Wave(1, 48_000, 1_024, 1)),
            "no data" => Wave(1, 48_000, 1_024, 0),
            _ => Patched(Wave(1, 48_000, 1_024, 1), wave => BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20), 1))
        };

        var refusal = Assert.Throws<InvalidDataException>(() => ImaAdpcmWave.Read(wave, "line.adp"));
        Assert.Contains(message, refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The decoder reads the layout first, then the bound, then looks for FFmpeg: a cut file is refused as such, a
    ///     file over the bound before FFmpeg is looked for, a missing FFmpeg by its remedy; a canceled decode stops.
    /// </summary>
    /// <returns>A task that completes when every refusal was seen.</returns>
    [Fact]
    public async Task TheDecoderChecksTheLayoutTheBoundAndFfmpegInThatOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var wave = Wave(1, 48_000, 1_024, 2, fact: 4_000);

        var cut = await Assert.ThrowsAsync<InvalidDataException>(() => ImaAdpcmWave.DecodeAsync(wave[..^1], null, token));
        Assert.Contains("declares", cut.Message, StringComparison.Ordinal);
        await Assert.ThrowsAsync<NotSupportedException>(() => ImaAdpcmWave.DecodeAsync(wave, token, 2 * 4_082 - 1));
        var missing = await Assert.ThrowsAsync<InvalidDataException>(() => ImaAdpcmWave.DecodeAsync(wave, null, token));
        Assert.Equal(Atrac3Wave.MissingFfmpegMessage, missing.Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            ImaAdpcmWave.DecodeAsync(wave, null, new CancellationToken(canceled: true)));
    }

    /// <summary>
    ///     FFmpeg's samples equal the reference decoder's for mono and stereo files at the PS3 disc's block sizes, each
    ///     cut to its fact count (or the blocks' frames without one).
    /// </summary>
    /// <param name="channels">Channels.</param>
    /// <param name="rate">Sample rate.</param>
    /// <param name="blockAlign">Bytes a block.</param>
    /// <param name="wholeBlocks">Whole blocks.</param>
    /// <param name="partialBytes">Bytes of one more block.</param>
    /// <param name="fact">The fact count, or 0 for none.</param>
    /// <returns>A task that completes when the decode was compared.</returns>
    [Theory]
    [InlineData(1, 48_000, 1_024, 3, 12, 6_131)]
    [InlineData(2, 48_000, 2_048, 2, 24, 4_090)]
    [InlineData(2, 32_000, 1_024, 2, 0, 2_034)]
    [InlineData(1, 8_000, 256, 4, 0, 0)]
    public async Task FfmpegDecodesEveryCodeAsTheReferenceDecoderDoes(int channels, int rate, int blockAlign,
        int wholeBlocks, int partialBytes, int fact)
    {
        Assert.SkipUnless(FfmpegLocator.IsAvailable, Atrac3Wave.MissingFfmpegMessage);
        var wave = Wave(channels, rate, blockAlign, wholeBlocks, partialBytes, fact == 0 ? null : fact,
            seed: (uint)(channels * 31 + blockAlign));
        var layout = ImaAdpcmWave.Read(wave, "sound.wav");
        Assert.Equal(fact == 0 ? layout.DecodedFrames : fact, layout.Frames);

        var decoded = await ImaAdpcmWave.DecodeAsync(wave, TestContext.Current.CancellationToken);
        Assert.Equal(ExpectedPcm(wave, channels, rate, blockAlign, layout.Frames), decoded);
    }

    /// <summary>A block after the RIFF's declared end, as 315 PS3 effects carry, is not decoded.</summary>
    /// <returns>A task that completes when both decodes were compared.</returns>
    [Fact]
    public async Task BytesAfterTheRiffAreNotDecoded()
    {
        Assert.SkipUnless(FfmpegLocator.IsAvailable, Atrac3Wave.MissingFfmpegMessage);
        var token = TestContext.Current.CancellationToken;
        var plain = Wave(2, 32_000, 1_024, 3, fact: 3_048);
        var withBlock = Wave(2, 32_000, 1_024, 3, fact: 3_048, trailing: 1_024);

        Assert.Equal(plain, withBlock[..plain.Length]);
        Assert.Equal(await ImaAdpcmWave.DecodeAsync(plain, token), await ImaAdpcmWave.DecodeAsync(withBlock, token));
        Assert.Equal(ExpectedPcm(plain, 2, 32_000, 1_024, 3_048), await ImaAdpcmWave.DecodeAsync(withBlock, token));
    }

    private static byte[] Patched(byte[] wave, Action<byte[]> patch)
    {
        patch(wave);
        return wave;
    }

    /// <summary>The file with its data chunk written twice, the RIFF length grown to hold both.</summary>
    private static byte[] TwoDataChunks(byte[] wave)
    {
        var data = Data(wave);
        var chunk = new byte[8 + data.Length];
        "data"u8.CopyTo(chunk);
        BinaryPrimitives.WriteInt32LittleEndian(chunk.AsSpan(4), data.Length);
        data.CopyTo(chunk, 8);
        byte[] doubled = [.. wave, .. chunk];
        BinaryPrimitives.WriteInt32LittleEndian(doubled.AsSpan(4), doubled.Length - 8);
        return doubled;
    }
}
