namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     How one drawn plane whose corners name a source point twice reached <c>Faces</c> under
///     <see cref="XnGineModelGeometry.RepeatedPointFaceRuleId" />: its vertices are laid out as every other plane's (one
///     per corner, face order, from <see cref="FirstVertex" />), and instead of one face of all its corners it contributes
///     one 3-corner face per kept reference triangle that names three distinct source points. The kept triangles that name
///     one point twice cover no area and are left out of <c>Faces</c> (they stay in the triangle indices, as the reference
///     emits them). The plane's stored corner list and this layout are kept in the <c>bmt.xngine.uv-rule</c> row, so no
///     corner is lost even when it reaches no face.
/// </summary>
/// <param name="Plane">The source plane ordinal.</param>
/// <param name="Primitive">The primitive (texture key) holding the plane's vertices, faces and triangles.</param>
/// <param name="FirstVertex">
///     The plane's first vertex in that primitive: vertex <c>FirstVertex + j</c> carries source corner
///     <see cref="XnGineModelGeometry.CornerOfVertex" /><c>(n, j)</c>, exactly as for a plane written as one face.
/// </param>
/// <param name="Faces">
///     The kept triangles written as faces, in fan order and in the reference orientation <c>(A, B, C)</c>; each face lists
///     its corners <c>(A, C, B)</c>, the order the triangle indices use.
/// </param>
/// <param name="LeftOut">
///     The kept triangles, in fan order and the reference orientation, left out of <c>Faces</c> because they name one
///     source point twice (so they cover no area).
/// </param>
internal sealed record XnGineRepeatedPointPlane(
    int Plane,
    int Primitive,
    int FirstVertex,
    IReadOnlyList<XnGineCornerTriangle> Faces,
    IReadOnlyList<XnGineCornerTriangle> LeftOut);
