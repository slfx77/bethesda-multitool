using System.IO.Compression;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Models;
using BethesdaMultitool.Core.Formats.Esm.Conversion.Processing;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.Esm.Conversion;

/// <summary>
///     Shared helper methods for ESM analysis operations.
/// </summary>
public static class EsmHelpers
{
    /// <summary>
    ///     Lenient sibling of <see cref="DecompressZlib(byte[], int)" /> for salvaging truncated streams (memory-dump
    ///     data preservation). Inflates as much as possible and returns whatever bytes came out together
    ///     with whether the full declared size was reached, instead of throwing on a short result. A
    ///     complete stream returns the full payload with <c>IsComplete=true</c>; a stream cut short in the
    ///     dump returns its decompressible prefix with <c>IsComplete=false</c>; unrecoverable garbage
    ///     (bad zlib header, nothing inflates) returns an empty array.
    /// </summary>
    public static (byte[] Data, bool IsComplete) DecompressZlibPartial(byte[] compressedData, int decompressedSize)
    {
        // Strict zlib path first — a complete, valid stream inflates to exactly the declared size.
        try
        {
            using var inputStream = new MemoryStream(compressedData);
            using var zlibStream = new ZLibStream(inputStream, CompressionMode.Decompress);
            using var outputStream = new MemoryStream(decompressedSize);
            zlibStream.CopyTo(outputStream);
            var result = outputStream.ToArray();
            if (result.Length >= decompressedSize)
            {
                return (result, true);
            }

            if (result.Length > 0)
            {
                return (result, false); // ended short without throwing — treat as partial
            }
        }
        catch (InvalidDataException)
        {
            // Truncated/corrupt: the trailing Adler-32 (and possibly the final block) is missing. Fall
            // through to a raw-DEFLATE inflate that keeps the bytes produced before the cut.
        }

        // Raw-DEFLATE inflate: skip the 2-byte zlib (CMF/FLG) header and keep whatever inflates. Do NOT
        // chop a trailing checksum here (unlike DecompressZlib's complete-stream fallback) — a truncated
        // stream has no Adler-32 to chop, and CopyTo writes each chunk before any truncation throw.
        if (compressedData.Length > 2)
        {
            using var rawInput = new MemoryStream(compressedData, 2, compressedData.Length - 2);
            using var deflateStream = new DeflateStream(rawInput, CompressionMode.Decompress);
            using var rawOutput = new MemoryStream(decompressedSize);
            try
            {
                deflateStream.CopyTo(rawOutput);
            }
            catch (InvalidDataException)
            {
                // Keep the bytes inflated before the truncation point.
            }

            var partial = rawOutput.ToArray();
            if (partial.Length > 0)
            {
                return (partial, partial.Length >= decompressedSize);
            }
        }

        return ([], false);
    }

    /// <summary>
    ///     Decompresses zlib-compressed data.
    /// </summary>
    public static byte[] DecompressZlib(byte[] compressedData, int decompressedSize)
    {
        try
        {
            using var inputStream = new MemoryStream(compressedData);
            using var zlibStream = new ZLibStream(inputStream, CompressionMode.Decompress);
            return InflateExactly(zlibStream, decompressedSize);
        }
        catch (InvalidDataException ex)
        {
            if (compressedData.Length > 6)
            {
                try
                {
                    using var rawInput = new MemoryStream(compressedData, 2, compressedData.Length - 6);
                    using var deflateStream = new DeflateStream(rawInput, CompressionMode.Decompress);
                    using var rawOutput = new MemoryStream(decompressedSize);
                    deflateStream.CopyTo(rawOutput);
                    var rawResult = rawOutput.ToArray();

                    if (rawResult.Length == decompressedSize)
                    {
                        return rawResult;
                    }
                }
                catch (InvalidDataException)
                {
                    // Fall through to detailed error below.
                }
            }

            var header = compressedData.Length >= 2
                ? $"{compressedData[0]:X2} {compressedData[1]:X2}"
                : "<none>";
            var cm = compressedData.Length >= 1 ? compressedData[0] & 0x0F : 0;
            var cinfo = compressedData.Length >= 1 ? compressedData[0] >> 4 : 0;
            var fdict = compressedData.Length >= 2 && (compressedData[1] & 0x20) != 0;
            var checkOk = compressedData.Length >= 2 && ((compressedData[0] << 8) + compressedData[1]) % 31 == 0;

            throw new InvalidDataException(
                $"Zlib decompression failed: {ex.Message} (header={header}, cm={cm}, cinfo={cinfo}, fdict={fdict}, checkOk={checkOk}, " +
                $"compressedLen={compressedData.Length}, expectedLen={decompressedSize})",
                ex);
        }
    }

