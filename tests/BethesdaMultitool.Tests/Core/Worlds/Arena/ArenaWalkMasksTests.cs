using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The walk-masks rules of <see cref="ArenaVoxelCollision" /> against ACD.EXE v1.07 as the walk-masks investigator and an
///     independent verifier emulated it (2026-10-13; <c>TestOutput/arena-walk-masks-re-20261013</c> and
///     <c>arena-walk-masks-re-verify-20261013</c>, binding): the investigator's section 4 cases with the verifier's corrections
///     C3, C9, C10 and C11, each with the near miss it rules out. Expected cell sets were checked against the verifier's
///     emulation-checked model of the body test (<c>scripts/vw_model.py</c>).
/// </summary>
/// <remarks>
///     A 21 x 21 interior; the voxel under test is (10, 10), whose body-grid cell (cx, cz) is centered at native
///     (1,280 + 8 cx + 4, 1,280 + 8 cz + 4). Document X is 2,688 - native x. The fixture .INF's @FLATS: flats 0..4 plain, flat
///     5 F:1 (a collider), flat 6 F:0, and flat 7 F:1 named by <c>*ITEM 40</c> (so the level loader makes it an entity). An
///     interior pool (FLOR 0x0D00) puts the swimming eye at -25, the ground at -85.
/// </remarks>
public sealed class ArenaWalkMasksTests
{
    /// <summary>The level's side in voxels.</summary>
    private const int Size = 21;

    /// <summary>The native x and z where voxel (10, 10) starts.</summary>
    private const int Origin = 1280;

    /// <summary>An interior swimmer's eye (0000:FA06).</summary>
    private const float Swimmer = -25f;

    /// <summary>The ground under an interior swimmer: its eye less 60.</summary>
    private const float PoolGround = -85f;

    private const string FlatsInf =
        "@FLOORS\r\nfloor.img\r\n\r\n@FLATS\r\nf0.img\r\nf1.img\r\nf2.img\r\nf3.img\r\nf4.img\r\nflat5.img F:1\r\n" +
        "flat6.img F:0\r\n*ITEM 40\r\nflat7.img F:1\r\n";

    private static readonly Vector3 Up = Vector3.UnitY;

    /// <summary>
    ///     Each kind's mask in its own voxel at an eye of 60 (0000:FB81..FC57; verifier C1 and C1b): a wall, a transparent wall
    ///     without bit 0x100 and an edge plate with it block all 256 cells; a transparent wall with the bit, an edge plate
    ///     without it, the unknown nibbles, a flat without F bit 0, an entity-hook flat (0x8205) and a flat ITEM[32..81] names
    ///     (0x8007, made an entity at load) block none; a collider flat blocks the 40-cell diamond; a diagonal its 100-cell band,
    ///     BandMain (holding the corners (0, 0) and (15, 15)) with the bit clear and BandAnti ((0, 15), (15, 0)) with it set. The
    ///     closed door 0xB005 blocks all 256 cells in the game and none here, the stated choice (BMT has no click verb). Near
    ///     misses ruled out: BMT's former kinds (every transparent wall and diagonal whole, no edge plate, no flat), the
    ///     inverted transparent and edge readings, a whole-voxel diagonal or flat, the bands swapped, the entity bit ignored.
    /// </summary>
    [Fact]
    public void Masks_EachKindStampsItsShape_InNativeCells()
    {
        var all = Cells(static (_, _) => true);
        var none = new HashSet<(int Cx, int Cz)>();
        var diamond = Cells(static (cx, cz) => Math.Abs(2 * cx - 15) + Math.Abs(2 * cz - 15) <= 8);
        var main = Cells(static (cx, cz) => Math.Abs(cx - cz) <= 3);
        var anti = Cells(static (cx, cz) => Math.Abs(cx + cz - 15) <= 3);
        (ushort Word, HashSet<(int Cx, int Cz)> Blocked)[] cases =
        [
            (0x0101, all), (0x9005, all), (0xA105, all), (0x9105, none), (0xA005, none), (0xB005, none),
            (0xC005, none), (0xE005, none), (0xF005, none), (0x8006, none), (0x8205, none), (0x8007, none),
            (0x8005, diamond), (0xD005, main), (0xD105, anti)
        ];

        foreach (var (word, expected) in cases)
        {
            var blocked = BlockedCells(Level((10, 10, word, 0)), 60);
            Assert.True(expected.SetEquals(blocked),
                "word 0x" + word.ToString("X4", CultureInfo.InvariantCulture) + " blocks " + blocked.Count);
        }

        Assert.Equal(40, diamond.Count);
        Assert.Equal(100, main.Count);
        Assert.Equal(100, anti.Count);
        Assert.Contains((0, 0), main);
        Assert.Contains((15, 15), main);
        Assert.Contains((0, 15), anti);
        Assert.Contains((15, 0), anti);
        Assert.False(main.SetEquals(anti));
        Assert.Equal(ArenaWalkShape.None, Level((10, 10, 0xB005, 0)).ShapeAt(10, 10, 60));
        Assert.Equal(ArenaWalkShape.Diamond, Level((10, 10, 0x8005, 0)).ShapeAt(10, 10, 60));
    }

