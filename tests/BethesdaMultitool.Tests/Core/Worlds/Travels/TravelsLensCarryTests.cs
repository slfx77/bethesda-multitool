using System.Numerics;
using BethesdaMultitool.Core.Formats.Travels;
using BethesdaMultitool.Core.Formats.Travels.Generation;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Worlds.Travels;
using Slfx77.Multitool.Core.Maps;
using Slfx77.Multitool.Core.Presentation;
using Slfx77.Multitool.Core.Worlds;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Travels;

/// <summary>
///     The Game lens switch's carry across its reopen (<see cref="TravelsLensCarryRules" />, design d20 D9) and the
///     lens pose it lands on (<see cref="TravelsSceneCamera.LensPose" />). Map 2 of the two-arm test graph stands at
///     scene origin (0, -35), world (0, 0, -5040); a canonical eye facing north of its cell (x, y) is at (144 x + 72,
///     h, -5040 + 144 y + 119).
/// </summary>
public sealed class TravelsLensCarryTests
{
    private const string MapTwo = "travels/dungeon/2";
    private const string MapThree = "travels/dungeon/3";
    private const float Eye = 111.972f;

    private static readonly CameraLens Lens = CameraLens.Perspective(1, 1, 100_000);
    private static readonly CameraNavigationLimits Limits = new(0.01, 100_000, 0.01f, 100_000);

    /// <summary>Repeated toggles rebase a pending lens target or a mounted doorway and retain the state of each.</summary>
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void RepeatedLensToggle_DistinguishesTheReopenTargetFromAnUnfinishedDoorway(bool lensOn, bool originalArt)
    {
        var lens = new TravelsLensCarry(MapTwo, 4, lensOn, Camera(new Vector3(720, 100, -360), -Vector3.UnitZ),
            CameraMotionMode.Walk, true, originalArt, new TravelsWalkState(BethesdaGame.Stormhold, 2, 5, 13, 1))
        {
            MapView = new MapViewportState(new MapPoint(9, -3), 11.25, 500, 700),
            Translation = new Vector3(144, 0, -288)
        };

        var waiting = AssertRebased(lens, lens.ForLensReopen(MapThree, MapTwo, 5), 5);
        AssertRebased(lens, waiting.ForLensReopen(null, MapTwo, 6), 6);
        Assert.Null(lens.ForLensReopen(MapThree, null, 5));
        Assert.Null(lens.ForLensReopen(null, MapThree, 5));

        var singlePane = lens with { Split = false, MapView = null };
        AssertRebased(singlePane, singlePane.ForLensReopen(MapTwo, null, 5), 5);

        var doorway = new TravelsLensCarry(MapThree, 7, !lensOn, Camera(new Vector3(-480, 92, 144), Vector3.UnitX),
            CameraMotionMode.Fly, true, !originalArt, new TravelsWalkState(BethesdaGame.Dawnstar, 3, 20, 4, 2))
        {
            LeftEntryId = MapTwo,
            MapView = new MapViewportState(new MapPoint(-13, 8), 5.75, 740, 510),
            Translation = new Vector3(-288, 0, 5040)
        };
        Assert.Null(doorway.ForLensReopen(MapTwo, MapThree, 7));
        var arrived = doorway.ForLensReopen(MapThree, null, 12);
        AssertRebased(doorway, arrived, 12);

        static TravelsLensCarry AssertRebased(TravelsLensCarry before, TravelsLensCarry? after, long generation)
        {
            Assert.NotNull(after);
            Assert.Equal(before.EntryId, after.EntryId);
            Assert.Equal(generation, after.FromGeneration);
            Assert.Equal(before.LensOn, after.LensOn);
            Assert.Same(before.Camera, after.Camera);
            Assert.Equal(before.Mode, after.Mode);
            Assert.Equal(before.Split, after.Split);
            Assert.Equal(before.OriginalArt, after.OriginalArt);
            Assert.Equal(before.WalkPlace, after.WalkPlace);
            Assert.Null(after.LeftEntryId);
            Assert.Equal(before.Translation, after.Translation);
            Assert.Same(before.MapView, after.MapView);
            return after;
        }
    }

