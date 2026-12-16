using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Oodle;

/// <summary>
///     Unpacks a Kraken array coded with table-based asymmetric numeral systems. A state names a table entry: its symbol,
///     and how many bits added to which number give the next state. Five states take turns; the first five symbols read
///     the bits from the front, the next five from the back.
/// </summary>
internal static class KrakenTans
{
    private const int States = 5;

    public static byte[] Read(ReadOnlySpan<byte> data, int length)
    {
        var bits = new KrakenBits(data);
        if (bits.TakeFlag())
        {
            throw new InvalidDataException("Reserved kind of Kraken array.");
        }

        var tableBits = (int)bits.Take(2) + 8;
        var weights = bits.TakeFlag() ? ReadPacked(ref bits, 1 << tableBits) : ReadList(ref bits, tableBits);
        var table = BuildTable(weights, tableBits);
        data = data[bits.UsedBytes..];
        var front = new KrakenCodes(data);
        var back = new KrakenCodes(data, backward: true);
        Span<int> states = stackalloc int[States];
        for (var index = 0; index < States; index++)
        {
            states[index] = (int)(index % 2 == 0 ? front.Take(tableBits) : back.Take(tableBits));
        }

        var output = new byte[length];
        for (var index = 0; index < length - States; index++)
        {
            ref var state = ref states[index % States];
            var entry = table[state];
            output[index] = entry.Symbol;
            state = entry.Next + (int)(index / States % 2 == 0 ? front.Take(entry.Bits) : back.Take(entry.Bits));
        }

        // The last five symbols are the states themselves.
        for (var index = 0; index < States; index++)
        {
            output[length - States + index] = checked((byte)states[index]);
        }

        return front.UsedBytes + back.UsedBytes == data.Length
            ? output
            : throw new InvalidDataException("A Kraken array does not end where its bits do.");
    }

    /// <summary>Each weight as its difference from the running average of those before it.</summary>
    private static List<(byte Symbol, int Weight)> ReadPacked(ref KrakenBits bits, int total)
    {
        var lowBits = (int)bits.Take(3);
        var count = (int)bits.Take(8) + 1;
        var runs = KrakenCodeLengths.ReadRunCount(ref bits, count);
        var numbers = KrakenCodeLengths.ReadUnary(ref bits, count + runs);
        var symbols = KrakenCodeLengths.ReadRanges(ref bits, count, numbers.AsSpan(count));
        var weights = new List<(byte, int)>(count);
        var (sum, average) = (0, 6);
        for (var index = 0; index < count; index++)
        {
            var width = lowBits + numbers[index];
            if (width > 15)
            {
                throw new InvalidDataException($"A Kraken weight has {width} bits.");
            }

            var value = (int)bits.Take(width) + (1 << width) - (1 << lowBits);
            var expected = average >> 2;
            var limit = 2 * expected;
            if (value <= limit)
            {
                value = expected + (-(value & 1) ^ (value >> 1));
            }

            average += Math.Min(limit, value) - expected;
            weights.Add((symbols[index], value + 1));
            sum += value + 1;
        }

        return sum == total && count > 1 ? weights : throw WrongSum();
    }

    /// <summary>Few symbols with growing weights; the last symbol takes what is left.</summary>
    private static List<(byte Symbol, int Weight)> ReadList(ref KrakenBits bits, int tableBits)
    {
        var count = (int)bits.Take(3) + 1;
        var width = (int)bits.Take(BitOperations.Log2((uint)tableBits) + 1);
        if (width == 0 || width > tableBits)
        {
            throw new InvalidDataException($"Kraken weights grow by {width} bits.");
        }

        var weights = new List<(byte Symbol, int Weight)>(count + 1);
        var (weight, left) = (0, 1 << tableBits);
        for (; count > 0; count--)
        {
            var symbol = (byte)bits.Take(8);
            weight += (int)bits.Take(width);
            left -= weight;
            weights.Add((symbol, weight));
        }

        weights.Add(((byte)bits.Take(8), left));
        return weights[0].Weight > 0 && left >= weight && left > 1 &&
               weights.DistinctBy(entry => entry.Symbol).Count() == weights.Count
            ? [.. weights.OrderBy(entry => entry.Symbol)]
            : throw WrongSum();
    }

    /// <summary>
    ///     Symbols of weight 1 take the last entries. The others are dealt out over four equal parts of the rest, each
    ///     symbol as many entries as its weight, a part after the other.
    /// </summary>
    private static (byte Symbol, int Bits, int Next)[] BuildTable(List<(byte Symbol, int Weight)> weights, int tableBits)
    {
        var table = new (byte, int, int)[1 << tableBits];
        var single = table.Length - weights.Count(entry => entry.Weight == 1);
        Span<int> parts = stackalloc int[4];
        for (var part = 1; part < parts.Length; part++)
        {
            parts[part] = parts[part - 1] + ((single + parts.Length - part) / parts.Length);
        }

        var (last, dealt) = (single, 0);
        foreach (var (symbol, weight) in weights)
        {
            if (weight == 1)
            {
                table[last++] = (symbol, tableBits, 0);
                continue;
            }

            var state = weight;
            for (var part = 0; part < parts.Length; part++)
            {
                for (var left = (weight + ((dealt - part - 1) & 3)) >> 2; left > 0; left--, state++)
                {
                    var width = tableBits - BitOperations.Log2((uint)state);
                    table[parts[part]++] = (symbol, width, (state << width) & (table.Length - 1));
                }
            }

            dealt += weight;
        }

        return table;
    }

    private static InvalidDataException WrongSum() => new("The weights of a Kraken array do not fill its table.");
}
