using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.SaveGame.Models;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>A number in the save's own variable length, or so many zeros in one piece.</summary>
internal sealed record Counted(int Value, int Zeros = 0);

/// <summary>Writes the values of a changed record as New Vegas does: each followed by a pipe byte.</summary>
internal sealed class SaveRecord
{
    private readonly List<byte> _data = [];

    internal byte[] Data => [.. _data];

    internal SaveRecord Put(params object[] values)
    {
        foreach (var value in values)
        {
            _data.AddRange(value switch
            {
                byte small => [small],
                ushort medium => BitConverter.GetBytes(medium),
                int number => BitConverter.GetBytes(number),
                float number => BitConverter.GetBytes(number),
                double number => BitConverter.GetBytes(number),
                float[] numbers => [.. numbers.SelectMany(BitConverter.GetBytes)],
                SaveRefId record => Bytes(record),
                Counted { Zeros: > 0 } zeros => new byte[zeros.Zeros],
                Counted count => Count(count.Value),
                string text => [.. Text(text)],
                byte[] raw => raw,
                _ => throw new ArgumentException(value.GetType().Name, nameof(values))
            });
            if (value is not byte[])
            {
                _data.Add(0x7C);
            }
        }

        return this;
    }

    internal SaveRecord Zeros(string kinds)
    {
        foreach (var kind in kinds)
        {
            Put(kind switch
            {
                'b' => (byte)0,
                'h' => (ushort)0,
                'n' => 0,
                'f' => 0f,
                'v' => new float[3],
                'r' => default(SaveRefId),
                's' => new Counted(0, 6),
                _ => throw new ArgumentException(kinds, nameof(kinds))
            });
        }

        return this;
    }

    internal SaveRecord List(params object[][] entries)
    {
        Put(new Counted(entries.Length));
        foreach (var entry in entries)
        {
            Put(entry);
        }

        return this;
    }

    internal SaveRecord Block(byte[] data) => Put(new Counted(data.Length), data);

    internal static byte[] Bytes(SaveRefId record) =>
        [(byte)(record.Raw >> 16), (byte)(record.Raw >> 8), (byte)record.Raw];

    private static byte[] Count(int value)
    {
        if (value < 64)
        {
            return [(byte)(value << 2)];
        }

        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)((value << 2) | 1));
        return bytes;
    }

    private static IEnumerable<byte> Text(string text) =>
        [.. BitConverter.GetBytes((ushort)text.Length), 0x7C, .. Encoding.ASCII.GetBytes(text)];
}
