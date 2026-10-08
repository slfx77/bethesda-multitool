using System.Numerics;
using BethesdaMultitool.Core.Formats.Tactics;
using BethesdaMultitool.Core.Worlds.Tactics;
using BethesdaMultitool.Tests.Core.Formats.Tactics;
using Slfx77.Multitool.Core.Maps;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Tactics;

/// <summary>
///     The frame of a Fallout Tactics mission map, pinned against values computed by hand from BOS.exe's projection
///     (screen x = 6 (x - z), screen y = round-half-even(-3 x - 3 z - 7.5 y)): the projection of tile and entity points, the
///     region lattice and region centers, a zone's floor face, and the lattice height.
/// </summary>
public sealed class TacticsWorldFrameTests
{
    /// <summary>The rich world's region lattice: four column edges' worth of x lines then the two z lines (hand-computed).</summary>
    private static readonly MapPoint[][] RichLattice =
    [
        [new MapPoint(0, -960), new MapPoint(-1536, -1728)],
        [new MapPoint(1536, -1728), new MapPoint(0, -2496)],
        [new MapPoint(3072, -2496), new MapPoint(1536, -3264)],
        [new MapPoint(4608, -3264), new MapPoint(3072, -4032)],
        [new MapPoint(6144, -4032), new MapPoint(4608, -4800)],
        [new MapPoint(0, -960), new MapPoint(6144, -4032)],
        [new MapPoint(-1536, -1728), new MapPoint(4608, -4800)]
    ];

    /// <summary>The builder's zone's floor face, corner by corner (hand-computed).</summary>
    private static readonly MapPoint[] GuardHouseFloor =
        [new MapPoint(-522, -3608), new MapPoint(-366, -3686), new MapPoint(-480, -3742), new MapPoint(-636, -3664)];

    /// <summary>
    ///     Tile points land where BOS.exe draws them, with the half rounded to even: (0, 127, 0) at (0, -952) (-952.5 rounds
    ///     up), (6, 127, 0) at (36, -970) (-970.5 rounds up), height 1 at -8 and height 3 at -22. The control: rounding the
    ///     half away from zero would put them at -953, -971, -8 and -23.
    /// </summary>
    [Fact]
    public void Project_FollowsTheGamesProjectionAndRounding()
    {
        Assert.Equal(new MapPoint(0, -952), TacticsWorldFrame.Project(0, 127, 0));
        Assert.Equal(new MapPoint(36, -970), TacticsWorldFrame.Project(6, 127, 0));
        Assert.Equal(new MapPoint(1728, -1888), TacticsWorldFrame.Project(300, 127, 12));
        Assert.Equal(new MapPoint(0, -8), TacticsWorldFrame.Project(0, 1, 0));
        Assert.Equal(new MapPoint(0, -22), TacticsWorldFrame.Project(0, 3, 0));
        Assert.Equal(new MapPoint(120, -1140), TacticsWorldFrame.Project(new Vector3(40, 128, 20)));
        Assert.Equal(new MapPoint(-501, -3675), TacticsWorldFrame.Project(new Vector3(412, 127, 495.5f)));
    }

    /// <summary>The frame is the entry's own, in screen pixels, with no world mapping (a two-dimensional game).</summary>
    [Fact]
    public void Coordinates_CarryNoWorldMapping()
    {
        var coordinates = TacticsWorldFrame.Coordinates("tactics/mission/a.mis");

        Assert.Equal("tactics/mission/a.mis", coordinates.WorldId);
        Assert.Null(coordinates.CellId);
        Assert.Equal("tactics.screen-pixel", coordinates.Units);
        Assert.False(coordinates.HasWorldMapping);
        Assert.False(coordinates.TryToWorld(new MapPoint(1, 2), out _));
    }

