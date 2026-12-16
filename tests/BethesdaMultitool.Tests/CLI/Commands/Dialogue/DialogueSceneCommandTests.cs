using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.CLI.Shared;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Formats.Esm.Parsing;
using Xunit;

namespace BethesdaMultitool.Tests.CLI.Commands.Dialogue;

/// <summary>
///     F4-SCENE-READ tests 15 and 16: <c>dialogue scene</c> on a synthetic plugin
///     (Fallout4ScenePluginBytes.SamplePlugin, parsed by the real schema-driven parser), the lines it prints, and its
///     registration in the command tree. The command does not exist on today's code.
/// </summary>
public sealed class DialogueSceneCommandTests
{
    /// <summary>DIAL DATA with flags 0, category 0, subtype word 0 (a static field: CA1861).</summary>
    private static readonly byte[] CategoryZeroData = [0, 0, 0, 0];

    /// <summary>
    ///     Test 15. The sample scene prints, line for line: the phase headings; the block line for the two Dialogue
    ///     actions that start in phase 0 (rule 7); "(no answer), then phase 2" for the empty positive answer (rule 32
    ///     ends only the action); "asks again" for TSCE this scene at the action's own phase and "goes to phase 0" for
    ///     another phase (rule 13); the flag words of the player INFO that stores ENAM 0x0005; and the 0x40 line in
    ///     place of "then phase 2" under the neutral answer. Near misses: no block line; "the choice ends here"; "goes
    ///     to phase 1" for the same phase; "then phase 2" under a 0x40 answer.
    /// </summary>
    [Fact]
    public void SampleScene_PrintsPhasesBlocksOptionsAndWhereEachAnswerLeads()
    {
        var records = Fallout4ScenePluginBytes.SamplePlugin(BethesdaGame.Fallout4);

        var lines = DialogueSceneCommand.Lines(records, "01000800", out var found);

        Assert.True(found);
        Assert.Equal(
        [
            "SCEN 01000800 TestScene  quest 01000700 TestQuest  FNAM 0x20",
            "Phase 0  Start",
            "  At the same time; order not read.",
            "  Dialogue, TestAlias: Line A",
            "  Dialogue, TestAlias: Line B",
            "Phase 1  Choice",
            "  Player Dialogue, TestAlias",
            "    Positive  \"Sure\"",
            "      You: Sure thing.",
            "      (no answer), then phase 2",
            "    Negative  \"No\"",
            "      You: No way.",
            "      Please reconsider.",
            "      asks again (TSCE 01000800 INTV 1)",
            "    Neutral   \"Maybe\"",
            "      You: Maybe later.  (Start Scene On End, Say Once)",
            "      Then we are done.",
            "      " + DialogueSceneCommand.EndsRunningSceneLine,
            "    Question  \"Why?\"",
            "      You: Why?",
            "      Because.",
            "      goes to phase 0 (TSCE 01000800 INTV 0)",
            "Phase 2  End",
            "  Dialogue, TestAlias: Goodbye."
        ], lines);
    }

    /// <summary>
    ///     The scene is found by its editor ID too; another game is refused with one line and found is false. Near
    ///     miss: a Skyrim file printed through the Fallout 4 rules.
    /// </summary>
    [Fact]
    public void EditorId_FindsTheScene_AndAnotherGameIsRefused()
    {
        var byName = DialogueSceneCommand.Lines(Fallout4ScenePluginBytes.SamplePlugin(BethesdaGame.Fallout4),
            "testscene", out var foundByName);
        var missing = DialogueSceneCommand.Lines(Fallout4ScenePluginBytes.SamplePlugin(BethesdaGame.Fallout4),
            "0x01000801", out var foundMissing);
        var refused = DialogueSceneCommand.Lines(
            Fallout4ScenePluginBytes.SamplePlugin(BethesdaGame.Fallout4) with { Game = BethesdaGame.Skyrim },
            "01000800", out var foundRefused);

        Assert.True(foundByName);
        Assert.StartsWith("SCEN 01000800 TestScene", byName[0], StringComparison.Ordinal);
        Assert.False(foundMissing);
        Assert.Equal(["Scene 0x01000801 not found."], missing);
        Assert.False(foundRefused);
        Assert.Equal(
            [
                "dialogue scene supports Fallout 4, Fallout 76 and Starfield. This file is The Elder Scrolls V: Skyrim."
            ], refused);
    }

    /// <summary>
    ///     N2: a file with no game reads "not a Fallout 4 plugin", a memory dump is refused before it is loaded, and
    ///     a plugin path is not. Near miss: the enum's name ("Unknown") and "Scene ... not found." for a dump.
    /// </summary>
    [Fact]
    public void NoGameAndDump_AreRefusedInWords()
    {
        var noGame = DialogueSceneCommand.Lines(
            Fallout4ScenePluginBytes.SamplePlugin(BethesdaGame.Fallout4) with { Game = BethesdaGame.Unknown },
            "01000800", out var found);

        Assert.False(found);
        Assert.Equal(["dialogue scene requires a Fallout 4, Fallout 76 or Starfield plugin."], noGame);
        Assert.Equal(
            "dialogue scene requires a Fallout 4, Fallout 76 or Starfield plugin. A memory dump holds no scenes here.",
            DialogueSceneCommand.DumpRefusal("C:/dumps/Fallout4.DMP"));
        Assert.Null(DialogueSceneCommand.DumpRefusal("C:/Data/Fallout4.esm"));
    }

