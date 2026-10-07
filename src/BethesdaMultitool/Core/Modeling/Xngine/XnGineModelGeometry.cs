using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Xngine;

/// <summary>
///     Builds an XnGine mesh's primitives (cut-1c plan sections 3.1 and 3.2): one primitive per texture key that keeps a
///     plane with a triangle, in first-use order over ALL planes (<see cref="XnGineMesh.UniqueTextures" /> minus the
///     emptied keys, which is the legacy grouping); per primitive one vertex per (plane, corner) of every plane that
///     reaches the geometry, the source faces, the explicit source point domain, the <c>xngine.uv16</c> and
///     <c>xngine.plane</c> streams, and the reference triangles in their reference orientation.
/// </summary>
/// <remarks>
///     <para>
///         Per vertex: position <c>(X, -Y, -Z)</c> of the source point as float32, the half turn about X that
///         <see cref="XnGineModelBasis" /> declares (one rule for every XnGine game: FALL.EXE, GAME.EXE and RG.EXE all
///         display their native frame right-handed, so the half turn is a proper image of the game's model and the
///         former <c>(X, -Y, Z)</c> was its mirror image). Each coordinate is converted to float32 first and then negated,
///         so the value is exact below 2^24 (which every retail coordinate is) and a zero Y or Z becomes -0.0. Normal
///         <c>(Nx, -Ny, -Nz) / 256</c> of the plane's authored normal, negated the same way, exact and NOT normalized
///         (the GLB writer normalizes, an Approximated row); color white; texture coordinate the reference UV rule's
///         value <c>/ 16 / size</c> (<see cref="XnGineUvRule" />), computed as the legacy export computes it. Normal mode
///         Vertex, provenance Authored.
///     </para>
///     <para>
///         Faces: one per plane that reaches the geometry (but see the next paragraph for a plane whose corners repeat a
///         source point), its size the plane's corner count and its corners sequential vertex ordinals, in the STORED
///         corner order <c>(c0, c1, ..., c(n-1))</c> (<see cref="XnGineModelBasis.WindingRuleId" />): the half turn is
///         proper, so the stored orientation, the one GAME.EXE and RG.EXE draw as the front (FALL.EXE's cull was not
///         read), is kept as it is. Vertex <c>j</c> of a plane is source corner <c>j</c>. Triangles: each reference
///         triangle <c>(A, B, C)</c> is written <c>(A, B, C)</c>, unreversed. Collinear corners the corner test dropped
///         stay in the face; their vertices are not referenced by a triangle.
///     </para>
///     <para>
///         A plane whose corners name one source point twice (<see cref="RepeatsSourcePoint" />; 147 drawn retail planes
///         in 60 meshes, 135 of them with a triangle that covers area) cannot be one face: a Blender mesh cannot hold a
///         face that repeats a point, so Shared's Blender admission would omit it with its triangles (a Dropped
///         <c>faces-repeat-vertex</c> row). Such a plane reaches <c>Faces</c> under <see cref="RepeatedPointFaceRuleId" />
///         instead (owner rule "as visually lossless as possible", slice-5 finding 1 option (b)): its vertices are laid
///         out exactly as a one-face plane's, and it contributes one 3-corner face per kept reference triangle that names
///         three distinct points, listing the triangle's corners <c>(A, B, C)</c> as the triangle indices do, with one
///         <c>xngine.plane</c> value per face and one <c>xngine.uv16</c> tuple per face corner. A kept triangle that names a
///         point twice covers no area; it is left out of <c>Faces</c> and stays in the triangle indices, which remain the
///         reference triangulation. Retail (slice-7 receipt <c>measure_slice7.json</c>): 585 kept triangles, 493 faces
///         written, 92 left out (every one of zero area), and 12 planes keep no face (every kept triangle names a point
///         twice). The plane's stored corner list, the faces and the rule are kept in the <c>bmt.xngine.uv-rule</c> row
///         (<see cref="XnGineModelGeometryResult.RepeatedPointPlanes" />), so a corner no face reaches loses nothing.
///     </para>
///     <para>
///         Point indices: every primitive of the mesh declares the header's point count and the source point index of
///         each vertex, with the SAME source-domain identity (<see cref="PointDomainId" />, derived from the mesh's
///         point-list identity: container, record and point-list offset; never from sizes or positions), so a point is
///         counted once however many texture keys split it (Shared SA6). Two distinct points at the same position stay
///         distinct: nothing is welded.
///     </para>
///     <para>
///         <c>xngine.uv16</c> (semantic <c>xngine.texel16</c>): FaceCorner domain, Int16 x 2, the STORED u and v per
///         corner in face order, before the unfold and before accumulation (plan D1). <c>xngine.plane</c> (semantic
///         <c>xngine.plane-ordinal</c>): Face domain, Int32, the source plane ordinal, because primitives regroup planes
///         by key and omitted planes leave gaps.
///     </para>
///     <para>
///         A POSED mesh (a Redguard <c>.3DC</c> keyframe, plan section 4, passed with an <see cref="IXnGinePoseStack" />)
///         is built the same way from its keyframe, with two differences (plan decision D4): every vertex normal is
///         (0, 0, 0) with <see cref="SceneNormalMode.Flat" /> and Flat provenance, because a <c>.3DC</c> stores no normal
///         a <c>.3D</c> reader could use and Flat shading derives each pose's directions from its own triangles (Flat
///         forbids normal morph deltas); and every primitive carries the stack's later poses as morph targets in its own
///         vertex domain (<see cref="IXnGinePoseStack.TargetsFor" /> over the vertices' source points).
///     </para>
/// </remarks>
internal static class XnGineModelGeometry
{
    /// <summary>The stored-UV attribute's name.</summary>
    public const string UvAttributeName = "xngine.uv16";

