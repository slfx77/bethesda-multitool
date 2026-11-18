using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;

namespace BethesdaMultitool.Core.Worlds.OblivionPsp;

/// <summary>
///     One command of an Oblivion PSP entity section as BMT reads it: its section, index, length, kind and value. The
///     bytes are stored little-endian; a word is read as a little-endian u32.
/// </summary>
/// <remarks>
///     <para>
///         A command carries no type tag (Read: <see cref="OblivionPspEntity" />), so the kind is chosen in one of two
///         ways. At an index a layout names (<see cref="OblivionPspSpawnerLayout" />, <see cref="OblivionPspSpawnerSections" />)
///         the command is read in the kind of that index, whatever <see cref="OblivionPspPaddedText.TryRead" /> says of its
///         bytes (<see cref="AsText" />, <see cref="AsWord" />). At any other index <see cref="Classify" /> applies the
///         storage classes measured over the six retail builds: four bytes that do not parse as a padded string are a
///         word; four bytes that parse with 0xBF pad bytes after the NUL (an empty text <c>00 BF BF BF</c>, or a one- or
///         two-character text) are a text; four bytes that parse with only 0x00 bytes after the NUL, or none (<c>00 00 00
///         00</c>, <c>01 00 00 00</c>, <c>80 00 00 00</c>, a three-character text), are shown in both forms; any other
///         length that parses is a text.
///     </para>
///     <para>
///         Measured: every text slot of the censused classes stores its empty value as <c>00 BF BF BF</c> and every word
///         slot its zero as <c>00 00 00 00</c>, and no index of any censused class in any build holds both a text-shaped
///         and a word-shaped value. So a zero word never stands for an empty text, and the 0xBF pad tells a short text
///         from a small word.
///     </para>
/// </remarks>
/// <param name="Section">The section's class name.</param>
/// <param name="Index">The command index within its section.</param>
/// <param name="Length">The data's length in bytes.</param>
/// <param name="Kind">How the bytes are read.</param>
/// <param name="Text">The text, for <see cref="OblivionPspCommandKind.Text" /> and <see cref="OblivionPspCommandKind.Ambiguous" />; else null.</param>
/// <param name="Word">The little-endian u32, for <see cref="OblivionPspCommandKind.Word" /> and <see cref="OblivionPspCommandKind.Ambiguous" />; else null.</param>
/// <param name="Data">The stored bytes.</param>
internal sealed record OblivionPspCommandValue(
    string Section,
    uint Index,
    int Length,
    OblivionPspCommandKind Kind,
    string? Text,
    uint? Word,
    ReadOnlyMemory<byte> Data)
{
    /// <summary>The bytes of a word.</summary>
    public const int WordLength = sizeof(uint);

    /// <summary>The most bytes <see cref="Render" /> shows in hex; the rest are counted.</summary>
    public const int MaximumRenderedBytes = 32;

    /// <summary>
    ///     Whether a word is shown as a little-endian float (the 5.0 anchors of the layouts, <see cref="AsSingle" />).
    /// </summary>
    public bool IsSingle { get; init; }

    /// <summary>Whether the value is an empty text or a zero word (for both forms: four zero bytes).</summary>
    public bool IsDefault => Kind switch
    {
        OblivionPspCommandKind.Text => Text is { Length: 0 },
        OblivionPspCommandKind.Word or OblivionPspCommandKind.Ambiguous => Word == 0,
        _ => false
    };

    /// <summary>Reads a command at an index no layout names, by the storage classes (see the type remarks).</summary>
    /// <param name="section">The section's class name.</param>
    /// <param name="index">The command index.</param>
    /// <param name="data">The stored bytes.</param>
    /// <returns>The value.</returns>
    public static OblivionPspCommandValue Classify(string section, uint index, ReadOnlyMemory<byte> data)
    {
        ArgumentNullException.ThrowIfNull(section);
        var span = data.Span;
        var parses = OblivionPspPaddedText.TryRead(span, out var text);
        if (span.Length == WordLength)
        {
            var word = BinaryPrimitives.ReadUInt32LittleEndian(span);
            if (!parses)
            {
                return new OblivionPspCommandValue(section, index, span.Length, OblivionPspCommandKind.Word, null, word,
                    data);
            }

            return HasPadByte(span)
                ? new OblivionPspCommandValue(section, index, span.Length, OblivionPspCommandKind.Text, text, null, data)
                : new OblivionPspCommandValue(section, index, span.Length, OblivionPspCommandKind.Ambiguous, text, word,
                    data);
        }

        return parses
            ? new OblivionPspCommandValue(section, index, span.Length, OblivionPspCommandKind.Text, text, null, data)
            : new OblivionPspCommandValue(section, index, span.Length, OblivionPspCommandKind.Bytes, null, null, data);
    }

    /// <summary>Reads a command at an index a layout names as a text.</summary>
    /// <param name="section">The section's class name.</param>
    /// <param name="index">The command index.</param>
    /// <param name="data">The stored bytes.</param>
    /// <param name="note">Why the bytes are not read as the text the layout names, or null.</param>
    /// <returns>A text when the bytes are a padded string, else <see cref="OblivionPspCommandKind.Bytes" />.</returns>
    public static OblivionPspCommandValue AsText(string section, uint index, ReadOnlyMemory<byte> data, out string? note)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (OblivionPspPaddedText.TryRead(data.Span, out var text))
        {
            note = null;
            return new OblivionPspCommandValue(section, index, data.Length, OblivionPspCommandKind.Text, text, null, data);
        }

        note = string.Create(CultureInfo.InvariantCulture,
            $"{section} {index} is a text index of this layout but holds bytes that are not a padded string");
        return new OblivionPspCommandValue(section, index, data.Length, OblivionPspCommandKind.Bytes, null, null, data);
    }

    /// <summary>
    ///     Reads a command at an index a layout names as a word: four bytes are the little-endian u32 whatever
    ///     <see cref="OblivionPspPaddedText.TryRead" /> says of them.
    /// </summary>
    /// <param name="section">The section's class name.</param>
    /// <param name="index">The command index.</param>
    /// <param name="data">The stored bytes.</param>
    /// <param name="note">Why the bytes are not read as a word, or null.</param>
    /// <returns>A word when the data is four bytes, else <see cref="OblivionPspCommandKind.Bytes" />.</returns>
    public static OblivionPspCommandValue AsWord(string section, uint index, ReadOnlyMemory<byte> data, out string? note)
    {
        ArgumentNullException.ThrowIfNull(section);
        if (data.Length == WordLength)
        {
            note = null;
            return new OblivionPspCommandValue(section, index, data.Length, OblivionPspCommandKind.Word, null,
                BinaryPrimitives.ReadUInt32LittleEndian(data.Span), data);
        }

        note = string.Create(CultureInfo.InvariantCulture,
            $"{section} {index} is a word index of this layout but holds {data.Length} bytes, not 4");
        return new OblivionPspCommandValue(section, index, data.Length, OblivionPspCommandKind.Bytes, null, null, data);
    }

    /// <summary>
    ///     <see cref="AsWord" />, shown as a little-endian float by <see cref="Render" /> (the 5.0 anchors of the
    ///     layouts, stored <c>00 00 A0 40</c>).
    /// </summary>
    /// <param name="section">The section's class name.</param>
    /// <param name="index">The command index.</param>
    /// <param name="data">The stored bytes.</param>
    /// <param name="note">Why the bytes are not read as a word, or null.</param>
    /// <returns>The value.</returns>
    public static OblivionPspCommandValue AsSingle(string section, uint index, ReadOnlyMemory<byte> data, out string? note)
    {
        var value = AsWord(section, index, data, out note);
        return value.Kind == OblivionPspCommandKind.Word ? value with { IsSingle = true } : value;
    }

    /// <summary>
    ///     The value on one line: a text quoted (escaped as <see cref="OblivionPspStringDatabase.Escape" /> escapes a
    ///     stored text); a word as <c>word 300 (0x0000012C)</c>, or <c>float 5</c> for <see cref="IsSingle" />; both forms
    ///     as <c>word 65 (0x00000041) or text "A"</c>; other bytes as <c>bytes 8: 01 02 ...</c>, at most
    ///     <see cref="MaximumRenderedBytes" /> in hex, then <c>+N</c> for the rest.
    /// </summary>
    /// <returns>The text.</returns>
    public string Render()
    {
        return Kind switch
        {
            OblivionPspCommandKind.Text => Quote(Text ?? string.Empty),
            OblivionPspCommandKind.Word when IsSingle => "float " +
                                                         BitConverter.UInt32BitsToSingle(Word ?? 0)
                                                             .ToString("R", CultureInfo.InvariantCulture),
            OblivionPspCommandKind.Word => WordText(Word ?? 0),
            OblivionPspCommandKind.Ambiguous => WordText(Word ?? 0) + " or text " + Quote(Text ?? string.Empty),
            _ => BytesText(Data.Span)
        };
    }

    private static bool HasPadByte(ReadOnlySpan<byte> field)
    {
        var nul = field.IndexOf((byte)0);
        return nul >= 0 && nul + 1 < field.Length && field[nul + 1] == OblivionPspPaddedText.Pad;
    }

    private static string Quote(string text)
    {
        return "\"" + OblivionPspStringDatabase.Escape(text) + "\"";
    }

    private static string WordText(uint word)
    {
        return string.Create(CultureInfo.InvariantCulture, $"word {word} (0x{word:X8})");
    }

    private static string BytesText(ReadOnlySpan<byte> bytes)
    {
        var builder = new StringBuilder();
        builder.Append(CultureInfo.InvariantCulture, $"bytes {bytes.Length}:");
        var shown = Math.Min(bytes.Length, MaximumRenderedBytes);
        for (var position = 0; position < shown; position++)
        {
            builder.Append(' ').Append(bytes[position].ToString("X2", CultureInfo.InvariantCulture));
        }

        if (bytes.Length > shown)
        {
            builder.Append(CultureInfo.InvariantCulture, $" +{bytes.Length - shown}");
        }

        return builder.ToString();
    }
}