    /// <summary>
    ///     A neighbor stamps its shape shifted 11 cells away from it (DGROUP:E7B8): an edge plate 0xA105 west of the voxel
    ///     (column 9) blocks columns 0..4, 80 cells; a diagonal 0xD005 there blocks 29 cells, rows 8..15 with columns
    ///     max(0, row - 14)..min(4, row - 8), row 15 holding columns 1..4 (verifier C3; the investigator's columns
    ///     0..min(row - 8, 4) would give 30); at (11, 11) it blocks 23; a collider flat at (9, 10) blocks (0, 7) and (0, 8),
    ///     one at (9, 9) nothing; a ring of eight collider flats blocks exactly the eight mid-edge cells, where a true square
    ///     body of half side 40 against the diamonds would block 48 (40 cells differ).
    /// </summary>
    [Fact]
    public void Masks_ReachNeighborsThroughTheElevenCellShift()
    {
        var edge = BlockedCells(Level((9, 10, 0xA105, 0)), 60);
        var band = BlockedCells(Level((9, 10, 0xD005, 0)), 60);
        var corner = BlockedCells(Level((11, 11, 0xD005, 0)), 60);
        var flatWest = BlockedCells(Level((9, 10, 0x8005, 0)), 60);
        var flatCorner = BlockedCells(Level((9, 9, 0x8005, 0)), 60);
        var ring = BlockedCells(Level((9, 9, 0x8005, 0), (10, 9, 0x8005, 0), (11, 9, 0x8005, 0), (9, 10, 0x8005, 0),
            (11, 10, 0x8005, 0), (9, 11, 0x8005, 0), (10, 11, 0x8005, 0), (11, 11, 0x8005, 0)), 60);

        Assert.True(Cells(static (cx, _) => cx <= 4).SetEquals(edge));
        Assert.Equal(80, edge.Count);
        var expectedBand = Cells(static (cx, cz) => cz >= 8 && cx >= Math.Max(0, cz - 14) && cx <= Math.Min(4, cz - 8));
        Assert.Equal(29, expectedBand.Count);
        Assert.True(expectedBand.SetEquals(band));
        Assert.Equal([1, 2, 3, 4], band.Where(static cell => cell.Cz == 15).Select(static cell => cell.Cx).Order());
        Assert.Equal(30, Cells(static (cx, cz) => cz >= 8 && cx <= Math.Min(4, cz - 8)).Count);
        Assert.Equal(23, corner.Count);
        Assert.True(new HashSet<(int Cx, int Cz)> { (0, 7), (0, 8) }.SetEquals(flatWest));
        Assert.Empty(flatCorner);
        var mids = new HashSet<(int Cx, int Cz)> { (0, 7), (0, 8), (15, 7), (15, 8), (7, 0), (8, 0), (7, 15), (8, 15) };
        Assert.True(mids.SetEquals(ring));
        var square = Cells(static (cx, cz) => SquareBodyMeetsARingDiamond(8 * cx + 4, 8 * cz + 4));
        Assert.Equal(48, square.Count);
        Assert.Equal(40, square.Count(cell => !ring.Contains(cell)) + ring.Count(cell => !square.Contains(cell)));
    }

    /// <summary>
    ///     The bands are counted in NATIVE cells, also through the document frame the camera works in: with 0xD005
    ///     (BandMain) native cell (2, 13) of voxel (10, 10) is free and with 0xD105 (BandAnti) it is blocked; a reading in
    ///     document cells (cx counted from the voxel's east side, 15 - cx) would test cell (13, 13), which BandMain blocks.
    /// </summary>
    [Fact]
    public void Diagonal_BandsAreNativeCells_ThroughTheDocumentFrame()
    {
        var main = Level((10, 10, 0xD005, 0));
        var anti = Level((10, 10, 0xD105, 0));

        Assert.True(IsFree(main, Origin + 20, Origin + 108));
        Assert.False(IsFree(anti, Origin + 20, Origin + 108));
        Assert.False(IsFree(main, Origin + 108, Origin + 108));
    }

