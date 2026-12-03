using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using BethesdaMultitool.Core.Formats.Nif.Decoding;

namespace BethesdaMultitool.Core.Modeling.Nif;

/// <summary>
///     Writes the canonical value encoding <see cref="NifModelNativeValues.CanonicalEncoding" /> (its layout is
///     <see cref="NifModelNativeValues" />' type remarks) into a pooled 64 KB buffer flushed to one SHA-256, and returns
///     the digest. SHA-256 does not depend on how its input is split, so every digest is the one the unbuffered encoder
///     computed.
/// </summary>
/// <remarks>
///     <para>
///         A packed array (<see cref="NifPackedStructArray" />) is encoded from a template: element 0 is encoded once
///         with the same code, which records where each leaf's variable bytes went (an integer's first byte-width bytes
///         of its eight, a float's four, a half's two, a byte array's bytes, a bulk array's components). Those holes,
///         concatenated, must be exactly element 0's stored bytes, in order, covering the element; every other byte of
///         the encoding (tags, counts, names, ordinals, widths, signedness, the zero high bytes of an integer) depends
///         only on the element's layout, which every element shares. Each element is then the template with its holes
///         patched from its own stored bytes: the bytes the element-by-element encoding writes.
///     </para>
///     <para>
///         When the template check fails (a leaf whose encoding is not its stored bytes), each element is built and
///         encoded in turn instead: slower, the same bytes.
///     </para>
/// </remarks>
internal sealed class NifCanonicalValueEncoder
{
    private const int BufferBytes = 64 * 1024;

    private readonly IncrementalHash? _hash;
    private readonly List<Hole> _holes = [];
    private byte[] _buffer;
    private int _length;
    private bool _holesAreStoredBytes = true;

    private NifCanonicalValueEncoder(IncrementalHash? hash, byte[] buffer)
    {
        _hash = hash;
        _buffer = buffer;
    }

