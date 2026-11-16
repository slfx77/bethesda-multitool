using System.Buffers.Binary;
using System.Text;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Synthetic TES3 subrecord bytes for the Morrowind record tests: little-endian writers and NUL-terminated
///     strings. The fixtures' text is ASCII, which Latin-1 and Windows-1252 encode alike.
/// </summary>
internal static class Tes3Bytes
{
    internal static RawSubrecord Sub(string signature, byte[] data)
    {
        return new RawSubrecord(signature, data);
    }

    internal static byte[] Z(string text)
    {
        return [.. Encoding.Latin1.GetBytes(text), 0];
    }

    internal static byte[] U16(int value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        return bytes;
    }

    internal static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    internal static byte[] S32(int value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
        return bytes;
    }

    internal static byte[] F32(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }

    internal static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(part => part)];
    }
}
