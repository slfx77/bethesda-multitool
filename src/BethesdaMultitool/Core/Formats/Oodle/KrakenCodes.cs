namespace BethesdaMultitool.Core.Formats.Oodle;

/// <summary>
///     Codes of a Kraken array, the lowest bit of a byte first: forward from the first byte, or backward from the last.
///     Bits outside the bytes are zero.
/// </summary>
internal ref struct KrakenCodes(ReadOnlySpan<byte> data, bool backward = false)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private ulong _bits;
    private int _count;
    private int _next;

    /// <summary>How many bytes the bits read so far touch.</summary>
    public readonly int UsedBytes => (_next * 8 - _count + 7) >> 3;

    /// <summary>The next bits as one number, 16 at the most.</summary>
    public uint Take(int count)
    {
        Fill(count);
        var value = (uint)_bits & ((1u << count) - 1);
        Drop(count);
        return value;
    }

    /// <summary>
    ///     The next symbol: <paramref name="table" /> holds, for every value of the next
    ///     <see cref="KrakenCodeLengths.MostBits" /> bits, the symbol and above it the length of its code.
    /// </summary>
    public byte TakeSymbol(ReadOnlySpan<ushort> table)
    {
        Fill(KrakenCodeLengths.MostBits);
        var entry = table[(int)_bits & ((1 << KrakenCodeLengths.MostBits) - 1)];
        Drop(entry >> 8);
        return (byte)entry;
    }

    private void Drop(int count)
    {
        _bits >>= count;
        _count -= count;
    }

    private void Fill(int count)
    {
        if (_count >= count)
        {
            return;
        }

        for (; _count <= 56; _count += 8, _next++)
        {
            if (_next < _data.Length)
            {
                _bits |= (ulong)_data[backward ? _data.Length - 1 - _next : _next] << _count;
            }
        }
    }
}
