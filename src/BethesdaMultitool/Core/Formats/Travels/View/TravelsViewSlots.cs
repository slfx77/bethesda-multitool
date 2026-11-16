using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>What one of the view's object slots holds while the slots are filled.</summary>
internal enum TravelsSlotState
{
    /// <summary>Nothing yet: an object may be stored here.</summary>
    Empty,

    /// <summary>The slot's cell is rock (the game's WALL or ROCK marker).</summary>
    Wall,

    /// <summary>A hiding rule blanked the slot (the game's HIDDEN marker).</summary>
    Hidden,

    /// <summary>An object was stored here.</summary>
    Object
}

/// <summary>
///     The thirteen object slots of the Stormhold and Dawnstar view: the cell each stands for, the hiding pass over the
///     view window, Stormhold's placement guards, and the order the slots are drawn in.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> Read from both games' classes with <c>javap</c> as a behavior oracle and written down as a
///         specification (TRAVELS-3D S6-slots-dawnstar 1 to 4, S6-slots-stormhold 1 to 4); clean room: nothing is
///         transliterated. The two games share the slots, the hiding rules and the drawing order.
///     </para>
///     <para>
///         <b>Slots.</b> Slot k stands for the cell at a sideways offset L (negative to the player's left) and a forward
///         distance F: 0 (-1, 1), 1 (0, 1), 2 (1, 1), 3 (-2, 2), 4 (-1, 2), 5 (0, 2), 6 (1, 2), 7 (2, 2), 8 (-2, 3),
///         9 (-1, 3), 10 (0, 3), 11 (1, 3), 12 (2, 3). Only slots 1, 4, 5, 6, 8, 9, 10, 11 and 12 ever hold an object;
///         slots 0, 2, 3 and 7 exist for the hiding rules.
///     </para>
///     <para>
///         <b>Hiding.</b> Every slot starts empty; a slot whose cell has bit 1 becomes a wall; then eleven rules run once,
///         in the order of their trigger slot, each hiding its slots when its trigger is blocked (a wall or hidden) at
///         the moment it runs. The single ordered pass is the rule, not a closure: rock at (0, 3) alone hides slots 9,
///         11 and 12 but not 8.
///     </para>
///     <para>
///         <b>Guards (Stormhold).</b> Stormhold writes an object into its slot only when none of the slot's guard slots
///         is blocked at that moment; the slot itself is never tested. Dawnstar stores an object only while its slot is
///         still empty (the caller's test).
///     </para>
/// </remarks>
internal static class TravelsViewSlots
{
    /// <summary>The slots.</summary>
    public const int Count = 13;

    // S6-slots-dawnstar 1.1 = S6-slots-stormhold 1.1: the cell of each slot as (L, F).
    // Retained record: docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: objects"
    /// <summary>The cell each slot stands for, as (sideways offset, forward distance), slot 0 first.</summary>
    public static ImmutableArray<(int Lateral, int Forward)> Cells { get; } =
    [
        (-1, 1), (0, 1), (1, 1), (-2, 2), (-1, 2), (0, 2), (1, 2), (2, 2), (-2, 3), (-1, 3), (0, 3), (1, 3), (2, 3)
    ];

    // S6-slots-dawnstar 4 step 3, S6-slots-stormhold 4.2 item 2: far left to right, then mid, then near.
    /// <summary>The slots that can hold an object, in the order the game draws them.</summary>
    public static ImmutableArray<int> DrawOrder { get; } = [8, 9, 10, 11, 12, 4, 5, 6, 1];

    // S6-slots-dawnstar 3 step C, S6-slots-stormhold 3.2: the slots each trigger slot hides, by trigger (8 and 12
    // have no rule).
    private static readonly ImmutableArray<ImmutableArray<int>> HiddenBy =
    [
        [4, 8, 9],
        [0, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12],
        [6, 11, 12],
        [8],
        [8, 9],
        [9, 10, 11, 4, 6],
        [11, 12],
        [12],
        [],
        [8],
        [9, 11],
        [12],
        []
    ];

    // S6-slots-stormhold 3.3: the guard slots of each slot (slots 0, 2, 3 and 7 are never written).
    private static readonly ImmutableArray<ImmutableArray<int>> Guards =
    [
        [],
        [],
        [],
        [],
        [0, 1, 5],
        [1],
        [1, 2, 5],
        [],
        [0, 1, 3, 4, 9],
        [0, 1, 4, 5, 10],
        [1, 5],
        [1, 2, 5, 6, 10],
        [1, 2, 6, 7, 11]
    ];

