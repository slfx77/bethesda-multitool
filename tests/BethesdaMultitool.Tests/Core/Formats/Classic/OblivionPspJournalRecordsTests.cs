using System.Globalization;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Tests.Core.Formats.Travels;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspItemTableFixtures;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspJournalFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Synthetic checks of the Oblivion PSP journal entry records (OPJE) and the item records' Description
///     (<see cref="OblivionPspJournalRecords" />, through <see cref="OblivionPspItemRecords" />), on item and icon tables of
///     <see cref="OblivionPspItemTableFixtures" /> and journal texts of <see cref="OblivionPspJournalFixtures" />. Items
///     UNDEFINED, AB and C; icons UNDEFINED and ICON_X; database keys 0xD15 "Desc one" and 0xD16 "Desc two". Folds by
///     hand: AB 0x8A3 (the item's stored hash is the fold of its name, as the fixture writes it), ab 0xCE3, d1 0xD15, d2
///     0xD16. The 24-bit index of "AB" is 0xD50D5F (by hand, FNV-1a: 0x811C9DC5 ^ 0x41, x 16777619 = 0xC40BF6CC, ^ 0x42,
///     x 16777619 = 0x2CD5218A, folded 0x2CD50D5F; the measurement's control,
///     <c>TestOutput/mobile-20261111/PSP-ITEMS/measure/out-i4/i4-2007-4-27.txt</c> line 2578).
/// </summary>
public sealed class OblivionPspJournalRecordsTests
{
    private const string Sdb = "English__United_States_.sdb";
    private const string April27 = "2007-4-27";
    private const string January31 = "2007-1-31";
    private const int Member = 5;

    private const string AbBasisHead =
        "Description: entry 0 of journaldata.xml (Journal_AB) has the ITEMNAME \"AB\", whose fold is this item's stored name hash 0x000008A3, and the ITEMDESC \"d1\", whose fold 0x00000D15";

    private const string RuleThreeHead = "item rule 3 (read by one reader in the 2007-4-27 program): ";

    private static readonly string[] ItemFrontKeys = ["ShownName", "Kind", "Numbers", "Description", "HowToRead"];

    private static readonly string[] EntryKeys =
        ["Text", "Item", "HowToRead", "Rules", "Basis", "Name", "DescriptionKey", "IconName", "Type", "Style", "Index", "Resource"];

    private static readonly string[] OrderedTypes = ["OPIT", "OPIT", "OPIT", "OPRU", "OPIC", "OPIC", "OPJE", "OPJE"];

    private static readonly string[] RepeatedEditorIds = ["Journal_AB", "Journal_AB__2"];

    private static readonly string[] AbEntryBasis =
    [
        "Text: the ITEMDESC \"d1\" folds to the key 0x00000D15; when the description handler takes this entry, it shows the text of English__United_States_.sdb under it (item rule 3).",
        "Item: the ITEMNAME \"AB\" folds to 0x000008A3, the stored name hash of item 1 (item rule 3)."
    ];

    private static readonly Dictionary<uint, string> NoStringIds = new();

    /// <summary>
    ///     K1: the item AB, which entry 0 names, shows the text of its key up front after Numbers, with its Basis line
    ///     fourth and the item rule 3 quote. Catches a join by array index (entry 0 is not item 0) and a mark of both readers.
    /// </summary>
    [Fact]
    public void Description_Text()
    {
        var item = Record(Build(Tables(), April27, Journal(Sample), Strings()), "Item_AB");

        Assert.Equal(ItemFrontKeys, item.Fields.Keys.Take(ItemFrontKeys.Length));
        Assert.Equal("Desc one", Field(item, "Description"));
        Assert.Equal(
            AbBasisHead + " is a key of English__United_States_.sdb; when the description handler takes this entry, it shows the text under it (item rule 3).",
            Lines(item, "Basis")[3]);
        Assert.Contains(RuleThreeHead, Field(item, "Rules"), StringComparison.Ordinal);
    }

    /// <summary>K2: no text under the key: its own sentence up front, NO STRING in Basis. Catches "the game shows" up front and another key.</summary>
    [Fact]
    public void Description_NoKey()
    {
        var item = Record(Build(Tables(), April27, Journal(Sample), Strings((0xD16, "Desc two"))), "Item_AB");

        Assert.Equal("No text has the description key of its journal entry.", Field(item, "Description"));
        Assert.Equal(
            AbBasisHead + " no text of English__United_States_.sdb has; when the description handler takes this entry, it shows NO STRING (item rule 3).",
            Lines(item, "Basis")[3]);
        Assert.Equal(
            "Text: the ITEMDESC \"d1\" folds to the key 0x00000D15; no text of English__United_States_.sdb has it, so when the description handler takes this entry, it shows NO STRING (item rule 3).",
            Lines(Record(Build(Tables(), April27, Journal(Sample), Strings((0xD16, "Desc two"))), "Journal_AB"), "Basis")[0]);
    }

