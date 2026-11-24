using System.Numerics;
using BethesdaMultitool.Core.Worlds;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds;

/// <summary>
///     The compass marker's placement on a world viewer's 2D map (<see cref="WorldMapCompass" />), on synthetic
///     frames, poses and viewports whose every expected number is worked by hand in the comments. The common viewport
///     shows the map point (4096, 4096) in the middle of 1,024 x 1,024 DIPs at 0.125 DIPs per unit, so map (0, 0) is
///     screen (0, 0) and map (8192, 8192) is screen (1024, 1024), exactly; the marker's radius is 12 DIPs.
/// </summary>
public sealed class WorldMapCompassTests
{
    private const double Radius = 12;

    /// <summary>Arena's frame: map +X is world +X (east), map +Y is world +Z (south), origin at world zero.</summary>
    private static readonly MapCoordinateSpace Arena = ArenaWorldFrame.Coordinates("arena/test/L00");

    private static readonly MapViewportState View = new(new MapPoint(4096, 4096), 0.125, 1024, 1024);

    /// <summary>
    ///     ⚑ An eye at map (4096, 4096) stands at screen (512, 512); facing world -Z (north, the map's top) the arrow
    ///     points up (0), +X (east) right (90), +Z (south) down (180), -X (west) left (270). A pitched camera keeps
    ///     its bearing (the height part is dropped), and the diagonals fall halfway. ⛔ Near miss: a counterclockwise
    ///     bearing would read east as 270, a map Y taken as up would read north as 180.
    /// </summary>
    [Theory]
    [InlineData(0f, 0f, -1f, 0d)]
    [InlineData(1f, 0f, 0f, 90d)]
    [InlineData(0f, 0f, 1f, 180d)]
    [InlineData(-1f, 0f, 0f, 270d)]
    [InlineData(1f, -1f, 0f, 90d)]
    [InlineData(0f, 0.5f, -1f, 0d)]
    [InlineData(1f, 0f, -1f, 45d)]
    [InlineData(-1f, 0f, 1f, 225d)]
    public void TheArrowPointsTheWayTheCameraLooks(float x, float y, float z, double bearing)
    {
        var compass = Place(Arena, new CameraPose(new Vector3(4096, 60, 4096), new Vector3(x, y, z), Vector3.UnitY));

        Assert.Equal(512, compass.X, 9);
        Assert.Equal(512, compass.Y, 9);
        Assert.Equal(bearing, compass.Bearing, 9);
        Assert.True(compass.InView);
    }

    /// <summary>
    ///     Arena's own heading words, through <see cref="ArenaWorldFrame.HeadingForward" />: 0x100 faces north
    ///     (bearing 0; the forward is (-sin pi, 0, cos pi), whose tiny negative X must not read as 360), 0x180 east
    ///     (90), 0 south (180), 0x80 west (270): clockwise seen from above, as the game's compass turns.
    /// </summary>
    [Fact]
    public void ArenaHeadings_ReadAsCompassBearings()
    {
        Assert.Equal(0, Bearing(ArenaWorldFrame.NorthHeading), 9);
        Assert.Equal(90, Bearing(0x180), 9);
        Assert.Equal(180, Bearing(0), 9);
        Assert.Equal(270, Bearing(0x80), 9);
        Assert.True(Bearing(ArenaWorldFrame.NorthHeading) < 360);
    }

    /// <summary>
    ///     A frame whose map +Y is world -Z: map (x, y) is world (x, 0, -y), so the eye (100, 0, -200) is map
    ///     (100, 200), and with the viewport centered on map (0, 0) at 1 DIP per unit screen (612, 712). World -Z is
    ///     now the map's bottom (bearing 180) and world +Z its top (0): the flip comes from the declared axis alone.
    /// </summary>
    [Fact]
    public void AFlippedVerticalAxis_FlipsTheBearing()
    {
        var flipped = new MapCoordinateSpace("flipped", null, "unit", Vector3.Zero, Vector3.UnitX, -Vector3.UnitZ);
        var view = new MapViewportState(new MapPoint(0, 0), 1, 1024, 1024);
        var eye = new Vector3(100, 0, -200);

        var south = Place(flipped, new CameraPose(eye, -Vector3.UnitZ, Vector3.UnitY), view);
        var north = Place(flipped, new CameraPose(eye, Vector3.UnitZ, Vector3.UnitY), view);

        Assert.Equal(612, south.X, 9);
        Assert.Equal(712, south.Y, 9);
        Assert.Equal(180, south.Bearing, 9);
        Assert.Equal(0, north.Bearing, 9);
    }

