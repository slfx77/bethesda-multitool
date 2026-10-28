using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     How <see cref="ArenaSceneAssembler" /> says each quad is lit (<see cref="ArenaSceneAssembly.QuadLights" />, palette
///     light adoption 7.2; review A2-T1), on the face kinds the solid-wall test does not reach: a chasm's walls and surface,
///     an edge plate, a raised platform's sides, top and underside, a door and a MAP2 storey with its cap.
/// </summary>
/// <remarks>
///     The expected codes and planes are restated from docs/formats/arena-light-and-walk-20261010.md section 1.4 and
///     docs/formats/arena-orientation-20261007.md, not from the production code: native x runs west from the east edge, z
///     south from the north edge, 128 a voxel; voxel (c, r) has its north face at z 128 r (code 0), its west face at x
///     128 (c + 1) (code 1), its south face at z 128 (r + 1) (code 2) and its east face at x 128 c (code 3). A chasm's
///     walls are its NEIGHBORS' faces toward the pit, drawn by the floor pass; edge plates and diagonals never flag an inner
///     side (0000:B6AB); platform tops and MAP2 caps are never shaded (0000:8AF2); a platform's underside is lit by the floor
///     function (Inferred).
/// </remarks>
public sealed class ArenaSceneAssemblerLightTests
{
    /// <summary>Slots: FLOOR 0, CEIL 1, CAP 2 (*BOXCAP 0), WALL 3, SIDE 4 (*BOXSIDE 0), DOOR 5, then the wet chasm.</summary>
    private const string InfText =
        "@FLOORS\r\nFLOOR.IMG\r\n*CEILING 100\r\nCEIL.IMG\r\n*BOXCAP 0\r\nCAP.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n" +
        "*BOXSIDE 0\r\nSIDE.IMG\r\nDOOR.IMG\r\n*WETCHASM\r\nWET.IMG\r\n";

    private const int Floor = 0;
    private const int Ceil = 1;
    private const int Cap = 2;
    private const int Wall = 3;
    private const int Side = 4;
    private const int Door = 5;

    private static readonly ArenaChasmWaterLines Lines = new(27.6875f, 32.375f);

    /// <summary>
    ///     A wet chasm at (1, 1) of a 3 x 3 interior: its four walls are pit walls carrying the NEIGHBOR's face code and
    ///     plane (the north neighbor's south face 2 at z 128, the south neighbor's north face 0 at z 256, the east
    ///     neighbor's west face 1 at x 128, the west neighbor's east face 3 at x 256); its water is a surface; the floors
    ///     and the interior ceiling take the floor function. ⛔ Near miss: the pit voxel's own faces, (0, 128), (1, 256),
    ///     (2, 256), (3, 128), the same planes under the opposite codes, which put every light on the wrong side.
    /// </summary>
    [Fact]
    public void ChasmWalls_CarryTheNeighborsFaceCode_AndTheSurfaceIsASurface()
    {
        var textures = Textures();
        var assembly = Assemble(ArenaAssemblyQuads.Planes(3, 3, floor: [(1, 1, 0x0D00)]), ArenaMapKind.Interior,
            textures);

        var walls = Lights(assembly, textures.WetChasmIndex!.Value);
        Assert.Equal(4, walls.Count);
        Assert.All(walls, static wall => Assert.Equal(ArenaQuadLightKind.PitWall, wall.Light.Kind));
        var pairs = walls.Select(static wall => (wall.Light.Side, wall.Light.Plane)).ToHashSet();
        (int, int)[] neighbors = [Face(2, 1, 0), Face(0, 1, 2), Face(1, 0, 1), Face(3, 2, 1)];
        (int, int)[] own = [Face(0, 1, 1), Face(1, 1, 1), Face(2, 1, 1), Face(3, 1, 1)];
        Assert.True(pairs.SetEquals(neighbors), string.Join(", ", pairs));
        Assert.False(own.ToHashSet().SetEquals(neighbors));
        Assert.Equal(ArenaSceneLightGroup.PitWall, ArenaScenePaletteLight.GroupOf(ArenaQuadLightKind.PitWall));

        var water = Assert.Single(Lights(assembly, ArenaChasmSurfaces.WaterRecord));
        Assert.Equal(ArenaQuadLight.Of(ArenaQuadLightKind.Surface), water.Light);
        Assert.Equal(ArenaSceneLightGroup.Surface, ArenaScenePaletteLight.GroupOf(ArenaQuadLightKind.Surface));
        Assert.All(Lights(assembly, Floor), static floor => Assert.Equal(ArenaQuadLightKind.Floor, floor.Light.Kind));
        Assert.NotEmpty(Lights(assembly, Ceil));
        Assert.All(Lights(assembly, Ceil), static ceiling => Assert.Equal(ArenaQuadLightKind.Floor, ceiling.Light.Kind));
    }

    /// <summary>
    ///     An edge plate (0xA004, the north plate) is two plates, outside and inside, neither flagging an inner side (side
    ///     -1, plane 0), drawn by the wall program. ⛔ Near miss: a plate carrying its voxel's north code, (0, 0).
    /// </summary>
    [Fact]
    public void EdgePlates_FlagNoInnerSide()
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(1, 1, map1: [(0, 0, 0xA004)]), ArenaMapKind.Interior,
            Textures());

        var plates = Lights(assembly, Keyed(Wall));
        Assert.Equal(2, plates.Count);
        Assert.All(plates, static plate => Assert.Equal(ArenaQuadLight.Of(ArenaQuadLightKind.Plate), plate.Light));
        Assert.DoesNotContain(plates, static plate => plate.Light.Side == 0);
        Assert.Equal(ArenaSceneLightGroup.Wall, ArenaScenePaletteLight.GroupOf(ArenaQuadLightKind.Plate));
    }

    /// <summary>
    ///     A raised platform (0x1A00, interior h 2 t 3) at (0, 0): its four sides are walls with the voxel's own codes and
    ///     planes; its top is a cap; its underside, drawn with the *BOXCAP texture two units above the bottom, takes the floor
    ///     function. ⛔ Near miss: the underside read as a cap (the record is the same, only the face differs).
    /// </summary>
    [Fact]
    public void Platform_SidesAreWalls_TopIsACap_UndersideTakesTheFloorFunction()
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(1, 1, map1: [(0, 0, 0x1A00)]), ArenaMapKind.Interior,
            Textures());

        var sides = Lights(assembly, Keyed(Side));
        Assert.Equal(4, sides.Count);
        Assert.All(sides, static side => Assert.Equal(ArenaQuadLightKind.Wall, side.Light.Kind));
        Assert.True(sides.Select(static side => (side.Light.Side, side.Light.Plane)).ToHashSet()
            .SetEquals([Face(0, 0, 0), Face(1, 0, 0), Face(2, 0, 0), Face(3, 0, 0)]));
        var caps = Lights(assembly, Cap);
        Assert.Equal(2, caps.Count);
        Assert.Equal(ArenaQuadLightKind.Cap, Assert.Single(caps, static cap => cap.Normal.Y > 0f).Light.Kind);
        Assert.Equal(ArenaQuadLightKind.Floor, Assert.Single(caps, static cap => cap.Normal.Y < 0f).Light.Kind);
        Assert.Equal(ArenaSceneLightGroup.Cap, ArenaScenePaletteLight.GroupOf(ArenaQuadLightKind.Cap));
    }

    /// <summary>
    ///     A closed door (0xB006) at (1, 0) of a 3 x 1 interior, a wall at (2, 0): its three shown faces are walls with the
    ///     door voxel's codes and planes, north (0, 0), south (2, 128) and east (3, 128), none toward the wall (1, 256).
    /// </summary>
    [Fact]
    public void Door_FacesAreWallsWithTheirCodes()
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(3, 1, map1: [(1, 0, 0xB006), (2, 0, 0x0404)]),
            ArenaMapKind.Interior, Textures());

        var faces = Lights(assembly, Keyed(Door));
        Assert.All(faces, static face => Assert.Equal(ArenaQuadLightKind.Wall, face.Light.Kind));
        Assert.True(faces.Select(static face => (face.Light.Side, face.Light.Plane)).ToHashSet()
            .SetEquals([Face(0, 1, 0), Face(2, 1, 0), Face(3, 1, 0)]), string.Join(", ", faces.Select(static f => f.Light)));
    }

    /// <summary>
    ///     A one-storey MAP2 word (0x0004) in a city: the storey's four sides are walls with the voxel's codes and planes,
    ///     and its undefined roof is a cap. ⛔ Near miss: the storey read as plates (side -1, no inner side).
    /// </summary>
    [Fact]
    public void Map2Storey_IsWalls_ItsRoofACap()
    {
        var assembly = Assemble(ArenaAssemblyQuads.Planes(1, 1, map2: [(0, 0, 0x0004)]), ArenaMapKind.City, Textures());

        var storey = Lights(assembly, Wall);
        Assert.Equal(4, storey.Count);
        Assert.True(storey.Select(static face => (face.Light.Side, face.Light.Plane)).ToHashSet()
            .SetEquals([Face(0, 0, 0), Face(1, 0, 0), Face(2, 0, 0), Face(3, 0, 0)]));
        Assert.Equal(ArenaQuadLightKind.Cap,
            Assert.Single(Lights(assembly, ArenaSceneAssembler.UndefinedRoofRecord)).Light.Kind);
    }

    /// <summary>A face code and its plane for voxel (column, row) (see the type remarks).</summary>
    private static (int Side, int Plane) Face(int code, int column, int row)
    {
        return code switch
        {
            0 => (0, 128 * row),
            1 => (1, 128 * (column + 1)),
            2 => (2, 128 * (row + 1)),
            _ => (3, 128 * column)
        };
    }

    /// <summary>The record of a face drawn with palette index 0 transparent.</summary>
    private static int Keyed(int slot)
    {
        return ArenaSceneAssembler.KeyedRecordBase + slot;
    }

    /// <summary>Every quad of one record with its document-frame normal and its light, in sub-mesh and quad order.</summary>
    private static List<(Vector3 Normal, ArenaQuadLight Light)> Lights(ArenaSceneAssembly assembly, int record)
    {
        Assert.Equal(assembly.Mesh.SubMeshes.Count, assembly.QuadLights.Count);
        var lights = new List<(Vector3 Normal, ArenaQuadLight Light)>();
        for (var index = 0; index < assembly.Mesh.SubMeshes.Count; index++)
        {
            var subMesh = assembly.Mesh.SubMeshes[index];
            if (subMesh.TextureRecord != record)
            {
                continue;
            }

            var quadLights = assembly.QuadLights[index];
            Assert.Equal(subMesh.Vertices.Count / 4, quadLights.Count);
            for (var quad = 0; quad < quadLights.Count; quad++)
            {
                var normal = subMesh.Vertices[quad * 4].Normal;
                lights.Add((new Vector3(normal.X, -normal.Y, normal.Z), quadLights[quad]));
            }
        }

        return lights;
    }

    private static ArenaInfVoxelTextures Textures()
    {
        return ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(InfText, "LIGHTS.INF"));
    }

    private static ArenaSceneAssembly Assemble(ArenaLevelPlanes planes, ArenaMapKind kind, ArenaInfVoxelTextures textures)
    {
        return ArenaSceneAssembler.Assemble(planes, textures, kind, "LIGHTS", waterLines: Lines);
    }
}
