namespace BethesdaMultitool.Core.Formats.Oodle;

/// <summary>
///     Unpacks data that Oodle's Kraken compressed, as Unreal Engine games store it (Oblivion Remastered's saves).
///     <para>
///         ORIGINAL IMPLEMENTATION. The layout was read in the game's own program (its release build keeps the names of
///         namespace <c>oo2</c>), written down and rebuilt here; no other implementation was opened. Measured December
///         16, 2026: all 61 saves on this machine (2.2 GB unpacked) and 46,566 blocks sampled from the game's own data
///         container unpack to exactly their stated length, with every stream ending where its neighbor begins. Three
///         forms that the program can read and none of that data holds are refused.
///     </para>
///     <para>
///         A block covers 256 KB: two bytes (<c>8C 06</c>), then its size and its chunks of 128 KB. A chunk holds four
///         arrays (<see cref="KrakenArrays" />): literal bytes, commands, the codes of the distances, the codes of the
///         long lengths; what is left are the bits that belong to those codes, read from both ends in turn.
///     </para>
/// </summary>
internal static class KrakenDecoder
{
    private const int BlockLength = 0x40000;
    private const int ChunkLength = 0x20000;
    private const int FirstLiterals = 8;
    private const int Kraken = 6;

    /// <summary>Fills <paramref name="output" /> with the unpacked data.</summary>
    /// <exception cref="InvalidDataException">The data is damaged, or not Kraken.</exception>
    public static void Decode(ReadOnlySpan<byte> data, Span<byte> output)
    {
        try
        {
            var (position, done) = (0, 0);
            while (done < output.Length)
            {
                var length = Math.Min(BlockLength, output.Length - done);
                ReadBlock(data, ref position, output, done, length);
                done += length;
            }

            if (position != data.Length)
            {
                throw new InvalidDataException($"Kraken data of {data.Length} bytes ends at {position}.");
            }
        }
        catch (Exception error) when (error is IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException("Kraken data is damaged.", error);
        }
    }

    private static void ReadBlock(ReadOnlySpan<byte> data, ref int position, Span<byte> output, int start, int length)
    {
        var (head, kind) = (data[position], data[position + 1]);
        position += 2;
        if ((head & 0x3F) != 0x0C || kind != Kraken)
        {
            throw new InvalidDataException($"Not a Kraken block: {head:X2} {kind:X2}.");
        }

        var target = output.Slice(start, length);
        if ((head & 0x40) != 0)
        {
            data.Slice(position, length).CopyTo(target);
            position += length;
            return;
        }

        var size = ReadUInt24(data[position..]);
        position += 3;
        if ((size & 0x3FFFF) == 0x3FFFF)
        {
            // One byte repeated.
            target.Fill(size >> 18 == 1
                ? data[position++]
                : throw new InvalidDataException("Unknown kind of Kraken block."));
            return;
        }

        var packed = data.Slice(position, (size & 0x3FFFF) + 1);
        position += packed.Length;
        if (packed.Length == length)
        {
            packed.CopyTo(target);
            return;
        }

        var at = 0;
        for (var done = 0; done < length; done += ChunkLength)
        {
            ReadChunk(packed, ref at, output, start + done, Math.Min(ChunkLength, length - done));
        }

        if (at != packed.Length)
        {
            throw new InvalidDataException($"A Kraken block of {packed.Length} bytes ends at {at}.");
        }
    }

    private static void ReadChunk(ReadOnlySpan<byte> data, ref int position, Span<byte> output, int start, int length)
    {
        var head = ReadUInt24(data[position..]);
        if (head >> 23 == 0)
        {
            // Literal bytes only.
            var literals = KrakenArrays.Read(data, ref position, length);
            literals.CopyTo(output.Slice(start, length));
            if (literals.Length != length)
            {
                throw new InvalidDataException($"A Kraken chunk of {length} bytes holds {literals.Length}.");
            }

            return;
        }

        position += 3;
        var packed = data.Slice(position, head & 0x7FFFF);
        position += packed.Length;
        var kind = (head >> 19) & 15;
        if (packed.Length == length && kind == 0)
        {
            packed.CopyTo(output[start..]);
            return;
        }

        if (packed.Length >= length || kind > 1)
        {
            throw new InvalidDataException($"Unknown Kraken chunk: kind {kind}, {packed.Length} bytes for {length}.");
        }

        Unpack(packed, output[..(start + length)], start, literalsAreWhole: kind == 1);
    }

