using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspJournalFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Synthetic checks of the Oblivion PSP journal reader (<see cref="OblivionPspJournalReader" />) and of the member's
///     search in a pack (<see cref="OblivionPspJournalSource" />), on texts of <see cref="OblivionPspJournalFixtures" />.
///     Every fold below is worked by hand (h = h x 33 + byte from 0, the low 31 bits): AB 65 x 33 + 66 = 2,211 = 0x8A3; ab
///     97 x 33 + 98 = 3,299 = 0xCE3; ZZ 90 x 33 + 90 = 3,060 = 0xBF4; d1 100 x 33 + 49 = 3,349 = 0xD15; d2 3,350 = 0xD16.
///     Every refusal is asserted as its whole sentence.
/// </summary>
public sealed class OblivionPspJournalReaderTests : IDisposable
{
    private const string NotAllowedNodes = "; a measured journal member holds elements and white space only.";

    private static readonly int[] BothEntries = [0, 1];

    private static readonly byte[] Filler = [1, 2, 3];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-journal-{Guid.NewGuid():N}");

    public OblivionPspJournalReaderTests()
    {
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
            // Temp cleanup only.
        }
    }

    /// <summary>
    ///     J1: every stored value, line and fold of both entries, and the length. Catches a value read from the wrong child
    ///     (TYPE and STYLE share their attribute name), a line from another node, and an upper-casing fold.
    /// </summary>
    [Fact]
    public void ReadsEveryStoredValue()
    {
        var journal = Read(Sample);

        Assert.Equal(SampleBytes, journal.Bytes);
        Assert.Equal(2, journal.Entries.Count);
        var first = journal.Entries[0];
        Assert.Equal((0, 2, "AB", "d1", "ICON_X", "s1", "t1", 0x8A3u, 0xD15u),
            (first.Index, first.Line, first.ItemName, first.ItemDescription, first.IconTexture, first.Style, first.Type,
                first.NameFold, first.DescriptionFold));
        var second = journal.Entries[1];
        Assert.Equal((1, 9, "ZZ", "d2", string.Empty, "s2", "t2", 0xBF4u, 0xD16u),
            (second.Index, second.Line, second.ItemName, second.ItemDescription, second.IconTexture, second.Style,
                second.Type, second.NameFold, second.DescriptionFold));
    }

    /// <summary>
    ///     J2: the fields in another order than the measured one are refused, for a swap of the last two and for the whole
    ///     order reversed. Catches a reader that takes the values by name in any order (the program's parser is not read
    ///     for it).
    /// </summary>
    [Fact]
    public void AnotherFieldOrder_IsRefused()
    {
        const string Expected =
            "journaldata.xml: entry 0 (line 2) holds its fields in another order than ITEMNAME, ITEMDESC, ICONTEX, TYPE, STYLE; the member is not read.";
        var swapped = SampleWith("<TYPE type=\"t1\"/>\n<STYLE type=\"s1\"/>\n", "<STYLE type=\"s1\"/>\n<TYPE type=\"t1\"/>\n");
        var reversed = Document(
            "<JOURNALITEM>\n<STYLE type=\"s1\"/>\n<TYPE type=\"t1\"/>\n<ICONTEX texture=\"I\"/>\n<ITEMDESC string=\"d1\"/>\n<ITEMNAME name=\"AB\"/>\n</JOURNALITEM>\n");

        Assert.Equal(Expected, Refusal(swapped));
        Assert.Equal(Expected, Refusal(reversed));
    }

    /// <summary>J3: two entries of one name are both kept, in stored order. Catches a dictionary that keeps one of them.</summary>
    [Fact]
    public void RepeatedName_KeepsBoth()
    {
        var journal = Read(SampleWith("<ITEMNAME name=\"ZZ\"/>", "<ITEMNAME name=\"AB\"/>"));

        Assert.Equal(BothEntries, journal.IndexesWithNameFold(0x8A3));
        Assert.Empty(journal.IndexesWithNameFold(0xBF4));
    }

    /// <summary>J4: the fold keeps case: "ab" folds to 0xCE3 and is not found under "AB"'s 0x8A3. Catches an upper-casing fold.</summary>
    [Fact]
    public void Fold_KeepsCase()
    {
        var journal = Read(SampleWith("<ITEMNAME name=\"AB\"/>", "<ITEMNAME name=\"ab\"/>"));

        Assert.Equal(0xCE3u, journal.Entries[0].NameFold);
        Assert.Empty(journal.IndexesWithNameFold(0x8A3));
    }

    /// <summary>J5: an empty ITEMDESC and an empty ICONTEX are read; the empty description folds to 0. Catches a refusal of an empty value.</summary>
    [Fact]
    public void EmptyIconAndDescription_AreRead()
    {
        var journal = Read(SampleWith("<ITEMDESC string=\"d1\"/>", "<ITEMDESC string=\"\"/>"));

        Assert.Equal((string.Empty, 0u), (journal.Entries[0].ItemDescription, journal.Entries[0].DescriptionFold));
        Assert.Equal(string.Empty, journal.Entries[1].IconTexture);
    }

    /// <summary>J6: a value of 31 characters is read, one of 32 refused. Catches an unbounded value and an off-by-one bound.</summary>
    [Fact]
    public void ValueLength_31Read_32Refused()
    {
        var read = Read(SampleWith("<ITEMNAME name=\"AB\"/>", "<ITEMNAME name=\"" + new string('A', 31) + "\"/>"));

        Assert.Equal(31, read.Entries[0].ItemName.Length);
        Assert.Equal("Line 3: the ITEMNAME of entry 0 has 32 characters; the reader takes at most 31.",
            Refusal(SampleWith("<ITEMNAME name=\"AB\"/>", "<ITEMNAME name=\"" + new string('A', 32) + "\"/>")));
    }

    /// <summary>J7: the entry bound refuses at the first entry past it and reads at it. Catches an unbounded list.</summary>
    [Fact]
    public void EntryBound()
    {
        var bytes = Bytes(Sample);

        var refused = OblivionPspJournalReader.TryRead(bytes, OblivionPspJournalLayout.MaximumMemberBytes, 1, out var error);
        var read = OblivionPspJournalReader.TryRead(bytes, OblivionPspJournalLayout.MaximumMemberBytes, 2, out var none);

        Assert.Null(refused);
        Assert.Equal("The member holds more than 1 entry; the journal reader reads at most 1.", error);
        Assert.Null(none);
        Assert.Equal(2, Assert.IsType<OblivionPspJournal>(read).Entries.Count);
    }

    /// <summary>J8: the size bound refuses one byte under the length and reads at it. Catches a size taken from the text.</summary>
    [Fact]
    public void SizeBound()
    {
        var bytes = Bytes(Sample);

        var refused = OblivionPspJournalReader.TryRead(bytes, SampleBytes - 1, OblivionPspJournalLayout.MaximumEntries,
            out var error);
        var read = OblivionPspJournalReader.TryRead(bytes, SampleBytes, OblivionPspJournalLayout.MaximumEntries, out var none);

        Assert.Null(refused);
        Assert.Equal("The member is 302 bytes; the journal reader reads at most 301.", error);
        Assert.Null(none);
        Assert.NotNull(read);
    }

    /// <summary>
    ///     J9: CR LF line breaks, tabs and blank lines between tags (the retail member holds CR LF and tabs) are skipped;
    ///     the values stand and each line doubles (line n becomes 2n - 1). Catches a reader that refuses white space or
    ///     counts CR LF as two lines.
    /// </summary>
    [Fact]
    public void WhiteSpaceBetweenTags_IsSkipped()
    {
        var journal = Read(Sample.Replace("\n", "\r\n\t\r\n", StringComparison.Ordinal));

        Assert.Equal((3, "AB", "d1", "ICON_X", "s1", "t1"),
            (journal.Entries[0].Line, journal.Entries[0].ItemName, journal.Entries[0].ItemDescription,
                journal.Entries[0].IconTexture, journal.Entries[0].Style, journal.Entries[0].Type));
        Assert.Equal((17, "ZZ"), (journal.Entries[1].Line, journal.Entries[1].ItemName));
    }

    /// <summary>R2: no bytes.</summary>
    [Fact]
    public void Empty_IsRefused()
    {
        Assert.Equal("The member is empty.", Refusal([]));
    }

    /// <summary>R3: a byte of 0x80 or more at its offset ('1' of "d1": line 4 starts at 14 + 14 + 22 = 50, the value at +18).</summary>
    [Fact]
    public void NonAscii_IsRefused()
    {
        var bytes = Bytes(Sample);
        bytes[69] = 0xE9;

        Assert.Equal(
            "The byte 0xE9 at offset 69 is not ASCII; every measured journal member is ASCII, and how the game hashes other bytes is not read.",
            Refusal(bytes));
    }

    /// <summary>R4: a control byte, appended after the last byte (offset 302).</summary>
    [Fact]
    public void ControlByte_IsRefused()
    {
        byte[] bytes = [.. Bytes(Sample), 0x00];

        Assert.Equal(
            "The byte 0x00 at offset 302 is a control byte; a journal member holds printable ASCII, tabs and line breaks only.",
            Refusal(bytes));
    }

    /// <summary>R5: any '&amp;' is refused before parsing (an entity in "d1"). Catches a reader that decodes entities.</summary>
    [Fact]
    public void Ampersand_IsRefused()
    {
        Assert.Equal(
            "The member holds '&' at offset 69; no measured journal member holds an entity or character reference, and what the game's parser does with one is not read.",
            Refusal(SampleWith("\"d1\"", "\"d&amp;1\"")));
    }

    /// <summary>
    ///     R6: a mismatched end tag on line 8 refuses with the parser's position; the column is the parser's own and is not
    ///     pinned here (the parser's message is not used: it is localized).
    /// </summary>
    [Fact]
    public void NotWellFormed_IsRefused()
    {
        var error = Refusal(SampleWith("</JOURNALITEM>", "</JOURNALITEX>"));

        Assert.StartsWith("The member is not well-formed XML (line 8, position ", error, StringComparison.Ordinal);
        Assert.EndsWith(").", error, StringComparison.Ordinal);
    }

    /// <summary>R7: a comment, a processing instruction, a CDATA section, text and an XML declaration are each refused with their line.</summary>
    [Fact]
    public void OtherNodes_AreRefused()
    {
        Assert.Equal("Line 2: a comment node" + NotAllowedNodes,
            Refusal(SampleWith("<JOURNALDATA>\n", "<JOURNALDATA>\n<!-- x -->\n")));
        Assert.Equal("Line 1: a processing instruction node" + NotAllowedNodes,
            Refusal("<?pi x?>\n" + Sample));
        Assert.Equal("Line 6: a CDATA section node" + NotAllowedNodes,
            Refusal(SampleWith("<TYPE type=\"t1\"/>\n", "<![CDATA[x]]>\n<TYPE type=\"t1\"/>\n")));
        Assert.Equal("Line 8: a text node" + NotAllowedNodes,
            Refusal(SampleWith("</JOURNALITEM>\n", "</JOURNALITEM>x\n")));
        Assert.Equal("Line 1: an XML declaration node" + NotAllowedNodes,
            Refusal("<?xml version=\"1.0\"?>\n" + Sample));
    }

    /// <summary>
    ///     R6 for a document type declaration: document type definitions are prohibited, so the parser throws at it and
    ///     the refusal is the not-well-formed sentence with the parser's reported position (zero when unavailable).
    ///     The only control that catches a reader with
    ///     document type definitions ignored instead of prohibited (it would read the entries).
    /// </summary>
    [Fact]
    public void DocumentType_IsRefused()
    {
        Assert.Matches(@"\AThe member is not well-formed XML \(line [0-9]+, position [0-9]+\)\.\z",
            Refusal("<!DOCTYPE JOURNALDATA>\n" + Sample));
    }

    /// <summary>
    ///     White space around '=' is read: 14 of the 475 retail attributes hold it
    ///     (<c>TestOutput/mobile-20261111/PSP-ITEMS/measure/out-i4/i4-2007-4-27.txt</c> line 190). Catches a reader that
    ///     refuses the retail member.
    /// </summary>
    [Fact]
    public void WhiteSpaceAroundEquals_IsRead()
    {
        var journal = Read(SampleWith("<ITEMNAME name=\"AB\"/>", "<ITEMNAME name = \"AB\"/>"));

        Assert.Equal("AB", journal.Entries[0].ItemName);
    }

    /// <summary>R8, R9: another root; root attributes (one, singular).</summary>
    [Fact]
    public void Root_IsTheMeasuredOne()
    {
        var other = Sample.Replace("JOURNALDATA>", "JOURNAL>", StringComparison.Ordinal);

        Assert.Equal("The root element is <JOURNAL>; a journal member's root is <JOURNALDATA>.", Refusal(other));
        Assert.Equal("<JOURNALDATA> holds 1 attribute; the measured one holds none.",
            Refusal(SampleWith("<JOURNALDATA>", "<JOURNALDATA v=\"1\">")));
    }

    /// <summary>R10, R11, R12: another element under the root; entry attributes; an empty entry.</summary>
    [Fact]
    public void Entries_AreTheMeasuredOnes()
    {
        Assert.Equal("Line 2: <OTHER> inside <JOURNALDATA>, which holds only <JOURNALITEM> elements.",
            Refusal(SampleWith("<JOURNALDATA>\n", "<JOURNALDATA>\n<OTHER/>\n")));
        Assert.Equal("Line 2: <JOURNALITEM> holds 1 attribute; every measured entry holds none.",
            Refusal(SampleWith("<JOURNALITEM>", "<JOURNALITEM v=\"1\">")));
        Assert.Equal("Line 2: entry 0 is an empty <JOURNALITEM/>; every measured entry holds its five fields.",
            Refusal(SampleWith("<JOURNALDATA>\n", "<JOURNALDATA>\n<JOURNALITEM/>\n")));
    }

    /// <summary>R13, R14, R15: another child; a child twice; a child missing (TYPE dropped: the order still rises, so the end of the entry refuses).</summary>
    [Fact]
    public void Fields_AreTheFiveOnce()
    {
        Assert.Equal(
            "Line 4: entry 0 holds <NOTE>; an entry holds ITEMNAME, ITEMDESC, ICONTEX, TYPE and STYLE only.",
            Refusal(SampleWith("<ITEMNAME name=\"AB\"/>\n", "<ITEMNAME name=\"AB\"/>\n<NOTE name=\"x\"/>\n")));
        Assert.Equal("Line 8: entry 0 holds <STYLE> twice.",
            Refusal(SampleWith("<STYLE type=\"s1\"/>\n", "<STYLE type=\"s1\"/>\n<STYLE type=\"s1\"/>\n")));
        Assert.Equal("Entry 0 (line 2) has no <TYPE>.", Refusal(SampleWith("<TYPE type=\"t1\"/>\n", string.Empty)));
    }

    /// <summary>R16, R17a and the attribute-name refusal: content or an end tag; two attributes; another attribute name.</summary>
    [Fact]
    public void FieldAttributes_AreTheMeasuredOne()
    {
        Assert.Equal(
            "Line 7: <STYLE> of entry 0 is not an empty element; every measured field is an empty element whose value is its type attribute.",
            Refusal(SampleWith("<STYLE type=\"s1\"/>", "<STYLE type=\"s1\">x</STYLE>")));
        Assert.Equal("Line 7: <STYLE> of entry 0 holds 2 attributes; every measured field holds exactly one, type.",
            Refusal(SampleWith("<STYLE type=\"s1\"/>", "<STYLE type=\"s1\" b=\"y\"/>")));
        Assert.Equal(
            "journaldata.xml: STYLE of entry 0 (line 7) holds the attribute b, not type; the member is not read.",
            Refusal(SampleWith("<STYLE type=\"s1\"/>", "<STYLE b=\"s1\"/>")));
        Assert.Equal(
            "journaldata.xml: ITEMDESC of entry 0 (line 4) holds the attribute name, not string; the member is not read.",
            Refusal(SampleWith("<ITEMDESC string=\"d1\"/>", "<ITEMDESC name=\"d1\"/>")));
    }

    /// <summary>R19: a trailing space and a hyphen. Catches a trimming reader and a wider character set.</summary>
    [Fact]
    public void ValueCharacters_AreLettersDigitsAndUnderscore()
    {
        Assert.Equal("Line 3: the ITEMNAME of entry 0 holds ' '; a measured value holds letters, digits and '_' only.",
            Refusal(SampleWith("\"AB\"", "\"AB \"")));
        Assert.Equal("Line 3: the ITEMNAME of entry 0 holds '-'; a measured value holds letters, digits and '_' only.",
            Refusal(SampleWith("\"AB\"", "\"A-B\"")));
    }

    /// <summary>R21, R22: a root with no entry (written open and closed, and empty); an empty ITEMNAME.</summary>
    [Fact]
    public void NoEntryAndEmptyName_AreRefused()
    {
        const string NoEntry = "<JOURNALDATA> holds no <JOURNALITEM>; the measured member holds 95.";

        Assert.Equal(NoEntry, Refusal("<JOURNALDATA></JOURNALDATA>"));
        Assert.Equal(NoEntry, Refusal("<JOURNALDATA/>"));
        Assert.Equal("Entry 0 (line 2) has an empty ITEMNAME; every measured entry names one.",
            Refusal(SampleWith("\"AB\"", "\"\"")));
    }

    /// <summary>L: a pack without the member gives no load; a name that differs only in case is not the member.</summary>
    [Fact]
    public void Load_NoMember_IsNone()
    {
        using var plain = Pack(("Other", Bytes(Sample)));
        using var cased = Pack(("Journaldata.xml", Bytes(Sample)));

        Assert.Same(OblivionPspJournalLoad.None, OblivionPspJournalSource.Load(plain, TestContext.Current.CancellationToken));
        Assert.Same(OblivionPspJournalLoad.None, OblivionPspJournalSource.Load(cased, TestContext.Current.CancellationToken));
    }

    /// <summary>L: one member is read with its record's own size (the pack aligns payloads to 32 bytes).</summary>
    [Fact]
    public void Load_OneMember_IsRead()
    {
        using var pack = Pack(("Other", Filler), ("journaldata.xml", Bytes(Sample)));

        var load = OblivionPspJournalSource.Load(pack, TestContext.Current.CancellationToken);

        Assert.Equal(1, Assert.Single(load.Members).Index);
        Assert.Null(load.Refusal);
        var journal = Assert.IsType<OblivionPspJournal>(load.Journal);
        Assert.Equal((SampleBytes, 2), (journal.Bytes, journal.Entries.Count));
    }

    /// <summary>L: two members of the name: neither is read, and the sentence names both.</summary>
    [Fact]
    public void Load_TwoMembers_ReadsNone()
    {
        using var pack = Pack(("journaldata.xml", Bytes(Sample)), ("Other", Filler), ("journaldata.xml", Bytes(Sample)));

        var load = OblivionPspJournalSource.Load(pack, TestContext.Current.CancellationToken);

        Assert.Equal(2, load.Members.Count);
        Assert.Null(load.Journal);
        Assert.Equal(
            "The pack holds 2 members named journaldata.xml (members 0 and 2); which one the game opens is not read, so none is read.",
            load.Refusal);
    }

    /// <summary>L: a member over the bound is refused on its record's size.</summary>
    [Fact]
    public void Load_OverTheBound_IsRefused()
    {
        using var pack = Pack(("journaldata.xml", Bytes(Sample)));

        var load = OblivionPspJournalSource.Load(pack, SampleBytes - 1, TestContext.Current.CancellationToken);

        Assert.Null(load.Journal);
        Assert.Equal("The member is 302 bytes; the journal reader reads at most 301.", load.Refusal);
    }

    // ----- Helpers -----

    private static OblivionPspJournal Read(string text)
    {
        var journal = OblivionPspJournalReader.TryRead(Bytes(text), out var error);
        Assert.Null(error);
        return Assert.IsType<OblivionPspJournal>(journal);
    }

    private static string Refusal(string text)
    {
        return Refusal(Bytes(text));
    }

    private static string Refusal(byte[] bytes)
    {
        var journal = OblivionPspJournalReader.TryRead(bytes, out var error);
        Assert.Null(journal);
        return Assert.IsType<string>(error);
    }

    /// <summary>A tagged pack of the entries, written to a file of this test and opened.</summary>
    private OblivionPspPackSource Pack(params (string Name, byte[] Data)[] entries)
    {
        var path = Path.Combine(_root, $"{Guid.NewGuid():N}.ARC");
        File.WriteAllBytes(path, OblivionPspFixtures.Pack(entries));
        return OblivionPspPackSource.OpenFile(path);
    }
}
