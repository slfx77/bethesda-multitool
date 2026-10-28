using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     How <see cref="ArenaSceneAssembler" /> lays each texture, as ACD.EXE lays it (investigator and verifier, 2026-10-09;
///     docs/formats/arena-texture-directions-20261009.md). Every check names corner texels (u = image column, v = image row)
///     at known corners of a 1-voxel level, whose voxel spans X 0 (west) to 128 (east) and Z 0 (north) to 128 (south), so
///     the mapping BMT drew before (columns east, rows south from the north-west corner on every horizontal face; edge
///     plates column 0 at the outward face's left on both copies; doors one plate through the voxel's middle) fails each.
///     Transparent walls, edge plates, doors and platform sides draw under their keyed record
///     (<see cref="ArenaSceneAssembler.KeyedRecordBase" /> + slot), palette index 0 transparent as ACD.EXE draws them.
/// </summary>
public sealed class ArenaSceneAssemblerTextureTests
{
    /// <summary>Slots: FLOOR 0, CEIL 1 (the *CEILING texture), CAP 2 (*BOXCAP 0), WALL 3, SIDE 4 (*BOXSIDE 0), DOOR 5.</summary>
    private const string InfText =
        "@FLOORS\r\nFLOOR.IMG\r\n*CEILING 100\r\nCEIL.IMG\r\n*BOXCAP 0\r\nCAP.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n" +
        "*BOXSIDE 0\r\nSIDE.IMG\r\nDOOR.IMG\r\n";

    private const int Ceil = 1;
    private const int Cap = 2;
    private const int Wall = 3;
    private const int Side = 4;
    private const int Door = 5;

    /// <summary>The record of a face drawn with palette index 0 transparent: transparent walls, edges, doors, platform sides.</summary>
    private static int Keyed(int slot) => ArenaSceneAssembler.KeyedRecordBase + slot;

    /// <summary>
    ///     A floor lays image rows WEST and columns SOUTH, texel (0, 0) at the north-east corner; the interior ceiling lays
    ///     the same mapping at the wall height.
    /// </summary>
    [Fact]
    public void FloorAndCeiling_LayRowsWestAndColumnsSouth_FromTheNorthEastCorner()
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(1, 1), ArenaMapKind.Interior);

        var floor = Assert.Single(ArenaAssemblyQuads.Of(assembly, 0));
        var ceiling = Assert.Single(ArenaAssemblyQuads.Of(assembly, Ceil));
        foreach (var (quad, y) in new[] { (floor, 0f), (ceiling, 100f) })
        {
            Assert.Equal(new Vector2(0, 0), ArenaAssemblyQuads.TexelAt(quad, 128, y, 0));
            Assert.Equal(new Vector2(0, 64), ArenaAssemblyQuads.TexelAt(quad, 0, y, 0));
            Assert.Equal(new Vector2(64, 0), ArenaAssemblyQuads.TexelAt(quad, 128, y, 128));
            Assert.Equal(new Vector2(64, 64), ArenaAssemblyQuads.TexelAt(quad, 0, y, 128));
        }
    }

    /// <summary>
    ///     A raised platform (interior h 2, t 3: 25 to 50): its top lays rows west and columns NORTH from the south-east
    ///     corner (the mirror of a floor); its underside draws the *BOXCAP texture two units above the bottom, laid as a
    ///     floor; the *CEILING texture appears only on the interior ceiling at 100; each side shows rows 32 to 48 (64 less the
    ///     16-row window less the 16-row offset), whatever the platform's height.
    /// </summary>
    [Fact]
    public void Platform_TopMirrored_UndersideInTheCapTexture_SidesInTheGamesRows()
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(1, 1, map1: [(0, 0, 0x1A00)]), ArenaMapKind.Interior);

        var caps = ArenaAssemblyQuads.Of(assembly, Cap);
        Assert.Equal(2, caps.Count);
        var top = Assert.Single(caps, static quad => quad.Corners.All(static p => MathF.Abs(p.Y - 50f) < 0.5f));
        Assert.Equal(new Vector2(64, 0), ArenaAssemblyQuads.TexelAt(top, 128, 50, 0));
        Assert.Equal(new Vector2(64, 64), ArenaAssemblyQuads.TexelAt(top, 0, 50, 0));
        Assert.Equal(new Vector2(0, 0), ArenaAssemblyQuads.TexelAt(top, 128, 50, 128));
        Assert.Equal(new Vector2(0, 64), ArenaAssemblyQuads.TexelAt(top, 0, 50, 128));
        var under = Assert.Single(caps, static quad => quad.Corners.All(static p => MathF.Abs(p.Y - 27f) < 0.5f));
        Assert.Equal(-Vector3.UnitY, under.Normal);
        Assert.Equal(new Vector2(0, 0), ArenaAssemblyQuads.TexelAt(under, 128, 27, 0));
        Assert.Equal(new Vector2(64, 64), ArenaAssemblyQuads.TexelAt(under, 0, 27, 128));
        Assert.All(ArenaAssemblyQuads.Of(assembly, Ceil), static quad => Assert.All(quad.Corners,
            static p => Assert.Equal(100f, p.Y)));

        Assert.Empty(ArenaAssemblyQuads.Of(assembly, Side));
        var sides = ArenaAssemblyQuads.Of(assembly, Keyed(Side));
        Assert.Equal(4, sides.Count);
        Assert.All(sides, static quad =>
        {
            for (var k = 0; k < 4; k++)
            {
                Assert.Equal(quad.Corners[k].Y > 40f ? 32f : 48f, quad.Texels[k].Y);
            }
        });
    }

    /// <summary>
    ///     The side window by world (0000:CE61..CEC6): an interior h 2 t 3 shows rows 32..48; a city h 4 t 7 (offset 36,
    ///     32 rows) starts at row -4, the window the game does not clamp; the wilderness h 2 t 3 (offset 20) rows 28..44.
    /// </summary>
    [Theory]
    [InlineData(0x1A00, ArenaMapKind.Interior, 32f, 48f)]
    [InlineData(0x3C00, ArenaMapKind.City, -4f, 28f)]
    [InlineData(0x1A00, ArenaMapKind.Wilderness, 28f, 44f)]
    [InlineData(0x0700, ArenaMapKind.City, 44f, 48f)]
    internal void RaisedPlatformSideRows_FollowTheGamesTables(int map1, ArenaMapKind kind, float top, float bottom)
    {
        Assert.Equal((top, bottom), ArenaSceneAssembler.RaisedPlatformSideRows((ushort)map1, kind));
    }

    /// <summary>
    ///     Edge plates (MAP1 0xA, orientation bits 6..7): image column 0 at the N plate's WEST end outside and its east end
    ///     inside (the view from rows south of it), at the W plate's SOUTH end on both sides, at the S plate's west end
    ///     outside and east end inside, at the E plate's NORTH end on both sides.
    /// </summary>
    [Theory]
    [InlineData(0xA004, 0f, 0f, -1f, 0f, 0f, 128f, 0f)]
    [InlineData(0xA044, -1f, 0f, 0f, 0f, 128f, 0f, 128f)]
    [InlineData(0xA084, 0f, 0f, 1f, 0f, 128f, 128f, 128f)]
    [InlineData(0xA0C4, 1f, 0f, 0f, 128f, 0f, 128f, 0f)]
    public void EdgePlates_PutColumnZeroWhereTheGameDoes(int map1, float nx, float ny, float nz, float outsideX,
        float outsideZ, float insideX, float insideZ)
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(1, 1, map1: [(0, 0, (ushort)map1)]), ArenaMapKind.Interior);
        var outward = new Vector3(nx, ny, nz);

        Assert.Empty(ArenaAssemblyQuads.Of(assembly, Wall));
        var quads = ArenaAssemblyQuads.Of(assembly, Keyed(Wall));
        Assert.Equal(2, quads.Count);
        var outside = Assert.Single(quads, quad => quad.Normal == outward);
        var inside = Assert.Single(quads, quad => quad.Normal == -outward);
        Assert.Equal(0f, ArenaAssemblyQuads.TexelAt(outside, outsideX, 0, outsideZ).X);
        Assert.Equal(0f, ArenaAssemblyQuads.TexelAt(inside, insideX, 0, insideZ).X);
    }

    /// <summary>
    ///     A closed door is the voxel's wall faces (here air to the east, a wall to the west): north, south and east faces on
    ///     the voxel's boundary, none toward the wall and no plate through the middle (BMT's former plate stood at X 192); its
    ///     north face carries column 0 at its east end, a solid wall's rule. A transparent wall (0x9) skips the face toward a
    ///     solid wall the same way.
    /// </summary>
    [Theory]
    [InlineData(0xB006)]
    [InlineData(0x9006)]
    public void DoorsAndTransparentWalls_AreWallFaces_SkippingASolidNeighbour(int map1)
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(3, 1, map1: [(1, 0, (ushort)map1), (2, 0, 0x0404)]),
            ArenaMapKind.Interior);

        Assert.Empty(ArenaAssemblyQuads.Of(assembly, Door));
        var faces = ArenaAssemblyQuads.Of(assembly, Keyed(Door));
        Assert.Equal(3, faces.Count);
        Assert.DoesNotContain(faces, static quad => quad.Corners.All(static p => MathF.Abs(p.X - 192f) < 0.5f));
        Assert.DoesNotContain(faces, static quad => quad.Corners.All(static p => MathF.Abs(p.X - 128f) < 0.5f));
        var north = Assert.Single(faces, static quad => quad.Normal == -Vector3.UnitZ);
        Assert.Equal(0f, ArenaAssemblyQuads.TexelAt(north, 256, 0, 0).X);
        Assert.Equal(64f, ArenaAssemblyQuads.TexelAt(north, 128, 0, 0).X);
    }

    /// <summary>
    ///     MAP2 storeys draw only outdoors, 99 units each from 99 up (a one-storey word: sides 99..198, a cap at 198 laid
    ///     as a cap), and take the word's low six bits.
    /// </summary>
    [Fact]
    public void Map2_DrawsOnlyOutdoors_In99UnitStoreys()
    {
        var planes = ArenaAssemblyQuads.Planes(1, 1, map2: [(0, 0, 0x0004)]);

        Assert.Empty(ArenaAssemblyQuads.Of(Assemble(planes, ArenaMapKind.Interior), Wall));
        var city = Assemble(planes, ArenaMapKind.City);
        var storey = ArenaAssemblyQuads.Of(city, Wall);
        Assert.Equal(4, storey.Count);
        Assert.Equal([99f, 198f], storey.SelectMany(static quad => quad.Corners).Select(static p => p.Y).Distinct()
            .Order().ToArray());
        var cap = Assert.Single(ArenaAssemblyQuads.Of(city, ArenaSceneAssembler.UndefinedRoofRecord));
        Assert.Equal(Vector3.UnitY, cap.Normal);
        Assert.Equal(new Vector2(64, 0), ArenaAssemblyQuads.TexelAt(cap, 128, 198, 0));
        Assert.Equal(4, ArenaSceneAssembler.Map2TextureId(0x0045));
        Assert.Equal((99f, 198f), Assert.NotNull(ArenaSceneAssembler.Map2Span(0x0004, ArenaMapKind.City)));
        Assert.Null(ArenaSceneAssembler.Map2Span(0x0004, ArenaMapKind.Interior));
    }

    /// <summary>A city's black roof keeps the cap geometry and orientation without using the wall's texture.</summary>
    [Fact]
    public void WallCap_IsLaidAsACap()
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(1, 1, map1: [(0, 0, 0x0404)]), ArenaMapKind.City);

        var cap = Assert.Single(ArenaAssemblyQuads.Of(assembly, ArenaSceneAssembler.UndefinedRoofRecord));
        Assert.Equal(4, ArenaAssemblyQuads.Of(assembly, Wall).Count);
        Assert.DoesNotContain(ArenaSceneAssembler.UndefinedRoofRecord, assembly.UsedSlots);
        Assert.Equal(Vector3.UnitY, cap.Normal);
        Assert.Equal(new Vector2(0, 0), ArenaAssemblyQuads.TexelAt(cap, 128, 100, 128));
        Assert.Equal(new Vector2(64, 64), ArenaAssemblyQuads.TexelAt(cap, 0, 100, 0));
    }

    /// <summary>
    ///     A word with bit 15 clear is a solid wall only when its WHOLE low and high bytes are equal (ACD.EXE 0000:CF20):
    ///     0x0080 and 0x7BFB (bit 7 of the low byte set, a *BOXCAP of 8 or more) are raised platforms, as retail BLANK.MIF
    ///     carries them, where a 7-bit compare called them walls.
    /// </summary>
    [Theory]
    [InlineData(0x0202, ArenaVoxelKind.Wall)]
    [InlineData(0x7B7B, ArenaVoxelKind.Wall)]
    [InlineData(0x0080, ArenaVoxelKind.RaisedPlatform)]
    [InlineData(0x7BFB, ArenaVoxelKind.RaisedPlatform)]
    [InlineData(0x1A00, ArenaVoxelKind.RaisedPlatform)]
    internal void Classify_ComparesWholeBytes(int map1, ArenaVoxelKind expected)
    {
        Assert.Equal(expected, ArenaSceneAssembler.Classify((ushort)map1));
    }

    private static ArenaSceneAssembly Assemble(ArenaLevelPlanes planes, ArenaMapKind kind)
    {
        return ArenaSceneAssembler.Assemble(planes,
            ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(InfText, "TEXTURES.INF")), kind, "TEXTURES");
    }
}