    /// <summary>
    ///     Below an eye of 60 the body is tested against FLOR (0000:F6AF..F6BD, FB88..FB97; verifier C2): a pool at (10, 10)
    ///     among floors leaves cells 5..10 x 5..10 free (220 blocked); walls over the pool and beside it change nothing (MAP1
    ///     tested too would block all 256, as the wall does at 60); a pool of two voxels frees columns 5..15 (190 blocked); at
    ///     an eye of 60 nothing blocks (the FLOR rule at 60 too would block 220), at 59 the 220; an eye 0.0005 under 60 is not
    ///     swimming (<see cref="ArenaVoxelCollision.SwimTolerance" />). Off the level and on a floor the swim shape is Full, in a
    ///     pool None.
    /// </summary>
    [Fact]
    public void Swim_TestsFlorBelowTheBaseEye_AndIgnoresMap1()
    {
        var pool = Level((10, 10, 0, 0x0D00));
        var walled = Level((10, 10, 0x0101, 0x0D00), (9, 10, 0x0101, 0));
        var pair = Level((10, 10, 0, 0x0D00), (11, 10, 0, 0x0D00));
        var square = Cells(static (cx, cz) => cx is < 5 or > 10 || cz is < 5 or > 10);
        var wide = Cells(static (cx, cz) => cx < 5 || cz is < 5 or > 10);

        Assert.Equal(220, square.Count);
        Assert.True(square.SetEquals(BlockedCells(pool, Swimmer)));
        Assert.True(square.SetEquals(BlockedCells(walled, Swimmer)));
        Assert.Equal(256, BlockedCells(walled, 60).Count);
        Assert.Equal(190, wide.Count);
        Assert.True(wide.SetEquals(BlockedCells(pair, Swimmer)));
        Assert.Empty(BlockedCells(pool, 60));
        Assert.True(square.SetEquals(BlockedCells(pool, 59)));
        Assert.Empty(BlockedCells(pool, 60 - 0.0005f));
        Assert.Equal(ArenaWalkShape.None, pool.ShapeAt(10, 10, Swimmer));
        Assert.Equal(ArenaWalkShape.Full, pool.ShapeAt(11, 10, Swimmer));
        Assert.Equal(ArenaWalkShape.Full, pool.ShapeAt(-1, 10, Swimmer));
        Assert.Equal(ArenaWalkShape.None, walled.ShapeAt(10, 10, Swimmer));
    }

    /// <summary>
    ///     A swimmer passes under a wall whose floor is a chasm, as the game does (verifier C2, emulated end to end): from the
    ///     center of a pool at (10, 10), 20 units at a time west, under the wall over the pool at (11, 10) and into the pool at
    ///     (12, 10), ending at native 1,604 (offset 68; the next step reaches offset 88, and the wall over the floor at
    ///     (13, 10) refuses the climb), its eye at -25 throughout. Control (C10): with (11, 10) a floor under the same wall the
    ///     swimmer stops at offset 84 in its own pool, the climb refused because the destination is blocked at 60. A swim rule
    ///     that also tested MAP1 would stop the first walk there too.
    /// </summary>
    [Fact]
    public void Swim_PassesUnderAWallWhoseFloorIsAChasm_AndAFloorStopsIt()
    {
        var corridor = Level((10, 10, 0, 0x0D00), (11, 10, 0x0101, 0x0D00), (12, 10, 0, 0x0D00), (13, 10, 0x0101, 0));
        var walled = Level((10, 10, 0, 0x0D00), (11, 10, 0x0101, 0));
        var start = new Vector3(Origin + 64, Swimmer, Origin + 64);
        var west = new Vector3(20, 0, 0);

        var through = Walk(corridor, start, west, 40);
        var stopped = Walk(walled, start, west, 40);

        Assert.Equal(13, through.Count);
        Assert.Equal(1604f, through[^1].X);
        Assert.Contains(through, static eye => eye.X is >= 1408 and < 1536);
        Assert.All(through, static eye => Assert.Equal(Swimmer, eye.Y));
        var only = Assert.Single(stopped);
        Assert.Equal(new Vector3(1364, Swimmer, Origin + 64), only);
    }