    /// <summary>The SHA-256 of a value's canonical encoding, in lowercase hex.</summary>
    public static string Sha256(NifValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferBytes);
        try
        {
            var encoder = new NifCanonicalValueEncoder(hash, buffer);
            encoder.Append(value);
            encoder.Flush();
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    /// <summary>
    ///     Whether a packed array's elements are encoded from the template (see the type remarks), not built and encoded
    ///     one by one.
    /// </summary>
    internal static bool EncodesFromTemplate(NifPackedStructArray packed)
    {
        ArgumentNullException.ThrowIfNull(packed);
        return packed.Count > 0 && Template(packed) is not null;
    }

    private void Append(NifValue value)
    {
        Span<byte> scratch = stackalloc byte[16];
        switch (value)
        {
            case NifIntegerValue integer:
                scratch[0] = (byte)'I';
                scratch[1] = (byte)integer.ByteWidth;
                scratch[2] = integer.IsSigned ? (byte)1 : (byte)0;
                BinaryPrimitives.WriteUInt64LittleEndian(scratch[3..], integer.RawBits);
                Write(scratch[..3]);
                MarkHole(integer.ByteWidth);
                Write(scratch[3..11]);
                break;
            case NifFloatValue single:
                scratch[0] = (byte)'F';
                BinaryPrimitives.WriteUInt32LittleEndian(scratch[1..], single.RawBits);
                Write(scratch[..1]);
                MarkHole(4);
                Write(scratch[1..5]);
                break;
            case NifHalfFloatValue half:
                scratch[0] = (byte)'H';
                BinaryPrimitives.WriteUInt16LittleEndian(scratch[1..], half.RawBits);
                Write(scratch[..1]);
                MarkHole(2);
                Write(scratch[1..3]);
                break;
            case NifStringValue text:
                _holesAreStoredBytes = false;
                scratch[0] = (byte)'S';
                BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], text.Index);
                BinaryPrimitives.WriteInt32LittleEndian(scratch[5..], text.IsResolved ? text.RawBytes.Length : -1);
                Write(scratch[..9]);
                Write(text.RawBytes.Span);
                break;
            case NifSizedStringValue sized:
                _holesAreStoredBytes = false;
                scratch[0] = (byte)'Z';
                BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], sized.RawBytes.Length);
                Write(scratch[..5]);
                Write(sized.RawBytes.Span);
                break;
            case NifRefValue reference:
                _holesAreStoredBytes = false;
                scratch[0] = reference.IsPointer ? (byte)'P' : (byte)'R';
                BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], reference.Index);
                Write(scratch[..5]);
                break;
            case NifStructValue structure:
                scratch[0] = (byte)'T';
                BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], structure.Fields.Count);
                Write(scratch[..5]);
                foreach (var field in structure.Fields)
                {
                    var name = Encoding.UTF8.GetBytes(field.Name);
                    BinaryPrimitives.WriteInt32LittleEndian(scratch, name.Length);
                    Write(scratch[..4]);
                    Write(name);
                    BinaryPrimitives.WriteInt32LittleEndian(scratch, field.Ordinal);
                    Write(scratch[..4]);
                    Append(field.Value);
                }

                break;
            case NifArrayValue array:
                scratch[0] = (byte)'A';
                scratch[1] = array.IsRows ? (byte)1 : (byte)0;
                BinaryPrimitives.WriteInt32LittleEndian(scratch[2..], array.Count);
                Write(scratch[..6]);
                if (array.Items is NifPackedStructArray packed)
                {
                    AppendPacked(packed);
                    break;
                }

                foreach (var item in array.Items)
                {
                    Append(item);
                }

                break;
            case NifFloatArrayValue floats:
                AppendBulkHeader(scratch, 'f', floats.ComponentsPerElement, floats.Count);
                MarkHole(floats.Bits.Length * 4);
                AppendLittleEndian(floats.Bits);
                break;
            case NifUInt16ArrayValue shorts:
                AppendBulkHeader(scratch, 'u', shorts.ComponentsPerElement, shorts.Count);
                MarkHole(shorts.Values.Length * 2);
                AppendLittleEndian(shorts.Values);
                break;
            case NifByteArrayValue bytes:
                AppendBulkHeader(scratch, 'b', 1, bytes.Count);
                MarkHole(bytes.Count);
                Write(bytes.Bytes.Span);
                break;
            default:
                throw new InvalidOperationException($"Unhandled NIF value shape {value.GetType().Name}.");
        }
    }

    /// <summary>The elements of a packed array, from the template when it checks (see the type remarks).</summary>
    private void AppendPacked(NifPackedStructArray packed)
    {
        if (packed.Count == 0)
        {
            return;
        }

        if (Template(packed) is not { } template)
        {
            for (var i = 0; i < packed.Count; i++)
            {
                Append(packed[i]);
            }

            return;
        }

        var (encoding, holes) = template;
        for (var i = 0; i < packed.Count; i++)
        {
            var element = packed.Element(i);
            var source = 0;
            foreach (var hole in holes)
            {
                element.Slice(source, hole.Length).CopyTo(encoding.AsSpan(hole.Offset, hole.Length));
                source += hole.Length;
            }

            Write(encoding);
        }
    }

    /// <summary>
    ///     Element 0's encoding and its holes, or null when the holes are not exactly element 0's stored bytes in order.
    /// </summary>
    private static (byte[] Bytes, Hole[] Holes)? Template(NifPackedStructArray packed)
    {
        var capture = new NifCanonicalValueEncoder(null, new byte[512]);
        capture.Append(packed[0]);
        if (!capture._holesAreStoredBytes)
        {
            return null;
        }

        var element = packed.Element(0);
        var encoding = capture._buffer.AsSpan(0, capture._length);
        var covered = 0;
        foreach (var hole in capture._holes)
        {
            if (hole.Length > element.Length - covered ||
                !encoding.Slice(hole.Offset, hole.Length).SequenceEqual(element.Slice(covered, hole.Length)))
            {
                return null;
            }

            covered += hole.Length;
        }

        return covered == element.Length ? (encoding.ToArray(), capture._holes.ToArray()) : null;
    }

    private void AppendBulkHeader(Span<byte> scratch, char tag, int components, int count)
    {
        scratch[0] = (byte)tag;
        BinaryPrimitives.WriteInt32LittleEndian(scratch[1..], components);
        BinaryPrimitives.WriteInt32LittleEndian(scratch[5..], count);
        Write(scratch[..9]);
    }

    private void AppendLittleEndian(ReadOnlySpan<uint> values)
    {
        if (BitConverter.IsLittleEndian)
        {
            Write(MemoryMarshal.AsBytes(values));
            return;
        }

        Span<byte> buffer = stackalloc byte[4];
        foreach (var value in values)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
            Write(buffer);
        }
    }

    private void AppendLittleEndian(ReadOnlySpan<ushort> values)
    {
        if (BitConverter.IsLittleEndian)
        {
            Write(MemoryMarshal.AsBytes(values));
            return;
        }

        Span<byte> buffer = stackalloc byte[2];
        foreach (var value in values)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(buffer, value);
            Write(buffer);
        }
    }

    /// <summary>
    ///     Records that the next <paramref name="length" /> bytes are a leaf's stored bytes (template capture only).
    /// </summary>
    private void MarkHole(int length)
    {
        if (_hash is null)
        {
            _holes.Add(new Hole(_length, length));
        }
    }

    private void Write(ReadOnlySpan<byte> bytes)
    {
        if (_hash is null)
        {
            if (bytes.Length > _buffer.Length - _length)
            {
                Array.Resize(ref _buffer, Math.Max(_buffer.Length * 2, _length + bytes.Length));
            }
        }
        else if (bytes.Length > _buffer.Length - _length)
        {
            Flush();
            if (bytes.Length > _buffer.Length)
            {
                _hash.AppendData(bytes);
                return;
            }
        }

        bytes.CopyTo(_buffer.AsSpan(_length));
        _length += bytes.Length;
    }

    private void Flush()
    {
        if (_hash is not null && _length > 0)
        {
            _hash.AppendData(_buffer.AsSpan(0, _length));
            _length = 0;
        }
    }

    /// <summary>Where a leaf's stored bytes sit in a template.</summary>
    private readonly record struct Hole(int Offset, int Length);
}
