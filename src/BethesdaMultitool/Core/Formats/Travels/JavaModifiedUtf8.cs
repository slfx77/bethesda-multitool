using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels;

/// <summary>
///     Java's "modified UTF-8", the text form of <c>DataOutputStream.writeUTF</c>, decoded as the
///     <c>java.io.DataInput</c> specification states it: a group of one byte <c>0xxxxxxx</c>, two bytes
///     <c>110xxxxx 10xxxxxx</c> or three bytes <c>1110xxxx 10xxxxxx 10xxxxxx</c> gives one UTF-16 code unit. So a NUL
///     is <c>C0 80</c> and a character outside the Basic Multilingual Plane is two three-byte surrogate halves; four-byte
///     groups do not exist.
///     <para>
///         The data tables decode under strict UTF-8 (<see cref="TravelsDataReader.ReadUtf" />). A saved game also
///         holds the name the player typed, which no retail census covers, so a save is read with Java's own rule.
///     </para>
/// </summary>
internal static class JavaModifiedUtf8
{
    /// <summary>Decodes one string's bytes (without the length prefix).</summary>
    /// <param name="bytes">The encoded bytes.</param>
    /// <param name="what">The string's place, for the error message.</param>
    /// <exception cref="InvalidDataException">A byte group that Java's reader rejects.</exception>
    public static string Decode(ReadOnlySpan<byte> bytes, string what)
    {
        var text = new StringBuilder(bytes.Length);
        var index = 0;
        while (index < bytes.Length)
        {
            var first = bytes[index];
            if ((first & 0x80) == 0)
            {
                text.Append((char)first);
                index++;
            }
            else if ((first & 0xE0) == 0xC0)
            {
                var second = Continuation(bytes, index, 1, what);
                text.Append((char)(((first & 0x1F) << 6) | second));
                index += 2;
            }
            else if ((first & 0xF0) == 0xE0)
            {
                var second = Continuation(bytes, index, 1, what);
                var third = Continuation(bytes, index, 2, what);
                text.Append((char)(((first & 0x0F) << 12) | (second << 6) | third));
                index += 3;
            }
            else
            {
                throw new InvalidDataException($"{what}: byte 0x{first:X2} at {index} does not start a Java UTF group.");
            }
        }

        return text.ToString();
    }

    private static int Continuation(ReadOnlySpan<byte> bytes, int start, int offset, string what)
    {
        if (start + offset >= bytes.Length)
        {
            throw new InvalidDataException($"{what}: the Java UTF group at {start} ends past the string.");
        }

        var value = bytes[start + offset];
        if ((value & 0xC0) != 0x80)
        {
            throw new InvalidDataException(
                $"{what}: byte 0x{value:X2} at {start + offset} is not a continuation of the group at {start}.");
        }

        return value & 0x3F;
    }
}
