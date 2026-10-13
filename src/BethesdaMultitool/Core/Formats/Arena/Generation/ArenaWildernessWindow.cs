using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The wilderness the game actually holds in memory: a 2x2 window of 64x64 chunks, 128x128
///     voxels, whose top-left chunk is grid cell (x, y) (217B:03C0 computes <c>y * 64 + x</c>).
///     Entering the wilderness from a city opens the window at (31, 31), moved one chunk back or
///     forward on each axis by where the player stands (217B:0122..217B:0172).
///     <para>
///         As the player walks, 217B:0434 shifts the window to keep the player in its middle quarters, so the window that
///         holds a voxel in chunk (cx, cy) at chunk-local (lx, ly) is <c>(cx - (lx &lt; 32), cy - (ly &lt; 32))</c>
///         (<see cref="ArenaWildernessDungeonSeed.WindowCorner" />; verified 5,400 of 5,400 walks,
///         TestOutput/arena-random-dungeon-re-verify-20261012 claim 5). Neither 217B:0434 nor 217B:03C0 bounds the
///         corner, so the game's corners run from -1 (the first half of chunk 0) to 63 (the second half of chunk 63), and
///         each chunk of the window is read at the grid offset <c>(y + dy) * 64 + (x + dx)</c> as it is
///         (<see cref="GridOffsets" />): a corner of -1 reads the previous row's east end (cell (63, y - 1) for (-1, y)), a
///         corner of 63 the next row's west end, and a row of -1, or row 63 with a second row, reads memory outside the
///         4,096-byte grid, which the game does not define (64 bytes before it for a row of -1: bank 11h EFC0..EFFF, zero
///         in emulation, undefined in the real game; verifier claim 5). <see cref="IsEdge" /> flags every corner off the
///         0..62 square; <see cref="UndefinedReason" /> says which windows read outside the grid.
///     </para>
/// </summary>
internal static class ArenaWildernessWindow
{
    /// <summary>The largest top-left cell on either axis whose window lies inside the grid (the window spans two chunks).</summary>
    public const int MaxCorner = ArenaWildernessGrid.Size - 2;

    /// <summary>The smallest corner the game's window rule gives: -1, for a voxel in the first half of chunk 0.</summary>
    public const int MinGameCorner = -1;

    /// <summary>The largest corner the game's window rule gives: 63, for a voxel in the second half of chunk 63.</summary>
    public const int MaxGameCorner = ArenaWildernessGrid.Size - 1;

    /// <summary>Bytes in the grid (64 x 64 block numbers).</summary>
    public const int GridLength = ArenaWildernessGrid.Size * ArenaWildernessGrid.Size;

