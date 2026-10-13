using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Decodes world element geometry and builds its mesh arrays (BoS level plan, slices S4 and S5, "World document"):
///     on the PS2 the S2 readers walk a packet (<see cref="BosVifStream" />, <see cref="BosVifBatch" />) and replay each
///     batch's strip (<see cref="BosStripAssembler" />); on the Xbox <see cref="BosXboxWorldMesh" /> reads a mesh record's
///     vertices and its one strip. Both feed one builder that turns the kept triangles into vertices and oriented indices.
/// </summary>
/// <remarks>
///     <para>
///         Positions are the stored local values v (quarter units: a PS2 packet decoded with the row ZERO, an Xbox SHORT3):
///         the element position p enters through the node transform [R | R p / 4]
///         (<see cref="BosLevelSceneUnits.ElementMatrix" />), which is what lets elements sharing a packet or a mesh record
///         share its arrays.
///     </para>
///     <para>
///         Vertices: one per distinct (pool vertex, UV) among the kept triangles' corners, in first-use order: position
///         v / 4, the normal (below), color white (no vertex color is stored on either console, spec 6.5 and 7.2; the world
///         vertex lighting is computed per pool vertex, slice S11, and each vertex records its pool ordinal,
///         <see cref="BosLevelScenePacketMesh.VertexSources" />), and the UV. PS2 (spec 6.5): the slot's UV (UVs stay with slots, spec 6.4) as u = U / (16 width), v = V / (16 height) of
///         the bound texture, or U / 16 and V / 16 when no texture is bound. Xbox (spec 7.4): the vertex's NORMSHORT2 UV
///         addresses the power-of-two texture the engine creates, texel x = U / 32767 x pow2(width), so the document's
///         u = U pow2(width) / (32767 width) of the bound texture and likewise v with the height
///         (<see cref="BosLevelSceneFormat.XboxUvRule" />), or U / 32767 and V / 32767 when no texture is bound.
///     </para>
///     <para>
///         Orientation (<see cref="BosLevelSceneFormat.OrientationRule" />) and normals
///         (<see cref="BosLevelSceneFormat.NormalRepairRule" />, Assumed) follow the stated rules on both consoles; the
///         arithmetic is exact integer arithmetic on the stored values, so the counts are reproducible (the S4 and S5
///         census scripts mirror this order: zero area first, then a zero normal sum, then the sign of g . s). Only the
///         short-normal threshold differs, half of each console's normal scale: 64 of 127 on the PS2, 16,384 of 32,767 on
///         the Xbox.
///     </para>
/// </remarks>
internal static class BosLevelSceneGeometry
{
    /// <summary>The squared PS2 short-normal threshold (<see cref="BosLevelSceneFormat.ShortNormalLength" />).</summary>
    private const long Ps2ShortSquared = (long)BosLevelSceneFormat.ShortNormalLength * BosLevelSceneFormat.ShortNormalLength;

    /// <summary>The squared Xbox short-normal threshold (<see cref="BosLevelSceneFormat.XboxShortNormalLength" />).</summary>
    private const long XboxShortSquared =
        (long)BosLevelSceneFormat.XboxShortNormalLength * BosLevelSceneFormat.XboxShortNormalLength;

    /// <summary>
    ///     Decodes one world packet of an element with the draw state each batch runs under (the ALPHA_1 and TEST_1 its
    ///     DIRECT transfers set, <see cref="BosLevelScenePacket.BatchStates" />), or records why it does not decode.
    /// </summary>
    /// <param name="section">The world section.</param>
    /// <param name="packet">The packet's extent (<see cref="BosWorldPayloads.Packets" />).</param>
    /// <returns>The decoded packet; <see cref="BosLevelScenePacket.Problem" /> is set when it does not decode.</returns>
    public static BosLevelScenePacket Decode(ReadOnlySpan<byte> section, BosPs2WorldPacket packet)
    {
        if (!BosWorldFile.Fits(section.Length, packet.Offset, packet.Length))
        {
            return new BosLevelScenePacket
            {
                Offset = packet.Offset,
                Qwords = packet.Qwords,
                Problem = string.Create(CultureInfo.InvariantCulture,
                    $"the {packet.Qwords}-qword packet at {packet.Offset} leaves the section")
            };
        }

        var bytes = section.Slice(packet.Offset, packet.Length);
        if (!BosVifStream.TryRead(bytes, BosVifRow.Zero, out var stream, out var error) ||
            !BosVifBatch.TryRead(stream, BosVifLayout.World, out var batches, out error))
        {
            return new BosLevelScenePacket { Offset = packet.Offset, Qwords = packet.Qwords, Problem = error };
        }

        var assembled = new List<(BosVifBatch Batch, BosStripAssembly Strip)>(batches.Count);
        foreach (var batch in batches)
        {
            assembled.Add((batch, BosStripAssembler.Assemble(batch)));
        }

        return new BosLevelScenePacket
        {
            Offset = packet.Offset,
            Qwords = packet.Qwords,
            Directs = stream.Directs,
            Batches = assembled,
            BatchStates = DrawStates(bytes, stream.Directs, batches)
        };
    }

