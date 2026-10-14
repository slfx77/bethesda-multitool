using System.Buffers.Binary;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

/// <summary>
///     The padded strings of an Oblivion PSP pack entry's resource wrappers (<c>0x0716</c>), class registry
///     (<c>0x071C</c>) and entity streams (<c>0x0704</c>): Latin-1 text, a NUL, then pad bytes to the next multiple of four.
/// </summary>
/// <remarks>
///     <para>
///         Measured over the six dated builds (2026-10-13, <c>TestOutput/oblivion-psp-world-adapter-20261013/scratch</c>):
///         every wrapper string (7,657 wrappers, four strings each), every class-registry name (553 registries) and every
///         entity name command (17,240) is padded MINIMALLY, so a field is exactly <c>(length + 4) &amp; ~3</c> bytes. The
///         pad byte is <c>0xBF</c> everywhere but the 24 wrappers of the June 2006 build's two zone entries, which pad with
///         <c>0x00</c>, so both are accepted; a field mixing the two, or carrying any other byte after its NUL, is not one.
///     </para>
/// </remarks>
internal static class OblivionPspPaddedText
{
    /// <summary>The pad byte of every build from November 2006 on.</summary>
    public const byte Pad = 0xBF;

    /// <summary>The pad byte of the June 2006 build's resource wrappers.</summary>
    public const byte ZeroPad = 0x00;

    /// <summary>The bytes a padded field of a text of <paramref name="length" /> characters occupies.</summary>
    /// <param name="length">The text's length in bytes, without its NUL.</param>
    /// <returns>The length plus its NUL, rounded up to a multiple of four.</returns>
    public static int FieldLength(int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        return (length + 4) & ~3;
    }

    /// <summary>
    ///     Reads a whole padded field: it must hold a NUL, its length must be the minimal padding of the text before that
    ///     NUL, and every byte after the NUL must be one pad byte (<see cref="Pad" /> or <see cref="ZeroPad" />).
    /// </summary>
    /// <param name="field">The field's bytes.</param>
    /// <param name="text">The text before the NUL, Latin-1, on success.</param>
    /// <returns>True when the field is a padded string.</returns>
    public static bool TryRead(ReadOnlySpan<byte> field, out string text)
    {
        text = string.Empty;
        var nul = field.IndexOf((byte)0);
        if (nul < 0 || field.Length != FieldLength(nul))
        {
            return false;
        }

        var padding = field[(nul + 1)..];
        if (padding.Length > 0 && (padding[0] is not (Pad or ZeroPad) || padding.IndexOfAnyExcept(padding[0]) >= 0))
        {
            return false;
        }

        text = Encoding.Latin1.GetString(field[..nul]);
        return true;
    }

    /// <summary>
    ///     Reads a length-prefixed padded field at <paramref name="offset" />: a u32 byte count, then that many bytes read
    ///     by <see cref="TryRead" />.
    /// </summary>
    /// <param name="buffer">The buffer.</param>
    /// <param name="offset">The offset of the u32 count.</param>
    /// <param name="text">The text on success.</param>
    /// <param name="next">The offset one past the field on success.</param>
    /// <returns>True when the count fits the buffer and the field is a padded string.</returns>
    public static bool TryReadPrefixed(ReadOnlySpan<byte> buffer, int offset, out string text, out int next)
    {
        text = string.Empty;
        next = offset;
        if (offset < 0 || offset > buffer.Length - sizeof(uint))
        {
            return false;
        }

        var count = BinaryPrimitives.ReadUInt32LittleEndian(buffer[offset..]);
        var start = offset + sizeof(uint);
        if (count > (uint)(buffer.Length - start) || !TryRead(buffer.Slice(start, (int)count), out text))
        {
            return false;
        }

        next = start + (int)count;
        return true;
    }
}
