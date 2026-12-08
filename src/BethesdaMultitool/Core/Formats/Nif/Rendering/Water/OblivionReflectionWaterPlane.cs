using System.Numerics;
using BethesdaMultitool.Core.WorldData;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Water;

/// <summary>Stock TES4 exterior reflection's successful near-water lookup (0x65E5E0).</summary>
internal static class OblivionReflectionWaterPlane
{
    private const float NearWaterRadius = 1000f;

    internal static bool TryGetNearCellHeight(
        Dictionary<(int gx, int gy), float> wetCells, Vector3 position, out float height)
    {
        height = 0f;
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y)) return false;

        const float size = WorldGridConstants.CellSize;
        var gx = (int)MathF.Floor(position.X / size);
        var gy = (int)MathF.Floor(position.Y / size);
        if (wetCells.TryGetValue((gx, gy), out height)) return true;

        // The native neighbor scan forms its origin with x87 FISTP then SAR 12.
        // Within the final fractional unit of a cell, its FPU rounding can choose the next origin.
        // Defer those ambiguous dry samples to the caller's fallback.
        if (MathF.Ceiling(position.X) >= (gx + 1f) * size ||
            MathF.Ceiling(position.Y) >= (gy + 1f) * size) return false;

        var dx = NearEdge(position.X, gx);
        var dy = NearEdge(position.Y, gy);
        return (dx != 0 && wetCells.TryGetValue((gx + dx, gy), out height)) ||
               (dy != 0 && wetCells.TryGetValue((gx, gy + dy), out height)) ||
               (dx != 0 && dy != 0 && wetCells.TryGetValue((gx + dx, gy + dy), out height));
    }

    private static int NearEdge(float coordinate, int grid)
    {
        var lower = grid * WorldGridConstants.CellSize;
        if (coordinate - NearWaterRadius <= lower) return -1;
        return coordinate + NearWaterRadius >= lower + WorldGridConstants.CellSize ? 1 : 0;
    }
}
