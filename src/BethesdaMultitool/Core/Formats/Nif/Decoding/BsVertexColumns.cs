using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The value rules of nif.xml's BSVertexData and BSVertexDataSSE, written once for both routes, and the strided
///     column readers of the model reader's bulk vertex decode (<c>NifVertexDataPackedDecoder</c>).
/// </summary>
/// <remarks>
///     <para>
///         A half float widens to binary32 through <see cref="System.Half" />, the expression of
///         <see cref="NifHalfFloatValue.ToSingle" /> and <c>BinaryUtils.HalfToFloat</c>; the widening is exact for every
///         finite binary16 value. A normbyte maps <c>b / 127.5 - 1</c> in float32, the mapping BMT's renderer uses.
///     </para>
///     <para>
///         Each column reader reads one field of <c>count</c> elements laid out <c>stride</c> bytes apart, the first at
///         <c>run[start]</c>, and writes element <c>i</c> to <c>target[i * lanes + lane]</c>. Float bits are kept as
///         stored (<see cref="BitConverter.UInt32BitsToSingle" />), as <see cref="NifFloatValue.Value" /> keeps them.
///         The readers check nothing beyond the spans' own bounds.
///     </para>
/// </remarks>
internal static class BsVertexColumns
{
    /// <summary>A half float widened to binary32 (exact for every finite value).</summary>
    /// <param name="bits">The stored binary16 bits.</param>
    public static float Half(ushort bits)
    {
        return (float)BitConverter.UInt16BitsToHalf(bits);
    }

    /// <summary>nif.xml's normbyte as BMT's renderer evaluates it: <c>b / 127.5 - 1</c> in float32.</summary>
    /// <param name="value">The stored byte.</param>
    public static float Unit(byte value)
    {
        return value / 127.5f - 1f;
    }

    /// <summary>A column of float32 values, read in the given byte order with their bits kept.</summary>
    /// <param name="run">The elements.</param>
    /// <param name="start">The field's offset in the first element.</param>
    /// <param name="stride">The bytes from one element to the next.</param>
    /// <param name="count">The elements to read.</param>
    /// <param name="bigEndian">Whether the floats are stored big-endian.</param>
    /// <param name="target">Where the values go.</param>
    /// <param name="lanes">The target entries per element.</param>
    /// <param name="lane">The entry of each element this column fills.</param>
    public static void Singles(ReadOnlySpan<byte> run, int start, int stride, int count, bool bigEndian,
        Span<float> target, int lanes, int lane)
    {
        if (bigEndian)
        {
            for (var i = 0; i < count; i++)
            {
                var bits = BinaryPrimitives.ReadUInt32BigEndian(run.Slice(start + i * stride, 4));
                target[i * lanes + lane] = BitConverter.UInt32BitsToSingle(bits);
            }

            return;
        }

        for (var i = 0; i < count; i++)
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(run.Slice(start + i * stride, 4));
            target[i * lanes + lane] = BitConverter.UInt32BitsToSingle(bits);
        }
    }

    /// <summary>A column of half floats widened by <see cref="Half" />, read in the given byte order.</summary>
    /// <param name="run">The elements.</param>
    /// <param name="start">The field's offset in the first element.</param>
    /// <param name="stride">The bytes from one element to the next.</param>
    /// <param name="count">The elements to read.</param>
    /// <param name="bigEndian">Whether the halves are stored big-endian.</param>
    /// <param name="target">Where the values go.</param>
    /// <param name="lanes">The target entries per element.</param>
    /// <param name="lane">The entry of each element this column fills.</param>
    public static void Halves(ReadOnlySpan<byte> run, int start, int stride, int count, bool bigEndian,
        Span<float> target, int lanes, int lane)
    {
        if (bigEndian)
        {
            for (var i = 0; i < count; i++)
            {
                target[i * lanes + lane] = Half(BinaryPrimitives.ReadUInt16BigEndian(run.Slice(start + i * stride, 2)));
            }

            return;
        }

        for (var i = 0; i < count; i++)
        {
            target[i * lanes + lane] = Half(BinaryPrimitives.ReadUInt16LittleEndian(run.Slice(start + i * stride, 2)));
        }
    }

    /// <summary>A column of normbytes mapped by <see cref="Unit" />.</summary>
    /// <param name="run">The elements.</param>
    /// <param name="start">The field's offset in the first element.</param>
    /// <param name="stride">The bytes from one element to the next.</param>
    /// <param name="count">The elements to read.</param>
    /// <param name="target">Where the values go.</param>
    /// <param name="lanes">The target entries per element.</param>
    /// <param name="lane">The entry of each element this column fills.</param>
    public static void UnitBytes(ReadOnlySpan<byte> run, int start, int stride, int count, Span<float> target,
        int lanes, int lane)
    {
        for (var i = 0; i < count; i++)
        {
            target[i * lanes + lane] = Unit(run[start + i * stride]);
        }
    }

    /// <summary>A column of bytes copied as stored.</summary>
    /// <param name="run">The elements.</param>
    /// <param name="start">The field's offset in the first element.</param>
    /// <param name="stride">The bytes from one element to the next.</param>
    /// <param name="count">The elements to read.</param>
    /// <param name="target">Where the bytes go.</param>
    /// <param name="lanes">The target entries per element.</param>
    /// <param name="lane">The entry of each element this column fills.</param>
    public static void Bytes(ReadOnlySpan<byte> run, int start, int stride, int count, Span<byte> target, int lanes,
        int lane)
    {
        for (var i = 0; i < count; i++)
        {
            target[i * lanes + lane] = run[start + i * stride];
        }
    }
}