    /// <summary>Runs the commands of one chunk: some literal bytes, then a copy of bytes that came before.</summary>
    private static void Unpack(ReadOnlySpan<byte> data, Span<byte> output, int start, bool literalsAreWhole)
    {
        var (position, at, length) = (0, start, output.Length - start);
        if (start == 0)
        {
            data[..FirstLiterals].CopyTo(output);
            position = at = FirstLiterals;
        }

        if ((data[position] & 0x80) != 0)
        {
            // The program still reads this form. None of the 46,566 blocks and 61 saves measured holds it.
            throw new InvalidDataException("Kraken lengths in a part of their own are not read.");
        }

        ReadOnlySpan<byte> literals = KrakenArrays.Read(data, ref position, length);
        var commands = KrakenArrays.Read(data, ref position, length);
        var scale = (data[position] & 0x80) != 0 ? data[position++] - 0x7F : 0;
        var distanceCodes = KrakenArrays.Read(data, ref position, commands.Length);
        var lowParts = scale > 1 ? KrakenArrays.Read(data, ref position, distanceCodes.Length) : [];
        var lengthCodes = KrakenArrays.Read(data, ref position, length / 4);
        var distances = new int[distanceCodes.Length];
        var lengths = new int[lengthCodes.Length];
        ReadNumbers(data[position..], distanceCodes, lowParts, scale, distances, lengthCodes, lengths);

        // The last three distances, the newest first.
        var (last, second, third) = (8, 8, 8);
        var (nextDistance, nextLength) = (0, 0);
        foreach (var command in commands)
        {
            var run = command & 3;
            if (run == 3)
            {
                run = lengths[nextLength++];
            }

            CopyLiterals(literals[..run], output, at, last, literalsAreWhole);
            literals = literals[run..];
            at += run;
            var distance = (command >> 6) switch { 0 => last, 1 => second, 2 => third, _ => distances[nextDistance++] };
            if (command >> 6 != 0)
            {
                third = command >> 6 == 1 ? third : second;
                (second, last) = (last, distance);
            }

            var count = ((command >> 2) & 15) + 2;
            if (count == 17)
            {
                count = 14 + lengths[nextLength++];
            }

            CopyMatch(output, at, distance, count);
            at += count;
        }

        if (literals.Length != output.Length - at || nextDistance != distances.Length || nextLength != lengths.Length)
        {
            throw new InvalidDataException("The parts of a Kraken chunk do not fit together.");
        }

        CopyLiterals(literals, output, at, last, literalsAreWhole);
    }

    /// <summary>Literals are stored whole, or as the difference from the byte at the last distance.</summary>
    private static void CopyLiterals(ReadOnlySpan<byte> literals, Span<byte> output, int at, int distance, bool areWhole)
    {
        if (areWhole)
        {
            literals.CopyTo(output[at..]);
            return;
        }

        foreach (var literal in literals)
        {
            output[at] = (byte)(literal + output[at - distance]);
            at++;
        }
    }

    /// <summary>A copy longer than its distance repeats itself.</summary>
    private static void CopyMatch(Span<byte> output, int at, int distance, int count)
    {
        if (distance >= count)
        {
            output.Slice(at - distance, count).CopyTo(output[at..]);
            return;
        }

        for (var end = at + count; at < end; at++)
        {
            output[at] = output[at - distance];
        }
    }

    /// <summary>
    ///     Reads the bits behind the arrays. First the number of long lengths, from the back; then for each distance the
    ///     bits its code asks for, in turn from the front and from the back; then the long lengths in the same way.
    /// </summary>
    private static void ReadNumbers(ReadOnlySpan<byte> data, ReadOnlySpan<byte> distanceCodes, ReadOnlySpan<byte> lowParts,
        int scale, Span<int> distances, ReadOnlySpan<byte> lengthCodes, Span<int> lengths)
    {
        const byte longLength = 255;
        var front = new KrakenBits(data);
        var back = new KrakenBits(data, backward: true);
        if (back.TakeGamma(mostZeros: 18, extraBits: 1) - 1 != lengthCodes.Count(longLength))
        {
            throw new InvalidDataException("A Kraken chunk states another number of long lengths.");
        }

        for (var index = 0; index < distanceCodes.Length; index++)
        {
            ref var bits = ref front;
            if (index % 2 != 0)
            {
                bits = ref back;
            }

            distances[index] = scale == 0
                ? ReadDistance(ref bits, distanceCodes[index])
                : ReadScaledDistance(ref bits, distanceCodes[index]) * scale + (scale > 1 ? lowParts[index] : 0);
            if (distances[index] <= 0)
            {
                throw new InvalidDataException("A Kraken distance is not positive.");
            }
        }

        var longOnes = 0;
        for (var index = 0; index < lengthCodes.Length; index++)
        {
            lengths[index] = 3 + lengthCodes[index];
            if (lengthCodes[index] == longLength)
            {
                lengths[index] += (longOnes++ % 2 == 0
                    ? front.TakeGamma(mostZeros: 12, extraBits: 7)
                    : back.TakeGamma(mostZeros: 12, extraBits: 7)) - 64;
            }
        }

        if (front.UsedBytes + back.UsedBytes != data.Length)
        {
            throw new InvalidDataException("The numbers of a Kraken chunk do not end where they meet.");
        }
    }

    private static int ReadDistance(ref KrakenBits bits, byte code)
    {
        if (code >= 0xF0)
        {
            var far = code - 0xE0;
            return far <= 29
                ? (1 << far) + (int)bits.Take(far) + 0x7EFF00
                : throw new InvalidDataException($"Unknown Kraken distance code {code:X2}.");
        }

        var width = (code >> 4) + 4;
        return (((1 << width) | (int)bits.Take(width)) << 4) + (code & 15) - 248;
    }

    private static int ReadScaledDistance(ref KrakenBits bits, byte code)
    {
        var width = code >> 3;
        return width <= 26
            ? (((8 + (code & 7)) << width) | (int)bits.Take(width)) - 8
            : throw new InvalidDataException($"Unknown Kraken distance code {code:X2}.");
    }

    private static int ReadUInt24(ReadOnlySpan<byte> data) => (data[0] << 16) | (data[1] << 8) | data[2];
}
