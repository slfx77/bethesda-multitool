using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.SaveGame;

/// <summary>Writes the values of an invented Skyrim or Fallout 4 save in order.</summary>
internal sealed class SaveWriter
{
    private readonly List<byte> _bytes = [];

    public int Length => _bytes.Count;

    public byte[] ToArray() => [.. _bytes];

    public SaveWriter Bytes(params byte[] values)
    {
        _bytes.AddRange(values);
        return this;
    }

    public SaveWriter Byte(byte value) => Bytes(value);

    public SaveWriter UInt16(ushort value) => Bytes((byte)value, (byte)(value >> 8));

    public SaveWriter UInt32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return Bytes(bytes);
    }

    public SaveWriter Int32(int value) => UInt32(unchecked((uint)value));

    public SaveWriter UInts(uint[] values)
    {
        foreach (var value in values)
        {
            UInt32(value);
        }

        return this;
    }

    public SaveWriter Single(float value) => Int32(BitConverter.SingleToInt32Bits(value));

    public SaveWriter Singles(params float[] values)
    {
        foreach (var value in values)
        {
            Single(value);
        }

        return this;
    }

    public SaveWriter Text(string value) => UInt16((ushort)value.Length).Bytes(Encoding.ASCII.GetBytes(value));

    public SaveWriter Texts(string[] values)
    {
        foreach (var value in values)
        {
            Text(value);
        }

        return this;
    }

    /// <summary>A record ID: three bytes, the highest first.</summary>
    public SaveWriter Record(uint value) => Bytes((byte)(value >> 16), (byte)(value >> 8), (byte)value);

    /// <summary>A count below 64 in its one-byte form.</summary>
    public SaveWriter Counted(byte value) => Byte((byte)(value << 2));
}