    /// <summary>
    ///     Per batch, the ALPHA_1 and TEST_1 the packet's DIRECT transfers set before its MSCAL (the last write of each);
    ///     a DIRECT that is not PACKED A+D makes both unknown from there on (none on retail: every one of the 6,547 is).
    /// </summary>
    private static List<BosLevelSceneBatchState> DrawStates(ReadOnlySpan<byte> packet, IReadOnlyList<BosVifDirect> directs,
        IReadOnlyList<BosVifBatch> batches)
    {
        var states = new List<BosLevelSceneBatchState>(batches.Count);
        var next = 0;
        ulong? alpha1 = null;
        ulong? test1 = null;
        foreach (var batch in batches)
        {
            while (next < directs.Count && directs[next].Offset < batch.ProgramOffset)
            {
                var direct = directs[next];
                next++;
                if (!BosGsAddressData.TryRead(packet.Slice(direct.DataOffset, direct.Length), out var writes))
                {
                    alpha1 = null;
                    test1 = null;
                    continue;
                }

                foreach (var write in writes)
                {
                    if (write.Register == BosWorldAlpha.Alpha1Register)
                    {
                        alpha1 = write.Value;
                    }
                    else if (write.Register == BosWorldAlpha.Test1Register)
                    {
                        test1 = write.Value;
                    }
                }
            }

            states.Add(new BosLevelSceneBatchState(alpha1, test1));
        }

        return states;
    }

    /// <summary>Decodes one Xbox mesh record of an element, or records why it does not decode.</summary>
    /// <param name="section">The world section.</param>
    /// <param name="record">The record's extents (<see cref="BosWorldPayloads.MeshRecords" />).</param>
    /// <returns>The decoded record; <see cref="BosLevelSceneMeshRecord.Problem" /> is set when it does not decode.</returns>
    public static BosLevelSceneMeshRecord Decode(ReadOnlySpan<byte> section, BosXboxWorldMeshRecord record)
    {
        return BosXboxWorldMesh.TryRead(section, record, out var mesh, out var error)
            ? new BosLevelSceneMeshRecord { Offset = record.Offset, Record = record, Mesh = mesh }
            : new BosLevelSceneMeshRecord { Offset = record.Offset, Record = record, Problem = error };
    }

    /// <summary>
    ///     Builds the mesh arrays of a decoded packet with its UVs normalized by a texture of
    ///     <paramref name="width" /> x <paramref name="height" /> texels, or in texel units when either is 0.
    /// </summary>
    /// <param name="packet">The decoded packet (no <see cref="BosLevelScenePacket.Problem" />).</param>
    /// <param name="width">The bound texture's width, or 0.</param>
    /// <param name="height">The bound texture's height, or 0.</param>
    /// <returns>The arrays and their counts.</returns>
    public static BosLevelScenePacketMesh BuildMesh(BosLevelScenePacket packet, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(packet);
        var textured = width > 0 && height > 0;
        var scaleU = textured ? 16.0 * width : 16.0;
        var scaleV = textured ? 16.0 * height : 16.0;
        var builder = new MeshBuilder(scaleU, scaleV, Ps2ShortSquared);
        foreach (var (batch, strip) in packet.Batches)
        {
            builder.Add(new Ps2Strip(batch, strip));
        }

        return builder.Build(textured ? width : 0, textured ? height : 0);
    }

