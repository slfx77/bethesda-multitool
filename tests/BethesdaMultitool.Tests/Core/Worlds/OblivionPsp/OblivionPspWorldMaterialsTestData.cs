using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Worlds.OblivionPsp;

/// <summary>
///     A synthetic Oblivion PSP UMD tree for the world materials and lights (<c>PSP_GAME\USRDIR\GR.ARC</c>, written by
///     <c>OblivionPspFixtures</c> from the census layouts and by this class's own 32 x 32 RGBA8888 raster writer; no
///     production writer involved).
/// </summary>
/// <remarks>
///     <para>
///         <c>Glow</c>: a textured, prelit, modulating world (flags 0x4001007D), one atomic sector of six quads, quad q at x
///         10q to 10q + 4 with material q, every prelit (255, 128, 64, 255) but quad 5's alpha 200; one ambient world light
///         (30, 30, 30). Materials: 0 <c>rock</c>, 1 <c>fringe</c> (its material word 0x1106), 2 <c>fence</c>, 3
///         <c>deep</c>, 4 <c>rock</c> with alpha 127, 5 <c>rock</c>. Rasters: <c>rock</c> the fixtures' 16 x 16 opaque
///         raster (word 0x1102); <c>fringe</c>, <c>fence</c> and <c>deep</c> 32 x 32 mipmapped (format 0x8000) with 6
///         stored levels: <c>fringe</c> word 0x1103, level 0 alpha 0 left of x 16 and 255 right of it, level 1 alpha 128;
///         <c>fence</c> the same pixels with word 0x1102; <c>deep</c> word 0x1104, levels 0 and 1 binary, level 2 alpha 128.
///     </para>
///     <para>
///         <c>Dusk</c>: a greybox world (0x40000071), a plane on X over two sectors, a ground quad x 0 to 4 and one x 100 to
///         104, both material 0 (102, 102, 102, 255); a point world light at (2, 5, 2), radius 10, white, and an
///         atomics-only ambient light (255, 255, 255). Both packs' lights are in the original layout.
///     </para>
///     <para>
///         <see cref="CreateAprilInstall" /> is a pack of its own, as a 2007-4-27 build is: <c>April</c>, the fixtures'
///         greybox world and one light in the 2007-4-27 layout, an ambient world light (40, 40, 40); and <c>Quiet</c>, the
///         same greybox world with no light entity at all, whose layout only the pack can tell.
///     </para>
/// </remarks>
internal static class OblivionPspWorldMaterialsTestData
{
    /// <summary>The prelit alpha of Glow's quad 5.</summary>
    public const byte FifthQuadAlpha = 200;

    private const string AreaPath = @"oblivion\design\work\studioprojects\zones\Test\";

    private static readonly byte[] GlowAmbient = [30, 30, 30, 255];

    private static readonly byte[] White = [255, 255, 255, 255];

    private static readonly byte[] AprilAmbient = [40, 40, 40, 255];

    private static readonly byte[] ParamSfo = [0x00, 0x50, 0x53, 0x46];

