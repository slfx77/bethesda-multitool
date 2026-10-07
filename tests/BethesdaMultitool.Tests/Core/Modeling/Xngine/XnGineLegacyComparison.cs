using System.Globalization;
using System.Numerics;
using System.Text.Json.Nodes;
using BethesdaMultitool.Core.Formats.Xngine.Mesh;
using BethesdaMultitool.Core.Modeling.Xngine;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Tests.Core.Modeling.Xngine;

/// <summary>
///     The A3x comparison (cut-1c plan section 9): the reader's document against the legacy extractor
///     (<see cref="XnGineMesh.Parse" /> plus <see cref="XnGineMeshDecomposer.Decompose" />, as <c>classic mesh export</c>
///     runs them) PER PLANE, TRIANGLE FOR TRIANGLE, against the legacy DECOMPOSER's triangle stream in its own
///     orientation: each legacy polygon triangle <c>(0, i, i+1)</c> (never the exporter's swapped form, which belonged to
///     the former mirrored frame), and the reader's i-th triangle of the same plane must carry the same three corners in
///     the same order: the native position (the legacy /256 undone exactly) under the reader's half turn,
///     <c>(x, -y, -z)</c>, the legacy's normalized native normal under the same half turn (the reader's authored normal
///     normalized), and the legacy texel UV divided by the plane's primitive texel size: the 64-texel fallback both sides
///     use without textures, or (slice 7) the size the reader resolved for the primitive's key, the size the legacy
///     exporter divides by too once a texture provider supplies the image. The decomposer works in the native frame, so
///     this comparison does not depend on how the legacy exporter maps that frame.
/// </summary>
/// <remarks>
///     <para>
///         Exclusions, each counted and returned rather than silently skipped: a plane the legacy keeps and the reader
///         omits (the zero-normal three-corner planes, plan D5), whose shape the caller asserts; and a plane whose UVs
///         the legacy parse unfolded while the reader did not (a Redguard record reaches the reference's unfold through
///         its object id of 0 or its segment index), whose UVs are not compared but whose positions, normals and
///         triangles still are. The comparison shares <see cref="XnGineMesh.Parse" /> with the reader, so it catches
///         reader errors, not parser errors (hop A6 covers the parser).
///     </para>
///     <para>
///         The reader side is extracted into plain per-plane lists (<see cref="ReaderPlanes" />) so a control can
///         perturb them (move a vertex, fan from c0) and show the comparison fails. A plane whose corners repeat a source
///         point is written as its kept triangles (<see cref="XnGineModelGeometry.RepeatedPointFaceRuleId" />), so its
///         vertices are not one face's: its layout is taken from the <c>bmt.xngine.uv-rule</c> row's
///         <c>repeatedPointPlaneCorners</c>, and its faces are returned for the callers to check.
///     </para>
/// </remarks>
internal static class XnGineLegacyComparison
{
    /// <summary>
    ///     One plane as the reader drew it: its vertices in stored corner order (vertex j carries source corner j), its
    ///     triangles, its source points and its faces, all as plane-local vertex ordinals.
    /// </summary>
    /// <param name="Plane">The source plane ordinal.</param>
    /// <param name="Vertices">The plane's vertices in face order.</param>
    /// <param name="Triangles">The triangles whose corners lie in this plane, as plane-local vertex ordinals, in index order.</param>
    /// <param name="Points">The source point of each plane-local vertex (<c>PointIndices</c>), or null for a control.</param>
    /// <param name="Faces">
    ///     The plane's faces as plane-local vertex ordinals in face-corner order: one face <c>0 .. n-1</c>, or one 3-corner
    ///     face per written triangle for a plane whose corners repeat a source point (none when it keeps no face).
    /// </param>
    /// <param name="FaceUv">The <c>xngine.uv16</c> tuple of every corner of <see cref="Faces" />, in the same order.</param>
    /// <param name="Primitive">The primitive holding the plane, or -1 for a control.</param>
    /// <param name="FirstVertex">The plane's first vertex in that primitive, or -1 for a control.</param>
    internal sealed record ReaderPlane(
        int Plane,
        IReadOnlyList<SceneVertex> Vertices,
        IReadOnlyList<(int A, int B, int C)> Triangles,
        IReadOnlyList<int>? Points = null,
        IReadOnlyList<int[]>? Faces = null,
        IReadOnlyList<(int U, int V)>? FaceUv = null,
        int Primitive = -1,
        int FirstVertex = -1);