    /// <summary>
    ///     Fix list item 3, rule 13's exception: the category is the subtype table's (rule 12), so a topic of subtype
    ///     SCEN whose DIAL DATA byte stores category 0 is category 2 and the exception cannot hold; a HELO topic with
    ///     the same DATA byte can. The scene lacks FNAM bit 5 and starts a scene that has it. Near miss: the DATA byte
    ///     read, which appends "not if the speaker is Optional" to the SCEN topic's line too.
    /// </summary>
    [Fact]
    public void RuleThirteenCategory_ComesFromTheSubtype()
    {
        var sceneTopic = Lead("SCEN");
        var helloTopic = Lead("HELO");

        Assert.Equal("  Dialogue, (no actor)", sceneTopic[2]);
        Assert.Equal("    Go.", sceneTopic[3]);
        Assert.Equal("    starts 01000801 Started; this scene gets the speaker's Dialogue Pause or End", sceneTopic[4]);
        Assert.Equal("    starts 01000801 Started; this scene gets the speaker's Dialogue Pause or End"
                     + "; not if the speaker is Optional in this scene (not read)", helloTopic[4]);
    }

    /// <summary>
    ///     Fix list item 7: an integer condition parameter prints in decimal by the condition table's kinds
    ///     (GetStageDone: Quest a FormID, Stage a number), a FormID in eight hex digits. Near misses: the stage as
    ///     "00000023" (raw hex) or "23".
    /// </summary>
    [Fact]
    public void IntegerConditionParameters_PrintInDecimal()
    {
        IReadOnlyList<Fallout4ScenePluginBytes.Record> records =
        [
            new("SCEN", 0x01000800, 0,
            [
                Fallout4ScenePluginBytes.Z("EDID", "Gated"),
                .. Fallout4ScenePluginBytes.Phase("Wait",
                    start: [StageDone(0x01000700, 35)])
            ])
        ];

        var lines = DialogueSceneCommand.Lines(Fallout4ScenePluginBytes.Parse(BethesdaGame.Fallout4, records, []),
            "01000800", out _);

        Assert.Equal("  only if GetStageDone(01000700, 35) == 1", lines[2]);
    }

    /// <summary>A CTDA GetStageDone(quest, stage) == 1 (function 59, two parameters).</summary>
    private static BethesdaMultitool.Core.Formats.Esm.RecordModel.Decoding.RawSubrecord StageDone(uint quest,
        uint stage)
    {
        var ctda = Fallout4ScenePluginBytes.Ctda(59, 1, quest);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(ctda.Data.AsSpan(16), stage);
        return ctda;
    }

    /// <summary>
    ///     A scene 01000800 (FNAM 0) whose Dialogue action's topic, of subtype <paramref name="subtype" /> and DIAL
    ///     DATA category 0, holds one INFO that starts scene 01000801 (FNAM 0x20); the printed lines.
    /// </summary>
    private static IReadOnlyList<string> Lead(string subtype)
    {
        IReadOnlyList<Fallout4ScenePluginBytes.Record> records =
        [
            new("DIAL", 0x01000900, 0,
            [
                Fallout4ScenePluginBytes.Sub("DATA", CategoryZeroData),
                Fallout4ScenePluginBytes.Sub("SNAM", System.Text.Encoding.ASCII.GetBytes(subtype))
            ]),
            new("INFO", 0x01000A00, 0,
                [Fallout4ScenePluginBytes.Z("NAM1", "Go."), Fallout4ScenePluginBytes.U32("TSCE", 0x01000801)]),
            new("SCEN", 0x01000801, 0, [Fallout4ScenePluginBytes.Z("EDID", "Started"),
                Fallout4ScenePluginBytes.U32("FNAM", 0x20)]),
            new("SCEN", 0x01000800, 0,
            [
                Fallout4ScenePluginBytes.Z("EDID", "Old"),
                Fallout4ScenePluginBytes.U32("FNAM", 0),
                .. Fallout4ScenePluginBytes.Phase("Only"),
                Fallout4ScenePluginBytes.U16("ANAM", 0),
                Fallout4ScenePluginBytes.I32("ALID", -1),
                Fallout4ScenePluginBytes.U32("SNAM", 0),
                Fallout4ScenePluginBytes.U32("ENAM", 0),
                Fallout4ScenePluginBytes.U32("DATA", 0x01000900),
                Fallout4ScenePluginBytes.Empty("ANAM")
            ])
        ];
        var topicToInfos = new Dictionary<uint, List<uint>> { [0x01000900] = [0x01000A00] };
        return DialogueSceneCommand.Lines(Fallout4ScenePluginBytes.Parse(BethesdaGame.Fallout4, records, topicToInfos),
            "01000800", out _);
    }

    /// <summary>
    ///     Test 16. <c>dialogue scene</c> is registered with its two arguments, each help text read from the catalog (a
    ///     <c>Cli_*</c> entry, so CliHelpLocalizationTests, which walks the real command tree, covers it). Near miss:
    ///     the command left out of the tree, or a help text that is a literal or an unresolved key.
    /// </summary>
    [Fact]
    public void SceneCommand_IsRegistered_WithCatalogHelp()
    {
        var dialogue = DialogueCommand.Create();

        var scene = Assert.Single(dialogue.Subcommands, command => command.Name == "scene");
        Assert.Equal(["input", "scene"], scene.Arguments.Select(argument => argument.Name));
        Assert.Equal(CliText.Get("Cli_DialogueSceneCommand_Create_command_Help"), scene.Description);
        Assert.Equal(CliText.Get("Cli_DialogueSceneCommand_Create_input_Help"), scene.Arguments[0].Description);
        Assert.Equal(CliText.Get("Cli_DialogueSceneCommand_Create_scene_Help"), scene.Arguments[1].Description);
        Assert.DoesNotContain("Cli_", scene.Description ?? "", StringComparison.Ordinal);
        Assert.DoesNotContain("Cli_", scene.Arguments[1].Description ?? "", StringComparison.Ordinal);
    }
}
