using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>
///     The text forms the Oblivion PSP conversation and quest records share (docs/formats/reference/oblivion-psp.md, the
///     conversation and quest records): a quoted stored text, a looked-up text, bytes in hex, word lists. The stored texts
///     come from little-endian resources; nothing here reads bytes.
/// </summary>
internal static class OblivionPspTalkWords
{
    /// <summary>A stored text in quotes on one line: escaped as the string records escape it, a quote as <c>\"</c>.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The quoted text.</returns>
    public static string Quote(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return "\"" + OblivionPspStringDatabase.Escape(text).Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
    }

    /// <summary>A quoted text, or <c>none</c> for null.</summary>
    /// <param name="text">The text, or null.</param>
    /// <returns>The form.</returns>
    public static string QuoteOrNone(string? text)
    {
        return text is null ? "none" : Quote(text);
    }

    /// <summary>A looked-up text: quoted when present, else <c>[no text]</c>, <c>[no string database]</c> or <c>none</c>.</summary>
    /// <param name="text">The lookup.</param>
    /// <returns>The form.</returns>
    public static string Shown(OblivionPspText text)
    {
        return text.State switch
        {
            OblivionPspTextState.Present => Quote(text.Text ?? string.Empty),
            OblivionPspTextState.Absent => "[no text]",
            OblivionPspTextState.NoDatabase => "[no string database]",
            _ => "none"
        };
    }

    /// <summary>Bytes as two upper-case hex digits each, separated by spaces.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The text.</returns>
    public static string Hex(ReadOnlySpan<byte> bytes)
    {
        return OblivionPspBlockResource.HexBytes(bytes);
    }

    /// <summary><c>1 line</c> or <c>2 lines</c>.</summary>
    /// <param name="count">The count.</param>
    /// <param name="singular">The word for one.</param>
    /// <param name="plural">The word for several.</param>
    /// <returns>The count and its word.</returns>
    public static string Count(int count, string singular, string plural)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? singular : plural)}");
    }

    /// <summary>
    ///     A list: <c>a</c>, <c>a and b</c>, <c>a, b, and c</c>; past <paramref name="most" /> items the rest are counted
    ///     (<c>a, b, c, and 2 more places</c>).
    /// </summary>
    /// <param name="items">The items.</param>
    /// <param name="most">The most items named.</param>
    /// <param name="singular">The word after a count of one for the rest (<c>place</c>), or null for none.</param>
    /// <param name="plural">The word after a larger count (<c>places</c>), or null for none.</param>
    /// <returns>The list.</returns>
    public static string Join(IReadOnlyList<string> items, int most, string? singular, string? plural)
    {
        ArgumentNullException.ThrowIfNull(items);
        var shown = new List<string>(Math.Min(items.Count, most) + 1);
        for (var index = 0; index < items.Count && index < most; index++)
        {
            shown.Add(items[index]);
        }

        if (items.Count > most)
        {
            var rest = items.Count - most;
            var noun = rest == 1 ? singular : plural;
            shown.Add(noun is null
                ? string.Create(CultureInfo.InvariantCulture, $"{rest} more")
                : string.Create(CultureInfo.InvariantCulture, $"{rest} more {noun}"));
        }

        return shown.Count switch
        {
            0 => string.Empty,
            1 => shown[0],
            2 => shown[0] + " and " + shown[1],
            _ => string.Join(", ", shown.Take(shown.Count - 1)) + ", and " + shown[^1]
        };
    }

    /// <summary>Numbers as <c>1</c>, <c>1 and 5</c>, <c>1, 5 and 6</c> (the form of a status line).</summary>
    /// <param name="numbers">The numbers.</param>
    /// <returns>The list.</returns>
    public static string Numbers(IReadOnlyList<int> numbers)
    {
        ArgumentNullException.ThrowIfNull(numbers);
        var builder = new StringBuilder();
        for (var index = 0; index < numbers.Count; index++)
        {
            if (index > 0)
            {
                builder.Append(index == numbers.Count - 1 ? " and " : ", ");
            }

            builder.Append(numbers[index].ToString(CultureInfo.InvariantCulture));
        }

        return builder.ToString();
    }

    /// <summary>
    ///     The status of the elements 0 to n - 1: <c>all 0</c>, or each non-zero value with its elements and then
    ///     <c>0 on the others</c> when any element is 0.
    /// </summary>
    /// <param name="bytes">The status bytes.</param>
    /// <param name="elements">The element count.</param>
    /// <returns>The summary.</returns>
    public static string StatusSummary(ReadOnlySpan<byte> bytes, int elements)
    {
        var byValue = new List<int>[4];
        for (var value = 0; value < byValue.Length; value++)
        {
            byValue[value] = [];
        }

        var counted = Math.Min(elements, bytes.Length * 4);
        for (var element = 0; element < counted; element++)
        {
            byValue[OblivionPspStatusBits.Get(bytes, element)].Add(element);
        }

        var parts = new List<string>(3);
        for (var value = 1; value < byValue.Length; value++)
        {
            if (byValue[value].Count > 0)
            {
                var word = byValue[value].Count == 1 ? "element" : "elements";
                parts.Add(string.Create(CultureInfo.InvariantCulture,
                    $"status {value} on {word} {Numbers(byValue[value])}"));
            }
        }

        if (parts.Count == 0)
        {
            return "all 0";
        }

        var text = string.Join("; ", parts);
        return byValue[0].Count > 0 ? text + ", 0 on the others" : text;
    }

    /// <summary>A text with its first letter upper-cased (a rule sentence used as a sentence of its own).</summary>
    /// <param name="text">The text.</param>
    /// <returns>The text.</returns>
    public static string Capitalized(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>
    ///     One unknown field: <c>label +0x10: 01</c> for up to 8 bytes, else the length and up to 8 bytes that are not 0
    ///     with their offsets in the field; null when every byte is 0.
    /// </summary>
    /// <param name="label">Whose field it is.</param>
    /// <param name="offset">The field's offset in its record.</param>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The line, or null.</returns>
    public static string? UnknownLine(string label, int offset, ReadOnlySpan<byte> bytes)
    {
        if (bytes.IndexOfAnyExcept((byte)0) < 0)
        {
            return null;
        }

        var head = label.Length == 0
            ? string.Create(CultureInfo.InvariantCulture, $"+0x{offset:X2}: ")
            : string.Create(CultureInfo.InvariantCulture, $"{label} +0x{offset:X2}: ");
        if (bytes.Length <= 8)
        {
            return head + Hex(bytes);
        }

        var notZero = new List<string>();
        var count = 0;
        for (var index = 0; index < bytes.Length; index++)
        {
            if (bytes[index] == 0)
            {
                continue;
            }

            count++;
            if (notZero.Count < 8)
            {
                notZero.Add(string.Create(CultureInfo.InvariantCulture, $"{bytes[index]:X2} at +0x{index:X2}"));
            }
        }

        var listed = string.Join(", ", notZero);
        if (count > notZero.Count)
        {
            listed += string.Create(CultureInfo.InvariantCulture, $", and {count - notZero.Count} more");
        }

        return head + string.Create(CultureInfo.InvariantCulture, $"{bytes.Length} bytes, {count} not 0: ") + listed;
    }
}
