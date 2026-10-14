using System.Buffers.Binary;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.BrotherhoodOfSteel;

/// <summary>One corner of a kept triangle: a vertex of its group's domain and, on the PS2, the slot's UV words.</summary>
/// <param name="Vertex">The pool vertex (PS2) or vertex-buffer index (Xbox).</param>
/// <param name="U">The PS2 slot's U word (0 on the Xbox, whose UV is per vertex).</param>
/// <param name="V">The PS2 slot's V word.</param>
/// <param name="HasUv">False for a PS2 slot without a UV write (0 on retail); always true on the Xbox.</param>
internal readonly record struct BosMeshCorner(int Vertex, int U, int V, bool HasUv);

/// <summary>A kept triangle in strip order.</summary>
/// <param name="A">First corner.</param>
/// <param name="B">Second corner.</param>
/// <param name="C">Third corner.</param>
/// <param name="IsSeam">Xbox: its first index lies in an earlier segment of a merged draw.</param>
internal readonly record struct BosMeshStripTriangle(BosMeshCorner A, BosMeshCorner B, BosMeshCorner C, bool IsSeam);

/// <summary>The orientation, normal and UV counts of one submesh's primitive.</summary>
internal sealed class BosMeshGeometryCounts
{
    /// <summary>Triangles whose stored normal sum agreed with their strip order.</summary>
    public int Agreed { get; set; }

    /// <summary>Triangles whose stored normal sum opposed their strip order: corners 2 and 3 swapped.</summary>
    public int Flipped { get; set; }

    /// <summary>Zero-area triangles: strip order kept.</summary>
    public int ZeroArea { get; set; }

    /// <summary>Triangles whose three stored normals sum to zero: strip order kept.</summary>
    public int ZeroNormalSum { get; set; }

    /// <summary>Triangles whose geometric normal is perpendicular to the normal sum: strip order kept.</summary>
    public int Perpendicular { get; set; }

    /// <summary>Vertices whose stored normal is zero.</summary>
    public int ZeroNormals { get; set; }

    /// <summary>Vertices whose stored normal is shorter than half its scale.</summary>
    public int ShortNormals { get; set; }

    /// <summary>Zero or short normals recomputed from incident triangles.</summary>
    public int RepairedNormals { get; set; }

    /// <summary>Zero or short normals whose incident triangles all have zero area: +Z.</summary>
    public int FallbackNormals { get; set; }

    /// <summary>Corners without a UV: (0, 0).</summary>
    public int CornersWithoutUv { get; set; }

    /// <summary>Kept Xbox triangles across a segment seam (0 on retail, where every seam triangle is degenerate).</summary>
    public int SeamTriangles { get; set; }

    /// <summary>Adds another primitive's counts.</summary>
    public void Add(BosMeshGeometryCounts other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Agreed += other.Agreed;
        Flipped += other.Flipped;
        ZeroArea += other.ZeroArea;
        ZeroNormalSum += other.ZeroNormalSum;
        Perpendicular += other.Perpendicular;
        ZeroNormals += other.ZeroNormals;
        ShortNormals += other.ShortNormals;
        RepairedNormals += other.RepairedNormals;
        FallbackNormals += other.FallbackNormals;
        CornersWithoutUv += other.CornersWithoutUv;
        SeamTriangles += other.SeamTriangles;
    }
}

/// <summary>One submesh's arrays: the node, mesh and primitive <c>submesh:&lt;k&gt;</c> of a document.</summary>
internal sealed class BosMeshPart
{
    /// <summary>The submesh (PS2 span, Xbox segment) index k.</summary>
    public required int Index { get; init; }

    /// <summary>Whether the u64 at <c>+0x08</c> leaves the submesh visible by default.</summary>
    public required bool VisibleByDefault { get; init; }

    /// <summary>The primitive's vertices.</summary>
    public required SceneVertex[] Vertices { get; init; }

    /// <summary>The primitive's triangle indices, oriented.</summary>
    public required int[] Indices { get; init; }

    /// <summary>The counts the diagnostics and native rows report.</summary>
    public required BosMeshGeometryCounts Counts { get; init; }

    /// <summary>Kept triangles.</summary>
    public int Triangles => Indices.Length / 3;

    /// <summary>The primitive's normal provenance: authored, or derived when any normal was repaired.</summary>
    public SceneNormalProvenance NormalProvenance => Counts.RepairedNormals + Counts.FallbackNormals == 0
        ? new SceneNormalProvenance(SceneNormalProvenanceKind.Authored)
        : new SceneNormalProvenance(SceneNormalProvenanceKind.DerivedSmooth, BosMeshModelFormat.NormalRepairRuleId);
}

