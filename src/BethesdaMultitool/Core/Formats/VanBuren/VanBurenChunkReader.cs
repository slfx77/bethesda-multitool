using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>
///     Reads the fields of one chunk of an entity template in order, little-endian. Every read is checked against the
///     chunk's end, and an overrun names the chunk.
/// </summary>
internal ref struct VanBurenChunkReader
{
    private readonly ReadOnlySpan<byte> _bytes;
    private readonly string _tag;
    private int _position;

    /// <summary>Starts at the first field of a chunk.</summary>
    /// <param name="record">The whole template.</param>
    /// <param name="chunk">The chunk.</param>
    public VanBurenChunkReader(ReadOnlySpan<byte> record, VanBurenEntityChunk chunk)
    {
        _bytes = record.Slice(chunk.Offset, chunk.Length);
        _tag = chunk.Tag;
        _position = VanBurenEntityTemplate.ChunkHeaderLength;
    }

    /// <summary>How many bytes follow.</summary>
    public readonly int Remaining => _bytes.Length - _position;

    /// <summary>Reads a byte.</summary>
    public byte Byte()
    {
        return Take(1)[0];
    }

    /// <summary>Reads a dword.</summary>
    public uint Dword()
    {
        return BinaryPrimitives.ReadUInt32LittleEndian(Take(4));
    }

    /// <summary>Reads a text: a u16 length and that many one-byte characters.</summary>
    public string Text()
    {
        return Encoding.Latin1.GetString(Take(BinaryPrimitives.ReadUInt16LittleEndian(Take(2))));
    }

    /// <summary>Reads a count of entries that each take at least <paramref name="size" /> bytes.</summary>
    /// <param name="size">The least an entry takes.</param>
    public int Count(int size)
    {
        var count = Dword();
        return count <= Remaining / size
            ? (int)count
            : throw new InvalidDataException($"The {_tag} chunk counts {count} entries in {Remaining} bytes.");
    }

    /// <summary>Reads a count and that many texts.</summary>
    public string[] Texts()
    {
        return Texts(Count(2));
    }

    /// <summary>Reads texts.</summary>
    /// <param name="count">How many.</param>
    public string[] Texts(int count)
    {
        var texts = new string[count];
        for (var index = 0; index < count; index++)
        {
            texts[index] = Text();
        }

        return texts;
    }

    /// <summary>Whether a nested chunk of this tag follows.</summary>
    /// <param name="tag">Its tag.</param>
    public readonly bool IsAt(string tag)
    {
        return Remaining >= VanBurenEntityTemplate.ChunkHeaderLength &&
               _bytes.Slice(_position, tag.Length).SequenceEqual(Encoding.ASCII.GetBytes(tag));
    }

    /// <summary>Passes over bytes.</summary>
    /// <param name="length">How many.</param>
    public void Skip(int length)
    {
        Take(length);
    }

    private ReadOnlySpan<byte> Take(int length)
    {
        if (length < 0 || length > Remaining)
        {
            throw new InvalidDataException(
                $"The {_tag} chunk ends at {_bytes.Length}; {length} bytes at {_position} do not fit.");
        }

        var taken = _bytes.Slice(_position, length);
        _position += length;
        return taken;
    }
}
