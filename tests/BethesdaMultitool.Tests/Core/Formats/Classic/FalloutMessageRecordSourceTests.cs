using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Fallout;
using Xunit;
using F = BethesdaMultitool.Tests.Core.Formats.Classic.FalloutRecordFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     The message-file records of a Fallout install (F12-SCRIPT-RECORDS, FalloutMessageRecordSource): one per .MSG
///     file of a folder under TEXT\ENGLISH, the owner's per-file answer of November 23, 2026; every entry a field in
///     file order, a repeated number's every copy kept, a speech field apart from its text.
/// </summary>
public sealed class FalloutMessageRecordSourceTests
{
    private const string Type = FalloutMessageRecordSource.RecordType;

    [Fact]
    public void OneRecordPerMessageFileOfAFolder()
    {
        // DIALOG\Test.MSG, DIALOG\Twin.MSG and GAME\Stuff.MSG; never DIALOG\SUB\Deep.MSG (a folder too deep) or
        // DIALOG\Notes.TXT. DIALOG/Test hashes to 0x11E313 at 24 bits (tools/m2_collisions.py).
        var records = F.Records();
        var files = records.GenericRecords.Where(record => record.RecordType == Type).ToList();
        var test = F.Record(records, Type, "DIALOG_Test");

        Assert.Equal(["DIALOG_Test", "DIALOG_Twin", "GAME_Stuff"], files.Select(record => record.EditorId));
        Assert.Equal(0x5711E313u, test.FormId);
        Assert.Equal("Test.MSG", test.FullName);
        Assert.Equal(@"TEXT\ENGLISH\DIALOG\Test.MSG", test.Fields[FalloutMessageRecordSource.FileField]);
        Assert.Equal("DIALOG", test.Fields[FalloutMessageRecordSource.FolderField]);
        Assert.Equal("GAME", F.Record(records, Type, "GAME_Stuff").Fields[FalloutMessageRecordSource.FolderField]);
    }

    [Fact]
    public void EveryEntryIsAFieldInFileOrderWithEveryCopy()
    {
        // Twin.MSG: 100, 101 (speech tw_101), 100 again, 102. Near misses: a lookup by number keeps one 100 ("One"
        // lost); the speech field folded into the text, which a text beginning with a bracket would then be misread as.
        var twin = F.Record(F.Records(), Type, "DIALOG_Twin");
        var entryKeys = twin.Fields.Keys.Where(key => char.IsAsciiDigit(key[0])).ToList();

        Assert.Equal(["100", "101", "101 speech", "100 (2nd)", "102"], entryKeys);
        Assert.Equal("One", twin.Fields["100"]);
        Assert.Equal("One again", twin.Fields["100 (2nd)"]);
        Assert.Equal("tw_101", twin.Fields["101 speech"]);
        Assert.Equal("[laughs] Hi", twin.Fields["102"]);
        Assert.False(twin.Fields.ContainsKey("102 speech"));
        Assert.Equal(4, twin.Fields[FalloutMessageRecordSource.EntriesField]);
        Assert.Equal("100", twin.Fields[FalloutMessageRecordSource.RepeatedNumbersField]);
        Assert.Equal(1, twin.Fields[FalloutMessageRecordSource.SpeechEntriesField]);
    }

    [Fact]
    public void TheEntriesReadBackGiveTheFilesLookup()
    {
        // The record's entries read back are the file's, in order; the lookup over them takes the last copy of 100,
        // as the file's own does. Near miss: a lookup that keeps the first copy ("One").
        var twin = F.Record(F.Records(), Type, "DIALOG_Twin");
        var bytes = Encoding.Latin1.GetBytes(F.TwinMessages);
        var file = FalloutMessageFile.Parse(bytes, "Twin.MSG");

        var entries = FalloutMessageRecordSource.EntriesOf(twin);
        var lookup = FalloutMessageRecordSource.MessagesOf(twin);

        Assert.Equal(FalloutMessageFile.ReadEntries(bytes), entries);
        Assert.Equal("One again", lookup.Find(100));
        Assert.Equal(file.Count, lookup.Count);
        Assert.Equal(file.DuplicateIds, lookup.DuplicateIds);
        Assert.Equal(new FalloutMessageEntry(101, "tw_101", "Two"), entries[1]);
    }