    /// <summary>
    ///     <see cref="DecompressZlib(byte[], int)" /> over a span, without copying the compressed bytes. A
    ///     stream the strict path rejects takes the array overload, so the raw-DEFLATE fallback and its error
    ///     are exactly that overload's.
    /// </summary>
    internal static unsafe byte[] DecompressZlib(ReadOnlySpan<byte> compressedData, int decompressedSize)
    {
        if (compressedData.IsEmpty)
        {
            return DecompressZlib(compressedData.ToArray(), decompressedSize);
        }

        try
        {
            fixed (byte* start = compressedData)
            {
                using var inputStream = new UnmanagedMemoryStream(start, compressedData.Length);
                using var zlibStream = new ZLibStream(inputStream, CompressionMode.Decompress);
                return InflateExactly(zlibStream, decompressedSize);
            }
        }
        catch (InvalidDataException)
        {
            return DecompressZlib(compressedData.ToArray(), decompressedSize);
        }
    }

    /// <summary>
    ///     Reads a decompressing stream to its end straight into one array of <paramref name="size" /> bytes.
    ///     It reads to the end as <c>CopyTo</c> did, so zlib still checks the trailing Adler-32, and a stream of
    ///     any other length throws the same <see cref="InvalidDataException" /> as the MemoryStream and
    ///     <c>ToArray</c> copy it replaces, which held every payload twice.
    /// </summary>
    private static byte[] InflateExactly(Stream decompressor, int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        var result = GC.AllocateUninitializedArray<byte>(size);
        var filled = 0;
        int read;
        while (filled < size && (read = decompressor.Read(result, filled, size - filled)) > 0)
        {
            filled += read;
        }

        long produced = filled;
        if (filled == size)
        {
            Span<byte> rest = stackalloc byte[256];
            while ((read = decompressor.Read(rest)) > 0)
            {
                produced += read;
            }
        }

        return produced != size
            ? throw new InvalidDataException($"Decompression produced {produced} bytes, expected {size}")
            : result;
    }

    /// <summary>
    ///     Gets decompressed record data.
    /// </summary>
    public static byte[] GetRecordData(byte[] fileData, AnalyzerRecordInfo rec, bool bigEndian)
    {
        var start = (long)rec.Offset + rec.RecordHeaderSize;
        if (rec.Offset < 0 || rec.RecordHeaderSize < 0 || start < 0 || start > fileData.LongLength ||
            rec.DataSize > int.MaxValue || rec.DataSize > fileData.LongLength - start)
        {
            throw new InvalidDataException($"{rec.Signature} 0x{rec.FormId:X8}: payload at 0x{start:X}, " +
                $"declared={rec.DataSize}, available={Math.Max(0, fileData.LongLength - start)}");
        }
        var rawData = fileData.AsSpan((int)start, (int)rec.DataSize);
        var isCompressed = (rec.Flags & 0x00040000) != 0;

        if (isCompressed)
        {
            if (rawData.Length < 4)
            {
                throw new InvalidDataException($"{rec.Signature} 0x{rec.FormId:X8}: truncated compressed size at 0x{start:X}");
            }
            var decompressedSize = bigEndian
                ? BinaryUtils.ReadUInt32BE(rawData)
                : BinaryUtils.ReadUInt32LE(rawData);
            if (decompressedSize > int.MaxValue)
            {
                throw new InvalidDataException($"{rec.Signature} 0x{rec.FormId:X8}: decoded length {decompressedSize} exceeds supported length");
            }
            return DecompressZlib(rawData[4..].ToArray(), (int)decompressedSize);
        }

        return rawData.ToArray();
    }

