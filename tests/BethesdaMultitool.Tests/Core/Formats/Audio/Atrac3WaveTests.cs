using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

public sealed class Atrac3WaveTests
{
    // One independently authored stereo silence block. Each 192-byte channel starts with its 6-bit sync ID.
    internal static byte[] StereoSilence()
    {
        using var output = new MemoryStream();
        using var writer = new BinaryWriter(output);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("WAVEJUNK"u8);
        writer.Write(3);
        writer.Write(new byte[] { 1, 2, 3, 0 }); // Odd chunk plus pad.
        writer.Write("fmt "u8);
        writer.Write(32);
        writer.Write((ushort)0x0270);
        writer.Write((ushort)2);
        writer.Write(44100);
        writer.Write(16538);
        writer.Write((ushort)384);
        writer.Write((ushort)0);
        writer.Write((ushort)14);
        writer.Write(new byte[] { 1, 0, 0, 16, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0 });
        writer.Write("data"u8);
        writer.Write(384);
        var packet = new byte[384];
        packet[0] = packet[192] = 0xa0;
        writer.Write(packet);
        var wave = output.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(wave.AsSpan(4), wave.Length - 8);
        return wave;
    }

    [Fact]
    public void PrefixRequiresReachableWaveFormatAndAccountsForChunkPadding()
    {
        var wave = StereoSilence();
        Assert.True(Atrac3Wave.IsAtrac3(wave.AsSpan(0, 34)));
        Assert.False(Atrac3Wave.IsAtrac3(wave.AsSpan(0, 33)));
        Assert.False(Atrac3Wave.IsAtrac3(new byte[] { 0x10, 0, 0, 0, 12, 0, 0, 0, 0, 3, 3, 0 }));
        var pcm = WavWriter.BuildPcm([0, 0], 44100, 16, 1);
        Assert.False(Atrac3Wave.IsAtrac3(pcm));

        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4), 26); // fmt tag present beyond a truncated RIFF fmt body.
        Assert.False(Atrac3Wave.IsAtrac3(wave));
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4), (uint)wave.Length - 8);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(28), 1); // One tag byte belongs to the pad.
        Assert.False(Atrac3Wave.IsAtrac3(wave));
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(16), uint.MaxValue);
        Assert.False(Atrac3Wave.IsAtrac3(wave));
    }

    [Fact]
    public async Task DecoderChecksCompleteDataAndCancellationBeforeDependencyLookup()
    {
        var wave = StereoSilence();
        var cancellation = TestContext.Current.CancellationToken;
        var truncated = await Assert.ThrowsAsync<InvalidDataException>(() =>
            Atrac3Wave.DecodeAsync(wave[..^1], null, cancellation));
        Assert.Contains("invalid ATRAC3", truncated.Message, StringComparison.Ordinal);
        var missing = await Assert.ThrowsAsync<InvalidDataException>(() => Atrac3Wave.DecodeAsync(wave, null, cancellation));
        Assert.Equal(@"ffmpeg was not found. Install it and put it on PATH (or in C:\ffmpeg\bin).", missing.Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Atrac3Wave.DecodeAsync(wave, null, new CancellationToken(canceled: true)));
    }

    [Fact]
    public async Task InstalledDecoderProducesExactly1024StereoSilenceFrames()
    {
        Assert.SkipUnless(Atrac3Wave.IsDecoderAvailable, Atrac3Wave.MissingFfmpegMessage);
        var wave = await Atrac3Wave.DecodeAsync(StereoSilence(), TestContext.Current.CancellationToken);
        Assert.Equal(WavWriter.BuildPcm(new byte[4096], 44100, 16, 2), wave);
    }
}
