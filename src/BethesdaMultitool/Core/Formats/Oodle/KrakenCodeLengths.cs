namespace BethesdaMultitool.Core.Formats.Oodle;

/// <summary>Reads which symbols a Kraken array uses and how long the code of each is.</summary>
internal static class KrakenCodeLengths
{
    /// <summary>The longest code, in bits.</summary>
    public const int MostBits = 11;

    /// <summary>The codes' lookup table for <see cref="KrakenCodes.TakeSymbol" />, or the only symbol there is.</summary>
    /// <param name="data">The array; <paramref name="position" /> moves behind the code lengths.</param>
    /// <param name="position">Where the code lengths begin.</param>
    /// <param name="only">The symbol when the array holds one symbol only; the table is empty then.</param>
    public static ushort[] Read(ReadOnlySpan<byte> data, ref int position, out byte only)
    {
        var bits = new KrakenBits(data[position..]);
        var symbols = ReadSymbols(ref bits);
        position += bits.UsedBytes;
        only = symbols.Count == 1 ? symbols[0].Symbol : (byte)0;
        return symbols.Count == 1 ? [] : BuildTable(symbols);
    }

    /// <summary>The gaps between the used symbols, as counted ranges; <paramref name="runs" /> states their bits.</summary>
    /// <param name="bits">The array's bits.</param>
    /// <param name="count">How many symbols there are.</param>
    /// <param name="runs">How many gaps and ranges follow in turn, and the size of each number.</param>
    public static List<byte> ReadRanges(ref KrakenBits bits, int count, ReadOnlySpan<int> runs)
    {
        var symbols = new List<byte>(count);
        var (symbol, next) = (0, 0);
        if (runs.Length % 2 != 0)
        {
            symbol = ReadGap(ref bits, runs[next++]);
        }

        while (next < runs.Length)
        {
            var length = (int)bits.Take(Check(runs[next], 8)) + (1 << runs[next]);
            next++;
            Add(length);
            symbol += ReadGap(ref bits, runs[next++]);
        }

        Add(count - symbols.Count);
        return symbols;

        void Add(int length)
        {
            if (length <= 0 || symbol + length > 256 || symbols.Count + length > count)
            {
                throw new InvalidDataException("The symbols of a Kraken array leave the range of a byte.");
            }

            for (; length > 0; length--)
            {
                symbols.Add((byte)symbol++);
            }
        }
    }

    /// <summary>How many numbers describe the gaps of <paramref name="count" /> symbols.</summary>
    public static int ReadRunCount(ref KrakenBits bits, int count)
    {
        if (count == 256)
        {
            return 0;
        }

        // A number below an upper limit that is no power of two: the small values take one bit less.
        var limit = 2 * Math.Min(257 - count, count);
        var width = System.Numerics.BitOperations.Log2((uint)(limit - 1)) + 1;
        var spare = (1 << width) - limit;
        var value = (int)bits.Take(width - 1);
        return value < spare ? value : ((value << 1) | (int)bits.Take(1)) - spare;
    }

    public static int[] ReadUnary(ref KrakenBits bits, int count)
    {
        var values = new int[count];
        for (var index = 0; index < count; index++)
        {
            values[index] = bits.TakeUnary();
        }

        return values;
    }

    private static int ReadGap(ref KrakenBits bits, int width) =>
        (int)bits.Take(Check(width, 7) + 1) + (2 << width) - 1;

    private static int Check(int width, int most) => width <= most
        ? width
        : throw new InvalidDataException($"A Kraken symbol range states {width} bits.");

    private static List<(int Length, byte Symbol)> ReadSymbols(ref KrakenBits bits)
    {
        if (bits.TakeFlag())
        {
            return bits.TakeFlag()
                ? throw new InvalidDataException("Reserved kind of Kraken code lengths.")
                : ReadPacked(ref bits);
        }

        if (bits.TakeFlag())
        {
            // The program still reads this older form. None of the 46,566 blocks and 61 saves measured holds it.
            throw new InvalidDataException("Kraken code lengths stored as runs are not read.");
        }

        return ReadList(ref bits);
    }

    /// <summary>Each length as its difference from the running average of those before it.</summary>
    private static List<(int Length, byte Symbol)> ReadPacked(ref KrakenBits bits)
    {
        var lowBits = (int)bits.Take(2);
        var count = (int)bits.Take(8) + 1;
        var runs = ReadRunCount(ref bits, count);
        var numbers = ReadUnary(ref bits, count + runs);
        var lengths = new int[count];
        var sum = 30;
        for (var index = 0; index < count; index++)
        {
            var value = (numbers[index] << lowBits) | (int)bits.Take(lowBits);
            var difference = -(value & 1) ^ (value >> 1);
            lengths[index] = CheckLength(difference + (sum >> 2) + 1);
            sum += difference;
        }

        var symbols = ReadRanges(ref bits, count, numbers.AsSpan(count));
        return [.. lengths.Zip(symbols)];
    }

    private static List<(int Length, byte Symbol)> ReadList(ref KrakenBits bits)
    {
        var count = (int)bits.Take(8);
        if (count == 1)
        {
            return [(0, (byte)bits.Take(8))];
        }

        var width = (int)bits.Take(3);
        if (count == 0 || width > 4)
        {
            throw new InvalidDataException("A Kraken array states no codes.");
        }

        var symbols = new List<(int, byte)>(count);
        for (var index = 0; index < count; index++)
        {
            var symbol = (byte)bits.Take(8);
            symbols.Add((CheckLength((int)bits.Take(width) + 1), symbol));
        }

        return symbols;
    }

    private static int CheckLength(int length) => length is >= 1 and <= MostBits
        ? length
        : throw new InvalidDataException($"A Kraken code has {length} bits.");

    /// <summary>The shortest codes come first; among equals the order of the list counts.</summary>
    private static ushort[] BuildTable(List<(int Length, byte Symbol)> symbols)
    {
        var table = new ushort[1 << MostBits];
        var code = 0;
        foreach (var (length, symbol) in symbols.OrderBy(entry => entry.Length))
        {
            for (var left = 1 << (MostBits - length); left > 0; left--, code++)
            {
                if (code == table.Length)
                {
                    throw new InvalidDataException("The codes of a Kraken array overlap.");
                }

                table[Reverse(code)] = (ushort)((length << 8) | symbol);
            }
        }

        return code == table.Length
            ? table
            : throw new InvalidDataException("The codes of a Kraken array leave values without a symbol.");
    }

    /// <summary>A code stands with its first bit highest; the readers take the lowest bit first.</summary>
    private static int Reverse(int code)
    {
        var reversed = 0;
        for (var bit = 0; bit < MostBits; bit++)
        {
            reversed |= ((code >> bit) & 1) << (MostBits - 1 - bit);
        }

        return reversed;
    }
}
