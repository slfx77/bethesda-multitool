using System.Security.Cryptography;
using BethesdaMultitool.Core.Formats.Travels.Generation;

namespace BethesdaMultitool.Tests.Core.Formats.Travels.Generation;

/// <summary>
///     Text rows of a Travels grid for the tests: row y from the north, one character per column x from the west;
///     <c>#</c> rock (1), <c>.</c> open (0), <c>W</c> the special cell (8), <c>P</c> a person's cell (32).
/// </summary>
internal static class TravelsGridText
{
    /// <summary>The grid's rows, <c>?</c> for any other value.</summary>
    /// <param name="grid">The grid.</param>
    /// <returns>Row y, one character per x.</returns>
    public static string[] Rows(TravelsInteriorGrid grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        var rows = new string[grid.Size];
        var line = new char[grid.Size];
        for (var y = 0; y < grid.Size; y++)
        {
            for (var x = 0; x < grid.Size; x++)
            {
                line[x] = grid[x, y] switch
                {
                    TravelsCellBits.Rock => '#',
                    TravelsCellBits.Open => '.',
                    TravelsCellBits.Warp => 'W',
                    TravelsCellBits.Person => 'P',
                    _ => '?'
                };
            }

            rows[y] = new string(line);
        }

        return rows;
    }

    /// <summary>
    ///     The rows of the specification's hub grids with their legend letters read as open: <c>A</c> and <c>S</c> (the
    ///     arrival cells) and <c>V</c> (the Warden's cell, open in a new session) become <c>.</c>.
    /// </summary>
    /// <param name="rows">The rows.</param>
    /// <returns>A normalized copy.</returns>
    public static string[] Normalize(IReadOnlyList<string> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return rows.Select(static row => row.Replace('A', '.').Replace('S', '.').Replace('V', '.')).ToArray();
    }

    /// <summary>
    ///     The SHA-256 of text rows as the engine orders the cells (byte <c>size * x + y</c> is the character
    ///     <c>rows[y][x]</c>), lower-case hex; written without the production grid.
    /// </summary>
    /// <param name="rows">Square rows of <c>#</c>, <c>.</c>, <c>W</c> and <c>P</c>.</param>
    /// <returns>64 lower-case hex characters.</returns>
    /// <exception cref="ArgumentException">A row of another length, or another character.</exception>
    public static string Sha256(IReadOnlyList<string> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var size = rows.Count;
        var bytes = new byte[size * size];
        for (var y = 0; y < size; y++)
        {
            if (rows[y].Length != size)
            {
                throw new ArgumentException("Every row must be as long as the grid has rows.", nameof(rows));
            }

            for (var x = 0; x < size; x++)
            {
                bytes[size * x + y] = rows[y][x] switch
                {
                    '#' => (byte)1,
                    '.' => (byte)0,
                    'W' => (byte)8,
                    'P' => (byte)32,
                    _ => throw new ArgumentException("A row holds a character other than #, ., W and P.", nameof(rows))
                };
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }
}
