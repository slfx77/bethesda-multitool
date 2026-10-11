using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.FaceGen.Egt;

/// <summary>
///     A frozen, test-only copy of the EGT parser the product retired in A11: <c>EgtParser.Parse</c> exactly as it stood at
///     0628dd1a, with only the type names and braces changed. Nothing in the product calls it.
/// </summary>
/// <remarks>
///     It is the bit-pattern oracle the strict <c>EgtReader</c> must reproduce on every retail file, and it deliberately keeps
///     the retired reading: null for a short header, a wrong magic, a zero or negative dimension or a morph that runs past
///     the end (the callers then drew the slot untinted); trailing bytes and any scale accepted; and a count above
///     <see cref="int.MaxValue" /> wrapping to a negative array length, which throws <see cref="OverflowException" />. The
///     refusal controls use it to show what the old path did with each malformed input. Do not "fix" it.
/// </remarks>
internal static class LegacyEgtParserOracle
{
    private const string ExpectedMagic = "FREGT003";
    private const int HeaderSize = 64;
    private const int ChannelCount = 3;
    private const int RowAlignment = 8;

    /// <summary>Parses the retired way.</summary>
    /// <param name="data">The encoded bytes.</param>
    /// <returns>The permissive parse, or null.</returns>
    internal static Document? Parse(byte[] data)
    {
        if (data.Length < HeaderSize)
        {
            return null;
        }

        var magic = Encoding.ASCII.GetString(data, 0, 8);
        if (magic != ExpectedMagic)
        {
            return null;
        }

        var rows = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(8));
        var cols = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(12));
        var symCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(16));
        var asymCount = (int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(20));

        if (cols <= 0 || rows <= 0)
        {
            return null;
        }

        var offset = HeaderSize;
        var symmetricMorphs = new Morph[symCount];
        for (var i = 0; i < symCount; i++)
        {
            var morph = ReadMorph(data, ref offset, cols, rows);
            if (morph == null)
            {
                return null;
            }

            symmetricMorphs[i] = morph;
        }

        var asymmetricMorphs = new Morph[asymCount];
        for (var i = 0; i < asymCount; i++)
        {
            var morph = ReadMorph(data, ref offset, cols, rows);
            if (morph == null)
            {
                return null;
            }

            asymmetricMorphs[i] = morph;
        }

        return new Document(cols, rows, symmetricMorphs, asymmetricMorphs);
    }

    private static Morph? ReadMorph(byte[] data, ref int offset, int cols, int rows)
    {
        if (offset + 4 > data.Length)
        {
            return null;
        }

        var scale = BinaryPrimitives.ReadSingleLittleEndian(data.AsSpan(offset));
        offset += 4;

        var rowStride = AlignTo(cols, RowAlignment);
        var channelSize = rowStride * rows;
        var totalSize = ChannelCount * channelSize;
        if (offset + totalSize > data.Length)
        {
            return null;
        }

        var r = ReadChannel(data, ref offset, cols, rows, rowStride);
        var g = ReadChannel(data, ref offset, cols, rows, rowStride);
        var b = ReadChannel(data, ref offset, cols, rows, rowStride);

        return new Morph(scale, r, g, b);
    }

    private static sbyte[] ReadChannel(byte[] data, ref int offset, int cols, int rows, int rowStride)
    {
        var channel = new sbyte[cols * rows];
        for (var fileRow = 0; fileRow < rows; fileRow++)
        {
            var destinationRow = rows - 1 - fileRow;
            var destinationOffset = destinationRow * cols;
            for (var col = 0; col < cols; col++)
            {
                channel[destinationOffset + col] = unchecked((sbyte)data[offset + col]);
            }

            offset += rowStride;
        }

        return channel;
    }

    private static int AlignTo(int value, int alignment)
    {
        return (value + alignment - 1) & ~(alignment - 1);
    }

    /// <summary>The retired parser's result.</summary>
    /// <param name="Cols">Texel columns.</param>
    /// <param name="Rows">Texel rows.</param>
    /// <param name="SymmetricMorphs">The symmetric family.</param>
    /// <param name="AsymmetricMorphs">The asymmetric family.</param>
    internal sealed record Document(int Cols, int Rows, Morph[] SymmetricMorphs, Morph[] AsymmetricMorphs);

    /// <summary>One retired morph: scale and image-order planes.</summary>
    /// <param name="Scale">The float32 scale.</param>
    /// <param name="DeltaR">Red deltas.</param>
    /// <param name="DeltaG">Green deltas.</param>
    /// <param name="DeltaB">Blue deltas.</param>
    internal sealed record Morph(float Scale, sbyte[] DeltaR, sbyte[] DeltaG, sbyte[] DeltaB);
}
