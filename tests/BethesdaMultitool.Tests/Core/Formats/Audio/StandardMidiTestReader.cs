using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Audio;

/// <summary>
///     An independent reader for the format 0 files the converters write, so the tests check the bytes rather than
///     the writer's own idea of them. It refuses anything the writer must never produce: a header other than
///     format 0 with one track, a track chunk that does not end exactly at the end of the file, running status, or
///     a track that does not end with <c>FF 2F 00</c>.
/// </summary>
internal static class StandardMidiTestReader
{
    /// <summary>The division and every event at its absolute tick, the end of track included.</summary>
    public static (int Division, List<(long Tick, byte[] Bytes)> Events) Read(byte[] midi)
    {
        if (midi.Length < 22 || !midi.AsSpan(0, 4).SequenceEqual("MThd"u8) || ReadBigEndian(midi, 4, 4) != 6 ||
            ReadBigEndian(midi, 8, 2) != 0 || ReadBigEndian(midi, 10, 2) != 1 ||
            !midi.AsSpan(14, 4).SequenceEqual("MTrk"u8))
        {
            throw new InvalidDataException("Not a format 0 file with one MTrk.");
        }

        if (22 + ReadBigEndian(midi, 18, 4) != midi.Length)
        {
            throw new InvalidDataException("The MTrk length does not end at the end of the file.");
        }

        var events = new List<(long, byte[])>();
        var position = 22;
        long tick = 0;
        while (true)
        {
            tick += ReadVariableLength(midi, ref position);
            var start = position;
            var status = midi[position];
            if (status < 0x80)
            {
                throw new InvalidDataException($"Running status at {position}: the writer must not use it.");
            }

            if (status == 0xFF)
            {
                var type = midi[position + 1];
                position += 2;
                var length = ReadVariableLength(midi, ref position);
                position += (int)length;
                events.Add((tick, midi[start..position]));
                if (type == 0x2F)
                {
                    return position == midi.Length && length == 0
                        ? ((int)ReadBigEndian(midi, 12, 2), events)
                        : throw new InvalidDataException("End of track is not the last event.");
                }
            }
            else if (status is 0xF0 or 0xF7)
            {
                position++;
                var length = ReadVariableLength(midi, ref position);
                position += (int)length;
                events.Add((tick, midi[start..position]));
            }
            else
            {
                position += (status & 0xF0) is 0xC0 or 0xD0 ? 2 : 3;
                events.Add((tick, midi[start..position]));
            }
        }
    }

    /// <summary>
    ///     Each event as one line: <c>"720 FF06 loopEnd"</c> for the text, name and marker metas, else the tick and
    ///     the bytes in hex, <c>"720 92 45 01"</c>.
    /// </summary>
    public static List<string> Describe(byte[] midi)
    {
        return [.. Read(midi).Events.Select(static e => Describe(e.Tick, e.Bytes))];
    }

    private static string Describe(long tick, byte[] bytes)
    {
        if (bytes is [0xFF, 0x01 or 0x03 or 0x06, ..])
        {
            var position = 2;
            ReadVariableLength(bytes, ref position);
            return string.Create(CultureInfo.InvariantCulture,
                $"{tick} FF{bytes[1]:X2} {Encoding.Latin1.GetString(bytes, position, bytes.Length - position)}");
        }

        var hex = string.Join(" ", bytes.Select(static b => b.ToString("X2", CultureInfo.InvariantCulture)));
        return string.Create(CultureInfo.InvariantCulture, $"{tick} {hex}");
    }

    private static long ReadVariableLength(byte[] bytes, ref int position)
    {
        long value = 0;
        while (true)
        {
            var next = bytes[position++];
            value = (value << 7) | (next & 0x7Fu);
            if ((next & 0x80) == 0)
            {
                return value;
            }
        }
    }

    private static long ReadBigEndian(byte[] bytes, int offset, int count)
    {
        long value = 0;
        for (var i = 0; i < count; i++)
        {
            value = (value << 8) | bytes[offset + i];
        }

        return value;
    }
}
