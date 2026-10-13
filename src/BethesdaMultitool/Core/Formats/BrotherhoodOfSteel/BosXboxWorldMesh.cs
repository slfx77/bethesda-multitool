using System.Buffers.Binary;
using System.Globalization;

namespace BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;

/// <summary>
///     One 16-byte Xbox world vertex as stored (docs/formats/bos-level-worlds.md section 7.2): a SHORT3 position in
///     quarter world units (placed by rule 5.1), a NORMSHORT3 normal (each component divided by
///     <see cref="BosXboxWorldMesh.NormalScale" />) and a NORMSHORT2 UV (0 to <see cref="BosXboxWorldMesh.UvScale" />,
///     addressing the power-of-two texture the engine creates, spec 7.4). The integer triples use the same
///     <see cref="BosVifInt3" /> the PS2 readers return, so both consoles feed one placement rule and one mesh builder.
/// </summary>
/// <param name="Position">The stored position (quarter units).</param>
/// <param name="Normal">The stored normal (NORMSHORT3, raw).</param>
/// <param name="U">The stored u (NORMSHORT2, raw).</param>
/// <param name="V">The stored v (NORMSHORT2, raw).</param>
internal readonly record struct BosXboxWorldVertex(BosVifInt3 Position, BosVifInt3 Normal, int U, int V);

/// <summary>
///     A kept triangle of an Xbox world strip: the vertex indices at strip positions i - 2, i - 1 and i, in strip order
///     (winding carries no facing, spec 8).
/// </summary>
/// <param name="First">The index at strip position i - 2.</param>
/// <param name="Second">The index at strip position i - 1.</param>
/// <param name="Third">The index at strip position i.</param>
internal readonly record struct BosXboxStripTriangle(int First, int Second, int Third);

/// <summary>
///     The geometry of one Xbox world mesh record, decoded (docs/formats/bos-level-worlds.md section 7; BoS level plan,
///     slice S5, "BosXboxWorldMesh: mesh record and 16-byte vertex block"): the record's vertices
///     (<see cref="BosXboxWorldVertex" />), its u16 index buffer, and the triangles of the one NV2A triangle strip the
///     engine draws over the whole index count [C Xbox 0x0008BB80].
/// </summary>
/// <remarks>
///     <para>
///         Layout (spec 7.1 and 7.2; the record's extents are <see cref="BosXboxWorldMeshRecord" />, read and validated by
///         <see cref="BosWorldPayloads" />): the vertex block is a u32 byte length (16 x the vertex count) and then the
///         vertices, each 16 bytes: s16 x, y, z; s16 normal x, y, z; s16 u, v. The index buffer is index-count u16 values.
///         Strip (spec 7.3): triangle i (i >= 2) is indices (i - 2, i - 1, i); a triangle repeating an index is a stitch
///         and is dropped (<see cref="StitchTriangles" />). The vertex count is positive on disk; the loader negates it once
///         loaded [C Xbox 0x000886A0], so a record read after loading would carry the negative value.
///     </para>
///     <para>
///         ⚑ Measured on the Xbox disc (TestOutput/bos-s5-20261012/scripts/census_xbox_mesh.py, 2026-10-12): 6,392 distinct
///         records over 53 worlds, every one on a 128-byte boundary; the vertex block's stored length is 16 x the count on
///         6,392 of 6,392 (⛔ rival vertex strides 12, 20, 24 and 32 bytes: 0; the record's +4 and +12 read swapped: 1; the
///         loader's negated count read as stored: 0); the largest index is the vertex count minus 1 on 6,392 (⛔ swapped
///         fields: 1; the buffer read as u32: 0 below the count); 4,129,187 strip triangles of which 1,911,267 are stitches,
///         leaving 2,217,920 real triangles (spec 7.3); the index count is a multiple of 3 on only 2,387 records, so the
///         buffer is not a triangle list; no record keeps no triangle (the smallest holds 4 indices and 2 triangles); no
///         0xFFFF restart index occurs. Normals: within 1% of unit length on 2,324,080 of 2,329,616 vertices, zero on 5,463,
///         73 others (raw lengths 118 to 27,940). UVs 0 to 32,733.
///     </para>
///     <para>
///         Hostile input: a vertex block or index buffer outside the section, a stored length that is not 16 x the count,
///         and an index at or past the vertex count are refused with a reason, never read out of bounds.
///     </para>
/// </remarks>
internal sealed class BosXboxWorldMesh
{
    /// <summary>The NORMSHORT scale: a stored normal component divided by this is its value.</summary>
    public const int NormalScale = 32767;

    /// <summary>The NORMSHORT2 scale of a UV: u / 32767 addresses the power-of-two texture (spec 7.4).</summary>
    public const int UvScale = 32767;

