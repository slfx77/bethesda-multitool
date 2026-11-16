using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Formats.Travels.View;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     The view's object slots: the cell of each, the hiding pass and Stormhold's guards, every expected value worked
///     by hand from TRAVELS-3D S6-slots-dawnstar 1 to 3 and S6-slots-stormhold 1 to 3.
/// </summary>
public sealed class TravelsViewSlotsTests
{
    // S6-slots-dawnstar 3 "The one asymmetry": rock at (0, 3) alone.
    private static readonly Dictionary<(int L, int F), TravelsCellBits> RockAheadThree = new()
    {
        [(0, 3)] = TravelsCellBits.Rock
    };

    // Step B makes slot 10 a wall; R10 hides 9 and 11; R11 (11 now hidden) hides 12; R9 ran before 9 was hidden, so
    // slot 8 stays empty.
    private static readonly TravelsSlotState[] RockAheadThreeStates =
    [
        TravelsSlotState.Empty, TravelsSlotState.Empty, TravelsSlotState.Empty, TravelsSlotState.Empty,
        TravelsSlotState.Empty, TravelsSlotState.Empty, TravelsSlotState.Empty, TravelsSlotState.Empty,
        TravelsSlotState.Empty, TravelsSlotState.Hidden, TravelsSlotState.Wall, TravelsSlotState.Hidden,
        TravelsSlotState.Hidden
    ];

    /// <summary>
    ///     An object at (12, 7) seen from (10, 10): facing north it is 2 to the right and 3 ahead, slot 12; facing east
    ///     (-3, 2), which no slot stands for; facing south (-2, -3); facing west (3, -2) (S6-slots-dawnstar 2.3 table:
    ///     c = 3 + dx, r = 3 - dy). S6-slots-dawnstar 9.1's eastward chest (12, 10) from (10, 10) is (0, 2), slot 5. A
    ///     cell of slot 0, (9, 9) facing north, is no object slot. Control (S6-slots-dawnstar mutation 5, the lateral
    ///     positive to the left): the northward object would be (-2, 3), slot 8.
    /// </summary>
    [Fact]
    public void Relative_TurnsWithTheFacing()
    {
        Assert.Equal((2, 3), TravelsViewSlots.Relative(10, 10, 1, 12, 7));
        Assert.Equal(12, TravelsViewSlots.SlotOf(10, 10, 1, 12, 7));
        Assert.Equal((-3, 2), TravelsViewSlots.Relative(10, 10, 2, 12, 7));
        Assert.Null(TravelsViewSlots.SlotOf(10, 10, 2, 12, 7));
        Assert.Equal((-2, -3), TravelsViewSlots.Relative(10, 10, 3, 12, 7));
        Assert.Equal((3, -2), TravelsViewSlots.Relative(10, 10, 4, 12, 7));
        Assert.Equal((0, 2), TravelsViewSlots.Relative(10, 10, 2, 12, 10));
        Assert.Equal(5, TravelsViewSlots.SlotOf(10, 10, 2, 12, 10));
        Assert.Null(TravelsViewSlots.SlotOf(10, 10, 1, 9, 9));
    }

    /// <summary>
    ///     Rock at (0, 3) only: slots 9, 11 and 12 are hidden and slot 10 a wall, but slot 8 stays empty (the rules run
    ///     once, in order: R9 runs before R10 hides 9). Control: a closure that reruns the rules until nothing changes
    ///     hides slot 8 too.
    /// </summary>
    [Fact]
    public void Hide_IsOneOrderedPass()
    {
        var window = TravelsViewWindow.Fill(TravelsViewTestWorlds.Window(RockAheadThree), 0, 0, 1);

        Assert.Equal(RockAheadThreeStates, TravelsViewSlots.Hide(window));
    }

    /// <summary>
    ///     The same window: Stormhold's guard of slot 8 (0, 1, 3, 4, 9) refuses it, because slot 9 is hidden
    ///     (S6-slots-stormhold scene 6); slot 5 (guard 1) and slot 1 (no guard) pass. Control (S6-slots-stormhold M5, no
    ///     guard): slot 8 would be written, as the hiding pass left it empty.
    /// </summary>
    [Fact]
    public void Guard_RefusesSlot8BehindAHiddenSlot9()
    {
        var states = TravelsViewSlots.Hide(TravelsViewWindow.Fill(TravelsViewTestWorlds.Window(RockAheadThree), 0, 0,
            1));

        Assert.Equal(TravelsSlotState.Empty, states[8]);
        Assert.False(TravelsViewSlots.GuardPasses(8, states));
        Assert.True(TravelsViewSlots.GuardPasses(5, states));
        Assert.True(TravelsViewSlots.GuardPasses(1, states));
    }
}
