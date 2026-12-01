using System.Text;
using BethesdaMultitool.Core.Formats.Fallout;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout;

/// <summary>
///     Fallout 1 and 2 text decodes as the games' text font, FONT1.AAF, draws it (FalloutText; measured December 1,
///     2026 with a read-only reader of the fonts: TestOutput/matrix-plan-20261116/F12-TEXT-GLYPHS/measure, the glyph
///     sheet g3b_glyph_sheet.out.txt and the identities g3c_glyph_identity.out.txt). Every expected character below is
///     written by hand from those drawings, never through an encoder, so it does not depend on the code under test.
///     Near misses: Latin-1 (the old read: 0x85 is U+0085 NEXT LINE, a line break, and .NET white space), code page 437
///     (0x85 an accented a) and plain Windows-1252 (0x8A, 0xAD and 0xB8 as the code page names them, 0x81 a C1
///     control).
/// </summary>
public sealed class FalloutTextTests
{
    /// <summary>
    ///     The bytes from 0x80 the English message files hold (measure/g4, g5: 0x85, 0x91, 0x92, 0x95 to 0x97, 0xBD,
    ///     0xE7, 0xE9 and 0xEF in texts; 0xB0 and 0xB1 in comment banners), and 0x93 and 0x94 (in no file) from the
    ///     same drawings, read as drawn: 0x85 three of the font's own dots, 0x91 to 0x94 the curly quotes, 0x95 the
    ///     bullet, 0x96 and 0x97 the dashes, then degree, plus-minus, one half, c-cedilla, e-acute and i-diaeresis.
    /// </summary>
    [Fact]
    public void TheMessageFilesHighBytesReadAsTheFontDrawsThem()
    {
        byte[] stored = [0x85, 0x91, 0x92, 0x93, 0x94, 0x95, 0x96, 0x97, 0xB0, 0xB1, 0xBD, 0xE7, 0xE9, 0xEF];

        var text = FalloutText.Decode(stored);

        Assert.Equal("\u2026\u2018\u2019\u201C\u201D\u2022\u2013\u2014\u00B0\u00B1\u00BD\u00E7\u00E9\u00EF", text);
        Assert.NotEqual(Encoding.Latin1.GetString(stored), text);
    }

    /// <summary>
    ///     Every slot from 0x80, decoded in one call, against an expected string typed slot by slot, eight a row. Where
    ///     each value comes from: FONT1.AAF's drawings (measure/g3_glyph_art.out.txt, the pixel values, and
    ///     g3b_glyph_sheet.out.txt, the bottom-aligned sheet), read by eye and read again by the independent review's
    ///     own renders (review/REVIEW.md, "Glyphs"): 0x82 to 0x9F the low quotes, f-hook, ellipsis, daggers,
    ///     circumflex, per mille, guillemets, OE and oe, curly quotes, bullet, dashes, small tilde, TM, s-caron and
    ///     Y-diaeresis drawn there; 0xA1 to 0xFE but 0xAD and 0xB8 the Latin-1 sign or letter each slot draws; written
    ///     as \x and the byte, the ten empty slots (measure/g3d: width 0 and height 0) and the three whose drawing is
    ///     bit for bit another character's (measure/g3c: 0x8A as 0x9A, 0xAD as 0x96, 0xB8 as the comma). Never from the
    ///     table in FalloutText. Near misses: Windows-1252 (S-caron, a soft hyphen and a cedilla for 0x8A, 0xAD and
    ///     0xB8, C1 controls for its five unassigned bytes), Latin-1 (C1 controls for 0x80 to 0x9F) and any one wrong
    ///     code point, such as OE (U+0152) for 0x9C, which occurs 50 times in the Fallout Steam build's TEXT\FRENCH.
    /// </summary>
    [Fact]
    public void EverySlotFrom0x80ReadsAsFont1DrawsIt()
    {
        var high = new byte[128];
        for (var i = 0; i < high.Length; i++)
        {
            high[i] = (byte)(0x80 + i);
        }

        const string expected =
            @"\x80\x81" + "\u201A\u0192\u201E\u2026\u2020\u2021" + // 0x80
            "\u02C6\u2030" + @"\x8A" + "\u2039\u0152" + @"\x8D\x8E\x8F" + // 0x88
            @"\x90" + "\u2018\u2019\u201C\u201D\u2022\u2013\u2014" + // 0x90
            "\u02DC\u2122\u0161\u203A\u0153" + @"\x9D\x9E" + "\u0178" + // 0x98
            @"\xA0" + "\u00A1\u00A2\u00A3\u00A4\u00A5\u00A6\u00A7" + // 0xA0
            "\u00A8\u00A9\u00AA\u00AB\u00AC" + @"\xAD" + "\u00AE\u00AF" + // 0xA8
            "\u00B0\u00B1\u00B2\u00B3\u00B4\u00B5\u00B6\u00B7" + // 0xB0
            @"\xB8" + "\u00B9\u00BA\u00BB\u00BC\u00BD\u00BE\u00BF" + // 0xB8
            "\u00C0\u00C1\u00C2\u00C3\u00C4\u00C5\u00C6\u00C7" + // 0xC0
            "\u00C8\u00C9\u00CA\u00CB\u00CC\u00CD\u00CE\u00CF" + // 0xC8
            "\u00D0\u00D1\u00D2\u00D3\u00D4\u00D5\u00D6\u00D7" + // 0xD0
            "\u00D8\u00D9\u00DA\u00DB\u00DC\u00DD\u00DE\u00DF" + // 0xD8
            "\u00E0\u00E1\u00E2\u00E3\u00E4\u00E5\u00E6\u00E7" + // 0xE0
            "\u00E8\u00E9\u00EA\u00EB\u00EC\u00ED\u00EE\u00EF" + // 0xE8
            "\u00F0\u00F1\u00F2\u00F3\u00F4\u00F5\u00F6\u00F7" + // 0xF0
            "\u00F8\u00F9\u00FA\u00FB\u00FC\u00FD\u00FE" + @"\xFF"; // 0xF8

        Assert.Equal(expected, FalloutText.Decode(high));
    }

