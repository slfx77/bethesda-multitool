using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The record of the host's Original Art cover (<see cref="TravelsCoverSwitch" />, design d20 4.2, 4.3 P0.3, 4.7 and
///     D26 under Shared's cover mode): each case feeds the host's public state at its events in the order the host raises
///     them (the cover flag set before <c>ModeChanged</c>, the keep or clear decided before <c>EntryChanged</c>, the
///     settled <c>CoverModeChanged</c> last) and pins the walk's action.
/// </summary>
public sealed class TravelsCoverSwitchTests
{
    private const string MapA = "travels/dungeon/2";
    private const string MapC = "travels/dungeon/3";
    private const string MapD = "travels/dungeon/7";

    /// <summary>
    ///     Original Art from the solo 2D map that carried a place: <c>ModeChanged</c> into solo 3D with the bool and the
    ///     flag set moves the walk to that place, and the settled change only applies the walk's pose again. An unmoved map
    ///     keeps the walk where it is. Controls that must fail: a classifier that ignores the bool (a pane activation in
    ///     split view, or a selector "3D" from split, has it false) moves the walk there; one that ignores the flag moves
    ///     it on a plain "3D"; one that forgets the <c>ModeChanged</c> records the change again as entered from 3D.
    /// </summary>
    [Fact]
    public void OriginalArtFromSoloTwoD_TakesTheCarriedPlace_AndTheSettledChangeOnlyReapplies()
    {
        var carried = new TravelsCoverSwitch();
        Assert.Equal(TravelsCoverAction.EnterFromMap, carried.ModeChanged(true, false, true, true, true));
        Assert.True(carried.HandledAtModeChange);
        Assert.Equal(TravelsCoverAction.Reapply, carried.CoverChanged(true, MapA, false));
        Assert.True(carried.Shown);
        Assert.Equal(MapA, carried.EntryId);
        Assert.False(carried.HandledAtModeChange);

        var unmoved = new TravelsCoverSwitch();
        Assert.Equal(TravelsCoverAction.KeepFromMap, unmoved.ModeChanged(true, false, true, true, false));
        Assert.Equal(TravelsCoverAction.Reapply, unmoved.CoverChanged(true, MapA, false));

        var others = new TravelsCoverSwitch();
        Assert.Equal(TravelsCoverAction.None, others.ModeChanged(true, false, false, true, true));
        Assert.Equal(TravelsCoverAction.None, others.ModeChanged(true, false, true, false, true));
        Assert.Equal(TravelsCoverAction.None, others.ModeChanged(true, true, true, true, true));
        Assert.Equal(TravelsCoverAction.None, others.ModeChanged(false, false, true, true, true));
        Assert.False(others.HandledAtModeChange);
    }

    /// <summary>
    ///     Original Art chosen while the 3D view shows raises no <c>ModeChanged</c>, and "2D + Original Art" none that
    ///     the switch classifies (the bool is false beside the map): either settled change records the 3D camera and
    ///     begins the walk at the 3D eye. A <c>ModeChanged</c> while the cover already shows (a pane activation, or a
    ///     re-split) moves nothing. Control that must fail: a cover-on read as from the map (Reapply).
    /// </summary>
    [Fact]
    public void OriginalArtWhileTheSceneShows_IsEnteredFromTheScene()
    {
        var solo = new TravelsCoverSwitch();
        Assert.Equal(TravelsCoverAction.EnterFromScene, solo.CoverChanged(true, MapA, false));
        Assert.Equal(TravelsCoverAction.None, solo.ModeChanged(true, false, true, true, true));
        Assert.False(solo.HandledAtModeChange);

        var beside = new TravelsCoverSwitch();
        Assert.Equal(TravelsCoverAction.None, beside.ModeChanged(true, true, false, true, true));
        Assert.Equal(TravelsCoverAction.EnterFromScene, beside.CoverChanged(true, MapA, false));
    }

