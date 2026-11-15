using System.Collections.Immutable;
using System.Globalization;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     The data of one game's hub pattern: the cells it opens, the people its map constructor marks, and the count of
///     cells that are not rock in each row, which <see cref="TravelsHubPattern.Build" /> checks.
/// </summary>
/// <param name="RuleId">The rule set's id.</param>
/// <param name="Open">The rectangles set to 0, in the order the game writes them (a single cell is 1 x 1).</param>
/// <param name="People">The cells that take bit 32, in the order of the game's people table.</param>
/// <param name="NotRockPerRow">The stated count of cells that are not rock in each row, y = 0 to 18.</param>
internal sealed record TravelsHubRule(
    string RuleId,
    ImmutableArray<TravelsCellRectangle> Open,
    ImmutableArray<TravelsCell> People,
    ImmutableArray<int> NotRockPerRow);

/// <summary>
///     The hub (map 1: Dawnstar's town, Stormhold's camp): a fixed 19 x 19 pattern built by code compiled into the
///     MIDlet, never by the wall generator.
/// </summary>
/// <remarks>
///     <para>
///         <b>Source.</b> Read from the games' classes with <c>javap</c> as a behavior oracle (clean room: nothing is
///         transliterated). Every cell starts as rock; the pattern sets its rectangles and single cells to 0; the map
///         constructor ORs bit 32 into each person's cell. Dawnstar opens the middle row and column, a square ring at 4
///         and 14 and 17 single cells, and marks five people (its people table's rows 0 to 4). Stormhold opens the middle
///         row and column, the 3 x 3 block at 8 to 10 and 22 single cells, and marks six people (rows 0 to 5; the
///         seventh, the Warden's cell (9, 9), is marked only when a static flag that starts false is set).
///     </para>
///     <para>
///         <b>Which grid.</b> The grid is the hub as the map constructor builds it in a new session. Stormhold keeps one
///         hub array for the whole session and writes to it later (when the Warden visits and leaves, and when a save
///         loads); those writes are not followed. Dawnstar's hub was compared with the game's own grid on 2026-11-15
///         and is equal; Stormhold's is built from the written rules only and has not been compared with the game.
///     </para>
///     <para>
///         <b>Checked.</b> <see cref="Build" /> refuses a rule that names a cell outside the grid, marks a person on a
///         cell its pattern leaves as rock, or builds another count of cells that are not rock in any row than its data
///         states; each is an <see cref="InvalidOperationException" />.
///     </para>
/// </remarks>
internal static class TravelsHubPattern
{
    /// <summary>The cells along each side of the hub.</summary>
    public const int Size = TravelsDungeonLayout.HubSize;

    private static readonly Lazy<TravelsInterior> DawnstarHub = new(() => Build(DawnstarRule));
    private static readonly Lazy<TravelsInterior> StormholdHub = new(() => Build(StormholdRule));

    /// <summary>
    ///     Dawnstar's town: row 9 and column 9; columns 4 and 14 and rows 4 and 14, each from 4 to 14; 17 single cells;
    ///     the five people of its people table's rows 0 to 4.
    /// </summary>
    public static TravelsHubRule DawnstarRule { get; } = new(
        "dawnstar.hub.1",
        [
            new TravelsCellRectangle(0, 9, 19, 1), new TravelsCellRectangle(9, 0, 1, 19),
            new TravelsCellRectangle(4, 4, 1, 11), new TravelsCellRectangle(14, 4, 1, 11),
            new TravelsCellRectangle(4, 4, 11, 1), new TravelsCellRectangle(4, 14, 11, 1),
            Single(5, 6), Single(6, 6), Single(7, 6), Single(7, 5), Single(7, 7), Single(12, 6), Single(13, 6),
            Single(12, 8), Single(8, 8), Single(10, 8), Single(8, 10), Single(10, 10), Single(11, 12), Single(11, 13),
            Single(12, 12), Single(5, 11), Single(6, 11)
        ],
        [
            new TravelsCell(12, 12), new TravelsCell(6, 11), new TravelsCell(7, 7), new TravelsCell(12, 8),
            new TravelsCell(12, 6)
        ],
        [1, 1, 1, 1, 11, 4, 8, 4, 6, 19, 5, 5, 5, 4, 11, 1, 1, 1, 1]);

