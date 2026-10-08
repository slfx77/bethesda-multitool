namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The wilderness the game actually holds in memory: a 2x2 window of 64x64 chunks, 128x128
///     voxels, whose top-left chunk is grid cell (x, y) (217B:03C0 computes <c>y * 64 + x</c>).
///     Entering the wilderness from a city opens the window at (31, 31), moved one chunk back or
///     forward on each axis by where the player stands (217B:0122..217B:0172).
/// </summary>
internal static class ArenaWildernessWindow
{
    /// <summary>The largest top-left cell on either axis (the window spans two chunks).</summary>
    public const int MaxCorner = ArenaWildernessGrid.Size - 2;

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
    ///     Loads a window (217B:0189 per chunk): chunk n is the .RMD the wilderness chunk name names
    ///     (n below 5 from the save directory, the city quarters 217B:027A wrote; above that from the
    ///     game data); its three layers are copied to the plane quarter of its position (byte offsets
    ///     from the quarter table, 217B:0195), FLOR with the frame segment added and MAP1 and MAP2
    ///     unchanged (217B:0220..217B:0262).
    /// </summary>
    /// <param name="grid">The wilderness grid.</param>
    /// <param name="x">Top-left chunk column.</param>
    /// <param name="y">Top-left chunk row.</param>
    /// <param name="chunk">The decoded chunk for a chunk number.</param>
    /// <param name="quarterOffsets">The quarter table.</param>
    /// <param name="frameSegment">The FLOR addend.</param>
    public static ArenaMemoryPlanes Assemble(byte[] grid, int x, int y, Func<int, ArenaRmdFile> chunk,
        IReadOnlyList<ushort> quarterOffsets, ushort frameSegment)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        ArgumentNullException.ThrowIfNull(quarterOffsets);
        var numbers = Chunks(grid, x, y);
        var planes = new ArenaMemoryPlanes(ArenaMemoryPlanes.Pitch, ArenaMemoryPlanes.Pitch, frameSegment);
        for (var q = 0; q < numbers.Count; q++)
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
}
