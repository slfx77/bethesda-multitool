using BethesdaMultitool.Core.Formats.Esm.Script;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Script;

/// <summary>
///     P3-4 QUEST-VIEW: what a quest stage's script source text does to quests and objectives, read line by line and
///     never run. The lines are the masters' own where a master holds them (measured by the package's
///     logs/stage_script_commands.py over FalloutNV.esm, Fallout3.esm and Oblivion.esm: logs/*-stage-commands.txt);
///     each test names the wrong reader it rules out.
/// </summary>
public sealed class StageObjectiveCommandsTests
{
    /// <summary>The five commands, in the reader's fixed order, for Fallout 3 and New Vegas.</summary>
    private static readonly string[] FalloutCommands =
    [
        "SetObjectiveDisplayed",
        "SetObjectiveCompleted",
        "CompleteAllObjectives",
        "SetStage",
        "CompleteQuest"
    ];

    /// <summary>Oblivion's command table has no objective command (its QUST records hold no objectives).</summary>
    private static readonly string[] OblivionCommands = ["SetStage", "CompleteQuest"];

    /// <summary>FalloutNV.esm VES34Vault stage 20's lines (Hard Luck Blues), as stored.</summary>
    private static readonly StageCommand[] HardLuckBluesStage20 =
    [
        new(StageCommandKind.ShowsObjective, "VES34Vault", 20, false),
        new(StageCommandKind.CompletesObjective, "VES34Vault", 10, false)
    ];

    private static readonly StageCommand[] FourSpellings =
    [
        new(StageCommandKind.ShowsObjective, "VMQYesManFailsafe", 5, false),
        new(StageCommandKind.HidesObjective, "VMQYesMan01a", 48, false),
        new(StageCommandKind.ReopensObjective, "VEFR00LegionMix2CaesarsHire", 10, false),
        new(StageCommandKind.CompletesObjective, "VMS55b", 10, false)
    ];

    private static readonly StageCommand[] QuestCommands =
    [
        new(StageCommandKind.CompletesAllObjectives, "VMS16b", null, false),
        new(StageCommandKind.CompletesQuest, "VMS46", null, false),
        new(StageCommandKind.SetsStage, "VMQ02", 110, false)
    ];

    private static readonly StageCommand[] NestedBlocks =
    [
        new(StageCommandKind.ShowsObjective, "MS11", 10, true),
        new(StageCommandKind.ShowsObjective, "MS11", 20, true),
        new(StageCommandKind.ShowsObjective, "MS11", 30, true),
        new(StageCommandKind.ShowsObjective, "MS11", 40, true),
        new(StageCommandKind.SetsStage, "MS11", 255, false)
    ];

    private static readonly StageCommand[] OblivionMq01 =
    [
        new(StageCommandKind.SetsStage, "charactergen", 6, false),
        new(StageCommandKind.CompletesQuest, "TG06Atonement", null, false)
    ];

    /// <summary>
    ///     Each game recognizes the commands its own table names at their opcodes. Near misses: one list for every
    ///     game (Oblivion would read SetObjectiveDisplayed, which its table lacks), or the table consulted by name
    ///     in another game's table.
    /// </summary>
    [Fact]
    public void Each_game_recognizes_the_commands_its_own_table_holds()
    {
        Assert.Equal(FalloutCommands, StageObjectiveCommands.Recognized(BethesdaGame.FalloutNewVegas));
        Assert.Equal(FalloutCommands, StageObjectiveCommands.Recognized(BethesdaGame.Fallout3));
        Assert.Equal(OblivionCommands, StageObjectiveCommands.Recognized(BethesdaGame.Oblivion));
        Assert.Empty(StageObjectiveCommands.Recognized(BethesdaGame.Skyrim));
        Assert.Empty(StageObjectiveCommands.Recognized(BethesdaGame.Fallout4));
        Assert.Empty(StageObjectiveCommands.Recognized(BethesdaGame.Fallout76));
        Assert.Empty(StageObjectiveCommands.Recognized(BethesdaGame.Starfield));
        Assert.Empty(StageObjectiveCommands.Recognized(BethesdaGame.Morrowind));
        Assert.Empty(StageObjectiveCommands.Recognized(BethesdaGame.Unknown));

        // The opcodes are the tables' own (an independent pin: a renumbered table would move these, not the reader).
        Assert.Equal("SetObjectiveDisplayed", ScriptFunctionTables.For(BethesdaGame.FalloutNewVegas).Get(0x11A3)?.Name);
        Assert.Equal("SetObjectiveCompleted", ScriptFunctionTables.For(BethesdaGame.Fallout3).Get(0x11A2)?.Name);
        Assert.Equal("SetStage", ScriptFunctionTables.For(BethesdaGame.Oblivion).Get(0x1039)?.Name);
        Assert.Null(ScriptFunctionTables.For(BethesdaGame.Oblivion).Get(0x11A3));
    }

    /// <summary>
    ///     Hard Luck Blues stage 20 (FalloutNV.esm VES34Vault): shows objective 20, completes objective 10, in the
    ///     script's order. Near misses: the state argument ignored (both "shows"), the lines sorted.
    /// </summary>
    [Fact]
    public void A_stage_script_reads_in_its_own_order()
    {
        const string text = "SetObjectiveDisplayed VES34Vault 20 1\r\nSetObjectiveCompleted VES34Vault 10 1\r\n";
        Assert.Equal(HardLuckBluesStage20, StageObjectiveCommands.Read(text, BethesdaGame.FalloutNewVegas));
    }

