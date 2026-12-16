using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Formats.SaveGame.Plugin;

/// <summary>
///     Reads the values of a save in order: Skyrim, Fallout 4 and Oblivion. Little-endian, the record IDs of the first
///     two excepted.
/// </summary>
internal class PluginSaveReader(byte[] bytes, int position, int end)
{
    public PluginSaveReader(byte[] bytes, int position = 0) : this(bytes, position, bytes.Length)
    {
    }

    public int Position { get; private set; } = position;

    public int Left => end - Position;

    public ReadOnlySpan<byte> Take(long count)
    {
        if (count < 0 || Position + count > end)
        {
            throw new InvalidDataException($"Save data ends at byte {end}; {count} more were needed at {Position}.");
        }

        var span = bytes.AsSpan(Position, (int)count);
        Position += (int)count;
        return span;
    }

    public byte Byte() => Take(1)[0];

    public short Int16() => BinaryPrimitives.ReadInt16LittleEndian(Take(2));

    public ushort UInt16() => BinaryPrimitives.ReadUInt16LittleEndian(Take(2));

    public int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Take(4));

    public uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Take(4));

    public long Int64() => BinaryPrimitives.ReadInt64LittleEndian(Take(8));

    public float Single() => BinaryPrimitives.ReadSingleLittleEndian(Take(4));

    public double Double() => BinaryPrimitives.ReadDoubleLittleEndian(Take(8));

    public Vector3 Vector() => new(Single(), Single(), Single());

    /// <summary>A uint16 length and Windows-1252 bytes.</summary>
    public string Text() => EsmStringUtils.DecodeGameText(Take(UInt16()));

    /// <summary>Three bytes, the highest first.</summary>
    public SaveRefId Record() => SaveRefId.Read(Take(3), 0);

    /// <summary>A number in one, two or four bytes: the low two bits of the first byte name the size.</summary>
    public int Count()
    {
        uint first = Byte();
        var value = (first & 3) switch
        {
            0 => first,
            1 => first | ((uint)Byte() << 8),
            _ => first | ((uint)Byte() << 8) | ((uint)UInt16() << 16)
        };
        return (int)(value >> 2);
    }

    /// <summary>A list behind a <see cref="Count" />.</summary>
    public List<T> List<T>(Func<PluginSaveReader, T> item) => List(Count(), item);

    /// <summary>A list behind a uint32 count.</summary>
    public List<T> LongList<T>(Func<PluginSaveReader, T> item) => List(UInt32(), item);

    public List<T> List<T>(long count, Func<PluginSaveReader, T> item)
    {
        // Every item takes at least one byte, so a larger count is a wrong one.
        if (count < 0 || count > Left)
        {
            throw new InvalidDataException($"A list of {count} items at byte {Position} is longer than its record.");
        }

        var list = new List<T>((int)count);
        for (var index = 0; index < count; index++)
        {
            list.Add(item(this));
        }

        return list;
    }
}
