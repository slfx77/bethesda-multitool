using System.Buffers.Binary;

namespace BethesdaMultitool.Core.Formats.Oodle;

/// <summary>
///     Unpacks the byte arrays a Kraken chunk is made of. An array states its kind in three bits: 0 stored, 1 tANS
///     (<see cref="KrakenTans" />), 2 Huffman codes in three streams, 3 runs of one byte, 4 Huffman codes in two times
///     three streams, 5 several arrays in a row.
/// </summary>
internal static class KrakenArrays
{
    private const int Short = 0x80;

    /// <summary>Unpacks the array at <paramref name="position" />, which moves behind it.</summary>
    public static byte[] Read(ReadOnlySpan<byte> data, ref int position, int most)
    {
        var kind = (data[position] >> 4) & 7;
        var isShort = (data[position] & Short) != 0;
        int packed, length;
        if (kind == 0)
        {
            packed = isShort
                ? BinaryPrimitives.ReadUInt16BigEndian(data[position..]) & 0xFFF
                : ReadUInt24(data[position..]);
            length = packed;
            position += isShort ? 2 : 3;
        }
        else if (isShort)
        {
            var sizes = ReadUInt24(data[position..]);
            packed = sizes & 0x3FF;
            length = packed + ((sizes >> 10) & 0x3FF) + 1;
            position += 3;
        }
        else
        {
            var sizes = ((long)data[position] << 32) | BinaryPrimitives.ReadUInt32BigEndian(data[(position + 1)..]);
            packed = (int)(sizes & 0x3FFFF);
            length = (int)((sizes >> 18) & 0x3FFFF) + 1;
            position += 5;
        }

        if (length > most || packed > data.Length - position)
        {
            throw new InvalidDataException($"A Kraken array of {packed} bytes states {length} of {most} possible ones.");
        }

        var stored = data.Slice(position, packed);
        position += packed;
        return kind switch
        {
            0 => stored.ToArray(),
            1 => KrakenTans.Read(stored, length),
            2 => ReadHuffman(stored, length, parts: 1),
            3 => ReadRuns(stored, length),
            4 => ReadHuffman(stored, length, parts: 2),
            5 => ReadSeveral(stored, length),
            _ => throw new InvalidDataException($"Unknown kind {kind} of Kraken array.")
        };
    }

    private static byte[] ReadHuffman(ReadOnlySpan<byte> data, int length, int parts)
    {
        var output = new byte[length];
        var position = 0;
        var table = KrakenCodeLengths.Read(data, ref position, out var only);
        if (table.Length == 0)
        {
            output.AsSpan().Fill(only);
            return position == data.Length ? output : throw Misfit();
        }

        data = data[position..];
        if (parts == 1)
        {
            ReadStreams(data, output, table);
            return output;
        }

        var first = ReadUInt24Little(data);
        var half = (length + 1) / 2;
        ReadStreams(data.Slice(3, first), output.AsSpan(0, half), table);
        ReadStreams(data[(3 + first)..], output.AsSpan(half), table);
        return output;
    }

    /// <summary>
    ///     Three streams give the symbols in turn. The first begins behind the uint16 that states its length; the second
    ///     runs backward from the end and the third forward behind the first, until they meet.
    /// </summary>
    private static void ReadStreams(ReadOnlySpan<byte> data, Span<byte> output, ReadOnlySpan<ushort> table)
    {
        var split = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var rest = data[(sizeof(ushort) + split)..];
        var first = new KrakenCodes(data.Slice(sizeof(ushort), split));
        var second = new KrakenCodes(rest, backward: true);
        var third = new KrakenCodes(rest);
        var index = 0;
        for (; index + 3 <= output.Length; index += 3)
        {
            output[index] = first.TakeSymbol(table);
            output[index + 1] = second.TakeSymbol(table);
            output[index + 2] = third.TakeSymbol(table);
        }

        if (index < output.Length)
        {
            output[index++] = first.TakeSymbol(table);
        }

        if (index < output.Length)
        {
            output[index] = second.TakeSymbol(table);
        }

        if (first.UsedBytes != split || second.UsedBytes + third.UsedBytes != rest.Length)
        {
            throw Misfit();
        }
    }

    /// <summary>Copies and repeats bytes. The commands stand at the end, the last one first; the bytes at the front.</summary>
    private static byte[] ReadRuns(ReadOnlySpan<byte> data, int length)
    {
        var output = new byte[length];
        if (data.Length == 1)
        {
            output.AsSpan().Fill(data[0]);
            return output;
        }

        if (data[0] != 0)
        {
            // The front is an array of its own.
            var position = 0;
            var front = Read(data, ref position, most: 0x40000);
            data = (byte[])[.. front, .. data[position..]];
        }
        else
        {
            data = data[1..];
        }

        var (next, end, at) = (0, data.Length, 0);
        byte repeated = 0;
        while (next < end)
        {
            var command = data[end - 1];
            var (copy, repeat) = (0, 0);
            if (command is 0 or >= 0x30)
            {
                end--;
                (copy, repeat) = (~command & 15, command >> 4);
            }
            else if (command == 1)
            {
                repeated = data[next++];
                end--;
            }
            else
            {
                var two = BinaryPrimitives.ReadUInt16LittleEndian(data[(end - 2)..]);
                end -= 2;
                (copy, repeat) = command switch
                {
                    >= 0x10 => ((two - 0x1000) & 63, (two - 0x1000) >> 6),
                    >= 9 => (0, (two - 0x8FF) * 128),
                    _ => ((two - 0x1FF) * 64, 0)
                };
            }

            if (copy > end - next)
            {
                throw Misfit();
            }

            data.Slice(next, copy).CopyTo(output.AsSpan(at));
            output.AsSpan(at + copy, repeat).Fill(repeated);
            next += copy;
            at += copy + repeat;
        }

        return next == end && at == length ? output : throw Misfit();
    }

    private static byte[] ReadSeveral(ReadOnlySpan<byte> data, int length)
    {
        if ((data[0] & Short) != 0)
        {
            // The program still reads this form. None of the 46,566 blocks and 61 saves measured holds it.
            throw new InvalidDataException("Kraken arrays mixed by an index are not read.");
        }

        var output = new byte[length];
        var (position, at) = (1, 0);
        for (var left = data[0]; left > 0; left--)
        {
            var part = Read(data, ref position, length - at);
            part.CopyTo(output, at);
            at += part.Length;
        }

        return at == length && position == data.Length ? output : throw Misfit();
    }

    private static int ReadUInt24(ReadOnlySpan<byte> data) => (data[0] << 16) | (data[1] << 8) | data[2];

    private static int ReadUInt24Little(ReadOnlySpan<byte> data) => data[0] | (data[1] << 8) | (data[2] << 16);

    private static InvalidDataException Misfit() => new("A Kraken array does not end where its parts do.");
}