    /// <summary>
    ///     Stormhold's camp: row 9 and column 9; the block x 8 to 10, y 8 to 10; 22 single cells; the six people of its
    ///     people table's rows 0 to 5.
    /// </summary>
    public static TravelsHubRule StormholdRule { get; } = new(
        "stormhold.hub.1",
        [
            new TravelsCellRectangle(0, 9, 19, 1), new TravelsCellRectangle(9, 0, 1, 19),
            new TravelsCellRectangle(8, 8, 3, 3),
            Single(4, 8), Single(4, 7), Single(3, 7), Single(16, 8), Single(16, 7), Single(15, 7), Single(8, 3),
            Single(7, 3), Single(7, 2), Single(10, 4), Single(11, 4), Single(12, 4), Single(12, 3), Single(6, 14),
            Single(7, 14), Single(8, 14), Single(9, 14), Single(10, 14), Single(11, 14), Single(12, 14), Single(6, 13),
            Single(12, 13)
        ],
        [
            new TravelsCell(12, 3), new TravelsCell(3, 7), new TravelsCell(15, 7), new TravelsCell(6, 13),
            new TravelsCell(7, 2), new TravelsCell(12, 13)
        ],
        [1, 1, 2, 4, 4, 1, 1, 5, 5, 19, 3, 1, 1, 3, 7, 1, 1, 1, 1]);

    /// <summary>The hub of a game, built once.</summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <returns>The hub's interior: map 1, no rooms, no special cell, no seed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">Another game.</exception>
    public static TravelsInterior For(BethesdaGame game)
    {
        return game switch
        {
            BethesdaGame.Stormhold => StormholdHub.Value,
            BethesdaGame.Dawnstar => DawnstarHub.Value,
            _ => throw new ArgumentOutOfRangeException(nameof(game), game,
                "Only Stormhold and Dawnstar share this engine.")
        };
    }

    /// <summary>
    ///     Builds a hub from its rule: every cell rock, the rectangles set to 0, bit 32 ORed into each person's cell;
    ///     every cell is checked before any write, each person at its mark, the row counts on the finished grid.
    /// </summary>
    /// <param name="rule">The rule.</param>
    /// <returns>The hub's interior.</returns>
    /// <exception cref="InvalidOperationException">The rule contradicts itself (see the type remarks).</exception>
    internal static TravelsInterior Build(TravelsHubRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        foreach (var area in rule.Open)
        {
            if (area.X < 0 || area.Y < 0 || area.X + area.Width > Size || area.Y + area.Height > Size)
            {
                throw Outside(rule);
            }
        }

        foreach (var person in rule.People)
        {
            if (person.X is < 0 or >= Size || person.Y is < 0 or >= Size)
            {
                throw Outside(rule);
            }
        }

        var cells = new byte[Size * Size];
        Array.Fill(cells, (byte)TravelsCellBits.Rock);
        foreach (var area in rule.Open)
        {
            for (var x = area.X; x < area.X + area.Width; x++)
            {
                for (var y = area.Y; y < area.Y + area.Height; y++)
                {
                    cells[TravelsInteriorGrid.Offset(Size, x, y)] = (byte)TravelsCellBits.Open;
                }
            }
        }

        foreach (var person in rule.People)
        {
            var at = TravelsInteriorGrid.Offset(Size, person.X, person.Y);
            if (cells[at] != (byte)TravelsCellBits.Open)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The hub rule {rule.RuleId} marks a person at ({person.X}, {person.Y}), which its pattern " +
                    $"leaves as rock."));
            }

            cells[at] = (byte)(cells[at] | (byte)TravelsCellBits.Person);
        }

        if (rule.NotRockPerRow.Length != Size)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                $"The hub rule {rule.RuleId} states {rule.NotRockPerRow.Length} row counts; the grid has " +
                $"{Size} rows."));
        }

        for (var y = 0; y < Size; y++)
        {
            var built = 0;
            for (var x = 0; x < Size; x++)
            {
                if ((cells[TravelsInteriorGrid.Offset(Size, x, y)] & (byte)TravelsCellBits.Rock) == 0)
                {
                    built++;
                }
            }

            if (built != rule.NotRockPerRow[y])
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The hub rule {rule.RuleId} builds {built} cells that are not rock in row {y}; its stated count " +
                    $"is {rule.NotRockPerRow[y]}."));
            }
        }

        return new TravelsInterior(TravelsDungeonLayout.HubId, new TravelsInteriorGrid(Size, cells), [], null,
            new TravelsInteriorProvenance(rule.RuleId, null, 0, 0, null));
    }

    /// <summary>A single cell as a 1 x 1 rectangle.</summary>
    private static TravelsCellRectangle Single(int x, int y)
    {
        return new TravelsCellRectangle(x, y, 1, 1);
    }

    /// <summary>The refusal of a rule that names a cell outside the grid.</summary>
    private static InvalidOperationException Outside(TravelsHubRule rule)
    {
        return new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
            $"The hub rule {rule.RuleId} names a cell outside the 19 x 19 grid."));
    }
}
