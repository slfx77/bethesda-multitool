// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Fits decoded placed geometry without treating the unknown-bounds fallback sphere as visible geometry.</summary>
internal static class WorldCaptureBounds
{
    /// <summary>Includes all eight transformed corners; empty meshes contribute no bounds.</summary>
    internal static void IncludeTransformed(Vector3 localMinimum, Vector3 localMaximum, Matrix4x4 transform,
        ref Vector3 minimum, ref Vector3 maximum)
    {
        if (localMinimum.X > localMaximum.X || localMinimum.Y > localMaximum.Y || localMinimum.Z > localMaximum.Z)
        {
            return;
        }
        for (var corner = 0; corner < 8; corner++)
        {
            var point = Vector3.Transform(new Vector3(
                (corner & 1) == 0 ? localMinimum.X : localMaximum.X,
                (corner & 2) == 0 ? localMinimum.Y : localMaximum.Y,
                (corner & 4) == 0 ? localMinimum.Z : localMaximum.Z), transform);
            if (!float.IsFinite(point.X) || !float.IsFinite(point.Y) || !float.IsFinite(point.Z))
            {
                throw new InvalidDataException("Placed geometry contains non-finite capture bounds.");
            }
            minimum = Vector3.Min(minimum, point);
            maximum = Vector3.Max(maximum, point);
        }
    }
}
