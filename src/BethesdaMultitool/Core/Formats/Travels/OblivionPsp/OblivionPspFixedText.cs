using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     A fixed text buffer of an Oblivion PSP block resource record (a name of 32 bytes, an action text): the bytes before
///     the first 0x00, Latin-1, every byte one character. What follows the 0x00 (zeros, 0xCD fill, the remains of a default
///     text) is not text; a reader keeps the whole buffer where those bytes matter.
/// </summary>
internal static class OblivionPspFixedText
{
    /// <summary>Reads a buffer's text.</summary>
    /// <param name="buffer">The buffer's bytes.</param>
    /// <param name="terminated">Whether the buffer holds a 0x00; false gives every byte of it (a value finding for the caller).</param>
    /// <returns>The text.</returns>
    public static string Read(ReadOnlySpan<byte> buffer, out bool terminated)
    {
        var end = buffer.IndexOf((byte)0);
        terminated = end >= 0;
        return Encoding.Latin1.GetString(terminated ? buffer[..end] : buffer);
    }
}