    /// <summary>
    ///     The climb and its control (C10): BMT's heading is the requested displacement's, so a swimmer walking straight at a
    ///     clear floor edge always climbs: heading 0x80 (west) from the pool's center climbs on its second step, stands at 60
    ///     on the rim (the ground there is 0) and walks on to (11, 10) at 60. Heading 0x60, 22.5 degrees off the axis, never
    ///     climbs: the swimmer slides into the free square's corner (native offsets at most 87) and stays at -25. A climb that
    ///     ignored the heading would leave the pool at 0x60 too.
    /// </summary>
    [Fact]
    public void Climb_FacingTheEdgeStandsUp_OffTheAxisStaysInThePool()
    {
        var pool = Level((10, 10, 0, 0x0D00));
        var start = new Vector3(Origin + 64, Swimmer, Origin + 64);

        var facing = Walk(pool, start, NativeStep(0x80), 4);
        var oblique = Walk(pool, start, NativeStep(0x60), 40);

        Assert.Equal(4, facing.Count);
        Assert.Equal(Swimmer, facing[0].Y);
        Assert.Equal([60f, 60f, 60f], facing.Skip(1).Select(static eye => eye.Y));
        Assert.InRange(facing[^1].X, 1408f, 1535f);
        Assert.Equal(3, oblique.Count);
        Assert.All(oblique, static eye => Assert.Equal(Swimmer, eye.Y));
        Assert.InRange(oblique[^1].X, Origin + 40f, Origin + 87.99f);
        Assert.InRange(oblique[^1].Z, Origin + 40f, Origin + 87.99f);
    }

    /// <summary>
    ///     The climb window (0000:F955..F9C3; investigator and verifier, 2,048 of 2,048): a swimmer 15 units short of the free
    ///     square's edge on each axis, moving 20 units at each of the 512 headings, climbs (the whole move admitted although
    ///     the swim rule blocks its destination) at exactly the 32 headings [axis - 16, axis + 15]: 0x70..0x8F for +x (west),
    ///     0x170..0x18F for -x, 0x1F0..0x0F for +z and 0xF0..0x10F for -z. The near misses all fail the set: the inclusive
    ///     +/-16 window (33), [-15, +16], +/-0x20, any heading. A wall on the voxel beyond the edge refuses the climb; one on the
    ///     diagonal neighbor does not.
    /// </summary>
    [Fact]
    public void Climb_AdmitsExactlyThirtyTwoHeadingsPerAxis()
    {
        var plusX = Climbs(Level((10, 10, 0, 0x0D00)), 73, 64);
        var minusX = Climbs(Level((10, 10, 0, 0x0D00)), 55, 64);
        var plusZ = Climbs(Level((10, 10, 0, 0x0D00)), 64, 73);
        var minusZ = Climbs(Level((10, 10, 0, 0x0D00)), 64, 55);

        Assert.Equal(Enumerable.Range(0x70, 32), plusX);
        Assert.Equal(Enumerable.Range(0x170, 32), minusX);
        Assert.Equal(Enumerable.Range(0, 16).Concat(Enumerable.Range(0x1F0, 16)), plusZ);
        Assert.Equal(Enumerable.Range(0xF0, 32), minusZ);
        Assert.DoesNotContain(0x90, plusX);
        Assert.DoesNotContain(0x6F, plusX);
        Assert.DoesNotContain(0x80, Climbs(Level((10, 10, 0, 0x0D00), (11, 10, 0x0101, 0)), 73, 64));
        Assert.Contains(0x80, Climbs(Level((10, 10, 0, 0x0D00), (11, 9, 0x0101, 0)), 73, 64));
    }

