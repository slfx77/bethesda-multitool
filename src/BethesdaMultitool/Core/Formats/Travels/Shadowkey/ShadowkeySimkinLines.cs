using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Travels.Shadowkey;

/// <summary>
///     Line starts by the record rule: a CR followed by an LF, a lone CR and a lone LF each end a line; and the one-line
///     form a record prints of a source span. The reader's own token line (<see cref="ShadowkeySimkinToken.Line" />)
///     counts LF only and stays as it is for its consumers. Shadowkey's scripts are Latin-1 text, one byte one
///     character, so a character offset here is a byte offset in the file (the install's binary files are
///     LITTLE-endian, the N-Gage's ARM; nothing here reads them). See docs/formats/reference/shadowkey.md.
/// </summary>
internal static class ShadowkeySimkinLines
{
    /// <summary>The offsets where a line starts: 0, then the offset after each line end. At most text.Length + 1 entries.</summary>
    /// <param name="text">The script's text.</param>
    /// <returns>The ascending line starts.</returns>
    public static int[] Starts(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var starts = new List<int> { 0 };
        var i = 0;
        while (i < text.Length)
        {
            var c = text[i];
            if (c == '\r')
            {
                i += i + 1 < text.Length && text[i + 1] == '\n' ? 2 : 1;
                starts.Add(i);
                continue;
            }

            i++;
            if (c == '\n')
            {
                starts.Add(i);
            }
        }

        return [.. starts];
    }

    /// <summary>The 1-based line of <paramref name="offset" />: the number of starts at or below it.</summary>
    /// <param name="starts">The line starts of the text (<see cref="Starts" />).</param>
    /// <param name="offset">A character offset in the text, 0 or more.</param>
    /// <returns>The line, 1 or more.</returns>
    public static int LineOf(int[] starts, int offset)
    {
        ArgumentNullException.ThrowIfNull(starts);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        var index = Array.BinarySearch(starts, offset);
        return index >= 0 ? index + 1 : ~index;
    }

    /// <summary>
    ///     The span's characters with every run of space, tab, CR, LF, FF and VT replaced by one space, then trimmed at both
    ///     ends; comments are kept as written; every other character below U+0020, and U+007F to U+009F, is written as
    ///     <c>\x</c> and two upper-case hex digits; every other character is kept.
    /// </summary>
    /// <param name="text">The script's text.</param>
    /// <param name="start">The span's first character.</param>
    /// <param name="length">The span's length.</param>
    /// <returns>The span on one line.</returns>
    public static string OneLine(string text, int start, int length)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, text.Length - start);
        var builder = new StringBuilder(length);
        var blank = false;
        for (var i = start; i < start + length; i++)
        {
            var c = text[i];
            if (c is ' ' or '\t' or '\r' or '\n' or '\f' or '\v')
            {
                blank = builder.Length > 0;
                continue;
            }

            if (blank)
            {
                builder.Append(' ');
                blank = false;
            }

            Append(builder, c);
        }

        return builder.ToString();
    }

    /// <summary>The same escape of control characters over a whole string, with no white space folded.</summary>
    /// <param name="value">A token's text, for example a string literal's value.</param>
    /// <returns>The value with every control character written as <c>\x</c> and two hex digits.</returns>
    public static string Escape(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var plain = true;
        foreach (var c in value)
        {
            if (IsControl(c))
            {
                plain = false;
                break;
            }
        }

        if (plain)
        {
            return value;
        }

        var builder = new StringBuilder(value.Length + 8);
        foreach (var c in value)
        {
            Append(builder, c);
        }

        return builder.ToString();
    }

    private static bool IsControl(char c)
    {
        return c < ' ' || c is >= (char)0x7F and <= (char)0x9F;
    }

    private static void Append(StringBuilder builder, char c)
    {
        if (IsControl(c))
        {
            builder.Append(@"\x").Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
        }
        else
        {
            builder.Append(c);
        }
    }
}
