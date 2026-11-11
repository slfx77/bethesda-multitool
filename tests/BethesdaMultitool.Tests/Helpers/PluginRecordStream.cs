using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Tests.Helpers;

/// <summary>
///     A forward-only reader over a little-endian TES4-family plugin with 24-byte record and GRUP headers (Skyrim and
///     later, Starfield included): yields one main record at a time, decompressed when its 0x00040000 flag is set (u32
///     size, then a zlib stream), and keeps no record. Records the caller does not want are skipped by seeking, so a
///     1.4 GB master is walked without memory-mapping or loading it (SF-SCHEMA Fact 1). GRUP headers are stepped into,
///     never skipped, so every record of every group is seen once.
/// </summary>
internal static class PluginRecordStream
{
    private const int HeaderSize = 24;
    private const uint CompressedFlag = 0x00040000;

    /// <summary>
    ///     The plugin's main records, TES4 included. <paramref name="wanted" /> decides from the record type whether its
    ///     payload is read (true) or skipped (false: the record is yielded with an empty payload and no subrecords).
    /// </summary>
    public static IEnumerable<Record> Read(string path, Func<string, bool> wanted)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(wanted);
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16,
            FileOptions.SequentialScan);
        var header = new byte[HeaderSize];
        while (stream.Position < stream.Length)
        {
            stream.ReadExactly(header);
            var signature = Encoding.ASCII.GetString(header, 0, 4);
            var size = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
            if (signature == "GRUP")
            {
                continue; // the group's records follow its header
            }

            var flags = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8));
            var formId = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(12));
            var formVersion = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(20));
            if (!wanted(signature))
            {
                stream.Seek(size, SeekOrigin.Current);
                yield return new Record(signature, formId, flags, formVersion, []);
                continue;
            }

            var stored = new byte[size];
            stream.ReadExactly(stored);
            var payload = (flags & CompressedFlag) != 0 && stored.Length >= 4 ? Inflate(stored) : stored;
            yield return new Record(signature, formId, flags, formVersion, Subrecords(payload));
        }
    }

    private static byte[] Inflate(byte[] stored)
    {
        var length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(stored));
        var output = new byte[length];
        using var zlib = new ZLibStream(new MemoryStream(stored, 4, stored.Length - 4), CompressionMode.Decompress);
        zlib.ReadExactly(output);
        return output;
    }

    private static List<RawSubrecord> Subrecords(byte[] payload)
    {
        var subrecords = new List<RawSubrecord>();
        foreach (var sub in EsmSubrecordUtils.IterateSubrecords(payload, payload.Length, bigEndian: false))
        {
            subrecords.Add(new RawSubrecord(sub.Signature, payload.AsSpan(sub.DataOffset, sub.DataLength).ToArray()));
        }

        return subrecords;
    }

    /// <summary>One main record: its header fields and its subrecords (none when the caller skipped it).</summary>
    internal sealed record Record(
        string Signature,
        uint FormId,
        uint Flags,
        ushort FormVersion,
        IReadOnlyList<RawSubrecord> Subrecords);
}
