using BethesdaMultitool.Core.Ui;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The keys of the Faithful walk (<see cref="TravelsWalkKeys" />) and the F1 rows that list them
///     (<see cref="KeyboardShortcutRegistry.FaithfulWalkGroup" />): the arrows, W, A, S and D for the four moves and Q
///     and E for the two sidesteps (the games' arrows; their digits are not taken, TRAVELS-3D S7 1.1).
/// </summary>
public sealed class TravelsWalkKeysTests
{
    // Every key the walk takes and its move, by the virtual key's enum name.
    private static readonly (string Key, TravelsWalkAction Action)[] Taken =
    [
        ("Up", TravelsWalkAction.Forward),
        ("W", TravelsWalkAction.Forward),
        ("Down", TravelsWalkAction.Back),
        ("S", TravelsWalkAction.Back),
        ("Left", TravelsWalkAction.TurnLeft),
        ("A", TravelsWalkAction.TurnLeft),
        ("Right", TravelsWalkAction.TurnRight),
        ("D", TravelsWalkAction.TurnRight),
        ("Q", TravelsWalkAction.SidestepLeft),
        ("E", TravelsWalkAction.SidestepRight)
    ];

    // Keys the walk leaves alone: the games' digits, other keys, and the letters in lower case (the names are ordinal).
    private static readonly string[] NotTaken = ["Number2", "Number4", "Number6", "Number8", "Space", "F", "w", "q"];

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
    ///     Up and W step forward, Down and S back, Left and A turn left, Right and D turn right, Q and E sidestep left and
    ///     right; the digits, Space, F and the lower-case names take nothing; a null name is refused. Control: a
    ///     case-insensitive table gives Forward for "w".
    /// </summary>
    [Fact]
    public void ActionFor_TakesTheArrowsWasdQAndE()
    {
        foreach (var (key, action) in Taken)
        {
            Assert.Equal<TravelsWalkAction?>(action, TravelsWalkKeys.ActionFor(key));
        }

        foreach (var key in NotTaken)
        {
            Assert.Null(TravelsWalkKeys.ActionFor(key));
        }

        Assert.Throws<ArgumentNullException>(() => TravelsWalkKeys.ActionFor(null!));
    }

    /// <summary>
    ///     The F1 sheet's group has six rows; the keys of each row, split on " / ", all take one move; the six rows take
    ///     the six moves, each once; each row's text names its move. Control: a row "Q" described as "Turn a quarter
    ///     left" fails the words check (no "Sidestep").
    /// </summary>
    [Fact]
    public void TheF1Rows_AreTheKeysTheWalkTakes()
    {
        var rows = KeyboardShortcutRegistry.ForGroup(KeyboardShortcutRegistry.FaithfulWalkGroup);
        Assert.Equal(6, rows.Count);
        var found = new List<TravelsWalkAction>(rows.Count);
        foreach (var row in rows)
        {
            var actions = row.Keys.Split(" / ").Select(TravelsWalkKeys.ActionFor).Distinct().ToList();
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
