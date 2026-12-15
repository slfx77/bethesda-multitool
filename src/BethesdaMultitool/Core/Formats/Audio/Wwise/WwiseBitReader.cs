namespace BethesdaMultitool.Core.Formats.Audio.Wwise;

/// <summary>Reads Vorbis bit fields: the lowest bit of a byte first, a field's lowest bit first.</summary>
/// <param name="data">The bytes the fields lie in.</param>
internal ref struct WwiseBitReader(ReadOnlySpan<byte> data)
{
    private readonly ReadOnlySpan<byte> _data = data;

    /// <summary>How many bits were read.</summary>
    public int Position { get; private set; }

    /// <summary>Reads a field of 0 to 32 bits.</summary>
    /// <exception cref="InvalidDataException">The field runs past the bytes.</exception>
    public uint Read(int bits)
    {
        if (Position + bits > _data.Length * 8L)
        {
            throw new InvalidDataException("A Wwise Vorbis header ends inside a field.");
        }

        uint value = 0;
        for (var read = 0; read < bits;)
        {
            var offset = Position & 7;
            var take = Math.Min(8 - offset, bits - read);
            value |= (uint)((_data[Position >> 3] >> offset) & ((1 << take) - 1)) << read;
            read += take;
            Position += take;
        }

        return value;
    }
}
