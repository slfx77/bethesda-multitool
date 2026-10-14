using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Core.Formats.RenderWare;

/// <summary>
///     Reads a RenderWare 3.7 world (<c>0x000B</c>, a "BSP") strictly: the 64-byte header, the material list, the plane
///     and atomic sector tree, and each atomic sector's plain vertex arrays, triangles and BINMESH, with the strips checked
///     against the triangle list. Written for the Oblivion PSP zone worlds from the public RenderWare layout and the two
///     census reports of 2026-10-13 (<c>TestOutput/oblivion-psp-world-census-20261013/REPORT.txt</c> section 4, confirmed
///     by <c>TestOutput/oblivion-psp-world-census-verify-20261013/REPORT.md</c>); it reads no other game's worlds yet.
/// </summary>
/// <remarks>
///     <para>
///         <b>Layout</b> (little-endian, library <c>0x1C020065</c> on retail, not required here). WORLD children:
///         STRUCT, MATLIST, one root sector (plane <c>0x000A</c> or atomic <c>0x0009</c>), and an optional EXTENSION.
///         The STRUCT is 64 bytes: <c>i32 rootIsWorldSector, V3d invWorldOrigin, i32 numTriangles, i32 numVertices,
///         i32 numPlaneSectors, i32 numWorldSectors, i32 colSectorSize, u32 flags, V3d bboxSup, V3d bboxInf</c>. The
///         MATLIST is a STRUCT (<c>i32 n</c>, then n i32 reuse indices, -1 for a new material) and one MATERIAL per -1;
///         a MATERIAL is a 28-byte STRUCT (<c>u32 flags, RGBA, i32 unused, i32 isTextured, f32 ambient, specular,
///         diffuse</c>), a TEXTURE exactly when isTextured is nonzero (a 4-byte STRUCT filter word, a STRING name, a STRING
///         mask, an EXTENSION), then an EXTENSION. A plane sector is a 24-byte STRUCT (<c>i32 type 0/4/8, f32 value,
///         i32 leftIsWorldSector, i32 rightIsWorldSector, f32 leftValue, f32 rightValue</c>) and its left and right
///         children, whose chunk types must match the two flags. An atomic sector is a STRUCT and an EXTENSION; the STRUCT is
///     </para>
///     <code>
///     i32 matListWindowBase, i32 numTriangles, i32 numVertices, V3d inf, V3d sup, i32 (stale), i32 (unused)
///     V3d positions[numVertices]
///     if flags 0x10: i8 x, y, z, pad  normals[numVertices]   (divided by 127)
///     if flags 0x08: RGBA8 prelit[numVertices]
///     per texture-coordinate set: f32 u, v [numVertices]
///     u16 a, b, c, material [numTriangles]                     (material + matListWindowBase indexes the world's list)
///     </code>
///     <para>
///         and must tile its STRUCT exactly (7,261 of 7,261 retail sectors; a stride 4 bytes off tiles none that holds a
///         vertex). Every index must lie inside its sector and every material inside the list, and the header's four counts
///         must equal the tree's.
///     </para>
///     <para>
///         <b>BINMESH self-check.</b> Each sector's BINMESH (<c>0x050E</c>, <see cref="RwBinMesh" />, u32 indices) must
///         reproduce its triangle list as oriented triangles with their materials: a strip triangle i is
///         <c>(s[i], s[i+1], s[i+2])</c> for even i and <c>(s[i+1], s[i], s[i+2])</c> for odd i, skipping one with a
///         repeated index (and list triangles with a repeated index are left out of the comparison: 39 retail ones have no
///         strip counterpart). Exact on 4,591 of 4,591 nonempty retail sectors (6,258,873 triangles); reversed winding
///         agrees on 0.45% of triangles and strips read as lists on 21%, so a world that fails the check is refused rather
///         than drawn from a list nothing corroborates. A sector with no BINMESH, or a BINMESH that does not tile, is refused
///         too.
///     </para>
///     <para>
///         <b>Refused with a reason:</b> a native-data world (header flag <c>0x01000000</c>) or a sector extension holding
///         the native-data plugin <c>0x0510</c>, whose geometry is platform data this reader does not decode (no retail
///         world has either). Unknown extension chunks are kept as types and otherwise ignored.
///     </para>
/// </remarks>
internal static class RwWorldReader
{
    /// <summary>The native-data plugin chunk a native world's sectors carry.</summary>
    public const uint NativeDataPlugin = 0x0510;

    /// <summary>Bytes of the world STRUCT.</summary>
    public const int WorldStructLength = 64;

    /// <summary>Bytes of a material STRUCT.</summary>
    public const int MaterialStructLength = 28;