    /// <summary>The split preserves a deliberately panned and zoomed map through a new generation of the same entry.</summary>
    [Fact]
    public void SplitMap_ReopenCarriesCenterAndScaleOnlyAcrossMatchingPresentations()
    {
        var original = new MapViewportState(new MapPoint(-12.25, 31.75), 28.1, 498, 842);
        var oldEntry = new WorldEntry(MapTwo, "", WorldEntryKind.Level, "maps", WorldCapabilities.Map2D, 4);
        var reopened = new WorldEntry(MapTwo, "", WorldEntryKind.Level, "maps", WorldCapabilities.Map2D, 5);
        var other = new WorldEntry(MapThree, "", WorldEntryKind.Level, "maps", WorldCapabilities.Map2D, 5);
        var split = new TravelsSplitView(MapTwo, TravelsSplitView.ViewFor(MapTwo, 4, oldEntry, original));

        var restored = TravelsSplitView.ViewFor(split.EntryId, 5, reopened, split.MapView);
        Assert.NotNull(restored);
        Assert.Equal(original.Center, restored.Center);
        Assert.Equal(original.Scale, restored.Scale);
        Assert.Null(TravelsSplitView.ViewFor(split.EntryId, 5, oldEntry, split.MapView));
        Assert.Null(TravelsSplitView.ViewFor(split.EntryId, 5, other, split.MapView));
        Assert.Null(TravelsSplitView.ViewFor(split.EntryId, 5, null, split.MapView));
    }

    /// <summary>
    ///     The lens pose of map 2's (17, 34) facing north, eye height 100: (2520, 100, -25), looking (0, 0, -1); facing
    ///     east from (0, 0): (25, 100, -4968), looking (1, 0, 0) (the cell's middle, 47 units back against the facing).
    ///     Controls that must fail: a pose at the cell's middle gives Z -72; one 47 units forward gives Z -119.
    /// </summary>
    [Fact]
    public void LensPose_StandsFortySevenUnitsBackLevelAndUnturned()
    {
        var origin = new Vector3(0, 0, -5040);

        var north = TravelsSceneCamera.LensPose(origin, 17, 34, 1, 100f);
        Assert.Equal(new Vector3(2520, 100, -25), north.Position);
        Assert.Equal(-Vector3.UnitZ, north.Forward);
        var east = TravelsSceneCamera.LensPose(origin, 0, 0, 2, 100f);
        Assert.Equal(new Vector3(25, 100, -4968), east.Position);
        Assert.Equal(Vector3.UnitX, east.Forward);
    }

