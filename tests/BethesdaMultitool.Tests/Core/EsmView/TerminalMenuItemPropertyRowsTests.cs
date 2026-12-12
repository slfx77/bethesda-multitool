using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

public sealed class TerminalMenuItemPropertyRowsTests
{
    [Fact]
    public void MenuItemsRetainOrderTextLinksConditionsAndLabeledCode()
    {
        const string source = "; authored comment\r\nSetEnemy BrotherhoodTurretFaction BrotherhoodSteelFaction";
        const string decompiled = "SetEnemy BrotherhoodTurretFaction BrotherhoodSteelFaction";
        var records = new RecordCollection { Game = BethesdaGame.FalloutNewVegas };
        var terminal = new TerminalRecord
        {
            MenuItems =
            [
                new TerminalMenuItem
                {
                    Text = "First choice",
                    ResultText = "Resetting targeting parameters...",
                    DisplayNoteFormId = 0x000B7F4A,
                    SubTerminal = 0x00166B52,
                    SourceText = source,
                    DecompiledText = decompiled,
                    CompiledData = [0x01, 0x02],
                    ReferencedObjects = [0x000E2810],
                    Conditions = [new DialogueCondition { FunctionIndex = 1, ComparisonValue = 1 }]
                },
                new TerminalMenuItem { Text = "Second choice" }
            ]
        };

        var groups = TerminalMenuItemPropertyRows.Create(terminal, records, resolver: null);
        Assert.Equal(["Menu Item [1] First choice", "Menu Item [2] Second choice"], groups.Select(group => group.Name));
        Assert.All(groups, group => Assert.True(group.IsLineGroup));
        var rows = Assert.IsType<List<EsmPropertyEntry>>(groups[0].SubItems);
        Assert.Contains(rows, row => row.Name == "Result Text" && row.Value == "Resetting targeting parameters...");
        Assert.Contains(rows, row => row.Name == "Display Note" && row.LinkedFormId == 0x000B7F4A);
        Assert.Contains(rows, row => row.Name == "Sub-menu" && row.LinkedFormId == 0x00166B52);
        Assert.Contains(rows, row => row.Name == "Conditions" && row.HeadingCount == 1);
        Assert.Contains(rows, row => row.Value.Contains("GetDistance", StringComparison.Ordinal));
        Assert.Contains(rows, row => row.LinkedFormId == 0x000E2810);
        Assert.Equal([source, decompiled], rows.Where(row => row.IsCode).Select(row => row.Value));
        Assert.Contains(rows, row => row.Name == "Result Script: Source (SCTX)");
        Assert.Contains(rows, row => row.Name == "Result Script: Reconstruction (SCDA)");
        Assert.DoesNotContain(rows, row => row.Value.Contains("System.", StringComparison.Ordinal));
    }
}
