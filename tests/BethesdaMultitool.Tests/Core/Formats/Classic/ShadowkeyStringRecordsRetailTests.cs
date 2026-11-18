using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Vfs;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Opt-in checks (<c>RUN_BUCKET_B=1</c>) of the Shadowkey string records (<c>STXT</c>) on the retail application
///     directory, mounted through <see cref="LooseFileSystem" /> as <c>ShadowkeyRecordSourceRetailTests</c> mounts it.
///     Every expected value is a measurement of the six retail tables by a census script that shares no code with the
///     reader, under <c>TestOutput/mobile-20261111/SK-DIALOGUE/measure/</c>: strings-picked.txt (M1),
///     strings-languages.txt (R5) and strings-eng.tsv (line n + 1 holds id n). Non-ASCII letters are written as their
///     code points (the measure file escapes them as <c>\xNN</c>, the code point NN).
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class ShadowkeyStringRecordsRetailTests
{
    /// <summary>The four empty English entries (strings-languages.txt line 2).</summary>
    private static readonly int[] EmptyEnglishIds = [1964, 2262, 2263, 3297];

    /// <summary>fre id 0, "VOUS \xcaTES MORT." (strings-languages.txt line 15).</summary>
    private static readonly string FrenchDead = "VOUS " + (char)0xCA + "TES MORT.";

    /// <summary>fre id 14, "Non nomm\xe9" (strings-languages.txt line 16).</summary>
    private static readonly string FrenchUnnamed = "Non nomm" + (char)0xE9;

    /// <summary>fre id 4081, "Jeu termin\xe9 par l'h\xf4te" (strings-languages.txt line 18).</summary>
    private static readonly string FrenchTerminated = "Jeu termin" + (char)0xE9 + " par l'h" + (char)0xF4 + "te";

    /// <summary>spa id 0, "EST\xc1S MUERTO." (strings-languages.txt line 33).</summary>
    private static readonly string SpanishDead = "EST" + (char)0xC1 + "S MUERTO.";

    /// <summary>spa id 4081, "Juego terminada por el anfitri\xf3n" (strings-languages.txt line 36).</summary>
    private static readonly string SpanishTerminated = "Juego terminada por el anfitri" + (char)0xF3 + "n";

    /// <summary>
    ///     One record per English entry: 4,082 (strings-picked.txt line 1; strings-languages.txt line 2), each in domain
    ///     0x78 with the entry's 0-based id as its index and <c>String</c> plus four digits as its EditorID. Catches: ids
    ///     1-based or shifted; another domain. (A count read as 16 bits also gives 4,082 here, the high half being 0: the
    ///     synthetic 65,537-entry case catches that.)
    /// </summary>
    [Fact]
    public void TheEnglishTableBecomesOneRecordPerEntryKeyedByItsId()
    {
        var strings = Strings(Populate());

        Assert.Equal(4082, strings.Count);
        Assert.All(strings, r =>
        {
            Assert.Equal((byte)0x78, ClassicFormIdScheme.DomainOf(r.FormId));
            Assert.Equal((int)ClassicFormIdScheme.IndexOf(r.FormId), r.Fields["Id"]);
        });
        Assert.Equal("String0000", ById(strings, 0).EditorId);
        Assert.Equal("String4081", ById(strings, 4081).EditorId);
        Assert.Equal("YOU ARE DEAD.", strings.Single(r => r.FormId == 0x78000000u).Fields["Text"]);
    }

    /// <summary>
    ///     The English texts at measured ids: 0 "YOU ARE DEAD." (strings-languages.txt line 3), 14 "Unnamed", 179
    ///     "-----", 182 "More", 4077 "Accept", 4078 "Back" (strings-picked.txt lines 6, 8, 9, 20, 21), 32 "Assassin"
    ///     (strings-eng.tsv line 33), 4081 "Game terminated by the host " with its trailing space (strings-languages.txt
    ///     line 6; strings-eng.tsv line 4082). Catches: a table shifted by one entry, which would read id 14 as "default"
    ///     (strings-eng.tsv line 14) and leave 4081 without a text; a trimmed text.
    /// </summary>
    [Fact]
    public void TheEnglishTextsSitAtTheirMeasuredIds()
    {
        var strings = Strings(Populate());

        Assert.Equal("YOU ARE DEAD.", ById(strings, 0).Fields["Text"]);
        Assert.Equal("Unnamed", ById(strings, 14).Fields["Text"]);
        Assert.Equal("Assassin", ById(strings, 32).Fields["Text"]);
        Assert.Equal("-----", ById(strings, 179).Fields["Text"]);
        Assert.Equal("More", ById(strings, 182).Fields["Text"]);
        Assert.Equal("Accept", ById(strings, 4077).Fields["Text"]);
        Assert.Equal("Back", ById(strings, 4078).Fields["Text"]);
        Assert.Equal("Game terminated by the host ", ById(strings, 4081).Fields["Text"]);
        Assert.Equal("Game terminated by the host", ById(strings, 4081).FullName);
        Assert.Equal("-----", ById(strings, 179).FullName);
    }

    /// <summary>
    ///     Each language's own text of an id (strings-languages.txt lines 15 to 18, 21 to 24, 27 to 30, 33 to 36), and how
    ///     often each equals the English (lines 39 to 42: fre 234, ger 168, ita 228, spa 196; four different numbers, so a
    ///     swap of two tables fails); the UK table equals the English entry for entry (line 38), so no record carries
    ///     TextEuk. Catches: two languages swapped; a language read through the English; euk shown on every record.
    /// </summary>
    [Fact]
    public void EachLanguageGivesItsOwnTextOfAnId()
    {
        var strings = Strings(Populate());

        var dead = ById(strings, 0);
        Assert.Equal(FrenchDead, dead.Fields["TextFre"]);
        Assert.Equal("IHR SEID TOT.", dead.Fields["TextGer"]);
        Assert.Equal("SEI MORTO", dead.Fields["TextIta"]);
        Assert.Equal(SpanishDead, dead.Fields["TextSpa"]);

        var unnamed = ById(strings, 14);
        Assert.Equal(FrenchUnnamed, unnamed.Fields["TextFre"]);
        Assert.Equal("Unbenannt", unnamed.Fields["TextGer"]);
        Assert.Equal("Senza nome", unnamed.Fields["TextIta"]);
        Assert.Equal("Sin nombre", unnamed.Fields["TextSpa"]);

        var separator = ById(strings, 179);
        Assert.Equal("-----", separator.Fields["TextFre"]);
        Assert.Equal("-----", separator.Fields["TextGer"]);
        Assert.Equal("-----", separator.Fields["TextIta"]);
        Assert.Equal("-----", separator.Fields["TextSpa"]);
        Assert.Equal("fre, ger, ita, spa", separator.Fields["SameAsEnglish"]);

        var terminated = ById(strings, 4081);
        Assert.Equal(FrenchTerminated, terminated.Fields["TextFre"]);
        Assert.Equal("Der Gastgeber hat das Spiel beendet ", terminated.Fields["TextGer"]);
        Assert.Equal("Gioco terminato dall'host", terminated.Fields["TextIta"]);
        Assert.Equal(SpanishTerminated, terminated.Fields["TextSpa"]);

        Assert.Equal(234, CountSameAsEnglish(strings, "fre"));
        Assert.Equal(168, CountSameAsEnglish(strings, "ger"));
        Assert.Equal(228, CountSameAsEnglish(strings, "ita"));
        Assert.Equal(196, CountSameAsEnglish(strings, "spa"));
        Assert.All(strings, r => Assert.False(r.Fields.ContainsKey("TextEuk")));
    }

    /// <summary>
    ///     The empty English entries 1964, 2262, 2263 and 3297 (strings-languages.txt line 2; strings-eng.tsv lines 1965,
    ///     2263, 2264, 3298) and the blank 714, one space (strings-eng.tsv line 715), keep their texts and have no FULL
    ///     name; French is also empty at 714 (line 14), Italian at 714, 2335 and 2560 (line 26). The longest English text
    ///     is 241 code units (strings-picked.txt line 4; strings-languages.txt line 2). Catches: a FULL name of "" for an
    ///     empty entry; dropped empty entries; a trimmed text; a length counting the terminator (242).
    /// </summary>
    [Fact]
    public void TheEmptyEntriesKeepTheirTextsAndTheLongestIs241CodeUnits()
    {
        var strings = Strings(Populate());

        foreach (var id in EmptyEnglishIds)
        {
            var record = ById(strings, id);
            Assert.Equal("", record.Fields["Text"]);
            Assert.Equal(0, record.Fields["Length"]);
            Assert.Null(record.FullName);
        }

        var blank = ById(strings, 714);
        Assert.Equal(" ", blank.Fields["Text"]);
        Assert.Null(blank.FullName);
        Assert.Equal("", blank.Fields["TextFre"]);
        Assert.Equal("", blank.Fields["TextIta"]);
        Assert.Equal("", ById(strings, 2335).Fields["TextIta"]);
        Assert.Equal("", ById(strings, 2560).Fields["TextIta"]);

        Assert.Equal(241, strings.Max(r => (int)r.Fields["Length"]!));
    }

    /// <summary>
    ///     No string record's EditorID equals another record's EditorID, ignoring case (so <c>show</c>, which takes the
    ///     first record whose EditorID matches ignoring case, reaches every string). NOT MEASURED: the R1 measurement
    ///     (editor-ids.txt) covered the script and menu EditorIDs only; this test's first real-data run decides, and a
    ///     failure is investigated, never bent.
    /// </summary>
    [Fact]
    public void NoStringEditorIdEqualsAnotherRecordsIgnoringCase()
    {
        var records = Populate();
        var strings = Strings(records);
        var others = new HashSet<string>(
            records.Where(r => r.RecordType != ShadowkeyRecordSource.StringRecordType && r.EditorId is not null)
                .Select(r => r.EditorId!),
            StringComparer.OrdinalIgnoreCase);

        Assert.Empty(strings.Where(r => others.Contains(r.EditorId!)).Select(r => r.EditorId));
        Assert.Equal(strings.Count, strings.Select(r => r.EditorId).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    private static List<GenericEsmRecord> Populate()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Travels.ShadowkeyRoot();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Shadowkey (N-Gage) application directory"));
        Assert.SkipWhen(
            !File.Exists(Path.Combine(root, "stringtable.eng")),
            RealAssetPaths.SkipMessage("Shadowkey string tables"));

        var records = new RecordCollection();
        using var install = new LooseFileSystem(root);
        ShadowkeyRecordSource.Populate(install, records, TestContext.Current.CancellationToken);
        return records.GenericRecords;
    }

    private static List<GenericEsmRecord> Strings(List<GenericEsmRecord> records)
    {
        return records.Where(r => r.RecordType == ShadowkeyRecordSource.StringRecordType).ToList();
    }

    private static GenericEsmRecord ById(List<GenericEsmRecord> strings, int id)
    {
        return strings.Single(r => (int)r.Fields["Id"]! == id);
    }

    private static int CountSameAsEnglish(List<GenericEsmRecord> strings, string language)
    {
        return strings.Count(r => r.Fields.TryGetValue("SameAsEnglish", out var value)
                                  && ((string)value!).Split(", ").Contains(language, StringComparer.Ordinal));
    }
}
