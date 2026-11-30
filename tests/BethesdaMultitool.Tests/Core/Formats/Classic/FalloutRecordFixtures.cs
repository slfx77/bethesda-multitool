using System.Globalization;
using System.Text;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Dialogue;
using BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     A Fallout 2 install built from bytes for the script and message-file records (F12-SCRIPT-RECORDS). SCRIPTS.LST
///     has five lines: Test (line 0, list 1, "a tester"), Quiet (1, list 2), Twin TWICE (lines 2 and 3, lists 3 and 4),
///     and Gone (line 4, list 5), which no layer ships. The scripts: TEST (the Dialogue view's: a conversation and a
///     line nothing reaches), QUIET (one line in a procedure nothing reaches: no conversation), TWIN, STRAY (not in
///     SCRIPTS.LST) and the unlisted U3385 and U5383, whose stems hash to ONE 23-bit index (0x41B884, found by
///     tools/m2_collisions.py), each saying "Hello." (list 1, message 102) from start. Message files: DIALOG\Test.MSG
///     (the view's), DIALOG\Twin.MSG (100 twice, 101 with the speech field tw_101, 102 a text that begins with a
///     bracket) and GAME\Stuff.MSG; two files that are no message files of a folder: DIALOG\SUB\Deep.MSG (one folder
///     too deep) and DIALOG\Notes.TXT. Prototypes, added by hand as <c>FalloutRecordSource</c> keeps them: Quiet Guy
///     (script word 0x04000001, line 1), Twin Guy (0x04000003, Twin's SECOND line), Nobody (script "none") and a tile
///     with no script field.
/// </summary>
internal static class FalloutRecordFixtures
{
    /// <summary>SCRIPTS.LST.</summary>
    public const string List =
        "Test.int ; a tester # local_vars=0\r\n" +
        "Quiet.int ; a quiet one # local_vars=0\r\n" +
        "Twin.int ; another tester # local_vars=2\r\n" +
        "Twin.int ; the same again\r\n" +
        "Gone.int ; never shipped # map_init\r\n";

    /// <summary>DIALOG\Twin.MSG: 100 twice, a speech field on 101, a text beginning with a bracket.</summary>
    public const string TwinMessages = "{100}{}{One}{101}{ tw_101 }{Two}\r\n{100}{}{One again}{102}{}{[laughs] Hi}";

    /// <summary>The FormID of Quiet Guy, whose script word names line 1 (QUIET).</summary>
    public const uint QuietGuy = 0x51000001;

    /// <summary>The FormID of Twin Guy, whose script word names line 3 (TWIN's second line).</summary>
    public const uint TwinGuy = 0x51000002;

    /// <summary>The FormID of Nobody, whose script is "none".</summary>
    public const uint Nobody = 0x51000003;

    /// <summary>The FormID of the tile, which has no script field.</summary>
    public const uint Tile = 0x54000001;

    /// <summary>The English catalog of the records' words.</summary>
    public static readonly IStringCatalog Strings = ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));

    /// <summary>A script that says "Hello." (list 1, message 102) from start.</summary>
    public static byte[] Hello()
    {
        return new FalloutScriptAssembler()
            .Procedure("start", body => body.Begin().Reply(102).Return())
            .Build();
    }

    /// <summary>QUIET: one line in Helper, which no handler reaches.</summary>
    public static byte[] Quiet()
    {
        return new FalloutScriptAssembler()
            .Procedure("Helper", body => body.Begin().Reply(103).Return())
            .Build();
    }

    /// <summary>The install's files (and <paramref name="extra" /> ones).</summary>
    public static MemoryGameFileSystem Files(params (string Path, byte[] Bytes)[] extra)
    {
        ArgumentNullException.ThrowIfNull(extra);
        List<(string Path, byte[] Bytes)> files =
        [
            (@"SCRIPTS\SCRIPTS.LST", Encoding.Latin1.GetBytes(List)),
            (@"SCRIPTS\TEST.INT", FalloutDialogueViewFixtures.TestScript()),
            (@"SCRIPTS\QUIET.INT", Quiet()),
            (@"SCRIPTS\TWIN.INT", Hello()),
            (@"SCRIPTS\STRAY.INT", Hello()),
            (@"SCRIPTS\U3385.INT", Hello()),
            (@"SCRIPTS\U5383.INT", Hello()),
            (@"TEXT\ENGLISH\DIALOG\Test.MSG", Encoding.Latin1.GetBytes(FalloutDialogueViewFixtures.Messages)),
            (@"TEXT\ENGLISH\DIALOG\Twin.MSG", Encoding.Latin1.GetBytes(TwinMessages)),
            (@"TEXT\ENGLISH\GAME\Stuff.MSG", Encoding.Latin1.GetBytes("{1}{}{Game text}")),
            (@"TEXT\ENGLISH\DIALOG\SUB\Deep.MSG", Encoding.Latin1.GetBytes("{1}{}{Too deep}")),
            (@"TEXT\ENGLISH\DIALOG\Notes.TXT", Encoding.Latin1.GetBytes("{1}{}{Not a message file}")),
            .. extra
        ];
        return new MemoryGameFileSystem("memory", [.. files]);
    }

    /// <summary>The install's records: its scripts and message files, then the four prototypes.</summary>
    public static RecordCollection Records()
    {
        using var files = Files();
        var records = ScriptAndMessageRecords(files);
        records.GenericRecords.Add(Prototype(QuietGuy, "Quiet Guy", 0x04000001u));
        records.GenericRecords.Add(Prototype(TwinGuy, "Twin Guy", 0x04000003u));
        records.GenericRecords.Add(Prototype(Nobody, "Nobody", "none"));
        records.GenericRecords.Add(Prototype(Tile, "A tile", null));
        return records;
    }

    /// <summary>The script and message-file records of an install's files, as a Fallout 2 load makes them.</summary>
    public static RecordCollection ScriptAndMessageRecords(MemoryGameFileSystem files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var records = new RecordCollection { Game = BethesdaGame.Fallout2 };
        using var install = new FalloutScriptInstall(BethesdaGame.Fallout2, files);
        FalloutInstallRecords.Populate(install, records, TestContext.Current.CancellationToken);
        return records;
    }

    /// <summary>A record of a type by its EditorID.</summary>
    public static GenericEsmRecord Record(RecordCollection records, string type, string editorId)
    {
        ArgumentNullException.ThrowIfNull(records);
        return Assert.Single(records.GenericRecords,
            record => record.RecordType == type && record.EditorId == editorId);
    }

    /// <summary>
    ///     A prototype as FalloutRecordSource keeps one: its stored fields, the script word when it has one.
    /// </summary>
    private static GenericEsmRecord Prototype(uint formId, string name, object? script)
    {
        var fields = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["Family"] = formId >> 24 == 0x54 ? "Tile" : "Critter",
            ["ListIndex"] = (int)(formId & 0xFFFFFF)
        };
        if (script is not null)
        {
            fields["Script"] = script;
        }

        return new GenericEsmRecord
        {
            FormId = formId,
            RecordType = FalloutRecordSource.PrototypeRecordType,
            EditorId = string.Create(CultureInfo.InvariantCulture, $"CRITTERS_{formId & 0xFFFFFF:D5}"),
            FullName = name,
            Fields = fields
        };
    }
}
