using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The place under a 3D eye (<see cref="TravelsScreenPlaces.Locate" />, <see cref="TravelsScreenPlaces.Facing" />)
///     and the panel's enlargement (<see cref="TravelsScreenPlaces.Factor" />,
///     <see cref="TravelsScreenPlaces.Scale" />), with the camp's scene of the two-arm graph written by hand.
/// </summary>
/// <remarks>
///     <para>
///         <b>The camp's scene</b> (<see cref="TravelsWorldTestData.TwoArmRows" />; <c>TravelsSceneNeighborsTests</c>
///         test 3): the camp at layout (8, 8), 19 cells; map 2 beyond its north edge at (0, -27), 35 cells (its
///         layout place (0, -35)); map 20 beyond its east edge at (27, 0), 35 cells (its layout place (35, 0)). A
///         layout cell (u, v) spans world X 144 u to 144 (u + 1) and Z 144 v to 144 (v + 1). Map 2 covers columns 0 to
///         34 and rows -27 to 7, map 20 columns 27 to 61 and rows 0 to 34: both cover columns 27 to 34, rows 0 to 7.
///     </para>
/// </remarks>
public sealed class TravelsScreenPlacesTests
{
    private static readonly TravelsSceneNeighbor MapTwoAboveHub =
        new(TravelsEdge.North, 2, 35, 0, -27, 0, -35, 8, true);

    private static readonly TravelsSceneNeighbor MapTwentyBesideHub =
        new(TravelsEdge.East, 20, 35, 27, 0, 35, 0, 8, true);

    private static readonly TravelsSceneNeighbor[] HubNeighbors = [MapTwoAboveHub, MapTwentyBesideHub];

    private static readonly TravelsSceneNeighbor[] HubNeighborsReversed = [MapTwentyBesideHub, MapTwoAboveHub];

    private static readonly TravelsSceneNeighbor[] MapTwoAlone = [MapTwoAboveHub];

    private static readonly TravelsSceneNeighbor[] MapTwoAtItsLayoutPlace =
        [MapTwoAboveHub with { OriginY = -35 }, MapTwentyBesideHub];

    // Written by hand, not from the two-arm graph: maps 29 and 30 beyond the camp's west and south edges, at the step
    // rule's places (8 - 35, 8 - 8) and (8 - 8, 8 + 19); Locate reads neither layout origin, so they repeat them.
    private static readonly TravelsSceneNeighbor WestBesideHub =
        new(TravelsEdge.West, 29, 35, -27, 0, -27, 0, 8, true);

    private static readonly TravelsSceneNeighbor SouthBelowHub =
        new(TravelsEdge.South, 30, 35, 0, 27, 0, 27, 8, true);

    private static readonly TravelsSceneNeighbor[] HubAllFour =
        [MapTwoAboveHub, MapTwentyBesideHub, SouthBelowHub, WestBesideHub];

    // A 2 x 1 picture and its enlargement by 2: each pixel repeated into a 2 x 2 square.
    private static readonly byte[] TwoPixels = [1, 2, 3, 255, 4, 5, 6, 255];

    private static readonly byte[] TwoPixelsByTwo =
    [
        1, 2, 3, 255, 1, 2, 3, 255, 4, 5, 6, 255, 4, 5, 6, 255,
        1, 2, 3, 255, 1, 2, 3, 255, 4, 5, 6, 255, 4, 5, 6, 255
    ];

    // A 2 x 2 picture and its enlargement by 2, written row by row.
    private static readonly byte[] FourPixels = [1, 2, 3, 255, 4, 5, 6, 255, 7, 8, 9, 255, 10, 11, 12, 255];

    private static readonly byte[] FourPixelsByTwo =
    [
        1, 2, 3, 255, 1, 2, 3, 255, 4, 5, 6, 255, 4, 5, 6, 255,
        1, 2, 3, 255, 1, 2, 3, 255, 4, 5, 6, 255, 4, 5, 6, 255,
        7, 8, 9, 255, 7, 8, 9, 255, 10, 11, 12, 255, 10, 11, 12, 255,
        7, 8, 9, 255, 7, 8, 9, 255, 10, 11, 12, 255, 10, 11, 12, 255
    ];

    private static readonly Vector3 North = new(0, 0, -1);

    private static readonly Vector3 West = new(-1, 0, 0);

