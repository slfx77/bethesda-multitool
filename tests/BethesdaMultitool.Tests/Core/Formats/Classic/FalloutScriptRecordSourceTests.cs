using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Classic.FalloutRecordFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The script records of a Fallout install (F12-SCRIPT-RECORDS, FalloutScriptRecordSource and
///     FalloutScriptRecordIds) over the fixture install: one per compiled script, one per name SCRIPTS.LST gives that
///     no layer ships, each with its FormID from the list (the first line's list number) or its stem's hash, its lines
///     as stored and its bytes.
/// </summary>
public sealed class FalloutScriptRecordSourceTests
{
    private const string Type = FalloutScriptRecordSource.RecordType;

    [Fact]
    public void AListedScriptTakesItsFirstLinesListNumber()
    {
        // Test is line 0, list 1; Twin stands on lines 2 and 3 and takes list 3. Near misses: the 0-based line as the
        // index (Test 0x56000000), Twin's last line (0x56000004), or a record per line (two Twin records).
        var records = F.Records();

        Assert.Equal(0x56000001u, F.Record(records, Type, "Test").FormId);
        Assert.Equal(0x56000002u, F.Record(records, Type, "Quiet").FormId);
        Assert.Equal(0x56000003u, F.Record(records, Type, "Twin").FormId);
        Assert.Equal(0x56000005u, F.Record(records, Type, "Gone").FormId);
        Assert.DoesNotContain(records.GenericRecords, record => record.FormId is 0x56000000u or 0x56000004u);
        Assert.Equal("a tester", F.Record(records, Type, "Test").FullName);
        Assert.Equal("another tester", F.Record(records, Type, "Twin").FullName);
    }

    [Fact]
    public void AScriptNoLineNamesTakesItsStemsHashAndNoName()
    {
        // STRAY's stem hashes to 0x71B83F at 23 bits (tools/m2_collisions.py); the unlisted bit makes it 0xF1B83F.
        // Near miss: the hash without the bit could meet a list number's index.
        var stray = F.Record(F.Records(), Type, "STRAY");

        Assert.Equal(0x56F1B83Fu, stray.FormId);
        Assert.Null(stray.FullName);
        Assert.False(stray.Fields.ContainsKey(FalloutScriptRecordSource.ListLinesField));
    }

    [Fact]
    public void TwoUnlistedStemsOfOneHashEachKeepARecord()
    {
        // U3385 and U5383 both hash to 0x41B884: the first in stem order keeps it, the second takes the next free index
        // and says whose hash it met. Near misses: one record for both, or two records of one FormID.
        var records = F.Records();
        var first = F.Record(records, Type, "U3385");
        var second = F.Record(records, Type, "U5383");
        var scripts = records.GenericRecords.Where(record => record.RecordType == Type).ToList();

        Assert.Equal(0x56C1B884u, first.FormId);
        Assert.Equal(0x56C1B885u, second.FormId);
        Assert.False(first.Fields.ContainsKey(FalloutScriptRecordSource.IdCollidesWithField));
        Assert.Equal("U3385", second.Fields[FalloutScriptRecordSource.IdCollidesWithField]);
        Assert.Equal(scripts.Count, scripts.Select(record => record.FormId).Distinct().Count());
        Assert.Equal(7, scripts.Count);
    }

    [Fact]
    public void ANameNoLayerShipsIsARecordWithItsLine()
    {
        // Gone.int stands on line 4 and no layer holds it: its record keeps the line, says it is not shipped and has
        // no bytes. Near miss: no record, so list 5's line would be missing from the list read back from the records.
        var gone = F.Record(F.Records(), Type, "Gone");

        Assert.False(Assert.IsType<bool>(gone.Fields[FalloutScriptRecordSource.ShippedField]));
        Assert.Equal(@"SCRIPTS\Gone.INT", gone.Fields[FalloutScriptRecordSource.FileField]);
        Assert.Equal("4: Gone.int ; never shipped # map_init", gone.Fields[FalloutScriptRecordSource.ListLinesField]);
        Assert.Null(FalloutScriptRecordSource.CodeOf(gone));
        Assert.False(gone.Fields.ContainsKey(FalloutScriptRecordSource.LayerField));
        Assert.Equal("never shipped", gone.FullName);
    }

    [Fact]
    public void AShippedScriptKeepsItsBytesLayerAndLines()
    {
        // The bytes are the file's, unchanged; both of Twin's lines are kept as stored, each with its 0-based place.
        var records = F.Records();
        var test = F.Record(records, Type, "Test");
        var twin = F.Record(records, Type, "Twin");

        Assert.Equal(FalloutDialogueViewFixtures.TestScript(), FalloutScriptRecordSource.CodeOf(test));
        Assert.Equal(FalloutDialogueViewFixtures.TestScript().Length,
            test.Fields[FalloutScriptRecordSource.BytesField]);
        Assert.Equal("memory", test.Fields[FalloutScriptRecordSource.LayerField]);
        Assert.Equal(@"SCRIPTS\TEST.INT", test.Fields[FalloutScriptRecordSource.FileField]);
        Assert.False(test.Fields.ContainsKey(FalloutScriptRecordSource.ShippedField));
        Assert.Equal("2: Twin.int ; another tester # local_vars=2\n3: Twin.int ; the same again",
            twin.Fields[FalloutScriptRecordSource.ListLinesField]);
        Assert.Equal([(2, "Twin.int ; another tester # local_vars=2"), (3, "Twin.int ; the same again")],
            FalloutScriptRecordSource.ListLinesOf(twin));
        Assert.Equal("TEST", FalloutScriptRecordSource.StemOf(test));
    }

    [Fact]
    public void TheListReadBackFromTheRecordsAnswersAsTheFile()
    {
        // Every list number names the same line, stem and message file in the list the records give back as in the
        // file. Control: the lines of the SHIPPED scripts alone miss Gone's, so list 5 names nothing there.
        var records = F.Records();
        var file = FalloutScriptList.Parse(Encoding.Latin1.GetBytes(F.List));
        var fromRecords = FalloutScriptList.FromLines(FalloutScriptRecordSource.ListLinesOf(records));
        var shippedOnly = FalloutScriptList.FromLines(records.GenericRecords
            .Where(record => record.RecordType == Type &&
                             !record.Fields.ContainsKey(FalloutScriptRecordSource.ShippedField))
            .SelectMany(record => FalloutScriptRecordSource.ListLinesOf(record)));

        Assert.Equal(file.Entries, fromRecords.Entries);
        for (var list = 1; list <= 6; list++)
        {
            Assert.Equal(file.EntryForList(list), fromRecords.EntryForList(list));
            Assert.Equal(file.MessageFileFor(list), fromRecords.MessageFileFor(list));
        }

        Assert.Equal([2, 3], fromRecords.LinesOf("TWIN").Select(line => line.Line));
        Assert.False(fromRecords.IsListed("STRAY"));
        Assert.NotNull(file.EntryForList(5));
        Assert.Null(shippedOnly.EntryForList(5));
    }

    [Fact]
    public void TheInstallBoundOmitsTheLaterScriptsBytes()
    {
        // The scripts are read in stem order (QUIET first); with a bound of QUIET's size the next script's bytes pass
        // it and are not kept, its size still said. Near miss: a bound checked per script keeps every one.
        var quiet = F.Quiet().Length;
        var records = new RecordCollection { Game = BethesdaGame.Fallout2 };
        using var files = F.Files();
        using (var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files))
        {
            FalloutScriptRecordSource.Populate(install, records, quiet, TestContext.Current.CancellationToken);
        }

        var stray = F.Record(records, Type, "STRAY");
        Assert.NotNull(FalloutScriptRecordSource.CodeOf(F.Record(records, Type, "Quiet")));
        Assert.Null(FalloutScriptRecordSource.CodeOf(stray));
        Assert.Equal(nameof(FalloutScriptRecordSource.CodeOmission.InstallBound),
            stray.Fields[FalloutScriptRecordSource.CodeOmittedField]);
        Assert.Equal(F.Hello().Length, stray.Fields[FalloutScriptRecordSource.BytesField]);
    }

    [Fact]
    public void TheDialogueLinkIsNoRecordId()
    {
        // A script's dialogue link is its index in domain 0xFE, which no Fallout record takes; the populate rule
        // holds for the two games only, before the tab is populated, and for a link only. Near misses: the record's
        // own FormID routed to the Dialogue tab (every link to the record would leave the Records tab), or the rule
        // for New Vegas.
        var link = FalloutScriptRecordIds.DialogueLinkOf(0x56000001u);

        Assert.Equal(0xFE000001u, link);
        Assert.True(FalloutScriptRecordIds.IsDialogueLink(link));
        Assert.False(FalloutScriptRecordIds.IsDialogueLink(0x56000001u));
        Assert.DoesNotContain(F.Records().GenericRecords, record => record.FormId >> 24 == 0xFE);
        Assert.True(FalloutScriptRecordIds.OpensBeforePopulate(BethesdaGame.Fallout2, false, link));
        Assert.True(FalloutScriptRecordIds.OpensBeforePopulate(BethesdaGame.Fallout1, false, link));
        Assert.False(FalloutScriptRecordIds.OpensBeforePopulate(BethesdaGame.Fallout2, true, link));
        Assert.False(FalloutScriptRecordIds.OpensBeforePopulate(BethesdaGame.FalloutNewVegas, false, link));
        Assert.False(FalloutScriptRecordIds.OpensBeforePopulate(BethesdaGame.Fallout2, false, 0x56000001u));
        Assert.False(FalloutScriptRecordIds.OpensBeforePopulate(null, false, link));
    }
}
