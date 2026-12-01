using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Fallout;

/// <summary>
///     Fallout 1 and 2 text as the games draw it. Both games draw text with their own bitmap fonts, never through a
///     Windows or DOS code page: <c>FONT0.AAF</c> to <c>FONT4.AAF</c> (256 slots each) and <c>FONT0.FON</c> to
///     <c>FONT5.FON</c> (128 slots, so nothing above 0x7F) at the root of MASTER.DAT / master.dat, named by the
///     executables' <c>font%d.aaf</c> and <c>font%d.fon</c>. Measured December 1, 2026 with a read-only reader of the
///     fonts written from their own bytes (both layouts tile their files exactly), over both CDs, both Steam builds of
///     the corpus and the two installed Steam games (TestOutput/matrix-plan-20261116/F12-TEXT-GLYPHS/measure, g2 to
///     g3d): all six ship one <c>FONT1.AAF</c>, byte for byte, the nine-row font that draws above 0x7E (the other
///     nine-row font, <c>FONT0.AAF</c>, draws nothing there) and the only font that draws 0x82 to 0x8B, 0x91 to 0x98,
///     0x9A, 0x9B, 0x9F and most of 0xA1 to 0xBF; <c>FONT2.AAF</c> to <c>FONT4.AAF</c> (16 to 24 rows) draw letters and
///     a few marks there only. Which font the dialogue window selects is not read in the executables:
///     <c>FONT1.AAF</c> is the one that draws every byte the English message files hold in a text (0x85, 0x91, 0x92,
///     0x95 to 0x97, 0xBD, 0xE7, 0xE9, 0xEF), and the Steam Fallout's French and Spanish message files use its
///     accented letters throughout.
///     <para>
///         THE TABLE is <c>FONT1.AAF</c>'s. Its slots follow Windows-1252 as it stood before 1998: the empty slots are
///         exactly 1252's unassigned 0x81, 0x8D, 0x8F, 0x90 and 0x9D, plus 0x80, 0x8E and 0x9E (the euro sign and the
///         two z-carons, added to 1252 later), 0xA0 and 0xFF; every other slot from 0x82 but 0x8A, 0xAD and 0xB8
///         (below) draws its 1252 character. 0x85 draws three of the font's own '.' a pixel apart: the ellipsis
///         (U+2026). Read as Latin-1 it was U+0085 NEXT LINE, a line break, in each of the 3,003 ellipses of 2,350
///         Fallout 2 texts (106 in 86 Fallout texts); code page 437, which the readers' comments named, would read it
///         as an accented a. 0x92 is the apostrophe U+2019 (5,083 in Fallout 2 texts, 202 in Fallout's), 0x91, 0x93,
///         0x94 the other curly quotes, 0x95 the bullet, 0x96 and 0x97 the en and em dashes, 0xBD one half.
///     </para>
///     <para>
///         NOT SETTLED, written as <see cref="EscapePrefix" /> and two upper-case hex digits (the form Shadowkey's
///         script lines give a control character, <c>ShadowkeySimkinLines</c>): every byte below 0x20 but TAB, CR and
///         LF, which stay as stored (CR and LF the stored line breaks the views show, TAB as the Latin-1 read kept it);
///         0x7F; the ten empty slots (stored width 0, so the game draws nothing there); and the three slots whose
///         drawing shows another character than 1252's: 0x8A (drawn as 0x9A's lowercase s with caron, bit for bit,
///         where 1252 has the capital), 0xAD (a visible five-pixel dash, bit for bit 0x96's, where 1252's soft hyphen
///         draws nothing) and 0xB8 (the comma's drawing, bit for bit, where 1252 has the cedilla). None of them occurs
///         in a text of an English message file of the six installs. So no decoded string holds a C0 or C1 control
///         character but TAB, CR and LF.
///     </para>
/// </summary>
internal static class FalloutText
{
    /// <summary>An unsettled byte is written as this, then the byte in two upper-case hex digits.</summary>
    public const string EscapePrefix = @"\x";

    /// <summary>Decodes stored bytes as the games' text font draws them (see the type remarks).</summary>
    /// <param name="bytes">The stored text.</param>
    /// <returns>The text; a byte whose glyph is not settled is written as <c>\x</c> and its two hex digits.</returns>
    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(bytes.Length);
        foreach (var value in bytes)
        {
            Append(builder, value);
        }

        return builder.ToString();
    }

    /// <summary>
    ///     Decodes a text an earlier read kept as Latin-1 (one character per stored byte, U+0000 to U+00FF), as
    ///     <see cref="Decode" /> decodes its bytes: for a line of a list whose structure is read first. A character
    ///     above U+00FF, which no stored byte gives, is kept.
    /// </summary>
    /// <param name="text">The text, one character per stored byte.</param>
    /// <returns>The text as <see cref="Decode" /> gives it for the same bytes.</returns>
    public static string DecodeLatin1(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new StringBuilder(text.Length);
        foreach (var character in text)
        {
            if (character <= '\u00FF')
            {
                Append(builder, (byte)character);
            }
            else
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>The character <c>FONT1.AAF</c> draws for a byte, or null when it is not settled.</summary>
    /// <param name="value">A stored byte.</param>
    /// <returns>The character; TAB, CR and LF are themselves.</returns>
    public static char? CharacterOf(byte value)
    {
        return value switch
        {
            (byte)'\t' or (byte)'\n' or (byte)'\r' => (char)value,
            < 0x20 or 0x7F => null,
            < 0x80 => (char)value,
            0x82 => '\u201A',
            0x83 => '\u0192',
            0x84 => '\u201E',
            0x85 => '\u2026',
            0x86 => '\u2020',
            0x87 => '\u2021',
            0x88 => '\u02C6',
            0x89 => '\u2030',
            0x8B => '\u2039',
            0x8C => '\u0152',
            0x91 => '\u2018',
            0x92 => '\u2019',
            0x93 => '\u201C',
            0x94 => '\u201D',
            0x95 => '\u2022',
            0x96 => '\u2013',
            0x97 => '\u2014',
            0x98 => '\u02DC',
            0x99 => '\u2122',
            0x9A => '\u0161',
            0x9B => '\u203A',
            0x9C => '\u0153',
            0x9F => '\u0178',
            0xAD or 0xB8 => null,
            >= 0xA1 and <= 0xFE => (char)value,
            _ => null
        };
    }

    private static void Append(StringBuilder builder, byte value)
    {
        if (CharacterOf(value) is { } character)
        {
            builder.Append(character);
            return;
        }

        builder.Append(EscapePrefix).Append(value.ToString("X2", CultureInfo.InvariantCulture));
    }
}