    /// <summary>
    ///     A message file with 0x85 and other high bytes, read as the table, the records, the Dialogue view and classic
    ///     text read it. The first entry is NCPROSTI.MSG 150's opening (Fallout 2), which the look of build 74 showed
    ///     broken over two lines. Near miss: the Latin-1 read gives U+0085 in its place, which this must not equal.
    /// </summary>
    [Fact]
    public void AMessageFileWithHighBytesReadsAsTheGameDrawsIt()
    {
        byte[] file =
        [
            .. "{150}{}{You see a"u8, 0x85, .. "lady of the evening.}\r\n"u8,
            .. "{151}{ np_151 }{"u8, 0x91, .. "Em"u8, 0x92, .. "s the fa"u8, 0xE7, .. "ade "u8, 0x96, .. " two "u8,
            0xBD, .. " ounce bags"u8, 0x97, .. "}"u8
        ];

        var entries = FalloutMessageFile.ReadEntries(file);

        Assert.Equal(
        [
            new FalloutMessageEntry(150, "", "You see a\u2026lady of the evening."),
            new FalloutMessageEntry(151, "np_151",
                "\u2018Em\u2019s the fa\u00E7ade \u2013 two \u00BD ounce bags\u2014")
        ], entries);
        Assert.Equal("You see a\u2026lady of the evening.", FalloutMessageFile.Parse(file, "NCPROSTI.MSG").Find(150));
        Assert.NotEqual("You see a\u0085lady of the evening.", entries[0].Text);
        Assert.DoesNotContain('\u0085', entries[0].Text);
    }

    /// <summary>
    ///     0x85 at either end of a text stays: it is not white space. Near miss: the Latin-1 read's .NET trim cut it
    ///     off ("", "Oh", "Uh"; 42 Fallout and 916 Fallout 2 texts lost it so, measure/g5). 0xA0 is not white space
    ///     either: its slot is empty, so it is written as its value.
    /// </summary>
    [Fact]
    public void AnEllipsisAtEitherEndOfATextStays()
    {
        byte[] file =
        [
            .. "{1}{}{"u8, 0x85, .. "}\r\n{2}{}{Oh"u8, 0x85, .. "}\r\n{3}{}{ "u8, 0x85, .. "Uh\r\n}{4}{}{a"u8, 0xA0,
            .. "}"u8
        ];

        var texts = FalloutMessageFile.ReadEntries(file).Select(static entry => entry.Text).ToList();

        Assert.Equal(["\u2026", "Oh\u2026", "\u2026Uh", @"a\xA0"], texts);
    }