    /// <summary>The outcome of one comparison.</summary>
    /// <param name="ComparedPlanes">Planes compared triangle for triangle.</param>
    /// <param name="ComparedTriangles">Triangles compared.</param>
    /// <param name="Mismatches">Every difference found (empty when the reader agrees).</param>
    /// <param name="LegacyKeptReaderOmitted">Planes the legacy keeps and the reader omits (ordinal list).</param>
    /// <param name="UvExcludedPlanes">Planes whose UVs were not compared because only the legacy parse unfolded them.</param>
    internal sealed record Result(
        int ComparedPlanes,
        int ComparedTriangles,
        IReadOnlyList<string> Mismatches,
        IReadOnlyList<int> LegacyKeptReaderOmitted,
        IReadOnlyList<int> UvExcludedPlanes);

    /// <summary>
    ///     The reader's planes, keyed by source plane ordinal (see <see cref="ReaderPlane" />). A plane written as one face
    ///     takes its vertex range from that face (sequential ordinals); a plane whose corners repeat a source point takes
    ///     it from the <c>bmt.xngine.uv-rule</c> row (<see cref="RepeatedPointLayout" />), whether or not it kept a face.
    ///     The ranges must tile every primitive's vertices exactly, and every triangle and face must lie in one range.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    ///     A face or triangle spans two planes, a one-face plane's corners are not sequential, a plane appears twice, or
    ///     the ranges do not tile a primitive's vertices.
    /// </exception>
    public static Dictionary<int, ReaderPlane> ReaderPlanes(ModelDocument document)
    {
        var layout = RepeatedPointLayout(document);
        var planes = new Dictionary<int, ReaderPlane>();
        var primitives = document.Meshes.SelectMany(static mesh => mesh.Primitives).ToList();
        for (var p = 0; p < primitives.Count; p++)
        {
            var primitive = primitives[p];
            var faces = primitive.Faces ?? throw new InvalidOperationException("The primitive carries no faces.");
            var points = primitive.PointIndices?.Values ??
                         throw new InvalidOperationException("The primitive carries no point indices.");
            var ordinals = XnGineModelTestSupport.PlaneOrdinals(primitive);
            var uv = XnGineModelTestSupport.StoredUv(primitive);
            var ranges = new Dictionary<int, (int First, int Count)>();
            var faceLists = new Dictionary<int, List<int[]>>();
            var faceUv = new Dictionary<int, List<(int U, int V)>>();
            foreach (var (ordinal, entry) in layout.Where(pair => pair.Value.Primitive == p))
            {
                ranges.Add(ordinal, (entry.FirstVertex, entry.CornerCount));
            }

            var cursor = 0;
            for (var f = 0; f < faces.FaceCount; f++)
            {
                var size = faces.FaceSizes[f];
                var corners = Enumerable.Range(cursor, size).Select(c => faces.CornerIndices[c]).ToArray();
                var ordinal = ordinals[f];
                if (!layout.ContainsKey(ordinal))
                {
                    if (!ranges.TryAdd(ordinal, (corners[0], size)) ||
                        !corners.SequenceEqual(Enumerable.Range(corners[0], size)))
                    {
                        throw new InvalidOperationException($"Plane {ordinal} appears twice or its face is not sequential.");
                    }
                }

                if (!faceLists.TryGetValue(ordinal, out var list))
                {
                    list = [];
                    faceLists[ordinal] = list;
                    faceUv[ordinal] = [];
                }

                list.Add(corners);
                faceUv[ordinal].AddRange(Enumerable.Range(cursor, size).Select(c => ((int)uv[c].U, (int)uv[c].V)));
                cursor += size;
            }

            var planeOfVertex = Enumerable.Repeat(-1, primitive.Vertices.Count).ToArray();
            foreach (var (ordinal, (first, count)) in ranges)
            {
                for (var v = first; v < first + count; v++)
                {
                    if (v >= planeOfVertex.Length || planeOfVertex[v] != -1)
                    {
                        throw new InvalidOperationException($"Plane {ordinal}'s vertex range overlaps another or the domain.");
                    }

                    planeOfVertex[v] = ordinal;
                }
            }

            if (planeOfVertex.Contains(-1))
            {
                throw new InvalidOperationException($"Primitive {p}'s planes do not cover its vertices.");
            }

            var triangles = ranges.Keys.ToDictionary(static ordinal => ordinal, static _ => new List<(int, int, int)>());
            for (var t = 0; t + 2 < primitive.Indices.Count; t += 3)
            {
                var plane = planeOfVertex[primitive.Indices[t]];
                if (planeOfVertex[primitive.Indices[t + 1]] != plane || planeOfVertex[primitive.Indices[t + 2]] != plane)
                {
                    throw new InvalidOperationException($"Triangle {t / 3} spans two planes.");
                }

                var first = ranges[plane].First;
                triangles[plane].Add((primitive.Indices[t] - first, primitive.Indices[t + 1] - first,
                    primitive.Indices[t + 2] - first));
            }

            foreach (var (ordinal, (first, count)) in ranges)
            {
                var local = faceLists.GetValueOrDefault(ordinal) ?? [];
                if (local.SelectMany(static face => face).Any(v => v < first || v >= first + count))
                {
                    throw new InvalidOperationException($"A face of plane {ordinal} reaches outside its vertices.");
                }

                planes.Add(ordinal, new ReaderPlane(ordinal,
                    primitive.Vertices.Skip(first).Take(count).ToArray(),
                    triangles[ordinal],
                    points.Skip(first).Take(count).ToArray(),
                    local.Select(face => face.Select(v => v - first).ToArray()).ToArray(),
                    faceUv.GetValueOrDefault(ordinal) ?? [],
                    p,
                    first));
            }
        }

        return planes;
    }