/// <summary>
///     Builds the submesh arrays of both object mesh readers (BoS level plan, slice S8): the kept triangles of a PS2
///     submesh's batches (<see cref="BosStripAssembler" />) or of an Xbox segment's draws (<see cref="BosXboxMesh" />),
///     oriented by <see cref="BosMeshModelFormat.OrientationRule" /> and given normals by
///     <see cref="BosMeshModelFormat.NormalRepairRule" />, in exact integer arithmetic on the stored values. With a
///     <see cref="BosMeshPose" /> (slice S9c, the level scene's posed actors) every emitted vertex of a default-visible
///     part is then skinned; the orientation, the repairs and the vertex sharing stay the stored values' (one decode path).
/// </summary>
internal static class BosMeshModelGeometry
{
    /// <summary>The PS2 normal scale (V3-8 over 127, spec 6.5).</summary>
    public const int Ps2NormalScale = 127;

    /// <summary>The Xbox normal scale (NORMSHORT3 over 32767, spec 7.2).</summary>
    public const int XboxNormalScale = 32767;

    /// <summary>
    ///     The parts of a PS2 mesh, one per submesh: one vertex per distinct (pool vertex, slot UV) of a batch's kept
    ///     corners; UVs U / (16 width), V / (16 height), or texel units U / 16 and V / 16 when no texture size is given.
    /// </summary>
    /// <param name="mesh">The parsed mesh.</param>
    /// <param name="width">The bound texture's width, or 0.</param>
    /// <param name="height">The bound texture's height, or 0.</param>
    /// <param name="pose">The skinning of the default-visible submeshes, or null for the stored (bind) pose.</param>
    /// <returns>The parts in submesh order.</returns>
    public static List<BosMeshPart> BuildPs2(BosPs2Mesh mesh, int width, int height, BosMeshPose? pose = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var textured = width > 0 && height > 0;
        var scaleU = textured ? 16.0 * width : 16.0;
        var scaleV = textured ? 16.0 * height : 16.0;
        var parts = new List<BosMeshPart>(mesh.SubmeshCount);
        foreach (var submesh in mesh.Submeshes)
        {
            var part = new PartBuilder(Ps2NormalScale);
            var posed = pose is not null && mesh.IsVisibleByDefault(submesh.Index);
            for (var j = 0; j < submesh.Batches.Count; j++)
            {
                var batch = submesh.Batches[j];
                var slots = batch.Strip.Slots;
                var triangles = new List<BosMeshStripTriangle>(batch.Strip.Triangles.Count);
                foreach (var triangle in batch.Strip.Triangles)
                {
                    triangles.Add(new BosMeshStripTriangle(Corner(slots[triangle.First]), Corner(slots[triangle.Second]),
                        Corner(slots[triangle.Third]), false));
                }

                var (index, group) = (submesh.Index, j);
                Func<int, SceneVertex, SceneVertex>? skin =
                    posed ? (vertex, stored) => pose!.Ps2(index, group, vertex, stored) : null;
                part.AddGroup(triangles, batch.Batch.Positions, batch.Batch.Normals,
                    corner => new Vector2((float)(corner.U / scaleU), (float)(corner.V / scaleV)), skin);
            }

            parts.Add(part.Build(submesh.Index, mesh.IsVisibleByDefault(submesh.Index)));
        }

        return parts;
    }

    /// <summary>
    ///     The parts of an Xbox mesh, one per segment: a default-visible segment takes the triangles of the default draws
    ///     its last index lies in; a default-hidden one is drawn as its own strip in both batches. One vertex per vertex
    ///     buffer entry a part's triangles use.
    /// </summary>
    /// <param name="mesh">The parsed mesh.</param>
    /// <param name="section">The section bytes, for the stored integer positions and normals.</param>
    /// <param name="pose">The skinning of the default draws, or null for the stored (bind) pose.</param>
    /// <returns>The parts in segment order.</returns>
    public static List<BosMeshPart> BuildXbox(BosXboxMesh mesh, ReadOnlySpan<byte> section, BosMeshPose? pose = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        var positions = new BosVifInt3[mesh.Vertices.Count];
        var normals = new BosVifInt3[mesh.Vertices.Count];
        for (var i = 0; i < positions.Length; i++)
        {
            var at = section[(mesh.VertexBufferOffset + 4 + i * mesh.Stride)..];
            positions[i] = new BosVifInt3(BinaryPrimitives.ReadInt16LittleEndian(at),
                BinaryPrimitives.ReadInt16LittleEndian(at[2..]), BinaryPrimitives.ReadInt16LittleEndian(at[4..]));
            normals[i] = new BosVifInt3(BinaryPrimitives.ReadInt16LittleEndian(at[6..]),
                BinaryPrimitives.ReadInt16LittleEndian(at[8..]), BinaryPrimitives.ReadInt16LittleEndian(at[10..]));
        }

        var byDefault = new List<BosXboxMeshTriangle>[mesh.SegmentCount];
        for (var k = 0; k < byDefault.Length; k++)
        {
            byDefault[k] = [];
        }

        foreach (var draw in mesh.DefaultDraws)
        {
            foreach (var triangle in mesh.GetTriangles(draw))
            {
                byDefault[triangle.Segment].Add(triangle);
            }
        }

        var parts = new List<BosMeshPart>(mesh.SegmentCount);
        for (var k = 0; k < mesh.SegmentCount; k++)
        {
            var visible = mesh.IsVisibleByDefault(k);
            var own = visible ? byDefault[k] : Alone(mesh, k);
            var triangles = new List<BosMeshStripTriangle>(own.Count);
            foreach (var triangle in own)
            {
                triangles.Add(new BosMeshStripTriangle(new BosMeshCorner(triangle.A, 0, 0, true),
                    new BosMeshCorner(triangle.B, 0, 0, true), new BosMeshCorner(triangle.C, 0, 0, true),
                    triangle.IsSeam));
            }

            var part = new PartBuilder(XboxNormalScale);
            Func<int, SceneVertex, SceneVertex>? skin = pose is not null && visible ? pose.Xbox : null;
            part.AddGroup(triangles, positions, normals, corner => mesh.Vertices[corner.Vertex].TexCoord, skin);
            parts.Add(part.Build(k, visible));
        }

        return parts;
    }

