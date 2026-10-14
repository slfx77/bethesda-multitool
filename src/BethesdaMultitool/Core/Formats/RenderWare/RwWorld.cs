using System.Numerics;

namespace BethesdaMultitool.Core.Formats.RenderWare;

/// <summary>The RenderWare 3.7 world flags a <see cref="RwWorld" /> header carries (public RenderWare layout).</summary>
internal static class RwWorldFlags
{
    /// <summary>The sectors' BINMESH splits are triangle strips.</summary>
    public const uint TriangleStrips = 0x01;

    /// <summary>The world is textured (one texture-coordinate set unless the count says otherwise).</summary>
    public const uint Textured = 0x04;

    /// <summary>Every vertex carries a prelit RGBA color.</summary>
    public const uint Prelit = 0x08;

    /// <summary>Every vertex carries a packed normal.</summary>
    public const uint Normals = 0x10;

    /// <summary>The world is lit by dynamic lights.</summary>
    public const uint Light = 0x20;

    /// <summary>A material's color multiplies its texture and vertex color.</summary>
    public const uint ModulateMaterialColor = 0x40;

    /// <summary>The world is textured with two texture-coordinate sets unless the count says otherwise.</summary>
    public const uint Textured2 = 0x80;

    /// <summary>The geometry is platform-native instanced data, not the plain arrays this reader decodes.</summary>
    public const uint Native = 0x0100_0000;

    /// <summary>The texture-coordinate set count, bits 16 to 23.</summary>
    /// <param name="flags">The header flags.</param>
    /// <returns>The count; when the field is zero, 2 for <see cref="Textured2" />, 1 for <see cref="Textured" />, else 0.</returns>
    public static int TexCoordSets(uint flags)
    {
        var count = (int)((flags >> 16) & 0xFF);
        if (count != 0)
        {
            return count;
        }

        if ((flags & Textured2) != 0)
        {
            return 2;
        }

        return (flags & Textured) != 0 ? 1 : 0;
    }
}

/// <summary>A material texture reference: its filter and addressing word, its name and its mask name.</summary>
/// <param name="FilterAddressing">
///     The raw word: low byte the RenderWare filter mode, bits 8 to 11 the U and 12 to 15 the V addressing mode (public
///     RenderWare layout); retail carries 0x11102, 0x1106 and 0x1104, and bit 16 is not read.
/// </param>
/// <param name="Name">The texture name, Latin-1, up to its NUL.</param>
/// <param name="MaskName">The mask name; empty on every retail material.</param>
internal sealed record RwWorldTexture(uint FilterAddressing, string Name, string MaskName)
{
    /// <summary>The RenderWare filter mode (1 nearest, 2 linear, 3 to 6 the mip-mapped modes).</summary>
    public int FilterMode => (int)(FilterAddressing & 0xFF);

    /// <summary>The U addressing mode (1 wrap, 2 mirror, 3 clamp, 4 border).</summary>
    public int AddressU => (int)((FilterAddressing >> 8) & 0xF);

    /// <summary>The V addressing mode.</summary>
    public int AddressV => (int)((FilterAddressing >> 12) & 0xF);
}

/// <summary>One world material: its 28-byte header and its optional texture.</summary>
/// <param name="Flags">The material flags word (0 on every retail material).</param>
/// <param name="Color">The material color, RGBA bytes.</param>
/// <param name="IsTextured">The header's textured word: nonzero exactly when a texture follows.</param>
/// <param name="Ambient">The ambient coefficient.</param>
/// <param name="Specular">The specular coefficient.</param>
/// <param name="Diffuse">The diffuse coefficient.</param>
/// <param name="Texture">The texture reference, or null.</param>
internal sealed record RwWorldMaterial(
    uint Flags,
    uint Color,
    int IsTextured,
    float Ambient,
    float Specular,
    float Diffuse,
    RwWorldTexture? Texture)
{
    /// <summary>The red component.</summary>
    public byte Red => (byte)(Color & 0xFF);

    /// <summary>The green component.</summary>
    public byte Green => (byte)((Color >> 8) & 0xFF);

    /// <summary>The blue component.</summary>
    public byte Blue => (byte)((Color >> 16) & 0xFF);

    /// <summary>The alpha component.</summary>
    public byte Alpha => (byte)(Color >> 24);
}

