using System.Numerics;
using BethesdaMultitool.Core.Formats.RenderWare;
using Xunit;
using static BethesdaMultitool.Tests.Core.Formats.Travels.OblivionPspFixtures;

namespace BethesdaMultitool.Tests.Core.Formats.RenderWare;

/// <summary>
///     Synthetic vectors for <see cref="RwWorldReader" />: a textured, prelit world with a plane over two atomic sectors and a
///     greybox world with one, written from the census layout by <c>OblivionPspFixtures</c>, and the near misses the census
///     reports measured on retail (a stride 4 bytes off, u16 BINMESH indices, strips read as lists, reversed winding), each
///     of which must refuse the world.
/// </summary>
public sealed class RwWorldReaderTests
{
    private static readonly string[] TextureNames = ["rock", "moss"];

    /// <summary>
    ///     The textured world reads whole: header flags and bounds, the two materials and their textures (filter word and
    ///     name), the plane, both sectors in left-then-right order with positions, normals divided by 127, prelit bytes,
    ///     texture coordinates and triangles, and each BINMESH.
    /// </summary>
    [Fact]
    public void TexturedWorld_ReadsHeaderMaterialsAndSectors()
    {
        var world = RwWorldReader.TryRead(TexturedWorld(), out var error);

        Assert.Null(error);
        Assert.NotNull(world);
        Assert.Equal(TexturedFlags, world.Flags);
        Assert.False(world.RootIsSector);
        Assert.Equal(Vector3.Zero, world.Inf);
        Assert.Equal(new Vector3(8, 2, 4), world.Sup);
        Assert.Equal(1, world.PlaneCount);
        Assert.Equal(4L, world.TriangleCount);
        Assert.Equal(8L, world.VertexCount);
        Assert.True(world.HasTexturedMaterial);
        Assert.Equal(TextureNames, world.Materials.Select(static material => material.Texture!.Name));
        Assert.Equal(0x11102u, world.Materials[0].Texture!.FilterAddressing);
        Assert.Equal(2, world.Materials[0].Texture!.FilterMode);
        Assert.Equal(1, world.Materials[0].Texture!.AddressU);
        Assert.Equal(1, world.Materials[0].Texture!.AddressV);
        Assert.Equal(string.Empty, world.Materials[0].Texture!.MaskName);
        Assert.Equal(1, world.Materials[0].IsTextured);
        Assert.Equal(255, world.Materials[0].Alpha);

        Assert.Equal(2, world.Sectors.Count);
        var left = world.Sectors[0];
        var right = world.Sectors[1];
        Assert.Equal(0, left.Ordinal);
        Assert.Equal(new Vector3(0, 0, 4), left.Positions[3]);
        Assert.Equal(new Vector3(8, 2, 4), right.Positions[2]);
        Assert.Equal(Vector3.UnitY, left.Normals![0]);
        Assert.Equal(new byte[] { 0xFF, 0x80, 0x40, 0xFF }, left.Prelit!.AsSpan(0, 4).ToArray());
        Assert.Single(left.TexCoords);
        Assert.Equal(new Vector2(1, 1), left.TexCoords[0][2]);
        Assert.Equal(new RwWorldTriangle(0, 3, 2, 0), left.Triangles[0]);
        Assert.Equal(new RwWorldTriangle(0, 2, 1, 1), right.Triangles[1]);
        Assert.NotNull(left.BinMesh);
        Assert.True(left.BinMesh.IsTriangleStrip);
        Assert.Contains(RwChunk.BinMeshPlugin, left.ExtensionTypes);
    }

    /// <summary>
    ///     The greybox world reads with a single-sector root, normals but no prelight and no texture-coordinate set, and its
    ///     one untextured material keeps its color.
    /// </summary>
    [Fact]
    public void GreyboxWorld_ReadsASingleSectorRootWithoutTexture()
    {
        var world = RwWorldReader.TryRead(GreyboxWorld(), out var error);

        Assert.Null(error);
        Assert.NotNull(world);
        Assert.True(world.RootIsSector);
        Assert.Equal(0, world.PlaneCount);
        Assert.False(world.HasTexturedMaterial);
        var material = Assert.Single(world.Materials);
        Assert.Null(material.Texture);
        Assert.Equal(new byte[] { 100, 150, 200, 255 },
            new[] { material.Red, material.Green, material.Blue, material.Alpha });
        var sector = Assert.Single(world.Sectors);
        Assert.Null(sector.Prelit);
        Assert.Empty(sector.TexCoords);
        Assert.NotNull(sector.Normals);
    }

