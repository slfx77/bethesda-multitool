using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Oodle;

/// <summary>
///     Bits of a Kraken array, the highest bit of a byte first: forward from the first byte, or backward from the last.
///     Two readers often share one run of bytes, one from each end. Bits outside the run are zero.
/// </summary>
internal ref struct KrakenBits(ReadOnlySpan<byte> data, bool backward = false)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _position;

    /// <summary>How many bytes the bits read so far touch.</summary>
    public readonly int UsedBytes => (_position + 7) >> 3;

    /// <summary>The next bits as one number, 32 at the most.</summary>
    public uint Take(int count)
    {
        var value = count == 0 ? 0 : (uint)(Peek() >> (64 - count));
        _position += count;
        return value;
    }

    public bool TakeFlag() => Take(1) != 0;

    /// <summary>A number without a bit length in front of it: zero bits, a one bit, then as many bits and more.</summary>
    public int TakeGamma(int mostZeros, int extraBits)
    {
        var zeros = CountZeros(mostZeros);
        return (int)Take(2 * zeros + extraBits);
    }

    /// <summary>The zero bits in front of a one bit, which is taken too.</summary>
    public int TakeUnary()
    {
        var zeros = CountZeros(int.MaxValue);
        _position += zeros + 1;
        return zeros;
    }

    private readonly int CountZeros(int most)
    {
        var zeros = 0;
        for (var probe = this; ; probe._position += 56)
        {
            var found = System.Numerics.BitOperations.LeadingZeroCount(probe.Peek() | 0xFF);
            zeros += Math.Min(found, 56);
            if (zeros > most || probe.UsedBytes > _data.Length)
            {
                throw new InvalidDataException("A Kraken number runs past the end of its bits.");
            }

            if (found < 56)
            {
                return zeros;
            }
        }
    }

    /// <summary>The bits from here on, at the top of the number; at least 57 of them are real.</summary>
    private readonly ulong Peek()
    {
        var at = _position >> 3;
        ulong value = 0;
        if (at + sizeof(ulong) <= _data.Length)
        {
            value = backward
                ? BinaryPrimitives.ReadUInt64LittleEndian(_data[(_data.Length - at - sizeof(ulong))..])
                : BinaryPrimitives.ReadUInt64BigEndian(_data[at..]);
        }
        else
        {
            for (var shift = 56; shift >= 0 && at < _data.Length; shift -= 8, at++)
            {
                value |= (ulong)_data[backward ? _data.Length - 1 - at : at] << shift;
            }
        }

        return value << (_position & 7);
    }
}
