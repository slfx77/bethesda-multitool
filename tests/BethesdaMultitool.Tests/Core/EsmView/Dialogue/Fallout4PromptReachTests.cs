using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Dialogue;
using BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.VersionTracking.Caching;
using BethesdaMultitool.Core.VersionTracking.Extraction;
using BethesdaMultitool.Core.VersionTracking.Models;
using Spectre.Console;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Esm.Parsing.Fallout4ScenePluginBytes;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     F4-SCENE-READ fix list item 5: where the Fallout 4 RNAM read (PromptText) reaches beyond the greeting step and
///     the picker labels, pinned where the test project reaches it. `dialogue player-lines` now counts a Fallout 4
///     topic whose INFO has RNAM as having a player line; a version-tracking snapshot of a Fallout 4 plugin now holds
///     the prompt (SnapshotCache.SchemaVersion moves, so a cached Fallout 4 snapshot is extracted again). The two App
///     rows (the conversation's player-choice buttons and the Details "Prompt" row) read the same
///     DialogueRecord.PromptText that test 11 pins. Fallout 76 reads the same prompt; each near miss is the same INFO
///     with no prompt read.
/// </summary>
public sealed class Fallout4PromptReachTests
{
    /// <summary>
    ///     `dialogue player-lines` for an NPC with one Fallout 4 topic (no FULL, no dummy prompt) whose INFO stores
    ///     RNAM: printed with its prompt, without --include-promptless. Near miss: "0 topic(s)", as without it.
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void PlayerLines_CountAPromptAsAPlayerLine(BethesdaGame game)
    {
        var info = Build(game);
        var prompted = Render(info);
        var silent = Render(info with { PromptText = null });

        Assert.Contains("\"You're Still Here\"  (prompt)", prompted, StringComparison.Ordinal);
        Assert.Contains("1 topic(s), 1 prompt override(s)", prompted, StringComparison.Ordinal);
        Assert.Contains("0 topic(s), 0 prompt override(s)", silent, StringComparison.Ordinal);
    }

    /// <summary>
    ///     A snapshot of a Fallout 4 or Fallout 76 plugin holds the INFO's prompt, and the cache's schema version is 6
    ///     (a version 4 snapshot holds no Fallout 4 prompt, a version 5 one no Fallout 76 prompt).
    /// </summary>
    [Theory]
    [InlineData(BethesdaGame.Fallout4)]
    [InlineData(BethesdaGame.Fallout76)]
    public void Snapshot_HoldsThePrompt(BethesdaGame game)
    {
        Assert.Equal("You're Still Here", Snapshot(game).Dialogues[0x100].PromptText);
        Assert.Equal(6, SnapshotCache.SchemaVersion);
    }

    private static VersionSnapshot Snapshot(BethesdaGame game)
    {
        var records = new RecordCollection { Game = game, Dialogues = [Build(game)] };
        return SnapshotMapper.MapToSnapshot(records, new BuildInfo
        {
            Label = "synthetic plugin",
            SourcePath = "Synthetic.esm",
            SourceType = BuildSourceType.Esm
        });
    }

    private static string Render(DialogueRecord info)
    {
        using var writer = new StringWriter();
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Out = new AnsiConsoleOutput(writer),
            Ansi = AnsiSupport.No,
            ColorSystem = ColorSystemSupport.NoColors,
            Interactive = InteractionSupport.No
        });
        console.Profile.Width = 240;
        DialoguePlayerLinesCommand.Render(0x5000, "Codsworth", [info],
            new Dictionary<uint, DialogTopicRecord> { [0x200] = new() { FormId = 0x200 } },
            new Dictionary<uint, string>(), false, console);
        return writer.ToString();
    }

    private static DialogueRecord Build(BethesdaGame game)
    {
        IReadOnlyList<RawSubrecord> subrecords =
        [
            Z("RNAM", "You're Still Here"), Z("NAM1", "Codsworth! You're... still here."), U32("ANAM", 0x5000)
        ];
        var context = new RecordParserContext(new EsmRecordScanResult { Game = game });
        return Fallout4DialogueExtractor.Instance.BuildInfo(0x100, null, 0x200, 0, subrecords, false, context);
    }
}
