using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Xma;

/// <summary>Locates the XMA format and audio by walking complete top-level RIFF chunks.</summary>
internal readonly record struct XmaWaveInput(int FormatOffset, int FormatLength, int DataOffset)
{
    internal static bool TryRead(ReadOnlySpan<byte> bytes, out XmaWaveInput input)
    {
        input = default;
        if (bytes.Length < 12 || !bytes.StartsWith("RIFF"u8) || !bytes.Slice(8, 4).SequenceEqual("WAVE"u8))
            return false;

        var end = 8L + BinaryPrimitives.ReadUInt32LittleEndian(bytes[4..]);
        if (end > bytes.Length)
            return false;

        var format = 0;
        var formatLength = 0;
        var data = 0;
        var at = 12;
        while (at + 8L <= end)
        {
            var chunk = bytes[at..];
            var length = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            var next = at + 8L + length + (length & 1);
            if (next > end)
                return false;

            if (chunk.StartsWith("XMA2"u8) || chunk.StartsWith("fmt "u8))
            {
                if (format != 0)
                    return false;
                if (chunk.StartsWith("XMA2"u8))
                {
                    if (length < 36 || chunk[8] is not (3 or 4) || chunk[9] == 0 ||
                        length != (chunk[8] == 3 ? 32 : 40) + 4 * chunk[9])
                        return false;
                }
                else if (length < 16 || BinaryPrimitives.ReadUInt16LittleEndian(chunk[8..]) is not (0x0165 or 0x0166))
                {
                    return false;
                }
                format = at;
                formatLength = (int)next - at;
            }
            else if (chunk.StartsWith("data"u8))
            {
                if (data != 0 || length == 0)
                    return false;
                data = at;
            }
            at = (int)next;
        }

        if (at != end || data == 0 || format == 0)
            return false;
        input = new XmaWaveInput(format, formatLength, data);
        return true;
    }

    /// <summary>FFmpeg's WAV demuxer on stdin must see the format before the first data chunk.</summary>
    internal static byte[] ForPipe(byte[] bytes)
    {
        if (!TryRead(bytes, out var input) || input.FormatOffset < input.DataOffset)
            return bytes;

        // Move the complete chunk, including its pad. Keep seek tables, unknown chunks and payload bytes verbatim.
        var reordered = (byte[])bytes.Clone();
        bytes.AsSpan(input.FormatOffset, input.FormatLength).CopyTo(reordered.AsSpan(input.DataOffset));
        bytes.AsSpan(input.DataOffset, input.FormatOffset - input.DataOffset)
            .CopyTo(reordered.AsSpan(input.DataOffset + input.FormatLength));
        return reordered;
    }
}
