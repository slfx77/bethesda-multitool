using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Core.Formats.Travels.View;

/// <summary>
///     The cells in front of the player that the Stormhold and Dawnstar view reads: nine slots at each forward distance,
///     filled from a cell read for a cell and a facing.
/// </summary>
/// <remarks>
///     <para>
///         <b>Slots.</b> The game keeps nine slots for each forward distance F of 0 to 4. At F 1 it writes slots 0 to 4
///         with the sideways offsets L = slot - 2, at F 2 slots 0 to 6 with L = slot - 3, at F 3 and 4 slots 0 to 8 with
///         L = slot - 4. A slot the table does not write stays 0 (open). The cell of (L, F) turns with the facing: north
///         (x + L, y - F), east (x + F, y + L), south (x - L, y + F), west (x - F, y - L).
///     </para>
///     <para>
///         <b>F = 0.</b> The game fills F = 0 as well; this window does not, because the wall pass never reads it. The
///         only effect is that a malformed graph read only at F = 0 is not refused here. A facing outside 1 to 4 is
///         refused (the game would keep its previous window). Written from the clean-room specification of the games'
///         view code (TRAVELS-3D S6 4), itself read from the games' classes with <c>javap</c> as a behavior oracle;
///         nothing is transliterated.
///     </para>
/// </remarks>
internal sealed class TravelsViewWindow
{
    /// <summary>The nearest forward distance the window holds.</summary>
    public const int FirstForward = 1;

    /// <summary>The farthest forward distance the window holds.</summary>
    public const int LastForward = 4;

    /// <summary>The slots at each forward distance.</summary>
    private const int SlotsPerForward = 9;

    /// <summary>The largest offset between a slot and its sideways offset (F 3 and 4).</summary>
    private const int LargestSlotOffset = 4;

    // S6 4.1: nine slots for each F of 0 to 4, slot k at F at index 9 F + k.
    // Retained record: docs/formats/reference/travels-mobile.md, "Stormhold and Dawnstar: the game's screen"
    private readonly TravelsCellBits[] _slots = new TravelsCellBits[SlotsPerForward * (LastForward + 1)];

    private TravelsViewWindow()
    {
    }

    /// <summary>The value of the cell at a sideways offset and a forward distance.</summary>
    /// <param name="lateral">The sideways offset, negative to the left.</param>
    /// <param name="forward">The forward distance, 1 to 4.</param>
    /// <returns>The value the cell read gave.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The window holds no cell there.</exception>
    public TravelsCellBits this[int lateral, int forward]
    {
        get
        {
            if (forward < FirstForward || forward > LastForward)
            {
                throw NoCell(lateral, forward);
            }

            var slot = lateral + SlotOffset(forward);
            if (slot < 0 || slot >= SlotCount(forward))
            {
                throw NoCell(lateral, forward);
            }

            return _slots[SlotsPerForward * forward + slot];
        }
    }

    /// <summary>Fills a window for a cell and a facing (see the type remarks).</summary>
    /// <param name="sample">The cell read of the viewer's map: the value of cell (x, y) of its grid.</param>
    /// <param name="x">The player's column.</param>
    /// <param name="y">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <returns>The window.</returns>
    /// <exception cref="ArgumentNullException">The cell read is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static TravelsViewWindow Fill(Func<int, int, TravelsCellBits> sample, int x, int y, int facing)
    {
        ArgumentNullException.ThrowIfNull(sample);
        CheckFacing(facing);
        var window = new TravelsViewWindow();
        for (var forward = FirstForward; forward <= LastForward; forward++)
        {
            var offset = SlotOffset(forward);
            var count = SlotCount(forward);
            for (var slot = 0; slot < count; slot++)
            {
                var cell = Cell(x, y, facing, slot - offset, forward);
                window._slots[SlotsPerForward * forward + slot] = sample(cell.X, cell.Y);
            }
        }

        return window;
    }

    /// <summary>The cell at a sideways offset and a forward distance from the player, turned by the facing.</summary>
    /// <param name="x">The player's column.</param>
    /// <param name="y">The player's row.</param>
    /// <param name="facing">The facing: 1 north, 2 east, 3 south, 4 west.</param>
    /// <param name="lateral">The sideways offset, negative to the left.</param>
    /// <param name="forward">The forward distance.</param>
    /// <returns>The cell.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    public static (int X, int Y) Cell(int x, int y, int facing, int lateral, int forward)
    {
        CheckFacing(facing);
        if (facing == 1)
        {
            return (x + lateral, y - forward);
        }

        if (facing == 2)
        {
            return (x + forward, y + lateral);
        }

        if (facing == 3)
        {
            return (x - lateral, y + forward);
        }

        return (x - forward, y - lateral);
    }

    /// <summary>Refuses a facing outside 1 to 4.</summary>
    /// <param name="facing">The facing.</param>
    /// <exception cref="ArgumentOutOfRangeException">The facing is not 1 to 4.</exception>
    private static void CheckFacing(int facing)
    {
        if (facing is < 1 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(facing), facing,
                "A facing is 1 to 4 (north, east, south, west).");
        }
    }

    /// <summary>The slot of offset 0 at a forward distance: 2 at F 1, 3 at F 2, 4 at F 3 and 4.</summary>
    /// <param name="forward">The forward distance, 1 to 4.</param>
    /// <returns>The offset between a slot and its sideways offset.</returns>
    private static int SlotOffset(int forward)
    {
        return Math.Min(forward + 1, LargestSlotOffset);
    }

    /// <summary>The slots the table writes at a forward distance: 5 at F 1, 7 at F 2, 9 at F 3 and 4.</summary>
    /// <param name="forward">The forward distance, 1 to 4.</param>
    /// <returns>The count.</returns>
    private static int SlotCount(int forward)
    {
        return 2 * SlotOffset(forward) + 1;
    }

    /// <summary>The refusal of a cell the window does not hold.</summary>
    /// <param name="lateral">The sideways offset asked.</param>
    /// <param name="forward">The forward distance asked.</param>
    /// <returns>The exception.</returns>
    private static ArgumentOutOfRangeException NoCell(int lateral, int forward)
    {
        return new ArgumentOutOfRangeException(nameof(lateral), lateral,
            string.Create(CultureInfo.InvariantCulture, $"The window holds no cell at L {lateral}, F {forward}."));
    }
}
