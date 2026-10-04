using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     The geometry <see cref="XnGineModelGeometry.Build" /> produced for one XnGine mesh: the primitives in their
///     document order with the texture key each one draws, the texture keys left with no primitive, and how each drawn
///     plane whose corners repeat a source point reached <c>Faces</c>.
/// </summary>
/// <param name="Primitives">One primitive per surviving texture key, in first-use order.</param>
/// <param name="Keys">The texture key of each primitive (key i belongs to primitive i and to material i).</param>
/// <param name="EmptiedKeys">
///     The texture keys every plane of which yields no triangle (plan D5), in first-use order: they get no primitive
///     (9 retail keys over 9 meshes; no retail mesh loses every key).
/// </param>
/// <param name="PositionRounded">True when a coordinate's magnitude reaches 2^24, so a float32 position is rounded.</param>
/// <param name="RepeatedPointPlanes">
///     The drawn planes, in plane order, whose corners name one source point more than once
///     (<see cref="XnGineModelGeometry.RepeatsSourcePoint" />), each with the faces it was written as
///     (<see cref="XnGineModelGeometry.RepeatedPointFaceRuleId" />): its kept triangles that name three distinct points,
///     one 3-corner face each, because a Blender mesh cannot hold a face that repeats a point. Retail (slice-7 receipt
///     <c>measure_slice7.json</c>): 147 drawn planes in 60 meshes keep 585 triangles, written as 493 faces, and the 92
///     left out all name a point twice and cover no area; 12 of the planes keep no face at all (every kept triangle
///     names a point twice). No-triangle planes never reach the geometry and are not listed.
/// </param>
/// <param name="RepeatedPointPlanesWithArea">
///     How many of <paramref name="RepeatedPointPlanes" /> keep a triangle that covers area (135 of the 147 retail
///     planes).
/// </param>
internal sealed record XnGineModelGeometryResult(
    IReadOnlyList<ScenePrimitive> Primitives,
    IReadOnlyList<XnGineTextureKey> Keys,
    IReadOnlyList<XnGineTextureKey> EmptiedKeys,
    bool PositionRounded,
    IReadOnlyList<XnGineRepeatedPointPlane> RepeatedPointPlanes,
    int RepeatedPointPlanesWithArea)
{
    /// <summary>The source ordinals of <see cref="RepeatedPointPlanes" />, in plane order.</summary>
    public IReadOnlyList<int> RepeatedPointPlaneOrdinals => RepeatedPointPlanes.Select(static plane => plane.Plane).ToList();

    /// <summary>The faces <see cref="RepeatedPointPlanes" /> were written as, one per kept triangle naming three points.</summary>
    public int RepeatedPointFaces => RepeatedPointPlanes.Sum(static plane => plane.Faces.Count);

    /// <summary>The kept triangles of <see cref="RepeatedPointPlanes" /> left out of <c>Faces</c> (each names a point twice).</summary>
    public int RepeatedPointTrianglesLeftOut => RepeatedPointPlanes.Sum(static plane => plane.LeftOut.Count);

    /// <summary>The planes of <see cref="RepeatedPointPlanes" /> that keep no face: every kept triangle names a point twice.</summary>
    public int RepeatedPointPlanesWithoutFace => RepeatedPointPlanes.Count(static plane => plane.Faces.Count == 0);

    /// <summary>
    ///     The source points no primitive vertex names, ascending (slice-6 review finding 2): no plane corner names them,
    ///     or only corners of planes that yield no triangle do, which reach no primitive. Their coordinates reach no
    ///     vertex or morph target, so the readers keep them in a native row (<c>bmt.xngine.unreferenced-points</c>,
    ///     <c>bmt.redguard.3dc.unreferenced-points</c>). Retail: 49 points in 9 static meshes (1 named by no corner, 48
    ///     only by no-triangle planes) and 7 points in 4 <c>.3DC</c> files (named by no corner), review receipt
    ///     <c>measure_review6_fixes.json</c>.
    /// </summary>
    /// <param name="pointCount">The mesh's point count, the size of the point domain every primitive shares.</param>
    /// <exception cref="InvalidOperationException">A primitive carries no point indices (every XnGine primitive does).</exception>
    public IReadOnlyList<int> UnreferencedPoints(int pointCount)
    {
        var named = new bool[pointCount];
        foreach (var primitive in Primitives)
        {
            var indices = primitive.PointIndices ??
                          throw new InvalidOperationException("Every XnGine primitive carries its source point indices.");
            foreach (var point in indices.Values)
            {
                named[point] = true;
            }
        }

        var unreferenced = new List<int>();
        for (var point = 0; point < named.Length; point++)
        {
            if (!named[point])
            {
                unreferenced.Add(point);
            }
        }

        return unreferenced;
    }
}
