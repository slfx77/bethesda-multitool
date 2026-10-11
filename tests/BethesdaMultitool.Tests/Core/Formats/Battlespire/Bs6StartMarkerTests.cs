using BethesdaMultitool.Core.Formats.Battlespire;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Battlespire;

/// <summary>
///     Pins the marker GAME.EXE's LoadMap starts the player at, as its BS6 loader leaves it at [0x3C338C]
///     (docs/formats/battlespire-game-exe-walk-20261010.md section 1, read and verified 2026-10-10): the start test stores the
///     first <c>start</c> FLAD only while the slot is empty (0x256D1..0x256DD), and a STRU record of kind 0x65 holding 0 or
///     666 stores its own FLAD unconditionally (0x248E6..0x24911), in file order. Every level is written by the scene tests'
///     independent BS6 writer; every expected ordinal follows from those two reads, never from the code under test.
/// </summary>
public sealed class Bs6StartMarkerTests
{
    /// <summary>
    ///     Without a record the first start marker is kept: FLAD 1 of monster1, start, START, user; the later START (which the
    ///     start test also matches) and the user marker are not, and no record value is reported.
    /// </summary>
    [Fact]
    public void FirstStartMarker_IsKept_WhenNoRecordNamesAnother()
    {
        var marker = Find(new Bs6TestLevelBuilder()
            .AddFlat(1, "monster1", (0, 0, 0))
            .AddFlat(2, "start", (10, -5, 20))
            .AddFlat(3, "START", (30, -5, 40))
            .AddFlat(4, "user", (50, -5, 60)));

        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(1, true, null), marker);
    }

    /// <summary>
    ///     L5's case: a user marker loaded after the first start marker carries kind 0x65 holding 0, so the loader stores it
    ///     over the start marker (the first-start reading, FLAD 0, is the near miss).
    /// </summary>
    [Fact]
    public void RecordAfterTheStart_TakesTheSlot()
    {
        var marker = Find(new Bs6TestLevelBuilder()
            .AddFlat(1, "start", (10, -5, 20))
            .AddFlatWithStruct(2, "user", (333, -23, 20828), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(0)));

        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(1, false, 0), marker);
    }

    /// <summary>
    ///     A record loaded BEFORE the first start marker keeps the slot: the start test stores only into an empty slot, so the
    ///     later start marker does not replace the record's FLAD (an unconditional start test would give FLAD 1).
    /// </summary>
    [Fact]
    public void RecordBeforeTheStart_KeepsTheSlot()
    {
        var marker = Find(new Bs6TestLevelBuilder()
            .AddFlatWithStruct(1, "user", (5, -5, 5), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(666))
            .AddFlat(2, "start", (10, -5, 20)));

        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(0, false, 666), marker);
    }

    /// <summary>
    ///     L6's case: the first start marker carries the record itself, so it is still the first start, now with the value
    ///     reported; and of two records the last one loaded wins.
    /// </summary>
    [Fact]
    public void RecordOnTheStart_AndTheLastRecordWins()
    {
        var own = Find(new Bs6TestLevelBuilder()
            .AddFlatWithStruct(1, "start", (-222, -77, -6893), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(0)));
        var last = Find(new Bs6TestLevelBuilder()
            .AddFlatWithStruct(1, "user", (1, -1, 1), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(0))
            .AddFlat(2, "start", (2, -2, 2))
            .AddFlatWithStruct(3, "user", (3, -3, 3), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(666)));

        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(0, true, 0), own);
        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(2, false, 666), last);
    }

    /// <summary>
    ///     Only kind 0x65 with 0 or 666 stores: L5's first start marker carries kind 0x65 holding 472, which does not
    ///     (0x24908 tests 0, 0x248FF 0x29A); kind 0x64 (a door) holding 0 does not; nor does a RAWD shorter than four bytes.
    ///     Each level keeps its first start marker, FLAD 0.
    /// </summary>
    [Fact]
    public void OtherKindsAndValues_DoNotStore()
    {
        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(0, true, null), Find(new Bs6TestLevelBuilder()
            .AddFlatWithStruct(1, "start", (2730, -1073, 40721), Bs6StartMarker.RecordKind, Bs6TestLevelBuilder.Value(472))
            .AddFlat(2, "user", (333, -23, 20828))));
        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(0, true, null), Find(new Bs6TestLevelBuilder()
            .AddFlat(1, "start", (1, -1, 1))
            .AddFlatWithStruct(2, "user", (2, -2, 2), 0x64, Bs6TestLevelBuilder.Value(0))));
        Assert.Equal<Bs6StartMarker?>(new Bs6StartMarker(0, true, null), Find(new Bs6TestLevelBuilder()
            .AddFlat(1, "start", (1, -1, 1))
            .AddFlatWithStruct(2, "user", (2, -2, 2), Bs6StartMarker.RecordKind, [0, 0])));
        Assert.True(Bs6StartMarker.StoresStart(0x65, 666));
        Assert.False(Bs6StartMarker.StoresStart(0x65, 1));
        Assert.False(Bs6StartMarker.StoresStart(0x66, 0));
    }

    /// <summary>A level with neither a start marker nor a record leaves the slot empty: only restart, rstart and user markers.</summary>
    [Fact]
    public void NoStartAndNoRecord_LeavesNone()
    {
        Assert.Null(Find(new Bs6TestLevelBuilder()
            .AddFlat(1, "restart", (1, -1, 1))
            .AddFlat(2, "rstart", (2, -2, 2))
            .AddFlat(3, "user", (3, -3, 3))));
    }

    private static Bs6StartMarker? Find(Bs6TestLevelBuilder builder)
    {
        return Bs6StartMarker.Find(Bs6File.Parse(builder.Build(), "TEST.BS6"));
    }
}
