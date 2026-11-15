using System.Globalization;
using System.Security.Cryptography;

namespace BethesdaMultitool.Core.Formats.Travels.Generation;

/// <summary>
///     One Stormhold or Dawnstar map's cells, square, in the engine's own order: cell (x, y) is byte
///     <c>size * x + y</c>.
/// </summary>
/// <remarks>
///     <para>
///         <b>Order.</b> The engine indexes a grid as d[x][y]: x is the first index and grows east (0 the west column),
///         y the second and grows south (0 the north row). The cells are stored and hashed column by column, x outer and
///         y inner, as the engine's own fill walks them. Row-major bytes give another digest; a raster or a text view
///         converts to row y, column x.
///     </para>
///     <para>
///         <b>Immutable.</b> The constructor copies the bytes; <see cref="Cells" /> hands out a read-only view of the copy.
///     </para>
/// </remarks>
internal sealed class TravelsInteriorGrid
{
    private readonly byte[] _cells;

    /// <summary>Copies a square grid's cells.</summary>
    /// <param name="size">The cells along each side: 35 a dungeon, 19 the hub.</param>
    /// <param name="cells">The <c>size * size</c> cell bytes, byte <c>size * x + y</c> being cell (x, y).</param>
    /// <exception cref="ArgumentOutOfRangeException">The size is 0 or less.</exception>
    /// <exception cref="ArgumentException">The bytes are not <c>size * size</c> long.</exception>
    public TravelsInteriorGrid(int size, ReadOnlySpan<byte> cells)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size);
        var count = (long)size * size;
        if (cells.Length != count)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                $"A {size} x {size} grid holds {count} cells; {cells.Length} were given."), nameof(cells));
        }

        Size = size;
        _cells = cells.ToArray();
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(_cells));
    }

    /// <summary>The cells along each side: 35 a dungeon, 19 the hub.</summary>
    public int Size { get; }

    /// <summary>The cell bytes in the engine's order (x outer, y inner).</summary>
    public ReadOnlySpan<byte> Cells => _cells;

    /// <summary>
    ///     The SHA-256 of the <c>size * size</c> cell bytes in the engine's order, 64 lower-case hex characters.
    /// </summary>
    public string Sha256 { get; }

    /// <summary>The value of cell (x, y).</summary>
    /// <param name="x">The column, 0 the west, growing east.</param>
    /// <param name="y">The row, 0 the north, growing south.</param>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    public TravelsCellBits this[int x, int y]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(x);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, Size);
            ArgumentOutOfRangeException.ThrowIfNegative(y);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, Size);
            return (TravelsCellBits)_cells[Offset(Size, x, y)];
        }
    }

    /// <summary>The byte of cell (x, y) in a grid of a size, in the engine's order.</summary>
    /// <param name="size">The grid's size.</param>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns><c>size * x + y</c>.</returns>
    internal static int Offset(int size, int x, int y)
    {
        return size * x + y;
    }

    /// <summary>Whether cell (x, y) is solid: its bit 1 is set.</summary>
    /// <param name="x">The column.</param>
    /// <param name="y">The row.</param>
    /// <returns>True for rock.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The cell is outside the grid.</exception>
    public bool IsRock(int x, int y)
    {
        return (this[x, y] & TravelsCellBits.Rock) != 0;
    }

    /// <summary>The cells whose value is exactly a value (an equality, not a bit test).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The count.</returns>
    public int Count(TravelsCellBits value)
    {
        var count = 0;
        foreach (var cell in _cells)
        {
            if (cell == (byte)value)
            {
                count++;
            }
        }

        return count;
    }
}