    /// <summary>One entry of the <c>bmt.xngine.uv-rule</c> row's <c>repeatedPointPlaneCorners</c>.</summary>
    /// <param name="Primitive">The primitive holding the plane.</param>
    /// <param name="FirstVertex">The plane's first vertex there.</param>
    /// <param name="CornerCount">Its stored corner count.</param>
    /// <param name="Entry">The whole JSON entry (points, u, v, faces, leftOut).</param>
    internal sealed record RepeatedPointEntry(int Primitive, int FirstVertex, int CornerCount, JsonObject Entry);

    /// <summary>
    ///     The repeated-point planes the <c>bmt.xngine.uv-rule</c> row lists, by ordinal (empty when it lists none).
    /// </summary>
    /// <exception cref="InvalidOperationException">The row summarized the list (it exceeded the payload budget).</exception>
    public static Dictionary<int, RepeatedPointEntry> RepeatedPointLayout(ModelDocument document)
    {
        var rule = XnGineModelTestSupport.Payload(document, XnGineModelNativeState.UvRuleKind);
        if (rule["repeatedPointPlaneCorners"] is not JsonArray entries)
        {
            throw new InvalidOperationException("The uv-rule row summarized its repeated-point corner lists.");
        }

        return entries.Select(static entry => entry!.AsObject()).ToDictionary(
            static entry => entry["ordinal"]!.GetValue<int>(),
            static entry => new RepeatedPointEntry(entry["primitive"]!.GetValue<int>(),
                entry["firstVertex"]!.GetValue<int>(), entry["points"]!.AsArray().Count, entry));
    }