    /// <summary>A mesh position: the stored integers / 16 (spec 15.4), exact in float32.</summary>
    public static Vector3 Position(BosVifInt3 stored)
    {
        return new Vector3(stored.X * BosMeshModelFormat.StoredUnit, stored.Y * BosMeshModelFormat.StoredUnit,
            stored.Z * BosMeshModelFormat.StoredUnit);
    }

    /// <summary>The integer cross product (b - a) x (c - a) of three stored positions.</summary>
    internal static (long X, long Y, long Z) Cross(BosVifInt3 a, BosVifInt3 b, BosVifInt3 c)
    {
        long ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
        long vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        return (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx);
    }

    /// <summary>The triangles segment k makes drawn alone (every other segment hidden), in both batches.</summary>
    private static List<BosXboxMeshTriangle> Alone(BosXboxMesh mesh, int segment)
    {
        var triangles = new List<BosXboxMeshTriangle>();
        foreach (var draw in mesh.GetDraws(~(1UL << segment)))
        {
            triangles.AddRange(mesh.GetTriangles(draw));
        }

        return triangles;
    }

    private static BosMeshCorner Corner(BosStripSlot slot)
    {
        return slot.Uv is { } uv
            ? new BosMeshCorner(slot.PoolIndex, uv.U, uv.V, true)
            : new BosMeshCorner(slot.PoolIndex, 0, 0, false);
    }

    /// <summary>Accumulates one part's vertices, indices and counts over its groups.</summary>
    private sealed class PartBuilder(int normalScale)
    {
        private readonly BosMeshGeometryCounts _counts = new();
        private readonly List<int> _indices = [];
        private readonly List<SceneVertex> _vertices = [];

        /// <summary>
        ///     Adds one group of triangles sharing a vertex domain (a PS2 batch, an Xbox part): oriented, given normals,
        ///     and one vertex per distinct (vertex, UV words) of its corners, each emitted vertex passed through
        ///     <paramref name="pose" /> (the corner's vertex index and its stored-pose vertex) when one is given.
        /// </summary>
        public void AddGroup(List<BosMeshStripTriangle> triangles, IReadOnlyList<BosVifInt3> positions,
            IReadOnlyList<BosVifInt3> normals, Func<BosMeshCorner, Vector2> uv,
            Func<int, SceneVertex, SceneVertex>? pose = null)
        {
            var faces = new List<Face>(triangles.Count);
            foreach (var triangle in triangles)
            {
                _counts.SeamTriangles += triangle.IsSeam ? 1 : 0;
                faces.Add(Orient(triangle, positions, normals));
            }

            var unit = new Dictionary<int, Vector3>();
            foreach (var face in faces)
            {
                foreach (var corner in face.Corners)
                {
                    if (!unit.ContainsKey(corner.Vertex))
                    {
                        unit.Add(corner.Vertex, StoredOrRepaired(corner.Vertex, normals[corner.Vertex], faces));
                    }
                }
            }

            var map = new Dictionary<BosMeshCorner, int>();
            foreach (var face in faces)
            {
                foreach (var corner in face.Corners)
                {
                    if (!corner.HasUv)
                    {
                        _counts.CornersWithoutUv++;
                    }

                    if (!map.TryGetValue(corner, out var index))
                    {
                        index = _vertices.Count;
                        map.Add(corner, index);
                        var vertex = new SceneVertex(Position(positions[corner.Vertex]), unit[corner.Vertex],
                            Vector4.One, uv(corner));
                        _vertices.Add(pose is null ? vertex : pose(corner.Vertex, vertex));
                    }

                    _indices.Add(index);
                }
            }
        }