    /// <summary>Writes the install of Glow and Dusk (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateInstall()
    {
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", ParamSfo);
        install.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("Glow", Glow()), ("Dusk", Dusk())));
        return install;
    }

    /// <summary>Writes the 2007-4-27 install of April and Quiet (see the type remarks).</summary>
    /// <returns>The install, which the caller disposes.</returns>
    public static OblivionPspWorldTestData.Install CreateAprilInstall()
    {
        var install = new OblivionPspWorldTestData.Install();
        install.Write("PSP_GAME/PARAM.SFO", ParamSfo);
        install.Write("PSP_GAME/USRDIR/GR.ARC", Pack(("April", April()), ("Quiet", Quiet())));
        return install;
    }

    /// <summary>A light entity: its color, its <c>CBaseLight</c> commands and a placement at a position.</summary>
    public static byte[] Light(Vector3 position, byte[]? color, params (uint Index, byte[] Data)[] commands)
    {
        var sections = new List<byte[]>();
        if (color is not null)
        {
            sections.Add(Section("CColorLight", (0u, color)));
        }

        sections.Add(Section("CBaseLight", commands));
        sections.Add(Place(Placement(position)));
        return Entity("CColorLight", Guid.NewGuid(), 0, sections.ToArray());
    }

    /// <summary>
    ///     A 32 x 32 RGBA8888 raster with six stored levels (linear rows, swizzle word 0), white texels whose alpha
    ///     <paramref name="alpha" /> gives per (level, x).
    /// </summary>
    public static byte[] MipRaster(string name, uint formatWord, uint filterWord, Func<int, int, byte> alpha)
    {
        var header = new byte[0xAC];
        BinaryPrimitives.WriteUInt32LittleEndian(header, formatWord);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(4), 32u | (32u << 16));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x5C), 3);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x68), filterWord);
        Encoding.Latin1.GetBytes(name).CopyTo(header, 0x6C);
        var levels = new List<byte[]> { header };
        for (var level = 0; level < 6; level++)
        {
            var size = 32 >> level;
            var pitch = Math.Max(16, size * 4);
            var pixels = new byte[pitch * size];
            for (var y = 0; y < size; y++)
            {
                for (var x = 0; x < size; x++)
                {
                    var offset = y * pitch + x * 4;
                    pixels[offset] = 255;
                    pixels[offset + 1] = 255;
                    pixels[offset + 2] = 255;
                    pixels[offset + 3] = alpha(level, x);
                }
            }

            levels.Add(pixels);
        }

        return Concat(levels.ToArray());
    }

    /// <summary>A texture dictionary of the given raster structures.</summary>
    public static byte[] DictionaryOf(params byte[][] rasters)
    {
        var natives = rasters.Select(static raster => Parent(0x0015, Chunk(0x0001, raster), Chunk(0x0003, [])));
        return Parent(0x0016, new[] { Chunk(0x0001, U32((9u << 16) | (uint)rasters.Length)) }.Concat(natives)
            .Append(Chunk(0x0003, [])).ToArray());
    }

    /// <summary>
    ///     Fringe's and fence's alpha: level 0 is 0 left of x 16 and 255 right of it (binary), level 1 is 128 (partial),
    ///     every lower level 255.
    /// </summary>
    public static byte FringeAlpha(int level, int x)
    {
        return level switch
        {
            0 => x < 16 ? (byte)0 : byte.MaxValue,
            1 => (byte)128,
            _ => byte.MaxValue
        };
    }

    /// <summary>Deep's alpha: levels 0 and 1 binary (0 left of x 4), level 2 partial (128), every lower level 255.</summary>
    public static byte DeepAlpha(int level, int x)
    {
        return level switch
        {
            0 or 1 => x < 4 ? (byte)0 : byte.MaxValue,
            2 => (byte)128,
            _ => byte.MaxValue
        };
    }

    private static byte[] Glow()
    {
        var world = new Guid("50000000-0000-0000-0000-000000000001");
        var vertices = new List<Vertex>();
        var triangles = new List<(ushort, ushort, ushort, ushort)>();
        var splits = new List<(uint Material, uint[] Indices)>();
        for (var quad = 0; quad < 6; quad++)
        {
            var first = (ushort)vertices.Count;
            foreach (var vertex in Quad(10 * quad, 10 * quad + 4, 0, 4))
            {
                vertices.Add(quad == 5
                    ? vertex with { Prelit = (DefaultPrelit & 0x00FFFFFFu) | ((uint)FifthQuadAlpha << 24) }
                    : vertex);
            }

            var material = (ushort)quad;
            triangles.Add((first, (ushort)(first + 3), (ushort)(first + 2), material));
            triangles.Add((first, (ushort)(first + 2), (ushort)(first + 1), material));
            splits.Add((material, QuadStrip.Select(index => index + first).ToArray()));
        }

        var root = Atomic(TexturedFlags, vertices.ToArray(), triangles.ToArray(), BinMesh(1, splits.ToArray()));
        var materials = MaterialList(Material(0xFFFFFFFF, "rock"), Material(0xFFFFFFFF, "fringe", 0x1106),
            Material(0xFFFFFFFF, "fence"), Material(0xFFFFFFFF, "deep", 0x1104), Material(0x7FFFFFFF, "rock"),
            Material(0xFFFFFFFF, "rock"));
        var bsp = World(TexturedFlags, true, 12, 24, 0, 1, Vector3.Zero, new Vector3(54, 0, 4), materials, root);
        var textures = DictionaryOf(Raster("rock", OblivionPspWorldTestData.Clut),
            MipRaster("fringe", 0x8000, 0x1103, FringeAlpha), MipRaster("fence", 0x8000, 0x1102, FringeAlpha),
            MipRaster("deep", 0x8000, 0x1104, DeepAlpha));
        return Concat(
            Registry(("CZone", 1), ("CColorLight", 1)),
            Resource(string.Empty, Guid.NewGuid(), "rwID_TEXDICTIONARY", AreaPath + @"Glow\x.txd", textures),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"Glow\Build Output\PSP\w.bsp", bsp),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))),
            Light(Vector3.Zero, GlowAmbient, (0u, U32(2)), (1u, F32(45)), (2u, F32(1000)), (3u, U32(2))));
    }

    private static byte[] Dusk()
    {
        var world = new Guid("60000000-0000-0000-0000-000000000001");
        var left = Atomic(GreyboxFlags, Quad(0, 4, 0, 4), QuadTriangles(0), BinMesh(1, (0, QuadStrip)));
        var right = Atomic(GreyboxFlags, Quad(100, 104, 0, 4), QuadTriangles(0), BinMesh(1, (0, QuadStrip)));
        var bsp = World(GreyboxFlags, false, 4, 8, 1, 2, Vector3.Zero, new Vector3(104, 0, 4),
            MaterialList(Material(0xFF666666, null)), PlaneX(50, left, right));
        return Concat(
            Registry(("CZone", 1), ("CColorLight", 2)),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"Dusk\Build Output\PSP\w.bsp", bsp),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))),
            Light(new Vector3(2, 5, 2), null, (0u, U32(3)), (1u, F32(45)), (2u, F32(10)), (3u, U32(2))),
            Light(Vector3.Zero, White, (0u, U32(2)), (1u, F32(45)), (2u, F32(1000)), (3u, U32(1))));
    }

    private static byte[] April()
    {
        var world = new Guid("70000000-0000-0000-0000-000000000001");
        return Concat(
            Registry(("CZone", 1), ("CColorLight", 1)),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"April\Build Output\PSP\w.bsp", GreyboxWorld()),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))),
            Light(Vector3.Zero, AprilAmbient, (0u, Padded(string.Empty)), (1u, U32(2)), (2u, F32(45)),
                (3u, F32(100)), (4u, U32(0)), (5u, U32(1))));
    }

    private static byte[] Quiet()
    {
        var world = new Guid("80000000-0000-0000-0000-000000000001");
        return Concat(
            Registry(("CZone", 1)),
            Resource(string.Empty, world, "rwID_WORLD", AreaPath + @"Quiet\Build Output\PSP\w.bsp", GreyboxWorld()),
            Entity("CZone", Guid.NewGuid(), 0, Attach(world), Place(Placement(Vector3.Zero))));
    }
}
