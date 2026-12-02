// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Esm.Export.Map;

/// <summary>Reads one bounded SWF tag. Packed coordinates are MSB first and byte-aligned integers are little endian.</summary>
internal sealed class MarkerFlashBits(ReadOnlyMemory<byte> data)
{
    private int bit;
    internal int Remaining => data.Length - ((bit + 7) / 8);
    internal void Align() => bit = (bit + 7) & ~7;

    internal int Unsigned(int n)
    {
        if ((uint)n > 31 || n > data.Length * 8 - bit) throw new InvalidDataException("Incomplete marker bit field.");
        var value = 0;
        for (var i = 0; i < n; i++, bit++)
            value = (value << 1) | ((data.Span[bit >> 3] >> (7 - (bit & 7))) & 1);
        return value;
    }

    internal int Signed(int n)
    {
        var value = Unsigned(n);
        return n == 0 ? 0 : (value << (32 - n)) >> (32 - n);
    }

    internal ReadOnlyMemory<byte> Take(int n)
    {
        Align();
        if (n < 0 || n > Remaining) throw new InvalidDataException("Incomplete marker tag.");
        var result = data.Slice(bit / 8, n);
        bit += n * 8;
        return result;
    }

    internal int Byte() => Take(1).Span[0];
    internal int Word() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2).Span);
    internal int Dword() => BinaryPrimitives.ReadInt32LittleEndian(Take(4).Span);
    internal string Name()
    {
        Align();
        var n = data.Span[(bit / 8)..].IndexOf((byte)0);
        if (n is < 0 or > 1024) throw new InvalidDataException("Invalid marker symbol name.");
        var name = Encoding.UTF8.GetString(Take(n).Span);
        Take(1);
        return name;
    }

    internal void SkipRectangle()
    {
        var n = Unsigned(5);
        for (var i = 0; i < 4; i++) Signed(n);
        Align();
    }

    internal Matrix3x2 Matrix()
    {
        float sx = 1, sy = 1, r0 = 0, r1 = 0;
        if (Unsigned(1) != 0)
        {
            var n = Unsigned(5);
            sx = Signed(n) / 65536f;
            sy = Signed(n) / 65536f;
        }
        if (Unsigned(1) != 0)
        {
            var n = Unsigned(5);
            r0 = Signed(n) / 65536f;
            r1 = Signed(n) / 65536f;
        }
        var width = Unsigned(5);
        var result = new Matrix3x2(sx, r0, r1, sy, Signed(width), Signed(width));
        Align();
        return result;
    }

    internal Vector4 Color(bool alpha) => new(Byte(), Byte(), Byte(), alpha ? Byte() : 255);

    internal MarkerColorTransform ColorTransform()
    {
        var hasAdd = Unsigned(1) != 0;
        var hasMul = Unsigned(1) != 0;
        var width = Unsigned(4);
        Vector4 Four() => new(Signed(width), Signed(width), Signed(width), Signed(width));
        var mul = hasMul ? Four() / 256f : Vector4.One;
        var add = hasAdd ? Four() : Vector4.Zero;
        Align();
        return new(mul, add);
    }
}

internal readonly record struct MarkerColorTransform(Vector4 Multiply, Vector4 Add)
{
    internal static readonly MarkerColorTransform Identity = new(Vector4.One, Vector4.Zero);

    internal MarkerColorTransform Then(MarkerColorTransform parent) =>
        new(Multiply * parent.Multiply, Add * parent.Multiply + parent.Add);
}
