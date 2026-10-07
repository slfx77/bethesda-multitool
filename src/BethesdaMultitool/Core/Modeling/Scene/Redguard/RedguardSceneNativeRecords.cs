using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>
///     Bounded decoding of the two RGM chunks the scene keeps as NATIVE rows with their fields spelled out, never as
///     typed scene content: MPSL lights (until Shared's SceneLight, SA-L1) and MPMK markers (until SceneMarker, SA-L2).
///     The layouts are the legacy parser's (<see cref="RedguardRgmFile" />, measured against all 27 retail maps): MPSL
///     is a u32 count and 42-byte records, MPMK a u32 count, then the 12-byte positions, then one used-flag byte per
///     marker (13n bytes after the count, not 13-byte records). A payload that does not tile is reported, not guessed.
/// </summary>
internal static class RedguardSceneNativeRecords
{
    /// <summary>Bytes in one MPSL light record.</summary>
    internal const int LightRecordBytes = RedguardRgmFile.LightRecordLength;

    /// <summary>The most rows one chunk may declare (the staged source rows' bound).</summary>
    internal const int MaximumRows = 16384;

    /// <summary>Decodes an MPSL payload, or returns null with the reason when it does not tile.</summary>
    /// <param name="payload">The chunk payload.</param>
    /// <param name="token">Cancels between rows.</param>
    /// <param name="reason">Why the payload was not decoded, or null.</param>
    /// <returns>The lights, or null.</returns>
    internal static IReadOnlyList<RedguardRgmLight>? Lights(ReadOnlySpan<byte> payload, CancellationToken token,
        out string? reason)
    {
        var count = Count(payload, LightRecordBytes, 0, out reason);
        if (count is null)
        {
            return null;
        }

        var rows = new List<RedguardRgmLight>(count.Value);
        for (var i = 0; i < count.Value; i++)
        {
            token.ThrowIfCancellationRequested();
            var row = payload.Slice(4 + LightRecordBytes * i, LightRecordBytes);
            rows.Add(new RedguardRgmLight(i, (int)BinaryPrimitives.ReadUInt32LittleEndian(row[4..]), Vector(row[8..]),
                BinaryPrimitives.ReadUInt16LittleEndian(row[20..]), BinaryPrimitives.ReadInt16LittleEndian(row[22..]),
                BinaryPrimitives.ReadInt16LittleEndian(row[24..]), BinaryPrimitives.ReadInt16LittleEndian(row[26..]),
                BinaryPrimitives.ReadInt16LittleEndian(row[28..])));
        }

        return rows.AsReadOnly();
    }

    /// <summary>Decodes an MPMK payload, or returns null with the reason when it does not tile.</summary>
    /// <param name="payload">The chunk payload.</param>
    /// <param name="token">Cancels between rows.</param>
    /// <param name="reason">Why the payload was not decoded, or null.</param>
    /// <returns>The markers, or null.</returns>
    internal static IReadOnlyList<RedguardRgmMarker>? Markers(ReadOnlySpan<byte> payload, CancellationToken token,
        out string? reason)
    {
        var count = Count(payload, 12, 1, out reason);
        if (count is null)
        {
            return null;
        }

        var rows = new List<RedguardRgmMarker>(count.Value);
        for (var i = 0; i < count.Value; i++)
        {
            token.ThrowIfCancellationRequested();
            rows.Add(new RedguardRgmMarker(i, Vector(payload[(4 + 12 * i)..]), payload[4 + 12 * count.Value + i] != 0));
        }

        return rows.AsReadOnly();
    }

    private static int? Count(ReadOnlySpan<byte> payload, int stride, int trailingBytesPerRow, out string? reason)
    {
        reason = null;
        if (payload.IsEmpty)
        {
            return 0;
        }

        if (payload.Length < 4)
        {
            reason = "the payload is shorter than its row count";
            return null;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        if (count > MaximumRows || 4L + count * (long)(stride + trailingBytesPerRow) != payload.Length)
        {
            reason = "the declared row count exceeds its allowance or does not tile the payload";
            return null;
        }

        return (int)count;
    }

    private static RedguardRgmVector Vector(ReadOnlySpan<byte> bytes) => new(
        BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]),
        BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]));
}
