using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using BethesdaMultitool.Tests.Core.Modeling.Scene.BrotherhoodOfSteel;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The Oblivion PSP string records (<c>OPST</c>): one per key of the pack's read string database, after the pack
///     entry records (<c>OPAK</c>), named where exactly one stored name hashes to the key; and the pack entry records
///     that carry the string their EditorID names. Every pack, tree and image is written by this class; nothing reads
///     game data. A key with a name is that name's fold as measured on the retail builds (each cited where it is used:
///     TestOutput/mobile-20261111/PSP-SDB/measure/NOTES.md, s1-s5.txt, j1-j3.txt).
/// </summary>
public sealed class OblivionPspStringRecordsTests : IDisposable
{
    private const string UsMember = "English__United_States_.sdb";

    /// <summary>A payload holding the name <c>Hub2_Malif_s1</c> as a maximal run of name characters.</summary>
    private static readonly byte[] HubName = "\0Hub2_Malif_s1\0"u8.ToArray();

    /// <summary>A payload holding the name <c>Rhalta_2</c>.</summary>
    private static readonly byte[] RhaltaName = "\0Rhalta_2\0"u8.ToArray();

    /// <summary>A payload holding the June 2006 name <c>net_waiting</c>.</summary>
    private static readonly byte[] NetWaitingName = "\0net_waiting\0"u8.ToArray();

    /// <summary>A payload holding no run of name characters at all.</summary>
    private static readonly byte[] Opaque = [1, 2, 3, 4];

    /// <summary>A boot file: the four bytes an ELF starts with, and no name.</summary>
    private static readonly byte[] Elf = [0x7F, 0x45, 0x4C, 0x46];

    /// <summary>A boot file that holds the name <c>Hub2_Malif_s1</c>.</summary>
    private static readonly byte[] ElfWithHubName = [0x7F, 0x45, 0x4C, 0x46, .. HubName];

    private static readonly string[] EntriesThenStrings =
    [
        OblivionPspRecordSource.PackEntryRecordType,
        OblivionPspRecordSource.PackEntryRecordType,
        OblivionPspRecordSource.StringRecordType,
        OblivionPspRecordSource.StringRecordType
    ];

    private static readonly string[] EntriesOnly =
    [
        OblivionPspRecordSource.PackEntryRecordType,
        OblivionPspRecordSource.PackEntryRecordType
    ];

    private static readonly string[] NamedFields =
        ["Key", "IdName", "IdNameStatus", "Text", "Length", "Offset", "KeysAtOffset", "File"];

    private static readonly string[] UnnamedFields =
        ["Key", "IdNameStatus", "Text", "TextEscaped", "Length", "Offset", "KeysAtOffset", "File"];

    private static readonly string[] NotTakenFields =
        ["Key", "IdName", "IdNameStatus", "EditorIdNote", "Text", "Length", "Offset", "KeysAtOffset", "File"];

    private static readonly string[] SeveralFields =
        ["Key", "IdNameStatus", "IdNameCandidates", "Text", "Length", "Offset", "KeysAtOffset", "File"];

