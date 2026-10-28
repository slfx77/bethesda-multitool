using System.Globalization;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Rendering.TopDown;
using BethesdaMultitool.Core.Worlds.Arena;
using BethesdaMultitool.Tests.Core.Formats.Arena;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Arena;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     Arena's top view (<see cref="ArenaTopView" />, textured 2D maps design, section 2) over synthetic installs read by the
///     real scene reader (<see cref="ArenaTopViewTestData" />): the floor and cap orientations, the placement of every voxel
///     on its map block at every level, raised platforms, solid walls and their stand-in caps, the chasm surfaces, the
///     passages under interior walls, the coplanar tie, FLOR ids 0x0F to 0x1F and the census. Every case carries the near
///     miss it rules out.
/// </summary>
/// <remarks>
///     Pixel (px, py) of a voxel at 64 pixels a voxel counts from the voxel's west and north edges; a texel is (col, row),
///     row 0 the image's top row in file order (<see cref="ArenaSceneTestData.Dihedral" />). The fixture PAL.COL maps index
///     i to (i, 255 - i, i / 2), so a pixel's red byte is the texel's index.
/// </remarks>
public sealed class ArenaTopViewTests
{
    /// <summary>An .INF whose *BOXCAP 1 is CAP.IMG: FLOOR.IMG slot 0, WALL.IMG slot 1, CAP.IMG slot 2.</summary>
    private const string CapInf = "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*BOXCAP 1\r\nCAP.IMG\r\n";

    /// <summary>The fixture .INF made a fog interior by its *CEILING line (third number 1).</summary>
    private const string FogInf = "@FLOORS\r\n*CEILING 100 0 1\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*LEVELUP\r\nUP.IMG\r\n";

    /// <summary>An .INF with a wet chasm wall (WET.IMG, its water line 27.6875 below the floor).</summary>
    private const string ChasmInf = "@FLOORS\r\nFLOOR.IMG\r\n\r\n@WALLS\r\nWALL.IMG\r\n*WETCHASM\r\nWET.IMG\r\n";

    /// <summary>The floor rule (col, row) = (py, 63 - px): the axes swapped and the rows reversed.</summary>
    private static readonly (bool Swap, bool FlipColumn, bool FlipRow) FloorRule = (true, false, true);

    /// <summary>The cap rule (col, row) = (63 - py, 63 - px): the floor's picture mirrored north-south.</summary>
    private static readonly (bool Swap, bool FlipColumn, bool FlipRow) CapRule = (true, true, true);

    private static readonly bool[] Booleans = [false, true];

    /// <summary>
    ///     A floor lays its image as the caster reads it: (col, row) = (py, 63 - px) on all 4,096 pixels at 64 pixels a voxel,
    ///     while every other dihedral candidate matches at most 64. Near miss: the transposed floor (col, row) = (py, px)
    ///     matches none.
    /// </summary>
    [Fact]
    public async Task Floor_ShowsTheImageAsTheCasterReadsIt()
    {
        var companions = ArenaSceneTestData.Companions();
        companions["FLOOR.IMG"] = ArenaSceneTestData.Dihedral();
        var map = new ArenaSceneTestData.Map(1, 1);
        map.AddLevel().SetFloorVoxel(0, 0, 0x0000);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var matches = DihedralMatches(ArenaTopViewTestData.Block64(level.Set, 0, 0));

        Assert.Equal(64 * 64, matches[FloorRule]);
        Assert.All(matches.Where(static pair => pair.Key != FloorRule),
            static pair => Assert.InRange(pair.Value, 0, 64));
        Assert.Equal(0, matches[(true, false, false)]);
        Assert.Equal(1, level.Census.Floors);
    }

    /// <summary>
    ///     A raised platform's top is its *BOXCAP texture laid by the cap rule, (col, row) = (63 - py, 63 - px), above its
    ///     floor at the platform's top (6 units: interior height word 0, thickness word 24), with tie priority 1; the floor
    ///     rule matches no pixel of it.
    /// </summary>
    [Fact]
    public async Task PlatformTop_IsItsBoxCap_LaidByTheCapRule()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(CapInf);
        companions["CAP.IMG"] = ArenaSceneTestData.Dihedral();
        var map = new ArenaSceneTestData.Map(1, 1);
        map.AddLevel().SetMap1Voxel(0, 0, 0x0010);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var matches = DihedralMatches(ArenaTopViewTestData.Block64(level.Set, 0, 0));
        var top = Assert.NotNull(level.TopAt(0, 0));

