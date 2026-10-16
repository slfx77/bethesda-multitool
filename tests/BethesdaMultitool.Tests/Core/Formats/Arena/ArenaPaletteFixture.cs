using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>Small valid containers with deliberately disagreeing colours; no production routing builds expectations.</summary>
internal static class ArenaPaletteFixture
{
    internal const byte Probe = 5;

    internal static byte[] Col(byte red, byte green = 0, byte blue = 0)
    {
        var bytes = new byte[776];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 776);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 0xB123);
        bytes[8 + Probe * 3] = red;
        bytes[8 + Probe * 3 + 1] = green;
        bytes[8 + Probe * 3 + 2] = blue;
        return bytes;
    }

    internal static byte[] Image(byte red6 = 0, byte green6 = 0, byte blue6 = 0, bool embedded = false)
    {
        var bytes = new byte[14 + (embedded ? 768 : 0)];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), (ushort)(embedded ? 0x100 : 0));
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), 2);
        bytes[13] = Probe;
        if (embedded)
        {
            bytes[14 + Probe * 3] = red6;
            bytes[14 + Probe * 3 + 1] = green6;
            bytes[14 + Probe * 3 + 2] = blue6;
        }

        return bytes;
    }

    internal static byte[] Cif(int frames) => Enumerable.Range(0, frames).SelectMany(_ => Image()).ToArray();

    internal static byte[] Raw(int pixels)
    {
        var bytes = new byte[pixels];
        bytes[1] = Probe;
        return bytes;
    }

    internal static byte[] Archive(params (string Name, byte[] Bytes)[] entries)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        writer.Write(checked((ushort)entries.Length));
        foreach (var entry in entries) writer.Write(entry.Bytes);
        foreach (var entry in entries)
        {
            var name = new byte[12];
            Encoding.ASCII.GetBytes(entry.Name.AsSpan(), name);
            writer.Write(name);
            writer.Write((ushort)0);
            writer.Write(checked((uint)entry.Bytes.Length));
        }

        writer.Flush();
        return stream.ToArray();
    }
}
