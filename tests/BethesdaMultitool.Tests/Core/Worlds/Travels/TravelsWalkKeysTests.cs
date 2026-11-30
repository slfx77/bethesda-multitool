using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The keys of the Faithful walk (<see cref="TravelsWalkKeys" />) and the F1 rows that list them
///     (<see cref="KeyboardShortcutRegistry.FaithfulWalkGroup" />): W and S (or the up and down arrows) step, A and D
///     (or the side arrows) turn a quarter, and with Shift A and D (or the side arrows) sidestep (the owner's keys,
///     2026-11-30; the games' arrows; their digits are not taken, TRAVELS-3D S7 1.1); Q and E stay the 3D view's.
/// </summary>
public sealed class TravelsWalkKeysTests
{
    // Every key the walk takes and its move, by the virtual key's enum name and the Shift state.
    private static readonly (string Key, bool Shift, TravelsWalkAction Action)[] Taken =
    [
        ("Up", false, TravelsWalkAction.Forward),
        ("W", false, TravelsWalkAction.Forward),
        ("Down", false, TravelsWalkAction.Back),
        ("S", false, TravelsWalkAction.Back),
        ("Left", false, TravelsWalkAction.TurnLeft),
        ("A", false, TravelsWalkAction.TurnLeft),
        ("Right", false, TravelsWalkAction.TurnRight),
        ("D", false, TravelsWalkAction.TurnRight),
        ("Left", true, TravelsWalkAction.SidestepLeft),
        ("A", true, TravelsWalkAction.SidestepLeft),
        ("Right", true, TravelsWalkAction.SidestepRight),
        ("D", true, TravelsWalkAction.SidestepRight),
        ("Up", true, TravelsWalkAction.Forward),
        ("W", true, TravelsWalkAction.Forward),
        ("Down", true, TravelsWalkAction.Back),
        ("S", true, TravelsWalkAction.Back)
    ];

    // Keys the walk leaves alone with or without Shift: the games' digits, Q and E (the 3D view's descend, climb and
    // picks), other keys, and the letters in lower case (the names are ordinal).
    private static readonly string[] NotTaken =
        ["Number2", "Number4", "Number6", "Number8", "Q", "E", "Space", "F", "Shift", "w", "a"];

    // The six moves in the enum's order.
    private static readonly TravelsWalkAction[] AllMoves =
    [
        TravelsWalkAction.Forward,
        TravelsWalkAction.Back,
        TravelsWalkAction.TurnRight,
        TravelsWalkAction.TurnLeft,
        TravelsWalkAction.SidestepLeft,
        TravelsWalkAction.SidestepRight
    ];

    private static readonly string[] ForwardWords = ["forward"];
    private static readonly string[] BackWords = ["back"];
    private static readonly string[] TurnLeftWords = ["Turn", "left"];
    private static readonly string[] TurnRightWords = ["Turn", "right"];
    private static readonly string[] SidestepLeftWords = ["Sidestep", "left"];
    private static readonly string[] SidestepRightWords = ["Sidestep", "right"];

    /// <summary>
    ///     W and Up step forward, S and Down back, A and Left turn left, D and Right turn right; with Shift, A and Left
    ///     sidestep left and D and Right right, while Shift leaves W, S, Up and Down stepping; the digits, Q, E, Space, F,
    ///     Shift itself and the lower-case names take nothing either way; a null name is refused. Controls: a table that
    ///     ignores Shift turns on Shift+A; a table that kept Q and E takes them; a case-insensitive table gives Forward
    ///     for "w".
    /// </summary>
    [Fact]
    public void ActionFor_TakesWasdAndTheArrows_ShiftSidesteps()
    {
        foreach (var (key, shift, action) in Taken)
        {
            Assert.Equal<TravelsWalkAction?>(action, TravelsWalkKeys.ActionFor(key, shift));
        }

        foreach (var key in NotTaken)
        {
            Assert.Null(TravelsWalkKeys.ActionFor(key, false));
            Assert.Null(TravelsWalkKeys.ActionFor(key, true));
        }

        Assert.Throws<ArgumentNullException>(() => TravelsWalkKeys.ActionFor(null!, false));
    }

    /// <summary>
    ///     The F1 sheet's group has six rows; the keys of each row, split on " / " (a "Shift+" prefix read as Shift held),
    ///     all take one move; the six rows take the six moves, each once; each row's text names its move. Controls: a row
    ///     "Shift+A" described as "Turn a quarter left" fails the words check (no "Sidestep"); a row "Q" takes no move.
    /// </summary>
    [Fact]
    public void TheF1Rows_AreTheKeysTheWalkTakes()
    {
        var rows = KeyboardShortcutRegistry.ForGroup(KeyboardShortcutRegistry.FaithfulWalkGroup);
        Assert.Equal(6, rows.Count);
        var found = new List<TravelsWalkAction>(rows.Count);
        foreach (var row in rows)
        {
            var actions = row.Keys.Split(" / ").Select(Chord).Distinct().ToList();
            var action = Assert.Single(actions);
            Assert.NotNull(action);
            foreach (var word in Words(action.Value))
            {
                Assert.Contains(word, row.Action, StringComparison.OrdinalIgnoreCase);
            }

            found.Add(action.Value);
        }

        Assert.Equal(AllMoves, found.Order());
    }

    /// <summary>The move of an F1 key name, "Shift+" read as Shift held.</summary>
    private static TravelsWalkAction? Chord(string keys)
    {
        const string Shift = "Shift+";
        return keys.StartsWith(Shift, StringComparison.Ordinal)
            ? TravelsWalkKeys.ActionFor(keys[Shift.Length..], true)
            : TravelsWalkKeys.ActionFor(keys, false);
    }

    /// <summary>The words a row's text must hold for a move.</summary>
    private static string[] Words(TravelsWalkAction action)
    {
        return action switch
        {
            TravelsWalkAction.Forward => ForwardWords,
            TravelsWalkAction.Back => BackWords,
            TravelsWalkAction.TurnLeft => TurnLeftWords,
            TravelsWalkAction.TurnRight => TurnRightWords,
            TravelsWalkAction.SidestepLeft => SidestepLeftWords,
            _ => SidestepRightWords
        };
    }
}
