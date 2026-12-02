using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     The line list the 3D view's export framing overlay draws (<c>ExportFramingOverlay</c>): the captured world box's
///     12 edges, and optionally a view-direction gizmo from the box's center toward the export camera's eye, as a flat
///     list of endpoint pairs in absolute world coordinates. Moved out of <c>WorldView3DControl.ExportPanel.cs</c> so
///     the geometry is tested; the live preview of a PNG render frames its whole export and of a cell's terrain GLB
///     frames that cell.
/// </summary>
internal static class ExportFramingGeometry
{
    /// <summary>The gizmo's length as a share of the box's diagonal.</summary>
    private const float GizmoShareOfDiagonal = 0.25f;

    /// <summary>Builds the box's edges, then the gizmo when an eye is given and lies off the box's center.</summary>
    /// <param name="min">The box's minimum corner.</param>
    /// <param name="max">The box's maximum corner.</param>
    /// <param name="eye">The export camera's eye, or null for the box alone.</param>
    /// <returns>24 points (12 edges), or 26 with the gizmo.</returns>
    public static Vector3[] Build(Vector3 min, Vector3 max, Vector3? eye)
    {
        var corners = new[]
        {
            new Vector3(min.X, min.Y, min.Z), new Vector3(max.X, min.Y, min.Z), new Vector3(max.X, max.Y, min.Z),
            new Vector3(min.X, max.Y, min.Z), new Vector3(min.X, min.Y, max.Z), new Vector3(max.X, min.Y, max.Z),
            new Vector3(max.X, max.Y, max.Z), new Vector3(min.X, max.Y, max.Z)
        };
        var lines = new List<Vector3>(26);
        foreach (var (a, b) in new[]
                 {
                     (0, 1), (1, 2), (2, 3), (3, 0), // floor
                     (4, 5), (5, 6), (6, 7), (7, 4), // ceiling
                     (0, 4), (1, 5), (2, 6), (3, 7) // verticals
                 })
        {
            lines.Add(corners[a]);
            lines.Add(corners[b]);
        }

        if (eye is { } eyePosition)
        {
            var center = (min + max) * 0.5f;
            var toEye = eyePosition - center;
            if (toEye.LengthSquared() > 1e-3f)
            {
                lines.Add(center);
                lines.Add(center + (Vector3.Normalize(toEye) * (GizmoShareOfDiagonal * (max - min).Length())));
            }
        }

        return lines.ToArray();
    }
}