    /// <summary>
    ///     The masters spell a command in several letter cases (FalloutNV.esm: SetObjectiveDisplayed 393 times,
    ///     setObjectiveDisplayed 52, setobjectivedisplayed 36, Setobjectivedisplayed 7), and state 0 hides or reopens.
    ///     Near misses: an ordinal comparison (three of the four lines read nothing); 0 read as 1.
    /// </summary>
    [Fact]
    public void Letter_case_is_ignored_and_state_zero_hides_or_reopens()
    {
        const string text = "setobjectivedisplayed VMQYesManFailsafe 5 1\n"
                            + "SetObjectiveDisplayed VMQYesMan01a 48 0\n"
                            + "setObjectiveCompleted VEFR00LegionMix2CaesarsHire 10 0\n"
                            + "Setobjectivecompleted VMS55b 10 1\n";
        Assert.Equal(FourSpellings, StageObjectiveCommands.Read(text, BethesdaGame.FalloutNewVegas));
    }

    /// <summary>
    ///     CompleteAllObjectives, CompleteQuest and SetStage, each a master's line. Near miss: SetStage read with an
    ///     objective's four words (nothing read).
    /// </summary>
    [Fact]
    public void Quest_and_stage_commands_are_read()
    {
        const string text = "CompleteAllObjectives VMS16b\nCompleteQuest VMS46\nsetstage VMQ02 110\n";
        Assert.Equal(QuestCommands, StageObjectiveCommands.Read(text, BethesdaGame.FalloutNewVegas));
    }

    /// <summary>
    ///     A command inside an if block is marked; blocks nest; "if(" opens one as "if" does (FalloutNV.esm stores
    ///     "if(GetObjectiveCompleted VMQ02 41 == 0)"); elseif and else stay inside; after the last endif a command is
    ///     outside again. Near misses: depth not lowered at endif (SetStage marked), "if(" not seen as a block (the
    ///     first objective unmarked), else read as a new block (depth never returns to 0).
    /// </summary>
    [Fact]
    public void Commands_inside_if_blocks_are_marked()
    {
        const string text = "if(GetObjectiveCompleted MS11 41 == 0)\n"
                            + "  setObjectiveDisplayed MS11 10 1\n"
                            + "  if GetStage MS11 >= 20\n"
                            + "    SetObjectiveDisplayed MS11 20 1\n"
                            + "  endif\n"
                            + "elseif GetStage MS11 >= 5\n"
                            + "  SetObjectiveDisplayed MS11 30 1\n"
                            + "else\n"
                            + "  SetObjectiveDisplayed MS11 40 1\n"
                            + "endif\n"
                            + "setStage MS11 255\n";
        Assert.Equal(NestedBlocks, StageObjectiveCommands.Read(text, BethesdaGame.Fallout3));
    }

    /// <summary>
    ///     Lines it does not recognize give nothing: a comment (VES34Vault stage 50 stores
    ///     ";SetObjectiveCompleted VES34Vault 30 1"), a variable as the objective, a missing or other state, a
    ///     reference call, an extra word, another command. A comment after a recognized line does not hide it. Near
    ///     misses: comments read as code; a variable parsed as 0; "2" read as shown; ref.SetStage matched.
    /// </summary>
    [Fact]
    public void Unrecognized_lines_give_nothing()
    {
        const string text = ";SetObjectiveCompleted VES34Vault 30 1\n"
                            + "SetObjectiveDisplayed VES34Vault iObjective 1\n"
                            + "SetObjectiveDisplayed VES34Vault 10\n"
                            + "SetObjectiveDisplayed VES34Vault 10 2\n"
                            + "VES34VaultRef.SetStage VES34Vault 10\n"
                            + "SetStage VES34Vault 10 20\n"
                            + "StopQuest VES34Vault\n"
                            + "set VES34Vault.iState to 1\n"
                            + "SetStage VES34Vault 80 ; the end\n";
        var command = Assert.Single(StageObjectiveCommands.Read(text, BethesdaGame.FalloutNewVegas));
        Assert.Equal(new StageCommand(StageCommandKind.SetsStage, "VES34Vault", 80, false), command);
        Assert.Empty(StageObjectiveCommands.Read(null, BethesdaGame.FalloutNewVegas));
        Assert.Empty(StageObjectiveCommands.Read("  \r\n", BethesdaGame.FalloutNewVegas));
    }

    /// <summary>
    ///     A bare return outside every block ends the read: a command after it is not stated as done; a return inside
    ///     an if block ends nothing (the lines after the endif are read). Near misses: return ignored (the last
    ///     SetStage would read), every return ending the read (the SetStage after the endif would be lost).
    /// </summary>
    [Fact]
    public void A_top_level_return_ends_the_read()
    {
        const string text = "if GetStage VES34Vault >= 10\n  return\nendif\nSetStage VES34Vault 20\nReturn\n"
                            + "SetStage VES34Vault 30\n";
        var command = Assert.Single(StageObjectiveCommands.Read(text, BethesdaGame.FalloutNewVegas));
        Assert.Equal(new StageCommand(StageCommandKind.SetsStage, "VES34Vault", 20, false), command);
    }

    /// <summary>
    ///     Oblivion reads its own two commands (Oblivion.esm MQ01 stage 10 entry 1 stores "setstage charactergen 6";
    ///     TG06Atonement is completed by CompleteQuest) and not an objective command its table lacks; a game without
    ///     stage script text reads nothing. Near miss: New Vegas's list for every game.
    /// </summary>
    [Fact]
    public void Oblivion_reads_only_its_own_commands()
    {
        const string text = "setstage charactergen 6\nSetObjectiveDisplayed MQ01 10 1\nCompleteQuest TG06Atonement\n";
        Assert.Equal(OblivionMq01, StageObjectiveCommands.Read(text, BethesdaGame.Oblivion));
        Assert.Empty(StageObjectiveCommands.Read(text, BethesdaGame.Skyrim));
    }
}