    /// <summary>
    ///     A byte whose glyph is not settled is written as \x and its two upper-case hex digits: the ten empty slots
    ///     (0x80, 0x81, 0x8D to 0x90, 0x9D, 0x9E, 0xA0, 0xFF), the three drawn as another character (0x8A as 0x9A's s
    ///     with caron, 0xAD as 0x96's dash, 0xB8 as the comma), 0x7F and every control byte but TAB, CR and LF, which
    ///     stay as stored (TAB as the Latin-1 read kept it). Near miss: Windows-1252 gives S with caron, a soft hyphen
    ///     and a cedilla for three of them.
    /// </summary>
    [Fact]
    public void AByteWhoseGlyphIsNotSettledIsWrittenAsItsValue()
    {
        byte[] stored =
        [
            0x80, 0x81, 0x8A, 0x8D, 0x8E, 0x8F, 0x90, 0x9D, 0x9E, 0xA0, 0xAD, 0xB8, 0xFF, 0x7F, 0x00, 0x0B, 0x1B
        ];

        Assert.Equal(@"\x80\x81\x8A\x8D\x8E\x8F\x90\x9D\x9E\xA0\xAD\xB8\xFF\x7F\x00\x0B\x1B",
            FalloutText.Decode(stored));
        Assert.Equal("a\tb\r\nc", FalloutText.Decode("a\tb\r\nc"u8));
        Assert.Empty(FalloutText.Decode([]));
    }

    /// <summary>
    ///     No byte decodes to a C0 or C1 control character but TAB, CR and LF, and 115 of the 128 slots from 0x80 have
    ///     a character: FONT1.AAF draws 118 of them (measure/g2), three as another character. Near misses: Latin-1
    ///     (0x80 to 0x9F are C1 controls) and Windows-1252 as the app's game-text decode reads it (its five unassigned
    ///     bytes stay C1 controls).
    /// </summary>
    [Fact]
    public void NoByteDecodesToAControlCharacterButTabCrOrLf()
    {
        for (var value = 0; value < 256; value++)
        {
            var text = FalloutText.Decode([(byte)value]);

            Assert.DoesNotContain(text, static c => char.IsControl(c) && c is not '\t' and not '\r' and not '\n');
        }

        var drawn = Enumerable.Range(0x80, 128).Count(static value => FalloutText.CharacterOf((byte)value) is not null);
        Assert.Equal(115, drawn);
    }

    /// <summary>
    ///     A text an earlier read kept as Latin-1 decodes as its bytes do (a SCRIPTS.LST comment is read so), and a
    ///     character above U+00FF stays. Its pinned value is the control; the agreement with Decode over all 256 bytes
    ///     rests on Decode's own pins above.
    /// </summary>
    [Fact]
    public void ALatin1TextDecodesAsItsBytes()
    {
        var all = new byte[256];
        for (var value = 0; value < all.Length; value++)
        {
            all[value] = (byte)value;
        }

        Assert.Equal("a\u2026b\u2019\u4E00", FalloutText.DecodeLatin1("a\u0085b\u0092\u4E00"));
        Assert.Equal(FalloutText.Decode(all), FalloutText.DecodeLatin1(Encoding.Latin1.GetString(all)));
    }

    /// <summary>
    ///     A script's name table decodes its entries the same way: a string holding 0x85 and 0x92 (no shipped script
    ///     holds a byte from 0x80, measure/g7). Near miss: Latin-1's "Oh\u0085\u0092s".
    /// </summary>
    [Fact]
    public void AScriptsNameTableReadsAsTheFontDrawsIt()
    {
        // Size word 8; one entry of length 6: "Oh", 0x85, 0x92, "s", NUL; the terminator. Its text is at +6.
        byte[] table = [0, 0, 0, 8, 0, 6, (byte)'O', (byte)'h', 0x85, 0x92, (byte)'s', 0, 0xFF, 0xFF, 0xFF, 0xFF];

        Assert.True(FalloutScriptTable.TryRead(table, 0, false, out var read, out var error), error);
        Assert.Equal("Oh\u2026\u2019s", read.Find(6));
    }

    /// <summary>
    ///     A SCRIPTS.LST comment decodes so too, and so does the same line read back from a script's record
    ///     (FromLines); its stem and tag read as before. Near miss: Latin-1 with .NET's trim, "Killian\u0085 law\u0092s
    ///     man".
    /// </summary>
    [Fact]
    public void AScriptListCommentReadsAsTheFontDrawsIt()
    {
        byte[] list =
        [
            .. "Killian.int ; Killian"u8, 0x85, .. " law"u8, 0x92, .. "s man "u8, 0x85, .. " # local_vars=8\r\n"u8
        ];

        var entry = Assert.Single(FalloutScriptList.Parse(list).Entries);
        var again = Assert.Single(FalloutScriptList.FromLines([(0, entry.Text)]).Entries);

        Assert.Equal("Killian\u2026 law\u2019s man \u2026", entry.Comment);
        Assert.Equal(entry.Comment, again.Comment);
        Assert.Equal("Killian", entry.Stem);
        Assert.Equal(8, entry.LocalVariables);
    }
}
