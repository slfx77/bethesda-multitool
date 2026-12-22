using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     Chooses a frame's render origin while the camera passes from one cell of the origin grid to the next.
///     Every batched reference matrix is folded for one origin, so a frame drawn at a new origin needs batches
///     built for it. Building them inside the frame that crossed the grid line stalled that frame: 20 to 28 ms for
///     26,000 to 38,000 placements in Skyrim Special Edition, once per grid cell travelled, and the same in the
///     six other games measured. The frame therefore stays at the origin of the published batches while batches
///     for the snapped origin are staged in slices, and moves in the first frame after they are complete.
/// </summary>
internal static class ReferenceRenderOriginHandover
{
    /// <summary>
    ///     How far past its grid cell the camera may go, as a fraction of the cell, before the frame takes the
    ///     snapped origin whether or not batches are staged for it. The origin exists for float32 precision near
    ///     the camera; half a cell keeps the camera within a cell and a half of the origin, far inside the draw
    ///     distance whose objects already carry larger coordinates.
    /// </summary>
    internal const float HoldFraction = 0.5f;

    /// <summary>The origin to draw this frame at.</summary>
    /// <param name="snappedOrigin">The grid origin of the cell the camera is in.</param>
    /// <param name="cameraPosition">World position of the camera.</param>
    /// <param name="gridSize">Edge of one cell of the origin grid.</param>
    /// <param name="publishedValid">Whether batches are published that a frame at their origin can draw.</param>
    /// <param name="publishedOrigin">The origin the published batches were folded for.</param>
    /// <param name="stagedComplete">Whether a staged build is complete and waits only for its origin.</param>
    /// <param name="stagedOrigin">The origin of the staged build.</param>
    internal static Vector3 Resolve(
        Vector3 snappedOrigin,
        Vector3 cameraPosition,
        float gridSize,
        bool publishedValid,
        Vector3 publishedOrigin,
        bool stagedComplete,
        Vector3 stagedOrigin)
    {
        if (!publishedValid || publishedOrigin == snappedOrigin)
        {
            return snappedOrigin;
        }

        if (stagedComplete && stagedOrigin == snappedOrigin)
        {
            return snappedOrigin;
        }

        return WithinHold(cameraPosition, publishedOrigin, gridSize) ? publishedOrigin : snappedOrigin;
    }

    /// <summary>Whether the camera is in the cell of <paramref name="origin" /> or within the hold beyond it.</summary>
    internal static bool WithinHold(Vector3 cameraPosition, Vector3 origin, float gridSize)
    {
        var hold = gridSize * HoldFraction;
        return AxisWithinHold(cameraPosition.X - origin.X, gridSize, hold)
               && AxisWithinHold(cameraPosition.Y - origin.Y, gridSize, hold)
               && AxisWithinHold(cameraPosition.Z - origin.Z, gridSize, hold);
    }

    // An offset that is not a number fails both comparisons, so such a camera takes the snapped origin.
    private static bool AxisWithinHold(float offset, float gridSize, float hold) =>
        offset >= -hold && offset < gridSize + hold;
}