    /// <summary>
    ///     Builds the mesh arrays of a decoded Xbox mesh record with its UVs normalized by the real size of a texture of
    ///     <paramref name="width" /> x <paramref name="height" /> texels through the power-of-two texture they address
    ///     (spec 7.4), or as stored over 32,767 when either is 0.
    /// </summary>
    /// <param name="record">The decoded record (no <see cref="BosLevelSceneMeshRecord.Problem" />).</param>
    /// <param name="width">The bound texture's width, or 0.</param>
    /// <param name="height">The bound texture's height, or 0.</param>
    /// <returns>The arrays and their counts.</returns>
    /// <exception cref="ArgumentException">The record does not decode.</exception>
    public static BosLevelScenePacketMesh BuildMesh(BosLevelSceneMeshRecord record, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(record);
        var mesh = record.Mesh ?? throw new ArgumentException("The mesh record does not decode.", nameof(record));
        var textured = width > 0 && height > 0;
        var scaleU = textured ? XboxUvScale(width) : BosXboxWorldMesh.UvScale;
        var scaleV = textured ? XboxUvScale(height) : BosXboxWorldMesh.UvScale;
        var builder = new MeshBuilder(scaleU, scaleV, XboxShortSquared);
        builder.Add(new XboxStrip(mesh));
        return builder.Build(textured ? width : 0, textured ? height : 0);
    }

    /// <summary>The smallest power of two at or above <paramref name="value" /> (the engine's texture size, spec 7.4).</summary>
    /// <param name="value">A texture dimension, 1 or more.</param>
    /// <returns>The power of two.</returns>
    internal static int PowerOfTwo(int value)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
        var power = 1;
        while (power < value)
        {
            power <<= 1;
        }

