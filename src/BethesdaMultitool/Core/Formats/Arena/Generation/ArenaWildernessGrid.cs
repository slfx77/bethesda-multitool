namespace BethesdaMultitool.Core.Formats.Arena.Generation;

/// <summary>
///     The 64x64 grid of wilderness block numbers around a city (217B:0084, written to frame:F000
///     row-major, index <c>y * 64 + x</c>). Block n is <c>WILD0nn.RMD</c>; blocks 1-4 are the city's
///     own quarters (<see cref="ArenaCityQuarters" />), which sit at the center.
/// </summary>
internal static class ArenaWildernessGrid
{
    /// <summary>Cells on a side.</summary>
    public const int Size = 64;

    /// <summary>
    ///     The center cells 217B:00D8..217B:00EA overwrite with the city quarters 1-4:
    ///     (31, 31) = 1, (32, 31) = 2, (31, 32) = 3, (32, 32) = 4. A city cell (c, r) therefore sits at
    ///     wilderness voxel (31 * 64 + c, 31 * 64 + r).
    /// </summary>
    public static IReadOnlyList<int> CityCells { get; } = [31 * Size + 31, 31 * Size + 32, 32 * Size + 31, 32 * Size + 32];

    /// <summary>
    ///     Fills the grid: per cell, <see cref="PickBlock" />, in row-major order; then the four
    ///     center cells become the city quarters.
    ///     <para>
    ///         The seed is the location record's first four bytes, the start of its NAME
    ///         (<see cref="ArenaLocationRecord.WildernessSeed" />; 217B:00AC, or the saved seed at
    ///         DGROUP:0616 when a save is being restored). 217B:052C, which looks like it fills the
    ///         quadrants of coastal cities with water (block 0x38), writes through ES:DI = frame:0000,
    ///         not the grid at frame:F000, so it changes no cell and is not modeled (emulated: 0 of
    ///         4,096 cells; writing the water into the grid misses 3,073 cells of the real game's
    ///         wilderness).
    ///     </para>
    /// </summary>
    public static byte[] Generate(uint seed, IReadOnlyList<ArenaWildernessBlockList> lists)
    {
        ArgumentNullException.ThrowIfNull(lists);
        var random = new ArenaRandom(seed);
        var grid = new byte[Size * Size];
        for (var i = 0; i < grid.Length; i++)
        {
            grid[i] = PickBlock(random, lists);
        }

        for (var quarter = 0; quarter < CityCells.Count; quarter++)
        {
            grid[CityCells[quarter]] = (byte)(quarter + 1);
        }

        return grid;
    }

    /// <summary>
    ///     217B:0506: <c>r = Next()</c>, then walk the weighted lists subtracting each weight until
    ///     the remainder is below one (217B:050E <c>sub ax, [si]; jb</c>), then
    ///     <c>block = list[(Next() &amp; 0xFF) % count]</c> (217B:051F <c>xor ah, ah; div byte [si]</c>).
    /// </summary>
    public static byte PickBlock(ArenaRandom random, IReadOnlyList<ArenaWildernessBlockList> lists)
    {
        ArgumentNullException.ThrowIfNull(random);
        ArgumentNullException.ThrowIfNull(lists);
        int draw = random.Next();
        foreach (var list in lists)
        {
            if (draw < list.Weight)
            {
                var pick = random.Next() & 0xFF;
                return list.Blocks[pick % list.Blocks.Count];
            }

            draw -= list.Weight;
        }

        throw new InvalidDataException("The wilderness weights do not cover the draw; the game would walk off the table.");
    }
}
