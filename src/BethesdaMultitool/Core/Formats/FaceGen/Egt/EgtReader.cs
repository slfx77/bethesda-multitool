using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.FaceGen.Egt;

/// <summary>
///     Reads the little-endian FREGT003 FaceGen texture-morph layout strictly: exact length, bounded dimensions and morph
///     counts, finite scales. It is the only EGT decoder the products use (render, export and the Actors tab reach it
///     through <c>EgtRenderSource</c>).
/// </summary>
/// <remarks>
///     <para>
///         Layout: a 64-byte header (<c>FREGT003</c>; u32 rows at 8, cols at 12, symmetric count at 16, asymmetric count
///         at 20, an opaque basis word at 24, 36 reserved bytes), then every symmetric and then every asymmetric morph as a
///         float32 scale and three channel planes (R, G, B) of <c>rows</c> rows, each row <c>cols</c> signed bytes padded
///         to a multiple of eight. Rows are stored bottom to top; FgEgtFileIO_ParseEgtFile fills them back to front, and
///         so does this reader, so the planes come out in image order. Padding is skipped, as the engine skips it.
///     </para>
///     <para>
///         Retail census (2026-10-10, every <c>.egt</c> in the meshes archives): Oblivion 20, Fallout 3 36, New Vegas 36
///         (and the same 36 in the 1.0 disc, Xbox 360 and PlayStation 3 builds), all accepted: 32, 64 or 256 texels square,
///         50 symmetric and 0 asymmetric morphs, basis word 81, reserved bytes zero, no row padding.
///     </para>
///     <para>
///         The retired <c>EgtParser</c> returned null for a short header, a wrong magic, a zero or negative dimension or a
///         morph that ran past the end, and the callers drew such an EGT as if it were missing; it accepted trailing
///         bytes, non-finite and overflowing scales, and threw <see cref="OverflowException" /> on a count above
///         <see cref="int.MaxValue" />. Every one of those is a refusal here, with its reason.
///     </para>
/// </remarks>
internal static class EgtReader
{
    /// <summary>Bytes before the first morph.</summary>
    internal const int HeaderSize = 64;

    /// <summary>Maximum encoded input supported by this bounded reader (the carving profile's EGT limit).</summary>
    internal const int MaximumEncodedBytes = 16 * 1024 * 1024;

    /// <summary>Maximum rows or columns; the largest retail EGT is 256 x 256.</summary>
    internal const int MaximumDimension = 4096;

    /// <summary>Maximum symmetric or asymmetric morphs, the carving profile's per-family cap.</summary>
    internal const int MaximumMorphsPerFamily = 200;

    /// <summary>Channel planes per morph: R, G and B.</summary>
    internal const int ChannelCount = 3;

    /// <summary>Each stored row is padded to a multiple of this many bytes.</summary>
    private const int RowAlignment = 8;

    /// <summary>Parses both morph families and keeps the header and the source hash.</summary>
    /// <param name="bytes">One complete encoded document; retained data is copied before returning.</param>
    /// <param name="cancellationToken">Cancellation checked before allocation and per morph.</param>
    /// <returns>An owned document whose planes are in image order.</returns>
    /// <exception cref="NotSupportedException">The magic, the input size or a declared bound is unsupported.</exception>
    /// <exception cref="InvalidDataException">The framing, a dimension, the exact length or a scale is invalid.</exception>
    /// <exception cref="OperationCanceledException">Cancellation is requested.</exception>
    internal static EgtDocument Read(ReadOnlySpan<byte> bytes, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (bytes.Length < HeaderSize)
        {
            throw new InvalidDataException("EGT header is truncated.");
        }

        if (bytes.Length > MaximumEncodedBytes)
        {
            throw new NotSupportedException($"EGT exceeds the {MaximumEncodedBytes}-byte input limit.");
        }

        if (!bytes[..8].SequenceEqual("FREGT003"u8))
        {
            throw new NotSupportedException("Only little-endian FREGT003 input is supported.");
        }

        var rows = BinaryPrimitives.ReadUInt32LittleEndian(bytes[8..]);
        var cols = BinaryPrimitives.ReadUInt32LittleEndian(bytes[12..]);
        var symmetricCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes[16..]);
        var asymmetricCount = BinaryPrimitives.ReadUInt32LittleEndian(bytes[20..]);
        if (rows == 0 || cols == 0)
        {
            throw new InvalidDataException("EGT requires a nonempty texel domain.");
        }

