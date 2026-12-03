using System.Collections;

namespace BethesdaMultitool.Core.Formats.Nif.Decoding;

/// <summary>
///     The elements of a struct array the walker keeps packed (<see cref="NifPackedStructAdmission" />): one flat copy
///     of the stored bytes, element-major, little-endian, <see cref="Count" /> times
///     <see cref="NifPackedStructLayout.Stride" /> long, read through the <see cref="Layout" /> learned from element 0.
///     It is the <see cref="NifArrayValue.Items" /> of an ordinary <see cref="NifArrayValue" />, so every consumer of
///     the value tree sees the same type, count and values as an element-by-element decode.
/// </summary>
/// <remarks>
///     The indexer builds element <c>i</c> anew on every access, identical value for value to the walker's own decode of
///     that element; nothing is cached, so only a consumer that indexes elements pays for them. A bulk reader reads
///     <see cref="Bytes" /> through the layout's leaf offsets instead.
/// </remarks>
internal sealed class NifPackedStructArray : IReadOnlyList<NifValue>
{
    private readonly byte[] _bytes;

    /// <summary>Creates a packed array over a private copy of the stored elements.</summary>
    /// <param name="layout">The element layout.</param>
    /// <param name="bytes">The elements, <paramref name="count" /> times the layout's stride long.</param>
    /// <param name="count">The element count.</param>
    /// <exception cref="ArgumentException">The bytes are not <paramref name="count" /> elements long.</exception>
    public NifPackedStructArray(NifPackedStructLayout layout, byte[] bytes, int count)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(bytes);
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if ((long)count * layout.Stride != bytes.Length)
        {
            throw new ArgumentException(
                $"{bytes.Length} bytes are not {count} elements of {layout.Stride} bytes.", nameof(bytes));
        }

        Layout = layout;
        _bytes = bytes;
        Count = count;
    }

    /// <summary>The element layout.</summary>
    public NifPackedStructLayout Layout { get; }

    /// <summary>The stored elements, element-major.</summary>
    public ReadOnlyMemory<byte> Bytes => _bytes;

    /// <summary>The element count.</summary>
    public int Count { get; }

    /// <summary>Element <paramref name="index" />, built from its bytes.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index" /> is not an element index.</exception>
    public NifValue this[int index]
    {
        get
        {
            if ((uint)index >= (uint)Count)
            {
                throw new ArgumentOutOfRangeException(nameof(index), index, $"The array holds {Count} elements.");
            }

            return Layout.Materialize(Element(index));
        }
    }

    /// <summary>The stored bytes of element <paramref name="index" />.</summary>
    public ReadOnlySpan<byte> Element(int index)
    {
        return _bytes.AsSpan(index * Layout.Stride, Layout.Stride);
    }

    /// <inheritdoc />
    public IEnumerator<NifValue> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>
    ///     Packs the rest of an array whose element 0 the walker has just decoded: learns the layout from element 0
    ///     (<paramref name="prototype" />, the bytes from <paramref name="elementStart" /> to the cursor) and takes the
    ///     other <paramref name="count" /> - 1 elements in one read. Returns null, leaving the cursor where it is, when
    ///     there are fewer than two elements, element 0 is not a struct or consumed no byte, the layout refuses, or the
    ///     block holds fewer bytes than the other elements need; the walker then decodes them one by one, so every
    ///     fault is its own.
    /// </summary>
    /// <param name="prototype">The walker's decode of element 0.</param>
    /// <param name="cursor">The block cursor, just past element 0.</param>
    /// <param name="elementStart">The cursor's <see cref="NifByteCursor.Position" /> before element 0.</param>
    /// <param name="count">The array's element count.</param>
    public static NifPackedStructArray? TryReadRest(NifValue prototype, NifByteCursor cursor, int elementStart,
        int count)
    {
        ArgumentNullException.ThrowIfNull(prototype);
        ArgumentNullException.ThrowIfNull(cursor);
        if (count < 2 || prototype is not NifStructValue structure)
        {
            return null;
        }

        var element = cursor.Consumed(elementStart);
        var stride = element.Length;
        if (stride == 0 || (long)(count - 1) * stride > cursor.Remaining)
        {
            return null;
        }

        var layout = NifPackedStructLayout.TryCreate(structure, element);
        if (layout is null)
        {
            return null;
        }

        var bytes = new byte[count * stride];
        element.CopyTo(bytes);
        cursor.Take((count - 1) * stride).CopyTo(bytes.AsSpan(stride));
        return new NifPackedStructArray(layout, bytes, count);
    }
}
