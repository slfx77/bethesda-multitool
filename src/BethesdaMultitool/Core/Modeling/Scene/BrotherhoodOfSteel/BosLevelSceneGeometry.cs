using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     Decodes PS2 world packets and builds their mesh arrays (BoS level plan, slice S4, "World document"): the S2 readers
///     walk the packet (<see cref="BosVifStream" />, <see cref="BosVifBatch" />) and replay each batch's strip
///     (<see cref="BosStripAssembler" />); this class turns the kept triangles into vertices and oriented indices.
/// </summary>
/// <remarks>
///     <para>
///         Decoding uses the row ZERO, so the positions are the stored local values v (quarter units): the element position
///         p enters through the node transform [R | R p / 4] (<see cref="BosLevelSceneUnits.ElementMatrix" />), which is
///         what lets elements sharing a packet share its arrays.
///     </para>
///     <para>
///         Vertices: one per distinct (pool vertex, slot UV) among a batch's kept triangles' corners, in first-use order:
///         position v / 4, the normal (below), color white (no vertex color is stored, spec 6.5: the VU computes it), and
///         the slot's UV (UVs stay with slots, spec 6.4) as u = U / (16 width), v = V / (16 height) of the bound texture
///         (spec 6.5), or U / 16 and V / 16 when no texture is bound.
///     </para>
///     <para>
///         Orientation (<see cref="BosLevelSceneFormat.OrientationRule" />) and normals
///         (<see cref="BosLevelSceneFormat.NormalRepairRule" />, Assumed) follow the stated rules; the arithmetic is exact
///         integer arithmetic on the stored values, so the counts are reproducible (scripts/census_level_scene.py mirrors
///         this order: zero area first, then a zero normal sum, then the sign of g . s).
///     </para>
/// </remarks>
internal static class BosLevelSceneGeometry
{
    /// <summary>Decodes one world packet of an element, or records why it does not decode.</summary>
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
            Batches = assembled
        };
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
        var builder = new MeshBuilder(scaleU, scaleV);
        foreach (var (batch, strip) in packet.Batches)
        {
            builder.AddBatch(batch, strip);
        }

        return builder.Build(textured ? width : 0, textured ? height : 0);
    }

    /// <summary>The integer cross product (b - a) x (c - a) of three stored positions.</summary>
    internal static (long X, long Y, long Z) Cross(BosVifInt3 a, BosVifInt3 b, BosVifInt3 c)
    {
        long ux = b.X - a.X, uy = b.Y - a.Y, uz = b.Z - a.Z;
        long vx = c.X - a.X, vy = c.Y - a.Y, vz = c.Z - a.Z;
        return (uy * vz - uz * vy, uz * vx - ux * vz, ux * vy - uy * vx);
    }

    /// <summary>Accumulates the batches of one packet into vertices, indices and counts.</summary>
    private sealed class MeshBuilder(double scaleU, double scaleV)
    {
        private readonly List<int> _indices = [];
        private readonly List<SceneVertex> _vertices = [];
        private int _agreed;
        private int _cornersWithoutUv;
        private int _fallback;
        private int _flipped;
        private int _perpendicular;
        private int _repaired;
        private int _short;
        private int _zeroArea;
        private int _zeroNormals;
        private int _zeroSum;

        public void AddBatch(BosVifBatch batch, BosStripAssembly strip)
        {
            // Orientation, from the stored integers (see the type remarks).
            var faces = new List<Face>(strip.Triangles.Count);
            foreach (var triangle in strip.Triangles)
            {
                faces.Add(Orient(batch, strip, triangle));
            }

            // Normals of the pool vertices the kept triangles use.
            var normals = new Dictionary<int, Vector3>();
            foreach (var face in faces)
            {
                foreach (var slot in face.Slots)
                {
                    var pool = strip.Slots[slot].PoolIndex;
                    if (!normals.ContainsKey(pool))
                    {
                        normals.Add(pool, StoredOrRepaired(batch, pool, faces, strip));
                    }
                }
            }

            // Vertices, one per distinct (pool vertex, slot UV), and the indices.
            var map = new Dictionary<(int Pool, int U, int V, bool HasUv), int>();
            foreach (var face in faces)
            {
                foreach (var slot in face.Slots)
                {
                    var stored = strip.Slots[slot];
                    var uv = stored.Uv;
                    if (uv is null)
                    {
                        _cornersWithoutUv++;
                    }

                    var key = (stored.PoolIndex, uv?.U ?? 0, uv?.V ?? 0, uv is not null);
                    if (!map.TryGetValue(key, out var index))
                    {
                        index = _vertices.Count;
                        map.Add(key, index);
                        var texCoord = new Vector2((float)(key.Item2 / scaleU), (float)(key.Item3 / scaleV));
                        _vertices.Add(new SceneVertex(BosLevelSceneUnits.MeshPosition(batch.Positions[stored.PoolIndex]),
                            normals[stored.PoolIndex], Vector4.One, texCoord));
                    }

                    _indices.Add(index);
                }
            }
        }

        public BosLevelScenePacketMesh Build(int width, int height)
        {
            return new BosLevelScenePacketMesh
            {
                Vertices = [.. _vertices],
                Indices = [.. _indices],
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
        private Face Orient(BosVifBatch batch, BosStripAssembly strip, BosStripTriangle triangle)
        {
            int[] slots = [triangle.First, triangle.Second, triangle.Third];
            var a = strip.Slots[slots[0]].PoolIndex;
            var b = strip.Slots[slots[1]].PoolIndex;
            var c = strip.Slots[slots[2]].PoolIndex;
            var g = Cross(batch.Positions[a], batch.Positions[b], batch.Positions[c]);
            var na = batch.Normals[a];
            var nb = batch.Normals[b];
            var nc = batch.Normals[c];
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
                    (slots[1], slots[2]) = (slots[2], slots[1]);
                    g = (-g.X, -g.Y, -g.Z);
                }
                else
                {
                    _perpendicular++;
                }
            }

            return new Face(slots, g);
        }

        /// <summary>
        ///     The unit normal of a pool vertex: its stored normal normalized, or, when that is zero or shorter than
        ///     <see cref="BosLevelSceneFormat.ShortNormalLength" />, the repair of
        ///     <see cref="BosLevelSceneFormat.NormalRepairRule" />.
        /// </summary>
        private Vector3 StoredOrRepaired(BosVifBatch batch, int pool, List<Face> faces, BosStripAssembly strip)
        {
            var stored = batch.Normals[pool];
            var squared = (long)stored.X * stored.X + (long)stored.Y * stored.Y + (long)stored.Z * stored.Z;
            const long shortSquared = (long)BosLevelSceneFormat.ShortNormalLength * BosLevelSceneFormat.ShortNormalLength;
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
        private static bool Touches(Face face, BosStripAssembly strip, int pool)
        {
            foreach (var slot in face.Slots)
            {
                if (strip.Slots[slot].PoolIndex == pool)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>One kept triangle as emitted: its three output slots and its geometric normal in that order.</summary>
    /// <param name="Slots">The slots, corners 2 and 3 swapped when the triangle was flipped.</param>
    /// <param name="Normal">The integer geometric normal of the emitted order.</param>
    private sealed record Face(int[] Slots, (long X, long Y, long Z) Normal);
}