    /// <summary>
    ///     A frame whose map +X is world -X: the eye (100, 0, 50) is map (-100, 50), screen (412, 562) around map
    ///     (0, 0) at 1 DIP per unit; looking along world +X is looking left on the map (270).
    /// </summary>
    [Fact]
    public void AMirroredHorizontalAxis_MirrorsTheBearing()
    {
        var mirrored = new MapCoordinateSpace("mirrored", null, "unit", Vector3.Zero, -Vector3.UnitX, Vector3.UnitZ);
        var view = new MapViewportState(new MapPoint(0, 0), 1, 1024, 1024);

        var compass = Place(mirrored, new CameraPose(new Vector3(100, 0, 50), Vector3.UnitX, Vector3.UnitY), view);

        Assert.Equal(412, compass.X, 9);
        Assert.Equal(562, compass.Y, 9);
        Assert.Equal(270, compass.Bearing, 9);
    }

    /// <summary>
    ///     Axes of 128 world units per map unit (a Daggerfall exterior's block units): the eye (1280, 0, 2560) is map
    ///     (10, 20), the middle of a viewport centered there; a camera looking north-east is 45 degrees.
    /// </summary>
    [Fact]
    public void ScaledAxes_MapTheEyeAndTheBearing()
    {
        var scaled = new MapCoordinateSpace("scaled", null, "block", Vector3.Zero, new Vector3(128, 0, 0),
            new Vector3(0, 0, 128));
        var view = new MapViewportState(new MapPoint(10, 20), 4, 1024, 1024);

        var compass = Place(scaled, new CameraPose(new Vector3(1280, 0, 2560), new Vector3(1, 0, -1), Vector3.UnitY),
            view);

        Assert.Equal(512, compass.X, 9);
        Assert.Equal(512, compass.Y, 9);
        Assert.Equal(45, compass.Bearing, 9);
    }

    /// <summary>
    ///     The level's corners land on the viewport's corners: map (0, 0) at (0, 0), (8192, 0) at (1024, 0) and
    ///     (8192, 8192) at (1024, 1024), each in view (edges included) and placed exactly, not pulled inward.
    /// </summary>
    [Fact]
    public void TheMapsCorners_AreInViewOnTheViewportsCorners()
    {
        var topLeft = Place(Arena, North(new Vector3(0, 30, 0)));
        var topRight = Place(Arena, North(new Vector3(8192, 30, 0)));
        var bottomRight = Place(Arena, North(new Vector3(8192, 30, 8192)));

        Assert.Equal((0d, 0d, true), (topLeft.X, topLeft.Y, topLeft.InView));
        Assert.Equal((1024d, 0d, true), (topRight.X, topRight.Y, topRight.InView));
        Assert.Equal((1024d, 1024d, true), (bottomRight.X, bottomRight.Y, bottomRight.InView));
    }

    /// <summary>
    ///     An eye beyond the level's east edge (map x 9216 of an 8192-unit level) but inside a wider view is drawn
    ///     where it stands: at 0.0625 DIPs per unit around (4096, 4096), (9216 - 4096) x 0.0625 + 512 = 832.
    /// </summary>
    [Fact]
    public void AnEyeBeyondTheLevelButInView_IsPlacedWhereItStands()
    {
        var wide = new MapViewportState(new MapPoint(4096, 4096), 0.0625, 1024, 1024);

        var compass = Place(Arena, North(new Vector3(9216, 30, 4096)), wide);

        Assert.Equal((832d, 512d, true), (compass.X, compass.Y, compass.InView));
    }