    /// <summary>K2b: a key whose text is empty is its own state, not "no text". Catches the two states merged.</summary>
    [Fact]
    public void Description_EmptyText()
    {
        var item = Record(Build(Tables(), April27, Journal(Sample), Strings((0xD15, string.Empty))), "Item_AB");

        Assert.Equal("The text under its journal entry's description key is empty.", Field(item, "Description"));
        var entry = Record(Build(Tables(), April27, Journal(Sample), Strings((0xD15, string.Empty))), "Journal_AB");
        Assert.Equal("The text under its description key is empty.", Field(entry, "Text"));
        Assert.Equal("[AB]", entry.FullName);
    }

    /// <summary>K3: an item no entry names has no Description, no Description line and no item rule 3. Catches a field on every item.</summary>
    [Fact]
    public void NoEntry_NoField()
    {
        var item = Record(Build(Tables(), April27, Journal(Sample), Strings()), "Item_C");

        Assert.False(item.Fields.ContainsKey("Description"));
        Assert.DoesNotContain(Lines(item, "Basis"), static line => line.StartsWith("Description:", StringComparison.Ordinal));
        Assert.DoesNotContain(RuleThreeHead, Field(item, "Rules"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     K4: two entries of one name: no winner; both Basis lines, then the not-read line; EditorIDs with __2; the content
    ///     note on each. Catches first-wins (only "Desc one"), last-wins and a throw on a repeat.
    /// </summary>
    [Fact]
    public void TwoEntries_NoWinner()
    {
        var records = Build(Tables(), April27, Journal(SampleWith("<ITEMNAME name=\"ZZ\"/>", "<ITEMNAME name=\"AB\"/>")),
            Strings());
        var item = Record(records, "Item_AB");
        var basis = Lines(item, "Basis");

        Assert.Equal("2 journal entries name it: entries 0 and 1.", Field(item, "Description"));
        Assert.StartsWith(AbBasisHead + " is a key of", basis[3], StringComparison.Ordinal);
        Assert.Equal(
            "Description: entry 1 of journaldata.xml (Journal_AB__2) has the ITEMNAME \"AB\", whose fold is this item's stored name hash 0x000008A3, and the ITEMDESC \"d2\", whose fold 0x00000D16 is a key of English__United_States_.sdb; when the description handler takes this entry, it shows the text under it (item rule 3).",
            basis[4]);
        Assert.Equal("Which of these entries the description handler takes: not read for this build (item rule 3).",
            basis[5]);
        var entries = records.Where(static record => record.RecordType == OblivionPspRecordSource.JournalRecordType).ToList();
        Assert.Equal(RepeatedEditorIds, entries.Select(static record => record.EditorId));
        Assert.All(entries, static entry =>
            Assert.Equal("Entries 0 and 1 both hold the ITEMNAME \"AB\".", Field(entry, "ContentNotes")));
    }

    /// <summary>K5: the join keeps case: "ab" names no item AB. Catches a join by the case-blind record hash or ignoring case.</summary>
    [Fact]
    public void Join_KeepsCase()
    {
        var records = Build(Tables(), April27, Journal(SampleWith("<ITEMNAME name=\"AB\"/>", "<ITEMNAME name=\"ab\"/>")),
            Strings());

        Assert.False(Record(records, "Item_AB").Fields.ContainsKey("Description"));
        Assert.Equal("No item of this pack has this name.", Field(Record(records, "Journal_ab"), "Item"));
    }

    /// <summary>
    ///     K6: the build gate: 2007-1-31 and no label show the text by BMT's join without the rule; a 176-byte item table
    ///     under 2007-4-27 says "not read for this layout". Catches the rule printed for a build or layout not read.
    /// </summary>
    [Fact]
    public void BuildGate()
    {
        var january = Record(Build(Tables(), January31, Journal(Sample), Strings()), "Item_AB");
        var none = Record(Build(Tables(), null, Journal(Sample), Strings()), "Item_AB");
        var layout = Record(Build(Tables(OblivionPspItemFamily.R176), April27, Journal(Sample), Strings()), "Item_AB");

        Assert.Equal("Desc one (by BMT's join; not read for this build)", Field(january, "Description"));
        Assert.DoesNotContain("item rule 3", Field(january, "Rules"), StringComparison.Ordinal);
        Assert.Equal(AbBasisHead + " is a key of English__United_States_.sdb; not read for this build.",
            Lines(january, "Basis")[3]);
        Assert.Equal("Desc one (by BMT's join; not read for this build)", Field(none, "Description"));
        Assert.False(none.Fields.ContainsKey("Rules"));
        Assert.Equal("Desc one (by BMT's join; not read for this layout)", Field(layout, "Description"));
        Assert.Equal(AbBasisHead + " is a key of English__United_States_.sdb; not read for this layout.",
            Lines(layout, "Basis")[3]);
    }

    /// <summary>
    ///     K7: OPJE AB and ZZ: FormID 0x6DD50D5F (domain 0x6D, index 0xD50D5F), EditorID, FULL from the text, the fields in
    ///     order, the item and the icon joined; ZZ names no item and an empty ICONTEX. Catches an OPIC index for the entry
    ///     and a FULL from the name.
    /// </summary>
    [Fact]
    public void Opje_Fields()
    {
        var records = Build(Tables(), April27, Journal(Sample), Strings());
        var ab = Record(records, "Journal_AB");
        var zz = Record(records, "Journal_ZZ");

        Assert.Equal(0x6DD50D5Fu, ab.FormId);
        Assert.Equal(OblivionPspRecordSource.JournalRecordType, ab.RecordType);
        Assert.Equal("Desc one", ab.FullName);
        Assert.Equal(EntryKeys, ab.Fields.Keys);
        Assert.Equal("Desc one", Field(ab, "Text"));
        Assert.Equal("AB (record Item_AB)", Field(ab, "Item"));
        Assert.Equal(
            "Field names are BMT's labels for stored fields. What this record says the game does was read in the 2007-4-27 program; each rule's mark in Rules says whether one reader or two read it. Basis names the stored fields behind the lines above.",
            Field(ab, "HowToRead"));
        Assert.StartsWith(RuleThreeHead, Field(ab, "Rules"), StringComparison.Ordinal);
        Assert.Equal(AbEntryBasis, Lines(ab, "Basis"));
        Assert.Equal("AB, fold 0x000008A3.", Field(ab, "Name"));
        Assert.Equal("\"d1\", key 0x00000D15", Field(ab, "DescriptionKey"));
        Assert.Equal(
            "\"ICON_X\": icon record 1, Icon_ICON_X; BMT's join by the stored name; what the program does with it: not read for this build.",
            Field(ab, "IconName"));
        Assert.Equal("\"t1\"; not one of the three fields the program's entry holds (item rule 3).", Field(ab, "Type"));
        Assert.Equal("\"s1\"; not one of the three fields the program's entry holds (item rule 3).", Field(ab, "Style"));
        Assert.Equal("0 of 2 entries in journaldata.xml, line 2.", Field(ab, "Index"));
        Assert.Equal("journaldata.xml, pack member 5, 302 bytes, 2 entries.", Field(ab, "Resource"));

        Assert.Equal("Desc two", zz.FullName);
        Assert.Equal("No item of this pack has this name.", Field(zz, "Item"));
        Assert.Equal("(empty): the entry names no picture.", Field(zz, "IconName"));
        Assert.Equal("Item: no item of this pack's item table has the stored name hash 0x00000BF4, the fold of the ITEMNAME.",
            Lines(zz, "Basis")[1]);
    }

    /// <summary>K7b: the string record of the key is named when the database and the EditorID map hold it.</summary>
    [Fact]
    public void DescriptionKey_NamesItsStringRecord()
    {
        var stringIds = new Dictionary<uint, string> { [0xD15] = "d1_text" };
        var records = OblivionPspItemRecords.Build(Scan(Tables()), Strings(), stringIds, April27, Taken(),
            new OblivionPspMemberFields(), Journal(Sample));

        Assert.Equal("\"d1\", key 0x00000D15 (string record d1_text)", Field(Record(records, "Journal_AB"), "DescriptionKey"));
    }

    /// <summary>K8: the icon join is ordinal: "icon_x" names no record. Catches a case-blind join.</summary>
    [Fact]
    public void IconName_IsOrdinal()
    {
        var records = Build(Tables(), April27,
            Journal(SampleWith("<ICONTEX texture=\"ICON_X\"/>", "<ICONTEX texture=\"icon_x\"/>")), Strings());

        Assert.Equal(
            "\"icon_x\": no icon record of this pack holds this name; what the program does with it: not read for this build.",
            Field(Record(records, "Journal_AB"), "IconName"));
    }

    /// <summary>
    ///     K8b: BMT's icon join is by stored name over every icon record, record 0 included (the game's own icon lookup
    ///     never takes record 0, but this join is not that lookup). Catches a join that starts at index 1.
    /// </summary>
    [Fact]
    public void IconName_JoinsRecordZero()
    {
        var records = Build(Tables(), April27,
            Journal(SampleWith("<ICONTEX texture=\"ICON_X\"/>", "<ICONTEX texture=\"UNDEFINED\"/>")), Strings());

        Assert.Equal(
            "\"UNDEFINED\": icon record 0, Icon_UNDEFINED; BMT's join by the stored name; what the program does with it: not read for this build.",
            Field(Record(records, "Journal_AB"), "IconName"));
    }

    /// <summary>K9: an empty ITEMDESC: its own sentences, no key looked up. Catches a lookup of key 0.</summary>
    [Fact]
    public void EmptyDescription()
    {
        var records = Build(Tables(), April27,
            Journal(SampleWith("<ITEMDESC string=\"d1\"/>", "<ITEMDESC string=\"\"/>")), Strings((0, "zero")));
        var entry = Record(records, "Journal_AB");

        Assert.Equal("Its journal entry's description name is empty.", Field(Record(records, "Item_AB"), "Description"));
        Assert.Equal("Its description name is empty.", Field(entry, "Text"));
        Assert.Equal("(empty)", Field(entry, "DescriptionKey"));
        Assert.Equal("[AB]", entry.FullName);
    }

    /// <summary>K10: two names that differ only in case share an index and throw. Catches a silent drop.</summary>
    [Fact]
    public void CaseOnlyNames_Throw()
    {
        var journal = Journal(SampleWith("<ITEMNAME name=\"ZZ\"/>", "<ITEMNAME name=\"Ab\"/>"));

        var error = Assert.Throws<InvalidOperationException>(() => Build(Tables(), April27, journal, Strings()));

        Assert.Contains("journal entries 'AB' and 'Ab'", error.Message, StringComparison.Ordinal);
    }

    /// <summary>K11: the member's OPAK field: read (singular "names"), refused, and two members.</summary>
    [Fact]
    public void OpakField()
    {
        const string Two =
            "The pack holds 2 members named journaldata.xml (members 5 and 6); which one the game opens is not read, so none is read.";
        var read = new OblivionPspMemberFields();
        _ = Build(Tables(), April27, Journal(Sample), Strings(), read);
        var refused = new OblivionPspMemberFields();
        _ = Build(Tables(), April27, new OblivionPspJournalLoad([JournalMember(0)], null, "The member is empty."),
            Strings(), refused);
        var two = new OblivionPspMemberFields();
        _ = Build(Tables(), April27, new OblivionPspJournalLoad([JournalMember(0), JournalMember(0, 6)], null, Two),
            Strings(), two);

        Assert.Equal(
            string.Create(CultureInfo.InvariantCulture, $"Read: 2 entries in {SampleBytes:N0} bytes; the OPJE records; 1 names an item."),
            JournalField(read, Member));
        Assert.Equal("Refused: The member is empty.", JournalField(refused, Member));
        Assert.Equal(Two, JournalField(two, Member));
        Assert.Equal(Two, JournalField(two, 6));
    }

    /// <summary>K12: OPIT, OPRU, OPIC, then OPJE in stored order. Catches OPJE before the item records.</summary>
    [Fact]
    public void RecordOrder()
    {
        var scan = Scan(Tables(),
            (OblivionPspBlockResourceScan.RulesType, NamedText(RulesWord, [new FixtureNamedText(N("RM_UR_NULL"), "x")]).Payload()));

        var records = OblivionPspItemRecords.Build(scan, Strings(), NoStringIds, April27, Taken(),
            new OblivionPspMemberFields(), Journal(Sample));

        Assert.Equal(OrderedTypes, records.Select(static record => record.RecordType));
        Assert.Equal("Journal_ZZ", records[^1].EditorId);
    }

    /// <summary>K13: a pack without the member: no OPJE, no Description, no Journal field. Catches a record or a field made from nothing.</summary>
    [Fact]
    public void NoMember_ChangesNothing()
    {
        var fields = new OblivionPspMemberFields();
        var records = Build(Tables(), April27, OblivionPspJournalLoad.None, Strings(), fields);

        Assert.DoesNotContain(records, static record => record.RecordType == OblivionPspRecordSource.JournalRecordType);
        Assert.False(Record(records, "Item_AB").Fields.ContainsKey("Description"));
        Assert.DoesNotContain(fields.For(Member), static pair => pair.Key == OblivionPspItemRecords.JournalField);
    }

    // ----- Helpers -----

    /// <summary>The item and icon payloads: items UNDEFINED, AB, C; icons UNDEFINED, ICON_X.</summary>
    private static (string Type, byte[] Payload)[] Tables(OblivionPspItemFamily family = OblivionPspItemFamily.R212)
    {
        return
        [
            (OblivionPspBlockResourceScan.ItemsType, Items(family, [Undefined(), Simple("AB"), Simple("C")]).Payload()),
            (OblivionPspBlockResourceScan.IconsType, NamedText(IconsWord,
                [new FixtureNamedText(N("UNDEFINED"), null), new FixtureNamedText(N("ICON_X"), "PicX")]).Payload())
        ];
    }

    private static OblivionPspStringDatabase Strings()
    {
        return Strings((0xD15, "Desc one"), (0xD16, "Desc two"));
    }

    private static OblivionPspStringDatabase Strings(params (uint Key, string Text)[] rows)
    {
        return OblivionPspStringDatabase.Parse(OblivionPspStringFixtures.Database(rows), Sdb);
    }

    /// <summary>The member's archive record: index 5 unless given, the size given.</summary>
    private static OblivionPspArchiveEntry JournalMember(long size, int index = Member)
    {
        return new OblivionPspArchiveEntry(index, "journaldata.xml", 0, 0, size);
    }

    /// <summary>A journal read from the text, as the record source hands it over.</summary>
    private static OblivionPspJournalLoad Journal(string text)
    {
        var bytes = Bytes(text);
        var journal = OblivionPspJournalReader.TryRead(bytes, out var error);
        Assert.Null(error);
        return new OblivionPspJournalLoad([JournalMember(bytes.Length)], Assert.IsType<OblivionPspJournal>(journal), null);
    }

    private static Dictionary<string, string> Taken()
    {
        return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<GenericEsmRecord> Build((string Type, byte[] Payload)[] tables, string? label,
        OblivionPspJournalLoad journal, OblivionPspStringDatabase strings, OblivionPspMemberFields? memberFields = null)
    {
        return OblivionPspItemRecords.Build(Scan(tables), strings, NoStringIds, label, Taken(),
            memberFields ?? new OblivionPspMemberFields(), journal);
    }

    /// <summary>A scan result of the payloads, all in member 3 (GlobalStream), each its own resource ordinal in order.</summary>
    private static OblivionPspBlockResourceSet Scan((string Type, byte[] Payload)[] tables,
        params (string Type, byte[] Payload)[] more)
    {
        (string Type, byte[] Payload)[] payloads = [.. tables, .. more];
        var lists = new Dictionary<string, List<OblivionPspBlockPayload>>(StringComparer.Ordinal);
        foreach (var name in OblivionPspBlockResourceScan.BlockTypeNames)
        {
            lists[name] = [];
        }

        long kept = 0;
        for (var ordinal = 0; ordinal < payloads.Length; ordinal++)
        {
            var (type, payload) = payloads[ordinal];
            var wrapper = new OblivionPspResourceWrapper(0, 0, 0, string.Empty, Guid.Empty, type, string.Empty,
                string.Empty, 0, 0, payload.Length);
            lists[type].Add(new OblivionPspBlockPayload("GlobalStream", 3, ordinal, wrapper, payload));
            kept += payload.Length;
        }

        var byType = new Dictionary<string, IReadOnlyList<OblivionPspBlockPayload>>(StringComparer.Ordinal);
        foreach (var (name, list) in lists)
        {
            byType[name] = list.AsReadOnly();
        }

        return new OblivionPspBlockResourceSet(OblivionPspBlockResourceScan.BlockTypeNames, byType, [], 1, 0, 0, kept);
    }

    private static GenericEsmRecord Record(IReadOnlyList<GenericEsmRecord> records, string editorId)
    {
        return Assert.Single(records, record => string.Equals(record.EditorId, editorId, StringComparison.Ordinal));
    }

    private static string Field(GenericEsmRecord record, string field)
    {
        return Assert.IsType<string>(record.Fields[field]);
    }

    private static string[] Lines(GenericEsmRecord record, string field)
    {
        return Field(record, field).Split('\n');
    }

    private static string JournalField(OblivionPspMemberFields memberFields, int member)
    {
        var pair = Assert.Single(memberFields.For(member),
            static pair => string.Equals(pair.Key, OblivionPspItemRecords.JournalField, StringComparison.Ordinal));
        return Assert.IsType<string>(pair.Value);
    }
}
