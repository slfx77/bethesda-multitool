using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Arena;

/// <summary>
///     How <see cref="ArenaSceneAssembler" /> builds a chasm (<see cref="ArenaChasmSurfaces" />, read from ACD.EXE by the
///     chasm RE and its verifier, 2026-10-09): the pit's walls are the faces of the cells around it that are not chasms,
///     facing into it, from the floor down to the water line, texture row 0 two units above the floor (v = 0.64 texels a
///     unit: 1.28 at the floor, 19 at the WCAS water line 27.6875, 64 at a dry pit's 98); a wet or lava cell closes with
///     one surface quad at its water line, its texels the world position in native units; a dry cell with a dry-fill
///     quad at 98. Positions are read back in the document frame (<see cref="ArenaSceneUnits.FromAssembly" />: native
///     units, +X east, +Y up, +Z south), where column c of a W-wide level spans X 128 (W - c - 1) to 128 (W - c).
/// </summary>
public sealed class ArenaSceneAssemblerChasmTests
{
    private const string InfText =
        "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*DRYCHASM\r\nDRY.IMG\r\n*WETCHASM\r\nWET.IMG\r\n" +
        "*LAVACHASM\r\nLAVA.IMG\r\n";

    private static readonly ArenaChasmWaterLines Lines = new(27.6875f, 32.375f);

    /// <summary>
    ///     A wet chasm in the middle of a 3 x 3 interior: four walls, one on each neighbour's face toward it, each fronting
    ///     the pit, from the floor down to 27.6875 below it, v 1.28 at the floor and 19 at the bottom (the WCAS band's last
    ///     opaque texel row); one water quad at -27.6875 whose texels are its world X and Z.
    /// </summary>
    [Fact]
    public void WetChasm_WallsAreTheNeighboursFacesDownToTheWaterLine_AndTheSurfaceSitsThere()
    {
        var textures = Textures();
        var assembly = Assemble(3, 3, [(1, 1, 0x0D00)], ArenaMapKind.Interior, textures, Lines);

        var walls = Quads(assembly, textures.WetChasmIndex!.Value);
        Assert.Equal(4, walls.Count);
        Assert.Equal([(128f, 192f), (192f, 128f), (192f, 256f), (256f, 192f)],
            walls.Select(static quad => Center(quad.Corners)).Order().ToArray());
        foreach (var wall in walls)
        {
            AssertFrontsThePit(wall, new Vector2(192, 192));
            Assert.Equal([-27.6875f, 0f], wall.Corners.Select(static p => p.Y).Distinct().Order().ToArray());
            for (var k = 0; k < 4; k++)
            {
                Assert.Equal(wall.Corners[k].Y > -1f ? 1.28f : 19f, wall.Texels[k].Y, 4);
            }
        }

        var surface = Assert.Single(Quads(assembly, ArenaChasmSurfaces.WaterRecord));
        Assert.All(surface.Corners, static p => Assert.Equal(-27.6875f, p.Y));
        Assert.Equal(Vector3.UnitY, surface.Normal);
        for (var k = 0; k < 4; k++)
        {
            Assert.Equal(new Vector2(surface.Corners[k].X, surface.Corners[k].Z), surface.Texels[k]);
        }

        Assert.Equal(1, assembly.Census.WetChasms);
        Assert.Equal(1, assembly.Census.ChasmSurfaceQuads);
        Assert.Equal([ArenaChasmSurfaces.WaterRecord], assembly.UsedSurfaces.ToArray());
        Assert.DoesNotContain(ArenaChasmSurfaces.WaterRecord, assembly.UsedSlots);
    }

    /// <summary>
    ///     Two adjacent wet cells: six walls on the pit's border and none between the two chasm cells (the near miss, walls
    ///     on the chasm cells' own faces, would build eight and put two on X 256); each cell its own surface quad.
    /// </summary>
    [Fact]
    public void AdjacentChasms_ShareNoWall()
    {
        var textures = Textures();
        var assembly = Assemble(4, 3, [(1, 1, 0x0D00), (2, 1, 0x0D00)], ArenaMapKind.Interior, textures, Lines);

        var walls = Quads(assembly, textures.WetChasmIndex!.Value);
        Assert.Equal(6, walls.Count);
        Assert.DoesNotContain(walls, static quad => quad.Corners.All(static p => MathF.Abs(p.X - 256f) < 0.5f));
        Assert.Equal(2, Quads(assembly, ArenaChasmSurfaces.WaterRecord).Count);
    }

    /// <summary>
    ///     A dry pit: walls 98 deep whatever the water lines, v 1.28 to 64 (the whole texture below the +2 lip), and one
    ///     dry-fill quad at -98 facing up; no water or lava surface.
    /// </summary>
    [Fact]
    public void DryChasm_RunsTheFullDepth_AndClosesWithTheDryFill()
    {
        var textures = Textures();
        var assembly = Assemble(3, 3, [(1, 1, 0x0C00)], ArenaMapKind.Interior, textures, Lines);

        var walls = Quads(assembly, textures.DryChasmIndex!.Value);
        Assert.Equal(4, walls.Count);
        foreach (var wall in walls)
        {
            Assert.Equal([-98f, 0f], wall.Corners.Select(static p => p.Y).Distinct().Order().ToArray());
            Assert.Equal([1.28f, 64f], wall.Texels.Select(static t => MathF.Round(t.Y, 4)).Distinct().Order().ToArray());
        }

        var bottom = Assert.Single(Quads(assembly, ArenaChasmSurfaces.DryBottomRecord));
        Assert.All(bottom.Corners, static p => Assert.Equal(-98f, p.Y));
        Assert.Equal(Vector3.UnitY, bottom.Normal);
        Assert.Empty(Quads(assembly, ArenaChasmSurfaces.WaterRecord));
        Assert.Empty(Quads(assembly, ArenaChasmSurfaces.LavaRecord));
    }

