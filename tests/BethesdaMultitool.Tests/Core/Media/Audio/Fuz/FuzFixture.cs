using System.Buffers.Binary;

namespace BethesdaMultitool.Tests.Core.Media.Audio.Fuz;

/// <summary>Hand-authored FUZ containers for the reader tests, written without the reader or any production writer.</summary>
internal static class FuzFixture
{
    /// <summary>
    ///     A complete 36-byte container, spelled out byte by byte: the header (FUZE, version 1, LIP length 4), four LIP
    ///     bytes holding the little-endian word 1 (the word every measured non-empty retail LIP payload opens with), and
    ///     a 20-byte RIFF XWMA stream whose size word 12 covers the form type and one empty data chunk.
    /// </summary>
    internal static byte[] Minimal() =>
    [
        0x46, 0x55, 0x5A, 0x45, 0x01, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00,
        0x01, 0x00, 0x00, 0x00,
        0x52, 0x49, 0x46, 0x46, 0x0C, 0x00, 0x00, 0x00, 0x58, 0x57, 0x4D, 0x41,
        0x64, 0x61, 0x74, 0x61, 0x00, 0x00, 0x00, 0x00
    ];

    /// <summary>The 20-byte RIFF stream at the end of <see cref="Minimal" />.</summary>
    internal static byte[] MinimalAudio() => Minimal()[16..];

    /// <summary>Builds a container from explicit parts; the header's LIP length is written as given, not measured.</summary>
    internal static byte[] Compose(uint version, uint declaredLipLength, ReadOnlySpan<byte> lip, ReadOnlySpan<byte> audio)
    {
        var bytes = new byte[12 + lip.Length + audio.Length];
        "FUZE"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), version);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), declaredLipLength);
        lip.CopyTo(bytes.AsSpan(12));
        audio.CopyTo(bytes.AsSpan(12 + lip.Length));
        return bytes;
    }

    /// <summary>
    ///     A 16-byte LIP payload that is itself a plausible RIFF header: "RIFF", size 28, "XWMA" and four filler bytes.
    ///     Placed at offset 12 of a 48-byte container ahead of <see cref="MinimalAudio" />, its size word ends exactly at
    ///     the end of the container, so a reader that searched for the first RIFF would find a stream that both opens
    ///     and tiles correctly at the wrong boundary.
    /// </summary>
    internal static byte[] DecoyLip() =>
    [
        0x52, 0x49, 0x46, 0x46, 0x1C, 0x00, 0x00, 0x00, 0x58, 0x57, 0x4D, 0x41,
        0x4A, 0x55, 0x4E, 0x4B
    ];
}