    /// <summary>
    ///     The axis comes from each test's own delta and a tie picks x (verifier row 3, its tie control <c>vw_c3c_tie</c>): a
    ///     move of (8, 8) climbs facing 0x80 or 0x70 and not facing 0x000, 0x008, 0x1F8 or 0x090, where a tie read as z would
    ///     climb facing 0x000. The heading is the requested one for all three tests (C11): from 15 units short of the +x edge,
    ///     a move at heading 0x60 is refused whole and along x (0x60 lies outside the +x window) and slides along z; a heading
    ///     taken from each test's own delta would read the x-only test as 0x80 and climb.
    /// </summary>
    [Fact]
    public void Climb_TieTakesX_AndEveryTestKeepsTheRequestedHeading()
    {
        Assert.False(ArenaVoxelCollision.ClimbAdmits(0x000, 8, 8));
        Assert.False(ArenaVoxelCollision.ClimbAdmits(0x008, 8, 8));
        Assert.False(ArenaVoxelCollision.ClimbAdmits(0x1F8, 8, 8));
        Assert.False(ArenaVoxelCollision.ClimbAdmits(0x090, 8, 8));
        Assert.True(ArenaVoxelCollision.ClimbAdmits(0x080, 8, 8));
        Assert.True(ArenaVoxelCollision.ClimbAdmits(0x070, 8, 8));
        Assert.True(ArenaVoxelCollision.ClimbAdmits(0x000, 0, 8));
        Assert.Equal(0x80, ArenaVoxelCollision.NativeHeading(1, 0), 9);
        Assert.Equal(0x180, ArenaVoxelCollision.NativeHeading(-1, 0), 9);

        var token = TestContext.Current.CancellationToken;
        var pool = Level((10, 10, 0, 0x0D00));
        var request = ArenaWorldFrame.HeadingForward(0x60) * 20;
        var moved = pool.ResolveHorizontal(Document(Origin + 73, Swimmer, Origin + 64), request, Up, token);

        Assert.Equal(new Vector3(0, 0, request.Z), moved);
        Assert.True(ArenaVoxelCollision.ClimbAdmits(ArenaVoxelCollision.NativeHeading(-request.X, 0), -request.X, 0));
    }

    /// <summary>
    ///     The ground (verifier item 4): stepping from the floor at an eye of 60 into a pool, the ground stays 0 on the rim the
    ///     swim rule blocks (native offsets 0..39 and 88..127) and is the pool's -85 over the free square (40..87); BMT's former
    ///     rule gave -85 across the voxel. Over a pool under a flat without F bit 0, or under a platform walked under
    ///     (0x0601, 75..81), the game keeps the target of a walker from the floor: 0 at 60, the pool at -25 (the former rule
    ///     gave -85 at 60). Control: air over a pool gives -85 at 60. A swimmer's eye over a floor (where a climb crossing an
    ///     edge puts it) stands on that floor, 0, where the former rule gave none; on the rim a swimmer's ground is 0, so a
    ///     climb stands up.
    /// </summary>
    [Fact]
    public void Ground_RimStaleTargetAndTheSwimmersFloor()
    {
        var level = Level((10, 10, 0, 0x0D00), (12, 10, 0x8006, 0x0D00), (14, 10, 0x0601, 0x0D00));
        int[] offsets = [20, 39, 40, 64, 87, 88];

        Assert.Equal([0f, 0f, PoolGround, PoolGround, PoolGround, 0f],
            offsets.Select(offset => GroundAt(level, Origin + offset, Origin + 64, 60)));
        Assert.Equal(0f, GroundAt(level, Origin + 64, Origin + 20, 60));
        Assert.Equal(0f, GroundAt(level, 1536 + 64, Origin + 64, 60));
        Assert.Equal(PoolGround, GroundAt(level, 1536 + 64, Origin + 64, Swimmer));
        Assert.Equal(0f, GroundAt(level, 1792 + 64, Origin + 64, 60));
        Assert.Equal(PoolGround, GroundAt(level, 1792 + 64, Origin + 64, Swimmer));
        Assert.Equal(PoolGround, GroundAt(level, Origin + 64, Origin + 64, 60));
        Assert.Equal(0f, GroundAt(level, 1408 + 64, Origin + 64, Swimmer));
        Assert.Equal(0f, GroundAt(level, Origin + 100, Origin + 64, Swimmer));
        Assert.Equal(PoolGround, GroundAt(level, Origin + 64, Origin + 64, Swimmer));
    }

