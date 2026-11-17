using System.Globalization;
using BethesdaMultitool.Core.EsmView.Dialogue;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Localization;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView.Dialogue;

/// <summary>
///     NV-INFO-FLAGS fix list S1: the Dialogue tab's two Core surfaces on a New Vegas plugin INFO (DATA in
///     SerializedInfoData, InfoFlags 0). The conversation row's flag words (ResponseRowPlan.Row, the stated exception
///     to the one word list: only "Goodbye" and "Say once") and the Details Flags and Extended Flags rows
///     (DialogueRecordDetailBuilder.BuildRecordDetailRows: every set bit by the one word list, the hex kept).
///     Synthetic records; the localized words come from the app's English catalog.
/// </summary>
public sealed class StoredInfoFlagsTabTests
{
    private static readonly string[] GoodbyeOnly = ["Goodbye"];

    [Fact]
    public void The_row_says_Goodbye_for_New_Vegas_and_nothing_when_the_game_is_left_out()
    {
        var info = StoredInfoFlagsTests.Plugin(0x01, 0x00);

        var stated = ResponseRowPlan.Row(info, 1, _ => "Speaker", ResponseWhen.None, true, English(),
            game: BethesdaGame.FalloutNewVegas);
        var leftOut = ResponseRowPlan.Row(info, 1, _ => "Speaker", ResponseWhen.None, true, English());

        Assert.Equal(GoodbyeOnly, stated.FlagWords);
        // Near miss: a caller that leaves the game out reads the model's flags, 0 for a plugin.
        Assert.Empty(leftOut.FlagWords);
    }

    [Fact]
    public void Details_name_both_flag_bytes_by_the_one_word_list()
    {
        var info = StoredInfoFlagsTests.Plugin(0x04, 0x01);

        var rows = DialogueRecordDetailBuilder.BuildRecordDetailRows(info, null, _ => "?", _ => "?",
            game: BethesdaGame.FalloutNewVegas);

        // Near misses: no rows (the model's 0), the old words ("SayOnce"), the Extended Flags row as bare hex.
        Assert.Equal("0x04 (Say Once)", Assert.Single(rows, row => row.Label == "Flags").Value);
        Assert.Equal("0x01 (Say Once a Day)", Assert.Single(rows, row => row.Label == "Extended Flags").Value);
    }

    private static Slfx77.Multitool.Core.Localization.IStringCatalog English() =>
        ApplicationStrings.Create(CultureInfo.GetCultureInfo("en-US"));
}
