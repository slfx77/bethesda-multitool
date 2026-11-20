using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>
///     The masters a Morrowind plugin names (DIALOGUE-STORY-ORDER second fix list B3): the MAST subrecords of its TES3
///     header record (xEdit wbDefinitionsTES3.pas: TES3 holds HEDR, then MAST and DATA pairs), read from the first
///     record only. A TES3 record header is 16 bytes (type, size, an unknown word, flags); a subrecord header 8 (type,
///     size). Little-endian, as every TES3 plugin.
/// </summary>
internal static class Tes3PluginMasters
{
    /// <summary>The largest TES3 header record read (a header names its masters in a few hundred bytes).</summary>
    private const int MaxHeaderSize = 1024 * 1024;

    /// <summary>
    ///     The masters <paramref name="path" />'s TES3 header names, in stored order; null when there is no file, it
    ///     cannot be read, or it does not start with a TES3 record.
    /// </summary>
    internal static IReadOnlyList<string>? TryReadFile(string? path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }

        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var prefix = new byte[16];
            if (input.Read(prefix) != prefix.Length || !prefix.AsSpan(0, 4).SequenceEqual("TES3"u8))
            {
                return null;
            }

            var size = BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(4));
            if (size > MaxHeaderSize || size > input.Length - 16)
            {
                return null;
            }

            var record = new byte[16 + size];
            prefix.CopyTo(record, 0);
            input.ReadExactly(record.AsSpan(16));
            return Read(record);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    ///     The masters of a TES3 header record given whole (its 16-byte header, then its subrecords); null when the
    ///     bytes are not a TES3 record or a subrecord runs past the record.
    /// </summary>
    internal static IReadOnlyList<string>? Read(ReadOnlySpan<byte> record)
    {
        if (record.Length < 16 || !record[..4].SequenceEqual("TES3"u8))
        {
            return null;
        }

        var end = 16 + (long)BinaryPrimitives.ReadUInt32LittleEndian(record[4..]);
        if (end > record.Length)
        {
            return null;
        }

        var masters = new List<string>();
        var position = 16;
        while (position + 8 <= end)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(record[(position + 4)..]);
            if (position + 8 + (long)size > end)
            {
                return null;
            }

            if (record.Slice(position, 4).SequenceEqual("MAST"u8))
            {
                var name = record.Slice(position + 8, (int)size);
                var zero = name.IndexOf((byte)0);
                masters.Add(Encoding.Latin1.GetString(zero >= 0 ? name[..zero] : name));
            }

            position += 8 + (int)size;
        }

        return masters;
    }
}
