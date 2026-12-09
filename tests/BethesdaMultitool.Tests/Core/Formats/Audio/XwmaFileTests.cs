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
