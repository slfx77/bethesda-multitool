using System.Security.Cryptography;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;

/// <summary>
///     OB-INFO-SCRIPTS, retail (RUN_BUCKET_B=1): Oblivion's INFO result scripts on Steam's master and on the Xbox 360
///     master, whose split pairs hold the source in the base half and the compiled part in the response half. Every
///     expected value was read from the masters outside BMT by read-only scripts
///     (TestOutput/matrix-plan-20261116/OB-INFO-SCRIPTS: measure/info-scripts-census.txt, info-script-examples.txt and
///     x360-script-shapes.txt, from tools/): the loader has to reproduce them. Each fact runs only on the file whose
///     SHA-256 was measured; another file is skipped, not failed. They were not computed by a run of this class: its
///     first run confirms them.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class OblivionInfoResultScriptRetailTests
{
    private const string OblivionXbox360Sha256 = "ecaa3ad3dce778936a4d1ecfd21c5707c9ad189d1dce4e5eca6ab65ff8d46221";
    private const string OblivionSteamSha256 = "a26e21ea8c3041f8737ffb3a266129dedb7f8a88590625ecfecd5eb7f66b4a70";

    private const uint CamillaCombat = 0x0008587C;
    private const uint PayFineInfo = 0x0004575F;
    private const uint Ms31Reward = 0x0000C1BD;

    private const string CamillaCombatSource = "set MG14Plot.camillacombat to 1\r\nset MG14Plot.doonce to 2";

    private const string Ms31RewardSource =
        "player.additem MS31RewardGoldLeveled 1\r\nplayer.removeitem MS31StorageRoomKey 1\r\n" +
        "player.removeitem MS31TopDeckKey 1\r\nplayer.removeitem MS31CabinKey 1\r\nsetstage MS31 100";

    private static readonly byte[] CamillaCombatBytecode =
        Convert.FromHexString("15000A007201007304000200203115000A0072010073010002002032");

    private static readonly uint[] CamillaCombatReferences = [0x00003961];

    private static readonly uint[] Ms31RewardReferences =
        [0x00000014, 0x0006B690, 0x0000C1FC, 0x0000C1FD, 0x0000C1FE, 0x0000C1B8];

    /// <summary>
    ///     Steam (2022-6-18): 5,718 of 19,278 INFO have one result script, every one with its stored source, 5,552 with
    ///     bytecode, none incomplete, none with HasResultScript; 0x0008587C's source, bytes and reference as stored;
    ///     0x0004575F ("player.PayFine") decodes with Oblivion's table. The Dialogue tab's Details and the Records
    ///     panel show 0x0008587C's source. Near misses: today's 0 scripts; one script an SCHR (19,231); New Vegas's
    ///     table (IsGreetingPlayer).
    /// </summary>
    [Fact]
    public async Task Steam_master_reads_each_infos_result_script()
    {
        var loaded = await LoadAsync(RealAssetPaths.Masters.Oblivion(), OblivionSteamSha256, "Oblivion.esm");
        var dialogues = loaded.Records.Dialogues;
        Assert.Equal(BethesdaGame.Oblivion, loaded.Records.Game);

        Assert.Equal(new ScriptCensus(19278, 5718, 5718, 5552, 0, 0), Census(dialogues));
        Assert.DoesNotContain(dialogues, info => info.HasResultScript);

        var camilla = Assert.Single(dialogues, info => info.FormId == CamillaCombat);
        AssertScript(camilla, CamillaCombatSource, CamillaCombatBytecode, CamillaCombatReferences);
        var detail = Assert.Single(DialogueRecordDetailBuilder.BuildRecordDetailRows(camilla, null,
                id => $"0x{id:X8}", _ => "Speaker", game: BethesdaGame.Oblivion),
            row => row.Label == "Result Script");
        Assert.Equal(CamillaCombatSource, detail.Value);

        var payFine = Assert.Single(Assert.Single(dialogues, info => info.FormId == PayFineInfo).ResultScripts);
        Assert.Equal("player.PayFine", payFine.SourceText);
        Assert.Contains("PayFine", payFine.DecompiledText, StringComparison.Ordinal);
        Assert.DoesNotContain("IsGreetingPlayer", payFine.DecompiledText, StringComparison.Ordinal);

        AssertRecordsPanelSource(loaded, CamillaCombat, CamillaCombatSource);
    }

    /// <summary>
    ///     Xbox 360 (2006-2-13): the 14,414 merged INFO hold 3,680 result scripts (3,545 with bytecode, 135 a source
    ///     alone), one an INFO, none incomplete. 0x0008587C reads as Steam's record: its base half's source with its
    ///     response half's bytes and reference; 0x0000C1BD keeps its response half's six references in their stored
    ///     order. The merged record's Records panel shows the base half's source. Near misses: the lines-only merge
    ///     (the base half's 3,680 sources, none with bytecode); a reference table in FormID order.
    /// </summary>
    [Fact]
    public async Task Xbox360_master_reads_each_split_infos_script_as_one()
    {
        // Loaded alone: the Steam master may be resident.
        var loaded = await LoadAsync(RealAssetPaths.Consoles.OblivionX360Master(), OblivionXbox360Sha256,
            "Oblivion.esm (Xbox 360)", alone: true);
        var dialogues = loaded.Records.Dialogues;
        Assert.Equal(BethesdaGame.Oblivion, loaded.Records.Game);

        Assert.Equal(new ScriptCensus(14414, 3680, 3680, 3545, 0, 0), Census(dialogues));

        AssertScript(Assert.Single(dialogues, info => info.FormId == CamillaCombat), CamillaCombatSource,
            CamillaCombatBytecode, CamillaCombatReferences);
        var reward = Assert.Single(Assert.Single(dialogues, info => info.FormId == Ms31Reward).ResultScripts);
        Assert.Equal(Ms31RewardSource, reward.SourceText);
        Assert.Equal(Ms31RewardReferences, reward.ReferencedObjects);
        Assert.Equal(86, reward.CompiledData?.Length);

        AssertRecordsPanelSource(loaded, CamillaCombat, CamillaCombatSource);

        // Same master, Other Records > SCPT. The record at 0x42802 stores its source without a final NUL.
        const string triggerSource = "scn MQ16LeginoAttackTriggerZoneSCRIPT\r\n\r\nbegin onTrigger player\r\n\r\n" +
                                     "\tif getstage MQ16 < 29\r\n\t\tsetstage MQ16 29\r\n" +
                                     "\tendif\r\n\r\nend\r\n\r\n\r\n";
        var generic = Assert.Single(loaded.Records.GenericRecords,
            record => record.FormId == 0x0000CF26 && record.RecordType == "SCPT");
        var fields = DecodedTreePropertyAdapter.Convert(generic, generic.DecodedTree!, null, game: loaded.Records.Game);
        var script = Assert.Single(Flatten(fields), row => row.IsCode);
        Assert.Equal(triggerSource, script.Value);
        Assert.Equal(CodeBlockKind.RecordSource, script.CodeKind);
        Assert.Equal("Script Source", script.Name);
        AssertScriptFields(fields, "Object", "2", "65", [0x14, 0x0002A38F]);

        var response = Assert.Single(loaded.Records.GenericRecords,
            record => record.RecordType == "INFO" && record.FormId == CamillaCombat);
        var responseFields = DecodedTreePropertyAdapter.Convert(response, response.DecodedTree!, null,
            game: loaded.Records.Game);
        AssertScriptFields(responseFields, "Object", "1", "28", [0x3961]);

        var quest = Assert.Single(loaded.Records.GenericRecords,
            record => record.RecordType == "QUST" && record.FormId == 0x3961);
        var questRows = Flatten(DecodedTreePropertyAdapter.Convert(quest, quest.DecodedTree!, null,
            game: loaded.Records.Game)).ToList();
        Assert.Contains(questRows, row => row.IsCode &&
            row.Value.StartsWith("JskarRef1.moveto MG14JskarMark", StringComparison.Ordinal));
        var questHeaders = questRows.Where(row => row.Name == "Basic Script Data").ToList();
        Assert.Equal(7, questHeaders.Count);
        Assert.Equal("83", Assert.Single(questHeaders[0].SubItems!, row => row.Name == "Compiled Size").Value);
        Assert.Equal("86", Assert.Single(questHeaders[^1].SubItems!, row => row.Name == "Compiled Size").Value);
        Assert.Equal(new uint?[] { 0x1CEF1, 0x30409, 0xA09B, 0x86747, 0x85216, 0x8587E, 0x3961,
            0xA78D3, 0xA6E06, 0x35A36, 0x34E17, 0x3961, 0x2D2DE, 0x2D01E },
            questRows.Where(IsScriptReference).Select(row => row.LinkedFormId));
    }

    private static bool IsScriptReference(EsmPropertyEntry row) =>
        row.Name.StartsWith("Global Reference", StringComparison.Ordinal);

    private static void AssertScriptFields(IEnumerable<EsmPropertyEntry> fields, string type, string refs,
        string size, uint?[] references)
    {
        var rows = Flatten(fields).ToList();
        var header = Assert.Single(rows, row => row.Name == "Basic Script Data").SubItems!;
        Assert.Equal(new[] { type, "0", refs, size }, header.Select(row => row.Value));
        Assert.Equal(references, rows.Where(IsScriptReference).Select(row => row.LinkedFormId));
    }

    private static void AssertScript(DialogueRecord info, string source, byte[] bytecode, uint[] references)
    {
        var script = Assert.Single(info.ResultScripts);
        Assert.Equal(source, script.SourceText);
        Assert.Equal(bytecode, script.CompiledData);
        Assert.Equal(references, script.ReferencedObjects);
        Assert.False(script.IsIncompleteExecutableBundle);
    }

    // The Records panel's route for an Oblivion INFO (no profile): its schema tree through the adapter.
    private static void AssertRecordsPanelSource(UnifiedAnalysisResult loaded, uint formId, string source)
    {
        var generic = Assert.Single(loaded.Records.GenericRecords,
            record => record.RecordType == "INFO" && record.FormId == formId);
        var rows = DecodedTreePropertyAdapter.Convert(generic, generic.DecodedTree!, null);
        var row = Assert.Single(Flatten(rows), entry => entry.Name == "Result script source");
        Assert.Equal(source, row.Value);
        Assert.True(row.IsCode);
    }

    private static IEnumerable<EsmPropertyEntry> Flatten(IEnumerable<EsmPropertyEntry> rows) =>
        rows.SelectMany(row => Flatten(row.SubItems ?? []).Prepend(row));

    private static ScriptCensus Census(List<DialogueRecord> dialogues)
    {
        var scripts = dialogues.SelectMany(info => info.ResultScripts).ToList();
        return new ScriptCensus(
            dialogues.Count,
            dialogues.Count(info => info.ResultScripts.Count > 0),
            scripts.Count(script => script.SourceText is not null),
            scripts.Count(script => script.CompiledData is { Length: > 0 }),
            dialogues.Count(info => info.ResultScripts.Count > 1),
            scripts.Count(script => script.IsIncompleteExecutableBundle));
    }

    /// <summary>
    ///     The master's parse after its SHA-256 matched the measured file. Never disposed: RealAssetEsmCache owns it,
    ///     and its records re-read their stored bytes through its open file.
    /// </summary>
    private static async Task<UnifiedAnalysisResult> LoadAsync(string? path, string sha256, string what,
        bool alone = false)
    {
        var ct = TestContext.Current.CancellationToken;
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipUnless(path is not null, RealAssetPaths.SkipMessage(what));
        Assert.SkipUnless(await Sha256OfAsync(path, ct) == sha256,
            $"{path} is not the measured {what} (SHA-256 {sha256}).");
        return alone
            ? await RealAssetEsmCache.LoadAloneAsync(path, ct)
            : await RealAssetEsmCache.LoadAsync(path, ct);
    }

    private static async Task<string> Sha256OfAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.Open,
            Access = FileAccess.Read,
            Share = FileShare.Read,
            Options = FileOptions.Asynchronous | FileOptions.SequentialScan,
            BufferSize = 1 << 20
        });
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, ct));
    }

    /// <summary>
    ///     Typed INFO; INFO with a result script; scripts with a source; scripts with bytecode; INFO with more than one
    ///     script; scripts marked incomplete.
    /// </summary>
    private sealed record ScriptCensus(
        int Infos, int WithScript, int WithSource, int WithBytecode, int WithSeveral, int Incomplete);
}