        Assert.Equal(64 * 64, matches[CapRule]);
        Assert.Equal(0, matches[FloorRule]);
        Assert.Equal("CAP.IMG", top.Material);
        Assert.Equal(1, top.TiePriority);
        Assert.Equal(6, top.Height, 1e-4);
        Assert.Equal(1, level.Census.PlatformTops);
    }

    /// <summary>
    ///     A platform raised off the floor (height index 2: bottom 25, top 31) keeps only its top: its underside, the same
    ///     *BOXCAP texture two units above the bottom, faces down and is not kept. Near miss: a two-sided top view
    ///     (<see cref="TopDownBuildOptions.DrawsBothSides" />) keeps both quads of the material.
    /// </summary>
    [Fact]
    public async Task PlatformUnderside_IsNotDrawn()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(CapInf);
        companions["CAP.IMG"] = ArenaSceneTestData.Dihedral();
        var map = new ArenaSceneTestData.Map(1, 1);
        map.AddLevel().SetMap1Voxel(0, 0, 0x0210);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var twoSided = await ArenaTopViewTestData.BuildAsync(level.Document, level.Planes,
            ArenaTopView.Options(1, 1) with { DrawsBothSides = true });

        Assert.Equal(2L, level.Set.Census.Materials["CAP.IMG"].Triangles);
        Assert.Equal(31, Assert.NotNull(level.TopAt(0, 0)).Height, 1e-4);
        Assert.Equal(4L, twoSided.Census.Materials["CAP.IMG"].Triangles);
    }

    /// <summary>
    ///     Voxel (c, r) of a 3 x 2 level lands on map block (W - 1 - c, r) at every level from 128 pixels a voxel down to 1,
    ///     and <see cref="ArenaWorldFrame.VoxelCenter" /> is the center of that painted block. Each voxel's floor is its own
    ///     one-color image (10 (c + 3r + 1)). Near miss: the east-west mirrored map (the pre-2026-10-08 bug) shows voxel
    ///     (2, 0)'s 30 where voxel (0, 0)'s 10 belongs.
    /// </summary>
    [Fact]
    public async Task Voxels_LandOnTheirBlocks_AtEveryLevel()
    {
        const int width = 3;
        const int depth = 2;
        var companions = ArenaSceneTestData.Companions();
        var floors = new List<string>();
        for (var slot = 0; slot < width * depth; slot++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"F{slot}.IMG");
            floors.Add(name);
            companions[name] = ArenaSceneTestData.Solid((byte)(10 * (slot + 1)));
        }

        companions[ArenaSceneTestData.InfName] =
            ArenaSceneTestData.Inf("@FLOORS\r\n" + string.Join("\r\n", floors) + "\r\n\r\n@WALLS\r\nWALL.IMG\r\n");
        var map = new ArenaSceneTestData.Map(width, depth);
        var built = map.AddLevel();
        for (var row = 0; row < depth; row++)
        {
            for (var column = 0; column < width; column++)
            {
                built.SetFloorVoxel(column, row, (ushort)((column + width * row) << 8));
            }
        }

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);

        for (var scale = ArenaTopView.FinestPixelsPerVoxel; scale >= 1; scale /= 2)
        {
            var pixels = ArenaTopViewTestData.Render(level.Set, scale);
            var density = level.Set.Ladder.PixelsPerUnit(ArenaTopView.LevelOf(scale));
            for (var row = 0; row < depth; row++)
            {
                for (var column = 0; column < width; column++)
                {
                    var center = ArenaWorldFrame.VoxelCenter(width, column, row);
                    Assert.Equal((width - 1 - column + 0.5) * scale, center.X * density);
                    Assert.Equal((row + 0.5) * scale, center.Y * density);
                    var expected = (byte)(10 * (column + width * row + 1));
                    for (var y = row * scale; y < (row + 1) * scale; y++)
                    {
                        for (var x = (width - 1 - column) * scale; x < (width - column) * scale; x++)
                        {
                            Assert.Equal(expected, ArenaTopViewTestData.Channel(pixels, width * scale, x, y));
                        }
                    }
                }
            }
        }

        var at64 = ArenaTopViewTestData.Render(level.Set, 64);
        Assert.Equal(30, ArenaTopViewTestData.Channel(at64, width * 64, 32, 32));
        Assert.Equal(10, ArenaTopViewTestData.Channel(at64, width * 64, 160, 32));
    }

    /// <summary>
    ///     A solid wall in an interior that is not a fog interior builds neither a cap nor the floor under it, so the map
    ///     background shows (alpha 0) and the census counts it.
    /// </summary>
    [Fact]
    public async Task InteriorWall_ShowsTheBackground()
    {
        var map = new ArenaSceneTestData.Map(3, 1);
        map.AddLevel().SetFloorVoxel(0, 0, 0).SetMap1Voxel(1, 0, 0x0202);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), ArenaSceneTestData.Companions());
        var census = level.Census;

        Assert.Null(level.TopAt(1, 0));
        Assert.Equal(0, ArenaTopViewTestData.Channel(ArenaTopViewTestData.Block64(level.Set, 1, 0), 64, 32, 32, 3));
        Assert.Equal(1, census.Background);
        Assert.Equal(2, census.Floors);
        Assert.Equal(0, census.StandInCaps);
    }

    /// <summary>
    ///     A city wall with no MAP2 word above it shows an opaque black cap at the wall top and is counted as a stand-in.
    ///     Its wall texture must not leak onto the roof, and the black cap must not become a transparent hole.
    /// </summary>
    [Fact]
    public async Task CityWall_ShowsOpaqueBlackAsAStandInCap()
    {
        var companions = CityCompanions();
        companions["WALL.IMG"] = ArenaSceneTestData.Dihedral();
        var map = new ArenaSceneTestData.Map(3, 1);
        map.AddLevel(info: null).SetFloorVoxel(0, 0, 0).SetMap1Voxel(1, 0, 0x0202);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var top = Assert.NotNull(level.TopAt(1, 0));
        var census = level.Census;

        Assert.Equal(ArenaMapKind.City, level.Kind);
        Assert.Equal(ArenaSceneTextures.UndefinedRoofMaterialName, top.Material);
        Assert.Equal(100, top.Height, 1e-3);
        AssertOpaqueBlack(ArenaTopViewTestData.Block64(level.Set, 1, 0));
        Assert.Equal(1, census.CityWallCaps);
        Assert.Equal(1, census.StandInCaps);
        Assert.Equal(1, census.StandInsByKind()["city wall caps"]);
    }

    /// <summary>A fog interior (ELDEN1.INF, MURK1.INF) caps its walls; the census counts the stand-in.</summary>
    [Fact]
    public async Task FogInteriorWall_ShowsTheCap()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(FogInf);
        var map = new ArenaSceneTestData.Map(3, 1);
        map.AddLevel().SetFloorVoxel(0, 0, 0).SetMap1Voxel(1, 0, 0x0202);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var top = Assert.NotNull(level.TopAt(1, 0));

        Assert.Equal(ArenaSceneTextures.UndefinedRoofMaterialName, top.Material);
        AssertOpaqueBlack(ArenaTopViewTestData.Block64(level.Set, 1, 0));
        Assert.Equal(100, top.Height, 1e-3);
        Assert.Equal(1, level.Census.FogInteriorWallCaps);
        Assert.Equal(0, level.Census.Background);
    }

    /// <summary>
    ///     A MAP2 word above a city wall builds its storeys and an opaque black cap at 99 (stories + 1);
    ///     the wall itself is then not capped.
    /// </summary>
    [Fact]
    public async Task Map2AboveACityWall_ShowsTheStoryCap()
    {
        var map = new ArenaSceneTestData.Map(3, 1);
        var built = map.AddLevel(info: null).SetFloorVoxel(0, 0, 0).SetMap1Voxel(1, 0, 0x0202);
        built.Map2 = new ushort[3];
        built.Map2[1] = 0x0003;

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), CityCompanions());
        var top = Assert.NotNull(level.TopAt(1, 0));

        Assert.Equal(ArenaSceneTextures.UndefinedRoofMaterialName, top.Material);
        AssertOpaqueBlack(ArenaTopViewTestData.Block64(level.Set, 1, 0));
        Assert.Equal(198, top.Height, 1e-3);
        Assert.Equal(1, level.Census.StoryCaps);
        Assert.Equal(0, level.Census.CityWallCaps);
    }

    /// <summary>Every roof pixel is black and opaque, independently of the fixture palette and wall image.</summary>
    private static void AssertOpaqueBlack(byte[] pixels)
    {
        for (var i = 0; i < pixels.Length; i += 4)
        {
            Assert.Equal(0, pixels[i]);
            Assert.Equal(0, pixels[i + 1]);
            Assert.Equal(0, pixels[i + 2]);
            Assert.Equal(255, pixels[i + 3]);
        }
    }

    /// <summary>
    ///     A MAP2 word whose texture byte is 0 above a city wall builds no storey, and the wall under a MAP2 word builds no
    ///     cap, so the background shows (today's 3D, finding 2).
    /// </summary>
    [Fact]
    public async Task ZeroTextureMap2AboveACityWall_ShowsTheBackground()
    {
        var map = new ArenaSceneTestData.Map(3, 1);
        var built = map.AddLevel(info: null).SetFloorVoxel(0, 0, 0).SetMap1Voxel(1, 0, 0x0202);
        built.Map2 = new ushort[3];
        built.Map2[1] = 0x0080;

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), CityCompanions());

        Assert.Null(level.TopAt(1, 0));
        Assert.Equal(1, level.Census.Background);
        Assert.Equal(0, level.Census.StandInCaps);
    }

    /// <summary>An interior draws no MAP2 (only outdoors does): a MAP2 word over an interior floor leaves the floor on top.</summary>
    [Fact]
    public async Task Map2InAnInterior_IsNotDrawn()
    {
        var map = new ArenaSceneTestData.Map(3, 1);
        var built = map.AddLevel().SetFloorVoxel(0, 0, 0);
        built.Map2 = new ushort[3];
        built.Map2[1] = 0x0003;

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), ArenaSceneTestData.Companions());
        var top = Assert.NotNull(level.TopAt(1, 0));

        Assert.Equal("FLOOR.IMG", top.Material);
        Assert.Equal(0, top.Height, 1e-6);
        Assert.Equal(0, level.Census.StoryCaps);
    }

    /// <summary>
    ///     Water is mapped in world space at map (x, y) = document (X, Z): at 128 pixels a voxel pixel (i, j) shows the crop
    ///     texel (M(i, 320), M(j, 37)), rows 36 to 72 of WATERANI.RCI's frame 0, M the mirrored repeat; at 64 each pixel is
    ///     the 2 x 2 reduction of those four. Near misses: rows 0 to 36 of the frame, and the westward native x
    ///     (M(383 - i, 320) on this 3-voxel-wide level), each differ.
    /// </summary>
    [Fact]
    public async Task Water_IsMappedInWorldSpace_FromTheCropRows()
    {
        var companions = CityCompanions();
        companions[ArenaChasmSurfaces.WaterFileName] = ArenaTopViewTestData.Rci();
        var map = new ArenaSceneTestData.Map(3, 2);
        var built = map.AddLevel(info: null);
        for (var row = 0; row < 2; row++)
        {
            for (var column = 0; column < 3; column++)
            {
                built.SetFloorVoxel(column, row, 0x0D00);
            }
        }

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var finest = ArenaTopViewTestData.Render(level.Set, 128);
        const int width = 384;
        const int height = 256;
        var expected = new byte[width * height];
        var mismatches = 0;
        var rowsFromZero = 0;
        var westward = 0;
        for (var j = 0; j < height; j++)
        {
            for (var i = 0; i < width; i++)
            {
                var column = ArenaTopViewTestData.Mirrored(i, 320);
                var row = ArenaTopViewTestData.Mirrored(j, 37);
                var actual = ArenaTopViewTestData.Channel(finest, width, i, j);
                expected[j * width + i] = ArenaTopViewTestData.RciTexel(column, ArenaChasmSurfaces.CropFirstRow + row);
                mismatches += actual == expected[j * width + i] ? 0 : 1;
                rowsFromZero += actual == ArenaTopViewTestData.RciTexel(column, row) ? 0 : 1;
                westward += actual == ArenaTopViewTestData.RciTexel(ArenaTopViewTestData.Mirrored(width - 1 - i, 320),
                    ArenaChasmSurfaces.CropFirstRow + row)
                    ? 0
                    : 1;
            }
        }

        Assert.Equal(0, mismatches);
        Assert.True(rowsFromZero > width * height / 2, "rows 0 to 36 should differ almost everywhere");
        Assert.True(westward > width * height / 2, "the westward native x should differ almost everywhere");

        var half = ArenaTopViewTestData.Render(level.Set, 64);
        for (var j = 0; j < height / 2; j++)
        {
            for (var i = 0; i < width / 2; i++)
            {
                var sum = expected[2 * j * width + 2 * i] + expected[2 * j * width + 2 * i + 1] +
                          expected[(2 * j + 1) * width + 2 * i] + expected[(2 * j + 1) * width + 2 * i + 1];
                Assert.Equal((byte)((sum + 2) >> 2), ArenaTopViewTestData.Channel(half, width / 2, i, j));
            }
        }

        Assert.Equal(6, level.Census.Water);
    }

    /// <summary>
    ///     A lava chasm (0x0E) is lava in an interior and water outdoors (ACD.EXE picks the water in every exterior), each on
    ///     its own material, and the census names it so.
    /// </summary>
    [Fact]
    public async Task LavaChasm_IsLavaIndoors_AndWaterOutdoors()
    {
        var interiorCompanions = ArenaSceneTestData.Companions();
        interiorCompanions[ArenaChasmSurfaces.LavaFileName] = ArenaTopViewTestData.Rci();
        var interiorMap = new ArenaSceneTestData.Map(1, 1);
        interiorMap.AddLevel().SetFloorVoxel(0, 0, 0x0E00);
        var cityCompanions = CityCompanions();
        cityCompanions[ArenaChasmSurfaces.WaterFileName] = ArenaTopViewTestData.Rci();
        var cityMap = new ArenaSceneTestData.Map(1, 1);
        cityMap.AddLevel(info: null).SetFloorVoxel(0, 0, 0x0E00);

        var interior = await ArenaTopViewTestData.BuildMifAsync(interiorMap.Build(), interiorCompanions);
        var city = await ArenaTopViewTestData.BuildMifAsync(cityMap.Build(), cityCompanions);

        Assert.Equal(ArenaSceneTextures.LavaMaterialName, Assert.NotNull(interior.TopAt(0, 0)).Material);
        Assert.Equal(1, interior.Census.Lava);
        Assert.Equal(ArenaSceneTextures.WaterMaterialName, Assert.NotNull(city.TopAt(0, 0)).Material);
        Assert.Equal(1, city.Census.Water);
    }

    /// <summary>
    ///     A dry chasm (0x0C) is the dry fill, PAL.COL entry 0x70 = (112, 143, 56) in the fixture palette, in a city as in an
    ///     interior. Near miss: "any chasm outdoors is water" would show the water in the city.
    /// </summary>
    [Fact]
    public async Task DryChasm_IsTheDryFill_InEveryWorld()
    {
        var cityCompanions = CityCompanions();
        cityCompanions[ArenaChasmSurfaces.WaterFileName] = ArenaTopViewTestData.Rci();
        var cityMap = new ArenaSceneTestData.Map(1, 1);
        cityMap.AddLevel(info: null).SetFloorVoxel(0, 0, 0x0C00);
        var interiorMap = new ArenaSceneTestData.Map(1, 1);
        interiorMap.AddLevel().SetFloorVoxel(0, 0, 0x0C00);

        var city = await ArenaTopViewTestData.BuildMifAsync(cityMap.Build(), cityCompanions);
        var interior = await ArenaTopViewTestData.BuildMifAsync(interiorMap.Build(), ArenaSceneTestData.Companions());
        var block = ArenaTopViewTestData.Block64(city.Set, 0, 0);

        ArenaTopViewTestData.BuiltLevel[] levels = [city, interior];
        foreach (var level in levels)
        {
            var top = Assert.NotNull(level.TopAt(0, 0));
            Assert.Equal(ArenaSceneTextures.DryFillMaterialName, top.Material);
            Assert.Equal(-ArenaChasmSurfaces.PitWallDepth, top.Height, 1e-3);
            Assert.Equal(1, level.Census.DryFills);
            Assert.Equal(0, level.Census.Water);
        }

        Assert.Equal(((byte)112, (byte)143, (byte)56, (byte)255), (ArenaTopViewTestData.Channel(block, 64, 10, 20),
            ArenaTopViewTestData.Channel(block, 64, 10, 20, 1), ArenaTopViewTestData.Channel(block, 64, 10, 20, 2),
            ArenaTopViewTestData.Channel(block, 64, 10, 20, 3)));
    }

    /// <summary>
    ///     F1, M2D-1: a chasm under a solid wall of a non-fog interior shows its water (the passage the walker swims through),
    ///     and the outline set strokes that wall's faces toward every neighbor that is not a solid wall (north, west and
    ///     south here: one open polyline). The wall beside it over a floor stays background. Near miss: v1's keep-filter
    ///     would leave the passage as background too (2, not 1).
    /// </summary>
    [Fact]
    public async Task Passage_ShowsItsWater_AndIsOutlined()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaSceneTestData.InfName] = ArenaSceneTestData.Inf(ChasmInf);
        companions["WET.IMG"] = ArenaChasmSurfacesTests.Band(19);
        companions[ArenaChasmSurfaces.WaterFileName] = ArenaTopViewTestData.Rci();
        var map = new ArenaSceneTestData.Map(3, 3);
        map.AddLevel().SetFloorVoxel(1, 1, 0x0D00).SetMap1Voxel(1, 1, 0x0202).SetMap1Voxel(0, 1, 0x0202);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var census = level.Census;
        var walls = ArenaThinWalls.Build(level.Planes, level.Kind, false);

        var top = Assert.NotNull(level.TopAt(1, 1));
        Assert.Equal(ArenaSceneTextures.WaterMaterialName, top.Material);
        Assert.Equal(-27.6875, top.Height, 1e-3);
        Assert.Equal(1, census.PassageWater);
        Assert.Equal(1, census.Background);
        Assert.Equal(7, census.Floors);
        Assert.Equal("1 background, 1 passage voxel(s), 0 stand-in cap(s)", census.Describe());
        Assert.Equal(3, walls.OutlineSegments);
        var outline = Assert.Single(walls.Outlines);
        Assert.Equal(MapShapeKind.Polyline, outline.Kind);
        Assert.Equal(4, outline.Points.Count);
    }

    /// <summary>
    ///     F7, FR3: a wilderness platform of height index 0 with the zero thickness word lies at the floor's height, and its
    ///     top wins the tie by priority. Precondition: the floor's primitive comes before the top's in the document (slot 0
    ///     before the *BOXCAP slot 2), so document order alone would show the floor. Near miss: without the tie priority the
    ///     floor shows.
    /// </summary>
    [Fact]
    public async Task CoplanarPlatformTop_BeatsTheFloor_ByPriority()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaTopViewTestData.WildernessInfName] = ArenaSceneTestData.Inf(CapInf);
        companions["FLOOR.IMG"] = ArenaSceneTestData.ColumnCoded();
        companions["CAP.IMG"] = ArenaSceneTestData.Dihedral();
        var floor = new ushort[ArenaRmdFile.VoxelsPerLayer];
        var map1 = new ushort[ArenaRmdFile.VoxelsPerLayer];
        map1[5 + 5 * ArenaRmdFile.Width] = 0x0010;
        var chunk = ArenaSceneTestData.RawRmd(floor, map1, new ushort[ArenaRmdFile.VoxelsPerLayer]);

        var level = await ArenaTopViewTestData.BuildRmdAsync(chunk, "WILD001.RMD", companions);
        var primitives = level.Document.Meshes.SelectMany(static mesh => mesh.Primitives)
            .Select(primitive => level.Document.Materials[primitive.MaterialIndex ?? 0].Name).ToList();
        var top = Assert.NotNull(level.TopAt(5, 5));
        var orderOnly = await ArenaTopViewTestData.BuildAsync(level.Document, level.Planes,
            ArenaTopView.Options(level.Planes.Width, level.Planes.Depth) with { TiePriority = null });

        Assert.True(primitives.IndexOf("FLOOR.IMG") < primitives.IndexOf("CAP.IMG"),
            "the floor's primitive must come first, or document order could not fail");
        Assert.Equal("CAP.IMG", top.Material);
        Assert.Equal(0, top.Height, 1e-6);
        Assert.Equal(1, top.TiePriority);
        Assert.Equal(64 * 64, DihedralMatches(ArenaTopViewTestData.Block64(level.Set, 5, 5))[CapRule]);
        Assert.Equal(1, level.Census.PlatformTops);
        Assert.Equal("FLOOR.IMG", Assert.NotNull(orderOnly.TopAt(ArenaWorldFrame.VoxelCenter(64, 5, 5))).Material);
    }

    /// <summary>
    ///     FR6: a FLOR id from 0x0F to 0x1F under air draws a floor from the slot <c>ResolveIndex</c> gives it (slot 15 of a
    ///     16-floor .INF here), in the 3D document and the top view alike (today's behavior, finding 11). Near miss:
    ///     ACD.EXE's caster skips ids 0x0C to 0x1F, so the background would show; this pins the divergence.
    /// </summary>
    [Fact]
    public async Task FloorId0x0F_DrawsTheFloorItsSlotResolves()
    {
        var companions = ArenaSceneTestData.Companions();
        var floors = new List<string>();
        for (var slot = 0; slot < 16; slot++)
        {
            var name = string.Create(CultureInfo.InvariantCulture, $"G{slot}.IMG");
            floors.Add(name);
            companions[name] = ArenaSceneTestData.Solid((byte)(100 + slot));
        }

        companions[ArenaSceneTestData.InfName] =
            ArenaSceneTestData.Inf("@FLOORS\r\n" + string.Join("\r\n", floors) + "\r\n\r\n@WALLS\r\nWALL.IMG\r\n");
        var map = new ArenaSceneTestData.Map(3, 1);
        map.AddLevel().SetFloorVoxel(1, 0, 0x0F00);

        var level = await ArenaTopViewTestData.BuildMifAsync(map.Build(), companions);
        var top = Assert.NotNull(level.TopAt(1, 0));

        Assert.Equal("G15.IMG", top.Material);
        Assert.Contains(level.Document.Materials, static material => material.Name == "G15.IMG");
        Assert.Equal(115, ArenaTopViewTestData.Channel(ArenaTopViewTestData.Block64(level.Set, 1, 0), 64, 7, 9));
        Assert.Equal(0, level.Census.Background);
        Assert.Equal(3, level.Census.Floors);
    }

    /// <summary>The fixture companions with the city .INF (TCN.INF, the fixture text) beside TEST.INF.</summary>
    private static Dictionary<string, byte[]> CityCompanions()
    {
        var companions = ArenaSceneTestData.Companions();
        companions[ArenaTopViewTestData.CityInfName] = ArenaSceneTestData.Inf();
        return companions;
    }

    /// <summary>
    ///     How many of a 64 x 64 block's pixels show <see cref="ArenaSceneTestData.Dihedral" /> through each of the eight
    ///     pixel-to-texel maps: (a, b) = swap ? (py, px) : (px, py), col = a or 63 - a, row = b or 63 - b.
    /// </summary>
    private static Dictionary<(bool Swap, bool FlipColumn, bool FlipRow), int> DihedralMatches(byte[] block)
    {
        var matches = new Dictionary<(bool Swap, bool FlipColumn, bool FlipRow), int>();
        foreach (var swap in Booleans)
        {
            foreach (var flipColumn in Booleans)
            {
                foreach (var flipRow in Booleans)
                {
                    matches[(swap, flipColumn, flipRow)] = Count(block, swap, flipColumn, flipRow);
                }
            }
        }

        return matches;
    }

    private static int Count(byte[] block, bool swap, bool flipColumn, bool flipRow)
    {
        var count = 0;
        for (var py = 0; py < 64; py++)
        {
            for (var px = 0; px < 64; px++)
            {
                var (a, b) = swap ? (py, px) : (px, py);
                var column = flipColumn ? 63 - a : a;
                var row = flipRow ? 63 - b : b;
                if (ArenaTopViewTestData.Channel(block, 64, px, py) == ArenaSceneTestData.DihedralTexel(column, row))
                {
                    count++;
                }
            }
        }

        return count;
    }
}
