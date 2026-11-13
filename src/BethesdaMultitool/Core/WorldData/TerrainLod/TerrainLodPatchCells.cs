using System.Collections;

namespace BethesdaMultitool.Core.WorldData.TerrainLod;

/// <summary>
///     A patch's cells clipped to the terrain file, in cell-major order. The rectangle retains only its bounds;
///     rebuilding a ring plan does not allocate and populate a coordinate array for every cell in the world.
///     Camera coverage and near-terrain residency are deliberately not stored here.
/// </summary>
internal sealed class TerrainLodPatchCells : IReadOnlyList<(int X, int Y)>
{
    private readonly int _west;
    private readonly int _south;
    private readonly int _width;
    private readonly int _height;

    /// <summary>Clips the patch footprint to the terrain file's inclusive cell bounds.</summary>
    /// <param name="key">The patch whose cells are enumerated.</param>
    /// <param name="extent">The file's inclusive cell bounds.</param>
    internal TerrainLodPatchCells(TerrainLodPatchKey key, TerrainLodExtent extent)
    {
        _west = Math.Max(key.SwCellX, extent.CellMinX);
        _south = Math.Max(key.SwCellY, extent.CellMinY);
        var east = Math.Min((long)key.SwCellX + key.CellsPerSide - 1, extent.CellMaxX);
        var north = Math.Min((long)key.SwCellY + key.CellsPerSide - 1, extent.CellMaxY);
        _width = (int)Math.Max(0L, east - _west + 1);
        _height = (int)Math.Max(0L, north - _south + 1);
        Count = _width * _height;
    }

    /// <inheritdoc />
    public int Count { get; }

    /// <inheritdoc />
    public (int X, int Y) this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return (_west + index % _width, _south + index / _width);
        }
    }

    /// <inheritdoc />
    public IEnumerator<(int X, int Y)> GetEnumerator()
    {
        for (var row = 0; row < _height; row++)
        {
            for (var column = 0; column < _width; column++)
            {
                yield return (_west + column, _south + row);
            }
        }
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
