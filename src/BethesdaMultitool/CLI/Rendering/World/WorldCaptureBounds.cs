// SPDX-License-Identifier: 0BSD
using System.Numerics;

namespace BethesdaMultitool.CLI.Rendering.World;

/// <summary>Accumulates visible geometry in the fixed capture orientation, without inventing world-union box corners.</summary>
internal sealed class WorldCaptureBounds
{
    /// <summary>The existing Z-up three-quarter eye direction.</summary>
    internal static Vector3 EyeDirection { get; } = Vector3.Normalize(new Vector3(1, -1, 1.2f));

    // The exact same orientation fits bounds and draws them; translation is added only after fitting.
    private static readonly Matrix4x4 Orientation = Matrix4x4.CreateLookAt(Vector3.Zero, -EyeDirection, Vector3.UnitZ);

    /// <summary>Smallest camera-oriented coordinates, before eye translation.</summary>
    internal Vector3 ProjectedMinimum { get; private set; } = new(float.MaxValue);

    /// <summary>Largest camera-oriented coordinates, before eye translation.</summary>
    internal Vector3 ProjectedMaximum { get; private set; } = new(float.MinValue);

    /// <summary>Retains world-box fitting when a draw-time deformation has no qualified capture reach.</summary>
    internal bool RequiresWorldBox { get; set; }

    /// <summary>Includes a visible world vertex or a conservative transformed local-mesh corner.</summary>
    internal void Include(Vector3 point)
    {
        var projected = Vector3.TransformNormal(point, Orientation);
        if (!float.IsFinite(projected.X) || !float.IsFinite(projected.Y) || !float.IsFinite(projected.Z))
        {
            throw new InvalidDataException("Visible geometry contains non-finite projected capture bounds.");
        }
        ProjectedMinimum = Vector3.Min(ProjectedMinimum, projected);
        ProjectedMaximum = Vector3.Max(ProjectedMaximum, projected);
    }

    /// <summary>Includes a proven local sphere without replacing it by the corners of a larger box.</summary>
    internal void IncludeSphere(Vector3 center, float radius, Matrix4x4 transform,
        ref Vector3 minimum, ref Vector3 maximum)
    {
        if (!float.IsFinite(radius) || radius < 0)
        {
            throw new InvalidDataException("Dynamic capture bounds require a finite, nonnegative radius.");
        }
        var worldCenter = Vector3.Transform(center, transform);
        var worldExtent = SphereExtent(radius, transform);
        var projectedTransform = transform * Orientation;
        var projectedCenter = Vector3.Transform(center, projectedTransform);
        var projectedExtent = SphereExtent(radius, projectedTransform);
        var worldMinimum = worldCenter - worldExtent;
        var worldMaximum = worldCenter + worldExtent;
        var projectedMinimum = projectedCenter - projectedExtent;
        var projectedMaximum = projectedCenter + projectedExtent;
        if (!Finite(worldMinimum) || !Finite(worldMaximum) || !Finite(projectedMinimum) || !Finite(projectedMaximum))
        {
            throw new InvalidDataException("Dynamic geometry contains non-finite capture bounds.");
        }
        minimum = Vector3.Min(minimum, worldMinimum);
        maximum = Vector3.Max(maximum, worldMaximum);
        ProjectedMinimum = Vector3.Min(ProjectedMinimum, projectedMinimum);
        ProjectedMaximum = Vector3.Max(ProjectedMaximum, projectedMaximum);
    }

    /// <summary>Encloses static baked particle cards as they re-face, using their existing submesh radius.</summary>
    /// <param name="centers">The existing local center of each generated symmetric four-corner card.</param>
    /// <param name="radius">The sphere radius that encloses all original submesh vertices.</param>
    /// <param name="transform">The unchanged placement matrix used by the direct leaf vertex shader.</param>
    /// <param name="minimum">Accumulated world lower bound.</param>
    /// <param name="maximum">Accumulated world upper bound.</param>
    internal void IncludeBakedParticleCards(ReadOnlySpan<Vector3> centers, float radius, Matrix4x4 transform,
        ref Vector3 minimum, ref Vector3 maximum)
    {
        // Opposite generated corners are two card diagonals apart and lie in the existing sphere,
        // so each card diagonal is at most radius. Re-facing preserves its length about that card's
        // own center; the whole cloud's original sphere alone need not contain every new facing.
        // HLSL reads the untransposed CPU matrix column-major: uWorld[0].xyz is this CPU column.
        var scale = new Vector3(transform.M11, transform.M21, transform.M31).Length();
        foreach (var center in centers)
        {
            IncludeSphere(Vector3.Transform(center, transform), radius * scale, Matrix4x4.Identity,
                ref minimum, ref maximum);
        }
    }

    /// <summary>Each coordinate's support is radius times the affine linear column length, including nonuniform scale.</summary>
    private static Vector3 SphereExtent(float radius, Matrix4x4 transform) => radius * new Vector3(
        new Vector3(transform.M11, transform.M21, transform.M31).Length(),
        new Vector3(transform.M12, transform.M22, transform.M32).Length(),
        new Vector3(transform.M13, transform.M23, transform.M33).Length());

    /// <summary>Checks every coordinate before publishing accumulated dynamic bounds.</summary>
    private static bool Finite(Vector3 point) => float.IsFinite(point.X) && float.IsFinite(point.Y) && float.IsFinite(point.Z);

    /// <summary>Adds eye translation to the exact orientation used by the bounds accumulator.</summary>
    internal static Matrix4x4 CreateView(Vector3 eye)
    {
        var view = Orientation;
        view.Translation = Vector3.TransformNormal(-eye, Orientation);
        return view;
    }

    /// <summary>Includes all eight transformed corners; empty meshes contribute no bounds.</summary>
    internal static void IncludeTransformed(Vector3 localMinimum, Vector3 localMaximum, Matrix4x4 transform,
        ref Vector3 minimum, ref Vector3 maximum, WorldCaptureBounds? framing = null)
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
            framing?.Include(point);
        }
    }
}