    /// <summary>Bytes of a plane-sector STRUCT.</summary>
    public const int PlaneStructLength = 24;

    /// <summary>Bytes of an atomic sector STRUCT before its arrays.</summary>
    public const int SectorHeaderLength = 44;

    /// <summary>The deepest sector tree accepted, so a malformed tree cannot exhaust memory.</summary>
    public const int MaximumDepth = 256;

    /// <summary>Reads one world (see the type remarks).</summary>
    /// <param name="data">Exactly one world root chunk (header and payload).</param>
    /// <param name="error">Why the world does not read, or null.</param>
    /// <param name="cancellationToken">Observed between sectors.</param>
    /// <returns>The world, or null.</returns>
    public static RwWorld? TryRead(ReadOnlySpan<byte> data, out string? error,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var world = Read(data, cancellationToken);
            error = null;
            return world;
        }
        catch (InvalidDataException failure)
        {
            error = failure.Message;
            return null;
        }
    }

    private static RwWorld Read(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        Require(RwChunk.TryRead(data, 0, data.Length, out var root) && root.Type == RwChunk.World &&
                root.End == data.Length, "Expected exactly one world (0x000B) chunk.");
        var children = Children(data, root, "world");
        Require(children.Count is 3 or 4 && children[0].Type == RwChunk.Struct &&
                children[1].Type == RwChunk.MaterialList &&
                children[2].Type is RwChunk.PlaneSection or RwChunk.AtomicSection &&
                (children.Count == 3 || children[3].Type == RwChunk.Extension),
            "The world's children are not STRUCT, MATLIST, a root sector and an optional EXTENSION.");
        Require(children[0].Size == WorldStructLength, "The world STRUCT is not 64 bytes.");
        var header = data.Slice(children[0].PayloadOffset, WorldStructLength);
        var rootIsSector = BinaryPrimitives.ReadInt32LittleEndian(header) != 0;
        var triangles = BinaryPrimitives.ReadInt32LittleEndian(header[16..]);
        var vertices = BinaryPrimitives.ReadInt32LittleEndian(header[20..]);
        var planes = BinaryPrimitives.ReadInt32LittleEndian(header[24..]);
        var sectors = BinaryPrimitives.ReadInt32LittleEndian(header[28..]);
        var flags = BinaryPrimitives.ReadUInt32LittleEndian(header[36..]);
        var sup = Vector(header[40..]);
        var inf = Vector(header[52..]);
        Require((flags & RwWorldFlags.Native) == 0,
            "The world is native-data (flag 0x01000000): its geometry is platform data this reader does not decode.");
        Require(rootIsSector == (children[2].Type == RwChunk.AtomicSection),
            "The world's root-is-sector flag does not match its root chunk.");

        var materials = ReadMaterials(data, children[1]);
        var tree = ReadSectors(data, children[2], flags, materials.Count, cancellationToken);
        Require(tree.Planes == planes && tree.Sectors.Count == sectors &&
                tree.Sectors.Sum(static sector => (long)sector.Triangles.Length) == triangles &&
                tree.Sectors.Sum(static sector => (long)sector.Positions.Length) == vertices,
            string.Create(CultureInfo.InvariantCulture,
                $"The world header counts ({planes} planes, {sectors} sectors, {triangles} triangles, {vertices} vertices) do not equal its tree's."));
        uint[] extension = children.Count == 4 ? Types(data, children[3]) : [];
        return new RwWorld(flags, rootIsSector, inf, sup, tree.Planes, materials, tree.Sectors, extension);
    }

    private static List<RwWorldMaterial> ReadMaterials(ReadOnlySpan<byte> data, RwChunkHeader list)
    {
        var children = Children(data, list, "material list");
        Require(children.Count >= 1 && children[0].Type == RwChunk.Struct && children[0].Size >= sizeof(int),
            "The material list has no STRUCT.");
        var body = data.Slice(children[0].PayloadOffset, children[0].Size);
        var count = BinaryPrimitives.ReadInt32LittleEndian(body);
        Require(count >= 0 && (long)count * sizeof(int) + sizeof(int) == body.Length,
            "The material list STRUCT is not a count and that many indices.");
        var materials = new List<RwWorldMaterial>(count);
        var next = 1;
        for (var index = 0; index < count; index++)
        {
            var reuse = BinaryPrimitives.ReadInt32LittleEndian(body[(sizeof(int) * (index + 1))..]);
            if (reuse >= 0)
            {
                Require(reuse < index, "A material list reuse index does not name an earlier material.");
                materials.Add(materials[reuse]);
                continue;
            }

            Require(reuse == -1 && next < children.Count && children[next].Type == RwChunk.Material,
                "The material list holds fewer MATERIAL chunks than its new entries.");
            materials.Add(ReadMaterial(data, children[next]));
            next++;
        }

        Require(next == children.Count, "The material list holds more chunks than its new entries.");
        return materials;
    }

    private static RwWorldMaterial ReadMaterial(ReadOnlySpan<byte> data, RwChunkHeader material)
    {
        var children = Children(data, material, "material");
        Require(children.Count >= 2 && children[0].Type == RwChunk.Struct && children[0].Size == MaterialStructLength &&
                children[^1].Type == RwChunk.Extension, "A material is not a 28-byte STRUCT, a texture and an EXTENSION.");
        var body = data.Slice(children[0].PayloadOffset, MaterialStructLength);
        var isTextured = BinaryPrimitives.ReadInt32LittleEndian(body[12..]);
        RwWorldTexture? texture = null;
        if (children.Count == 3)
        {
            Require(children[1].Type == RwChunk.Texture && isTextured != 0,
                "A material's middle chunk is not a texture its header declares.");
            texture = ReadTexture(data, children[1]);
        }
        else
        {
            Require(children.Count == 2 && isTextured == 0, "A material that declares a texture carries none.");
        }

        return new RwWorldMaterial(BinaryPrimitives.ReadUInt32LittleEndian(body),
            BinaryPrimitives.ReadUInt32LittleEndian(body[4..]), isTextured,
            BinaryPrimitives.ReadSingleLittleEndian(body[16..]), BinaryPrimitives.ReadSingleLittleEndian(body[20..]),
            BinaryPrimitives.ReadSingleLittleEndian(body[24..]), texture);
    }

    private static RwWorldTexture ReadTexture(ReadOnlySpan<byte> data, RwChunkHeader texture)
    {
        var children = Children(data, texture, "texture");
        Require(children.Count == 4 && children[0].Type == RwChunk.Struct && children[0].Size == sizeof(uint) &&
                children[1].Type == RwChunk.String && children[2].Type == RwChunk.String &&
                children[3].Type == RwChunk.Extension,
            "A texture is not a 4-byte STRUCT, a name, a mask name and an EXTENSION.");
        return new RwWorldTexture(BinaryPrimitives.ReadUInt32LittleEndian(data[children[0].PayloadOffset..]),
            Text(data, children[1]), Text(data, children[2]));
    }

    private static (int Planes, List<RwWorldSector> Sectors) ReadSectors(ReadOnlySpan<byte> data, RwChunkHeader root,
        uint flags, int materialCount, CancellationToken cancellationToken)
    {
        var sectors = new List<RwWorldSector>();
        var planes = 0;

        // Depth-first, left before right, without recursion: the stack holds the nodes still to visit.
        var pending = new Stack<(RwChunkHeader Node, int Depth)>();
        pending.Push((root, 0));
        while (pending.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var (node, depth) = pending.Pop();
            Require(depth <= MaximumDepth, "The world's sector tree is deeper than 256 levels.");
            if (node.Type == RwChunk.AtomicSection)
            {
                sectors.Add(ReadAtomic(data, node, flags, materialCount, sectors.Count));
                continue;
            }

            Require(node.Type == RwChunk.PlaneSection, "A sector is neither a plane nor an atomic sector.");
            var children = Children(data, node, "plane sector");
            Require(children.Count == 3 && children[0].Type == RwChunk.Struct &&
                    children[0].Size == PlaneStructLength,
                "A plane sector is not a 24-byte STRUCT and two children.");
            var body = data.Slice(children[0].PayloadOffset, PlaneStructLength);
            var axis = BinaryPrimitives.ReadInt32LittleEndian(body);
            var leftIsAtomic = BinaryPrimitives.ReadInt32LittleEndian(body[8..]) != 0;
            var rightIsAtomic = BinaryPrimitives.ReadInt32LittleEndian(body[12..]) != 0;
            Require(axis is 0 or 4 or 8, "A plane sector's axis is not X, Y or Z (0, 4 or 8).");
            Require(leftIsAtomic == (children[1].Type == RwChunk.AtomicSection) &&
                    rightIsAtomic == (children[2].Type == RwChunk.AtomicSection),
                "A plane sector's child flags do not match its child chunks.");
            planes++;
            pending.Push((children[2], depth + 1));
            pending.Push((children[1], depth + 1));
        }

        return (planes, sectors);
    }

    private static RwWorldSector ReadAtomic(ReadOnlySpan<byte> data, RwChunkHeader node, uint flags, int materialCount,
        int ordinal)
    {
        var children = Children(data, node, "atomic sector");
        Require(children.Count == 2 && children[0].Type == RwChunk.Struct && children[1].Type == RwChunk.Extension,
            SectorProblem(ordinal, "is not a STRUCT and an EXTENSION."));
        var body = data.Slice(children[0].PayloadOffset, children[0].Size);
        Require(body.Length >= SectorHeaderLength,
            SectorProblem(ordinal, "has a STRUCT shorter than its 44-byte header."));
        var windowBase = BinaryPrimitives.ReadInt32LittleEndian(body);
        var triangleCount = BinaryPrimitives.ReadInt32LittleEndian(body[4..]);
        var vertexCount = BinaryPrimitives.ReadInt32LittleEndian(body[8..]);
        var normals = (flags & RwWorldFlags.Normals) != 0;
        var prelit = (flags & RwWorldFlags.Prelit) != 0;
        var sets = RwWorldFlags.TexCoordSets(flags);
        var stride = 12L + (normals ? 4 : 0) + (prelit ? 4 : 0) + 8L * sets;
        if (triangleCount < 0 || vertexCount is < 0 or > ushort.MaxValue + 1 || windowBase < 0 ||
            SectorHeaderLength + vertexCount * stride + triangleCount * 8L != body.Length)
        {
            throw new InvalidDataException(SectorProblem(ordinal, string.Create(CultureInfo.InvariantCulture,
                $"does not tile: 44 + {vertexCount} x {stride} + {triangleCount} x 8 is not its {body.Length}-byte STRUCT.")));
        }

        var position = SectorHeaderLength;
        var positions = new Vector3[vertexCount];
        for (var i = 0; i < vertexCount; i++, position += 12)
        {
            positions[i] = Vector(body[position..]);
        }

        Vector3[]? normalArray = null;
        if (normals)
        {
            normalArray = new Vector3[vertexCount];
            for (var i = 0; i < vertexCount; i++, position += 4)
            {
                normalArray[i] = new Vector3((sbyte)body[position], (sbyte)body[position + 1], (sbyte)body[position + 2]) /
                                 127f;
            }
        }

        byte[]? colors = null;
        if (prelit)
        {
            colors = body.Slice(position, vertexCount * 4).ToArray();
            position += vertexCount * 4;
        }

        var texCoords = new Vector2[sets][];
        for (var set = 0; set < sets; set++)
        {
            var coordinates = new Vector2[vertexCount];
            for (var i = 0; i < vertexCount; i++, position += 8)
            {
                coordinates[i] = new Vector2(BinaryPrimitives.ReadSingleLittleEndian(body[position..]),
                    BinaryPrimitives.ReadSingleLittleEndian(body[(position + 4)..]));
            }

            texCoords[set] = coordinates;
        }

        var list = new RwWorldTriangle[triangleCount];
        for (var i = 0; i < triangleCount; i++, position += 8)
        {
            var a = BinaryPrimitives.ReadUInt16LittleEndian(body[position..]);
            var b = BinaryPrimitives.ReadUInt16LittleEndian(body[(position + 2)..]);
            var c = BinaryPrimitives.ReadUInt16LittleEndian(body[(position + 4)..]);
            // Long arithmetic: the u16 index plus an int window base can pass int.MaxValue, and the sum is narrowed to the
            // triangle's u16 only after the lower, upper and representability checks (Shared's WORLD review, 2026-10-14).
            var material = (long)BinaryPrimitives.ReadUInt16LittleEndian(body[(position + 6)..]) + windowBase;
            if (a >= vertexCount || b >= vertexCount || c >= vertexCount || material < 0 || material >= materialCount ||
                material > ushort.MaxValue)
            {
                throw new InvalidDataException(SectorProblem(ordinal, string.Create(CultureInfo.InvariantCulture,
                    $"triangle {i} names a vertex or material outside the sector and the world.")));
            }

            list[i] = new RwWorldTriangle(a, b, c, (ushort)material);
        }

        var extension = Children(data, children[1], "sector extension");
        var types = extension.Select(static chunk => chunk.Type).ToArray();
        Require(Array.IndexOf(types, NativeDataPlugin) < 0,
            SectorProblem(ordinal, "carries the native-data plugin 0x0510: platform data this reader does not decode."));
        var binMeshes = extension.Where(static chunk => chunk.Type == RwChunk.BinMeshPlugin).ToArray();
        Require(binMeshes.Length == 1, SectorProblem(ordinal, "does not carry exactly one BINMESH."));
        var binMesh = RwBinMesh.TryParse(data.Slice(binMeshes[0].PayloadOffset, binMeshes[0].Size));
        Require(binMesh is not null && binMesh.TotalAgrees, SectorProblem(ordinal, "has a BINMESH that does not tile."));
        Require(StripsAgree(binMesh, list, vertexCount),
            SectorProblem(ordinal, "has a BINMESH whose splits do not reproduce its triangle list."));
        return new RwWorldSector(ordinal, Vector(body[12..]), Vector(body[24..]), positions, normalArray, colors,
            texCoords, list, binMesh, types);
    }

    /// <summary>
    ///     Whether the BINMESH splits, decoded as strips (alternating winding) or lists by its flags, equal the triangle
    ///     list as a multiset of oriented triangles with materials, the list's degenerate triangles left out.
    /// </summary>
    /// <param name="binMesh">The BINMESH.</param>
    /// <param name="list">The sector's triangle list.</param>
    /// <param name="vertexCount">The sector's vertex count, which every index must stay below.</param>
    /// <returns>True when they agree.</returns>
    public static bool StripsAgree(RwBinMesh binMesh, IReadOnlyList<RwWorldTriangle> list, int vertexCount)
    {
        ArgumentNullException.ThrowIfNull(binMesh);
        ArgumentNullException.ThrowIfNull(list);
        var expected = new List<(ulong Corners, uint Material)>(list.Count);
        foreach (var triangle in list)
        {
            if (!triangle.IsDegenerate)
            {
                expected.Add((Key(triangle.A, triangle.B, triangle.C), triangle.Material));
            }
        }

        var actual = new List<(ulong Corners, uint Material)>(expected.Count);
        foreach (var split in binMesh.Splits)
        {
            var indices = split.Indices;
            if (indices.Any(index => index >= (uint)vertexCount))
            {
                return false;
            }

            if (binMesh.IsTriangleStrip)
            {
                for (var i = 0; i + 2 < indices.Length; i++)
                {
                    var (a, b) = (i & 1) == 0 ? (indices[i], indices[i + 1]) : (indices[i + 1], indices[i]);
                    var c = indices[i + 2];
                    if (a != b && b != c && a != c)
                    {
                        actual.Add((Key(a, b, c), split.MaterialIndex));
                    }
                }
            }
            else
            {
                if (indices.Length % 3 != 0)
                {
                    return false;
                }

                for (var i = 0; i < indices.Length; i += 3)
                {
                    if (indices[i] != indices[i + 1] && indices[i + 1] != indices[i + 2] && indices[i] != indices[i + 2])
                    {
                        actual.Add((Key(indices[i], indices[i + 1], indices[i + 2]), split.MaterialIndex));
                    }
                }
            }
        }

        if (actual.Count != expected.Count)
        {
            return false;
        }

        expected.Sort();
        actual.Sort();
        return expected.SequenceEqual(actual);
    }

    /// <summary>An oriented triangle's key: its corners rotated so the smallest leads, which keeps the winding.</summary>
    private static ulong Key(uint a, uint b, uint c)
    {
        if (b < a && b <= c)
        {
            (a, b, c) = (b, c, a);
        }
        else if (c < a && c < b)
        {
            (a, b, c) = (c, a, b);
        }

        return ((ulong)a << 42) | ((ulong)b << 21) | c;
    }

    private static List<RwChunkHeader> Children(ReadOnlySpan<byte> data, RwChunkHeader parent, string what)
    {
        var children = new List<RwChunkHeader>();
        var position = parent.PayloadOffset;
        while (position < parent.End)
        {
            Require(RwChunk.TryRead(data, position, parent.End, out var child),
                "The " + what + "'s children do not tile it.");
            children.Add(child);
            position = child.End;
        }

        return children;
    }

    private static uint[] Types(ReadOnlySpan<byte> data, RwChunkHeader parent)
    {
        return Children(data, parent, "extension").Select(static chunk => chunk.Type).ToArray();
    }

    private static string Text(ReadOnlySpan<byte> data, RwChunkHeader chunk)
    {
        var span = data.Slice(chunk.PayloadOffset, chunk.Size);
        var end = span.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? span : span[..end]);
    }

    private static Vector3 Vector(ReadOnlySpan<byte> data)
    {
        return new Vector3(BinaryPrimitives.ReadSingleLittleEndian(data),
            BinaryPrimitives.ReadSingleLittleEndian(data[4..]), BinaryPrimitives.ReadSingleLittleEndian(data[8..]));
    }

    private static string SectorProblem(int ordinal, string problem)
    {
        return string.Create(CultureInfo.InvariantCulture, $"Atomic sector {ordinal} {problem}");
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidDataException(message);
        }
    }
}