        if (rows > MaximumDimension || cols > MaximumDimension || symmetricCount > MaximumMorphsPerFamily ||
            asymmetricCount > MaximumMorphsPerFamily)
        {
            throw new NotSupportedException("EGT declared dimensions or morph counts exceed this reader's bounded profile.");
        }

        var stride = AlignedRowStride((int)cols);
        var expectedSize = HeaderSize +
                           ((long)symmetricCount + asymmetricCount) * (4L + ChannelCount * (long)stride * rows);
        if (expectedSize != bytes.Length)
        {
            throw new InvalidDataException(
                $"EGT exact encoded length is {expectedSize}, but the input has {bytes.Length} bytes.");
        }

        var offset = HeaderSize;
        var symmetric = ReadMorphs(bytes, ref offset, (int)cols, (int)rows, (int)symmetricCount, cancellationToken);
        var asymmetric = ReadMorphs(bytes, ref offset, (int)cols, (int)rows, (int)asymmetricCount, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return new EgtDocument((int)rows, (int)cols, bytes[..HeaderSize].ToArray(), symmetric, asymmetric,
            Convert.ToHexString(SHA256.HashData(bytes)), bytes.Length);
    }

    /// <summary>The stored length of one row of <paramref name="cols" /> texels: rounded up to eight bytes.</summary>
    /// <param name="cols">The texel columns, already bounded.</param>
    /// <returns>The padded row length in bytes.</returns>
    internal static int AlignedRowStride(int cols)
    {
        return (cols + RowAlignment - 1) & ~(RowAlignment - 1);
    }

    /// <summary>Reads one morph family after the complete length was validated with wide arithmetic.</summary>
    private static EgtMorph[] ReadMorphs(ReadOnlySpan<byte> bytes, ref int offset, int cols, int rows, int count,
        CancellationToken cancellationToken)
    {
        var morphs = new EgtMorph[count];
        for (var index = 0; index < morphs.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scale = BinaryPrimitives.ReadSingleLittleEndian(bytes[offset..]);
            offset += 4;
            if (!float.IsFinite(scale))
            {
                throw new InvalidDataException("EGT contains a non-finite morph scale.");
            }

            if (!float.IsFinite(scale * sbyte.MinValue))
            {
                throw new InvalidDataException("EGT scaled texel delta overflows a finite value.");
            }

            var red = ReadChannel(bytes, ref offset, cols, rows);
            var green = ReadChannel(bytes, ref offset, cols, rows);
            var blue = ReadChannel(bytes, ref offset, cols, rows);
            morphs[index] = new EgtMorph { Scale = scale, DeltaR = red, DeltaG = green, DeltaB = blue };
        }

        return morphs;
    }

    /// <summary>Copies one channel plane, reversing the stored row order and dropping the row padding.</summary>
    private static sbyte[] ReadChannel(ReadOnlySpan<byte> bytes, ref int offset, int cols, int rows)
    {
        var stride = AlignedRowStride(cols);
        var channel = new sbyte[cols * rows];
        var destination = MemoryMarshal.AsBytes(channel.AsSpan());
        for (var fileRow = 0; fileRow < rows; fileRow++)
        {
            bytes.Slice(offset, cols).CopyTo(destination.Slice((rows - 1 - fileRow) * cols, cols));
            offset += stride;
        }

        return channel;
    }
}
