namespace BethesdaMultitool.Core.Formats.Audio.Wwise;

/// <summary>Writes Vorbis bit fields: the lowest bit of a byte first, a field's lowest bit first.</summary>
internal sealed class WwiseBitWriter
{
    private readonly List<byte> _bytes = [];
    private ulong _pending;
    private int _pendingBits;

    /// <summary>Writes the lowest <paramref name="bits" /> bits (0 to 32) of <paramref name="value" />.</summary>
    public void Write(uint value, int bits)
    {
        _pending |= (value & ((1UL << bits) - 1)) << _pendingBits;
        _pendingBits += bits;
        while (_pendingBits >= 8)
        {
            _bytes.Add((byte)_pending);
            _pending >>= 8;
            _pendingBits -= 8;
        }
    }

    /// <summary>Copies a field from <paramref name="source" /> and returns it.</summary>
    public uint Copy(ref WwiseBitReader source, int bits)
    {
        var value = source.Read(bits);
        Write(value, bits);
        return value;
    }

    /// <summary>The bytes written, the last one filled up with zero bits.</summary>
    public byte[] ToArray()
    {
        return _pendingBits == 0 ? [.. _bytes] : [.. _bytes, (byte)_pending];
    }
}