    /// <summary>
    ///     The record follows the cover (4.7): chosen on map A, kept across an entry C the walk opens (offered, opening in
    ///     3D), then left on C by any item ("3D", "2D + 3D" or "2D" all clear the flag): the return. Left on A without
    ///     an entry change: the return. Control that must fail: the old "chosen on" rule (a cover-off on an entry other
    ///     than A is an entry change) drops it on C.
    /// </summary>
    [Fact]
    public void TheCoverKeptAcrossAnEntryTheWalkOpened_ReturnsWhenLeftThere()
    {
        var kept = new TravelsCoverSwitch();
        Assert.Equal(TravelsCoverAction.EnterFromScene, kept.CoverChanged(true, MapA, false));
        kept.EntryChanged(MapC, true, true);
        Assert.Equal(MapC, kept.EntryId);
        Assert.Equal(TravelsCoverAction.Return, kept.CoverChanged(false, MapC, false));
        Assert.False(kept.Shown);
        Assert.Null(kept.EntryId);

        var stayed = new TravelsCoverSwitch();
        stayed.CoverChanged(true, MapA, false);
        Assert.Equal(TravelsCoverAction.Return, stayed.CoverChanged(false, MapA, false));
    }

    /// <summary>
    ///     A catalog pick of map D (it opens in 2D, so the host clears the cover before <c>EntryChanged</c> and settles the
    ///     clear right after it) drops the record and returns nothing, whatever the flag reads at <c>EntryChanged</c>
    ///     (the record never reads it). An entry the mode does not offer, opened in 3D, does not move the record either.
    ///     A source that closes or reopens (the Game lens switch) drops it. Controls that must fail: a rule that returns
    ///     on every cover-off returns at D; a record moved by any entry opened in 3D returns at E.
    /// </summary>
    [Fact]
    public void ACoverDroppedWithItsEntryOrSource_ReturnsNothing()
    {
        var picked = new TravelsCoverSwitch();
        picked.CoverChanged(true, MapA, false);
        picked.EntryChanged(MapD, true, false);
        Assert.Equal(MapA, picked.EntryId);
        Assert.Equal(TravelsCoverAction.Drop, picked.CoverChanged(false, MapD, false));
        Assert.Null(picked.EntryId);

        var unoffered = new TravelsCoverSwitch();
        unoffered.CoverChanged(true, MapA, false);
        unoffered.EntryChanged("arena/mif/START.MIF", false, true);
        Assert.Equal(TravelsCoverAction.Drop, unoffered.CoverChanged(false, "arena/mif/START.MIF", false));

        var closed = new TravelsCoverSwitch();
        closed.CoverChanged(true, MapA, false);
        Assert.Equal(TravelsCoverAction.Drop, closed.CoverChanged(false, MapA, true));
        Assert.False(closed.Shown);
        Assert.Null(closed.EntryId);
        Assert.Equal(TravelsCoverAction.None, closed.CoverChanged(false, null, true));
        Assert.Equal(TravelsCoverAction.EnterFromScene, closed.CoverChanged(true, MapA, false));
    }

    /// <summary>
    ///     A change superseded before it settles merges into no net change: Original Art from 2D, then "2D" before the
    ///     scene was ready, settles once with the flag off: nothing, and the next cover-on from 3D is entered from the
    ///     scene, not reapplied. <c>EntryChanged</c> forgets a <c>ModeChanged</c> left unsettled. Controls that must
    ///     fail: a record that keeps the handled mark across the merged change, or across the entry change, reapplies.
    /// </summary>
    [Fact]
    public void AMergedOrInterruptedChange_LeavesNoMark()
    {
        var merged = new TravelsCoverSwitch();
        merged.ModeChanged(true, false, true, true, true);
        Assert.Equal(TravelsCoverAction.None, merged.CoverChanged(false, MapA, false));
        Assert.False(merged.HandledAtModeChange);
        Assert.Equal(TravelsCoverAction.EnterFromScene, merged.CoverChanged(true, MapA, false));

        var interrupted = new TravelsCoverSwitch();
        interrupted.ModeChanged(true, false, true, true, true);
        interrupted.EntryChanged(MapC, true, true);
        Assert.False(interrupted.HandledAtModeChange);
        Assert.Equal(TravelsCoverAction.EnterFromScene, interrupted.CoverChanged(true, MapC, false));
    }
}
