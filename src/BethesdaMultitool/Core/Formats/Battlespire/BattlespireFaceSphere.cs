using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;

namespace BethesdaMultitool.Core.Formats.Battlespire;

/// <summary>
///     The bounding sphere GAME.EXE gives one plane of a Battlespire mesh, and the plane's normal, in the mesh's own frame
///     in BS6 units: what its point-light registration tests a light against (<see cref="BattlespirePointLighting" />).
/// </summary>
/// <remarks>
///     <para>
///         Read: the .3D converter <c>sub_8767c</c> scales points and normals by 1/256 (dat_d96ed, dat_d96f5:
///         0.00390625) into float32; <c>sub_8826c</c> then gives every plane a 16-byte sphere (its array at runtime mesh
///         +0x38): the centre is the float32 sum of the plane's corners (every stored corner, in order) divided by the
///         corner count, and the radius the largest corner distance from it (the CRT square root, stored as float32).
///         <c>sub_8d071</c> registers a light against that sphere, and the face's light is sampled here at its centre.
///     </para>
///     <para>
///         Arithmetic: float32, rounded to nearest per operation, the model the lighting verifier scored 2,000 of 2,000
///         against GAME.EXE's own (truncating) arithmetic; the scaled points are exact.
///     </para>
/// </remarks>
/// <param name="Center">The mean of the plane's corners.</param>
/// <param name="Radius">The largest distance from the centre to a corner.</param>
/// <param name="Normal">The plane's stored normal, scaled by 1/256 (not renormalized, as GAME.EXE keeps it).</param>
internal readonly record struct BattlespireFaceSphere(Vector3 Center, float Radius, Vector3 Normal)
{
    /// <summary>The scale from native mesh units to BS6 units (1/256).</summary>
    public const float PointScale = 0.00390625f;

    /// <summary>The radius <c>sub_8826c</c> starts its search from (0xCE6E6B28).</summary>
    private const float StartRadius = -1.0e9f;

    /// <summary>The sphere and normal of one plane (see the type remarks).</summary>
    /// <param name="corners">The plane's stored corners, in native units, in order.</param>
    /// <param name="normal">The plane's stored normal, in native units.</param>
    /// <returns>The sphere.</returns>
    /// <exception cref="ArgumentException">The plane has no corner.</exception>
    public static BattlespireFaceSphere FromPlane(IReadOnlyList<XnGineMeshPoint> corners, XnGineMeshPoint normal)
    {
        ArgumentNullException.ThrowIfNull(corners);
        if (corners.Count == 0)
        {
            throw new ArgumentException("A plane has at least one corner.", nameof(corners));
        }

        float sumX = 0f;
        float sumY = 0f;
        float sumZ = 0f;
        foreach (var corner in corners)
        {
            sumX += Scale(corner.X);
            sumY += Scale(corner.Y);
            sumZ += Scale(corner.Z);
        }

        float count = corners.Count;
        var center = new Vector3(sumX / count, sumY / count, sumZ / count);
        var radius = StartRadius;
        foreach (var corner in corners)
        {
            var dx = Scale(corner.X) - center.X;
            var dy = Scale(corner.Y) - center.Y;
            var dz = Scale(corner.Z) - center.Z;
            var distance = (float)Math.Sqrt(BattlespirePointLighting.LengthSquared(dx, dy, dz));
            if (distance > radius)
            {
                radius = distance;
            }
        }

        return new BattlespireFaceSphere(center, radius,
            new Vector3(Scale(normal.X), Scale(normal.Y), Scale(normal.Z)));
    }

    private static float Scale(int value)
    {
        return value * PointScale;
    }
}
