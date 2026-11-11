using System.Numerics;

namespace BethesdaMultitool.Core.WorldData.ObjectLod;

/// <summary>
///     BMT's full-reference footprint, the square in which the world view draws full REFRs, so that an object LOD copy is
///     drawn exactly where the full reference is not (rule R8, design review finding F1). At HEAD
///     <c>ReferenceRenderer12</c> keeps a reference unless its cull center lies beyond a half extent along either axis
///     (Chebyshev, never a circle):
///     <list type="bullet">
///         <item>
///             the frame's exact test <c>PassesExactCull</c>: |dx| or |dy| &gt; cylinder radius + cull radius +
///             FrustumCullMargin (<see cref="ExactReach" />), applied whenever the frame refilters its widened batches;
///         </item>
///         <item>
///             the establishment cull: |dx| or |dy| &gt; cylinder radius + exit margin (one cell) + cull radius +
///             FrustumCullMargin + drift slack (<see cref="EstablishmentReach" />), which is the drawn set when the frame
///             does not refilter.
///         </item>
///     </list>
///     The same float32 sums in the same order, so a caller that passes the frame's own reach gets the exact complement.
///     Package OBJLOD-C makes <c>ReferenceRenderer12</c> call these (OB-FIRE2 holds that file now); until then this type
///     restates the renderer's formula and a change to one must change the other.
/// </summary>
internal static class ObjectLodFullReferenceFootprint
{
    /// <summary><c>ReferenceRenderer12.FrustumCullMargin</c> at HEAD (512 world units).</summary>
    public const float FrustumCullMargin = 512f;

    /// <summary>The reach of <c>PassesExactCull</c>: cylinder radius + cull radius + FrustumCullMargin.</summary>
    /// <param name="cylinderRadius">The frame's cylinder radius (the render distance R).</param>
    /// <param name="cullRadius">The reference's cull radius.</param>
    /// <returns>The half extent of the kept square.</returns>
    public static float ExactReach(float cylinderRadius, float cullRadius)
    {
        var reach = cylinderRadius + cullRadius + FrustumCullMargin;
        return reach;
    }

    /// <summary>
    ///     The reach of the establishment cull: cylinder radius + exit margin + cull radius + FrustumCullMargin + drift
    ///     slack, summed left to right as the renderer sums it.
    /// </summary>
    /// <param name="cylinderRadius">The frame's cylinder radius.</param>
    /// <param name="exitMargin">The exit margin (one cell at HEAD).</param>
    /// <param name="cullRadius">The reference's cull radius.</param>
    /// <param name="driftSlack">The drift slack (0 for an exact establishment).</param>
    /// <returns>The half extent of the kept square.</returns>
    public static float EstablishmentReach(float cylinderRadius, float exitMargin, float cullRadius, float driftSlack)
    {
        var reach = cylinderRadius + exitMargin + cullRadius + FrustumCullMargin + driftSlack;
        return reach;
    }

    /// <summary>
    ///     True when a full reference centered at <paramref name="center" /> is kept: neither |dx| nor |dy| is above the
    ///     reach (the renderer rejects on &gt;, so equality is kept).
    /// </summary>
    /// <param name="center">The cull center (XY).</param>
    /// <param name="camera">The cylinder position (XY).</param>
    /// <param name="reach">The frame's reach for this reference.</param>
    /// <returns>True inside the square.</returns>
    public static bool IsKept(Vector2 center, Vector2 camera, float reach)
    {
        return !(MathF.Abs(center.X - camera.X) > reach || MathF.Abs(center.Y - camera.Y) > reach);
    }

    /// <summary>R8: an object LOD copy draws only where a full reference with the same cull center and radius would not.</summary>
    /// <param name="center">The copy's cull center (XY).</param>
    /// <param name="camera">The cylinder position (XY).</param>
    /// <param name="reach">The frame's reach for the copy's cull radius.</param>
    /// <returns>True when the copy draws.</returns>
    public static bool DrawsLodCopy(Vector2 center, Vector2 camera, float reach)
    {
        return !IsKept(center, camera, reach);
    }

    /// <summary>
    ///     R9: a merged (minimum-level) block draws only when no point of its square lies in the kept square, so no part of
    ///     it can overlap the full references.
    /// </summary>
    /// <param name="min">The block square's south-west corner.</param>
    /// <param name="max">The block square's north-east corner.</param>
    /// <param name="camera">The cylinder position (XY).</param>
    /// <param name="reach">The frame's reach with a cull radius of 0.</param>
    /// <returns>True when the square lies wholly outside the kept square.</returns>
    public static bool IsSquareWhollyOutside(Vector2 min, Vector2 max, Vector2 camera, float reach)
    {
        var overlapsX = min.X <= camera.X + reach && max.X >= camera.X - reach;
        var overlapsY = min.Y <= camera.Y + reach && max.Y >= camera.Y - reach;
        return !(overlapsX && overlapsY);
    }
}
