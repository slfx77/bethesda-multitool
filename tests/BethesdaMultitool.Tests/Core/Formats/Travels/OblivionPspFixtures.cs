using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace BethesdaMultitool.Tests.Core.Formats.Travels;

/// <summary>
///     Little-endian writers for synthetic Oblivion PSP pack content, written from the layouts the world census reports
///     state (<c>TestOutput/oblivion-psp-world-census-20261013/REPORT.txt</c> sections 3 and 4, and the verifier's section
///     9.B), never from a production writer: pack entries (the class registry, resource wrappers, entities), RenderWare 3.7
///     worlds and texture dictionaries, and the <c>GR.ARC</c> pack around them.
/// </summary>
internal static class OblivionPspFixtures
{
    /// <summary>The library id at the pack-entry level.</summary>
    public const uint EntryLibrary = 0x1802FFFF;

    /// <summary>The RenderWare 3.7 library id of every retail payload.</summary>
    public const uint RenderWareLibrary = 0x1C020065;

    /// <summary>A RenderWare chunk: type, size, library, then the body.</summary>
    public static byte[] Chunk(uint type, byte[] body, uint library = RenderWareLibrary)
    {
        var bytes = new byte[12 + body.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, type);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)body.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), library);
        body.CopyTo(bytes, 12);
        return bytes;
    }

    /// <summary>A chunk whose body is its children, concatenated.</summary>
    public static byte[] Parent(uint type, params byte[][] children)
    {
        return Chunk(type, Concat(children));
    }

    /// <summary>Concatenates byte arrays.</summary>
    public static byte[] Concat(params byte[][] parts)
    {
        var bytes = new byte[parts.Sum(static part => part.Length)];
        var position = 0;
        foreach (var part in parts)
        {
            part.CopyTo(bytes, position);
            position += part.Length;
        }

        return bytes;
    }

    /// <summary>A u32.</summary>
    public static byte[] U32(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>An i32.</summary>
    public static byte[] I32(int value)
    {
        return U32(unchecked((uint)value));
    }

    /// <summary>A float.</summary>
    public static byte[] F32(float value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(bytes, value);
        return bytes;
    }

    /// <summary>Three floats.</summary>
    public static byte[] V3(Vector3 value)
    {
        return Concat(F32(value.X), F32(value.Y), F32(value.Z));
    }

    /// <summary>A padded string: Latin-1 text, a NUL, then <paramref name="pad" /> to a multiple of four.</summary>
    public static byte[] Padded(string text, byte pad = 0xBF)
    {
        var raw = Encoding.Latin1.GetBytes(text);
        var bytes = new byte[(raw.Length + 4) & ~3];
        bytes.AsSpan().Fill(pad);
        raw.CopyTo(bytes, 0);
        bytes[raw.Length] = 0;
        return bytes;
    }

    /// <summary>A length-prefixed padded string.</summary>
    public static byte[] Prefixed(string text, byte pad = 0xBF)
    {
        var padded = Padded(text, pad);
        return Concat(U32((uint)padded.Length), padded);
    }

    /// <summary>
    ///     A <c>0x0716</c> resource chunk: header length, name, GUID, type, path, extra, the flag, the payload length, the
    ///     payload and <c>'X'</c> to a multiple of four.
    /// </summary>
    public static byte[] Resource(string name, Guid guid, string type, string path, byte[] payload, string extra = "",
        uint flag = 0, byte pad = 0xBF)
    {
        var fields = Concat(Prefixed(name, pad), guid.ToByteArray(), Prefixed(type, pad), Prefixed(path, pad),
            Prefixed(extra, pad));
        var headerLength = 4 + fields.Length;
        var slack = (4 - payload.Length % 4) % 4;
        var body = Concat(U32((uint)headerLength), fields, U32(flag), U32((uint)payload.Length), payload,
            Enumerable.Repeat((byte)'X', slack).ToArray());
        return Chunk(0x0716, body, EntryLibrary);
    }

    /// <summary>A <c>0x071C</c> class registry chunk.</summary>
    public static byte[] Registry(params (string Name, int Count)[] classes)
    {
        var parts = new List<byte[]> { U32((uint)classes.Length) };
        foreach (var (name, count) in classes)
        {
            parts.Add(Padded(name));
            parts.Add(U32((uint)count));
        }

        parts.Add([0x00, 0xBF, 0xBF, 0xBF, 0, 0, 0, 0]);
        return Chunk(0x071C, Concat(parts.ToArray()), EntryLibrary);
    }

    /// <summary>One entity packet: size (counting its 8-byte head), word, data.</summary>
    public static byte[] Packet(uint word, byte[] data)
    {
        return Concat(U32((uint)(8 + data.Length)), U32(word), data);
    }

    /// <summary>An entity section: its packet and its commands' packets.</summary>
    public static byte[] Section(string className, params (uint Index, byte[] Data)[] commands)
    {
        var parts = new List<byte[]> { Packet(0x8000_0000, Padded(className)) };
        parts.AddRange(commands.Select(static command => Packet(command.Index, command.Data)));
        return Concat(parts.ToArray());
    }

    /// <summary>A <c>0x0704</c> entity chunk: the leading word, class, GUID, sections and the 8-byte terminator.</summary>
    public static byte[] Entity(string className, Guid guid, uint leading = 0, params byte[][] sections)
    {
        var body = Concat(U32(leading), Packet(0x2000_0000, Padded(className)), Packet(0x4000_0000, guid.ToByteArray()),
            Concat(sections), new byte[8]);
        return Chunk(0x0704, body, EntryLibrary);
    }

    /// <summary>A stored RwMatrix: rows right, up, at, position, each followed by a word that is not read.</summary>
    public static byte[] Matrix(Vector3 right, Vector3 up, Vector3 at, Vector3 position)
    {
        return Concat(V3(right), U32(0xDEADBEEF), V3(up), U32(0x3F800017), V3(at), U32(0), V3(position), U32(0));
    }

    /// <summary>A placement matrix with the identity rotation.</summary>
    public static byte[] Placement(Vector3 position)
    {
        return Matrix(Vector3.UnitX, Vector3.UnitY, Vector3.UnitZ, position);
    }

    /// <summary>A <c>CSystemCommands</c> section attaching resources (command 0, each a GUID).</summary>
    public static byte[] Attach(params Guid[] resources)
    {
        return Section("CSystemCommands", resources.Select(static guid => (0u, guid.ToByteArray())).ToArray());
    }

    /// <summary>A <c>CSystemCommands</c> section placing the entity (command 1) with the three words that follow it.</summary>
    public static byte[] Place(byte[] matrix)
    {
        return Section("CSystemCommands", (1u, matrix), (2u, U32(uint.MaxValue)), (3u, U32(uint.MaxValue)),
            (4u, U32(0)));
    }

    /// <summary>A <c>CBaseBehaviour</c> section naming the entity.</summary>
    public static byte[] Named(string name)
    {
        return Section("CBaseBehaviour", (0u, Padded(name)), (1u, Padded(string.Empty)));
    }

    /// <summary>A world material: 28-byte header, the texture when named, an empty extension.</summary>
    public static byte[] Material(uint rgba, string? texture, uint filter = 0x11102)
    {
        var header = Concat(U32(0), U32(rgba), I32(0), I32(texture is null ? 0 : 1), F32(1), F32(1), F32(1));
        if (texture is null)
        {
            return Parent(0x0007, Chunk(0x0001, header), Chunk(0x0003, []));
        }

        var textureChunk = Parent(0x0006, Chunk(0x0001, U32(filter)), Chunk(0x0002, Padded(texture, 0)),
            Chunk(0x0002, Padded(string.Empty, 0)), Chunk(0x0003, []));
        return Parent(0x0007, Chunk(0x0001, header), textureChunk, Chunk(0x0003, []));
    }

    /// <summary>A material list of new materials (every reuse index -1).</summary>
    public static byte[] MaterialList(params byte[][] materials)
    {
        var header = Concat(new[] { I32(materials.Length) }.Concat(materials.Select(static _ => I32(-1))).ToArray());
        return Parent(0x0008, new[] { Chunk(0x0001, header) }.Concat(materials).ToArray());
    }

    /// <summary>A BINMESH plugin chunk of one or more splits.</summary>
    public static byte[] BinMesh(uint flags, params (uint Material, uint[] Indices)[] splits)
    {
        var parts = new List<byte[]>
        {
            U32(flags), U32((uint)splits.Length), U32((uint)splits.Sum(static split => split.Indices.Length))
        };
        foreach (var (material, indices) in splits)
        {
            parts.Add(U32((uint)indices.Length));
            parts.Add(U32(material));
            parts.AddRange(indices.Select(U32));
        }

        return Chunk(0x050E, Concat(parts.ToArray()));
    }

    /// <summary>One vertex of a synthetic atomic sector.</summary>
    /// <param name="Position">The position.</param>
    /// <param name="Normal">The packed normal (bytes of x, y, z).</param>
    /// <param name="Prelit">The prelit RGBA.</param>
    /// <param name="Uv">The texture coordinate.</param>
    internal readonly record struct Vertex(Vector3 Position, (sbyte X, sbyte Y, sbyte Z) Normal, uint Prelit, Vector2 Uv);

    /// <summary>
    ///     An atomic sector: the 44-byte header, the arrays the flags select (normals 0x10, prelit 0x08, one texture-
    ///     coordinate set per count), the triangles (a, b, c, material) and an extension holding <paramref name="binMesh" />.
    /// </summary>
    public static byte[] Atomic(uint flags, Vertex[] vertices, (ushort A, ushort B, ushort C, ushort Material)[] triangles,
        byte[] binMesh, int extraBytesPerVertex = 0, int windowBase = 0)
    {
        var inf = vertices.Aggregate(new Vector3(float.MaxValue), static (low, vertex) => Vector3.Min(low, vertex.Position));
        var sup = vertices.Aggregate(new Vector3(float.MinValue), static (high, vertex) => Vector3.Max(high, vertex.Position));
        var parts = new List<byte[]>
        {
            I32(windowBase), I32(triangles.Length), I32(vertices.Length), V3(inf), V3(sup), U32(flags), I32(0)
        };
        parts.AddRange(vertices.Select(static vertex => V3(vertex.Position)));
        if ((flags & 0x10) != 0)
        {
            parts.AddRange(vertices.Select(static vertex =>
                new[] { (byte)vertex.Normal.X, (byte)vertex.Normal.Y, (byte)vertex.Normal.Z, (byte)0 }));
        }

        if ((flags & 0x08) != 0)
        {
            parts.AddRange(vertices.Select(static vertex => U32(vertex.Prelit)));
        }

        for (var set = 0; set < (int)((flags >> 16) & 0xFF); set++)
        {
            parts.AddRange(vertices.Select(static vertex => Concat(F32(vertex.Uv.X), F32(vertex.Uv.Y))));
        }

        parts.Add(new byte[extraBytesPerVertex * vertices.Length]);
        foreach (var (a, b, c, material) in triangles)
        {
            var triangle = new byte[8];
            BinaryPrimitives.WriteUInt16LittleEndian(triangle, a);
            BinaryPrimitives.WriteUInt16LittleEndian(triangle.AsSpan(2), b);
            BinaryPrimitives.WriteUInt16LittleEndian(triangle.AsSpan(4), c);
            BinaryPrimitives.WriteUInt16LittleEndian(triangle.AsSpan(6), material);
            parts.Add(triangle);
        }

        return Parent(0x0009, Chunk(0x0001, Concat(parts.ToArray())), Parent(0x0003, binMesh));
    }

    /// <summary>A plane sector splitting on X between two atomic children.</summary>
    public static byte[] PlaneX(float value, byte[] left, byte[] right)
    {
        var header = Concat(I32(0), F32(value), I32(1), I32(1), F32(value), F32(value));
        return Parent(0x000A, Chunk(0x0001, header), left, right);
    }

    /// <summary>A world: the 64-byte header, the material list, the root sector and an empty extension.</summary>
    public static byte[] World(uint flags, bool rootIsSector, int triangles, int vertices, int planes, int sectors,
        Vector3 inf, Vector3 sup, byte[] materialList, byte[] root)
    {
        var header = Concat(I32(rootIsSector ? 1 : 0), V3(Vector3.Zero), I32(triangles), I32(vertices), I32(planes),
            I32(sectors), I32(0), U32(flags), V3(sup), V3(inf));
        return Parent(0x000B, Chunk(0x0001, header), materialList, root, Chunk(0x0003, []));
    }

    /// <summary>The textured, prelit world's flags: strips, textured, prelit, normals, light, modulate, one UV set.</summary>
    public const uint TexturedFlags = 0x4001007D;

    /// <summary>The greybox world's flags: strips, normals, light, modulate, no texture coordinates.</summary>
    public const uint GreyboxFlags = 0x40000071;

    /// <summary>The prelit color of every textured-world vertex: RGBA (255, 128, 64, 255).</summary>
    public const uint DefaultPrelit = 0xFF4080FF;

    /// <summary>The greybox material color: RGBA (100, 150, 200, 255).</summary>
    public const uint GreyboxColor = 0xFFC89664;

    /// <summary>
    ///     A quad of four vertices at height <paramref name="height" /> over x <paramref name="x0" /> to
    ///     <paramref name="x1" /> and z 0 to <paramref name="depth" />, corners (x0, 0), (x1, 0), (x1, depth), (x0, depth),
    ///     texture coordinates (0, 0), (1, 0), (1, 1), (0, 1), every normal straight up.
    /// </summary>
    public static Vertex[] Quad(float x0, float x1, float height, float depth)
    {
        return
        [
            new Vertex(new Vector3(x0, height, 0), (0, 127, 0), DefaultPrelit, new Vector2(0, 0)),
            new Vertex(new Vector3(x1, height, 0), (0, 127, 0), DefaultPrelit, new Vector2(1, 0)),
            new Vertex(new Vector3(x1, height, depth), (0, 127, 0), DefaultPrelit, new Vector2(1, 1)),
            new Vertex(new Vector3(x0, height, depth), (0, 127, 0), DefaultPrelit, new Vector2(0, 1))
        ];
    }

    /// <summary>
    ///     The quad's two triangles, counter-clockwise seen from above (their (b - a) x (c - a) points up): (0, 3, 2) and
    ///     (0, 2, 1), both of <paramref name="material" />.
    /// </summary>
    public static (ushort, ushort, ushort, ushort)[] QuadTriangles(ushort material)
    {
        return [(0, 3, 2, material), (0, 2, 1, material)];
    }

    /// <summary>The strip that reproduces <see cref="QuadTriangles" />: 3, 2, 0, 1 (even (3, 2, 0), odd (0, 2, 1)).</summary>
    public static readonly uint[] QuadStrip = [3, 2, 0, 1];

    /// <summary>
    ///     The textured, prelit world: a plane on X at 4 over two atomic sectors, the left a quad on the ground (x 0 to 4,
    ///     z 0 to 4) of material 0 ("rock"), the right a quad at height 2 (x 4 to 8) of material 1 ("moss"); 4 triangles, 8
    ///     vertices. <paramref name="sectorBinMesh" /> replaces both sectors' BINMESH (a near miss); extra bytes per vertex
    ///     break the stride; <paramref name="flags" /> replaces the header flags.
    /// </summary>
    public static byte[] TexturedWorld(Func<uint, byte[]>? sectorBinMesh = null, int extraBytesPerVertex = 0,
        uint flags = TexturedFlags, int declaredTriangles = 4)
    {
        sectorBinMesh ??= static material => BinMesh(1, (material, QuadStrip));
        var left = Atomic(TexturedFlags, Quad(0, 4, 0, 4), QuadTriangles(0), sectorBinMesh(0), extraBytesPerVertex);
        var right = Atomic(TexturedFlags, Quad(4, 8, 2, 4), QuadTriangles(1), sectorBinMesh(1), extraBytesPerVertex);
        var materials = MaterialList(Material(0xFFFFFFFF, "rock"), Material(0xFFFFFFFF, "moss"));
        return World(flags, false, declaredTriangles, 8, 1, 2, Vector3.Zero, new Vector3(8, 2, 4), materials,
            PlaneX(4, left, right));
    }

    /// <summary>
    ///     The greybox world: one atomic sector, a quad on the ground (x 0 to 6, z 0 to 3) of one untextured material in
    ///     <see cref="GreyboxColor" />; 2 triangles, 4 vertices, normals but no prelight and no texture coordinates.
    /// </summary>
    public static byte[] GreyboxWorld()
    {
        var root = Atomic(GreyboxFlags, Quad(0, 6, 0, 3), QuadTriangles(0), BinMesh(1, (0, QuadStrip)));
        return World(GreyboxFlags, true, 2, 4, 0, 1, Vector3.Zero, new Vector3(6, 0, 3),
            MaterialList(Material(GreyboxColor, null)), root);
    }

    /// <summary>
    ///     A texture dictionary of 16-by-16 four-bit rasters (row pitch 16, where the GE swizzle is row order), each texel
    ///     index <c>(x + y) % 16</c> into a CLUT whose entry i is <paramref name="clut" /> with its red replaced by i * 16.
    /// </summary>
    public static byte[] Dictionary(uint clut, params string[] names)
    {
        var natives = names.Select(name => Parent(0x0015, Chunk(0x0001, Raster(name, clut)), Chunk(0x0003, [])));
        return Parent(0x0016, new[] { Chunk(0x0001, U32((9u << 16) | (uint)names.Length)) }.Concat(natives)
            .Append(Chunk(0x0003, [])).ToArray());
    }

    /// <summary>
    ///     A texture dictionary like <see cref="Dictionary" /> whose rasters each carry their own CLUT, in stored order, so
    ///     the decoded texel's green byte names the copy that bound.
    /// </summary>
    public static byte[] ClutDictionary(params (string Name, uint Clut)[] rasters)
    {
        var natives = rasters.Select(static raster =>
            Parent(0x0015, Chunk(0x0001, Raster(raster.Name, raster.Clut)), Chunk(0x0003, [])));
        return Parent(0x0016, new[] { Chunk(0x0001, U32((9u << 16) | (uint)rasters.Length)) }.Concat(natives)
            .Append(Chunk(0x0003, [])).ToArray());
    }

    /// <summary>One 16 x 16 Indexed4 raster structure (see <see cref="Dictionary" />).</summary>
    public static byte[] Raster(string name, uint clut)
    {
        const int width = 16;
        const int height = 16;
        var header = new byte[0xAC];
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), (uint)(width | (height << 16)));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x5C), 4);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x60), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x68), 0x1102);
        Encoding.Latin1.GetBytes(name).CopyTo(header, 0x6C);
        var palette = new byte[16 * 4];
        for (var index = 0; index < 16; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(palette.AsSpan(index * 4), (clut & 0xFFFFFF00) | (uint)(index * 16));
        }

        var pixels = new byte[16 * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x += 2)
            {
                pixels[y * 16 + x / 2] = (byte)(((x + y) % 16) | (((x + 1 + y) % 16) << 4));
            }
        }

        return Concat(header, palette, pixels);
    }

    /// <summary>
    ///     Writes a tagged (<c>A2.0</c>) <c>GR.ARC</c> pack: header, 16-byte records, 32-byte aligned payloads in record order,
    ///     the NUL-terminated name table ending at EOF.
    /// </summary>
    public static byte[] Pack(params (string Name, byte[] Data)[] entries)
    {
        static int Align(int value) => (value + 31) & ~31;
        var tableEnd = 20 + 16 * entries.Length;
        var dataStart = Align(tableEnd);
        var offsets = new int[entries.Length];
        var cursor = dataStart;
        for (var index = 0; index < entries.Length; index++)
        {
            offsets[index] = cursor;
            cursor = Align(cursor + entries[index].Data.Length);
        }

        var names = new List<byte>();
        var nameOffsets = new int[entries.Length];
        for (var index = 0; index < entries.Length; index++)
        {
            nameOffsets[index] = names.Count;
            names.AddRange(Encoding.Latin1.GetBytes(entries[index].Name));
            names.Add(0);
        }

        var file = new byte[cursor + names.Count];
        "A2.0"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), (uint)entries.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), (uint)dataStart);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), (uint)cursor);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(16), (uint)names.Count);
        for (var index = 0; index < entries.Length; index++)
        {
            var record = file.AsSpan(20 + 16 * index);
            BinaryPrimitives.WriteUInt32LittleEndian(record, (uint)nameOffsets[index]);
            BinaryPrimitives.WriteUInt32LittleEndian(record[4..], (uint)offsets[index]);
            BinaryPrimitives.WriteUInt32LittleEndian(record[8..], (uint)entries[index].Data.Length);
            entries[index].Data.CopyTo(file, offsets[index]);
        }

        names.ToArray().CopyTo(file, cursor);
        return file;
    }
}
