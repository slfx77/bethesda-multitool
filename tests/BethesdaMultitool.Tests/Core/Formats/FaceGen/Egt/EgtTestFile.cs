using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egt;

/// <summary>
///     Writes FREGT003 bytes for the EGT tests without the product's code: planes are given in image order and written the
///     way the engine stores them, rows bottom to top, each padded to a multiple of eight bytes.
/// </summary>
internal static class EgtTestFile
{
    /// <summary>Encodes a document: the header, then every symmetric and every asymmetric morph.</summary>
    /// <param name="rows">Texel rows.</param>
    /// <param name="cols">Texel columns.</param>
    /// <param name="symmetric">The symmetric family.</param>
    /// <param name="asymmetric">The asymmetric family, or null for none.</param>
    /// <param name="basisKey">The word at byte 24 (81 in every retail file).</param>
    /// <param name="padding">The byte written into row padding (zero in every retail file, which has none).</param>
    /// <returns>The complete file bytes.</returns>
    internal static byte[] Build(int rows, int cols, Morph[] symmetric, Morph[]? asymmetric = null, uint basisKey = 81,
        byte padding = 0)
    {
        asymmetric ??= [];
        var stride = (cols + 7) / 8 * 8;
        var bytes = new byte[64 + (symmetric.Length + asymmetric.Length) * (4 + 3 * stride * rows)];
        "FREGT003"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), (uint)rows);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), (uint)cols);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), (uint)symmetric.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(20), (uint)asymmetric.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), basisKey);
        var offset = 64;
        foreach (var morph in symmetric.Concat(asymmetric))
        {
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(offset), morph.Scale);
            offset += 4;
            foreach (var plane in new[] { morph.Red, morph.Green, morph.Blue })
            {
                for (var fileRow = 0; fileRow < rows; fileRow++)
                {
                    var imageRow = rows - 1 - fileRow;
                    for (var column = 0; column < stride; column++)
                    {
                        bytes[offset + column] = column < cols
                            ? unchecked((byte)plane[imageRow * cols + column])
                            : padding;
                    }

                    offset += stride;
                }
            }
        }

        return bytes;
    }

    /// <summary>A morph whose texels are position-coded per plane, so a flipped, shifted or swapped plane shows.</summary>
    /// <param name="rows">Texel rows.</param>
    /// <param name="cols">Texel columns.</param>
    /// <param name="scale">The morph scale.</param>
    /// <param name="seed">Offsets the codes so two morphs differ.</param>
    /// <returns>The morph, planes in image order.</returns>
    internal static Morph Ramp(int rows, int cols, float scale, int seed)
    {
        return new Morph(scale, Plane(rows, cols, seed), Plane(rows, cols, seed + 41), Plane(rows, cols, seed + 83));
    }

    private static sbyte[] Plane(int rows, int cols, int seed)
    {
        var plane = new sbyte[rows * cols];
        for (var index = 0; index < plane.Length; index++)
        {
            plane[index] = unchecked((sbyte)(index * 7 + seed - 128));
        }

        return plane;
    }

    /// <summary>One morph to write: a scale and its R, G and B planes in image order (top row first).</summary>
    /// <param name="Scale">The float32 scale.</param>
    /// <param name="Red">Red deltas, rows * cols.</param>
    /// <param name="Green">Green deltas, rows * cols.</param>
    /// <param name="Blue">Blue deltas, rows * cols.</param>
    internal sealed record Morph(float Scale, sbyte[] Red, sbyte[] Green, sbyte[] Blue);
}