        return power;
    }

    /// <summary>
    ///     The divisor that turns a stored Xbox UV word into the document's coordinate for a texture dimension of
    ///     <paramref name="size" /> texels: 32,767 x size / pow2(size) (spec 7.4).
    /// </summary>
    /// <param name="size">The texture dimension.</param>
    /// <returns>The divisor.</returns>
    internal static double XboxUvScale(int size)
    {
        return (double)BosXboxWorldMesh.UvScale * size / PowerOfTwo(size);
    }

    /// <summary>The integer cross product (b - a) x (c - a) of three stored positions.</summary>
    internal static (long X, long Y, long Z) Cross(BosVifInt3 a, BosVifInt3 b, BosVifInt3 c)
    {
        long ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
        long vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        return (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx);
    }

    /// <summary>
    ///     The kept triangles of one strip as the builder reads them: each triangle's three corners (a PS2 output slot or
    ///     an Xbox vertex index), the pool vertex each corner holds, the pool vertex's stored position and normal, and the
    ///     corner's UV.
    /// </summary>
    private interface IStripGeometry
    {
        /// <summary>Kept triangles.</summary>
        int TriangleCount { get; }

        /// <summary>The strip's pool vertices (a PS2 batch's n, the Xbox record's vertex count).</summary>
        int PoolCount { get; }

        /// <summary>The corners of kept triangle <paramref name="index" />, in strip order.</summary>
        (int First, int Second, int Third) Triangle(int index);

        /// <summary>The pool vertex a corner holds (its position and normal).</summary>
        int Pool(int corner);

        /// <summary>A pool vertex's stored position.</summary>
        BosVifInt3 Position(int pool);

        /// <summary>A pool vertex's stored normal, raw.</summary>
        BosVifInt3 Normal(int pool);

        /// <summary>A corner's stored UV words, or false when it has none (a PS2 slot no UV reached; 0 on retail).</summary>
        bool TryUv(int corner, out int u, out int v);
    }

    /// <summary>A PS2 batch and its slot replay: corners are output slots, UVs stay with the slots (spec 6.4).</summary>
    private sealed class Ps2Strip(BosVifBatch batch, BosStripAssembly strip) : IStripGeometry
    {
        public int TriangleCount => strip.Triangles.Count;

        public int PoolCount => batch.Positions.Count;

        public (int First, int Second, int Third) Triangle(int index)
        {
            var triangle = strip.Triangles[index];
            return (triangle.First, triangle.Second, triangle.Third);
        }

        public int Pool(int corner)
        {
            return strip.Slots[corner].PoolIndex;
        }

        public BosVifInt3 Position(int pool)
        {
            return batch.Positions[pool];
        }

        public BosVifInt3 Normal(int pool)
        {
            return batch.Normals[pool];
        }

        public bool TryUv(int corner, out int u, out int v)
        {
            if (strip.Slots[corner].Uv is { } uv)
            {
                (u, v) = (uv.U, uv.V);
                return true;
            }

            (u, v) = (0, 0);
            return false;
        }
    }

    /// <summary>An Xbox mesh record's strip: corners are vertex indices, each vertex carrying its own UV (spec 7.2).</summary>
    private sealed class XboxStrip(BosXboxWorldMesh mesh) : IStripGeometry
    {
        public int TriangleCount => mesh.Triangles.Count;

        public int PoolCount => mesh.Vertices.Count;

        public (int First, int Second, int Third) Triangle(int index)
        {
            var triangle = mesh.Triangles[index];
            return (triangle.First, triangle.Second, triangle.Third);
        }

        public int Pool(int corner)
        {
            return corner;
        }

        public BosVifInt3 Position(int pool)
        {
            return mesh.Vertices[pool].Position;
        }

        public BosVifInt3 Normal(int pool)
        {
            return mesh.Vertices[pool].Normal;
        }

        public bool TryUv(int corner, out int u, out int v)
        {
            var vertex = mesh.Vertices[corner];
            (u, v) = (vertex.U, vertex.V);
            return true;
        }
    }

    /// <summary>Accumulates the strips of one packet or mesh record into vertices, indices and counts.</summary>
    private sealed class MeshBuilder(double scaleU, double scaleV, long shortSquared)
    {
        private readonly List<int> _indices = [];
        private readonly List<BosLevelSceneStripRange> _strips = [];
        private readonly List<int> _sources = [];
        private readonly List<SceneVertex> _vertices = [];
        private int _agreed;
        private int _cornersWithoutUv;
        private int _fallback;
        private int _flipped;
        private int _perpendicular;
        private int _poolBase;
        private int _repaired;
        private int _short;
        private int _zeroArea;
        private int _zeroNormals;
        private int _zeroSum;

        public void Add(IStripGeometry strip)
        {
            var firstIndex = _indices.Count;
            var firstVertex = _vertices.Count;

            // Orientation, from the stored integers (see the type remarks).
            var faces = new List<Face>(strip.TriangleCount);
            for (var i = 0; i < strip.TriangleCount; i++)
            {
                faces.Add(Orient(strip, strip.Triangle(i)));
            }

            // Normals of the pool vertices the kept triangles use.
            var normals = new Dictionary<int, Vector3>();
            foreach (var face in faces)
            {
                foreach (var corner in face.Corners)
                {
                    var pool = strip.Pool(corner);
                    if (!normals.ContainsKey(pool))
                    {
                        normals.Add(pool, StoredOrRepaired(strip, pool, faces));
                    }
                }
            }

            // Vertices, one per distinct (pool vertex, UV), and the indices.
            var map = new Dictionary<(int Pool, int U, int V, bool HasUv), int>();
            foreach (var face in faces)
            {
                foreach (var corner in face.Corners)
                {
                    var pool = strip.Pool(corner);
                    var hasUv = strip.TryUv(corner, out var u, out var v);
                    if (!hasUv)
                    {
                        _cornersWithoutUv++;
                    }

                    var key = (pool, u, v, hasUv);
                    if (!map.TryGetValue(key, out var index))
                    {
                        index = _vertices.Count;
                        map.Add(key, index);
                        var texCoord = new Vector2((float)(u / scaleU), (float)(v / scaleV));
                        _vertices.Add(new SceneVertex(BosLevelSceneUnits.MeshPosition(strip.Position(pool)),
                            normals[pool], Vector4.One, texCoord));
                        _sources.Add(_poolBase + pool);
                    }

                    _indices.Add(index);
                }
            }

            _strips.Add(new BosLevelSceneStripRange(firstIndex, _indices.Count - firstIndex, firstVertex,
                _vertices.Count - firstVertex));
            _poolBase += strip.PoolCount;
        }

        public BosLevelScenePacketMesh Build(int width, int height)
        {
            return new BosLevelScenePacketMesh
            {
                Vertices = [.. _vertices],
                VertexSources = [.. _sources],
                Indices = [.. _indices],
                Strips = [.. _strips],
                Width = width,
                Height = height,
                Agreed = _agreed,
                Flipped = _flipped,
                ZeroArea = _zeroArea,
                ZeroNormalSum = _zeroSum,
                Perpendicular = _perpendicular,
                ZeroNormals = _zeroNormals,
                ShortNormals = _short,
                RepairedNormals = _repaired,
                FallbackNormals = _fallback,
                CornersWithoutUv = _cornersWithoutUv
            };
        }

        /// <summary>Orients one kept triangle (see <see cref="BosLevelSceneFormat.OrientationRule" />).</summary>
        private Face Orient(IStripGeometry strip, (int First, int Second, int Third) triangle)
        {
            int[] corners = [triangle.First, triangle.Second, triangle.Third];
            var a = strip.Pool(corners[0]);
            var b = strip.Pool(corners[1]);
            var c = strip.Pool(corners[2]);
            var g = Cross(strip.Position(a), strip.Position(b), strip.Position(c));
            var na = strip.Normal(a);
            var nb = strip.Normal(b);
            var nc = strip.Normal(c);
            long sx = (long)na.X + nb.X + nc.X, sy = (long)na.Y + nb.Y + nc.Y, sz = (long)na.Z + nb.Z + nc.Z;
            if (g.X == 0 && g.Y == 0 && g.Z == 0)
            {
                _zeroArea++;
            }
            else if (sx == 0 && sy == 0 && sz == 0)
            {
                _zeroSum++;
            }
            else
            {
                var dot = g.X * sx + g.Y * sy + g.Z * sz;
                if (dot > 0)
                {
                    _agreed++;
                }
                else if (dot < 0)
                {
                    _flipped++;
                    (corners[1], corners[2]) = (corners[2], corners[1]);
                    g = (-g.X, -g.Y, -g.Z);
                }
                else
                {
                    _perpendicular++;
                }
            }

            return new Face(corners, g);
        }

        /// <summary>
        ///     The unit normal of a pool vertex: its stored normal normalized, or, when that is zero or shorter than the
        ///     console's threshold, the repair of <see cref="BosLevelSceneFormat.NormalRepairRule" />.
        /// </summary>
        private Vector3 StoredOrRepaired(IStripGeometry strip, int pool, List<Face> faces)
        {
            var stored = strip.Normal(pool);
            var squared = (long)stored.X * stored.X + (long)stored.Y * stored.Y + (long)stored.Z * stored.Z;
            if (squared >= shortSquared)
            {
                var length = Math.Sqrt(squared);
                return new Vector3((float)(stored.X / length), (float)(stored.Y / length), (float)(stored.Z / length));
            }

            if (squared == 0)
            {
                _zeroNormals++;
            }
            else
            {
                _short++;
            }

            // The incident faces, the largest (the first on a tie) as the reference every other is turned toward. The
            // products of two integer normals can exceed a long, so they are exact in Int128.
            (long X, long Y, long Z)? reference = null;
            Int128 best = 0;
            var incident = new List<(long X, long Y, long Z)>();
            foreach (var face in faces)
            {
                if (!Touches(face, strip, pool))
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
                _fallback++;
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
                _fallback++;
                return Vector3.UnitZ;
            }

            _repaired++;
            var sum = Math.Sqrt((double)x * x + (double)y * y + (double)z * z);
            return new Vector3((float)(x / sum), (float)(y / sum), (float)(z / sum));
        }

        /// <summary>The exact dot product of two integer normals.</summary>
        private static Int128 Dot((long X, long Y, long Z) a, (long X, long Y, long Z) b)
        {
            return (Int128)a.X * b.X + (Int128)a.Y * b.Y + (Int128)a.Z * b.Z;
        }

        /// <summary>Whether a face has the pool vertex at one of its corners.</summary>
        private static bool Touches(Face face, IStripGeometry strip, int pool)
        {
            foreach (var corner in face.Corners)
            {
                if (strip.Pool(corner) == pool)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>One kept triangle as emitted: its three corners and its geometric normal in that order.</summary>
    /// <param name="Corners">The corners, 2 and 3 swapped when the triangle was flipped.</param>
    /// <param name="Normal">The integer geometric normal of the emitted order.</param>
    private sealed record Face(int[] Corners, (long X, long Y, long Z) Normal);
}
