using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Worlds.Travels;
using Xunit;
using static BethesdaMultitool.Tests.Core.Worlds.Travels.TravelsGameSpotTestData;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Game lens's spot and ease (<see cref="TravelsGameSpot" />, design d20 D2, D4, D8; tests of 4.8): the nearest
///     place the game puts the player among a scene's usable cells, the five quantities the ease reads there, and the
///     state (fade, direction, art fade) they give, over the asymmetric scene of <see cref="TravelsGameSpotTestData" />.
/// </summary>
/// <remarks>
///     <para>
///         <b>Expected values</b>, worked by hand from D4's S(q) = 1 - smoothstep(q0, q1, |q|), smoothstep u^2 (3 - 2 u),
///         u = (|q| - q0) / (q1 - q0) clamped: the geometry's (q0, q1) yaw (0.5, 15) degrees, pitch (0.5, 10) degrees,
///         side (2, 36), height (2, e / 4); the art's along (2, 24), side and height (1, 8). Yaw 5 degrees: u = 9 / 29,
///         smoothstep 5589 / 24389 = 0.2291607 (the design's 0.229163 is a slip; 6 places give 0.229161). Yaw 1 degree:
///         85 / 24389 = 0.0034852. At u = 1/4 the ease is 0.84375 exactly, so two such quantities give a fade of
///         1 - 0.84375^2 = 0.2880859375 exactly. Yaw 3 and pitch 2 degrees: S 22464 / 24389 and 6400 / 6859, a fade of
///         0.1405665 (pinned at 5 places: 6 lie 2e-8 from a rounding boundary).
///     </para>
/// </remarks>
public sealed class TravelsGameSpotTests
{
    /// <summary>
    ///     At a canonical pose the state is exactly (0, the facing, 0): (360, 112, 407) facing north and (313, 112, 360)
    ///     facing east, both in cell (2, 2); the spot names the shown map, its eye height and picture. Control that must
    ///     fail: the same north eye 3 units higher (h = 3) fades 38 / 8788 = 0.004324 and its art 68 / 343 = 0.198251.
    /// </summary>
    [Fact]
    public void AtACanonicalPose_TheStateIsTheFacingWithNoFade()
    {
        var spot = Scene();

        Assert.Equal(ShownMap, spot.MapId);
        Assert.Equal(112f, spot.EyeHeight);
        Assert.Equal(Floor, spot.FloorPicture);
        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f), spot.Evaluate(Frame(CanonicalNorth, North)));
        Assert.Equal(new TravelsLensState(0f, new Vector3(1, 0, 0), 0f),
            spot.Evaluate(Frame(new Vector3(313, 112, 360), East)));

        var higher = spot.Evaluate(Frame(new Vector3(360, 115, 407), North));
        Assert.Equal(0.004324, higher.Fade, 6);
        Assert.Equal(0.198251, higher.ArtFade, 6);
    }

    /// <summary>
    ///     Yawed 5 degrees right of north at the canonical eye: fade 0.229161 (6 places), art fade exactly 0 (the yaw is
    ///     not in it), direction north, the reading's yaw +0.0872665 rad; mirrored 5 degrees left: the same fade, against
    ///     the literal (never against the right turn's evaluation), and yaw -0.0872665. Control that must fail: a plateau
    ///     wider than 1 degree gives no fade at 1 degree, where the fade is 85 / 24389 = 0.003485.
    /// </summary>
    [Fact]
    public void YawedFiveDegrees_FadesTheGeometryOnly()
    {
        var spot = Scene();

        var right = Assert.NotNull(spot.Read(CanonicalNorth, Yawed(1, Degrees(5)), true));
        Assert.Equal(0.229161, right.State.Fade, 6);
        Assert.Equal(0f, right.State.ArtFade);
        Assert.Equal(new Vector3(0, 0, -1), right.State.Ahead);
        Assert.Equal(0.0872665, right.Yaw, 7);

        var left = Assert.NotNull(spot.Read(CanonicalNorth, Yawed(1, Degrees(-5)), true));
        Assert.Equal(0.229161, left.State.Fade, 6);
        Assert.Equal(0f, left.State.ArtFade);
        Assert.Equal(-0.0872665, left.Yaw, 7);

        var one = spot.Evaluate(Frame(CanonicalNorth, Yawed(1, Degrees(1))));
        Assert.Equal(0.003485, one.Fade, 6);
        Assert.NotEqual(0f, one.Fade);
    }

    /// <summary>
    ///     Each ease is exactly 1 at its plateau and exactly 0 at its gone value, the thresholds being the design's
    ///     (0.5 and 15 degrees, 0.5 and 10 degrees, 2 and 36, 2 and a quarter of e, 2 and 24, 1 and 8); through the
    ///     state, exactly: side 2 fades 0 and side 36 fades 1; height 2 fades 0 and 28 fades 1; along 2 fades the art 0
    ///     and 24 fades it 1; side 1 fades the art 0; side 8 fades the art 1 and the geometry 405 / 4913 = 0.082434; yaw
    ///     0.4 degrees fades 0 and 20 degrees 1; pitch 0.4 degrees fades 0 and 12 degrees 1. Controls that must fail (the
    ///     ease's shape): side 10.5 fades exactly 0.15625 and along 7.5 fades the art exactly 0.15625, where a linear
    ///     ramp gives 0.25; an ease without a plateau fades side 2 above 0.
    /// </summary>
    [Fact]
    public void EachEase_IsOneAtItsPlateauAndZeroWhereItIsGone()
    {
        Assert.Equal("bmt.travels.game-spot/1", TravelsGameSpot.Rule);
        Assert.Equal(0.5, TravelsGameSpot.YawPlateauDegrees);
        Assert.Equal(15d, TravelsGameSpot.YawGoneDegrees);
        Assert.Equal(0.5, TravelsGameSpot.PitchPlateauDegrees);
        Assert.Equal(10d, TravelsGameSpot.PitchGoneDegrees);
        Assert.Equal(2d, TravelsGameSpot.SidePlateauUnits);
        Assert.Equal(36d, TravelsGameSpot.SideGoneUnits);
        Assert.Equal(2d, TravelsGameSpot.HeightPlateauUnits);
        Assert.Equal(0.25, TravelsGameSpot.HeightGoneShare);
        Assert.Equal(2d, TravelsGameSpot.ArtAlongPlateauUnits);
        Assert.Equal(24d, TravelsGameSpot.ArtAlongGoneUnits);
        Assert.Equal(1d, TravelsGameSpot.ArtOffsetPlateauUnits);
        Assert.Equal(8d, TravelsGameSpot.ArtOffsetGoneUnits);
        Assert.Equal(0.008726646, TravelsGameSpot.YawPlateauRadians, 1e-9);
        Assert.Equal(0.261799388, TravelsGameSpot.YawGoneRadians, 1e-9);
        Assert.Equal(0.008726646, TravelsGameSpot.PitchPlateauRadians, 1e-9);
        Assert.Equal(0.174532925, TravelsGameSpot.PitchGoneRadians, 1e-9);

        AssertEnds(TravelsGameSpot.YawPlateauRadians, TravelsGameSpot.YawGoneRadians);
        AssertEnds(TravelsGameSpot.PitchPlateauRadians, TravelsGameSpot.PitchGoneRadians);
        AssertEnds(TravelsGameSpot.SidePlateauUnits, TravelsGameSpot.SideGoneUnits);
        AssertEnds(TravelsGameSpot.HeightPlateauUnits, EyeHeight * TravelsGameSpot.HeightGoneShare);
        AssertEnds(TravelsGameSpot.ArtAlongPlateauUnits, TravelsGameSpot.ArtAlongGoneUnits);
        AssertEnds(TravelsGameSpot.ArtOffsetPlateauUnits, TravelsGameSpot.ArtOffsetGoneUnits);

        var spot = Scene();
        Assert.Equal(0f, At(spot, 362, 112, 407).Fade);
        Assert.Equal(1f, At(spot, 396, 112, 407).Fade);
        Assert.Equal(0f, At(spot, 360, 114, 407).Fade);
        Assert.Equal(1f, At(spot, 360, 140, 407).Fade);
        Assert.Equal(0f, At(spot, 360, 112, 405).ArtFade);
        Assert.Equal(1f, At(spot, 360, 112, 383).ArtFade);
        Assert.Equal(0f, At(spot, 361, 112, 407).ArtFade);
        var sideEight = At(spot, 368, 112, 407);
        Assert.Equal(1f, sideEight.ArtFade);
        Assert.Equal(0.082434, sideEight.Fade, 6);
        Assert.Equal(0f, spot.Evaluate(Frame(CanonicalNorth, Yawed(1, Degrees(0.4)))).Fade);
        Assert.Equal(1f, spot.Evaluate(Frame(CanonicalNorth, Yawed(1, Degrees(20)))).Fade);
        Assert.Equal(0f, spot.Evaluate(Frame(CanonicalNorth, Turned(1, 0, Degrees(0.4)))).Fade);
        Assert.Equal(1f, spot.Evaluate(Frame(CanonicalNorth, Turned(1, 0, Degrees(12)))).Fade);

        Assert.Equal(0.15625f, At(spot, 370.5f, 112, 407).Fade);
        Assert.Equal(0.15625f, At(spot, 360, 112, 399.5f).ArtFade);
    }

    /// <summary>
    ///     No spot is (fade 1, no direction, art fade 1), <see cref="TravelsLensState.None" />: an orthographic frame
    ///     (D8); an eye in rock, (504, 112, 263) in (3, 1); an eye in rock whose cell 47 units ahead, (3, 0), is open,
    ///     (504, 112, 160) (D2: no usable own cell, no spot); an eye outside every map; a NaN eye; a zero or NaN
    ///     direction. Controls that must fail: (3, 0)'s own canonical eye (504, 112, 119) has a spot, so an ahead-first
    ///     rule would give one at (504, 112, 160); (216, 112, 551), cell (1, 3), is open and has a spot, where a
    ///     transposed grid read meets (3, 1)'s rock.
    /// </summary>
    [Fact]
    public void WithoutASpot_TheStateIsNone()
    {
        var spot = Scene();

        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(CanonicalNorth, North, perspective: false)));
        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(new Vector3(504, 112, 263), North)));
        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(new Vector3(504, 112, 160), North)));
        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(new Vector3(-100, 112, -100), North)));
        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(new Vector3(float.NaN, 112, 407), North)));
        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(CanonicalNorth, Vector3.Zero)));
        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(CanonicalNorth, new Vector3(0, float.NaN, -1))));
        Assert.Null(spot.Read(CanonicalNorth, North, false));
        Assert.Equal(new TravelsLensState(1f, Vector3.Zero, 1f), TravelsLensState.None);

        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f),
            spot.Evaluate(Frame(new Vector3(504, 112, 119), North)));
        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f),
            spot.Evaluate(Frame(new Vector3(216, 112, 551), North)));
    }

    /// <summary>
    ///     A map whose art is not the shown map's gives no spot: map 3 at scene (5, 0) with <c>floorIce.png</c>, eye
    ///     (936, 112, 407) in its cell (1, 2); the same map with the shown picture but an eye height of 107.3. Control
    ///     that must fail: with the shown map's picture and eye height the same eye is a spot, (0, north, 0), place
    ///     (3, 1, 2, 1).
    /// </summary>
    [Fact]
    public void AMapWithOtherArt_GivesNoSpot()
    {
        var eye = new Vector3(936, 112, 407);

        var otherPicture = Scene(EyeHeight, Part(3, 5, 0, 112f, Ice));
        var otherEyeHeight = Scene(EyeHeight, Part(3, 5, 0, 107.3f, Floor));

        Assert.Equal(TravelsLensState.None, otherPicture.Evaluate(Frame(eye, North)));
        Assert.Equal(TravelsLensState.None, otherEyeHeight.Evaluate(Frame(eye, North)));

        var same = Assert.NotNull(Scene(EyeHeight, Part(3, 5, 0, 112f, Floor)).Read(eye, North, true));
        Assert.Equal(new TravelsScreenPlace(3, 1, 2, 1), same.Place);
        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f), same.State);
    }

    /// <summary>
    ///     The lens's rule is rock only: the person's cell (1, 1), eye (216, 112, 263), is a spot; so is (0, 3), eye
    ///     (72, 112, 551), whose value 126 holds every object bit but rock (monster, bag, warp, chest, person, gate),
    ///     place (2, 0, 3, 1). Controls that must fail: P0's landing rule refuses the person
    ///     (<see cref="TravelsGridCollision.GameRefusing" /> holds it); a rule refusing any object bit alongside rock,
    ///     or only the open value, refuses (0, 3).
    /// </summary>
    [Fact]
    public void APersonOrAnyObject_DoesNotRefuseASpot()
    {
        var spot = Scene();

        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f),
            spot.Evaluate(Frame(new Vector3(216, 112, 263), North)));
        var objects = Assert.NotNull(spot.Read(new Vector3(72, 112, 551), North, true));
        Assert.Equal(new TravelsScreenPlace(2, 0, 3, 1), objects.Place);
        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f), objects.State);

        Assert.NotEqual(TravelsCellBits.Open, TravelsCellBits.Person & TravelsGridCollision.GameRefusing);
        Assert.Equal(126, (int)EveryObjectBit);
        Assert.Equal(TravelsCellBits.Open, EveryObjectBit & TravelsCellBits.Rock);
    }

    /// <summary>
    ///     A scene cell two maps hold is no spot: map 4 at scene (0, 4), all open with the shown art, over the shown
    ///     map's row 4; eye (216, 112, 695), scene cell (1, 4). Control that must fail: without map 4 the same eye is a
    ///     spot, (0, north, 0), place (2, 1, 4, 1).
    /// </summary>
    [Fact]
    public void ACellTwoMapsHold_IsNoSpot()
    {
        var eye = new Vector3(216, 112, 695);

        Assert.Equal(TravelsLensState.None, Scene(EyeHeight, Part(4, 0, 4, 112f, Floor)).Evaluate(Frame(eye, North)));

        var alone = Assert.NotNull(Scene().Read(eye, North, true));
        Assert.Equal(new TravelsScreenPlace(2, 1, 4, 1), alone.Place);
        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f), alone.State);
    }

    /// <summary>
    ///     D2's two candidates, the nearer usable one winning: eye (360, 112, 298) stands 47 units inside the north edge
    ///     of (2, 2), so the cell holding the eye moved 47 units ahead is (2, 1), open: place (2, 2, 1, 1), canonical eye
    ///     (360, 112, 263), along -35, fade 0, art fade 1. Eye (504, 112, 298): the cell ahead, (3, 1), is rock, so its
    ///     own cell (3, 2) is the spot, along 109. Control that must fail: an own-cell rule gives (2, 2, 2, 1), along 109,
    ///     for the first eye.
    /// </summary>
    [Fact]
    public void TheCellAhead_WinsWhenUsable()
    {
        var spot = Scene();

        var ahead = Assert.NotNull(spot.Read(new Vector3(360, 112, 298), North, true));
        Assert.Equal(new TravelsScreenPlace(2, 2, 1, 1), ahead.Place);
        Assert.Equal(new Vector3(360, 112, 263), ahead.CanonicalEye);
        Assert.Equal(-35d, ahead.Along);
        Assert.Equal(0f, ahead.State.Fade);
        Assert.Equal(1f, ahead.State.ArtFade);

        var rockAhead = Assert.NotNull(spot.Read(new Vector3(504, 112, 298), North, true));
        Assert.Equal(new TravelsScreenPlace(2, 3, 2, 1), rockAhead.Place);
        Assert.Equal(new Vector3(504, 112, 407), rockAhead.CanonicalEye);
        Assert.Equal(109d, rockAhead.Along);

        Assert.NotEqual(new TravelsScreenPlace(2, 2, 2, 1), ahead.Place);
    }

    /// <summary>
    ///     The signs (chirality): facing north, eye (362, 112, 407) is 2 units right (+X is north's right); facing
    ///     south from (2, 2)'s south eye (360, 112, 313), eye (362, 112, 313) is 2 units LEFT (south's right is -X);
    ///     facing east from (313, 112, 360), eye (313, 112, 362) is 2 units right (+Z is east's right). A direction
    ///     turned toward -X off south, (-0.0871557, 0, 0.9961947), is a turn to the right (yaw above 0), as
    ///     (0.0871557, 0, -0.9961947) off north is; the opposite turns are below 0. Controls that must fail: a frame
    ///     whose right is the facing crossed the other way flips every sign.
    /// </summary>
    [Fact]
    public void SideAndYaw_ArePositiveToTheFacingsRight()
    {
        var spot = Scene();

        Assert.Equal(2d, Assert.NotNull(spot.Read(new Vector3(362, 112, 407), North, true)).Side);
        Assert.Equal(-2d, Assert.NotNull(spot.Read(new Vector3(362, 112, 313), South, true)).Side);
        Assert.Equal(2d, Assert.NotNull(spot.Read(new Vector3(313, 112, 362), East, true)).Side);

        var southRight = Assert.NotNull(spot.Read(new Vector3(360, 112, 313), new Vector3(-0.0871557f, 0, 0.9961947f),
            true));
        var southLeft = Assert.NotNull(spot.Read(new Vector3(360, 112, 313), new Vector3(0.0871557f, 0, 0.9961947f),
            true));
        var northRight = Assert.NotNull(spot.Read(CanonicalNorth, new Vector3(0.0871557f, 0, -0.9961947f), true));
        Assert.Equal(new TravelsScreenPlace(2, 2, 2, 3), southRight.Place);
        Assert.True(southRight.Yaw > 0, "Turning toward -X off south is a turn to the right.");
        Assert.True(southLeft.Yaw < 0, "Turning toward +X off south is a turn to the left.");
        Assert.True(northRight.Yaw > 0, "Turning toward +X off north is a turn to the right.");
    }

    /// <summary>
    ///     The spot of a source's snapshot works in the scene frame with a negative origin: map 2 of the two-arm graph
    ///     stands at (0, -35) (<see cref="TravelsSceneSnapshotTests" />); with rock at (3, 1) and no other map, eye
    ///     (360, 112, -4633) is (2, 2) facing north, (0, north, 0), and eye (504, 112, -4777) is in (3, 1)'s rock, no
    ///     spot. Control that must fail: a cell read through an integer cast (toward zero) puts the first eye in row 3,
    ///     place (2, 2, 3, 1) and art fade 1.
    /// </summary>
    [Fact]
    public void ASnapshotsSpot_ReadsCellsBelowZeroByFloor()
    {
        var map = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph()).Map(2);
        Assert.NotNull(map);
        Assert.Equal((0, -35), (map.OriginX, map.OriginY));
        var snapshot = new TravelsSceneSnapshot(map, Grid(35, (3, 1, TravelsCellBits.Rock)), EyeHeight, Floor,
            Array.Empty<TravelsScenePart>());

        var spot = TravelsGameSpot.For(snapshot);

        var reading = Assert.NotNull(spot.Read(new Vector3(360, 112, -4633), North, true));
        Assert.Equal(new TravelsScreenPlace(2, 2, 2, 1), reading.Place);
        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f), reading.State);
        Assert.Equal(TravelsLensState.None, spot.Evaluate(Frame(new Vector3(504, 112, -4777), North)));
        Assert.NotEqual(new TravelsScreenPlace(2, 2, 3, 1), reading.Place);
    }

    /// <summary>
    ///     Each fade is one minus a PRODUCT of eases (D4: any one quantity can end the lens), seen only when two
    ///     quantities move at once: side 10.5 and height 8.5 (each u = 1/4, ease 0.84375) fade exactly 0.2880859375,
    ///     the art 1; along 7.5 and side 2.75 (the art's u = 1/4 each) fade the art exactly 0.2880859375, the geometry
    ///     0.001438; yaw 3 and pitch 2 degrees at the canonical eye fade 0.14057 (5 places), the art 0. Controls that
    ///     must fail: one minus the least ease (also the largest of the one-minus) gives 0.15625, a clamped sum of the
    ///     one-minus gives 0.3125; for yaw and pitch 0.078929 and 0.145848.
    /// </summary>
    [Fact]
    public void EachFade_IsOneMinusAProductOfEases()
    {
        var spot = Scene();

        var sideAndHeight = At(spot, 370.5f, 120.5f, 407);
        Assert.Equal(0.2880859375f, sideAndHeight.Fade);
        Assert.Equal(1f, sideAndHeight.ArtFade);
        Assert.NotEqual(0.15625f, sideAndHeight.Fade);
        Assert.NotEqual(0.3125f, sideAndHeight.Fade);

        var alongAndSide = At(spot, 362.75f, 112, 399.5f);
        Assert.Equal(0.2880859375f, alongAndSide.ArtFade);
        Assert.Equal(0.001438, alongAndSide.Fade, 6);
        Assert.NotEqual(0.15625f, alongAndSide.ArtFade);
        Assert.NotEqual(0.3125f, alongAndSide.ArtFade);

        var turned = spot.Evaluate(Frame(CanonicalNorth, Turned(1, Degrees(3), Degrees(2))));
        Assert.Equal(0.14057, turned.Fade, 5);
        Assert.Equal(0f, turned.ArtFade);
        Assert.True(Math.Abs(turned.Fade - 0.078929) > 1e-3, "one minus the least ease");
        Assert.True(Math.Abs(turned.Fade - 0.145848) > 1e-3, "a clamped sum of the one-minus");
    }

    /// <summary>
    ///     Every rule of the cell ahead is asked, not only rock (D2: the cell must be usable). Other art ahead: with map 3
    ///     (<c>floorIce.png</c>) east of the shown map, eye (700, 112, 360) facing east stands in (4, 2) and its cell 47
    ///     units ahead is map 3's (0, 2): the own cell is the spot, place (2, 4, 2, 2), canonical eye (601, 112, 360),
    ///     along 99, fade 0, art fade 1. Held twice ahead: with map 4 over row 4, eye (216, 112, 550) facing south stands
    ///     in (1, 3) and its cell ahead (1, 4) is held twice: place (2, 1, 3, 3), canonical eye (216, 112, 457), along 93.
    ///     Controls that must fail: a rock-only test of the cell ahead gives place (3, 0, 2, 2), along -45, and along -51.
    /// </summary>
    [Fact]
    public void TheCellAhead_MustBeUsableByEveryRule()
    {
        var otherArt = Assert.NotNull(Scene(EyeHeight, Part(3, 5, 0, 112f, Ice)).Read(new Vector3(700, 112, 360), East,
            true));
        Assert.Equal(new TravelsScreenPlace(2, 4, 2, 2), otherArt.Place);
        Assert.Equal(new Vector3(601, 112, 360), otherArt.CanonicalEye);
        Assert.Equal(99d, otherArt.Along);
        Assert.Equal(0f, otherArt.State.Fade);
        Assert.Equal(1f, otherArt.State.ArtFade);
        Assert.NotEqual(new TravelsScreenPlace(3, 0, 2, 2), otherArt.Place);

        var heldTwice = Assert.NotNull(Scene(EyeHeight, Part(4, 0, 4, 112f, Floor)).Read(new Vector3(216, 112, 550),
            South, true));
        Assert.Equal(new TravelsScreenPlace(2, 1, 3, 3), heldTwice.Place);
        Assert.Equal(new Vector3(216, 112, 457), heldTwice.CanonicalEye);
        Assert.Equal(93d, heldTwice.Along);
        Assert.Equal(0f, heldTwice.State.Fade);
        Assert.Equal(1f, heldTwice.State.ArtFade);
        Assert.NotEqual(-51d, heldTwice.Along);
    }

    /// <summary>
    ///     The height's gone value is a quarter of the SHOWN map's eye height: at e = 120 its canonical eye
    ///     (360, 120, 407) is (0, north, 0), and 9 units above it (h = 9, gone 30, u = 7 / 28 = 1/4) fades exactly
    ///     0.15625, the art 1 (9 is past its 8). Control that must fail: a fixed gone value of 28 gives u = 7 / 26 and a
    ///     fade of 0.178426.
    /// </summary>
    [Fact]
    public void TheHeightsGoneValue_IsAQuarterOfTheShownEyeHeight()
    {
        var spot = Scene(eyeHeight: 120f);

        Assert.Equal(new TravelsLensState(0f, new Vector3(0, 0, -1), 0f),
            spot.Evaluate(Frame(new Vector3(360, 120, 407), North)));
        var raised = At(spot, 360, 129, 407);
        Assert.Equal(0.15625f, raised.Fade);
        Assert.Equal(1f, raised.ArtFade);
        Assert.True(Math.Abs(raised.Fade - 0.178426) > 1e-3, "a fixed gone value of 28");
    }

    /// <summary>
    ///     A spot is refused a shape it cannot read: no map; a grid not the size it is placed at; a shown eye height of 8
    ///     or below (a quarter of it would not pass the height's plateau of 2) or not finite; a null snapshot. Control
    ///     that must fail: 8.5 is accepted.
    /// </summary>
    [Fact]
    public void Of_RefusesAShapeItCannotRead()
    {
        var misplaced = new TravelsSnapshotPart(new TravelsSnapPart(2, 0, 0, 6), Grid(5), EyeHeight, Floor);

        Assert.Throws<ArgumentException>(() => TravelsGameSpot.Of(Array.Empty<TravelsSnapshotPart>()));
        Assert.Throws<ArgumentException>(() => TravelsGameSpot.Of([misplaced]));
        Assert.Throws<ArgumentOutOfRangeException>(() => Scene(8f));
        Assert.Throws<ArgumentOutOfRangeException>(() => Scene(float.NaN));
        Assert.Throws<ArgumentNullException>(() => TravelsGameSpot.For(null!));
        Assert.Equal(8.5f, Scene(8.5f).EyeHeight);
    }

    /// <summary>Asserts an ease is exactly 1 at its plateau and exactly 0 at its gone value.</summary>
    private static void AssertEnds(double plateau, double gone)
    {
        Assert.Equal(1d, TravelsGameSpot.Ease(plateau, plateau, gone));
        Assert.Equal(0d, TravelsGameSpot.Ease(gone, plateau, gone));
    }

    /// <summary>The state at an eye looking north.</summary>
    private static TravelsLensState At(TravelsGameSpot spot, float x, float y, float z)
    {
        return spot.Evaluate(Frame(new Vector3(x, y, z), North));
    }
}