    [Fact]
    public void AFolderTheLayerSpellsInLowerCaseNamesTheRecordInUpperCase()
    {
        // Fallout 2's master.dat spells text\english\dialog\ACBrahmn.msg, its Steam patch000.dat Text\English\Dialog
        // (tools/m5_folder_case.py): the EditorID and the Folder field take the folder upper-cased, the stem and the
        // File field keep the stored spelling, and the FormID hashes the name ignoring case. Near misses: the folder as
        // stored ("dialog_ACBrahmn", "Dialog_dcMom": two spellings in one install).
        using var files = F.Files(
            (@"text\english\dialog\ACBrahmn.msg", Encoding.Latin1.GetBytes("{1}{}{a}")),
            (@"Text\English\Dialog\dcMom.msg", Encoding.Latin1.GetBytes("{1}{}{b}")));
        var records = F.ScriptAndMessageRecords(files);

        var brahmin = F.Record(records, Type, "DIALOG_ACBrahmn");
        var mom = F.Record(records, Type, "DIALOG_dcMom");

        Assert.Equal("DIALOG", brahmin.Fields[FalloutMessageRecordSource.FolderField]);
        Assert.Equal("DIALOG", mom.Fields[FalloutMessageRecordSource.FolderField]);
        Assert.Equal(@"text\english\dialog\ACBrahmn.msg", brahmin.Fields[FalloutMessageRecordSource.FileField]);
        Assert.Equal("ACBrahmn.MSG", brahmin.FullName);
        Assert.Equal(ClassicFormIdScheme.Compose(FalloutScriptRecordIds.MessageDomain,
            ClassicNameHash.Of("DIALOG/ACBRAHMN", FalloutScriptRecordIds.MessageHashBits)), brahmin.FormId);
        Assert.DoesNotContain(records.GenericRecords, record => record.EditorId is "dialog_ACBrahmn" or "Dialog_dcMom");
    }

    [Fact]
    public void TwoFilesOfOneHashEachKeepARecord()
    {
        // DIALOG/M0835 and DIALOG/M4534 hash to 0x0AE6C7 at 24 bits: the second in path order takes the next free
        // index and says whose hash it met. Near miss: one record for both.
        using var files = F.Files(
            (@"TEXT\ENGLISH\DIALOG\M0835.MSG", Encoding.Latin1.GetBytes("{1}{}{a}")),
            (@"TEXT\ENGLISH\DIALOG\M4534.MSG", Encoding.Latin1.GetBytes("{1}{}{b}")));
        var records = F.ScriptAndMessageRecords(files);

        var first = F.Record(records, Type, "DIALOG_M0835");
        var second = F.Record(records, Type, "DIALOG_M4534");

        Assert.Equal(0x570AE6C7u, first.FormId);
        Assert.Equal(0x570AE6C8u, second.FormId);
        Assert.Equal("DIALOG/M0835", second.Fields[FalloutMessageRecordSource.IdCollidesWithField]);
    }

    [Theory]
    [InlineData(1, "5")]
    [InlineData(2, "5 (2nd)")]
    [InlineData(3, "5 (3rd)")]
    [InlineData(4, "5 (4th)")]
    [InlineData(11, "5 (11th)")]
    [InlineData(12, "5 (12th)")]
    [InlineData(21, "5 (21st)")]
    public void AnEntrysKeyNamesItsCopy(int copy, string expected)
    {
        // Near miss: "11st" or "12nd" from the last digit alone.
        Assert.Equal(expected, FalloutMessageRecordSource.EntryKey(5, copy));
    }
}
