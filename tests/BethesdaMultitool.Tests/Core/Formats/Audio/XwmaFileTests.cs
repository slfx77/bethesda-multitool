using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Audio;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>The XWMA layout read: packet positions, the stored depth and incomplete files.</summary>
public sealed class XwmaFileTests
{
    /// <summary>A dpds position counts bytes at the stored depth; the decode is always PCM16.</summary>
    [Theory]
    [InlineData(16, 256)]
    [InlineData(24, 384)]
    public void Packet_positions_measure_frames_at_the_stored_depth(int bits, int storedBytes)
    {
        var bytes = Fixture(bits, storedBytes);
        var (channels, rate, pcmBytes) = XwmaFile.ReadLayout(bytes);
        Assert.Equal(2, channels);
        Assert.Equal(32_000, rate);
        Assert.Equal(256, pcmBytes);
    }

    /// <summary>Without a dpds table nothing declares the decoded length.</summary>
    [Fact]
    public void Audio_without_a_packet_table_has_no_declared_frame_count()
    {
        Assert.Null(XwmaFile.ReadLayout(Fixture(16, null)).DecodedBytes);
    }

    /// <summary>A position that splits a frame and a truncated RIFF are both refused.</summary>
    [Fact]
    public void Rejects_incomplete_RIFF_and_partial_decoded_frames()
    {
        var bytes = Fixture(16, 255);
        Assert.Throws<InvalidDataException>(() => XwmaFile.ReadLayout(bytes));
        Assert.Throws<InvalidDataException>(() => XwmaFile.ReadLayout(bytes.AsSpan(0, bytes.Length - 1)));
    }

    /// <summary>
    ///     FFmpeg's decode ends at the last whole 2,048-sample WMA frame from 22,051 to 48,000 Hz: Skyrim's
    ///     mq101__00026330_1.fuz declares 84,480 mono samples and decodes 83,968. Whole frames and other rates keep the
    ///     declared length. Near misses: a 1,024-sample frame keeps 43,008 bytes (21,504 samples); a frame counted for
    ///     one channel keeps the stereo 20,480.
    /// </summary>
    [Theory]
    [InlineData(168_960, 1, 44_100, 167_936)]
    [InlineData(43_008, 1, 44_100, 40_960)]
    [InlineData(532_480, 1, 44_100, 532_480)]
    [InlineData(3_719_168, 2, 32_000, 3_719_168)]
    [InlineData(20_480, 2, 48_000, 16_384)]
    [InlineData(168_960, 1, 22_050, 168_960)]
    [InlineData(168_960, 1, 96_000, 168_960)]
    public void A_decode_ends_at_the_last_whole_wma_frame(int declared, int channels, int rate, int pcmBytes)
    {
        Assert.Equal(pcmBytes, XwmaFile.WholeFramePcmBytes(declared, channels, rate));
    }

    private static byte[] Fixture(int bits, int? position)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        writer.Write("RIFF"u8);
        writer.Write(0);
        writer.Write("XWMA"u8);
        writer.Write("fmt "u8);
        writer.Write(18);
        writer.Write((ushort)0x0161);
        writer.Write((ushort)2);
        writer.Write(32_000);
        writer.Write(6_000);
        writer.Write((ushort)4);
        writer.Write((ushort)bits);
        writer.Write((ushort)0);
        if (position.HasValue)
        {
            writer.Write("dpds"u8);
            writer.Write(4);
            writer.Write(position.Value);
        }
        writer.Write("data"u8);
        writer.Write(4);
        writer.Write(0);
        var bytes = stream.ToArray();
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bytes.Length - 8);
        return bytes;
    }
}
