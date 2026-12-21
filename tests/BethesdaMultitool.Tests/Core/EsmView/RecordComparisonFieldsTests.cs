using BethesdaMultitool.Core.EsmView;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Subrecords;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.EsmView;

public sealed class RecordComparisonFieldsTests
{
    [Fact]
    public void Npc_fields_use_authored_multiplier_and_reference_names()
    {
        var npc = new NpcRecord
        {
            Stats = new ActorBaseSubrecord(0x80, 0, 0, 750, 5, 20, 100, 0, 0, 0, 0, false),
            Class = 0x123, Race = 0x456
        };
        var resolver = new FormIdResolver(new() { [0x123] = "SuperSniper" }, new());
        var fields = RecordComparisonFields.Create(BethesdaGame.FalloutNewVegas, npc, resolver, _ => null);
        Assert.Equal("×0.75 player", fields["Level"]);
        Assert.Equal("SuperSniper", fields["Class"]);
        Assert.Equal("0x00000456", fields["Race"]);
        Assert.False(fields.ContainsKey("Voice Type"));
        Assert.Equal(new[] { "Level", "Class", "Race", "Voice Type", "Factions" },
            RecordComparisonFields.Columns(BethesdaGame.FalloutNewVegas, npc));
    }

    [Fact]
    public void Missing_and_game_specific_fields_do_not_invent_values()
    {
        var fields = RecordComparisonFields.Create(BethesdaGame.Fallout3, new NpcRecord(), FormIdResolver.Empty, _ => null);
        Assert.False(fields.ContainsKey("Level"));
        var ammo = new AmmoRecord { Weight = 0.5f };
        Assert.False(RecordComparisonFields.Create(BethesdaGame.Fallout3, ammo, FormIdResolver.Empty, _ => null).ContainsKey("Weight"));
        Assert.Equal("0.5", RecordComparisonFields.Create(BethesdaGame.FalloutNewVegas, ammo, FormIdResolver.Empty, _ => null)["Weight"]);
        Assert.Empty(RecordComparisonFields.Create(BethesdaGame.Skyrim, new NpcRecord(), FormIdResolver.Empty, _ => null));
    }

    [Fact]
    public void Terminal_placement_count_distinguishes_unavailable_index_from_zero()
    {
        var terminal = new TerminalRecord { Difficulty = 2 };
        var missing = RecordComparisonFields.Create(BethesdaGame.FalloutNewVegas, terminal, FormIdResolver.Empty, _ => null);
        Assert.False(missing.ContainsKey("World Placements"));
        Assert.Equal("Average", missing["Difficulty"]);
        Assert.Equal("0", RecordComparisonFields.Create(BethesdaGame.FalloutNewVegas, terminal, FormIdResolver.Empty, _ => 0)["World Placements"]);
    }
}
