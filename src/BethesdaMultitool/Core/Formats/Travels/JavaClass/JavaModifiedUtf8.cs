using System.Diagnostics.CodeAnalysis;

namespace BethesdaMultitool.Core.Formats.Travels.JavaClass;

/// <summary>
///     Decodes the bytes of a Java class file's <c>CONSTANT_Utf8</c> entry, Java's "modified UTF-8", STRICTLY: one UTF-16
///     unit per group, a byte 0x01 to 0x7F alone, <c>110xxxxx 10xxxxxx</c> or <c>1110xxxx 10xxxxxx 10xxxxxx</c>; U+0000 only
///     as <c>C0 80</c>; a character above U+FFFF only as its two surrogates, each a three-byte group.
///     <para>
///         Refused, never replaced by U+FFFD: a 0x00 byte, a lead byte 0x80 to 0xBF or 0xF0 to 0xFF, a continuation byte
///         that is not <c>10xxxxxx</c>, a group cut by the end, an overlong group other than <c>C0 80</c>, and a surrogate
///         that is not half of a high-then-low pair. <see cref="System.Text.Encoding.UTF8" /> refuses <c>C0 80</c> and
///         the surrogate groups that javac writes; this accepts them.
///     </para>
///     <para>
///         Written from the published class-file format (clean room): no code of a game or of a decompiler was used.
///     </para>
/// </summary>
internal static class JavaModifiedUtf8
{
    /// <summary>Decodes the bytes, or reports where the first group that is not modified UTF-8 starts.</summary>
    /// <param name="bytes">The constant's bytes, without its 2-byte length.</param>
    /// <param name="text">The decoded text, or null.</param>
    /// <param name="failureOffset">The offset of the offending group's first byte, or -1 when the bytes decode.</param>
    /// <returns>Whether the bytes decode.</returns>
    public static bool TryDecode(ReadOnlySpan<byte> bytes, [NotNullWhen(true)] out string? text, out int failureOffset)
    {
        var units = new char[bytes.Length];
        failureOffset = Decode(bytes, units, out var count);
        if (failureOffset >= 0)
        {
            text = null;
            return false;
        }

        text = new string(units, 0, count);
        return true;
    }

    /// <summary>
    ///     Decodes group by group into <paramref name="units" /> (one unit per group, so never more units than bytes).
    /// </summary>
    /// <returns>The offset of the first group that does not decode, or -1.</returns>
    private static int Decode(ReadOnlySpan<byte> bytes, char[] units, out int count)
    {
        count = 0;
        var pendingHigh = -1;
        var index = 0;
        while (index < bytes.Length)
        {
            var start = index;
            int lead = bytes[index];
            int value;
            if (lead == 0x00 || lead is >= 0x80 and <= 0xBF || lead >= 0xF0)
            {
                return start;
            }

            if (lead < 0x80)
            {
                value = lead;
                index += 1;
            }
            else if (lead < 0xE0)
            {
                if (index + 1 >= bytes.Length || (bytes[index + 1] & 0xC0) != 0x80)
                {
                    return start;
                }

                value = ((lead & 0x1F) << 6) | (bytes[index + 1] & 0x3F);
                if (value < 0x80 && !(lead == 0xC0 && bytes[index + 1] == 0x80))
                {
                    return start;
                }

                index += 2;
            }
            else
            {
                if (index + 2 >= bytes.Length || (bytes[index + 1] & 0xC0) != 0x80 ||
                    (bytes[index + 2] & 0xC0) != 0x80)
                {
                    return start;
                }

                value = ((lead & 0x0F) << 12) | ((bytes[index + 1] & 0x3F) << 6) | (bytes[index + 2] & 0x3F);
                if (value < 0x800)
                {
                    return start;
                }

                index += 3;
            }

            var unit = (char)value;
            if (char.IsHighSurrogate(unit))
            {
                if (pendingHigh >= 0)
                {
                    return pendingHigh;
                }

                pendingHigh = start;
            }
            else if (char.IsLowSurrogate(unit))
            {
                if (pendingHigh < 0)
                {
                    return start;
                }

                pendingHigh = -1;
            }
            else if (pendingHigh >= 0)
            {
                return pendingHigh;
            }

            units[count++] = unit;
        }

        return pendingHigh;
    }
}