    /// <summary>
    ///     An eye out of view is pinned 12 DIPs inside the nearest edge, its bearing kept: (9216, 4096) is screen
    ///     (1152, 512), pinned to (1012, 512); (-1024, -1024) is (-128, -128), pinned to (12, 12); (4096, 9216) is
    ///     (512, 1152), pinned to (512, 1012).
    /// </summary>
    [Fact]
    public void AnEyeOutOfView_IsPinnedInsideTheNearestEdge()
    {
        var east = Place(Arena, new CameraPose(new Vector3(9216, 30, 4096), Vector3.UnitX, Vector3.UnitY));
        var northWest = Place(Arena, North(new Vector3(-1024, 30, -1024)));
        var south = Place(Arena, North(new Vector3(4096, 30, 9216)));

        Assert.Equal((1012d, 512d, false), (east.X, east.Y, east.InView));
        Assert.Equal(90, east.Bearing, 9);
        Assert.Equal((12d, 12d, false), (northWest.X, northWest.Y, northWest.InView));
        Assert.Equal((512d, 1012d, false), (south.X, south.Y, south.InView));
    }

    /// <summary>
    ///     A viewport narrower than the marker pins to its middle: 16 x 16 DIPs, inset 8, so (108, 8) becomes (8, 8).
    /// </summary>
    [Fact]
    public void ATinyViewport_PinsToItsMiddle()
    {
        var tiny = new MapViewportState(new MapPoint(0, 0), 1, 16, 16);

        var compass = Place(Arena, North(new Vector3(100, 30, 0)), tiny);

        Assert.Equal((8d, 8d, false), (compass.X, compass.Y, compass.InView));
    }

    /// <summary>
    ///     A camera looking straight down has no direction in the map plane; the picture's top stands in: with its top
    ///     toward world -Z the arrow points up (0), toward world +X right (90).
    /// </summary>
    [Fact]
    public void ACameraLookingStraightDown_PointsWhereThePicturesTopIs()
    {
        var eye = new Vector3(4096, 900, 4096);

        var north = Place(Arena, new CameraPose(eye, -Vector3.UnitY, -Vector3.UnitZ));
        var east = Place(Arena, new CameraPose(eye, -Vector3.UnitY, Vector3.UnitX));

        Assert.Equal(0, north.Bearing, 9);
        Assert.Equal(90, east.Bearing, 9);
    }

    /// <summary>
    ///     No marker for a scene in another frame (another document) or a frame without a world mapping; a negative
    ///     radius is refused. Controls: the same eye in the same frame is placed.
    /// </summary>
    [Fact]
    public void FramesThatDoNotMatch_GiveNoMarker()
    {
        var pose = North(new Vector3(4096, 30, 4096));
        var other = ArenaWorldFrame.Coordinates("arena/test/L01");
        var plain = new MapCoordinateSpace("plain", null, "unit");

        Assert.False(WorldMapCompass.TryPlace(Arena, other, pose, View, Radius, out _));
        Assert.False(WorldMapCompass.TryPlace(plain, plain, pose, View, Radius, out _));
        Assert.True(WorldMapCompass.TryPlace(Arena, ArenaWorldFrame.Coordinates("arena/test/L00"), pose, View, Radius,
            out _));
        Assert.Throws<ArgumentOutOfRangeException>(() => WorldMapCompass.TryPlace(Arena, Arena, pose, View, -1, out _));
    }

    private static CameraPose North(Vector3 eye)
    {
        return new CameraPose(eye, -Vector3.UnitZ, Vector3.UnitY);
    }

    private static double Bearing(int heading)
    {
        return Place(Arena, new CameraPose(new Vector3(4096, 60, 4096), ArenaWorldFrame.HeadingForward(heading),
            ArenaWorldFrame.WorldUp)).Bearing;
    }

    private static WorldMapCompass Place(MapCoordinateSpace frame, CameraPose pose, MapViewportState? view = null)
    {
        Assert.True(WorldMapCompass.TryPlace(frame, frame, pose, view ?? View, Radius, out var compass));
        return compass;
    }
}
