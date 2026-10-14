using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egm;

/// <summary>Writes an independent five-vertex EGM with known principal-component values in both families.</summary>
internal static class EgmFixture
{
    /// <summary>The scales of the two symmetric modes and then the one asymmetric mode.</summary>
    private static readonly float[] Scales = [0.5f, 0.25f, 2];

    /// <summary>Each mode's five XYZ triples, in the order of <see cref="Scales" />.</summary>
    private static readonly short[][] Values =
    [
        [2, 0, 0, 0, 4, 0, 0, 0, 6, 8, 0, 0, 0, 10, 0],
        [0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 4, 0, 0, 0, -8],
        [-1, 0, 0, 0, 1, 0, 0, 0, 1, 0, 0, 1, 1, 0, 0],
    ];

    /// <summary>Creates two symmetric and one asymmetric mode, including nonzero statistical suffix displacements.</summary>
    /// <param name="basisKey">The explicit opaque basis identity to encode for a test case.</param>
    /// <returns>A fresh independent 166-byte FREGM002 fixture.</returns>
    internal static byte[] Create(uint basisKey = 2001060901)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write("FREGM002"u8);
        writer.Write(5u);
        writer.Write(2u);
        writer.Write(1u);
        writer.Write(basisKey);
        writer.Write(new byte[40]);
        for (var mode = 0; mode < Scales.Length; mode++)
        {
            WriteMode(writer, Scales[mode], Values[mode]);
        }
        writer.Flush();
        return stream.ToArray();
    }

    /// <summary>
    ///     Creates the same document in the PlayStation 3 layout: the magic and the reserved bytes as stored, every header
    ///     word, scale and packed component big-endian. Written field by field with big-endian stores, not by swapping the
    ///     little-endian fixture's bytes.
    /// </summary>
    /// <param name="basisKey">The explicit opaque basis identity to encode for a test case.</param>
    /// <returns>A fresh independent 166-byte big-endian FREGM002 fixture.</returns>
    internal static byte[] CreateBigEndian(uint basisKey = 2001060901)
    {
        var bytes = new byte[166];
        "FREGM002"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), 5);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), 2);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(16), 1);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(20), basisKey);
        var offset = 64;
        for (var mode = 0; mode < Scales.Length; mode++)
        {
            BinaryPrimitives.WriteSingleBigEndian(bytes.AsSpan(offset), Scales[mode]);
            offset += 4;
            foreach (var value in Values[mode])
            {
                BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(offset), value);
                offset += 2;
            }
        }
        return bytes;
    }

    /// <summary>Writes the known float scale and original signed XYZ shorts for one mode.</summary>
    /// <param name="writer">The caller-owned fixture writer, left open by this helper.</param>
    /// <param name="scale">The exact source float32 multiplier.</param>
    /// <param name="values">The known complete signed XYZ payload to emit in order.</param>
    private static void WriteMode(BinaryWriter writer, float scale, ReadOnlySpan<short> values)
    {
        writer.Write(scale);
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }
}