    /// <summary>
    ///     The four chunk numbers of a window in quarter order: (x, y), (x + 1, y), (x, y + 1),
    ///     (x + 1, y + 1).
    /// </summary>
    public static IReadOnlyList<int> Chunks(byte[] grid, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(grid);
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x, MaxCorner);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(y, MaxCorner);
        const int size = ArenaWildernessGrid.Size;
        return [grid[y * size + x], grid[y * size + x + 1], grid[(y + 1) * size + x], grid[(y + 1) * size + x + 1]];
    }

    /// <summary>
    ///     True for a window whose corner lies off the 0..62 square on either axis: the game's arithmetic takes it (see the
    ///     type remarks), but its chunks wrap to the neighboring grid row or leave the grid, and whether a player can walk
    ///     there is not established.
    /// </summary>
    /// <param name="x">The corner column.</param>
    /// <param name="y">The corner row.</param>
    /// <returns>Whether the window is an edge window.</returns>
    public static bool IsEdge(int x, int y)
    {
        return x < 0 || y < 0 || x > MaxCorner || y > MaxCorner;
    }

    /// <summary>
    ///     The grid offsets the game reads for the window's four chunks, in quarter order: <c>(y + dy) * 64 + (x + dx)</c>
    ///     (217B:03C0), unbounded, so an offset may lie outside 0..4,095 (see the type remarks).
    /// </summary>
    /// <param name="x">The corner column, -1 to 63.</param>
    /// <param name="y">The corner row, -1 to 63.</param>
    /// <returns>The four offsets.</returns>
    public static int[] GridOffsets(int x, int y)
    {
        RequireGameCorner(x, y);
        const int size = ArenaWildernessGrid.Size;
        return [y * size + x, y * size + x + 1, (y + 1) * size + x, (y + 1) * size + x + 1];
    }

    /// <summary>
    ///     Why a window cannot be assembled as the game assembles it: one of its chunks lies at a grid offset outside the
    ///     4,096-byte grid, memory the game reads but does not define. Null for every window whose four offsets lie in the
    ///     grid, edge windows that wrap to a neighboring row included.
    /// </summary>
    /// <param name="x">The corner column, -1 to 63.</param>
    /// <param name="y">The corner row, -1 to 63.</param>
    /// <returns>The reason, or null.</returns>
    public static string? UndefinedReason(int x, int y)
    {
        var outside = GridOffsets(x, y).Where(static offset => offset is < 0 or >= GridLength).ToList();
        if (outside.Count == 0)
        {
            return null;
        }

        var before = outside.Count(static offset => offset < 0);
        var side = "outside";
        if (before == outside.Count)
        {
            side = "before";
        }
        else if (before == 0)
        {
            side = "after";
        }

        return string.Create(CultureInfo.InvariantCulture,
            $"the window at ({x}, {y}) reads {outside.Count} of its chunks at grid offsets " +
            $"{string.Join(", ", outside.Select(static offset => offset.ToString(CultureInfo.InvariantCulture)))}, " +
            $"{side} the 4,096-byte wilderness grid (217B:03C0 computes y * 64 + x " +
            $"unbounded): memory the game does not define, so the window is not generated");
    }

    /// <summary>
    ///     The four chunk numbers the game reads for a window, in quarter order, with the game's arithmetic: every corner
    ///     from -1 to 63, a chunk off the grid's east or west end read from the neighboring row (see the type remarks).
    /// </summary>
    /// <param name="grid">The wilderness grid.</param>
    /// <param name="x">The corner column, -1 to 63.</param>
    /// <param name="y">The corner row, -1 to 63.</param>
    /// <returns>The chunk numbers.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A corner lies outside -1..63.</exception>
    /// <exception cref="InvalidDataException">A chunk lies outside the grid (<see cref="UndefinedReason" />).</exception>
    public static int[] GameChunks(IReadOnlyList<byte> grid, int x, int y)
    {
        ArgumentNullException.ThrowIfNull(grid);
        if (grid.Count != GridLength)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A wilderness grid holds {GridLength} cells, not {grid.Count}."), nameof(grid));
        }

        if (UndefinedReason(x, y) is { } reason)
        {
            throw new InvalidDataException(reason);
        }

        return [.. GridOffsets(x, y).Select(offset => (int)grid[offset])];
    }

    /// <summary>
    ///     Loads a window (217B:0189 per chunk): chunk n is the .RMD the wilderness chunk name names
    ///     (n below 5 from the save directory, the city quarters 217B:027A wrote; above that from the
    ///     game data); its three layers are copied to the plane quarter of its position (byte offsets
    ///     from the quarter table, 217B:0195), FLOR with the frame segment added and MAP1 and MAP2
    ///     unchanged (217B:0220..217B:0262). The chunks are read with the game's arithmetic
    ///     (<see cref="GameChunks" />), so an edge window that wraps to a neighboring row loads as the game loads it.
    /// </summary>
    /// <param name="grid">The wilderness grid.</param>
    /// <param name="x">Top-left chunk column, -1 to 63.</param>
    /// <param name="y">Top-left chunk row, -1 to 63.</param>
    /// <param name="chunk">The decoded chunk for a chunk number.</param>
    /// <param name="quarterOffsets">The quarter table.</param>
    /// <param name="frameSegment">The FLOR addend.</param>
    /// <exception cref="InvalidDataException">The window reads outside the grid (<see cref="UndefinedReason" />).</exception>
    public static ArenaMemoryPlanes Assemble(byte[] grid, int x, int y, Func<int, ArenaRmdFile> chunk,
        IReadOnlyList<ushort> quarterOffsets, ushort frameSegment)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(quarterOffsets);
        var numbers = GameChunks(grid, x, y);
        var planes = new ArenaMemoryPlanes(ArenaMemoryPlanes.Pitch, ArenaMemoryPlanes.Pitch, frameSegment);
        for (var q = 0; q < numbers.Length; q++)
        {
            var rmd = chunk(numbers[q]);
            var first = quarterOffsets[q] / 2;
            for (var row = 0; row < ArenaRmdFile.Depth; row++)
            {
                for (var column = 0; column < ArenaRmdFile.Width; column++)
                {
                    var to = first + row * ArenaMemoryPlanes.Pitch + column;
                    var from = row * ArenaRmdFile.Width + column;
                    planes.Floor[to] = (ushort)(rmd.Floor[from] + frameSegment);
                    planes.Map1[to] = rmd.Map1[from];
                    planes.Map2[to] = rmd.Map2[from];
                }
            }
        }

        return planes;
    }

    /// <summary>Refuses a corner the game's window rule cannot give.</summary>
    private static void RequireGameCorner(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(x, MinGameCorner);
        ArgumentOutOfRangeException.ThrowIfLessThan(y, MinGameCorner);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x, MaxGameCorner);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(y, MaxGameCorner);
    }
}
