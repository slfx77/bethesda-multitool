using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Tes3;

/// <summary>
///     Morrowind's Windows-1252 text on the retail masters. Every expected count was measured on the stored bytes by
///     the stager's own reader on November 17, 2026 (TestOutput/matrix-plan-20261116/MW-TEXT-ENCODING/measure:
///     census.py, out-census2.txt): the string subrecords holding a byte above 0x7F, by record type. Before the change
///     every one of them read '?' for those bytes, so each count below was 0 and each named text missed.
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Tes3TextEncodingRetailTests
{
    /// <summary>
    ///     Morrowind.esm (Steam): 122 book texts, 1 response, 3 names, 3 ids and 1 script source hold such a character,
    ///     with 3,567 opening and 3,472 closing curly quotes, 38 soft hyphens and 1 i with diaeresis in the books; and
    ///     the three records the reviewer named read as stored.
    /// </summary>
    [Fact]
    public async Task MorrowindReadsItsTextAsStored()
    {
        var master = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var records = (await RealAssetEsmCache.LoadAsync(master, TestContext.Current.CancellationToken)).Records;

        Assert.Equal(new Census(122, 1, 0, 3, 3, 1), Census.Of(records));
        var books = string.Concat(Texts(records, "BOOK", "TEXT.Text"));
        Assert.Equal(3567, books.Count(c => c == '\x201C'));
        Assert.Equal(3472, books.Count(c => c == '\x201D'));
        Assert.Equal(38, books.Count(c => c == '\x00AD'));
        Assert.Single(books, c => c == '\x00EF');

        AssertNamedRecords(records);
        Assert.Contains("parents\x2019 barn", Field(Record(records, "SCPT", "vampdreamScript"), "SCTX.Script Source"));
    }

    /// <summary>Tribunal.esm: 6 book texts, 2 responses, 1 result text ("naive" with 0xEF), 1 script source.</summary>
    [Fact]
    public async Task TribunalReadsItsTextAsStored()
    {
        var records = await BesideMasterAsync("Tribunal.esm");

        Assert.Equal(new Census(6, 2, 1, 0, 0, 1), Census.Of(records));
        Assert.Contains("na\x00EFve", Field(Info(records, "1187137271959419233"), "BNAM.ResultScript"));
    }

    /// <summary>Bloodmoon.esm: 2 book texts, 40 responses (0x92 and 0xE9), 1 script source.</summary>
    [Fact]
    public async Task BloodmoonReadsItsTextAsStored()
    {
        var records = await BesideMasterAsync("Bloodmoon.esm");

        Assert.Equal(new Census(2, 40, 0, 0, 0, 1), Census.Of(records));
        Assert.Contains("prot\x00E9g\x00E9", Field(Info(records, "119216989599615869"), "NAME.value"));
    }

    /// <summary>
    ///     The Xbox masters store the same code page: the 2002 master holds Steam's counts, the GOTY master its merged
    ///     ones (124 books, 43 responses, 3 scripts; no result text: its copy of the Tribunal line differs), and the
    ///     three named records read alike (out-census2.txt F: 129 of 130 high-byte strings byte-identical between
    ///     Steam and the 2002 master, 130 of 130 with GOTY, none that read alike as ASCII yet differ).
    /// </summary>
    [Fact]
    public async Task TheXboxMastersReadTheSameText()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var original = RealAssetPaths.Consoles.MorrowindXboxBuild();
        var goty = RealAssetPaths.Consoles.MorrowindXboxGotyBuild();
        Assert.SkipWhen(original is null || goty is null, RealAssetPaths.SkipMessage("The Morrowind Xbox builds"));

        var first = (await RealAssetEsmCache.LoadAsync(Path.Combine(original, "Data Files", "Morrowind.esm"),
            TestContext.Current.CancellationToken)).Records;
        Assert.Equal(new Census(122, 1, 0, 3, 3, 1), Census.Of(first));
        AssertNamedRecords(first);

        var merged = (await RealAssetEsmCache.LoadAsync(Path.Combine(goty, "Data Files", "Morrowind.esm"),
            TestContext.Current.CancellationToken)).Records;
        Assert.Equal(new Census(124, 43, 0, 3, 3, 3), Census.Of(merged));
        AssertNamedRecords(merged);
    }

    private static void AssertNamedRecords(RecordCollection records)
    {
        Assert.Equal("Wulfharth\x2019s Cups", Record(records, "SPEL", "wulfharth\x2019s cups").FullName);
        Assert.Equal("Yat\x00FAr gro-Shak", Record(records, "NPC_", "yat\x00FAr gro-shak").FullName);
        var book = Record(records, "BOOK", "BookSkill_Enchant1");
        Assert.Contains("<BR>\r\n<BR>\r\n\x201CIt was, and", Field(book, "TEXT.Text"));
        Assert.Contains("\x201CIt was, and", book.DecodedTree!.Single(node => node.Signature == "TEXT").Value);
    }

    private static async Task<RecordCollection> BesideMasterAsync(string fileName)
    {
        var master = RealAssetPaths.Masters.Morrowind();
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Morrowind.esm"));
        var path = Path.Combine(Path.GetDirectoryName(master)!, fileName);
        Assert.SkipWhen(!File.Exists(path), RealAssetPaths.SkipMessage(fileName));
        return (await RealAssetEsmCache.LoadAsync(path, TestContext.Current.CancellationToken)).Records;
    }

    private static GenericEsmRecord Record(RecordCollection records, string type, string editorId)
    {
        return records.GenericRecords.Single(record => record.RecordType == type &&
                                                       string.Equals(record.EditorId, editorId,
                                                           StringComparison.OrdinalIgnoreCase));
    }

    private static GenericEsmRecord Info(RecordCollection records, string id)
    {
        return Record(records, "INFO", id);
    }

    private static string Field(GenericEsmRecord record, string key)
    {
        return Assert.IsType<string>(record.Fields[key]);
    }

    private static IEnumerable<string> Texts(RecordCollection records, string type, string key)
    {
        return records.GenericRecords
            .Where(record => record.RecordType == type)
            .Select(record => record.Fields.TryGetValue(key, out var value) ? value as string ?? "" : "");
    }

    private static bool HasNonAscii(string? text)
    {
        return text is not null && text.Any(c => c > '\x007F');
    }

    /// <summary>
    ///     The records whose text holds a character above U+007F: book texts, INFO responses, INFO result texts, names
    ///     and ids (every type but INFO, whose name is a response preview and whose id is digits), script sources.
    /// </summary>
    private sealed record Census(int Books, int Responses, int Results, int Names, int Ids, int Scripts)
    {
        internal static Census Of(RecordCollection records)
        {
            var others = records.GenericRecords.Where(record => record.RecordType != "INFO").ToList();
            return new Census(
                Texts(records, "BOOK", "TEXT.Text").Count(HasNonAscii),
                Texts(records, "INFO", "NAME.value").Count(HasNonAscii),
                Texts(records, "INFO", "BNAM.ResultScript").Count(HasNonAscii),
                others.Count(record => HasNonAscii(record.FullName)),
                others.Count(record => HasNonAscii(record.EditorId)),
                Texts(records, "SCPT", "SCTX.Script Source").Count(HasNonAscii));
        }
    }
}