    /// <summary>
    ///     End to end through the Shared camera (the defect the verifier confirmed: BMT let a swimmer walk out of a pool under
    ///     the floor, its feet 85 below it), which walks the collision's walker members (<see cref="ArenaWalkerState" />):
    ///     seated in a pool at -25 and walking west at 364 units a second, facing the edge, the swimmer climbs as the game
    ///     does, held at the pool's center while its eye rises 6 a frame at the 18.2 Hz cap, 10.924 over each 0.1 s sample:
    ///     -14.076 and -3.152. Near miss: cycle 14's stateless members stood it at 60 on the rim at once and walked it on to
    ///     (11, 10) (the climb's frames: <see cref="ArenaWalkerStateTests" />).
    /// </summary>
    [Fact]
    public void Climb_ThroughTheSharedCamera_RisesWhileHeld()
    {
        var token = TestContext.Current.CancellationToken;
        var pool = Level((10, 10, 0, 0x0D00));
        var eye = Document(Origin + 64, Swimmer, Origin + 64);
        var camera = new CameraNavigationState(eye, eye - new Vector3(100, 0, 0), Vector3.UnitY,
            CameraLens.Perspective(1, 1, 100_000), new CameraNavigationLimits(0.01, 100_000, 0.01f, 100_000));
        var result = CameraMotion.Advance(camera,
            CameraMotion.Create(ArenaWalkMotion.Options, CameraMotionMode.Walk, pool), default, 0, pool, token);
        var eyes = new List<Vector3> { result.Camera.Pose.Position };
        for (var sample = 0; sample < 2; sample++)
        {
            result = CameraMotion.Advance(result.Camera, result.Motion, new CameraMotionInput(Vector3.UnitZ, default), 0.1f,
                pool, token);
            eyes.Add(result.Camera.Pose.Position);
        }

        Assert.Equal(Swimmer, eyes[0].Y);
        Assert.Equal(-14.0761f, eyes[1].Y, 1e-3f);
        Assert.Equal(-3.1522f, eyes[2].Y, 1e-3f);
        Assert.All(eyes, static position => Assert.Equal(Origin + 64f, Size * 128f - position.X));
    }

    /// <summary>
    ///     The start pose's open test is the body test at the voxel's center for an eye 60 above its floor (verifier C9): every
    ///     shape holds the center cell, so a collider flat, both diagonal bands, an edge plate with bit 0x100 and a transparent
    ///     wall without it close their voxel, while a transparent wall with the bit, a closed door (passable, the stated
    ///     choice), a flat without F bit 0, an entity flat and an edge plate without the bit leave it open. Treating only Full
    ///     as closed would open the flat and the bands; BMT's former kinds closed the passable transparent wall and opened the
    ///     flat and the blocking edge.
    /// </summary>
    [Fact]
    public void IsOpen_ClosesEveryVoxelWhoseShapeHoldsTheCenter()
    {
        var level = Level((2, 2, 0x8005, 0), (4, 2, 0xD005, 0), (6, 2, 0xD105, 0), (8, 2, 0xA105, 0), (10, 2, 0x9005, 0),
            (12, 2, 0x9105, 0), (14, 2, 0xB005, 0), (16, 2, 0x8006, 0), (18, 2, 0x8007, 0), (20, 2, 0xA005, 0));

        Assert.Equal([false, false, false, false, false, true, true, true, true, true],
            Enumerable.Range(1, 10).Select(index => level.IsOpen(2 * index, 2)));
    }