    /// <summary>The stored-UV attribute's semantic.</summary>
    public const string UvAttributeSemantic = "xngine.texel16";

    /// <summary>The plane-ordinal attribute's name.</summary>
    public const string PlaneAttributeName = "xngine.plane";

    /// <summary>The plane-ordinal attribute's semantic.</summary>
    public const string PlaneAttributeSemantic = "xngine.plane-ordinal";

    /// <summary>
    ///     The texel size portable UVs divide by when a texture is not resolved: the legacy export's
    ///     <c>DefaultTextureSize</c>, Assumed. Slice 5 resolves no texture, so every primitive uses it.
    /// </summary>
    public const int FallbackTextureSize = 64;

    /// <summary>The rule a drawn plane whose corners name one source point twice reaches <c>Faces</c> by (see the type remarks).</summary>
    /// <remarks>
    ///     Version 2 (2026-10-06) lists each face's corners <c>(A, B, C)</c>, the reference orientation, under the reader's
    ///     half turn; version 1 listed them <c>(A, C, B)</c> under the former Y negation.
    /// </remarks>
    public const string RepeatedPointFaceRuleId = "bmt.xngine.repeated-point-faces-as-triangles/2";

    /// <summary>The rule <see cref="RepeatedPointFaceRuleId" /> names, as the <c>bmt.xngine.uv-rule</c> row states it.</summary>
    public const string RepeatedPointFaceRule =
        "a drawn plane whose corners name one source point twice reaches Faces as its kept reference triangles that name " +
        "three distinct points, one 3-corner face each listing (A, B, C) like the triangle indices, with one xngine.plane " +
        "value per face and one xngine.uv16 tuple per face corner; a kept triangle that names a point twice covers no area " +
        "and is left out of Faces (the triangle indices keep it); the plane's vertices, one per stored corner, are laid " +
        "out as a one-face plane's; every other drawn plane is one face of all its corners";

    /// <summary>The largest coordinate magnitude a float32 holds exactly.</summary>
    private const int ExactFloatLimit = 1 << 24;

    /// <summary>
    ///     The source point-domain identity every primitive of one mesh shares (Shared SA6): the container, record and
    ///     point-list offset for an archive entry, else the source occurrence and point-list offset.
    /// </summary>
    public static string PointDomainId(string sourceId, string path, ClassicContainerFacts? container,
        int pointListOffset)
    {
        ArgumentNullException.ThrowIfNull(sourceId);
        ArgumentNullException.ThrowIfNull(path);
        return container is null
            ? string.Create(CultureInfo.InvariantCulture, $"xngine.points:{sourceId}:{path}@{pointListOffset}")
            : string.Create(CultureInfo.InvariantCulture,
                $"xngine.points:{container.Kind}:{container.ContainerName}#{container.EntryIndex}:{container.EntryName}@{pointListOffset}");
    }