    /// <summary>
    ///     The position of a cell relative to the player: the sideways offset (positive to the player's right) and the
    ///     forward distance, turned by the facing (S6-slots-dawnstar 2.3; S6-slots-stormhold 1.2).
    /// </summary>
    /// <param name="playerX">The player's column.</param>
    /// <param name="playerY">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="x">The cell's column.</param>
    /// <param name="y">The cell's row.</param>
    /// <returns>(L, F).</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static (int Lateral, int Forward) Relative(int playerX, int playerY, int facing, int x, int y)
    {
        return facing switch
        {
            1 => (x - playerX, playerY - y),
            2 => (y - playerY, x - playerX),
            3 => (playerX - x, y - playerY),
            4 => (playerY - y, playerX - x),
            _ => throw new ArgumentOutOfRangeException(nameof(facing), facing,
                "A facing is 1 to 4 (north, east, south, west).")
        };
    }

    /// <summary>The slot that a cell lands in, among the slots that can hold an object.</summary>
    /// <param name="playerX">The player's column.</param>
    /// <param name="playerY">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="x">The cell's column.</param>
    /// <param name="y">The cell's row.</param>
    /// <returns>1, 4, 5, 6, 8, 9, 10, 11 or 12, or null when no such slot stands for the cell.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static int? SlotOf(int playerX, int playerY, int facing, int x, int y)
    {
        var relative = Relative(playerX, playerY, facing, x, y);
        foreach (var slot in DrawOrder)
        {
            if (Cells[slot] == relative)
            {
                return slot;
            }
        }

        return null;
    }

    /// <summary>The hiding pass over a view window (see the type remarks).</summary>
    /// <param name="window">The view window the slots read.</param>
    /// <returns>A new array of the 13 slot states.</returns>
    /// <exception cref="ArgumentNullException">The window is null.</exception>
    public static TravelsSlotState[] Hide(TravelsViewWindow window)
    {
        ArgumentNullException.ThrowIfNull(window);
        var states = new TravelsSlotState[Count];
        for (var slot = 0; slot < Count; slot++)
        {
            var (lateral, forward) = Cells[slot];
            if ((window[lateral, forward] & TravelsCellBits.Rock) != 0)
            {
                states[slot] = TravelsSlotState.Wall;
            }
        }

        for (var trigger = 0; trigger < Count; trigger++)
        {
            if (!IsBlocked(states[trigger]))
            {
                continue;
            }

            foreach (var slot in HiddenBy[trigger])
            {
                states[slot] = TravelsSlotState.Hidden;
            }
        }

        return states;
    }

    /// <summary>Whether Stormhold writes an object into a slot: none of its guard slots is blocked.</summary>
    /// <param name="slot">The slot: 1, 4, 5, 6, 8, 9, 10, 11 or 12.</param>
    /// <param name="states">The 13 slot states at that moment.</param>
    /// <returns>True when the object is written.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The slot never holds an object.</exception>
    /// <exception cref="ArgumentException">The states are not 13.</exception>
    public static bool GuardPasses(int slot, ReadOnlySpan<TravelsSlotState> states)
    {
        CheckDrawable(slot);
        if (states.Length != Count)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"The view has {Count} slots; {states.Length} states were given."), nameof(states));
        }

        foreach (var guard in Guards[slot])
        {
            if (IsBlocked(states[guard]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>The distance of a slot: 0 near (slot 1), 1 mid (4 to 6), 2 far (8 to 12).</summary>
    /// <param name="slot">The slot.</param>
    /// <returns>0, 1 or 2.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The slot never holds an object.</exception>
    public static int Distance(int slot)
    {
        CheckDrawable(slot);
        if (slot == 1)
        {
            return 0;
        }

        return slot <= 6 ? 1 : 2;
    }

    /// <summary>Whether a state blocks: a wall or hidden.</summary>
    private static bool IsBlocked(TravelsSlotState state)
    {
        return state is TravelsSlotState.Wall or TravelsSlotState.Hidden;
    }

    /// <summary>Refuses a slot that never holds an object.</summary>
    private static void CheckDrawable(int slot)
    {
        if (!DrawOrder.Contains(slot))
        {
            throw new ArgumentOutOfRangeException(nameof(slot), slot,
                "Only slots 1, 4, 5, 6, 8, 9, 10, 11 and 12 hold an object.");
        }
    }
}
