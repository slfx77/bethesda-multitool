using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Classic.FalloutRecordFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The load the app runs for a Fallout 2 install (ClassicGameAnalyzer's Fallout arm, FalloutInstallRecords) over a
///     synthetic install on disk: the three markers (<c>master.dat</c> and <c>critter.dat</c> as empty DAT2 archives,
///     a 12-byte tree of no files and its footer, and an empty <c>FALLOUT2.EXE</c>), and under the loose <c>data</c>
///     folder the fixture's SCRIPTS.LST, two scripts and one DIALOG message file (F12-SCRIPT-RECORDS).
/// </summary>
public sealed class FalloutInstallRecordsTests : IDisposable
{
    /// <summary>A DAT2 of no files: a tree holding the count 0, then the footer (tree size 4, file size 12).</summary>
    private static readonly byte[] EmptyDat2 = [0, 0, 0, 0, 4, 0, 0, 0, 12, 0, 0, 0];

    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("bmt-fallout-install-records-");

    [Fact]
    public async Task TheAppsLoadHoldsTheScriptAndMessageFileRecords()
    {
        // TEST and STRAY ship; SCRIPTS.LST also names Quiet, Twin and Gone, which no layer ships, so five script
        // records; DIALOG\Test.MSG is the one message-file record. The Layer is the loose folder's name, never its
        // host path. Near miss: the Fallout arm before this package (the prototypes alone) loads no FSCR or FMSG.
        var cancellationToken = TestContext.Current.CancellationToken;
        await File.WriteAllBytesAsync(Path.Combine(_root.FullName, "master.dat"), EmptyDat2, cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(_root.FullName, "critter.dat"), EmptyDat2, cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(_root.FullName, "FALLOUT2.EXE"), [], cancellationToken);
        var data = _root.CreateSubdirectory("data");
        var scripts = data.CreateSubdirectory("SCRIPTS");
        await File.WriteAllBytesAsync(Path.Combine(scripts.FullName, "SCRIPTS.LST"), Encoding.Latin1.GetBytes(F.List),
            cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(scripts.FullName, "TEST.INT"),
            FalloutDialogueViewFixtures.TestScript(), cancellationToken);
        await File.WriteAllBytesAsync(Path.Combine(scripts.FullName, "STRAY.INT"), F.Hello(), cancellationToken);
        var dialog = data.CreateSubdirectory(Path.Combine("TEXT", "ENGLISH", "DIALOG"));
        await File.WriteAllBytesAsync(Path.Combine(dialog.FullName, "Test.MSG"),
            Encoding.Latin1.GetBytes(FalloutDialogueViewFixtures.Messages), cancellationToken);

        using var result = await ClassicGameAnalyzer.LoadAsync(_root.FullName, cancellationToken);
        var records = result.Records;

        Assert.Equal(BethesdaGame.Fallout2, records.Game);
        Assert.Equal(["Gone", "Quiet", "STRAY", "Test", "Twin"],
            records.GenericRecords.Where(record => record.RecordType == FalloutScriptRecordSource.RecordType)
                .Select(record => record.EditorId).Order(StringComparer.Ordinal));
        var test = F.Record(records, FalloutScriptRecordSource.RecordType, "Test");
        Assert.Equal(0x56000001u, test.FormId);
        Assert.Equal("data", test.Fields[FalloutScriptRecordSource.LayerField]);
        Assert.Equal(FalloutDialogueViewFixtures.TestScript(), FalloutScriptRecordSource.CodeOf(test));
        Assert.Equal(0x56F1B83Fu, F.Record(records, FalloutScriptRecordSource.RecordType, "STRAY").FormId);
        var gone = F.Record(records, FalloutScriptRecordSource.RecordType, "Gone");
        Assert.False(Assert.IsType<bool>(gone.Fields[FalloutScriptRecordSource.ShippedField]));
        var message = Assert.Single(records.GenericRecords,
            record => record.RecordType == FalloutMessageRecordSource.RecordType);
        Assert.Equal(("DIALOG_Test", 0x5711E313u), (message.EditorId, message.FormId));
    }

    /// <inheritdoc />
    public void Dispose() => _root.Delete(recursive: true);
}