    /// <summary>
    ///     Near misses, each refusing the world: four extra bytes per vertex (the stride rule), u16 BINMESH indices (the
    ///     plugin no longer tiles), the strip read as a triangle list (flag 0: the list it spells is not the sector's),
    ///     the strip 3, 0, 2, 1 (the same triangles with every winding flipped), a header triangle count the tree does not hold,
    ///     the native-data flag (refused with its reason), and splits naming the wrong material.
    /// </summary>
    [Fact]
    public void NearMisses_AreRefused()
    {
        Assert.Contains("does not tile", Refusal(TexturedWorld(extraBytesPerVertex: 4)), StringComparison.Ordinal);
        Assert.Contains("BINMESH that does not tile", Refusal(TexturedWorld(static material => U16BinMesh(material))),
            StringComparison.Ordinal);
        Assert.Contains("do not reproduce", Refusal(TexturedWorld(static material => BinMesh(0, (material, QuadStrip)))),
            StringComparison.Ordinal);
        Assert.Contains("do not reproduce",
            Refusal(TexturedWorld(static material => BinMesh(1, (material, [3, 0, 2, 1])))),
            StringComparison.Ordinal);
        Assert.Contains("header counts", Refusal(TexturedWorld(declaredTriangles: 5)), StringComparison.Ordinal);
        Assert.Contains("native", Refusal(TexturedWorld(flags: TexturedFlags | RwWorldFlags.Native)),
            StringComparison.Ordinal);
        Assert.Contains("BINMESH", Refusal(TexturedWorld(static material => BinMesh(1, (material + 1, QuadStrip)))),
            StringComparison.Ordinal);
    }

    /// <summary>
    ///     The self-check itself: the strip's alternating rule reproduces the list, a list-shaped BINMESH of the same
    ///     triangles in any rotation agrees, degenerate list triangles are left out, and an index past the sector refuses.
    /// </summary>
    [Fact]
    public void StripsAgree_FollowsTheAlternatingRule()
    {
        var list = new[] { new RwWorldTriangle(0, 3, 2, 0), new RwWorldTriangle(0, 2, 1, 0) };
        var withDegenerate = list.Append(new RwWorldTriangle(1, 1, 2, 0)).ToArray();

        Assert.True(RwWorldReader.StripsAgree(Parse(BinMesh(1, (0, QuadStrip))), list, 4));
        Assert.True(RwWorldReader.StripsAgree(Parse(BinMesh(1, (0, QuadStrip))), withDegenerate, 4));
        Assert.True(RwWorldReader.StripsAgree(Parse(BinMesh(0, (0, [3, 2, 0, 2, 1, 0]))), list, 4));
        Assert.False(RwWorldReader.StripsAgree(Parse(BinMesh(0, (0, [0, 2, 3, 0, 1, 2]))), list, 4));
        Assert.False(RwWorldReader.StripsAgree(Parse(BinMesh(1, (0, QuadStrip))), list, 3));
    }

    /// <summary>A material list may reuse an earlier material: the reused entry is the same material.</summary>
    [Fact]
    public void MaterialList_ResolvesReuse()
    {
        var header = Concat(I32(2), I32(-1), I32(0));
        var materials = Parent(0x0008, Chunk(0x0001, header), Material(GreyboxColor, null));
        var root = Atomic(GreyboxFlags, Quad(0, 6, 0, 3), [(0, 3, 2, 1), (0, 2, 1, 1)], BinMesh(1, (1, QuadStrip)));
        var data = World(GreyboxFlags, true, 2, 4, 0, 1, Vector3.Zero, new Vector3(6, 0, 3), materials, root);

        var world = RwWorldReader.TryRead(data, out var error);

        Assert.Null(error);
        Assert.NotNull(world);
        Assert.Equal(2, world.Materials.Count);
        Assert.Same(world.Materials[0], world.Materials[1]);
    }

    /// <summary>
    ///     A material window base near int.MaxValue: the u16 index plus the base passes int.MaxValue, which int arithmetic
    ///     would wrap to a negative index that an upper-bound check alone lets through and a narrowing cast then hides.
    /// </summary>
    [Fact]
    public void MaterialWindowBase_PastIntRange_IsRefused()
    {
        var header = Concat(I32(2), I32(-1), I32(-1));
        var materials = Parent(0x0008, Chunk(0x0001, header), Material(GreyboxColor, null), Material(GreyboxColor, null));
        var root = Atomic(GreyboxFlags, Quad(0, 6, 0, 3), [(0, 3, 2, 2), (0, 2, 1, 2)], BinMesh(1, (2, QuadStrip)),
            windowBase: int.MaxValue - 1);
        var data = World(GreyboxFlags, true, 2, 4, 0, 1, Vector3.Zero, new Vector3(6, 0, 3), materials, root);

        Assert.Contains("outside the sector and the world", Refusal(data), StringComparison.Ordinal);
    }

    private static string Refusal(byte[] data)
    {
        Assert.Null(RwWorldReader.TryRead(data, out var error));
        Assert.NotNull(error);
        return error;
    }

    private static RwBinMesh Parse(byte[] chunk)
    {
        var mesh = RwBinMesh.TryParse(chunk.AsSpan(12));
        Assert.NotNull(mesh);
        return mesh;
    }

    /// <summary>A BINMESH whose indices are written as u16 (the near miss the census measured: tiles 0 nonempty sectors).</summary>
    private static byte[] U16BinMesh(uint material)
    {
        var indices = QuadStrip.SelectMany(static index => new[] { (byte)index, (byte)0 }).ToArray();
        return Chunk(0x050E, Concat(U32(1), U32(1), U32(4), U32(4), U32(material), indices));
    }
}