    /// <summary>
    ///     A carry made from source generation 4: it waits while the presenter is not ready (on any entry), while the
    ///     closed source is still current (4 of 4), while the presenter still shows generation 4 under source 5, and on
    ///     the carried entry while no camera is read; it is dropped when generation 5 is ready on map 3 (with or
    ///     without a camera); it applies on map 2 of generation 5. Controls that must fail: a rule without the carry's
    ///     generation applies on the closed source's scene; one that dropped a presenter behind the source drops at 4
    ///     of 5; one that checked the entry before readiness drops a presenter not ready on map 3; one that waited for
    ///     a camera before the entry keeps a carry ready on map 3.
    /// </summary>
    [Fact]
    public void Decide_WaitsForTheReopenedScene_DropsAnotherEntry_AppliesOnce()
    {
        var carry = new TravelsLensCarry(MapTwo, 4, false, Camera(new Vector3(100, 100, -100), -Vector3.UnitZ),
            CameraMotionMode.Fly, false, false, null);
        var current = Camera(Vector3.Zero, Vector3.UnitX);

        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(false, MapTwo, 5, 5, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(false, MapThree, 5, 5, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(true, MapTwo, 4, 4, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(true, MapThree, 4, 4, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(true, MapTwo, 4, 5, current));
        Assert.Equal(TravelsCarryVerdict.Wait, Verdict(true, MapTwo, 5, 5, null));
        Assert.Equal(TravelsCarryVerdict.Drop, Verdict(true, MapThree, 5, 5, current));
        Assert.Equal(TravelsCarryVerdict.Drop, Verdict(true, MapThree, 5, 5, null));
        Assert.Equal(TravelsCarryVerdict.Apply, Verdict(true, MapTwo, 5, 5, current));

        TravelsCarryVerdict Verdict(bool ready, string entry, long presented, long source,
            CameraNavigationState? camera)
        {
            return TravelsLensCarryRules.Decide(carry, ready, entry, presented, source, null, camera).Verdict;
        }
    }

    /// <summary>
    ///     Turning the lens off puts back the exact carried camera (its eye and pivot), seen through the new scene's
    ///     lens and limits; a camera looking straight down comes back too (its own roll, never the world's up as the
    ///     hint); under limits closer than its distance, its eye and direction 50 units to the pivot; 90,000 units from
    ///     the origin under limits farther than its distance, 200 units to the pivot (a millionth of the limit would
    ///     sit inside the Float32 rounding there). Controls that must fail: a carry that kept the new scene's start
    ///     pose gives the current camera's eye; one that rebuilt the camera with the world's up refuses the camera
    ///     looking down (null).
    /// </summary>
    [Fact]
    public void LensOff_PutsBackTheExactCamera()
    {
        var carried = Camera(new Vector3(1234.5f, 98.25f, -777.75f), Vector3.Normalize(new Vector3(0.3f, -0.1f, -1f)));
        var current = Camera(Vector3.Zero, Vector3.UnitX);

        var decision = Off(carried, current);
        Assert.Equal(TravelsCarryVerdict.Apply, decision.Verdict);
        Assert.NotNull(decision.Camera);
        Assert.Equal(carried.Pose.Position, decision.Camera.Pose.Position);
        Assert.Equal(carried.Pivot, decision.Camera.Pivot);

        var down = new CameraNavigationState(new Vector3(1000, 300, -500), new Vector3(1000, 200, -500),
            -Vector3.UnitZ, Lens, Limits);
        var looking = Off(down, current).Camera;
        Assert.NotNull(looking);
        Assert.Equal(down.Pivot, looking.Pivot);
        Assert.Equal(-Vector3.UnitY, looking.Pose.Forward);

        var near = new CameraNavigationState(Vector3.Zero, Vector3.UnitX * 10, Vector3.UnitY, Lens,
            new CameraNavigationLimits(0.01, 50, 0.01f, 100_000));
        var clamped = Off(carried, near).Camera;
        Assert.NotNull(clamped);
        Assert.Equal(carried.Pose.Position, clamped.Pose.Position);
        Assert.Equal(50, clamped.Distance, 1e-3);
        Assert.Equal(carried.Pose.Forward.X, clamped.Pose.Forward.X, 1e-5f);
        Assert.Equal(carried.Pose.Forward.Z, clamped.Pose.Forward.Z, 1e-5f);

        var away = Camera(new Vector3(90000, 100, -90000), Vector3.Normalize(new Vector3(0.3f, -0.1f, -1f)));
        var wide = new CameraNavigationState(Vector3.Zero, Vector3.UnitX * 300, Vector3.UnitY, Lens,
            new CameraNavigationLimits(200, 100_000, 0.01f, 100_000));
        var pushed = Off(away, wide).Camera;
        Assert.NotNull(pushed);
        Assert.Equal(away.Pose.Position, pushed.Pose.Position);
        Assert.Equal(200, pushed.Distance, 0.05);

        static TravelsCarryDecision Off(CameraNavigationState camera, CameraNavigationState now)
        {
            var carry = new TravelsLensCarry(MapTwo, 6, false, camera, CameraMotionMode.Walk, true, false, null);
            return TravelsLensCarryRules.Decide(carry, true, MapTwo, 7, 7, null, now);
        }
    }

    /// <summary>
    ///     Turning the lens on lands on the nearest lens spot at the shown map's eye height, whatever the carried eye's
    ///     height (500): a carried eye at map 2's rock (19, 34), facing north, lands at (17, 34) (288 units, against
    ///     322 for (17, 33)), the lens pose (2520, h, -25) looking north. A map beyond the east edge is a lens spot
    ///     only with the shown map's picture AND eye height: an eye standing in its open cell (0, 34) at (5112, 500,
    ///     -25) lands in map 2 while the picture or the eye height differs, and in that map with both equal. With no
    ///     snapshot, or a snapshot of another map than the carried entry's, the presenter's start pose stays (no
    ///     camera). Controls that must fail: a landing that kept the carried height gives Y 500; one that ignored the
    ///     eye height, or the picture, takes (5112, h, -25); one that kept the free camera gives (2808, 500, -25); one
    ///     that ignored the snapshot's map lands for map 3's carry.
    /// </summary>
    [Fact]
    public void LensOn_LandsOnTheNearestLensSpotOfTheShownArt()
    {
        var snapshot = MapTwoSnapshot(Grid(35, [(17, 34), (17, 33)]), Grid(35, [(0, 34)]), Eye, "other.png");

        var rock = Land(snapshot, MapTwo, new Vector3(2808, 500, -25));
        Assert.NotNull(rock);
        Assert.Equal(new Vector3(2520, Eye, -25), rock.Pose.Position);
        Assert.Equal(-Vector3.UnitZ, rock.Pose.Forward);

        Assert.Equal(new Vector3(2520, Eye, -25), Land(snapshot, MapTwo, new Vector3(5112, 500, -25))?.Pose.Position);
        var lower = snapshot with
        {
            Parts = [snapshot.Parts[0] with { FloorPicture = "floor3.png", EyeHeight = 100f }]
        };
        Assert.Equal(new Vector3(2520, Eye, -25), Land(lower, MapTwo, new Vector3(5112, 500, -25))?.Pose.Position);
        var same = snapshot with { Parts = [snapshot.Parts[0] with { FloorPicture = "floor3.png" }] };
        Assert.Equal(new Vector3(5112, Eye, -25), Land(same, MapTwo, new Vector3(5112, 500, -25))?.Pose.Position);

        Assert.Null(Land(null, MapTwo, new Vector3(2808, 500, -25)));
        Assert.Null(Land(snapshot, MapThree, new Vector3(2808, 500, -25)));
    }

    /// <summary>
    ///     The lens never lands where the game lets no player stand: with a person (32) at map 2's (17, 34), a carried
    ///     eye at the rock (19, 34) lands at (17, 33), (2520, h, -169), 322 units away. Control that must fail: a rule
    ///     refusing only rock lands on the person at (2520, h, -25).
    /// </summary>
    [Fact]
    public void LensOn_NeverLandsOnAPerson()
    {
        var cells = Cells(35, [(17, 33)]);
        cells[TravelsInteriorGrid.Offset(35, 17, 34)] = (byte)TravelsCellBits.Person;
        var snapshot = MapTwoSnapshot(new TravelsInteriorGrid(35, cells), Grid(35, []), Eye, "other.png");

        Assert.Equal(new Vector3(2520, Eye, -169), Land(snapshot, MapTwo, new Vector3(2808, Eye, -25))?.Pose.Position);
    }

    /// <summary>
    ///     The camera a lens-on carry from a camera at an eye looking north lands, on the entry of generation 3.
    /// </summary>
    private static CameraNavigationState? Land(TravelsSceneSnapshot? snapshot, string entryId, Vector3 eye)
    {
        var carry = new TravelsLensCarry(entryId, 2, true, Camera(eye, -Vector3.UnitZ), CameraMotionMode.Fly, false,
            false, null);
        var decision = TravelsLensCarryRules.Decide(carry, true, entryId, 3, 3, snapshot,
            Camera(Vector3.Zero, Vector3.UnitX));
        Assert.Equal(TravelsCarryVerdict.Apply, decision.Verdict);
        return decision.Camera;
    }

    /// <summary>
    ///     Map 2's snapshot with the shown art's eye height and the picture <c>floor3.png</c>, and one map (3) beyond
    ///     the east edge at (35, -35) with its own grid, eye height and picture.
    /// </summary>
    private static TravelsSceneSnapshot MapTwoSnapshot(TravelsInteriorGrid grid, TravelsInteriorGrid beyondGrid,
        float beyondEye, string beyondPicture)
    {
        var map = TravelsDungeonLayout.Build(TravelsWorldTestData.Graph()).Map(2);
        Assert.NotNull(map);
        var beyond = new TravelsSceneNeighbor(TravelsEdge.East, 3, 35, 35, -35, 35, -35, 0, true);
        return new TravelsSceneSnapshot(map, grid, Eye, "floor3.png",
            [new TravelsScenePart(beyond, beyondGrid, 139f, beyondEye, beyondPicture)]);
    }

    /// <summary>A camera at an eye looking along a direction, 100 units to its pivot.</summary>
    private static CameraNavigationState Camera(Vector3 eye, Vector3 forward)
    {
        return new CameraNavigationState(eye, eye + forward * 100, Vector3.UnitY, Lens, Limits);
    }

    /// <summary>A square grid of rock with the given cells open.</summary>
    private static TravelsInteriorGrid Grid(int size, (int X, int Y)[] open)
    {
        return new TravelsInteriorGrid(size, Cells(size, open));
    }

    /// <summary>The cells of a square grid of rock with the given cells open, in the engine's order.</summary>
    private static byte[] Cells(int size, (int X, int Y)[] open)
    {
        var cells = new byte[size * size];
        Array.Fill(cells, (byte)TravelsCellBits.Rock);
        foreach (var (x, y) in open)
        {
            cells[TravelsInteriorGrid.Offset(size, x, y)] = (byte)TravelsCellBits.Open;
        }

        return cells;
    }
}