    /// <summary>
    ///     The texel size each primitive's portable UVs divide by, as the <c>bmt.xngine.uv-rule</c> row declares it
    ///     (<c>textureSizes</c>, slice 7: a resolved image's own size, a solid color's legacy swatch, else the 64-texel
    ///     fallback), by primitive index, for <see cref="Compare" />.
    /// </summary>
    public static Dictionary<int, (int Width, int Height)> TextureSizes(ModelDocument document)
    {
        var rule = XnGineModelTestSupport.Payload(document, XnGineModelNativeState.UvRuleKind);
        return rule["textureSizes"]!.AsArray().Select(static size => size!.AsObject()).ToDictionary(
            static size => size["primitive"]!.GetValue<int>(),
            static size => (size["width"]!.GetValue<int>(), size["height"]!.GetValue<int>()));
    }

    /// <summary>
    ///     A control's reader planes: the same kept corners (the vertices the triangles reference), but fanned from the
    ///     lowest SOURCE corner (c0 when kept) as the withdrawn draft did, in the reader's orientation (vertex j carries
    ///     source corner j, triangles unreversed).
    /// </summary>
    public static Dictionary<int, ReaderPlane> FanFromCornerZero(Dictionary<int, ReaderPlane> planes)
    {
        var result = new Dictionary<int, ReaderPlane>();
        foreach (var (ordinal, plane) in planes)
        {
            var n = plane.Vertices.Count;
            var kept = plane.Triangles.SelectMany(static t => new[] { t.A, t.B, t.C }).Distinct()
                .Order()
                .ToList();
            var fan = new List<(int, int, int)>();
            for (var i = 1; i + 1 < kept.Count && n > 3; i++)
            {
                fan.Add((kept[0], kept[i], kept[i + 1]));
            }

            result[ordinal] = n > 3 ? plane with { Triangles = fan } : plane;
        }

        return result;
    }

    /// <summary>Compares the reader's planes with the legacy extractor's output (see the type summary).</summary>
    /// <param name="reader">The reader's planes (<see cref="ReaderPlanes" />).</param>
    /// <param name="legacyMesh">The legacy parse (reference UVs, the legacy object id and layout).</param>
    /// <param name="stored">The stored-UV parse of the same bytes, to tell an unfolded corner from a stored one.</param>
    /// <param name="readerUnfolded">Whether the reader applied the unfold (its uv-rule row).</param>
    /// <param name="textureSizes">
    ///     The texel size each primitive's portable UVs divide by, by primitive index (<see cref="TextureSizes" />), or
    ///     null for the 64-texel fallback everywhere (a control's planes, or a read that resolved no texture).
    /// </param>
    public static Result Compare(IReadOnlyDictionary<int, ReaderPlane> reader, XnGineMesh legacyMesh, XnGineMesh stored,
        bool readerUnfolded, IReadOnlyDictionary<int, (int Width, int Height)>? textureSizes = null)
    {
        var legacy = XnGineMeshDecomposer.Decompose(legacyMesh);
        var cursors = new Dictionary<(int, int), int>();
        var mismatches = new List<string>();
        var omitted = new List<int>();
        var uvExcluded = new List<int>();
        int planesCompared = 0, trianglesCompared = 0;
        foreach (var plane in legacyMesh.Planes)
        {
            var n = plane.Points.Count;
            var kept = n < 3 ? 0 : n == 3 ? 3 : XnGineMeshDecomposer.CornerIndices(PurePoints(legacyMesh, plane)).Count;
            if (kept < 3)
            {
                if (reader.ContainsKey(plane.Index))
                {
                    mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                        $"plane {plane.Index}: the legacy drops it (kept {kept}) but the reader draws it"));
                }

                continue;
            }

            var submesh = legacy.SubMeshes.First(s => s.TextureArchive == plane.TextureArchive &&
                                                      s.TextureRecord == plane.TextureRecord);
            var key = (plane.TextureArchive, plane.TextureRecord);
            var first = cursors.GetValueOrDefault(key);
            cursors[key] = first + kept;
            if (!reader.TryGetValue(plane.Index, out var drawn))
            {
                omitted.Add(plane.Index);
                continue;
            }

            var compareUv = readerUnfolded || !UnfoldedByLegacyOnly(plane, stored.Planes[plane.Index]);
            if (!compareUv)
            {
                uvExcluded.Add(plane.Index);
            }