    /// <summary>
    ///     (2520, 100, 2520): u = v = floor(17.5) = 17, the camp's (17 - 8, 17 - 8) = (9, 9), north; (2520, 100, 1080):
    ///     u 17, v floor(7.5) = 7, outside the camp (7 &lt; 8), map 2's (17, 7 + 27) = (17, 34); (4000, 100, 72) facing
    ///     west: u floor(27.78) = 27, v 0, outside the camp (27 - 8 = 19), in both map 2's (27, 27) and map 20's (0, 0):
    ///     map 20, the east neighbor, comes first in the cell read's order, whatever the list's order; (9000, 100, 9000):
    ///     u = v = 62, no map, null; a position that is not finite, null. (2520, 100, -72): u 17, v floor(-0.5) = -1,
    ///     not the camp, left of map 20, map 2's (17, -1 + 27) = (17, 26). With maps 29 west and 30 south too:
    ///     (72, 100, 72) is u = v = 0, map 2's (0, 27) and map 29's (27, 0): map 29, (29, 27, 0, 1); (4000, 100, 4000)
    ///     is u = v = 27, map 20's (0, 27) and map 30's (27, 0): map 20, (20, 0, 27, 1). Controls that must fail: with
    ///     map 2 at its layout place (0, -35), (2520, 100, 1080) gives null (row 7 + 35 = 42); with map 20 left out,
    ///     map 2 claims (4000, 100, 72) as (2, 27, 27, 4), so the cell is in both maps and the order decides; a cell by
    ///     truncation gives map 2's (17, 27) for (2520, 100, -72); north before west gives (2, 0, 27, 1) for
    ///     (72, 100, 72); south before east gives (30, 27, 0, 1) for (4000, 100, 4000).
    /// </summary>
    [Fact]
    public void Locate_TheCampScene_FindsTheMapUnderTheEye()
    {
        var camp = Camp();

        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 9, 9, 1),
            TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(2520, 100, 2520), North));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(2, 17, 34, 1),
            TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(2520, 100, 1080), North));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(20, 0, 0, 4),
            TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(4000, 100, 72), West));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(20, 0, 0, 4),
            TravelsScreenPlaces.Locate(camp, HubNeighborsReversed, new Vector3(4000, 100, 72), West));
        Assert.Null(TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(9000, 100, 9000), North));
        Assert.Null(TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(float.NaN, 100, 2520), North));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(2, 17, 26, 1),
            TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(2520, 100, -72), North));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(29, 27, 0, 1),
            TravelsScreenPlaces.Locate(camp, HubAllFour, new Vector3(72, 100, 72), North));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(20, 0, 27, 1),
            TravelsScreenPlaces.Locate(camp, HubAllFour, new Vector3(4000, 100, 4000), North));

        Assert.Null(TravelsScreenPlaces.Locate(camp, MapTwoAtItsLayoutPlace, new Vector3(2520, 100, 1080), North));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(2, 27, 27, 4),
            TravelsScreenPlaces.Locate(camp, MapTwoAlone, new Vector3(4000, 100, 72), West));
    }

    /// <summary>
    ///     Any eye position inside a cell and any pitch: the camp's cell (9, 9) spans X 2448 to 2592 and Z 2448 to 2592,
    ///     so an eye at its back (south) edge, Z 2591.5, looking north and down, stands in (9, 9) facing north; at Z
    ///     2592 exactly it stands on the line and belongs to the cell south of it, (9, 10). Control: a rule that took
    ///     the eye's cell as the nearest cell middle would give (9, 10) for Z 2591.5.
    /// </summary>
    [Fact]
    public void Locate_AnyPointOfACellAndAnyPitch_IsThatCell()
    {
        var camp = Camp();
        var downward = new Vector3(0.05f, -0.99f, -0.1f);

        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 9, 9, 1),
            TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(2591.5f, 100, 2591.5f), downward));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 9, 9, 1),
            TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(2448, 0, 2448), downward));
        Assert.Equal<TravelsScreenPlace?>(new TravelsScreenPlace(1, 9, 10, 1),
            TravelsScreenPlaces.Locate(camp, HubNeighbors, new Vector3(2520, 100, 2592), downward));
    }

    /// <summary>
    ///     The nearest of the four facings by the horizontal direction: north is -Z, east +X, south +Z, west -X; at a
    ///     tie the Z axis wins; a direction with no horizontal part, or one that is not finite, faces north; the pitch
    ///     does not count. Control: east and west swapped gives 4 for (1, 0, 0).
    /// </summary>
    [Fact]
    public void Facing_IsTheNearestOfTheFour()
    {
        Assert.Equal(1, TravelsScreenPlaces.Facing(new Vector3(0, 0, -1)));
        Assert.Equal(2, TravelsScreenPlaces.Facing(new Vector3(1, 0, 0)));
        Assert.Equal(3, TravelsScreenPlaces.Facing(new Vector3(0, 0, 1)));
        Assert.Equal(4, TravelsScreenPlaces.Facing(new Vector3(-1, 0, 0)));
        Assert.Equal(1, TravelsScreenPlaces.Facing(new Vector3(0.6f, 0, -0.8f)));
        Assert.Equal(2, TravelsScreenPlaces.Facing(new Vector3(0.8f, 0, -0.6f)));
        Assert.Equal(3, TravelsScreenPlaces.Facing(new Vector3(0.70710677f, 0, 0.70710677f)));
        Assert.Equal(1, TravelsScreenPlaces.Facing(new Vector3(0, 1, 0)));
        Assert.Equal(2, TravelsScreenPlaces.Facing(new Vector3(0.3f, -0.9f, 0.1f)));
        Assert.Equal(1, TravelsScreenPlaces.Facing(new Vector3(float.NaN, 0, 1)));
    }

    /// <summary>
    ///     The largest whole scale at which 176 pixels fit the device pixels: (352, 1.0) 2; (351.9, 1.0) 1; (300, 1.5)
    ///     2 (450 / 176 = 2.56); 2 x 176 device pixels at a display scale of 1.25, 281.6 DIPs, 2; nothing usable 1;
    ///     a width of 5,000 at most 16; 351.99999999999994, the double one step below 352, 2 (divided by 176 it is one
    ///     step below 2, which the small addition keeps at 2). Controls: a scale computed from DIPs alone gives 1 for
    ///     (300, 1.5); a plain floor without the small addition gives 1 for 351.99999999999994 (281.6 x 1.25 is
    ///     exactly 352.0 in double precision, so that case does not tell the two apart).
    /// </summary>
    [Fact]
    public void Factor_IsTheLargestWholeScaleThatFits()
    {
        Assert.Equal(2, TravelsScreenPlaces.Factor(352, 1.0));
        Assert.Equal(1, TravelsScreenPlaces.Factor(351.9, 1.0));
        Assert.Equal(2, TravelsScreenPlaces.Factor(300, 1.5));
        Assert.Equal(2, TravelsScreenPlaces.Factor(281.6, 1.25));
        Assert.Equal(1, TravelsScreenPlaces.Factor(0, 1.0));
        Assert.Equal(1, TravelsScreenPlaces.Factor(double.NaN, 1.0));
        Assert.Equal(1, TravelsScreenPlaces.Factor(176, 0));
        Assert.Equal(16, TravelsScreenPlaces.Factor(5000, 1.0));
        Assert.Equal(16, TravelsScreenPlaces.Factor(1e300, 1.0));
        Assert.Equal(2, TravelsScreenPlaces.Factor(351.99999999999994, 1.0));
    }

    /// <summary>
    ///     Point sampling: a 2 x 1 picture by 2 is 4 x 2 with both rows (1, 2, 3, 255) twice then (4, 5, 6, 255) twice;
    ///     by 1 an equal new array; a 2 x 2 picture by 2 is 4 x 4, rows 0 and 1 from its row 0, rows 2 and 3 from its
    ///     row 1; a length that is not 4 x width x height is refused, and so is a factor of 0. Controls: a bilinear
    ///     scale mixes the middle pixels ((2.5, 3.5, 4.5) between the two); copying row 0 into every row gives
    ///     (1, 2, 3) at the start of row 2.
    /// </summary>
    [Fact]
    public void Scale_RepeatsEachPixel()
    {
        Assert.Equal(TwoPixelsByTwo, TravelsScreenPlaces.Scale(TwoPixels, 2, 1, 2));
        Assert.Equal(FourPixelsByTwo, TravelsScreenPlaces.Scale(FourPixels, 2, 2, 2));
        var copy = TravelsScreenPlaces.Scale(TwoPixels, 2, 1, 1);
        Assert.Equal(TwoPixels, copy);
        Assert.NotSame(TwoPixels, copy);
        Assert.Throws<ArgumentException>(() => TravelsScreenPlaces.Scale(TwoPixels, 3, 1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => TravelsScreenPlaces.Scale(TwoPixels, 2, 1, 0));
    }

    /// <summary>The camp of the placed two-arm layout.</summary>
    private static TravelsPlacedMap Camp()
    {
        var camp = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph()).Map(1);
        Assert.NotNull(camp);
        return camp;
    }
}
