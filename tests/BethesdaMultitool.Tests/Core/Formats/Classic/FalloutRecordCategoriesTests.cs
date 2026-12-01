using System.Collections;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Classic;

/// <summary>
///     Where a Fallout install's records sit in the record tree and in <c>stats</c> (F12-SCRIPT-RECORDS,
///     FalloutRecordCategories through ClassicRecordCategories.RowsFor): scripts and message files under Quests &amp;
///     Dialogue, prototypes under World Objects, for the two games only. Before, every type sat under "Other Records".
/// </summary>
public sealed class FalloutRecordCategoriesTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout1)]
    [InlineData(BethesdaGame.Fallout2)]
    public void BothGamesPlaceTheirThreeTypes(BethesdaGame game)
    {
        var rows = ClassicRecordCategories.RowsFor(new RecordCollection { Game = game });

        Assert.Equal(
        [
            ("FSCR", "Quests & Dialogue", "Scripts", "Quests & Dialogue"),
            ("FMSG", "Quests & Dialogue", "Message Files", "Quests & Dialogue"),
            ("FPRO", "World Objects", "Prototypes", "World")
        ], rows.Select(row => (row.RecordType, row.TreeCategory, row.TypeName, row.StatsCategory)));
    }

    [Theory]
    [InlineData(BethesdaGame.FalloutTactics)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    [InlineData(BethesdaGame.FalloutBrotherhoodOfSteel)]
    public void NoOtherFalloutGameTakesTheTable(BethesdaGame game)
    {
        // Near miss: an arm keyed on the games' names ("Fallout") would give Tactics' and New Vegas's loads the table.
        // Tactics has a table of its own since TAC-RECORDS-2 (TacticsRecordCategories), none of whose types is these.
        Assert.DoesNotContain(ClassicRecordCategories.RowsFor(new RecordCollection { Game = game }),
            row => row.RecordType is "FSCR" or "FMSG" or "FPRO");
    }

    [Fact]
    public void TheTreeTakesTheScriptsUnderQuestsAndDialogue()
    {
        // The builder's Pick removes each placed type, so "Other Records" no longer lists it; FPRO, a World Objects
        // type, stays for that category's turn. Near miss: a group left in the catch-all, listed twice.
        var records = new RecordCollection { Game = BethesdaGame.Fallout1 };
        var byType = new Dictionary<string, IList>
        {
            ["FSCR"] = new List<object> { new() },
            ["FPRO"] = new List<object> { new() }
        };

        var groups = ClassicRecordCategories.TakeTreeGroups(records, "Quests & Dialogue", byType);

        Assert.Equal("Scripts", Assert.Single(groups).Name);
        Assert.False(byType.ContainsKey("FSCR"));
        Assert.True(byType.ContainsKey("FPRO"));
    }
}