        public BosMeshPart Build(int index, bool visibleByDefault)
        {
            return new BosMeshPart
            {
                Index = index,
                VisibleByDefault = visibleByDefault,
                Vertices = [.. _vertices],
                Indices = [.. _indices],
                Counts = _counts
            };
        }

        /// <summary>Orients one triangle (see <see cref="BosMeshModelFormat.OrientationRule" />).</summary>
        private Face Orient(BosMeshStripTriangle triangle, IReadOnlyList<BosVifInt3> positions,
            IReadOnlyList<BosVifInt3> normals)
        {
            BosMeshCorner[] corners = [triangle.A, triangle.B, triangle.C];
            var g = Cross(positions[triangle.A.Vertex], positions[triangle.B.Vertex], positions[triangle.C.Vertex]);
            var na = normals[triangle.A.Vertex];
            var nb = normals[triangle.B.Vertex];
            var nc = normals[triangle.C.Vertex];
            long sx = (long)na.X + nb.X + nc.X, sy = (long)na.Y + nb.Y + nc.Y, sz = (long)na.Z + nb.Z + nc.Z;
            if (g.X == 0 && g.Y == 0 && g.Z == 0)
            {
                _counts.ZeroArea++;
            }
            else if (sx == 0 && sy == 0 && sz == 0)
            {
                _counts.ZeroNormalSum++;
            }
            else
            {
                var dot = (Int128)g.X * sx + (Int128)g.Y * sy + (Int128)g.Z * sz;
                if (dot > 0)
                {
                    _counts.Agreed++;
                }
                else if (dot < 0)
                {
                    _counts.Flipped++;
                    (corners[1], corners[2]) = (corners[2], corners[1]);
                    g = (-g.X, -g.Y, -g.Z);
                }
                else
                {
                    _counts.Perpendicular++;
                }
            }

            return new Face(corners, g);
        }

        /// <summary>
        ///     A vertex's unit normal: its stored normal normalized, or, when that is zero or shorter than half the scale,
        ///     the repair of <see cref="BosMeshModelFormat.NormalRepairRule" />.
        /// </summary>
        private Vector3 StoredOrRepaired(int vertex, BosVifInt3 stored, List<Face> faces)
        {
            var squared = (long)stored.X * stored.X + (long)stored.Y * stored.Y + (long)stored.Z * stored.Z;
            var half = (long)normalScale / 2;
            if (squared >= half * half)
            {
                var length = Math.Sqrt(squared);
                return new Vector3((float)(stored.X / length), (float)(stored.Y / length), (float)(stored.Z / length));
            }

            if (squared == 0)
            {
                _counts.ZeroNormals++;
            }
            else
            {
                _counts.ShortNormals++;
            }

            (long X, long Y, long Z)? reference = null;
            Int128 best = 0;
            var incident = new List<(long X, long Y, long Z)>();
            foreach (var face in faces)
            {
                if (!Array.Exists(face.Corners, corner => corner.Vertex == vertex))
                {
                    continue;
                }

                incident.Add(face.Normal);
                var area = Dot(face.Normal, face.Normal);
                if (area > best)
                {
                    best = area;
                    reference = face.Normal;
                }
            }

            if (reference is not { } r)
            {
                _counts.FallbackNormals++;
                return Vector3.UnitZ;
            }

            long x = 0, y = 0, z = 0;
            foreach (var normal in incident)
            {
                var sign = Dot(normal, r) >= 0 ? 1 : -1;
                x += sign * normal.X;
                y += sign * normal.Y;
                z += sign * normal.Z;
            }

            if (x == 0 && y == 0 && z == 0)
            {
                _counts.FallbackNormals++;
                return Vector3.UnitZ;
            }

            _counts.RepairedNormals++;
            var sum = Math.Sqrt((double)x * x + (double)y * y + (double)z * z);
            return new Vector3((float)(x / sum), (float)(y / sum), (float)(z / sum));
        }

        private static Int128 Dot((long X, long Y, long Z) a, (long X, long Y, long Z) b)
        {
            return (Int128)a.X * b.X + (Int128)a.Y * b.Y + (Int128)a.Z * b.Z;
        }
    }

    /// <summary>One emitted triangle: its corners (2 and 3 swapped when flipped) and its integer geometric normal.</summary>
    private sealed record Face(BosMeshCorner[] Corners, (long X, long Y, long Z) Normal);
}
