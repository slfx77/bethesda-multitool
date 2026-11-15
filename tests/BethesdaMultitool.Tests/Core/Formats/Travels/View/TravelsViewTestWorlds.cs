using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Core.Worlds.Travels;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.View;

/// <summary>
///     Synthetic Stormhold and Dawnstar worlds for the view tests: grids written cell by cell in the engine's order, a
///     cell read over 37 maps with chosen links, and a cell read that answers a window given as samples.
/// </summary>
internal static class TravelsViewTestWorlds
{
    /// <summary>No cell set: a grid of its fill only.</summary>
    private static readonly IReadOnlyList<(int X, int Y, TravelsCellBits Value)> NoCells = [];

    /// <summary>A grid filled with one value and the given cells set, later cells over earlier ones.</summary>
    /// <param name="size">The cells along each side.</param>
    /// <param name="fill">The value of every cell not set.</param>
    /// <param name="cells">The cells set, in order.</param>
    /// <returns>The grid, byte <c>size * x + y</c> being cell (x, y).</returns>
    public static TravelsInteriorGrid Grid(int size, TravelsCellBits fill,
        IReadOnlyList<(int X, int Y, TravelsCellBits Value)> cells)
    {
        var bytes = new byte[size * size];
        Array.Fill(bytes, (byte)fill);
        foreach (var (x, y, value) in cells)
        {
            bytes[TravelsInteriorGrid.Offset(size, x, y)] = (byte)value;
        }

        return new TravelsInteriorGrid(size, bytes);
    }

    /// <summary>A grid of rock with the given cells open.</summary>
    /// <param name="size">The cells along each side.</param>
    /// <param name="open">The open cells.</param>
    /// <returns>The grid.</returns>
    public static TravelsInteriorGrid RockExcept(int size, IReadOnlyList<(int X, int Y)> open)
    {
        return Grid(size, TravelsCellBits.Rock, [.. open.Select(static cell => (cell.X, cell.Y, TravelsCellBits.Open))]);
    }

    /// <summary>
    ///     The cell read of a world of 37 maps: the given grids, every other map all rock (19 x 19 for map 1, 35 x 35
    ///     otherwise), and a graph of rows of -1 with the given links set (N, E, S, W in columns 0 to 3), parsed by the
    ///     production reader.
    /// </summary>
    /// <param name="game">Stormhold or Dawnstar.</param>
    /// <param name="grids">The grids by map id.</param>
    /// <param name="links">The links: map, edge, neighbor.</param>
    /// <returns>The cell read.</returns>
    public static TravelsCellSampler Sampler(BethesdaGame game, IReadOnlyDictionary<int, TravelsInteriorGrid> grids,
        IReadOnlyList<(int Id, TravelsEdge Edge, sbyte Neighbor)> links)
    {
        var rows = new sbyte[TravelsGeometryTable.RowCount][];
        for (var i = 0; i < rows.Length; i++)
        {
            rows[i] = [-1, -1, -1, -1, -1, -1];
        }

        foreach (var (id, edge, neighbor) in links)
        {
            rows[id - 1][(int)edge - 1] = neighbor;
        }

        var all = new List<TravelsInteriorGrid>(TravelsGeometryTable.RowCount);
        for (var id = 1; id <= TravelsGeometryTable.RowCount; id++)
        {
            if (grids.TryGetValue(id, out var grid))
            {
                all.Add(grid);
            }
            else
            {
                var size = TravelsDungeonLayout.DungeonSize;
                if (id == TravelsDungeonLayout.HubId)
                {
                    size = TravelsDungeonLayout.HubSize;
                }

                all.Add(Grid(size, TravelsCellBits.Rock, NoCells));
            }
        }

        return new TravelsCellSampler(game, TravelsWorldTestData.Graph(rows), all);
    }

    /// <summary>
    ///     A cell read for a window given as samples, for a player at (0, 0) facing north: cell (L, -F) answers the
    ///     sample of (L, F), every other cell open.
    /// </summary>
    /// <param name="samples">The samples by sideways offset and forward distance.</param>
    /// <returns>The cell read.</returns>
    public static Func<int, int, TravelsCellBits> Window(IReadOnlyDictionary<(int L, int F), TravelsCellBits> samples)
    {
        return (x, y) => samples.TryGetValue((x, -y), out var value) ? value : TravelsCellBits.Open;
    }
}
