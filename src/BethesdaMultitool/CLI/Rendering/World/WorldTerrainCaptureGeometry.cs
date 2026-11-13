// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Admission and bounds for the native capture's uniform, 4096-unit terrain cells.</summary>
/// <remarks>
/// Fallout 76 draws its attached 129-by-129 BTD heights. The shared 33-by-33 decoded view is used only
/// for visibility there, never for extrema: subsampling can omit a peak or a non-finite native vertex.
/// This helper borrows the retained source's height arrays and never changes their ownership or cache policy.
/// </remarks>
internal static class WorldTerrainCaptureGeometry
{
    private const float CellSize = 4096f;

    /// <summary>Returns the uniform native grid edge required by an admitted capture profile.</summary>
    /// <param name="game">The source game; this does not widen selected-record composition.</param>
    /// <returns>129 for Fallout 76, 33 for the existing classic profiles.</returns>
    /// <exception cref="NotSupportedException">No native capture profile is admitted for this game.</exception>
    internal static int GridSizeForGame(BethesdaGame game) => game switch
    {
        BethesdaGame.Fallout76 => 129,
        BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas
            or BethesdaGame.Skyrim or BethesdaGame.Fallout4 => 33,
        _ => throw new NotSupportedException("Native terrain capture supports the 4096-unit Oblivion, Fallout 3, New Vegas, Skyrim, Fallout 4 and Fallout 76 profiles.")
    };

    /// <summary>Checks both dimensions and refuses FO76 cells without an attached native BTD grid.</summary>
    /// <param name="cell">A source cell in the selected square or its texture context halo.</param>
    /// <param name="game">The source game.</param>
    /// <exception cref="InvalidDataException">The FO76 BTD terrain is missing, corrupt or retired.</exception>
    /// <exception cref="NotSupportedException">The source uses an unsupported grid or cell scale.</exception>
    /// <remarks>A strict lazy BTD decode may run here, before native allocation; GUI fallback reads remain unchanged.</remarks>
    internal static void ValidateCellGrid(CellRecord cell, BethesdaGame game)
    {
        ArgumentNullException.ThrowIfNull(cell);
        var gridSize = GridSizeForGame(game);
        var heights = game == BethesdaGame.Fallout76
            ? cell.Heightmap?.GetRequiredExactHeights()
            : cell.Heightmap?.ExactHeights;
        if (game == BethesdaGame.Fallout76)
        {
            if (heights is null)
            {
                throw new InvalidDataException($"Fallout 76 terrain cell ({cell.GridX}, {cell.GridY}) has no attached BTD height grid; missing terrain cannot be captured as a flat substitute.");
            }
            if (cell.CellWorldSize != 0 && cell.CellWorldSize != CellSize)
            {
                throw new NotSupportedException("Fallout 76 native capture requires 4096-unit terrain cells.");
            }
        }
        if (heights is not null && (heights.GetLength(0) != gridSize || heights.GetLength(1) != gridSize))
        {
            throw new NotSupportedException($"This native capture requires uniform {gridSize}-by-{gridSize} terrain grids.");
        }
    }

    /// <summary>Refuses coordinates where native float arithmetic cannot retain one grid step.</summary>
    /// <param name="x">Cell X.</param>
    /// <param name="y">Cell Y.</param>
    /// <param name="gridSize">The admitted native grid edge, 33 or 129.</param>
    /// <exception cref="NotSupportedException">Native float positions collapse or change a grid step.</exception>
    internal static void ValidateVertexSpacing(int x, int y, int gridSize)
    {
        var spacing = VertexSpacing(gridSize);
        if ((float)((double)x * CellSize + spacing) - x * CellSize != spacing ||
            (float)((double)y * CellSize + spacing) - y * CellSize != spacing)
        {
            throw new NotSupportedException("Terrain coordinates cannot preserve the requested vertex spacing in the native renderer.");
        }
    }

    /// <summary>Extends capture bounds with every visible native vertex, rejecting non-finite heights.</summary>
    /// <param name="cell">An admitted exterior cell, whose source remains alive.</param>
    /// <param name="decoded">The existing 33-grid visibility view; its heights are used only for a 33-grid capture.</param>
    /// <param name="gridSize">The admitted native grid edge, 33 or 129.</param>
    /// <param name="minimum">Accumulated lower bound.</param>
    /// <param name="maximum">Accumulated upper bound.</param>
    /// <param name="token">Cancellation before source access and at each native row.</param>
    /// <param name="framing">Optional camera-oriented extrema, accumulated from the same visible native vertices.</param>
    /// <exception cref="InvalidDataException">A native grid is unavailable, malformed or has a non-finite visible vertex.</exception>
    /// <remarks>O(gridSize squared) work with O(1) auxiliary storage; no native height array is copied or retained.</remarks>
    internal static void IncludeBounds(CellRecord cell, DecodedTerrainCell decoded, int gridSize,
        ref Vector3 minimum, ref Vector3 maximum, CancellationToken token, WorldCaptureBounds? framing = null)
    {
        ArgumentNullException.ThrowIfNull(cell);
        ArgumentNullException.ThrowIfNull(decoded);
        token.ThrowIfCancellationRequested();
        var spacing = VertexSpacing(gridSize);
        var native = gridSize == 129 ? cell.Heightmap?.GetRequiredExactHeights() : null;
        if (gridSize == 129 && (native is null || native.GetLength(0) != gridSize || native.GetLength(1) != gridSize))
        {
            throw new InvalidDataException("Fallout 76 native bounds require the retained 129-by-129 BTD height grid.");
        }
        if (cell.GridX is not { } cx || cell.GridY is not { } cy)
        {
            throw new InvalidDataException("Terrain bounds require exterior cell coordinates.");
        }
        for (var row = 0; row < gridSize; row++)
        {
            token.ThrowIfCancellationRequested();
            for (var column = 0; column < gridSize; column++)
            {
                if (LandQuadrants.IsVertexHidden(decoded.HiddenQuadrants, column, row, gridSize)) { continue; }
                var height = native is null ? decoded.HeightAt(column, row) : native[row, column];
                if (!float.IsFinite(height)) { throw new InvalidDataException("Selected terrain contains a non-finite visible height."); }
                var point = new Vector3(cx * CellSize + column * spacing, cy * CellSize + row * spacing, height);
                minimum = Vector3.Min(minimum, point);
                maximum = Vector3.Max(maximum, point);
                framing?.Include(point);
            }
        }
    }

    /// <summary>Maps an admitted native grid edge to its exact 4096-unit cell spacing.</summary>
    private static float VertexSpacing(int gridSize) => gridSize switch
    {
        33 => 128f,
        129 => 32f,
        _ => throw new ArgumentOutOfRangeException(nameof(gridSize), "Native capture requires a 33 or 129 vertex grid edge.")
    };
}
