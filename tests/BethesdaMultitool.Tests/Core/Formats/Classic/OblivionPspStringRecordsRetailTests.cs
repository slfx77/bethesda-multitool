using BethesdaMultitool.CLI.Formatters;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Oblivion PSP string records on the six staged builds, through the
///     analyzer that <c>stats</c>, <c>list</c>, <c>show</c> and <c>diff</c> run. Every expected value names its measure
///     file and line key under <c>TestOutput/mobile-20261111/PSP-SDB/measure/</c> (s1-s5.txt, j1-j3.txt,
///     sdb-measure.txt, strings-&lt;build&gt;.txt, NOTES.md): measured from the data by scripts that share no code with
///     this reader.
/// </summary>
/// <remarks>
///     Cost: each load reads the whole pack and the boot file once for the names (13 to 216 MB a build); the
///     cross-build theory loads two builds a row.
/// </remarks>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionPspStringRecordsRetailTests
{
    /// <summary>The text of 01E0D3BC in 2007-4-27 (strings-2007-4-27.txt line 39).</summary>
    private const string HubText =
        "I need to get out of this place. I feel like I cannot protect my wife here. We're not getting any supplies!";

    /// <summary>
    ///     Per build: one string record per key, all in domain 0x70, every FormID of the build unique; the named keys
    ///     (an IdName) over the pack and the boot file; the entry records; the entries that carry a string. Keys: j1-j3.txt
    ///     J1|2006-6-9|String.db (1,059); NOTES.md lines 21 to 25 (1,167, 1,493, 1,496, 1,496, 1,894). Named: j1-j3.txt
    ///     J2|2006-6-9 (234); s1-s5.txt S2|&lt;build&gt; exactlyOneNameOverBoth, lines 85, 174, 289, 404, 519 (773, 907,
    ///     909, 909, 910). Entries: OblivionPspDiscRetailTests' inline data (64, 126, 137, 138, 138, 87). Names that
    ///     equal an entry's EditorID (the strings with an EditorIdNote): j1-j3.txt J2|2006-6-9|entries=64 (0); s1-s5.txt
    ///     S1|&lt;build&gt; namesEqualToAnEntryEditorId, lines 1, 2, 24, 48, 72 (0, 21, 23, 23, 12). Entries that carry
    ///     a string: the same counts, Inferred (one entry per such name; two entries whose EditorIDs are equal ignoring
    ///     case would both carry the string, and no measure line counts entries). Catches: a member other than the read one turned into records; names
    ///     from the pack only (694 / 808 / 810 / 810 / 783, m1-m7.txt M2); a FormID scheme that collides; StringKey on
    ///     entries no string names, or a case-sensitive match (2007-1-11's rhalta_1 and rhalta_7 entries, s1-s5.txt lines
    ///     15 and 21). Strings with TextEscaped (a backslash or a unit below 0x20 in the text): counted as lines of
    ///     strings-&lt;build&gt;.txt, one line per key, that show an escape of such a unit. 2006-6-9: 9 lines holding
    ///     "\n" (lines 700 to 708) and 1 line holding a raw tab (line 138), 10 keys, each at its own offset; j1-j3.txt J1
    ///     texts: no 0x0D, no backslash. Later builds: lines holding "\r", 3, 12, 12, 12, 17 (m1-m7.txt M4 the same per
    ///     text; sdb-measure.txt controls=0D only; no backslash). No line of the six files holds another unit below 0x20.
    ///     Catches: the field on every record, or never.
    /// </summary>
    [Theory]
    [InlineData("2006-6-9", 1059, 234, 64, 0, 10)]
    [InlineData("2006-11-21", 1167, 773, 126, 0, 3)]
    [InlineData("2007-1-11", 1493, 907, 137, 21, 12)]
    [InlineData("2007-1-31", 1496, 909, 138, 23, 12)]
    [InlineData("2007-2-1", 1496, 909, 138, 23, 12)]
    [InlineData("2007-4-27", 1894, 910, 87, 12, 17)]
    public async Task EveryBuild_GivesOneStringRecordPerKey(
        string build, int strings, int named, int entries, int entriesWithAString, int escaped)
    {
        var records = (await LoadAsync(build)).GenericRecords;

        var texts = Of(records, OblivionPspRecordSource.StringRecordType);
        var packEntries = Of(records, OblivionPspRecordSource.PackEntryRecordType);
        Assert.Equal(strings, texts.Count);
        Assert.Equal(entries, packEntries.Count);
        Assert.Equal(records.Count, records.Select(static record => record.FormId).Distinct().Count());
        Assert.All(texts, static record =>
            Assert.Equal(OblivionPspRecordSource.StringDomain, ClassicFormIdScheme.DomainOf(record.FormId)));
        Assert.Equal(named, texts.Count(static record => record.Fields.ContainsKey("IdName")));
        Assert.Equal(entriesWithAString, packEntries.Count(static record => record.Fields.ContainsKey("StringKey")));

        // S1 counts the NAMES that equal an entry's EditorID. Each is a string whose name was not taken (the same S1
        // and J2 lines: no name starts with Sdb_, no two names are equal ignoring case), so it carries EditorIdNote.
        Assert.Equal(entriesWithAString, texts.Count(static record => record.Fields.ContainsKey("EditorIdNote")));
        Assert.Equal(escaped, texts.Count(static record => record.Fields.ContainsKey("TextEscaped")));
    }

    /// <summary>
    ///     2007-4-27 as <c>show</c> finds records (the first flat record whose EditorID equals the request, ignoring case):
    ///     <c>hub2_malif_s1</c> is the string 0x70E0D3BC with the text of strings-2007-4-27.txt line 39 (its name in the
    ///     pack, NOTES.md line 95); <c>Sdb_000169C7</c> is "Rat Room." (line 1; no name of 5 or more characters,
    ///     s1-s5.txt line 520 S2p, j1-j3.txt line 248 J3); 0x70E7DA64 is <c>Sdb_7FE7DA64</c> with one 0x0D unit and no
    ///     FULL name, its TextEscaped a backslash and r (line 1894; j1-j3.txt line 247 J3), while the record of
    ///     Hub2_Malif_s1 has no TextEscaped; 0x703EA7BD is <c>skillup_restoration</c>, named by the boot file
    ///     only (s1-s5.txt line 522 S2b); and the bare key 0x000169C7 is no record. Catches: names from the pack only
    ///     (003EA7BD would be Sdb_003EA7BD), a FormID made from the whole key, a FULL name for a text that folds to
    ///     nothing.
    /// </summary>
    [Fact]
    public async Task Build20070427_ShowReachesTheStrings()
    {
        var collection = await LoadAsync("2007-4-27");
        var flat = RecordFlattener.Flatten(collection);
        var records = collection.GenericRecords;

        var hub = flat.First(static record =>
            string.Equals(record.EditorId, "hub2_malif_s1", StringComparison.OrdinalIgnoreCase));
        Assert.Equal((0x70E0D3BCu, OblivionPspRecordSource.StringRecordType), (hub.FormId, hub.Type));
        var hubRecord = records.Single(static record => record.FormId == 0x70E0D3BCu);
        Assert.Equal(HubText, hubRecord.Fields["Text"]);
        Assert.False(hubRecord.Fields.ContainsKey("TextEscaped"));

        var rat = flat.First(static record =>
            string.Equals(record.EditorId, "sdb_000169c7", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(0x700169C7u, rat.FormId);
        Assert.Equal("Rat Room.", rat.DisplayName);

        var carriageReturn = records.Single(static record => record.FormId == 0x70E7DA64u);
        Assert.Equal("Sdb_7FE7DA64", carriageReturn.EditorId);
        Assert.Equal("\r", carriageReturn.Fields["Text"]);
        Assert.Equal(1, carriageReturn.Fields["Length"]);
        Assert.Equal("\\r", carriageReturn.Fields["TextEscaped"]);
        Assert.Null(carriageReturn.FullName);

        var skill = records.Single(static record => record.FormId == 0x703EA7BDu);
        Assert.Equal("skillup_restoration", skill.EditorId);
        Assert.Equal("one stored name hashes to this key; found in the boot file (EBOOT.BIN)",
            skill.Fields["IdNameStatus"]);

        Assert.DoesNotContain(flat, static record => record.FormId == 0x000169C7u);
    }

    /// <summary>
    ///     2007-1-31: the key of the zone name <c>Rhalta_2</c> keeps its key EditorID, holds the name and names the entry
    ///     (s1-s5.txt line 40: 5CE6DEED, Rhalta_2, entry=Rhalta_2, "Rhalta Zone 2"). Catches: the name taken as the
    ///     EditorID, so that <c>show Rhalta_2</c> reaches the entry only.
    /// </summary>
    [Fact]
    public async Task Build20070131_TheZoneNameStaysTheEntrys()
    {
        var records = (await LoadAsync("2007-1-31")).GenericRecords;

        var text = records.Single(static record => record.FormId == 0x70E6DEEDu);
        Assert.Equal(OblivionPspRecordSource.StringRecordType, text.RecordType);
        Assert.Equal("Sdb_5CE6DEED", text.EditorId);
        Assert.Equal("Rhalta_2", text.Fields["IdName"]);
        Assert.Equal("Rhalta Zone 2", text.Fields["Text"]);
        Assert.Equal("the pack entry 'Rhalta_2' has this EditorID", text.Fields["EditorIdNote"]);
        Assert.Single(records, static record =>
            string.Equals(record.EditorId, "Rhalta_2", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    ///     An entry named like a string carries that string: s1-s5.txt lines 40 (2007-1-31 Rhalta_2), 25 (2007-1-31
    ///     CharTestFive, its name stored as chartestfive), 73 (2007-4-27 ARM_LIGHTELVEN, stored arm_lightelven) and 21
    ///     (2007-1-11 rhalta_7, stored Rhalta_7). Catches: a case-sensitive match (three of the four would carry nothing);
    ///     the string's key or text taken from another record.
    /// </summary>
    /// <param name="build">The build's date.</param>
    /// <param name="entry">The entry record's EditorID, as the pack spells it.</param>
    /// <param name="key">The string's key, as the record shows it.</param>
    /// <param name="text">The string's text (strings-&lt;build&gt;.txt).</param>
    [Theory]
    [InlineData("2007-1-31", "Rhalta_2", "0x5CE6DEED", "Rhalta Zone 2")]
    [InlineData("2007-1-31", "CharTestFive", "0x046E94A8", "Test Room Five")]
    [InlineData("2007-4-27", "ARM_LIGHTELVEN", "0x064A4F51", "Elven Armour")]
    [InlineData("2007-1-11", "rhalta_7", "0x5CE6DEF2", "Rhalta Zone 7")]
    public async Task EntriesNamedLikeAString_CarryIt(string build, string entry, string key, string text)
    {
        var records = (await LoadAsync(build)).GenericRecords;

        var record = records.Single(candidate => candidate.RecordType == OblivionPspRecordSource.PackEntryRecordType &&
                                                 string.Equals(candidate.EditorId, entry, StringComparison.Ordinal));
        Assert.Equal(key, record.Fields["StringKey"]);
        Assert.Equal(text, record.Fields["StringText"]);
    }

    /// <summary>
    ///     Two consecutive builds pair their strings by FormID, and the pairs are the keys (M1: no low-24 index mispairs,
    ///     m1-m7.txt M1 lines). Reader level, sdb-measure.txt lines 240 to 243: common, removed, added, common keys whose
    ///     text changed. What <c>diff</c> sees (it compares EditorID and the FULL name): the changed FULL names equal the
    ///     changed texts (s1-s5.txt S3 differentSummary, lines 665, 671, 673, 674), and equal FULL names with another
    ///     EditorID (S3 equalSummaryDifferentEditorId: 97, 1, 0, 216), measured by a script that applied this source's
    ///     EditorID rule (a name is not taken when it starts with Sdb_, is a pack entry's EditorID or an earlier string's
    ///     EditorID, each ignoring case). Catches: FormIDs that pair different keys, texts lost or altered between
    ///     builds, an EditorID rule other than the measured one.
    /// </summary>
    /// <param name="from">The earlier build.</param>
    /// <param name="to">The later build.</param>
    /// <param name="common">Keys in both.</param>
    /// <param name="removed">Keys only in the earlier build.</param>
    /// <param name="added">Keys only in the later build.</param>
    /// <param name="changedText">Common keys whose text changed.</param>
    /// <param name="sameNameOtherEditorId">Common keys with an equal FULL name and another EditorID.</param>
    [Theory]
    [InlineData("2006-11-21", "2007-1-11", 1162, 5, 331, 29, 97)]
    [InlineData("2007-1-11", "2007-1-31", 1493, 0, 3, 6, 1)]
    [InlineData("2007-1-31", "2007-2-1", 1496, 0, 0, 0, 0)]
    [InlineData("2007-2-1", "2007-4-27", 1486, 10, 408, 20, 216)]
    public async Task ConsecutiveBuilds_PairTheirStringsByKey(
        string from, string to, int common, int removed, int added, int changedText, int sameNameOtherEditorId)
    {
        var earlier = ByFormId((await LoadAsync(from)).GenericRecords);
        var later = ByFormId((await LoadAsync(to)).GenericRecords);

        var shared = earlier.Keys.Where(later.ContainsKey).ToList();
        Assert.Equal(common, shared.Count);
        Assert.Equal(removed, earlier.Count - shared.Count);
        Assert.Equal(added, later.Count - shared.Count);
        Assert.All(shared, formId => Assert.Equal(earlier[formId].Fields["Key"], later[formId].Fields["Key"]));
        Assert.Equal(changedText,
            shared.Count(formId => !Equals(earlier[formId].Fields["Text"], later[formId].Fields["Text"])));
        Assert.Equal(changedText,
            shared.Count(formId => !string.Equals(earlier[formId].FullName, later[formId].FullName, StringComparison.Ordinal)));
        Assert.Equal(sameNameOtherEditorId, shared.Count(formId =>
            string.Equals(earlier[formId].FullName, later[formId].FullName, StringComparison.Ordinal) &&
            !string.Equals(earlier[formId].EditorId, later[formId].EditorId, StringComparison.Ordinal)));
    }

    private static Dictionary<uint, GenericEsmRecord> ByFormId(List<GenericEsmRecord> records)
    {
        return Of(records, OblivionPspRecordSource.StringRecordType).ToDictionary(static record => record.FormId);
    }

    private static List<GenericEsmRecord> Of(List<GenericEsmRecord> records, string recordType)
    {
        return records.Where(record => record.RecordType == recordType).ToList();
    }

    /// <summary>The build's records as the analyzer gives them, or a skip naming the build that is not staged.</summary>
    private static async Task<RecordCollection> LoadAsync(string build)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.OblivionPspBuild(build);
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage($"Oblivion PSP build '{build}'"));
        using var result = await ClassicGameAnalyzer.LoadAsync(root, TestContext.Current.CancellationToken);
        return result.Records;
    }
}
