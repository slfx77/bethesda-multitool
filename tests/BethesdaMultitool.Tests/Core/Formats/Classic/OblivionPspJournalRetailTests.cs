using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP journal entry records (<c>OPJE</c>), the item records'
///     <c>Description</c> and the journal member's OPAK field on the six prototype builds, through the record source that
///     <c>stats</c>, <c>list</c>, <c>show</c> and <c>diff</c> run. Every expected value names its line in
///     <c>TestOutput/mobile-20261111/PSP-ITEMS/measure/out-i4/</c>: <c>i4-2007-4-27.txt</c> (cited J) and
///     <c>i4-all.txt</c> (cited A), written by a script that shares no code with the reader (its tokenizer and a second
///     XML parser agree on every count, J line 208).
/// </summary>
/// <remarks>
///     Cost: each build's load reads the whole pack and the boot file once for the string names, the template and
///     registry-opening members once for the spawners, every entry-shaped member once more for the block resources, and
///     in 2007-4-27 the 22,403-byte journal member once (13 to 216 MB a build); one record list per build is kept.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspJournalRetailTests
{
    private const string April27 = "2007-4-27";
    private const string NoKeyDescription = "No text has the description key of its journal entry.";
    private const string NoItem = "No item of this pack has this name.";
    private const string EmptyText = "The text under its description key is empty.";
    private const string NoKeyText = "No text has its description key.";
    private const string NoPicture = "(empty): the entry names no picture.";

    // J lines 1824, 1830, 1836, 1839, 1842, 1845 (the items) and 1909, 1916, 1928, 1930, 1932, 1934 (state=noKey).
    private static readonly string[] NoKeyItems =
    [
        "Item_ARM_HEAVYIRON", "Item_ARM_LIGHTCHAINMAIL", "Item_ARM_LIGHTMITHRIL", "Item_MGK_CURE", "Item_MGK_FIREDAMAGE",
        "Item_WPN_STEELMACE"
    ];

    // A lines 23, 25, 27, 31 and 35.
    private static readonly string[] BuildsWithoutTheMember = ["2006-6-9", "2006-11-21", "2007-1-11", "2007-1-31", "2007-2-1"];

    private static readonly Dictionary<string, List<GenericEsmRecord>> Loaded = new(StringComparer.Ordinal);
    private static readonly Lock LoadedLock = new();

    /// <summary>
    ///     P1: one OPJE per entry: 95 in 2007-4-27 (J line 538; A line 14), none in the five builds without the member (A
    ///     lines 23, 25, 27, 31, 35: journalExact=0 and no byte of the names); each in domain 0x6D. Catches an entry counter
    ///     that stops early and a member found by another name.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="entries">The OPJE records.</param>
    [Theory]
    [InlineData("2006-6-9", 0)]
    [InlineData("2006-11-21", 0)]
    [InlineData("2007-1-11", 0)]
    [InlineData("2007-1-31", 0)]
    [InlineData("2007-2-1", 0)]
    [InlineData(April27, 95)]
    public void EveryBuild_GivesOneRecordPerJournalEntry(string build, int entries)
    {
        ArgumentNullException.ThrowIfNull(build);
        var records = Load(build);

        var journal = Of(records, OblivionPspRecordSource.JournalRecordType);
        Assert.Equal(entries, journal.Count);
        Assert.All(journal, static record =>
            Assert.Equal(OblivionPspRecordSource.JournalDomain, ClassicFormIdScheme.DomainOf(record.FormId)));
        Assert.Equal(records.Count, records.Select(static record => record.FormId).Distinct().Count());
        if (entries == 0)
        {
            Assert.DoesNotContain(Of(records, OblivionPspRecordSource.ItemRecordType),
                static item => item.Fields.ContainsKey("Description"));
        }
    }

    /// <summary>
    ///     P2: 19 items of 2007-4-27 carry Description (J lines 1879 and 1881: 19 entries name an item, each item named
    ///     once), 6 of them the no-key sentence (J lines 1888 and 1890: 13 with a text, 6 with no key). Catches a join by
    ///     ITEMDESC or by array index; it cannot tell a case-blind join (J line 1885: no case-only match in the data) nor
    ///     first from last (J line 1882: no item named twice); the synthetic K4 and K5 do.
    /// </summary>
    [Fact]
    public void April27_NineteenItemsHaveADescription()
    {
        var items = Of(Load(April27), OblivionPspRecordSource.ItemRecordType)
            .Where(static item => item.Fields.ContainsKey("Description")).ToList();

        Assert.Equal(19, items.Count);
        var noKey = items.Where(static item => Field(item, "Description") == NoKeyDescription)
            .Select(static item => item.EditorId!).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(NoKeyItems, noKey);
    }

    /// <summary>
    ///     P3: single items. WPN_IRONLONGSWORD (J lines 657, 658, 662, 663, 666; 1846 to 1848; 1935 to 1939; the database
    ///     INPUT line 534), WPN_ELVENBOW (J 1831 to 1833, 1917 to 1921), WPN_ELVENLONGSWORD (J 1861 to 1863, 1960 to 1964),
    ///     MGK_RESTOREFATIGUE (J 1825 to 1827, 1914), WPN_IRONHANDAXE, an axe whose entry holds the one-handed blade text (J
    ///     1864 to 1866, 1965 to 1969), MGK_CURE with no key (J 540, 541, 545, 546; 1822, 1823; 1908, 1909), and
    ///     WPN_IRONDAGGER, which no entry names (it is none of the 19 items of J lines 1822 to 1878). Catches a description
    ///     key of another entry.
    /// </summary>
    [Fact]
    public void April27_SingleItems()
    {
        var records = Load(April27);
        var longsword = ByEditorId(records, "Item_WPN_IRONLONGSWORD");

        Assert.Equal("Blade - One Hand", Field(longsword, "Description"));
        Assert.Contains(
            "Description: entry 9 of journaldata.xml (Journal_WPN_IRONLONGSWORD) has the ITEMNAME \"WPN_IRONLONGSWORD\", whose fold is this item's stored name hash 0x4550450B, and the ITEMDESC \"psp_descr_bladeonehanded\", whose fold 0x46357F40 is a key of English__United_States_.sdb; when the description handler takes this entry, it shows the text under it (item rule 3).",
            Lines(longsword, "Basis"));
        Assert.Contains("item rule 3 (read by one reader in the 2007-4-27 program): ", Field(longsword, "Rules"),
            StringComparison.Ordinal);
        Assert.Equal("Bow", Field(ByEditorId(records, "Item_WPN_ELVENBOW"), "Description"));
        Assert.Equal("Blade - Two Hand", Field(ByEditorId(records, "Item_WPN_ELVENLONGSWORD"), "Description"));
        Assert.StartsWith("Fatigue is how tired you are.",
            Field(ByEditorId(records, "Item_MGK_RESTOREFATIGUE"), "Description"), StringComparison.Ordinal);
        Assert.Equal("Blade - One Hand", Field(ByEditorId(records, "Item_WPN_IRONHANDAXE"), "Description"));
        var cure = ByEditorId(records, "Item_MGK_CURE");
        Assert.Equal(NoKeyDescription, Field(cure, "Description"));
        Assert.Contains(
            "Description: entry 0 of journaldata.xml (Journal_MGK_CURE) has the ITEMNAME \"MGK_CURE\", whose fold is this item's stored name hash 0x1F04120D, and the ITEMDESC \"psp_descr_cure\", whose fold 0x7C1778D1 no text of English__United_States_.sdb has; when the description handler takes this entry, it shows NO STRING (item rule 3).",
            Lines(cure, "Basis"));
        Assert.False(ByEditorId(records, "Item_WPN_IRONDAGGER").Fields.ContainsKey("Description"));
    }

    /// <summary>
    ///     P4: the entries' texts: 50 with a text, 39 whose key holds an empty text, 6 with no key (J lines 2365 to 2367);
    ///     76 entries name no item (J line 1880). Catches an empty text shown as "no text" and the reverse.
    /// </summary>
    [Fact]
    public void April27_EntryTexts()
    {
        var entries = Of(Load(April27), OblivionPspRecordSource.JournalRecordType);
        var texts = entries.Select(static entry => Field(entry, "Text")).ToList();

        Assert.Equal(39, texts.Count(static text => text == EmptyText));
        Assert.Equal(6, texts.Count(static text => text == NoKeyText));
        Assert.Equal(50, texts.Count(static text => text != EmptyText && text != NoKeyText));
        Assert.Equal(76, entries.Count(static entry => Field(entry, "Item") == NoItem));
    }

    /// <summary>
    ///     P5: single entries. WPN_IRONSWORD (J lines 591, 592, 601; 1922 to 1926; it is none of the entries of J lines 1822
    ///     to 1878; the member's record, size and entry count J lines 25, 27, 538), CHAR_BIRTHSIGN (J 1138, 2120 to 2124),
    ///     CHAR_RACE_BRETON (J 1151, 1153, 2125 to 2129). Catches a FULL from an empty text and an entry joined to an item of
    ///     a similar name.
    /// </summary>
    [Fact]
    public void April27_SingleEntries()
    {
        var records = Load(April27);
        var sword = ByEditorId(records, "Journal_WPN_IRONSWORD");

        Assert.Equal(0x6D0DE939u, sword.FormId);
        Assert.Equal("Blade - One Hand", Field(sword, "Text"));
        Assert.Equal(NoItem, Field(sword, "Item"));
        Assert.Equal("4 of 95 entries in journaldata.xml, line 30.", Field(sword, "Index"));
        Assert.Equal("journaldata.xml, pack member 72, 22,403 bytes, 95 entries.", Field(sword, "Resource"));
        Assert.Equal("The birthsign governs special skill and birthsign bonuses.",
            ByEditorId(records, "Journal_CHAR_BIRTHSIGN").FullName);
        var breton = ByEditorId(records, "Journal_CHAR_RACE_BRETON");
        Assert.Equal(EmptyText, Field(breton, "Text"));
        Assert.Equal("[CHAR_RACE_BRETON]", breton.FullName);
        Assert.Equal(NoPicture, Field(breton, "IconName"));
    }

    /// <summary>
    ///     P5b: the longest text, entry 79 Journal_CHAR_CLASS_BARBARIAN (FormID 0x6DA0899F, J lines 2761 and 2762): its key
    ///     0x123E5867 (J 2285) holds 435 units (J 2287; the longest, J 2370), beginning as J 2289 prints it. The OPJE Text
    ///     is the string record's text (escaped as the string record escapes it, should it hold a line break), whole; the
    ///     string record's FormID 0x703E5867 is the string domain and the key's low 24 bits; the FULL is cut to 60 characters, the last an ellipsis. Catches a text cut at the value bound or the FULL length.
    /// </summary>
    [Fact]
    public void April27_LongestText()
    {
        var records = Load(April27);
        var barbarian = ByEditorId(records, "Journal_CHAR_CLASS_BARBARIAN");
        var text = ByFormId(records, 0x703E5867);

        Assert.Equal(0x6DA0899Fu, barbarian.FormId);
        Assert.Equal(435, Assert.IsType<int>(text.Fields["Length"]));
        var stored = Assert.IsType<string>(text.Fields.TryGetValue("TextEscaped", out var escaped) ? escaped : text.Fields["Text"]);
        Assert.Equal(stored, Field(barbarian, "Text"));
        Assert.StartsWith("Fearsome brutes who inspire fear and dread in the hearts of their enemies. Like ",
            Field(barbarian, "Text"), StringComparison.Ordinal);
        var fullName = Assert.IsType<string>(barbarian.FullName);
        Assert.Equal(60, fullName.Length);
        Assert.Equal((char)0x2026, fullName[^1]);
    }

    /// <summary>
    ///     P6: ICONTEX against the icon records' stored names: 47 name one record, 34 none, 14 are empty, none names two (J
    ///     lines 2536, 2537, 2573, 2575); MGK_CURE names record 10 and WPN_ELVENBOW record 138 (J lines 542, 581, 2374,
    ///     2380). Catches a join by index or by hash, and an empty value joined.
    /// </summary>
    [Fact]
    public void April27_IconNames()
    {
        var records = Load(April27);
        var icons = Of(records, OblivionPspRecordSource.JournalRecordType)
            .Select(static entry => Field(entry, "IconName")).ToList();

        Assert.Equal(14, icons.Count(static icon => icon == NoPicture));
        Assert.Equal(47, icons.Count(static icon => icon.Contains("\": icon record ", StringComparison.Ordinal)));
        Assert.Equal(34, icons.Count(static icon =>
            icon.Contains("\": no icon record of this pack holds this name;", StringComparison.Ordinal)));
        Assert.StartsWith("\"ICON_SWORD\": icon record 10, ", Field(ByEditorId(records, "Journal_MGK_CURE"), "IconName"),
            StringComparison.Ordinal);
        Assert.StartsWith("\"ICON_WEAPON_GENERAL\": icon record 138, ",
            Field(ByEditorId(records, "Journal_WPN_ELVENBOW"), "IconName"), StringComparison.Ordinal);
    }

    /// <summary>
    ///     P7: the member's OPAK field (record 72, 22,403 bytes, J lines 25 and 27; 95 entries, J 538; 19 name an item, J
    ///     1879), and no OPAK record of any other build carries it (A lines 23 to 38: no member of the name). Catches the
    ///     size to the next member (22,432, J line 29).
    /// </summary>
    [Fact]
    public void JournalField_OnTheMemberOnly()
    {
        var april = Of(Load(April27), OblivionPspRecordSource.PackEntryRecordType);
        var member = Assert.Single(april, static record => record.Fields.ContainsKey(OblivionPspItemRecords.JournalField));

        Assert.Equal("journaldata.xml", member.FullName);
        Assert.Equal("Read: 95 entries in 22,403 bytes; the OPJE records; 19 name an item.",
            Field(member, OblivionPspItemRecords.JournalField));
        foreach (var build in BuildsWithoutTheMember)
        {
            Assert.DoesNotContain(Of(Load(build), OblivionPspRecordSource.PackEntryRecordType),
                static record => record.Fields.ContainsKey(OblivionPspItemRecords.JournalField));
        }
    }

    /// <summary>
    ///     P8: FormIDs by the hash of the stored ITEMNAME in domain 0x6D (J lines 2603 and 2604, 2611 and 2612, 2621 and
    ///     2622, 2695 and 2696; the LITERAL lines 2796 to 2799), and no OPJE takes a fallback EditorID (J line 2795: 0
    ///     clashes; J line 2793: 0 index collisions). Catches an index by the add fold or by stored order.
    /// </summary>
    [Fact]
    public void April27_KnownFormIds()
    {
        var records = Load(April27);

        Assert.Equal("Journal_MGK_CURE", ByFormId(records, 0x6DA84592).EditorId);
        Assert.Equal("Journal_WPN_IRONSWORD", ByFormId(records, 0x6D0DE939).EditorId);
        Assert.Equal("Journal_WPN_IRONLONGSWORD", ByFormId(records, 0x6D919573).EditorId);
        Assert.Equal("Journal_CHAR_BIRTHSIGN", ByFormId(records, 0x6DE252CC).EditorId);
        Assert.DoesNotContain(Of(records, OblivionPspRecordSource.JournalRecordType),
            static entry => entry.Fields.ContainsKey("EditorIdNote"));
    }

    /// <summary>
    ///     P8b: every EditorID of the 2007-4-27 load is distinct ignoring case, so that show reaches every record. The
    ///     measurement's registry held the OPAK, OPST, OPIT, OPRU and OPIC EditorIDs only (J line 10); the whole load is
    ///     what the first real-data run of the reader shows.
    /// </summary>
    [Fact]
    public void April27_EditorIdsAreDistinctIgnoringCase()
    {
        var editorIds = Load(April27).Select(static record => record.EditorId ?? string.Empty).ToList();

        Assert.Equal(editorIds.Count, editorIds.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    /// <summary>
    ///     P9: TYPE and STYLE as stored: STYLE THIN_EDGE_LEFT_ICON 19, THIN_EDGE_TEXT 15, THIN_EDGE_TOP_ICON 61 (J lines 1807
    ///     to 1809), TYPE eDescriptorTypeItem 20, eDescriptorTypeSkill 75 (J 1818 and 1819); entry 0 holds STYLE
    ///     THIN_EDGE_LEFT_ICON and TYPE eDescriptorTypeItem (J 543, 544). Catches the two fields swapped (they share their
    ///     attribute name).
    /// </summary>
    [Fact]
    public void April27_TypeAndStyle()
    {
        var entries = Of(Load(April27), OblivionPspRecordSource.JournalRecordType);

        Assert.Equal(19, CountStartingWith(entries, "Style", "\"THIN_EDGE_LEFT_ICON\";"));
        Assert.Equal(15, CountStartingWith(entries, "Style", "\"THIN_EDGE_TEXT\";"));
        Assert.Equal(61, CountStartingWith(entries, "Style", "\"THIN_EDGE_TOP_ICON\";"));
        Assert.Equal(20, CountStartingWith(entries, "Type", "\"eDescriptorTypeItem\";"));
        Assert.Equal(75, CountStartingWith(entries, "Type", "\"eDescriptorTypeSkill\";"));
        var cure = ByEditorId(entries, "Journal_MGK_CURE");
        Assert.Equal("\"THIN_EDGE_LEFT_ICON\"; not one of the three fields the program's entry holds (item rule 3).",
            Field(cure, "Style"));
        Assert.Equal("\"eDescriptorTypeItem\"; not one of the three fields the program's entry holds (item rule 3).",
            Field(cure, "Type"));
    }

    // ----- Helpers -----

    private static int CountStartingWith(List<GenericEsmRecord> records, string field, string start)
    {
        return records.Count(record => Field(record, field).StartsWith(start, StringComparison.Ordinal));
    }

    private static GenericEsmRecord ByFormId(List<GenericEsmRecord> records, uint formId)
    {
        return Assert.Single(records, record => record.FormId == formId);
    }

    private static GenericEsmRecord ByEditorId(List<GenericEsmRecord> records, string editorId)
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

    private static List<GenericEsmRecord> Of(List<GenericEsmRecord> records, string recordType)
    {
        return records.Where(record => record.RecordType == recordType).ToList();
    }

    /// <summary>The build's records, kept for the class's other cases, or a skip naming the build that is not staged.</summary>
    private static List<GenericEsmRecord> Load(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null || !File.Exists(Path.Combine(root, "PSP_GAME", "USRDIR", "GR.ARC")),
            RealAssetPaths.SkipMessage("TES Travels: Oblivion PSP " + build));
        lock (LoadedLock)
        {
            if (!Loaded.TryGetValue(build, out var records))
            {
                var collection = new RecordCollection();
                OblivionPspRecordSource.Populate(root, collection, TestContext.Current.CancellationToken);
                records = collection.GenericRecords;
                Loaded[build] = records;
            }

            return records;
        }
    }
}
