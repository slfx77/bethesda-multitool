using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using BethesdaMultitool.Core.Media.Music;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Media.Music;

/// <summary>
///     The render's WAV writer (<see cref="MusicWaveWriter" />): 16-bit PCM in the canonical 44-byte form the Assets
///     preview's converted-PCM route plays (the bytes <see cref="WavWriter.BuildPcm" /> writes), each sample
///     round(s x 32,768) half to even with clips counted; 32-bit float as WAVE_FORMAT_IEEE_FLOAT with its fact chunk,
///     the samples kept. Each expected sample is computed by hand here, never by the writer's own arithmetic.
/// </summary>
public sealed class MusicWaveWriterTests
{
    private static byte[] Write(MusicSampleFormat format, float[] left, float[] right, out MusicWaveWriter writer)
    {
        using var stream = new MemoryStream();
        writer = new MusicWaveWriter(stream, format);
        writer.Write(left, right);
        writer.Complete();
        return stream.ToArray();
    }

    private static short[] Pcm(byte[] file)
    {
        var samples = new short[(file.Length - MusicWaveWriter.Pcm16HeaderLength) / 2];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadInt16LittleEndian(file.AsSpan(MusicWaveWriter.Pcm16HeaderLength + (2 * i)));
        }

        return samples;
    }

    /// <summary>
    ///     A PCM file is byte for byte what <see cref="WavWriter.BuildPcm" /> writes for the same samples (stereo, 16-bit,
    ///     44,100 Hz, the sizes completed at the end), its samples interleaved left then right.
    /// </summary>
    [Fact]
    public void Pcm16_IsTheCanonicalFileWavWriterBuilds()
    {
        float[] left = [0.25F, 0.125F, 0];
        float[] right = [-0.5F, -0.0625F, 0.5F];
        short[] expected = [8_192, -16_384, 4_096, -2_048, 0, 16_384];
        var pcm = new byte[expected.Length * 2];
        for (var i = 0; i < expected.Length; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(2 * i), expected[i]);
        }

        var file = Write(MusicSampleFormat.Pcm16, left, right, out var writer);

        Assert.Equal(WavWriter.BuildPcm(pcm, 44_100, 16, 2), file);
        Assert.Equal((3L, 0L), (writer.Frames, writer.ClippedSamples));
    }

    /// <summary>
    ///     A tie rounds to even: 0.5, 1.5, 2.5 and -1.5 steps become 0, 2, 2 and -2. Near misses: rounding away from zero
    ///     gives 1, 2, 3, -2; truncation 0, 1, 2, -1.
    /// </summary>
    [Fact]
    public void Pcm16_RoundsATieToEven()
    {
        const float step = 1F / 32_768;
        float[] left = [0.5F * step, 2.5F * step];
        float[] right = [1.5F * step, -1.5F * step];

        var file = Write(MusicSampleFormat.Pcm16, left, right, out _);

        short[] expected = [0, 2, 2, -2];
        Assert.Equal(expected, Pcm(file));
    }

    /// <summary>
    ///     The scale is 32,768: -1 is -32,768 exactly and not a clip, 1 clips to 32,767 and counts, -1.5 clips to -32,768
    ///     and counts. Near miss: a 32,767 scale writes 32,767 and -32,767 for 1 and -1 and counts no clip.
    /// </summary>
    [Fact]
    public void Pcm16_ClipsAndCountsWhatTheSixteenBitRangeCannotHold()
    {
        float[] left = [1, -1.5F];
        float[] right = [-1, 32_767F / 32_768];

        var file = Write(MusicSampleFormat.Pcm16, left, right, out var writer);

        short[] expected = [32_767, -32_768, -32_768, 32_767];
        Assert.Equal(expected, Pcm(file));
        Assert.Equal(2, writer.ClippedSamples);
        Assert.Equal(0, writer.SamplesBeyondFullScale);
    }

    /// <summary>
    ///     A float file is WAVE_FORMAT_IEEE_FLOAT (3): an 18-byte fmt chunk (8 bytes a frame, 32 bits, cbSize 0), a fact
    ///     chunk holding the frame count, then the samples exactly as rendered, a sample beyond full scale counted and kept.
    /// </summary>
    [Fact]
    public void Float32_WritesFormatThreeWithItsFactChunk_AndKeepsEverySample()
    {
        float[] left = [1.5F, -1];
        float[] right = [0.1F, -2.25F];

        var file = Write(MusicSampleFormat.Float32, left, right, out var writer);

        Assert.Equal(MusicWaveWriter.Float32HeaderLength + 16, file.Length);
        Assert.Equal(("RIFF", "WAVEfmt ", "fact", "data"), (Ascii(file, 0), Ascii(file, 8, 8), Ascii(file, 38),
            Ascii(file, 50)));
        Assert.Equal((uint)(file.Length - 8), BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(4)));
        Assert.Equal((18u, (ushort)3, (ushort)2, 44_100u, 352_800u, (ushort)8, (ushort)32, (ushort)0),
            (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(16)), BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(20)),
                BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(22)), BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(24)),
                BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(28)), BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(32)),
                BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(34)), BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(36))));
        Assert.Equal((4u, 2u, 16u), (BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(42)),
            BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(46)), BinaryPrimitives.ReadUInt32LittleEndian(file.AsSpan(54))));
        float[] expected = [1.5F, 0.1F, -1, -2.25F];
        var samples = new float[4];
        for (var i = 0; i < samples.Length; i++)
        {
            samples[i] = BinaryPrimitives.ReadSingleLittleEndian(file.AsSpan(MusicWaveWriter.Float32HeaderLength + (4 * i)));
        }

        Assert.Equal(expected, samples);
        Assert.Equal((2L, 0L), (writer.SamplesBeyondFullScale, writer.ClippedSamples));
    }

    /// <summary>
    ///     A file's RIFF size is a 32-bit field: the most frames each format holds keep it at or under 0xFFFFFFFF, and one
    ///     frame more would not. Near miss: a limit that forgets the header (0xFFFFFFFF / 4) overflows the field.
    /// </summary>
    [Theory]
    [InlineData(MusicSampleFormat.Pcm16, 1_073_741_814L, 44, 4)]
    [InlineData(MusicSampleFormat.Float32, 536_870_905L, 58, 8)]
    internal void MaximumFrames_KeepTheRiffSizeInItsField(MusicSampleFormat format, long frames, int header, int frame)
    {
        Assert.Equal(frames, MusicWaveWriter.MaximumFrames(format));
        Assert.True(header - 8L + (frames * frame) <= uint.MaxValue);
        Assert.True(header - 8L + ((frames + 1) * frame) > uint.MaxValue);
        Assert.NotEqual(uint.MaxValue / frame, MusicWaveWriter.MaximumFrames(format));
    }

    /// <summary>A file takes no frames after it is complete, and the two channels hold the same number of frames.</summary>
    [Fact]
    public void Write_RefusesUnevenChannelsAndAnyFrameAfterTheEnd()
    {
        using var stream = new MemoryStream();
        var writer = new MusicWaveWriter(stream, MusicSampleFormat.Pcm16);
        float[] one = [0];
        float[] two = [0, 0];

        Assert.Throws<ArgumentException>(() => writer.Write(one, two));
        writer.Complete();
        Assert.Throws<InvalidOperationException>(() => writer.Write(one, one));
        Assert.Equal(MusicWaveWriter.Pcm16HeaderLength, stream.Length);
        Assert.Equal(36u, BinaryPrimitives.ReadUInt32LittleEndian(stream.ToArray().AsSpan(4)));
    }

    private static string Ascii(byte[] file, int offset, int length = 4)
    {
        return System.Text.Encoding.ASCII.GetString(file, offset, length);
    }
}