    /// <summary>
    ///     Returns a hex dump string representation of binary data.
    /// </summary>
    public static string HexDump(byte[] data, int maxBytes = -1)
    {
        var sb = new StringBuilder();
        var length = maxBytes > 0 ? Math.Min(data.Length, maxBytes) : data.Length;

        for (var i = 0; i < length; i += 16)
        {
            sb.Append($"0x{i:X8}: ");

            // Hex bytes
            for (var j = 0; j < 16; j++)
            {
                if (i + j < length)
                    sb.Append($"{data[i + j]:X2} ");
                else
                    sb.Append("   ");
            }

            sb.Append(' ');

            // ASCII representation
            for (var j = 0; j < 16 && i + j < length; j++)
            {
                var b = data[i + j];
                sb.Append(b is >= 32 and < 127 ? (char)b : '.');
            }

            sb.AppendLine();
        }

        return sb.ToString();
    }

    /// <summary>
    ///     Gets the label for a GRUP record based on its group type.
    /// </summary>
    public static string GetGroupLabel(byte[] data, int offset, bool bigEndian)
    {
        if (offset + 16 > data.Length)
            return "GRUP (truncated)";

        var groupType = BinaryUtils.ReadInt32(data, offset + 12, bigEndian);
        var labelBytes = data.AsSpan(offset + 8, 4);

        return groupType switch
        {
            0 => $"GRUP Top '{Encoding.ASCII.GetString(labelBytes)}'", // Top-level (record type)
            1 => $"GRUP World {BinaryUtils.ReadUInt32(labelBytes, 0, bigEndian):X8}", // World children
            2 or 3 => $"GRUP Block {BinaryUtils.ReadInt32(labelBytes, 0, bigEndian)}", // Interior/Exterior cell block
            4 or 5 => $"GRUP Sub-Block {BinaryUtils.ReadInt32(labelBytes, 0, bigEndian)}", // Interior/Exterior cell sub-block
            6 => $"GRUP Cell {BinaryUtils.ReadUInt32(labelBytes, 0, bigEndian):X8}", // Cell children
            7 => $"GRUP Topic {BinaryUtils.ReadUInt32(labelBytes, 0, bigEndian):X8}", // Topic children
            8 => $"GRUP Persistent {BinaryUtils.ReadUInt32(labelBytes, 0, bigEndian):X8}", // Cell persistent
            9 => $"GRUP Temporary {BinaryUtils.ReadUInt32(labelBytes, 0, bigEndian):X8}", // Cell temporary
            10 => $"GRUP VisibleDistant {BinaryUtils.ReadUInt32(labelBytes, 0, bigEndian):X8}", // Visible distant
            _ => $"GRUP Type {groupType}"
        };
    }

    /// <summary>
    ///     Builds a dictionary mapping FormID to Editor ID (EDID) for all records in the file.
    /// </summary>
    public static Dictionary<uint, string> BuildFormIdToEdidMap(byte[] data, bool bigEndian)
    {
        var map = new Dictionary<uint, string>();
        var records = EsmRecordParser.ScanAllRecords(data, bigEndian);

        foreach (var rec in records)
        {
            if (rec.Signature == "GRUP")
                continue;

            try
            {
                var recordData = GetRecordData(data, rec, bigEndian);
                var subrecords = EsmRecordParser.ParseSubrecords(recordData, bigEndian);

                var edidSub = subrecords.FirstOrDefault(s => s.Signature == "EDID");
                if (edidSub != null && edidSub.Data.Length > 0)
                {
                    var edid = Encoding.ASCII.GetString(edidSub.Data).TrimEnd('\0');
                    if (!string.IsNullOrEmpty(edid))
                        map[rec.FormId] = edid;
                }
            }
            catch
            {
                // Skip records that fail to parse
            }
        }

        return map;
    }
}
