using BethesdaMultitool.CLI.Commands.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.EsmView.Dialogue;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>
///     NV-INFO-FLAGS: the CLI's dialogue output prints the flags a New Vegas plugin response stores. The response is
///     synthetic INFO bytes run through the real plugin parser (DATA 00 00 01 00: Goodbye; InfoFlags stays 0), and the
///     two places the CLI prints flags are pinned: the Flags row of <c>dialogue topic</c>'s response table
///     (<see cref="DialogueCommand.FlagWords" />, new) and the words after a line of <c>dialogue npc</c>
///     (<see cref="DialogueCommand.BuildFlagString" />). Before, both read InfoFlags and printed nothing.
/// </summary>
public sealed class DialogueFlagsCliTests
{
    private static readonly string[] GoodbyeOnly = ["Goodbye"];

    private static readonly string[] RandomInfoRefusalSayOnceADay = ["Random", "Info Refusal", "Say Once a Day"];

    [Fact]
    public void Dialogue_topic_prints_the_Goodbye_flag_of_a_New_Vegas_plugin_response()
    {
        var info = Assert.Single(StoredInfoFlagsTests.ParseInfo(StoredInfoFlagsTests.GoodbyeInfoBytes()));

        // Near miss: the model's flags (a game not stated reads them), which give no row at all.
        Assert.Equal(GoodbyeOnly, DialogueCommand.FlagWords(info, BethesdaGame.FalloutNewVegas));
        Assert.Empty(DialogueCommand.FlagWords(info, BethesdaGame.Unknown));
    }

    [Fact]
    public void Dialogue_topic_names_Info_Refusal_and_Say_Once_a_Day_which_it_printed_nowhere_before()
    {
        // INFO 0x0002EDEA's DATA (00 00 12 00) with Say Once a Day added: three words, in bit order.
        var info = StoredInfoFlagsTests.Plugin(0x12, 0x01);

        Assert.Equal(RandomInfoRefusalSayOnceADay,
            DialogueCommand.FlagWords(info, BethesdaGame.FalloutNewVegas));
    }

    /// <summary>
    ///     A speech challenge's difficulty prints only when one is stored (Difficulty above 0), as the CSV column
    ///     does. Near miss: "Difficulty: None" for a challenge without a stored difficulty.
    /// </summary>
    [Fact]
    public void Dialogue_npc_prints_a_challenge_difficulty_only_when_it_is_stored()
    {
        var unstored = StoredInfoFlagsTests.Plugin(0x80, 0x00);
        var stored = unstored with { Difficulty = 4 };

        Assert.Equal(" [dim](Speech Challenge)[/]",
            DialogueCommand.BuildFlagString(unstored, BethesdaGame.FalloutNewVegas));
        Assert.Equal(" [dim](Speech Challenge; Difficulty: Hard)[/]",
            DialogueCommand.BuildFlagString(stored, BethesdaGame.FalloutNewVegas));
    }

    [Fact]
    public void Dialogue_npc_ends_a_New_Vegas_plugin_line_with_its_Say_Once_flag()
    {
        var info = StoredInfoFlagsTests.Plugin(0x04, 0x00);

        // Near misses: nothing (today), the CLI's old word "SayOnce" (fix list R1: the one word list, "Say Once"), or
        // the old note's mapping that read 0x04 as Random End.
        Assert.Equal(" [dim](Say Once)[/]", DialogueCommand.BuildFlagString(info, BethesdaGame.FalloutNewVegas));
        Assert.Equal("", DialogueCommand.BuildFlagString(info, BethesdaGame.Oblivion));
    }
}