    /// <summary>Whether a true square body of half side 40 about a point of voxel (10, 10) meets a ring flat's diamond.</summary>
    private static bool SquareBodyMeetsARingDiamond(int x, int z)
    {
        for (var dz = -1; dz <= 1; dz++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                if ((dx, dz) == (0, 0))
                {
                    continue;
                }

                // The square [x - 40, x + 40] x [z - 40, z + 40] meets the L1 ball of radius 32 about the neighbor's center
                // when the center's L1 distance to the square is at most 32.
                var reachX = Math.Max(0, Math.Abs(x - (128 * dx + 64)) - 40);
                var reachZ = Math.Max(0, Math.Abs(z - (128 * dz + 64)) - 40);
                if (reachX + reachZ <= 32)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The cells of the body grid a predicate holds.</summary>
    private static HashSet<(int Cx, int Cz)> Cells(Func<int, int, bool> predicate)
    {
        var cells = new HashSet<(int Cx, int Cz)>();
        for (var cz = 0; cz < 16; cz++)
        {
            for (var cx = 0; cx < 16; cx++)
            {
                if (predicate(cx, cz))
                {
                    cells.Add((cx, cz));
                }
            }
        }

        return cells;
    }

    /// <summary>The cells of voxel (10, 10) whose center the body test blocks for an eye.</summary>
    private static HashSet<(int Cx, int Cz)> BlockedCells(ArenaVoxelCollision collision, float eye)
    {
        return Cells((cx, cz) => collision.IsBlocked(Origin + 8 * cx + 4, Origin + 8 * cz + 4, eye));
    }

    /// <summary>Whether a walker at an eye of 60 may stand at a native point: a short move ending there is admitted.</summary>
    private static bool IsFree(ArenaVoxelCollision collision, int nativeX, int nativeZ)
    {
        var target = Document(nativeX, 60, nativeZ);
        var step = new Vector3(-0.5f, 0, 0);
        return collision.ResolveHorizontal(target - step, step, Up, TestContext.Current.CancellationToken) == step;
    }

    /// <summary>The headings whose 20-unit move from a native offset in voxel (10, 10) at -25 the climb admits.</summary>
    private static List<int> Climbs(ArenaVoxelCollision collision, int offsetX, int offsetZ)
    {
        var token = TestContext.Current.CancellationToken;
        var eye = Document(Origin + offsetX, Swimmer, Origin + offsetZ);
        var climbs = new List<int>();
        for (var heading = 0; heading < ArenaWorldFrame.HeadingsPerTurn; heading++)
        {
            var request = ArenaWorldFrame.HeadingForward(heading) * 20;
            var moved = collision.ResolveHorizontal(eye, request, Up, token);
            if (moved == request &&
                collision.IsBlocked((double)Origin + offsetX - request.X, (double)Origin + offsetZ + request.Z, Swimmer))
            {
                climbs.Add(heading);
            }
        }

        return climbs;
    }

    /// <summary>
    ///     Walks a native step repeatedly through the collision, each admitted move followed by the eye its ground gives (an
    ///     instant rise or fall), and returns the native position and eye after each move; stops at the first refused move.
    /// </summary>
    private static List<Vector3> Walk(ArenaVoxelCollision collision, Vector3 native, Vector3 nativeStep, int steps)
    {
        var token = TestContext.Current.CancellationToken;
        var path = new List<Vector3>();
        var eye = Document(native.X, native.Y, native.Z);
        var step = new Vector3(-nativeStep.X, 0, nativeStep.Z);
        for (var index = 0; index < steps; index++)
        {
            var moved = collision.ResolveHorizontal(eye, step, Up, token);
            if (moved == Vector3.Zero)
            {
                break;
            }

            eye += moved;
            var ground = collision.Ground(eye.X, eye.Z, eye.Y);
            Assert.True(ground.HasValue, "the walker left the level");
            eye = eye with { Y = ground.GetValueOrDefault() + ArenaVoxelCollision.EyeHeight };
            path.Add(new Vector3(Size * 128f - eye.X, eye.Y, eye.Z));
        }

        return path;
    }

    /// <summary>A 20-unit native step at a heading: (20 sin h, 20 cos h), as the document's forward maps back.</summary>
    private static Vector3 NativeStep(int heading)
    {
        var forward = ArenaWorldFrame.HeadingForward(heading) * 20;
        return new Vector3(-forward.X, 0, forward.Z);
    }

    /// <summary>The ground under a native point of the level for an eye.</summary>
    private static float GroundAt(ArenaVoxelCollision collision, int nativeX, int nativeZ, float eye)
    {
        var ground = collision.Ground(Size * 128f - nativeX, nativeZ, eye);
        Assert.True(ground.HasValue, "the point lies on the level");
        return ground.GetValueOrDefault();
    }

    /// <summary>The document position of a native point and height.</summary>
    private static Vector3 Document(float nativeX, float height, float nativeZ)
    {
        return new Vector3(Size * 128f - nativeX, height, nativeZ);
    }

    /// <summary>A 21 x 21 interior with the fixture .INF and the given MAP1 and FLOR words, the rest floor and air.</summary>
    private static ArenaVoxelCollision Level(params (int Column, int Row, ushort Map1, ushort Floor)[] voxels)
    {
        var planes = ArenaWorldTestData.Planes(Size, Size);
        foreach (var (column, row, map1, floor) in voxels)
        {
            ArenaWorldTestData.Set(planes.Map1, Size, column, row, map1);
            ArenaWorldTestData.Set(planes.Floor, Size, column, row, floor);
        }

        var inf = ArenaInfFile.ParseText(FlatsInf, "WALK.INF");
        return new ArenaVoxelCollision(planes, ArenaMapKind.Interior, ArenaInfVoxelTextures.FromInf(inf), inf: inf);
    }
}