            planesCompared++;
            var size = textureSizes is not null && drawn.Primitive >= 0 &&
                       textureSizes.TryGetValue(drawn.Primitive, out var resolved)
                ? resolved
                : (XnGineModelGeometry.FallbackTextureSize, XnGineModelGeometry.FallbackTextureSize);
            var legacyTriangles = new List<(int, int, int)>();
            for (var i = 1; i + 1 < kept; i++)
            {
                legacyTriangles.Add((0, i, i + 1));
            }

            if (legacyTriangles.Count != drawn.Triangles.Count)
            {
                mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                    $"plane {plane.Index}: legacy {legacyTriangles.Count} triangles, reader {drawn.Triangles.Count}"));
                continue;
            }

            for (var t = 0; t < legacyTriangles.Count; t++)
            {
                trianglesCompared++;
                var (la, lb, lc) = legacyTriangles[t];
                var (ra, rb, rc) = drawn.Triangles[t];
                CompareCorner(submesh.Vertices[first + la], drawn.Vertices[ra], compareUv, size, plane.Index, t, 0,
                    mismatches);
                CompareCorner(submesh.Vertices[first + lb], drawn.Vertices[rb], compareUv, size, plane.Index, t, 1,
                    mismatches);
                CompareCorner(submesh.Vertices[first + lc], drawn.Vertices[rc], compareUv, size, plane.Index, t, 2,
                    mismatches);
            }
        }

        foreach (var ordinal in reader.Keys.Where(k => k >= legacyMesh.Planes.Count))
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture, $"plane {ordinal}: not a plane of the record"));
        }

        return new Result(planesCompared, trianglesCompared, mismatches, omitted, uvExcluded);
    }

    /// <summary>True when the legacy parse's first three corners differ from the stored values (the unfold ran there).</summary>
    public static bool UnfoldedByLegacyOnly(XnGinePlane legacy, XnGinePlane stored)
    {
        for (var q = 0; q < Math.Min(3, legacy.Points.Count); q++)
        {
            if (legacy.Points[q].U != stored.Points[q].U || legacy.Points[q].V != stored.Points[q].V)
            {
                return true;
            }
        }

        return false;
    }

    private static XnGineMeshDecomposer.PurePoint[] PurePoints(XnGineMesh mesh, XnGinePlane plane)
    {
        return plane.Points.Select(p => new XnGineMeshDecomposer.PurePoint(mesh.Points[p.PointIndex], plane.Normal, p.U, p.V))
            .ToArray();
    }

    private static void CompareCorner(XnGineVertex legacy, SceneVertex reader, bool compareUv,
        (int Width, int Height) size, int plane, int triangle, int corner, List<string> mismatches)
    {
        var position = new Vector3(legacy.Position.X * XnGineMesh.PointDivisor, -(legacy.Position.Y * XnGineMesh.PointDivisor),
            -(legacy.Position.Z * XnGineMesh.PointDivisor));
        var normal = new Vector3(legacy.Normal.X, -legacy.Normal.Y, -legacy.Normal.Z);
        var readerNormal = reader.Normal.LengthSquared() > 0 ? Vector3.Normalize(reader.Normal) : reader.Normal;
        var uv = new Vector2(legacy.TexelUv.X * (1f / size.Width), legacy.TexelUv.Y * (1f / size.Height));
        if (position != reader.Position)
        {
            mismatches.Add(Describe(plane, triangle, corner, "position", position, reader.Position));
        }

        if (normal != readerNormal)
        {
            mismatches.Add(Describe(plane, triangle, corner, "normal", normal, readerNormal));
        }

        if (compareUv && uv != reader.TexCoord)
        {
            mismatches.Add(string.Create(CultureInfo.InvariantCulture,
                $"plane {plane} triangle {triangle} corner {corner}: uv legacy {uv} reader {reader.TexCoord}"));
        }
    }

    private static string Describe(int plane, int triangle, int corner, string what, Vector3 legacy, Vector3 reader)
    {
        return string.Create(CultureInfo.InvariantCulture,
            $"plane {plane} triangle {triangle} corner {corner}: {what} legacy {legacy} reader {reader}");
    }
}