    /// <summary>
    ///     Builds the primitives (see the type remarks). <paramref name="planes" /> and <paramref name="rules" /> are per
    ///     plane of <paramref name="mesh" />, which must have been parsed with <see cref="XnGineUvHandling.Stored" />.
    ///     <paramref name="textureSize" /> gives the texel size a key's portable UVs divide by. <paramref name="poses" />
    ///     is the later poses of a posed mesh whose keyframe <paramref name="mesh" /> is (a Redguard <c>.3DC</c>), or null
    ///     for a static mesh (see the type remarks for what it changes).
    /// </summary>
    /// <exception cref="ArgumentException">The per-plane lists do not match the mesh, or the mesh was not parsed in stored-UV mode.</exception>
    /// <exception cref="InvalidDataException">No plane of the mesh yields a triangle, so it has no primitive.</exception>
    public static XnGineModelGeometryResult Build(XnGineMesh mesh, IReadOnlyList<XnGineTriangulatedPlane> planes,
        IReadOnlyList<XnGineUvRuleResult> rules, string pointDomainId,
        Func<XnGineTextureKey, (int Width, int Height)> textureSize, CancellationToken cancellationToken,
        IXnGinePoseStack? poses = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(planes);
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentException.ThrowIfNullOrWhiteSpace(pointDomainId);
        ArgumentNullException.ThrowIfNull(textureSize);
        if (planes.Count != mesh.Planes.Count || rules.Count != mesh.Planes.Count)
        {
            throw new ArgumentException("One triangulation and one UV rule result per plane are required.", nameof(planes));
        }

        if (mesh.UvHandling != XnGineUvHandling.Stored)
        {
            throw new ArgumentException("The mesh must be parsed with stored UVs (the xngine.uv16 stream).", nameof(mesh));
        }

        var (keys, emptied) = PrimitiveKeys(mesh, planes);
        if (keys.Count == 0)
        {
            throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture,
                $"None of the mesh's {mesh.Planes.Count} planes yields a triangle under the reference triangulation " +
                $"(every texture key is emptied), so the mesh has no primitive to draw."));
        }

        var rounded = mesh.Points.Any(static point =>
            Math.Abs((long)point.X) >= ExactFloatLimit || Math.Abs((long)point.Y) >= ExactFloatLimit ||
            Math.Abs((long)point.Z) >= ExactFloatLimit);
        var primitives = new ScenePrimitive[keys.Count];
        var repeated = new List<XnGineRepeatedPointPlane>();
        for (var index = 0; index < keys.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            primitives[index] = BuildPrimitive(mesh, planes, rules, keys[index], index, pointDomainId,
                textureSize(keys[index]), poses, repeated, cancellationToken);
        }

        repeated.Sort(static (a, b) => a.Plane.CompareTo(b.Plane));
        var repeatedWithArea = repeated.Count(plane => CoversArea(mesh, mesh.Planes[plane.Plane], planes[plane.Plane]));
        return new XnGineModelGeometryResult(primitives, keys, emptied, rounded, repeated, repeatedWithArea);
    }

    /// <summary>
    ///     The primitive keys (first use over all planes, every key that keeps a plane with a triangle) and the emptied
    ///     keys (first use, every key none of whose planes yields a triangle).
    /// </summary>
    public static (IReadOnlyList<XnGineTextureKey> Kept, IReadOnlyList<XnGineTextureKey> Emptied) PrimitiveKeys(
        XnGineMesh mesh, IReadOnlyList<XnGineTriangulatedPlane> planes)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(planes);
        var order = new List<XnGineTextureKey>();
        var drawn = new HashSet<uint>();
        for (var k = 0; k < mesh.Planes.Count; k++)
        {
            var key = XnGineTextureKey.Of(mesh.Planes[k]);
            if (!order.Contains(key))
            {
                order.Add(key);
            }

            if (!planes[k].IsOmitted)
            {
                drawn.Add(key.Key);
            }
        }

        return (order.Where(key => drawn.Contains(key.Key)).ToList(),
            order.Where(key => !drawn.Contains(key.Key)).ToList());
    }

    /// <summary>
    ///     True when two corners of <paramref name="plane" /> name the same source point, so its face's point indices
    ///     repeat that point (see <see cref="XnGineModelGeometryResult.RepeatedPointPlanes" />). Identity is the point
    ///     index, never the position: two distinct points at one position do not repeat.
    /// </summary>
    public static bool RepeatsSourcePoint(XnGinePlane plane)
    {
        ArgumentNullException.ThrowIfNull(plane);
        var seen = new HashSet<int>();
        foreach (var corner in plane.Points)
        {
            if (!seen.Add(corner.PointIndex))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Splits a drawn plane's kept triangles (<see cref="XnGineRepeatedPointPlane" />): the ones that name three distinct
    ///     source points, which become its faces, and the ones that name a point twice, which are left out of
    ///     <c>Faces</c> (they cover no area). Both keep fan order and the reference orientation.
    /// </summary>
    public static (IReadOnlyList<XnGineCornerTriangle> Faces, IReadOnlyList<XnGineCornerTriangle> LeftOut)
        SplitRepeatedPointTriangles(XnGinePlane plane, XnGineTriangulatedPlane triangulated)
    {
        ArgumentNullException.ThrowIfNull(plane);
        ArgumentNullException.ThrowIfNull(triangulated);
        var faces = new List<XnGineCornerTriangle>();
        var leftOut = new List<XnGineCornerTriangle>();
        foreach (var triangle in triangulated.Triangles)
        {
            var a = plane.Points[triangle.A].PointIndex;
            var b = plane.Points[triangle.B].PointIndex;
            var c = plane.Points[triangle.C].PointIndex;
            (a != b && b != c && a != c ? faces : leftOut).Add(triangle);
        }

        return (faces, leftOut);
    }

    /// <summary>True when one of the plane's kept triangles covers area (its exact integer cross product is not zero).</summary>
    private static bool CoversArea(XnGineMesh mesh, XnGinePlane plane, XnGineTriangulatedPlane triangulated)
    {
        foreach (var triangle in triangulated.Triangles)
        {
            var cross = XnGineTriangulation.Cross(mesh.Points[plane.Points[triangle.A].PointIndex],
                mesh.Points[plane.Points[triangle.B].PointIndex], mesh.Points[plane.Points[triangle.C].PointIndex]);
            if (cross != (0L, 0L, 0L))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     One primitive: every plane of <paramref name="key" /> that reaches the geometry, in plane order; with
    ///     <paramref name="poses" />, Flat and carrying the later poses as morph targets. A plane whose corners name a
    ///     point twice is written under <see cref="RepeatedPointFaceRuleId" /> and appended to <paramref name="repeated" />.
    /// </summary>
    private static ScenePrimitive BuildPrimitive(XnGineMesh mesh, IReadOnlyList<XnGineTriangulatedPlane> planes,
        IReadOnlyList<XnGineUvRuleResult> rules, XnGineTextureKey key, int materialIndex, string pointDomainId,
        (int Width, int Height) size, IXnGinePoseStack? poses, List<XnGineRepeatedPointPlane> repeated,
        CancellationToken cancellationToken)
    {
        var scaleU = 1f / size.Width;
        var scaleV = 1f / size.Height;
        var vertices = new List<SceneVertex>();
        var points = new List<int>();
        var indices = new List<int>();
        var faceSizes = new List<int>();
        var faceCorners = new List<int>();
        var storedUv = new List<short>();
        var planeOrdinals = new List<int>();
        for (var k = 0; k < mesh.Planes.Count; k++)
        {
            var plane = mesh.Planes[k];
            if (planes[k].IsOmitted || plane.TextureKey != key.Key)
            {
                continue;
            }

            if ((k & 255) == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var count = plane.Points.Count;
            var first = vertices.Count;
            var normal = poses is not null
                ? Vector3.Zero
                : new Vector3(plane.Normal.X / XnGineMesh.PointDivisor,
                    -(float)plane.Normal.Y / XnGineMesh.PointDivisor, -(float)plane.Normal.Z / XnGineMesh.PointDivisor);
            var rule = rules[k].Values;
            for (var j = 0; j < count; j++)
            {
                var corner = plane.Points[j];
                var point = mesh.Points[corner.PointIndex];
                var uv = rule[j];
                vertices.Add(new SceneVertex(new Vector3(point.X, -(float)point.Y, -(float)point.Z), normal, Vector4.One,
                    new Vector2(uv.U / XnGineMesh.TextureDivisor * scaleU, uv.V / XnGineMesh.TextureDivisor * scaleV)));
                points.Add(corner.PointIndex);
            }

            if (RepeatsSourcePoint(plane))
            {
                var (written, leftOut) = SplitRepeatedPointTriangles(plane, planes[k]);
                foreach (var triangle in written)
                {
                    AddFaceCorner(plane, first, triangle.A, faceCorners, storedUv);
                    AddFaceCorner(plane, first, triangle.B, faceCorners, storedUv);
                    AddFaceCorner(plane, first, triangle.C, faceCorners, storedUv);
                    faceSizes.Add(3);
                    planeOrdinals.Add(k);
                }

                repeated.Add(new XnGineRepeatedPointPlane(k, materialIndex, first, written, leftOut));
            }
            else
            {
                for (var j = 0; j < count; j++)
                {
                    AddFaceCorner(plane, first, j, faceCorners, storedUv);
                }

                faceSizes.Add(count);
                planeOrdinals.Add(k);
            }

            foreach (var triangle in planes[k].Triangles)
            {
                indices.Add(first + triangle.A);
                indices.Add(first + triangle.B);
                indices.Add(first + triangle.C);
            }
        }

        var faces = new SceneFaceList(faceSizes, faceCorners);
        var targets = poses?.TargetsFor(points, cancellationToken);
        return new ScenePrimitive(key.MaterialName, vertices, indices, materialIndex, morphTargets: targets,
            normalMode: poses is null ? SceneNormalMode.Vertex : SceneNormalMode.Flat)
        {
            Faces = faces,
            PointIndices = new ScenePointIndices(mesh.Points.Count, points, sourceDomainId: pointDomainId),
            Attributes =
            [
                new SceneAttributeStream(UvAttributeName, UvAttributeSemantic, SceneAttributeDomain.FaceCorner,
                    SceneAttributeComponentType.Int16, 2, faces.CornerCount, Int16Bytes(storedUv)),
                new SceneAttributeStream(PlaneAttributeName, PlaneAttributeSemantic, SceneAttributeDomain.Face,
                    SceneAttributeComponentType.Int32, 1, faces.FaceCount, Int32Bytes(planeOrdinals))
            ],
            NormalProvenance = new SceneNormalProvenance(poses is null
                ? SceneNormalProvenanceKind.Authored
                : SceneNormalProvenanceKind.Flat)
        };
    }

    /// <summary>
    ///     Appends one face corner: the vertex of source corner <paramref name="corner" /> of a plane whose first vertex is
    ///     <paramref name="first" /> (vertex <c>first + q</c> carries source corner <c>q</c>), and the corner's stored u and
    ///     v to the <c>xngine.uv16</c> stream.
    /// </summary>
    private static void AddFaceCorner(XnGinePlane plane, int first, int corner, List<int> faceCorners,
        List<short> storedUv)
    {
        faceCorners.Add(first + corner);
        storedUv.Add(checked((short)plane.Points[corner].U));
        storedUv.Add(checked((short)plane.Points[corner].V));
    }

    /// <summary>Little-endian int16 bytes, the storage <see cref="SceneAttributeStream" /> requires.</summary>
    private static byte[] Int16Bytes(List<short> values)
    {
        var bytes = new byte[values.Count * 2];
        for (var i = 0; i < values.Count; i++)
        {
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), values[i]);
        }

        return bytes;
    }

    /// <summary>Little-endian int32 bytes, the storage <see cref="SceneAttributeStream" /> requires.</summary>
    private static byte[] Int32Bytes(List<int> values)
    {
        var bytes = new byte[values.Count * 4];
        for (var i = 0; i < values.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(i * 4), values[i]);
        }

        return bytes;
    }
}
