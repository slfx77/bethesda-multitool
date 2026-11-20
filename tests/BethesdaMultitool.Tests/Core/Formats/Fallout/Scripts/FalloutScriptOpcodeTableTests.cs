using BethesdaMultitool.Core.Formats.Fallout.Scripts;
using BethesdaMultitool.Core.Games;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Fallout.Scripts;

/// <summary>
///     The two generated tables (REPORT.md part 2; VERIFY.md V3, V4): 340 values each, 0x8000 to 0x8155 without 0x807D
///     and 0x807E, the same set in both, and exactly 7 values bound to another function in each game. The silent near
///     miss is pinned by name: on a Fallout script the Fallout 2 table turns barter_offer into wm_area_set_pos and
///     barter_asking into set_exit_grids with the same pop count, so no stack check can see it.
/// </summary>
public sealed class FalloutScriptOpcodeTableTests
{
    private static readonly int[] GameBound = [0x80B2, 0x80CF, 0x80E1, 0x80E2, 0x80E5, 0x80E6, 0x8109];

    [Fact]
    public void EachTableHolds340ValuesAndTheSameSet()
    {
        var fallout = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout1);
        var fallout2 = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout2);
        var expected = Enumerable.Range(0x8000, 0x156).Where(v => v is not (0x807D or 0x807E)).ToList();

        Assert.Equal(340, fallout.Opcodes.Count);
        Assert.Equal(340, fallout2.Opcodes.Count);
        Assert.Equal(expected, fallout.Opcodes.Select(o => o.Value));
        Assert.Equal(expected, fallout2.Opcodes.Select(o => o.Value));
        Assert.Null(fallout.Find(0x807D));
        Assert.Null(fallout.Find(0x0001)); // bit 15 clear: "Bad opcode"
        Assert.Equal(BethesdaGame.Fallout1, fallout.Game);
        Assert.Equal(BethesdaGame.Fallout2, fallout2.Game);
    }

    [Fact]
    public void TheTablesDifferAtExactlyTheSevenGameBoundValues()
    {
        var fallout = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout1);
        var fallout2 = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout2);
        var differ = fallout.Opcodes.Zip(fallout2.Opcodes)
            .Where(p => p.First.Name != p.Second.Name || p.First.Pops != p.Second.Pops
                                                      || p.First.Pushes != p.Second.Pushes)
            .Select(p => p.First.Value).ToList();

        Assert.Equal(GameBound, differ);
        Assert.All(GameBound, v => Assert.Equal(FalloutOpcodeEvidence.OneExecutable, fallout2.Find(v)!.EffectEvidence));
    }

    [Fact]
    public void TheSilentNearMissIsPinnedByName()
    {
        var fallout = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout1);
        var fallout2 = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout2);

        Assert.Equal("barter_offer", fallout.Find(0x80E5)!.Name);
        Assert.Equal("wm_area_set_pos", fallout2.Find(0x80E5)!.Name);
        Assert.Equal((3, 0), (fallout.Find(0x80E5)!.Pops, fallout.Find(0x80E5)!.Pushes));
        Assert.Equal((3, 0), (fallout2.Find(0x80E5)!.Pops, fallout2.Find(0x80E5)!.Pushes));
        Assert.Equal("barter_asking", fallout.Find(0x80E6)!.Name);
        Assert.Equal("set_exit_grids", fallout2.Find(0x80E6)!.Name);
        Assert.Equal("tile_in_tile_rect", fallout2.Find(0x80CF)!.Name);
        Assert.Equal((5, 1), (fallout2.Find(0x80CF)!.Pops, fallout2.Find(0x80CF)!.Pushes));
    }

    [Fact]
    public void TheVerifiersCorrectionsAreApplied()
    {
        // VERIFY.md V4: 802E, 807F, 808C and 8091 carry no effect (the readers differ, no build uses them); 8086 is
        // 5,0 from the executable; critter_add_trait pushes its result.
        foreach (var game in new[] { BethesdaGame.Fallout1, BethesdaGame.Fallout2 })
        {
            var table = FalloutScriptOpcodeTable.For(game);
            foreach (var value in new[] { 0x802E, 0x807F, 0x808C, 0x8091 })
            {
                var opcode = table.Find(value)!;
                Assert.True(opcode.IsEffectUnsettled);
                Assert.Null(opcode.EffectEvidence);
                Assert.NotNull(opcode.Note);
            }

            Assert.Equal((5, 0), (table.Find(0x8086)!.Pops, table.Find(0x8086)!.Pushes));
            Assert.Equal(1, table.Find(0x8102)!.Pushes);
            Assert.False(table.Find(0x8005)!.HasEffect);
            Assert.False(table.Find(0x8005)!.IsEffectUnsettled);
            Assert.Equal(FalloutScriptControlKind.While, table.Find(0x8030)!.Control);
        }
    }

    [Fact]
    public void EachEngineNamesItsOwnHandlers()
    {
        // 90 Fallout scripts define description_p_proc, which the 1997 engine's table does not hold.
        var fallout = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout1);
        var fallout2 = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout2);

        Assert.Equal(24, fallout.HandlerNames.Count);
        Assert.Equal(28, fallout2.HandlerNames.Count);
        Assert.True(fallout.IsHandlerName("talk_p_proc"));
        Assert.False(fallout.IsHandlerName("description_p_proc"));
        Assert.True(fallout2.IsHandlerName("description_p_proc"));
        Assert.False(fallout2.IsHandlerName("none_x_bad"));
        Assert.Equal("FALLOUTW 0x507658, 24 slots", fallout.HandlerSource);
        Assert.Equal("FALLOUT2 0x51c588, 28 slots", fallout2.HandlerSource);
        Assert.Equal(FalloutOpcodeEvidence.OneExecutable, FalloutScriptOpcodeTable.HandlerNamesEvidence);
        Assert.Equal("desc_p_proc", fallout.HandlerNames[3]);
        Assert.Equal("description_p_proc", fallout2.HandlerNames[3]);
    }

    [Theory]
    [InlineData(0x8121, 5, 0)]
    [InlineData(0x80DE, 5, 0)]
    [InlineData(0x811F, 4, 0)]
    [InlineData(0x8120, 3, 0)]
    [InlineData(0x811E, 2, 0)]
    [InlineData(0x8105, 2, 1)]
    public void TheDialogueEffectsAreTheSameInBothTables(int value, int pops, int pushes)
    {
        // giq_option, start_gdialog, gsay_option, gsay_message, gsay_reply, message_str: the later packages stand on
        // these, and a giq_option read as 4 is a near miss no default test saw before (VERIFY.md V7).
        foreach (var game in new[] { BethesdaGame.Fallout1, BethesdaGame.Fallout2 })
        {
            var opcode = FalloutScriptOpcodeTable.For(game).Find(value)!;
            Assert.Equal((pops, pushes), (opcode.Pops, opcode.Pushes));
        }
    }

    [Fact]
    public void TheGameBoundValuesAreReadFromTheTablesAndSharedNamesStayApart()
    {
        var fallout = FalloutScriptOpcodeTable.For(BethesdaGame.Fallout1);

        Assert.Equal(GameBound, FalloutScriptOpcodeTable.GameBoundValues.Order());
        Assert.Equal("call_8005", fallout.DisplayName(0x8005)); // both values of a shared name carry their value
        Assert.Equal("call_8006", fallout.DisplayName(0x8006));
        Assert.Equal("spawn_8008", fallout.DisplayName(0x8008));
        Assert.Equal("spawn_800A", fallout.DisplayName(0x800A));
        Assert.Equal("gsay_reply", fallout.DisplayName(0x811E));
    }

    [Fact]
    public void AnyOtherGameHasNoTable()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => FalloutScriptOpcodeTable.For(BethesdaGame.FalloutTactics));
    }
}