/// <summary>One triangle of an atomic sector: three vertex indices and a material index into the world's list.</summary>
/// <param name="A">The first corner.</param>
/// <param name="B">The second corner.</param>
/// <param name="C">The third corner.</param>
/// <param name="Material">The material, an index into <see cref="RwWorld.Materials" />.</param>
internal readonly record struct RwWorldTriangle(ushort A, ushort B, ushort C, ushort Material)
{
    /// <summary>Whether two corners repeat (39 retail list triangles do; they have no strip counterpart).</summary>
    public bool IsDegenerate => A == B || B == C || A == C;
}

/// <summary>One atomic sector of a world: its bounds, vertex arrays, triangles and BINMESH.</summary>
/// <param name="Ordinal">The sector's position in the depth-first, left-before-right walk of the sector tree.</param>
/// <param name="Inf">The sector's lower bounds corner.</param>
/// <param name="Sup">The sector's upper bounds corner.</param>
/// <param name="Positions">The vertex positions as stored.</param>
/// <param name="Normals">The packed normals divided by 127, or null when the world has none.</param>
/// <param name="Prelit">The prelit colors (RGBA, four bytes a vertex), or null when the world has none.</param>
/// <param name="TexCoords">One array per texture-coordinate set (u, v as stored; v = 0 is the raster's top row).</param>
/// <param name="Triangles">The triangle list.</param>
/// <param name="BinMesh">The BINMESH plugin the sector's extension carries, or null.</param>
/// <param name="ExtensionTypes">Every chunk type in the sector's extension, in stored order.</param>
internal sealed record RwWorldSector(
    int Ordinal,
    Vector3 Inf,
    Vector3 Sup,
    Vector3[] Positions,
    Vector3[]? Normals,
    byte[]? Prelit,
    IReadOnlyList<Vector2[]> TexCoords,
    RwWorldTriangle[] Triangles,
    RwBinMesh? BinMesh,
    IReadOnlyList<uint> ExtensionTypes);

/// <summary>
///     A RenderWare 3.7 world (<c>0x000B</c>) decoded by <see cref="RwWorldReader" />: the header, the material list and
///     every atomic sector, in stored coordinates.
/// </summary>
/// <param name="Flags">The header flags (<see cref="RwWorldFlags" />).</param>
/// <param name="RootIsSector">Whether the root is a single atomic sector (no plane).</param>
/// <param name="Inf">The world's lower bounds corner (the header's second vector).</param>
/// <param name="Sup">The world's upper bounds corner (the header's first vector).</param>
/// <param name="PlaneCount">The plane sectors in the tree.</param>
/// <param name="Materials">The world's material list, reuse resolved.</param>
/// <param name="Sectors">The atomic sectors in walk order.</param>
/// <param name="ExtensionTypes">Every chunk type in the world's own extension, or empty when it has none.</param>
internal sealed record RwWorld(
    uint Flags,
    bool RootIsSector,
    Vector3 Inf,
    Vector3 Sup,
    int PlaneCount,
    IReadOnlyList<RwWorldMaterial> Materials,
    IReadOnlyList<RwWorldSector> Sectors,
    IReadOnlyList<uint> ExtensionTypes)
{
    /// <summary>The triangles over every sector.</summary>
    public long TriangleCount => Sectors.Sum(static sector => (long)sector.Triangles.Length);

    /// <summary>The vertices over every sector.</summary>
    public long VertexCount => Sectors.Sum(static sector => (long)sector.Positions.Length);

    /// <summary>Whether any material names a texture (a world with none is drawn in material colors: a greybox).</summary>
    public bool HasTexturedMaterial => Materials.Any(static material => material.Texture is not null);
}