    /// <summary>
    ///     An interior's lava ends at its own water line under the lava surface; in the wilderness the same lava cell draws
    ///     water (0000:A483) over its lava line; in a city the walls run 98 deep and the water lies there, whatever the wall
    ///     texture; with no water lines every wet wall runs its full depth.
    /// </summary>
    [Fact]
    public void Exteriors_DrawWater_AndACityRunsItsWallsFullDepth()
    {
        var textures = Textures();
        var interiorLava = Assemble(3, 3, [(1, 1, 0x0E00)], ArenaMapKind.Interior, textures, Lines);
        var wildLava = Assemble(3, 3, [(1, 1, 0x0E00)], ArenaMapKind.Wilderness, textures, Lines);
        var cityWater = Assemble(3, 3, [(1, 1, 0x0D00)], ArenaMapKind.City, textures, Lines);
        var noLines = Assemble(3, 3, [(1, 1, 0x0D00)], ArenaMapKind.Interior, textures, null);

        Assert.All(Assert.Single(Quads(interiorLava, ArenaChasmSurfaces.LavaRecord)).Corners,
            static p => Assert.Equal(-32.375f, p.Y));
        Assert.Empty(Quads(wildLava, ArenaChasmSurfaces.LavaRecord));
        Assert.All(Assert.Single(Quads(wildLava, ArenaChasmSurfaces.WaterRecord)).Corners,
            static p => Assert.Equal(-32.375f, p.Y));
        Assert.Equal(-32.375f, Quads(wildLava, textures.LavaChasmIndex!.Value).Min(static q => q.Corners.Min(p => p.Y)));
        Assert.All(Assert.Single(Quads(cityWater, ArenaChasmSurfaces.WaterRecord)).Corners,
            static p => Assert.Equal(-98f, p.Y));
        Assert.Equal(-98f, Quads(cityWater, textures.WetChasmIndex!.Value).Min(static q => q.Corners.Min(p => p.Y)));
        Assert.All(Assert.Single(Quads(noLines, ArenaChasmSurfaces.WaterRecord)).Corners,
            static p => Assert.Equal(-98f, p.Y));
    }

    private static ArenaInfVoxelTextures Textures()
    {
        return ArenaInfVoxelTextures.FromInf(ArenaInfFile.ParseText(InfText, "CHASM.INF"));
    }

    private static ArenaSceneAssembly Assemble(int width, int depth, (int Column, int Row, ushort Word)[] floors,
        ArenaMapKind kind, ArenaInfVoxelTextures textures, ArenaChasmWaterLines? waterLines)
    {
        var floor = new ushort[width * depth];
        foreach (var (column, row, word) in floors)
        {
            floor[column + row * width] = word;
        }

        return ArenaSceneAssembler.Assemble(new ArenaLevelPlanes(width, depth, floor, new ushort[width * depth],
            new ushort[width * depth]), textures, kind, "CHASM", waterLines: waterLines);
    }

    /// <summary>The quads of one record: corners in the document frame, texel coordinates, the document-frame normal.</summary>
    private static List<(Vector3[] Corners, Vector2[] Texels, Vector3 Normal)> Quads(ArenaSceneAssembly assembly,
        int record)
    {
        var quads = new List<(Vector3[] Corners, Vector2[] Texels, Vector3 Normal)>();
        foreach (var subMesh in assembly.Mesh.SubMeshes.Where(subMesh => subMesh.TextureRecord == record))
        {
            for (var start = 0; start < subMesh.Vertices.Count; start += 4)
            {
                var corners = Enumerable.Range(start, 4).Select(k => subMesh.Vertices[k]).ToArray();
                var normal = corners[0].Normal;
                quads.Add((corners.Select(static v => ArenaSceneUnits.FromAssembly(v.Position)).ToArray(),
                    corners.Select(static v => v.TexelUv).ToArray(), new Vector3(normal.X, -normal.Y, normal.Z)));
            }
        }

        return quads;
    }

    private static (float X, float Z) Center(Vector3[] corners)
    {
        return (corners.Average(static p => p.X), corners.Average(static p => p.Z));
    }

    /// <summary>A wall's normal points from its plane toward the pit's center, and its corners wind about that normal.</summary>
    private static void AssertFrontsThePit((Vector3[] Corners, Vector2[] Texels, Vector3 Normal) wall, Vector2 pit)
    {
        var (x, z) = Center(wall.Corners);
        Assert.True(Vector2.Dot(pit - new Vector2(x, z), new Vector2(wall.Normal.X, wall.Normal.Z)) > 0);
        var winding = Vector3.Cross(wall.Corners[1] - wall.Corners[0], wall.Corners[2] - wall.Corners[0]);
        Assert.True(Vector3.Dot(winding, wall.Normal) > 0);
    }
}
