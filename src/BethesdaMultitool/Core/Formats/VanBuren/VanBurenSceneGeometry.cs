using System.Buffers.Binary;
using System.Globalization;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace BethesdaMultitool.Core.Formats.VanBuren;

/// <summary>One surface material of a scene (<c>MATR</c>, 196 bytes).</summary>
/// <param name="ShaderId">The shader's row in the program's own name table.</param>
/// <param name="Shader">The shader's name, for example <c>SK_BASE_LM_2X</c>.</param>
/// <param name="Blend"><c>OPAQUE</c> or <c>ALPHABLEND</c>.</param>
/// <param name="Surface">What the floor sounds like underfoot, for example <c>CONCRETE</c>.</param>
/// <param name="Flags">The surface word its triangles repeat (<see cref="VanBurenSurfaceFlags" />).</param>
internal sealed record VanBurenSceneMaterial(int ShaderId, string Shader, string Blend, string Surface, uint Flags)
{
    /// <summary>Whether the material blends with what lies behind it.</summary>
    public bool Blended => Blend.Equals("ALPHABLEND", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
///     The surface word of a material and of each triangle, as F3.exe reads it: bit 1 turns culling off, bits 2 to 4
///     say which part of a building the surface belongs to, and bits 5 to 8 hold the building's number.
/// </summary>
/// <param name="Value">The stored word; a file that stores one byte a triangle holds its low eight bits.</param>
internal readonly record struct VanBurenSurfaceFlags(uint Value)
{
    /// <summary>Whether both sides draw.</summary>
    public bool TwoSided => (Value & 0x02) != 0;

    /// <summary>A surface the game hides at load and shows only while the building's roof is off.</summary>
    public bool Cutaway => (Value & 0x04) != 0;

    /// <summary>A wall the game turns see-through (40%) while the building's roof is off.</summary>
    public bool Wall => (Value & 0x08) != 0;

    /// <summary>A roof the game fades out when somebody walks in below it.</summary>
    public bool Roof => (Value & 0x10) != 0;

    /// <summary>The building's number within the scene, 0 to 15.</summary>
    public int Building => (int)(Value >> 5) & 0x0F;
}

/// <summary>One vertex of a scene.</summary>
/// <param name="Position">The position in world units, Y up.</param>
/// <param name="Normal">The normal.</param>
/// <param name="Color">The color, stored blue, green, red, alpha.</param>
/// <param name="Texture">The texture coordinate.</param>
/// <param name="Light">The light map coordinate.</param>
internal readonly record struct VanBurenSceneVertex(
    Vector3 Position,
    Vector3 Normal,
    uint Color,
    Vector2 Texture,
    Vector2 Light);

/// <summary>Triangles of one leaf that share a material, a light map and a texture.</summary>
/// <param name="Material">The index into <see cref="VanBurenSceneGeometry.Materials" />.</param>
/// <param name="LightMap">The light map's number from 1, or 0 for none.</param>
/// <param name="Texture">The texture's number from 1, or 0 for none.</param>
/// <param name="Start">The first of its indices in the leaf's <see cref="VanBurenSceneLeaf.Indices" />.</param>
/// <param name="Count">How many indices it has, three a triangle.</param>
internal readonly record struct VanBurenSceneRun(int Material, int LightMap, int Texture, int Start, int Count);

/// <summary>One leaf of the octree with its triangles.</summary>
/// <param name="Minimum">The leaf box's lower corner.</param>
/// <param name="Maximum">The leaf box's upper corner.</param>
/// <param name="Buffer">The index into <see cref="VanBurenSceneGeometry.Buffers" /> its indices address.</param>
/// <param name="Indices">The vertex indices, three a triangle.</param>
/// <param name="Flags">One surface word a triangle.</param>
/// <param name="Runs">The runs that tile <paramref name="Indices" />.</param>
internal sealed record VanBurenSceneLeaf(
    Vector3 Minimum,
    Vector3 Maximum,
    int Buffer,
    ushort[] Indices,
    uint[] Flags,
    IReadOnlyList<VanBurenSceneRun> Runs);

/// <summary>
///     What an <c>8TRE</c> scene of the cancelled Van Buren prototype holds inside its chunks: materials, texture
///     names, vertex buffers, lights and the octree whose leaves carry the triangles. Little-endian. Read from the
///     shipped scenes and from F3.exe, the prototype's own program; no Van Buren tool was consulted.
/// </summary>
/// <remarks>
///     <para>
///         <b>The octree.</b> <c>TREE</c> is <c>NODE</c> and <c>LEAF</c> chunks, depth first. Each opens with
///         <c>INFO</c>: a box of six floats, then the vertex buffer and a word (a leaf) or two words and eight child
///         pointers (a node), of which a nonzero one says that a child follows. <c>DBUG</c> is skipped. A leaf's
///         <c>IDXD</c> holds <c>IDXS</c>, u16 words, and <c>FLGS</c>, one surface word a triangle.
///     </para>
///     <para>
///         ⚠ <b><c>FLGS</c> counts triangles, not bytes.</b> A file stores one byte or four a triangle, the same width
///         throughout, and nothing in it names the width; every declared length around a four-byte list is therefore
///         three bytes a triangle short, the scene's own content length included. Only one width ends the tree on the
///         file's last byte, and that is the one taken.
///     </para>
///     <para>
///         <b><c>IDXS</c>.</b> <c>0x8000 | material</c> and a word count, then within it <c>0x4000 | light map</c> and
///         a word count, then within that texture, index count and the indices, padded to an even number of words.
///     </para>
///     <para>
///         <b>Textures.</b> <c>TXTD</c> opens with the number of textures plus one and the number of names plus one.
///         The names after the textures are the light map pages, which have their own numbers from 1. Their <c>.ctx</c>
///         names are <c>.tga</c> members of the archive.
///     </para>
///     <para>
///         <b>Frame.</b> Y is up and the frame is left-handed: from above, with +X to the right, +Z points UP the
///         picture, as the developers' own <c>_AM</c> map pictures show. A front face is wound clockwise seen from its
///         front.
///     </para>
///     <para>
///         <b>Lights.</b> <c>LGTD</c> lists 64-byte lights, and <c>LVLD</c> says which of them reach each cell of the
///         floor. The game lights what stands in the level by them (<see cref="VanBurenSceneLightGrid" />); the level's
///         own surfaces have their light maps and vertex colors.
///     </para>
/// </remarks>
internal sealed class VanBurenSceneGeometry
{
    private const int ChunkHeader = VanBurenSceneFile.ChunkHeaderLength;
    private const int MaterialLength = 196;
    private const int LightLength = 64;
    private const int MaximumDepth = 64;

    private VanBurenSceneGeometry(string name)
    {
        Name = name;
    }

    /// <summary>Source name, for messages.</summary>
    public string Name { get; }

    /// <summary>The surface materials.</summary>
    public IReadOnlyList<VanBurenSceneMaterial> Materials { get; private set; } = [];

    /// <summary>Every texture name, the light map pages after the textures.</summary>
    public IReadOnlyList<string> TextureNames { get; private set; } = [];

    /// <summary>
    ///     How many of <see cref="TextureNames" /> come before the light map pages. A run's texture number still counts
    ///     the whole list: <c>CanyonWater01</c>, which has no light maps, names its second texture past this mark.
    /// </summary>
    public int TextureCount { get; private set; }

    /// <summary>The vertex buffers.</summary>
    public IReadOnlyList<VanBurenSceneVertex[]> Buffers { get; private set; } = [];

    /// <summary>The leaves that hold triangles, in file order.</summary>
    public IReadOnlyList<VanBurenSceneLeaf> Leaves { get; private set; } = [];

    /// <summary>The scene's lights.</summary>
    public IReadOnlyList<VanBurenSceneLight> Lights { get; private set; } = [];

    /// <summary>Where the lights reach, or null for a scene that does not say, whose lights reach nothing.</summary>
    public VanBurenSceneLightGrid? LightGrid { get; private set; }

    /// <summary>The lower corner of the octree's box.</summary>
    public Vector3 Minimum { get; private set; }

    /// <summary>The upper corner of the octree's box.</summary>
    public Vector3 Maximum { get; private set; }

    /// <summary>The octree's nodes and leaves together.</summary>
    public int NodeCount { get; private set; }

    /// <summary>Bytes a triangle takes in this file's <c>FLGS</c> lists: 1 or 4.</summary>
    public int FlagWidth { get; private set; }

    /// <summary>All triangles.</summary>
    public int TriangleCount => Leaves.Sum(static leaf => leaf.Flags.Length);

    /// <summary>The name of a run's texture, or null for none.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The name as the scene lists it.</returns>
    public string? TextureName(VanBurenSceneRun run)
    {
        return run.Texture > 0 ? TextureNames[run.Texture - 1] : null;
    }

    /// <summary>The name of a run's light map page, or null for none.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The name as the scene lists it.</returns>
    public string? LightMapName(VanBurenSceneRun run)
    {
        return run.LightMap > 0 ? TextureNames[TextureCount + run.LightMap - 1] : null;
    }

    /// <summary>Reads a scene's geometry.</summary>
    /// <param name="bytes">The whole member.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <returns>The geometry.</returns>
    /// <exception cref="InvalidDataException">The bytes are not a scene whose chunks read to their ends.</exception>
    public static VanBurenSceneGeometry Parse(ReadOnlySpan<byte> bytes, string name)
    {
        return TryParse(bytes, name, out var geometry, out var error)
            ? geometry
            : throw new InvalidDataException(error);
    }

    /// <summary>Reads a scene's geometry, reporting why it does not read rather than throwing.</summary>
    /// <param name="bytes">The whole member.</param>
    /// <param name="name">Its name, for messages.</param>
    /// <param name="geometry">The geometry, when it reads.</param>
    /// <param name="error">Why it does not read, or an empty string.</param>
    /// <returns>Whether it reads.</returns>
    public static bool TryParse(ReadOnlySpan<byte> bytes, string name, out VanBurenSceneGeometry geometry,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(name);
        geometry = null!;
        if (!VanBurenSceneFile.TryParse(bytes, name, out var scene, out error))
        {
            return false;
        }

        try
        {
            var read = new VanBurenSceneGeometry(name);
            read.ReadMaterials(bytes, read.Require(scene, "MATD"));
            read.ReadTextureNames(bytes, read.Require(scene, "TXTD"));
            read.ReadBuffers(bytes, read.Require(scene, "VTXD"));
            if (scene.Find("LGTD") is { } lights)
            {
                read.ReadLights(bytes, lights);
            }

            read.ReadTree(bytes, read.Require(scene, "TREE").Offset);
            read.RequireBox();
            read.LightGrid = VanBurenSceneLightGrid.Read(bytes, scene, read.Minimum, read.Maximum);
            read.RequireReferences();
            geometry = read;
            return true;
        }
        catch (InvalidDataException failure)
        {
            error = failure.Message;
            return false;
        }
        catch (ArgumentOutOfRangeException)
        {
            error = name + ": a chunk runs past the end of the scene.";
            return false;
        }
    }

    /// <summary>The lights that reach what stands at a point.</summary>
    /// <param name="position">The point, in world units.</param>
    /// <returns>The lights of its cell.</returns>
    /// <exception cref="InvalidDataException">The cell names a light that the scene does not hold.</exception>
    public IReadOnlyList<VanBurenSceneLight> LightsAt(Vector3 position)
    {
        var lights = LightGrid?.At(position) ?? [];
        return lights.Any(light => light >= Lights.Count)
            ? throw new InvalidDataException(Name + ": a cell names a light that the scene does not hold.")
            : [.. lights.Select(light => Lights[light])];
    }

    private static int Word(ReadOnlySpan<byte> bytes, int at)
    {
        return BinaryPrimitives.ReadInt32LittleEndian(bytes[at..]);
    }

    private static float Single(ReadOnlySpan<byte> bytes, int at)
    {
        return BinaryPrimitives.ReadSingleLittleEndian(bytes[at..]);
    }

    private static Vector3 Point(ReadOnlySpan<byte> bytes, int at)
    {
        return new Vector3(Single(bytes, at), Single(bytes, at + 4), Single(bytes, at + 8));
    }

    private static string Text(ReadOnlySpan<byte> field)
    {
        var end = field.IndexOf((byte)0);
        return Encoding.Latin1.GetString(end < 0 ? field : field[..end]);
    }

    private static bool Is(ReadOnlySpan<byte> bytes, int at, ReadOnlySpan<byte> tag)
    {
        return at >= 0 && at + ChunkHeader <= bytes.Length && bytes.Slice(at, 4).SequenceEqual(tag);
    }

    private InvalidDataException Failure(FormattableString text)
    {
        return new InvalidDataException(Name + ": " + text.ToString(CultureInfo.InvariantCulture));
    }

    private VanBurenSceneChunk Require(VanBurenSceneFile scene, string tag)
    {
        return scene.Find(tag) ?? throw Failure($"the scene has no {tag} chunk.");
    }

    /// <summary>The body offset and length of a chunk that must stand at an offset.</summary>
    private (int Body, int Length) Expect(ReadOnlySpan<byte> bytes, int at, ReadOnlySpan<byte> tag, int minimum)
    {
        if (!Is(bytes, at, tag))
        {
            throw Failure($"no {Encoding.ASCII.GetString(tag)} chunk at {at}.");
        }

        var length = Word(bytes, at + 4);
        if (length < minimum)
        {
            throw Failure($"the {Encoding.ASCII.GetString(tag)} chunk at {at} is {length} bytes long.");
        }

        return (at + ChunkHeader, length);
    }

    private void ReadMaterials(ReadOnlySpan<byte> bytes, VanBurenSceneChunk chunk)
    {
        var (count, at) = ReadCount(bytes, chunk);
        var materials = new List<VanBurenSceneMaterial>(count);
        for (var index = 0; index < count; index++)
        {
            var (body, length) = Expect(bytes, at, "MATR"u8, MaterialLength);
            var record = bytes.Slice(body, MaterialLength);
            materials.Add(new VanBurenSceneMaterial(Word(record, 0), Text(record.Slice(4, 64)),
                Text(record.Slice(0x58, 16)), Text(record.Slice(0x68, 32)), (uint)Word(record, 0xC0)));
            at = body + length;
        }

        Materials = materials;
    }

    private void ReadLights(ReadOnlySpan<byte> bytes, VanBurenSceneChunk chunk)
    {
        var (count, at) = ReadCount(bytes, chunk);
        var lights = new List<VanBurenSceneLight>(count);
        for (var index = 0; index < count; index++)
        {
            var (body, length) = Expect(bytes, at, "LGTR"u8, LightLength);
            // F3.exe takes 1 and 3 for a spot light; every light of the shipped scenes states 0 or 1.
            lights.Add(new VanBurenSceneLight(Word(bytes, body) is 1 or 3,
                (VanBurenLightFalloff)Math.Min((uint)Word(bytes, body + 4), 3), Point(bytes, body + 8),
                Point(bytes, body + 20), Point(bytes, body + 32), Single(bytes, body + 44), Single(bytes, body + 48),
                Single(bytes, body + 56), Single(bytes, body + 60)));
            at = body + length;
        }

        Lights = lights;
    }

    private (int Count, int At) ReadCount(ReadOnlySpan<byte> bytes, VanBurenSceneChunk chunk)
    {
        var (body, length) = Expect(bytes, chunk.Offset, "INFO"u8, 4);
        var count = Word(bytes, body);
        if (count < 0 || count > chunk.Length / ChunkHeader)
        {
            throw Failure($"the {chunk.Tag} chunk declares {count} records in {chunk.Length} bytes.");
        }

        return (count, body + length);
    }

    private void ReadTextureNames(ReadOnlySpan<byte> bytes, VanBurenSceneChunk chunk)
    {
        if (chunk.Length < 8)
        {
            throw Failure($"the TXTD chunk is {chunk.Length} bytes long.");
        }

        var textures = Word(bytes, chunk.Offset) - 1;
        var total = Word(bytes, chunk.Offset + 4) - 1;
        if (textures < 0 || total < textures || total > chunk.Length / ChunkHeader)
        {
            throw Failure($"the TXTD chunk declares {textures} textures among {total} names.");
        }

        var names = new List<string>(total);
        var at = chunk.Offset + 8;
        for (var index = 0; index < total; index++)
        {
            var (body, length) = Expect(bytes, at, "TXTR"u8, 0);
            names.Add(Text(bytes.Slice(body, length)));
            at = body + length;
        }

        TextureCount = textures;
        TextureNames = names;
    }

    private void ReadBuffers(ReadOnlySpan<byte> bytes, VanBurenSceneChunk chunk)
    {
        var count = Word(bytes, chunk.Offset);
        if (count < 0 || count > chunk.Length / ChunkHeader)
        {
            throw Failure($"the VTXD chunk declares {count} buffers in {chunk.Length} bytes.");
        }

        var buffers = new List<VanBurenSceneVertex[]>(count);
        var at = chunk.Offset + 4;
        for (var index = 0; index < count; index++)
        {
            var (body, length) = Expect(bytes, at, "VTXB"u8, 4);
            var vertices = Word(bytes, body);
            if (vertices < 0 || vertices > length / 12)
            {
                throw Failure($"vertex buffer {index} declares {vertices} vertices in {length} bytes.");
            }

            var position = Column(bytes, body + 4, "XYZ "u8, vertices, 12);
            var normal = Column(bytes, position + vertices * 12, "NRML"u8, vertices, 12);
            var color = Column(bytes, normal + vertices * 12, "DIFU"u8, vertices, 4);
            var texture = Column(bytes, color + vertices * 4, "TXUV"u8, vertices, 8);
            var light = Column(bytes, texture + vertices * 8, "LMUV"u8, vertices, 8);
            var buffer = new VanBurenSceneVertex[vertices];
            for (var vertex = 0; vertex < vertices; vertex++)
            {
                buffer[vertex] = new VanBurenSceneVertex(Point(bytes, position + vertex * 12),
                    Point(bytes, normal + vertex * 12), (uint)Word(bytes, color + vertex * 4),
                    new Vector2(Single(bytes, texture + vertex * 8), Single(bytes, texture + vertex * 8 + 4)),
                    new Vector2(Single(bytes, light + vertex * 8), Single(bytes, light + vertex * 8 + 4)));
            }

            buffers.Add(buffer);
            at = body + length;
        }

        Buffers = buffers;
    }

    /// <summary>The body offset of a vertex column, which must hold exactly one value a vertex.</summary>
    private int Column(ReadOnlySpan<byte> bytes, int at, ReadOnlySpan<byte> tag, int vertices, int stride)
    {
        var (body, length) = Expect(bytes, at, tag, 0);
        return length == (long)vertices * stride
            ? body
            : throw Failure(
                $"the {Encoding.ASCII.GetString(tag)} column at {at} is {length} bytes for {vertices} vertices.");
    }

    private void ReadTree(ReadOnlySpan<byte> bytes, int start)
    {
        foreach (var width in (ReadOnlySpan<int>)[1, 4])
        {
            var leaves = new List<VanBurenSceneLeaf>();
            var nodes = 0;
            if (TryWalk(bytes, start, width, leaves, ref nodes, 0) == bytes.Length)
            {
                FlagWidth = width;
                NodeCount = nodes;
                Leaves = leaves;
                Minimum = Point(bytes, start + 2 * ChunkHeader);
                Maximum = Point(bytes, start + 2 * ChunkHeader + 12);
                return;
            }
        }

        throw Failure($"the octree ends on the last byte with neither one nor four bytes a triangle.");
    }

    /// <summary>One node or leaf and everything below it; the offset after it, or -1 when it does not read.</summary>
    private static int TryWalk(ReadOnlySpan<byte> bytes, int at, int width, List<VanBurenSceneLeaf> leaves,
        ref int nodes, int depth)
    {
        var node = Is(bytes, at, "NODE"u8);
        if ((!node && !Is(bytes, at, "LEAF"u8)) || !Is(bytes, at + ChunkHeader, "INFO"u8) || depth > MaximumDepth)
        {
            return -1;
        }

        var info = at + 2 * ChunkHeader;
        var length = Word(bytes, at + ChunkHeader + 4);
        if (length < (node ? 64 : 32) || (long)info + length > bytes.Length)
        {
            return -1;
        }

        nodes++;
        var next = info + length;
        if (Is(bytes, next, "DBUG"u8))
        {
            next = Skip(bytes, next);
        }

        if (next >= 0 && Is(bytes, next, "IDXD"u8))
        {
            next = TryLeaf(bytes, next + ChunkHeader, info, width, leaves);
        }

        for (var child = 0; node && child < 8 && next >= 0; child++)
        {
            if (Word(bytes, info + 32 + child * 4) != 0)
            {
                next = TryWalk(bytes, next, width, leaves, ref nodes, depth + 1);
            }
        }

        return next;
    }

    private static int Skip(ReadOnlySpan<byte> bytes, int at)
    {
        var length = Word(bytes, at + 4);
        return length >= 0 && (long)at + ChunkHeader + length <= bytes.Length ? at + ChunkHeader + length : -1;
    }

    private static int TryLeaf(ReadOnlySpan<byte> bytes, int at, int info, int width, List<VanBurenSceneLeaf> leaves)
    {
        var flags = Is(bytes, at, "IDXS"u8) ? Skip(bytes, at) : -1;
        if (!Is(bytes, flags, "FLGS"u8))
        {
            return -1;
        }

        var triangles = Word(bytes, flags + 4);
        var end = flags + ChunkHeader + (long)triangles * width;
        if (triangles < 0 || end > bytes.Length)
        {
            return -1;
        }

        var words = MemoryMarshal.Cast<byte, ushort>(bytes[(at + ChunkHeader)..flags]);
        var indices = new List<ushort>(triangles * 3);
        var runs = new List<VanBurenSceneRun>();
        if (!TryRuns(words, indices, runs) || indices.Count != triangles * 3)
        {
            return -1;
        }

        var surface = new uint[triangles];
        for (var index = 0; index < triangles; index++)
        {
            var value = flags + ChunkHeader + index * width;
            surface[index] = width == 1 ? bytes[value] : (uint)Word(bytes, value);
        }

        leaves.Add(new VanBurenSceneLeaf(Point(bytes, info), Point(bytes, info + 12), Word(bytes, info + 24),
            [.. indices], surface, runs));
        return (int)end;
    }

    /// <summary>Splits a leaf's index words into runs; false when a nested count leaves its parent's.</summary>
    private static bool TryRuns(ReadOnlySpan<ushort> words, List<ushort> indices, List<VanBurenSceneRun> runs)
    {
        var at = 0;
        while (at < words.Length)
        {
            if (!TryGroup(words, at, words.Length, 0x8000, 0x7FFF, out var material, out var materialEnd))
            {
                return false;
            }

            at += 2;
            while (at < materialEnd)
            {
                if (!TryGroup(words, at, materialEnd, 0x4000, 0x3FFF, out var light, out var lightEnd))
                {
                    return false;
                }

                at += 2;
                while (at < lightEnd)
                {
                    var count = at + 1 < lightEnd ? words[at + 1] : -1;
                    var next = at + 2 + count + (count & 1);
                    if (count < 0 || count % 3 != 0 || next > lightEnd)
                    {
                        return false;
                    }

                    runs.Add(new VanBurenSceneRun(material, light, words[at], indices.Count, count));
                    foreach (var index in words.Slice(at + 2, count))
                    {
                        indices.Add(index);
                    }

                    at = next;
                }
            }
        }

        return true;
    }

    private static bool TryGroup(ReadOnlySpan<ushort> words, int at, int limit, int mark, int mask, out int value,
        out int end)
    {
        value = 0;
        end = 0;
        if (at + 1 >= limit || (words[at] & ~mask & 0xFFFF) != mark)
        {
            return false;
        }

        value = words[at] & mask;
        end = at + 2 + words[at + 1];
        return end <= limit;
    }

    private void RequireBox()
    {
        if (!(Minimum.X < Maximum.X && Minimum.Z < Maximum.Z && Minimum.Y <= Maximum.Y))
        {
            throw Failure($"the octree's box runs from {Minimum} to {Maximum}.");
        }
    }

    /// <summary>Every run names a material, a texture, a light map and vertices that exist.</summary>
    private void RequireReferences()
    {
        foreach (var leaf in Leaves)
        {
            if ((uint)leaf.Buffer >= (uint)Buffers.Count)
            {
                throw Failure($"a leaf names vertex buffer {leaf.Buffer} of {Buffers.Count}.");
            }

            var vertices = Buffers[leaf.Buffer].Length;
            if (Array.Exists(leaf.Indices, index => index >= vertices))
            {
                throw Failure($"a leaf names a vertex past the {vertices} of buffer {leaf.Buffer}.");
            }

            foreach (var run in leaf.Runs)
            {
                if (run.Material >= Materials.Count || run.Texture > TextureNames.Count ||
                    run.LightMap > TextureNames.Count - TextureCount)
                {
                    throw Failure(
                        $"a run names material {run.Material}, texture {run.Texture}, light map {run.LightMap}.");
                }
            }
        }
    }
}
