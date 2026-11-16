using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Vegetation;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
///     The drawn reference cull's non-frustum rule, shared by the drawn cull and the live memory census so both
///     admit a placement by one function. The drawn cull passes its drift slack for both slacks; the census passes
///     its own per-axis slack and a straight-line slack, which bound different terms (the square, cell and bucket
///     reaches are per axis; the grass hard end and the small-prop cutoff are straight-line distances).
/// </summary>
internal static class ReferencePlacementReach12
{
    /// <summary>
    ///     Resolves the cull sphere: once a mesh is resident, its actual local bounding radius around the NIF origin,
    ///     scaled by the basis X length (uniform scale); before that, the OBND-derived sphere baked at load.
    /// </summary>
    /// <param name="reference">Placement under test.</param>
    /// <param name="meshLocalRadius">Resolved local radius by mesh id; read only.</param>
    /// <param name="center">World-space sphere center.</param>
    /// <param name="radius">World-space sphere radius.</param>
    internal static void ResolveCullSphere(
        in RenderableReference reference,
        Dictionary<uint, float> meshLocalRadius,
        out Vector3 center,
        out float radius)
    {
        if (meshLocalRadius.TryGetValue(reference.MeshId, out var localRadius))
        {
            center = reference.WorldMatrix.Translation;
            var basisX = new Vector3(reference.WorldMatrix.M11, reference.WorldMatrix.M12, reference.WorldMatrix.M13);
            radius = localRadius * basisX.Length(); // uniform-scale assumption (FNV refs)
        }
        else
        {
            center = reference.BoundsCenter;
            radius = reference.BoundsRadius;
        }
    }

    /// <summary>
    ///     Tests the square footprint, the grass hard end and the optional small-prop distance cutoff. The frustum
    ///     and shadow-ring terms stay with the drawn cull: they only choose between drawn, shadow-only and culled.
    /// </summary>
    /// <param name="reference">Placement under test.</param>
    /// <param name="cullCenter">Sphere center from <see cref="ResolveCullSphere" />.</param>
    /// <param name="cullRadius">Sphere radius from <see cref="ResolveCullSphere" />.</param>
    /// <param name="centerX">World X of the camera (drawn cull) or of the census origin.</param>
    /// <param name="centerY">World Y of the camera (drawn cull) or of the census origin.</param>
    /// <param name="renderRadius">Drawn radius in world units.</param>
    /// <param name="exitMargin">One cell of draw hysteresis.</param>
    /// <param name="frustumCullMargin">The cull's fixed margin.</param>
    /// <param name="axisSlack">Per-axis slack added to the square reach.</param>
    /// <param name="radialSlack">Straight-line slack added to the grass hard end.</param>
    /// <param name="grass">The game's grass distance envelope.</param>
    /// <param name="distanceLod">Whether the small-prop distance cutoff is on.</param>
    /// <param name="smallPropLodRadius">Radius below which a prop is small.</param>
    /// <param name="smallPropCutoffSquared">Squared small-prop cutoff distance, its slack included.</param>
    /// <param name="dx">Cull-center X offset from the center, for the caller's ring tests.</param>
    /// <param name="dy">Cull-center Y offset from the center, for the caller's ring tests.</param>
    /// <returns>True when the placement lies outside the reach.</returns>
    internal static bool IsOutsideReach(
        in RenderableReference reference,
        Vector3 cullCenter,
        float cullRadius,
        float centerX,
        float centerY,
        float renderRadius,
        float exitMargin,
        float frustumCullMargin,
        float axisSlack,
        float radialSlack,
        in GrassDistanceEnvelope grass,
        bool distanceLod,
        float smallPropLodRadius,
        float smallPropCutoffSquared,
        out float dx,
        out float dy)
    {
        dx = cullCenter.X - centerX;
        dy = cullCenter.Y - centerY;
        var distSq = dx * dx + dy * dy; // retained for the small-prop distance LOD below
        // Include the same FrustumCullMargin the frustum test uses, so a reference whose OBND
        // bounds underestimate its real extent (or whose center sits just outside the square)
        // is not dropped at the cylinder edge a frame before its true mesh radius resolves.
        var maxDist = renderRadius + exitMargin + cullRadius + frustumCullMargin + axisSlack;
        // Square ("Dist") footprint: reject iff the object falls outside the half-extent box
        // along either axis (Chebyshev), so references load as a square matching the terrain/
        // grid footprint instead of a circle.
        var rejected = MathF.Abs(dx) > maxDist || MathF.Abs(dy) > maxDist;
        // FNV's shipped fGrassStartFadeDistance/fGrassFadeRange describe a hard end at
        // 8000 world units. Only authored LAND/GRAS placements participate. The
        // establishment pass widens that end by the same camera-drift slack as the
        // other tolerant tests; DrawOpaqueBatches removes the slack every frame.
        if (!rejected && !GrassDistanceCullPolicy.Passes(
                reference.IsGrass,
                in grass,
                HorizontalDistanceSquared(reference.WorldMatrix.Translation, centerX, centerY),
                renderRadius,
                radialSlack))
        {
            rejected = true;
        }
        // A5, distance LOD: drop small props (clutter: barrels, debris, rocks) well beyond the
        // near field. Large props (cullRadius >= threshold) are never distance-culled.
        if (distanceLod && !rejected && cullRadius < smallPropLodRadius && distSq > smallPropCutoffSquared)
        {
            rejected = true;
        }
        return rejected;
    }

    /// <summary>Squared horizontal distance from the placement origin (the renderer keeps its own copy).</summary>
    /// <param name="placement">Absolute placement origin.</param>
    /// <param name="cameraX">World X of the center.</param>
    /// <param name="cameraY">World Y of the center.</param>
    /// <returns>The squared horizontal distance.</returns>
    private static float HorizontalDistanceSquared(Vector3 placement, float cameraX, float cameraY)
    {
        var dx = placement.X - cameraX;
        var dy = placement.Y - cameraY;
        return (dx * dx) + (dy * dy);
    }
}
