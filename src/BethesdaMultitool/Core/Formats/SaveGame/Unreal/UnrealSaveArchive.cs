using System.Buffers.Binary;
using BethesdaMultitool.Core.Formats.Oodle;
using BethesdaMultitool.Core.Formats.SaveGame.Plugin;

namespace BethesdaMultitool.Core.Formats.SaveGame.Unreal;

/// <summary>
///     The frame of an Unreal Engine save (<c>GVAS</c>): the save and engine versions, the branch, the versions of the
///     engine's own formats, then the name of the class whose <see cref="UnrealProperty" /> values follow. Large values
///     may be stored in compressed chunks.
/// </summary>
internal static class UnrealSaveArchive
{
    private const uint ChunkTag = 0x9E2A83C1;
    private const uint SecondChunkTag = 0x22222222;
    private const byte Oodle = 2;
    private const int LargestChunk = 0x20000;
    private const int FormatVersionLength = 20;

    public static ReadOnlySpan<byte> Magic => "GVAS"u8;

    /// <summary>Reads the frame and gives the class; the reader stands at its values afterwards.</summary>
    public static string ReadClass(PluginSaveReader reader)
    {
        if (!reader.Take(Magic.Length).SequenceEqual(Magic))
        {
            throw new InvalidDataException("Not an Unreal Engine save.");
        }

        // The save's version and the two of its packages, then the engine's version and change number.
        reader.Take(3 * sizeof(uint) + 3 * sizeof(ushort) + sizeof(uint));
        UnrealProperty.ReadText(reader);
        reader.UInt32();
        reader.Take((long)FormatVersionLength * reader.UInt32());
        return UnrealProperty.ReadText(reader);
    }

    /// <summary>
    ///     Unpacks the chunks that fill the reader. Each states two tags, the largest chunk, the method, its packed and
    ///     unpacked length, and both again for its only block. The unpacked data states its own length in front.
    /// </summary>
    /// <param name="reader">Stands at the first chunk.</param>
    /// <param name="bytes">The bytes the reader reads.</param>
    public static byte[] Unpack(PluginSaveReader reader, byte[] bytes)
    {
        var chunks = new List<(int Start, int Packed, int Output, int Length)>();
        long unpacked = 0;
        while (reader.Left > 0)
        {
            var (tag, second, largest, method) = (reader.UInt32(), reader.UInt32(), reader.Int64(), reader.Byte());
            var (packed, size, blockPacked, blockSize) = (reader.Int64(), reader.Int64(), reader.Int64(), reader.Int64());
            if (tag != ChunkTag || second != SecondChunkTag || method != Oodle || largest != LargestChunk ||
                size is <= 0 or > LargestChunk || (packed, size) != (blockPacked, blockSize))
            {
                throw new InvalidDataException($"Unknown kind of compressed data at byte {reader.Position}.");
            }

            chunks.Add((reader.Position, (int)packed, (int)unpacked, (int)size));
            reader.Take(packed);
            unpacked += size;
        }

        if (unpacked > Array.MaxLength)
        {
            throw new InvalidDataException($"The save's data unpacks to {unpacked} bytes.");
        }

        var output = new byte[unpacked];
        try
        {
            Parallel.ForEach(chunks, chunk => KrakenDecoder.Decode(
                bytes.AsSpan(chunk.Start, chunk.Packed), output.AsSpan(chunk.Output, chunk.Length)));
        }
        catch (AggregateException error) when (error.InnerException is InvalidDataException damage)
        {
            throw new InvalidDataException(damage.Message, damage);
        }

        return output.Length >= sizeof(int) && BinaryPrimitives.ReadInt32LittleEndian(output) == output.Length - sizeof(int)
            ? output
            : throw new InvalidDataException("The save's data does not unpack to the length it states.");
    }
}