    /// <summary>
    ///     The rich world's 4 x 1 region grid at height 128: five lines of constant x and two of constant z, each spanning the
    ///     grid, region centers at (0, -1728), (1536, -2496), (3072, -3264) and (4608, -4032), and the region of a point by
    ///     the floor of its tile coordinates over 256, none outside the grid.
    /// </summary>
    [Fact]
    public void RegionGrid_ProjectsTheLatticeAtTheReferenceHeight()
    {
        var world = World(TacticsWorldTestData.RichOptions);

        Assert.Equal((4, 1), (world.RegionsX, world.RegionsZ));
        Assert.Equal(128, TacticsWorldFrame.ReferenceHeight(world));
        var lines = TacticsWorldFrame.RegionLines(world, 128, Vector4.One);
        Assert.Equal(RichLattice.Length, lines.Count);
        for (var index = 0; index < lines.Count; index++)
        {
            Assert.Equal(MapShapeKind.Polyline, lines[index].Kind);
            Assert.Equal(RichLattice[index], lines[index].Points);
        }

        Assert.Equal(new MapPoint(0, -1728), TacticsWorldFrame.RegionCenter(world, 0, 128));
        Assert.Equal(new MapPoint(1536, -2496), TacticsWorldFrame.RegionCenter(world, 1, 128));
        Assert.Equal(new MapPoint(4608, -4032), TacticsWorldFrame.RegionCenter(world, 3, 128));
        Assert.Equal((3, 0), TacticsWorldFrame.RegionCell(world, 3));
        Assert.True(TacticsWorldFrame.TryGetRegion(world, 40, 20, out var column, out var row));
        Assert.Equal((0, 0), (column, row));
        Assert.True(TacticsWorldFrame.TryGetRegion(world, 900, 0, out column, out row));
        Assert.Equal((3, 0), (column, row));
        Assert.False(TacticsWorldFrame.TryGetRegion(world, -0.5, 0, out _, out _));
        Assert.False(TacticsWorldFrame.TryGetRegion(world, 1024, 0, out _, out _));
        Assert.False(TacticsWorldFrame.TryGetRegion(world, 0, 256, out _, out _));
    }

    /// <summary>
    ///     A mission's lattice height is its most common floor top (Y + the box's height): 128 for floors at 127; a mission
    ///     without floors draws its lattice at 0.
    /// </summary>
    [Fact]
    public void ReferenceHeight_IsTheMostCommonFloorTop()
    {
        Assert.Equal(128, TacticsWorldFrame.ReferenceHeight(World(new TacticsMissionWorldBuilder.Options())));
        Assert.Equal(0, TacticsWorldFrame.ReferenceHeight(World(new TacticsMissionWorldBuilder.Options
        {
            Instances = [(2, 300, 127, 12)]
        })));
    }

    /// <summary>
    ///     The builder's zone, stored in quarter units from (99.75, 31.75, 121.5) to (106.25, 33.75, 126.25), is the tile-unit
    ///     box (399, 127, 486) to (425, 135, 505); its floor face projects to the four corners computed by hand and its
    ///     center to (-501, -3675). A box with no extent along x has no outline.
    /// </summary>
    [Fact]
    public void Zone_FloorFaceProjects()
    {
        var zone = new TacticsWorldZone("Guard_House", new Vector3(1, 1, 0), new Vector3(99.75f, 31.75f, 121.5f),
            new Vector3(106.25f, 33.75f, 126.25f), 1);

        var (minimum, maximum) = TacticsWorldFrame.ZoneBox(zone);

        Assert.Equal(new Vector3(399, 127, 486), minimum);
        Assert.Equal(new Vector3(425, 135, 505), maximum);
        Assert.Equal(GuardHouseFloor, TacticsWorldFrame.ZoneFloor(zone));
        Assert.Equal(new MapPoint(-501, -3675), TacticsWorldFrame.ZoneCenter(zone));
        var flat = zone with { Maximum = zone.Maximum with { X = zone.Minimum.X } };
        Assert.Empty(TacticsWorldFrame.ZoneFloor(flat));
    }

    private static TacticsMissionWorld World(TacticsMissionWorldBuilder.Options options)
    {
        var file = TacticsMissionFile.Parse(TacticsWorldTestData.Mission("68", TacticsMissionWorldBuilder.Build(options)),
            "frame.mis");
        return TacticsMissionWorld.Parse(file);
    }
}