    private BosXboxWorldMesh(BosXboxWorldMeshRecord record, BosXboxWorldVertex[] vertices, ushort[] indices,
        BosXboxStripTriangle[] triangles, int stitches)
    {
        Record = record;
        Vertices = vertices;
        Indices = indices;
        Triangles = triangles;
        StitchTriangles = stitches;
    }

    /// <summary>The record's extents.</summary>
    public BosXboxWorldMeshRecord Record { get; }

    /// <summary>The record's vertices, in storage order.</summary>
    public IReadOnlyList<BosXboxWorldVertex> Vertices { get; }

    /// <summary>The record's index buffer, in storage order.</summary>
    public IReadOnlyList<ushort> Indices { get; }

    /// <summary>The kept strip triangles (three different indices), in strip order.</summary>
    public IReadOnlyList<BosXboxStripTriangle> Triangles { get; }

    /// <summary>Strip triangles drawn over the whole index count: <c>max(0, indices - 2)</c>.</summary>
    public int DrawnTriangles => Math.Max(0, Indices.Count - 2);

    /// <summary>Strip triangles that repeat an index (stitches), dropped from <see cref="Triangles" />.</summary>
    public int StitchTriangles { get; }

    /// <summary>Decodes one record of a world section (see the type remarks), reporting why rather than throwing.</summary>
    /// <param name="section">The world section the record's offsets are relative to.</param>
    /// <param name="record">The record's extents (<see cref="BosWorldPayloads.MeshRecords" />).</param>
    /// <param name="mesh">The decoded mesh.</param>
    /// <param name="error">Why it does not decode.</param>
    /// <returns>True when it decodes.</returns>
    public static bool TryRead(ReadOnlySpan<byte> section, BosXboxWorldMeshRecord record, out BosXboxWorldMesh mesh,
        out string error)
    {
        mesh = null!;
        var culture = CultureInfo.InvariantCulture;
        var count = record.VertexCount;
        var vertexBytes = (long)BosWorldPayloads.XboxVertexLength * count;
        if (count < 1 || !BosWorldFile.Fits(section.Length, record.VertexBlockOffset, 4L + vertexBytes))
        {
            error = string.Create(culture,
                $"the {count}-vertex block at {record.VertexBlockOffset} is empty or leaves the {section.Length}-byte section");
            return false;
        }

        var stored = BinaryPrimitives.ReadUInt32LittleEndian(section[record.VertexBlockOffset..]);
        if (stored != vertexBytes)
        {
            error = string.Create(culture,
                $"the vertex block at {record.VertexBlockOffset} stores {stored} bytes, not 16 x {count}");
            return false;
        }

        if (record.IndexCount < 0 ||
            !BosWorldFile.Fits(section.Length, record.IndexBufferOffset, 2L * record.IndexCount))
        {
            error = string.Create(culture,
                $"the {record.IndexCount}-index buffer at {record.IndexBufferOffset} leaves the {section.Length}-byte section");
            return false;
        }

        var vertices = new BosXboxWorldVertex[count];
        for (var i = 0; i < count; i++)
        {
            var at = section[(record.VertexBlockOffset + 4 + BosWorldPayloads.XboxVertexLength * i)..];
            vertices[i] = new BosXboxWorldVertex(
                new BosVifInt3(S16(at, 0), S16(at, 2), S16(at, 4)),
                new BosVifInt3(S16(at, 6), S16(at, 8), S16(at, 10)),
                S16(at, 12), S16(at, 14));
        }

        var indices = new ushort[record.IndexCount];
        for (var i = 0; i < indices.Length; i++)
        {
            indices[i] = BinaryPrimitives.ReadUInt16LittleEndian(section[(record.IndexBufferOffset + 2 * i)..]);
            if (indices[i] >= count)
            {
                error = string.Create(culture,
                    $"index {i} of the buffer at {record.IndexBufferOffset} is {indices[i]}, past the {count} vertices");
                return false;
            }
        }

        var triangles = new List<BosXboxStripTriangle>(Math.Max(0, indices.Length - 2));
        var stitches = 0;
        for (var i = 2; i < indices.Length; i++)
        {
            var a = indices[i - 2];
            var b = indices[i - 1];
            var c = indices[i];
            if (a == b || b == c || a == c)
            {
                stitches++;
                continue;
            }

            triangles.Add(new BosXboxStripTriangle(a, b, c));
        }

        mesh = new BosXboxWorldMesh(record, vertices, indices, [.. triangles], stitches);
        error = string.Empty;
        return true;
    }

    private static int S16(ReadOnlySpan<byte> bytes, int offset)
    {
        return BinaryPrimitives.ReadInt16LittleEndian(bytes[offset..]);
    }
}