    private static readonly (string Category, string Type, int Count)[] ExpectedStats =
    [
        ("Other", OblivionPspRecordSource.StringRecordType, 3),
        ("Other", OblivionPspRecordSource.PackEntryRecordType, 2)
    ];

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"bmt-psp-strings-{Guid.NewGuid():N}");

    public OblivionPspStringRecordsTests()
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
    ///     A tree with a boot file: the two entry records, then one string record per key in table order. 0x01E0D3BC is
    ///     the fold of <c>Hub2_Malif_s1</c> (NOTES.md line 95, 2007-4-27), stored in a payload; 0x7FE7DA64 holds one 0x0D
    ///     unit and no name hashes to it. Catches: a FormID other than domain 0x70 with the key's low 24 bits (0x70E0D3BC,
    ///     0x70E7DA64); string records before the entry records or in another order; an EditorID that ignores the stored
    ///     name; the key stored as a number (a view prints such a uint as a FormID); a FULL name of "" for a text that folds
    ///     to nothing; Length or Offset in bytes (16 and 18, not 8 and 9); fields in another order; the string member's
    ///     record without its Strings field, or the other entry with one. TextEscaped: the 0x0D text carries it, written
    ///     out here by the reader's rule (a backslash and r), and the plain text does not; catches the field on every
    ///     record ("line one" would have it), the field never ("\r" would lack it), and Text itself escaped (Text would
    ///     not be the one 0x0D unit).
    /// </summary>
    [Fact]
    public void ATree_GivesTheEntryRecords_ThenOneStringRecordPerKey()
    {
        var root = Write("tree", Files(Pack(("Talk", HubName), (UsMember, Sdb((0x01E0D3BC, "line one"), (0x7FE7DA64, "\r")))), Elf));

        var records = Records(root);

        Assert.Equal(EntriesThenStrings, records.Select(static record => record.RecordType));
        var named = records[2];
        Assert.Equal(0x70E0D3BCu, named.FormId);
        Assert.Equal("Hub2_Malif_s1", named.EditorId);
        Assert.Equal("line one", named.FullName);
        Assert.Equal(NamedFields, named.Fields.Keys);
        AssertField(named, "Key", "0x01E0D3BC");
        AssertField(named, "IdName", "Hub2_Malif_s1");
        AssertField(named, "IdNameStatus", "one stored name hashes to this key; found in the pack");
        AssertField(named, "Text", "line one");
        AssertField(named, "Length", 8);
        AssertField(named, "Offset", 0);
        AssertField(named, "KeysAtOffset", 1);
        AssertField(named, "File", UsMember);

        var unnamed = records[3];
        Assert.Equal(0x70E7DA64u, unnamed.FormId);
        Assert.Equal("Sdb_7FE7DA64", unnamed.EditorId);
        Assert.Null(unnamed.FullName);
        Assert.Equal(UnnamedFields, unnamed.Fields.Keys);
        AssertField(unnamed, "Key", "0x7FE7DA64");
        AssertField(unnamed, "IdNameStatus",
            "no stored name of 5 to 64 characters in the pack or the boot file (EBOOT.BIN) hashes to this key");
        AssertField(unnamed, "Text", "\r");
        AssertField(unnamed, "TextEscaped", "\\r");
        AssertField(unnamed, "Length", 1);
        AssertField(unnamed, "Offset", 9);

        Assert.False(records[0].Fields.ContainsKey("Strings"));
        Assert.StartsWith("read: 2 keys", (string?)records[1].Fields["Strings"], StringComparison.Ordinal);
        Assert.DoesNotContain(records, static record => record.Fields.ContainsKey("StringKey"));
    }

    /// <summary>
    ///     The name of key 0x5CE6DEED, <c>Rhalta_2</c> (s1-s5.txt line 40: the 2007-1-31 zone of that name and its text
    ///     "Rhalta Zone 2"), is stored only in the pack's name table, as the entry <c>Rhalta_2</c>'s own name: the string
    ///     keeps the key EditorID, holds the name in IdName and says why, and the entry carries the string. Catches: a scan
    ///     of the members only (no name, no IdName); the name taken as the EditorID (two records would answer
    ///     <c>show Rhalta_2</c>, and <c>show</c> takes the entry); no EditorIdNote; the entry without StringKey or
    ///     StringText.
    /// </summary>
    [Fact]
    public void ANameThatIsAnEntrysEditorId_IsNotTaken_AndTheEntryCarriesTheString()
    {
        var root = Write("tree", Files(Pack(("Rhalta_2", Opaque), (UsMember, Sdb((0x5CE6DEED, "Rhalta Zone 2")))), Elf));

        var records = Records(root);

        var text = Assert.Single(Strings(records));
        Assert.Equal("Sdb_5CE6DEED", text.EditorId);
        Assert.Equal(NotTakenFields, text.Fields.Keys);
        AssertField(text, "IdName", "Rhalta_2");
        AssertField(text, "EditorIdNote", "the pack entry 'Rhalta_2' has this EditorID");
        var entry = Assert.Single(records, static record => record.EditorId == "Rhalta_2");
        Assert.Equal(OblivionPspRecordSource.PackEntryRecordType, entry.RecordType);
        AssertField(entry, "StringKey", "0x5CE6DEED");
        AssertField(entry, "StringText", "Rhalta Zone 2");
        Assert.False(entry.Fields.ContainsKey("StringTextEscaped"));
    }

    /// <summary>
    ///     The entry is spelled <c>rhalta_2</c> (as 2007-1-11 spells <c>rhalta_7</c>, s1-s5.txt line 21) and the name
    ///     <c>Rhalta_2</c> lies in a payload: the two still meet, ignoring case. Catches: a case-sensitive comparison
    ///     (then <c>show rhalta_2</c> finds the entry first and the string by name never), in the EditorID rule or in the
    ///     entry's StringKey. The text ends with 0x0D (as 17 texts of 2007-4-27 do): the entry carries StringText as
    ///     stored and StringTextEscaped (a backslash and r at the end); the test above, a plain text, carries no
    ///     StringTextEscaped. Catches: StringTextEscaped never, StringText escaped.
    /// </summary>
    [Fact]
    public void ANameInAnotherCase_StillMeetsTheEntry()
    {
        var root = Write("tree",
            Files(Pack(("rhalta_2", RhaltaName), (UsMember, Sdb((0x5CE6DEED, "Rhalta Zone 2\r")))), Elf));

        var records = Records(root);

        var text = Assert.Single(Strings(records));
        Assert.Equal("Sdb_5CE6DEED", text.EditorId);
        AssertField(text, "IdName", "Rhalta_2");
        AssertField(text, "EditorIdNote", "the pack entry 'rhalta_2' has this EditorID");
        var entry = Assert.Single(records, static record => record.EditorId == "rhalta_2");
        AssertField(entry, "StringKey", "0x5CE6DEED");
        AssertField(entry, "StringText", "Rhalta Zone 2\r");
        AssertField(entry, "StringTextEscaped", "Rhalta Zone 2\\r");
    }

    /// <summary>
    ///     The control of the two tests above: the entry is <c>Rhalta_3</c>, one character off, and the name lies in its
    ///     payload. The string takes its name and the entry carries nothing. Catches: a match by prefix or by distance, a
    ///     note written whenever the name is found in the pack, a StringKey on any entry that holds the name.
    /// </summary>
    [Fact]
    public void ANameOneCharacterOffTheEntrys_IsTaken_AndTheEntryCarriesNoString()
    {
        var root = Write("tree", Files(Pack(("Rhalta_3", RhaltaName), (UsMember, Sdb((0x5CE6DEED, "Rhalta Zone 2")))), Elf));

        var records = Records(root);

        var text = Assert.Single(Strings(records));
        Assert.Equal("Rhalta_2", text.EditorId);
        Assert.Equal(NamedFields, text.Fields.Keys);
        var entry = Assert.Single(records, static record => record.EditorId == "Rhalta_3");
        Assert.False(entry.Fields.ContainsKey("StringKey"));
        Assert.False(entry.Fields.ContainsKey("StringText"));
    }

    /// <summary>
    ///     <c>Hub2_Malif_s1</c> and <c>hub2_malif_s1</c> are two names of two keys that <c>show</c> cannot tell apart, and
    ///     <c>Sdb_hello</c> has the form of a key EditorID. The key first in table order takes its name; the other keeps
    ///     its key EditorID and names the first; the third keeps its key EditorID. The keys are computed by the reader's
    ///     fold, pinned by its own tests; 0x01E0D3BC is checked against NOTES.md line 95. Catches: a case-sensitive
    ///     uniqueness check (both names taken), the later key winning, a name starting <c>Sdb_</c> taken.
    /// </summary>
    [Fact]
    public void NamesEqualIgnoringCase_GoToTheFirstKey_AndAKeyShapedNameIsNotTaken()
    {
        var upper = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "Hub2_Malif_s1");
        var lower = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "hub2_malif_s1");
        var shaped = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "Sdb_hello");
        Assert.Equal(0x01E0D3BCu, upper);
        var first = Math.Min(upper, lower);
        var second = Math.Max(upper, lower);
        var firstName = first == upper ? "Hub2_Malif_s1" : "hub2_malif_s1";
        var secondName = first == upper ? "hub2_malif_s1" : "Hub2_Malif_s1";
        var rows = new[] { (first, "one"), (second, "two"), (shaped, "three") }.OrderBy(static row => row.Item1).ToArray();
        var payload = "\0Hub2_Malif_s1\0hub2_malif_s1\0Sdb_hello\0"u8.ToArray();
        var root = Write("tree", Files(Pack(("Talk", payload), (UsMember, Sdb(rows))), Elf));

        var texts = Strings(Records(root));

        Assert.Equal(3, texts.Count);
        var taken = Assert.Single(texts, record => record.FormId == (0x70000000u | (first & 0xFFFFFFu)));
        Assert.Equal(firstName, taken.EditorId);
        Assert.False(taken.Fields.ContainsKey("EditorIdNote"));
        var later = Assert.Single(texts, record => record.FormId == (0x70000000u | (second & 0xFFFFFFu)));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"Sdb_{second:X8}"), later.EditorId);
        AssertField(later, "IdName", secondName);
        AssertField(later, "EditorIdNote",
            string.Create(CultureInfo.InvariantCulture, $"the string 0x{first:X8} has this EditorID, ignoring case"));
        var keyShaped = Assert.Single(texts, record => record.FormId == (0x70000000u | (shaped & 0xFFFFFFu)));
        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"Sdb_{shaped:X8}"), keyShaped.EditorId);
        AssertField(keyShaped, "IdName", "Sdb_hello");
        AssertField(keyShaped, "EditorIdNote", "the name has the form of a key EditorID");
    }

    /// <summary>
    ///     Two keys with equal low 24 bits (0x01000001 and 0x02000001) would share a FormID: no string record is made, the
    ///     entry records stay, and the read member's Strings says which keys; the control (0x02000002) makes both. Catches:
    ///     a Populate that throws (the whole install, entry records included, would be lost), one that emits the first key
    ///     only, one that renumbers, a status that still says the keys are the records.
    /// </summary>
    /// <param name="second">The second key.</param>
    /// <param name="strings">The string records expected.</param>
    [Theory]
    [InlineData(0x02000001u, 0)]
    [InlineData(0x02000002u, 2)]
    public void KeysSharingTheirLow24Bits_MakeNoStringRecord_AndTheEntriesStay(uint second, int strings)
    {
        var root = Write("tree", Files(Pack(("Talk", Opaque), (UsMember, Sdb((0x01000001, "a"), (second, "b")))), Elf));

        var records = Records(root);

        Assert.Equal(2, records.Count(static record => record.RecordType == OblivionPspRecordSource.PackEntryRecordType));
        var texts = Strings(records);
        Assert.Equal(strings, texts.Count);
        var status = (string?)records[1].Fields["Strings"];
        if (strings == 0)
        {
            Assert.Equal(EntriesOnly, records.Select(static record => record.RecordType));
            Assert.EndsWith(
                "; not shown as records: keys 0x01000001 and 0x02000001 share the record index 0x000001", status,
                StringComparison.Ordinal);
            Assert.DoesNotContain("the OPST records", status, StringComparison.Ordinal);
        }
        else
        {
            Assert.Equal(0x70000001u, texts[0].FormId);
            Assert.Equal(0x70000002u, texts[1].FormId);
            Assert.DoesNotContain("not shown as records", status, StringComparison.Ordinal);
            Assert.EndsWith("; the OPST records", status, StringComparison.Ordinal);
        }
    }

    /// <summary>
    ///     The June 2006 form: one <c>String.db</c>, keys in stored order (a descent), full 32-bit keys, and the XOR fold:
    ///     <c>net_waiting</c> is 0x09B4BFEB (j1-j3.txt line 9, J2n), "MAIN MENU" is 0xF3A72074 (the fold of
    ///     <c>main_title</c>, which this pack does not store). Catches: keys masked to 31 bits (Key "0x73A72074"); records
    ///     sorted by key (0x09B4BFEB first); the later builds' fold used for this member (net_waiting unnamed).
    /// </summary>
    [Fact]
    public void TheJune2006Form_KeepsStoredOrder_FullKeys_AndItsOwnFold()
    {
        var root = Write("tree",
            Files(Pack(("Hud", NetWaitingName), ("String.db", Sdb((0xF3A72074, "MAIN MENU"), (0x09B4BFEB, "WAITING")))), Elf));

        var texts = Strings(Records(root));

        Assert.Equal(2, texts.Count);
        Assert.Equal(0x70A72074u, texts[0].FormId);
        AssertField(texts[0], "Key", "0xF3A72074");
        Assert.Equal("Sdb_F3A72074", texts[0].EditorId);
        AssertField(texts[0], "File", "String.db");
        Assert.Equal(0x70B4BFEBu, texts[1].FormId);
        AssertField(texts[1], "Key", "0x09B4BFEB");
        Assert.Equal("net_waiting", texts[1].EditorId);
        Assert.Equal("WAITING", texts[1].FullName);
    }

    /// <summary>
    ///     The tree of the first test with its name moved into the boot file, and the same files as a UMD image: the image
    ///     gives the tree's records field for field, the string records included, and both name the key from the boot file.
    ///     Catches: an image route that reads no boot file (Sdb_01E0D3BC from the image), a tree route that reads none, or
    ///     a status that names the place wrongly.
    /// </summary>
    [Fact]
    public void AnImage_GivesTheTreesStringRecords_NamedFromItsBootFile()
    {
        var files = Files(Pack(("Talk", Opaque), (UsMember, Sdb((0x01E0D3BC, "line one"), (0x7FE7DA64, "\r")))),
            ElfWithHubName);
        var tree = Write("tree", files);
        var image = Path.Combine(_root, "umd.iso");
        File.WriteAllBytes(image, BosLevelSceneDiscFixture.Build(files));

        var fromTree = Records(tree);
        var fromImage = Records(image);

        foreach (var records in new[] { fromTree, fromImage })
        {
            var named = Strings(records)[0];
            Assert.Equal("Hub2_Malif_s1", named.EditorId);
            AssertField(named, "IdNameStatus", "one stored name hashes to this key; found in the boot file (EBOOT.BIN)");
        }

        Assert.Equal(fromTree.Count, fromImage.Count);
        for (var index = 0; index < fromTree.Count; index++)
        {
            Assert.Equal((fromTree[index].FormId, fromTree[index].RecordType, fromTree[index].EditorId,
                    fromTree[index].FullName),
                (fromImage[index].FormId, fromImage[index].RecordType, fromImage[index].EditorId,
                    fromImage[index].FullName));
            Assert.Equal(fromTree[index].Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal),
                fromImage[index].Fields.OrderBy(static pair => pair.Key, StringComparer.Ordinal));
        }
    }

    /// <summary>
    ///     Without a boot file a record says where its names came from: a tree that holds none, and the pack's file given
    ///     alone. Catches: the two statuses swapped, a boot-file wording when none was read, a pack file given alone that
    ///     yields no records (the record source before this package looked for an image inside it).
    /// </summary>
    [Fact]
    public void WithoutABootFile_TheStatusSaysWhy()
    {
        var root = Write("tree", Files(Pack(("Talk", Opaque), (UsMember, Sdb((0x7FE7DA64, "\r")))), null));

        var fromTree = Assert.Single(Strings(Records(root)));
        var fromPack = Assert.Single(Strings(Records(Path.Combine(root, "PSP_GAME", "USRDIR", "GR.ARC"))));

        AssertField(fromTree, "IdNameStatus",
            "no stored name of 5 to 64 characters in the pack hashes to this key (names from the pack only: the install " +
            "holds no PSP_GAME/SYSDIR/EBOOT.BIN or BOOT.BIN)");
        AssertField(fromPack, "IdNameStatus",
            "no stored name of 5 to 64 characters in the pack hashes to this key (names from the pack only: this input " +
            "has no boot file)");
    }

    /// <summary>
    ///     <c>abcdz</c> and <c>abceY</c> fold to one key (d to e adds 33, z to Y takes 33 away): neither names it, both are
    ///     listed in ordinal order, and the EditorID is the key's. Catches: the first or the last name found winning, no
    ///     candidate list, a count other than 2.
    /// </summary>
    [Fact]
    public void TwoNamesOfOneKey_NameNothing_AndAreListed()
    {
        var key = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "abcdz");
        Assert.Equal(key, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "abceY"));
        var root = Write("tree", Files(Pack(("Talk", "\0abceY\0abcdz\0"u8.ToArray()), (UsMember, Sdb((key, "both")))), Elf));

        var text = Assert.Single(Strings(Records(root)));

        Assert.Equal(string.Create(CultureInfo.InvariantCulture, $"Sdb_{key:X8}"), text.EditorId);
        Assert.Equal(SeveralFields, text.Fields.Keys);
        AssertField(text, "IdNameStatus", "several stored names hash to this key: 2");
        AssertField(text, "IdNameCandidates", "abcdz, abceY");
    }

    /// <summary>
    ///     Nine names of one key (each pair of neighbors differs by +33 and -33 in two places) are "more than 8", and the
    ///     list ends in an ellipsis. Catches: a count above the bound printed as a number, a list without the mark.
    /// </summary>
    [Fact]
    public void NineNamesOfOneKey_AreMoreThanEight()
    {
        var key = OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "abcdz");
        var payload = "\0abcdz\0abceY\0abcf8\0abdCz\0abdDY\0abdE8\0bAcdz\0bAceY\0bAcf8\0"u8.ToArray();
        Assert.Equal(key, OblivionPspKeyHash.KeyOf(OblivionPspKeyRule.AddFold31, "bAcf8"));
        var root = Write("tree", Files(Pack(("Talk", payload), (UsMember, Sdb((key, "all")))), Elf));

        var text = Assert.Single(Strings(Records(root)));

        AssertField(text, "IdNameStatus", "several stored names hash to this key: more than 8");
        Assert.EndsWith(" ...", (string?)text.Fields["IdNameCandidates"], StringComparison.Ordinal);
    }

    /// <summary>
    ///     A string database that is refused (30 bytes of 0x01: version 0x01010101) makes no string record and leaves the
    ///     entry records, its own carrying Strings. Catches: a refusal that escapes Populate, a refused member without a
    ///     Strings field.
    /// </summary>
    [Fact]
    public void ARefusedDatabase_LeavesTheEntries_AndSaysSo()
    {
        var refused = Enumerable.Repeat((byte)1, 30).ToArray();
        var root = Write("tree", Files(Pack(("Talk", Opaque), ("English.sdb", refused)), Elf));

        var records = Records(root);

        Assert.Equal(EntriesOnly, records.Select(static record => record.RecordType));
        Assert.StartsWith("refused: ", (string?)records[1].Fields["Strings"], StringComparison.Ordinal);
    }

    /// <summary>
    ///     Two language files that differ in one text of the same length: only the file read becomes records (two, not
    ///     four), and each member's entry record says what became of it. Catches: records made from every member; the
    ///     read member's status written on every string member; a differing member without its own Strings.
    /// </summary>
    [Fact]
    public void ADifferingLanguageFile_IsReportedOnItsEntry_NeverAsRecords()
    {
        var root = Write("tree", Files(Pack(
            ("Talk", HubName),
            (UsMember, Sdb((0x01E0D3BC, "line one"), (0x7FE7DA64, "\r"))),
            ("French__Standard_.sdb", Sdb((0x01E0D3BC, "line two"), (0x7FE7DA64, "\r")))), Elf));

        var records = Records(root);

        var texts = Strings(records);
        Assert.Equal(2, texts.Count);
        AssertField(texts[0], "Text", "line one");
        AssertField(texts[0], "File", UsMember);
        Assert.StartsWith("read: 2 keys", (string?)records[1].Fields["Strings"], StringComparison.Ordinal);
        AssertField(records[2], "Strings",
            "differs from English__United_States_.sdb: 2 keys (2 in common, 1 common keys with another text); " +
            "not shown as records");
    }

    /// <summary>
    ///     <c>stats</c> lists the string records under Other, three of them before the two entry records (the larger
    ///     count first). Catches: string records that stats does not count.
    /// </summary>
    [Fact]
    public void Stats_CountsTheStringRecords()
    {
        var root = Write("tree",
            Files(Pack(("Talk", Opaque), (UsMember, Sdb((0x01000001, "a"), (0x01000002, "b"), (0x01000003, "c")))), Elf));
        var collection = new RecordCollection { Game = BethesdaGame.OblivionPsp };

        OblivionPspRecordSource.Populate(root, collection, TestContext.Current.CancellationToken);

        Assert.Equal(ExpectedStats, StatsCommand.BuildCategories(collection));
    }

    private static void AssertField(GenericEsmRecord record, string field, object expected)
    {
        Assert.True(record.Fields.TryGetValue(field, out var actual), field);
        Assert.Equal(expected, actual);
    }

    private static List<GenericEsmRecord> Strings(List<GenericEsmRecord> records)
    {
        return records.Where(static record => record.RecordType == OblivionPspRecordSource.StringRecordType).ToList();
    }

    private static List<GenericEsmRecord> Records(string root)
    {
        var records = new RecordCollection();
        OblivionPspRecordSource.Populate(root, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static byte[] Pack(params (string Name, byte[] Data)[] entries)
    {
        return OblivionPspFixtures.Pack(entries);
    }

    /// <summary>
    ///     A string database in the layout measured on every retail member (NOTES.md lines 31 to 36): u32 version 2, u32
    ///     count, count pairs of u32 key and u32 offset in UTF-16 units, then the UTF-16LE heap, each string ended by one
    ///     0x0000 unit. Rows keep the order given (a June 2006 table is in stored order); equal texts share one string.
    /// </summary>
    private static byte[] Sdb(params (uint Key, string Text)[] rows)
    {
        var offsets = new Dictionary<string, int>(StringComparer.Ordinal);
        var heap = new List<byte>();
        foreach (var (_, text) in rows)
        {
            if (offsets.TryAdd(text, heap.Count / 2))
            {
                heap.AddRange(Encoding.Unicode.GetBytes(text));
                heap.Add(0);
                heap.Add(0);
            }
        }

        var bytes = new byte[8 + 8 * rows.Length + heap.Count];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)rows.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8 + 8 * index), rows[index].Key);
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12 + 8 * index), (uint)offsets[rows[index].Text]);
        }

        heap.CopyTo(bytes, 8 + 8 * rows.Length);
        return bytes;
    }

    /// <summary>A tree's files: PARAM.SFO, the pack and, when given, <c>PSP_GAME/SYSDIR/EBOOT.BIN</c>.</summary>
    private static Dictionary<string, byte[]> Files(byte[] pack, byte[]? eboot)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["PSP_GAME/PARAM.SFO"] = [0x00, 0x50, 0x53, 0x46],
            ["PSP_GAME/USRDIR/GR.ARC"] = pack
        };
        if (eboot is not null)
        {
            files["PSP_GAME/SYSDIR/EBOOT.BIN"] = eboot;
        }

        return files;
    }

    private string Write(string name, Dictionary<string, byte[]> files)
    {
        var root = Path.Combine(_root, name);
        foreach (var (path, bytes) in files)
        {
            var target = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes);
        }

        return root;
    }
}
