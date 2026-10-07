using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Redguard;

namespace BethesdaMultitool.Core.Modeling.Scene.Redguard;

/// <summary>Bounded selective RGM fields from the retained source layout, without allocating script or nav graphs.</summary>
internal static class RedguardSceneRecords
{
    /// <summary>Reads MPOB rows, preserving the raw position, angle words and nonmesh rows.</summary>
    internal static IReadOnlyList<RedguardRgmPlacement> Objects(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        var count = Count(payload, 66);
        var rows = new List<RedguardRgmPlacement>(count);
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var row = payload.Slice(4 + 66 * i, 66);
            rows.Add(new RedguardRgmPlacement(i, U16(row[4..]), Name(row.Slice(6, 9)), Name(row.Slice(15, 9)),
                U16(row[24..]) != 0, Vector(row[26..]), Vector(row[38..]),
                BinaryPrimitives.ReadInt16LittleEndian(row[56..]), U16(row[58..]), U16(row[54..])));
        }

        return rows.AsReadOnly();
    }

    /// <summary>Reads MPSO's 4.28 words without normalization, decomposition or loss of source order.</summary>
    internal static IReadOnlyList<RedguardRgmStaticMesh> Statics(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        var count = Count(payload, 66);
        var rows = new List<RedguardRgmStaticMesh>(count);
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var row = payload.Slice(4 + 66 * i, 66);
            var rotation = new int[9];
            for (var k = 0; k < rotation.Length; k++)
            {
                rotation[k] = BinaryPrimitives.ReadInt32LittleEndian(row[(28 + 4 * k)..]);
            }

            rows.Add(new RedguardRgmStaticMesh(i, Name(row.Slice(4, 12)), Vector(row[16..]), Array.AsReadOnly(rotation)));
        }

        return rows.AsReadOnly();
    }

    /// <summary>Reads MPSF position and archive/record identity; dimensions require independent companion evidence.</summary>
    internal static IReadOnlyList<RedguardRgmFlat> Flats(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        var count = Count(payload, 24);
        var rows = new List<RedguardRgmFlat>(count);
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var row = payload.Slice(4 + 24 * i, 24);
            var texture = U16(row[20..]);
            rows.Add(new RedguardRgmFlat(i, Vector(row[8..]), texture >> 7, texture & 127));
        }

        return rows.AsReadOnly();
    }

    private static int Count(ReadOnlySpan<byte> payload, int stride)
    {
        if (payload.IsEmpty)
        {
            return 0;
        }

        if (payload.Length < 4)
        {
            throw new InvalidDataException("An RGM row count is truncated.");
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(payload);
        if (count > 16384 || 4L + count * (long)stride != payload.Length)
        {
            throw new InvalidDataException("RGM scene rows exceed their allowance or do not tile their chunk.");
        }

        return (int)count;
    }

    private static ushort U16(ReadOnlySpan<byte> bytes) => BinaryPrimitives.ReadUInt16LittleEndian(bytes);

    private static RedguardRgmVector Vector(ReadOnlySpan<byte> bytes) => new(
        BinaryPrimitives.ReadInt32LittleEndian(bytes), BinaryPrimitives.ReadInt32LittleEndian(bytes[4..]),
        BinaryPrimitives.ReadInt32LittleEndian(bytes[8..]));

    private static string Name(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? bytes : bytes[..end]);
    }
}
