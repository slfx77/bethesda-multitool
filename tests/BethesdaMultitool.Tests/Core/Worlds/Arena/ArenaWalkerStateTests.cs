using System.Globalization;
using System.Numerics;
using BethesdaMultitool.Core.Formats.Arena;
using BethesdaMultitool.Core.Worlds.Arena;
using Slfx77.Multitool.Core.Presentation;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Worlds.Arena;

/// <summary>
///     The walker state of <see cref="ArenaVoxelCollision" /> (<see cref="ArenaWalkerState" />, through the Shared camera's
///     <see cref="ICameraWalkerCollisionProvider" />) against ACD.EXE v1.07 as the walk-masks investigator and its
///     independent verifier emulated it (2026-10-13; <c>TestOutput/arena-walk-masks-re-20261013</c>, frames
///     <c>out/wm_c3_frames.json</c>, and <c>arena-walk-masks-re-verify-20261013</c>, binding: C1 and the stale walks
///     <c>out/vw_c4_stale.json</c>), as the walker-state design specifies its tests (plan F1,
///     <c>TestOutput/arena-walker-state-design-20261013/DESIGN.txt</c> section 6.2). Each case states the near miss it rules
///     out; <see cref="StatelessView" /> walks the same collision through its stateless members, which is cycle 14's walk.
/// </summary>
/// <remarks>
///     A 21 x 21 interior with the fixture .INF of <see cref="ArenaWalkMasksTests" />; native x runs west and document X is
///     2,688 - native x. The camera faces native +x (document -X, heading 0x80; one case faces north) and walks at 364 units
///     a second, 19.9928 a sample of <see cref="Frame" />, one frame at the 18.2 Hz cap. Sample 0 is the zero-time seating.
///     Expected values not taken from the emulated receipts come from a Python mirror of the staged rules and of the Shared
///     walk step (<c>TestOutput/arena-walker-state-20261014/receipts/walker_stage_mirror.py</c>), which is not an oracle;
///     the review fixes' near misses come from the mirror of the code before them (<c>receipts/review_near_misses.py</c>).
/// </remarks>
public sealed class ArenaWalkerStateTests
{
    /// <summary>The level's side in voxels.</summary>
    private const int Size = 21;

    /// <summary>The native x and z where voxel (10, 10) starts.</summary>
    private const int Origin = 1280;

    /// <summary>An interior swimmer's eye (0000:FA06).</summary>
    private const float Swimmer = -25f;

    /// <summary>The ground under an interior swimmer: its eye less 60.</summary>
    private const float PoolGround = -85f;

    /// <summary>How far a pinned eye or position may drift through single-precision samples.</summary>
    private const float Tolerance = 1e-3f;

    /// <summary>One frame at the 18.2 Hz cap, the sample time that walks frame for frame with the game.</summary>
    private const float Frame = (float)(1 / ArenaWalkMotion.TimerTicksPerSecond);

    /// <summary>A display frame at 60 Hz.</summary>
    private const float Sixtieth = 1f / 60;

    private const string FlatsInf =
        "@FLOORS\r\nfloor.img\r\n\r\n@FLATS\r\nf0.img\r\nf1.img\r\nf2.img\r\nf3.img\r\nf4.img\r\nflat5.img F:1\r\n" +
        "flat6.img F:0\r\n*ITEM 40\r\nflat7.img F:1\r\n";

    private static readonly Vector3 Up = Vector3.UnitY;

    /// <summary>The document direction of native +x, heading 0x80, the way the walks here face but one.</summary>
    private static readonly Vector3 West = -Vector3.UnitX;

    /// <summary>The document direction of native -z, heading 0x100.</summary>
    private static readonly Vector3 North = -Vector3.UnitZ;

    private static readonly Vector3 Forward = Vector3.UnitZ;

    private static readonly Vector3 Backward = -Vector3.UnitZ;

    /// <summary>
    ///     The stale words of the verifier's rig: a flat without F bit 0, an entity hook, an edge plate without bit 0x100, a
    ///     transparent wall with it, an open door, an unknown nibble and a platform walked under at 73 (bottom 87).
    /// </summary>
    private static readonly ushort[] StaleWords = [0x8006, 0x8205, 0xA005, 0x9105, 0xB105, 0xC005, 0x7F05];

    /// <summary>The eyes the fresh-walker sweep compares grounds at.</summary>
    private static readonly float[] GroundEyes = [Swimmer, 0, 59.9995f, 60, 73, 100, 150];

    /// <summary>The eyes the fresh-walker sweep compares moves at.</summary>
    private static readonly float[] MoveEyes = [Swimmer, 60, 73];

    /// <summary>The headings the fresh-walker sweep moves at: the four axes and two diagonals.</summary>
    private static readonly int[] Headings = [0, 0x40, 0x80, 0x100, 0x180, 0x1C0];

    /// <summary>
    ///     Behavior 1, the stale eye target E8BC (0000:F9C4 -> F73B; the verifier's C4 rig, 44 emulated walks): a walker on
    ///     the platform 0x0801 at (8, 10) (bottom 0, top 13, eye 73) walking west over (9, 10) keeps eye 73 there, in every
    ///     sample, for each stale word and for the platform itself, over water and over floor, and its state holds the target
    ///     13; it ends at eye 60 in voxel 12, as the game's walk ends at (1,568, 60, 1,344). Control: air in (9, 10) arms a
    ///     fall there. Near miss (cycle 14, <see cref="StatelessView" />): the base floor's target falls in voxel 9 over every
    ///     stale word, eyes 73, 69.08, 61.23 and 60 in samples 4 to 7.
    /// </summary>
    [Fact]
    public void StaleTarget_FloatsBesideAPlatform()
    {
        ushort[] floors = [0x0D00, 0];
        foreach (var floor in floors)
        {
            foreach (var word in StaleWords.Append((ushort)0x0801))
            {
                var label = Label(word, floor);
                var walk = Walk(Crossing(word, floor), 1088, 73, Origin + 64, Samples(Forward, 24, Frame));
                var floating = walk.Where(static step => Voxel(step.NativeX) == 9).ToList();

                Assert.Equal(73f, walk[0].Eye);
                Assert.Equal(6, floating.Count);
                Assert.All(floating, step =>
                {
                    Assert.True(Math.Abs(step.Eye - 73) <= Tolerance, label + ": eye " + step.Eye);
                    Assert.False(step.Airborne, label);
                    Assert.Equal(13f, Assert.IsType<ArenaWalkerState>(step.Walker).TargetGround);
                });
                Assert.Equal(12, Voxel(walk[^1].NativeX));
                Assert.Equal(60f, walk[^1].Eye, Tolerance);
                Assert.False(walk[^1].Airborne);
            }

            var air = Walk(Crossing(0, floor), 1088, 73, Origin + 64, Samples(Forward, 24, Frame));
            Assert.Contains(air, static step => Voxel(step.NativeX) == 9 && step.Airborne);

            foreach (var word in StaleWords)
            {
                var cycle14 = Walk(new StatelessView(Crossing(word, floor)), 1088, 73, Origin + 64,
                    Samples(Forward, 8, Frame));
                Assert.Equal(9, Voxel(cycle14[4].NativeX));
                Assert.True(cycle14[4].Airborne, Label(word, floor));
                Assert.Null(cycle14[4].Walker);
                Assert.Equal(73f, cycle14[4].Eye, Tolerance);
                Assert.Equal(69.0782f, cycle14[5].Eye, Tolerance);
                Assert.Equal(61.2345f, cycle14[6].Eye, Tolerance);
                Assert.Equal(60f, cycle14[7].Eye, Tolerance);
            }
        }
    }

    /// <summary>
    ///     Behavior 2a, the climb takes the view heading C3DA (0000:F649..F68E; the investigator's runs facing 0x90, 0x6F and
    ///     backward do not climb): a fresh swimmer at -25 in the pool, one frame's move of 19.9928, native z offset 64. Walking
    ///     forward facing west from offset 84 it is held and climbs to -19; strafing west while facing south, or backing east
    ///     from offset 44 while facing west, it is held and does not climb; moving west-south (each axis 14.1371) facing west
    ///     it climbs, the tie taking x. Near misses, cycle 14's request-keyed stand-in: forward moves 19.9928 into the rim,
    ///     the strafe and the back step climb (they move into the rim), and the oblique move slides 14.1371 along z without
    ///     climbing.
    /// </summary>
    [Fact]
    public void Climb_TakesTheFacing_NotTheRequest()
    {
        var token = TestContext.Current.CancellationToken;
        var pool = Level((10, 10, 0, 0x0D00));
        var step = ArenaWalkMotion.WalkSpeed * Frame;
        var diagonal = step / MathF.Sqrt(2);
        var west = new Vector3(-step, 0, 0);
        var east = new Vector3(step, 0, 0);
        var westSouth = new Vector3(-diagonal, 0, diagonal);

        var forward = Resolve(pool, 84, west, West);
        var strafe = Resolve(pool, 84, west, Vector3.UnitZ);
        var back = Resolve(pool, 44, east, West);
        var oblique = Resolve(pool, 84, westSouth, West);

        Assert.Equal(19.9928f, step, Tolerance);
        Assert.Equal(Vector3.Zero, forward.Displacement);
        Assert.Equal(Swimmer + ArenaWalkMotion.ClimbRisePerFrame, ClimbEye(forward), Tolerance);
        Assert.Equal(Vector3.Zero, strafe.Displacement);
        Assert.True(Assert.IsType<ArenaWalkerState>(strafe.State).StartOverAirChasm);
        Assert.Equal(pool.CreateWalkerState(), Settled(strafe));
        Assert.Equal(Vector3.Zero, back.Displacement);
        Assert.Equal(pool.CreateWalkerState(), Settled(back));
        Assert.Equal(Vector3.Zero, oblique.Displacement);
        Assert.Equal(Swimmer + ArenaWalkMotion.ClimbRisePerFrame, ClimbEye(oblique), Tolerance);

        Assert.Equal(west, pool.ResolveHorizontal(Document(Origin + 84, Swimmer, Origin + 64), west, Up, token));
        Assert.Equal(east, pool.ResolveHorizontal(Document(Origin + 44, Swimmer, Origin + 64), east, Up, token));
        Assert.Equal(new Vector3(0, 0, diagonal),
            pool.ResolveHorizontal(Document(Origin + 84, Swimmer, Origin + 64), westSouth, Up, token));
        Assert.True(pool.IsBlocked(Origin + 84 + step, Origin + 64, Swimmer));
        Assert.True(pool.IsBlocked(Origin + 44 - step, Origin + 64, Swimmer));
    }

    /// <summary>
    ///     Behavior 2b, the rise (0000:F98B, F9B0..F9BC; the investigator's <c>C3_hover_then_stop</c> push: offset 84 held
    ///     while the eye goes -19, -13, ..., 59, then 60 at 104, 124, 144): one sample a frame, the walker stays at offset 84
    ///     for 14 samples rising 6 each, never airborne; sample 15 stands it at 60 and moves it to 103.993, then 123.986 and
    ///     143.978, in voxel 11. At 60 Hz it rises 1.8207 a sample with the walker held, reaching 60 on sample 47 (0.783 s, in
    ///     the game's frame 15, 0.769..0.824 s) at offset 90.067. The other pits, at the cap and at 60 Hz: dry (-80) 24 and 77,
    ///     a city's water (-50) 19 and 61, the wilderness's (-10) 12 and 39 (the game: 15, 24, 19 and 12 frames). Under the
    ///     platform 0x0801 (bottom 0, top 13) over the same pool the swimmer rises the same way, a platform's bottom never its
    ///     ceiling while it swims (review fix XS-1: neither the climb, 0000:F955..F9C3, nor a FLOR target rise, 0000:FADA,
    ///     tests one), and stands on the platform at 73, target 13, in its clamp sample 15 at offset 103.993, then at 123.986
    ///     in sample 16 (final recheck: 0000:F57C calls F9C4 at F5A4, after the move whose climb set C3D2 = 60 at F9B0, so
    ///     F9C4 and F73B read the platform at 60 and 0000:FADA takes its top at once). Near misses: cycle 14 stands at 60 on
    ///     the rim in sample 1; 6 a SAMPLE would reach 60 on sample 15 at 60 Hz, where the eye is 2.31; the platform's bottom
    ///     as a swimmer's ceiling (the staged code before the review) holds the eye at 0 in sample 5; the target read at the
    ///     eye before the climb (the staged code before the final recheck) stands at 60 in sample 15, target -85, and on the
    ///     platform only in sample 16.
    /// </summary>
    [Fact]
    public void Climb_RisesSixAFrame_HeldInPlace_ThenMovesAtSixty()
    {
        var pool = Level((10, 10, 0, 0x0D00));

        var cap = Walk(pool, Origin + 84, Swimmer, Origin + 64, Samples(Forward, 17, Frame));
        var under = Walk(Level((10, 10, 0x0801, 0x0D00)), Origin + 84, Swimmer, Origin + 64, Samples(Forward, 16, Frame));
        var fine = Walk(pool, Origin + 84, Swimmer, Origin + 64, Samples(Forward, 47, Sixtieth));
        var cycle14 = Walk(new StatelessView(pool), Origin + 84, Swimmer, Origin + 64, Samples(Forward, 1, Frame));

        Assert.Equal(Swimmer, cap[0].Eye);
        List<Step>[] climbs = [cap, under];
        foreach (var climb in climbs)
        {
            for (var sample = 1; sample <= 14; sample++)
            {
                Assert.Equal(Origin + 84f, climb[sample].NativeX, Tolerance);
                Assert.Equal(Swimmer + ArenaWalkMotion.ClimbRisePerFrame * sample, climb[sample].Eye, Tolerance);
                Assert.False(climb[sample].Airborne);
            }
        }

        Assert.Equal([60f, 60f, 60f], cap.Skip(15).Select(static step => MathF.Round(step.Eye, 3)));
        Assert.Equal(Origin + 103.9928f, cap[15].NativeX, Tolerance);
        Assert.Equal(Origin + 123.9856f, cap[16].NativeX, Tolerance);
        Assert.Equal(10, Voxel(cap[16].NativeX));
        Assert.Equal(Origin + 143.9784f, cap[17].NativeX, Tolerance);
        Assert.Equal(11, Voxel(cap[17].NativeX));
        Assert.Equal(73f, under[15].Eye, Tolerance);
        Assert.Equal(Origin + 103.9928f, under[15].NativeX, Tolerance);
        Assert.False(under[15].Airborne);
        Assert.Equal(13f, Target(under[15]));
        Assert.Equal(73f, under[16].Eye, Tolerance);
        Assert.Equal(Origin + 123.9856f, under[16].NativeX, Tolerance);

        var rise = (float)(ArenaWalkMotion.ClimbRiseSpeed * Sixtieth);
        Assert.Equal(1.8207f, rise, Tolerance);
        for (var sample = 1; sample <= 46; sample++)
        {
            Assert.Equal(Origin + 84f, fine[sample].NativeX, Tolerance);
            Assert.Equal(Swimmer + rise * sample, fine[sample].Eye, Tolerance);
            Assert.False(fine[sample].Airborne);
        }

        Assert.Equal(60f, fine[47].Eye, Tolerance);
        Assert.Equal(Origin + 90.0667f, fine[47].NativeX, Tolerance);
        Assert.Equal(2.3097f, fine[15].Eye, Tolerance);

        Assert.Equal(60f, cycle14[1].Eye, Tolerance);
        Assert.Equal(Origin + 103.9928f, cycle14[1].NativeX, Tolerance);

        (ArenaMapKind Kind, ushort Floor, float Eye, int AtTheCap, int AtSixty)[] pits =
        [
            (ArenaMapKind.Interior, 0x0D00, Swimmer, 15, 47), (ArenaMapKind.Interior, 0x0C00, -80, 24, 77),
            (ArenaMapKind.City, 0x0D00, -50, 19, 61), (ArenaMapKind.Wilderness, 0x0D00, -10, 12, 39)
        ];
        foreach (var (kind, floor, eye, atTheCap, atSixty) in pits)
        {
            var level = Level(kind, (10, 10, 0, floor));
            Assert.Equal(atTheCap, SamplesToSixty(level, eye, Frame));
            Assert.Equal(atSixty, SamplesToSixty(level, eye, Sixtieth));
        }
    }

    /// <summary>
    ///     Behavior 2c, the hover E39F (0000:F9B6, counted down first in every frame at 0000:F57C; the verifier's C1: the clamp
    ///     frame and 5 more): climbed to 60 in sample 15, backed into the free square in sample 16 (offset 84, over the pool)
    ///     and left still, the walker keeps eye 60 and is not airborne through sample 20; the fall is armed in sample 21 and
    ///     the eye is 56.078 in sample 22. Near misses: no hover would arm the fall in sample 16, a hover counted down in the
    ///     clamp sample in 20, one counted from the sample after the next in 22. At 60 Hz (the clamp in sample 47, 4 samples
    ///     back to offset 65.8): armed in sample 67, where no hover gives 48 and 6 SAMPLES of hover 53.
    /// </summary>
    [Fact]
    public void Hover_HoldsTheEyeForTheClampFrameAndFiveMore()
    {
        var pool = Level((10, 10, 0, 0x0D00));
        var cap = Walk(pool, Origin + 84, Swimmer, Origin + 64,
            Samples(Forward, 15, Frame).Concat(Samples(Backward, 1, Frame)).Concat(Samples(Vector3.Zero, 8, Frame)));
        var fine = Walk(pool, Origin + 84, Swimmer, Origin + 64,
            Samples(Forward, 47, Sixtieth).Concat(Samples(Backward, 4, Sixtieth))
                .Concat(Samples(Vector3.Zero, 30, Sixtieth)));

        Assert.Equal(Origin + 103.9928f, cap[15].NativeX, Tolerance);
        Assert.Equal(ArenaWalkMotion.HoverSeconds, Assert.IsType<ArenaWalkerState>(cap[15].Walker).HoldSeconds);
        Assert.Equal(Origin + 84f, cap[16].NativeX, Tolerance);
        for (var sample = 15; sample <= 20; sample++)
        {
            Assert.Equal(60f, cap[sample].Eye, Tolerance);
            Assert.False(cap[sample].Airborne, "sample " + sample);
        }

        Assert.True(cap[21].Airborne);
        Assert.Equal(60f, cap[21].Eye, Tolerance);
        Assert.InRange(Assert.IsType<ArenaWalkerState>(cap[21].Walker).HoldSeconds, 0, ArenaVoxelCollision.HoldTolerance);
        Assert.Equal(56.0782f, cap[22].Eye, Tolerance);
        Assert.Equal(21, cap.FindIndex(static step => step.Airborne));

        Assert.Equal(60f, fine[47].Eye, Tolerance);
        Assert.Equal(Origin + 65.8f, fine[51].NativeX, Tolerance);
        Assert.Equal(67, fine.FindIndex(static step => step.Airborne));
    }

    /// <summary>
    ///     Behavior 3, the jump (2826:01DB..0211: refused while E39F runs, below an eye of 60, and over a chasm under MAP1 0):
    ///     fresh answers admit a jump on a floor at 60 and from a flat over water at 60, and refuse it to a swimmer at -25, on
    ///     the pool's rim at 60 (MAP1 0 over the chasm) and at 59.99 (59.9995 is not swimming,
    ///     <see cref="ArenaVoxelCollision.SwimTolerance" />); a hover of <see cref="ArenaWalkMotion.HoverSeconds" /> refuses it
    ///     and none admits it. Through the camera a swimmer holding jump for 60 samples at 60 Hz stays at -25 (near miss,
    ///     cycle 14: airborne in sample 1, its eye up to 2.69), and a walker that climbs out and holds jump from sample 16 on,
    ///     reaching the floor of voxel 11 in sample 17, launches in sample 21, when the hover ends (without it: 18, the first
    ///     sample that does not start over the pool's air chasm, <see cref="Jump_ReadsTheVoxelTheMoveStartedFrom" />).
    /// </summary>
    [Fact]
    public void Jump_RefusedBelowSixtyOverAnAirChasmAndInTheHover()
    {
        var pool = Level((10, 10, 0, 0x0D00));
        var flat = Level((10, 10, 0, 0x0D00), (12, 10, 0x8006, 0x0D00));
        var hovering = Assert.IsType<ArenaWalkerState>(pool.CreateWalkerState()) with
        {
            HoldSeconds = ArenaWalkMotion.HoverSeconds
        };

        Assert.True(Admitted(pool, 1408 + 64, 60));
        Assert.True(Admitted(flat, 1536 + 64, 60));
        Assert.False(Admitted(pool, Origin + 64, Swimmer));
        Assert.False(Admitted(pool, Origin + 100, 60));
        Assert.True(Admitted(pool, 1408 + 64, 59.9995f));
        Assert.False(Admitted(pool, 1408 + 64, 59.99f));
        Assert.False(Admitted(pool, 1408 + 64, 60, hovering));
        Assert.True(Admitted(pool, 1408 + 64, 60, hovering with { HoldSeconds = 0 }));

        var swimmer = Walk(pool, Origin + 64, Swimmer, Origin + 64, Samples(Vector3.Zero, 60, Sixtieth, jump: true));
        var cycle14 = Walk(new StatelessView(pool), Origin + 64, Swimmer, Origin + 64,
            Samples(Vector3.Zero, 60, Sixtieth, jump: true));
        Assert.All(swimmer, static step =>
        {
            Assert.False(step.Airborne);
            Assert.Equal(Swimmer, step.Eye, Tolerance);
        });
        Assert.True(cycle14[1].Airborne);
        Assert.Equal(2.6903f, cycle14.Max(static step => step.Eye), 0.01f);

        var climb = Walk(pool, Origin + 84, Swimmer, Origin + 64,
            Samples(Forward, 15, Frame).Concat(Samples(Forward, 2, Frame, jump: true))
                .Concat(Samples(Vector3.Zero, 7, Frame, jump: true)));
        Assert.Equal(11, Voxel(climb[17].NativeX));
        Assert.All(climb.Take(21), static step => Assert.False(step.Airborne));
        Assert.Equal(21, climb.FindIndex(static step => step.Airborne && step.Velocity > 0));
        Assert.Equal(71.418f, climb[21].Eye, Tolerance);
    }

    /// <summary>
    ///     Review fix F1, the stated rim is shown, never stored (0000:F9C4 in the clamp frame, at eye 60 over a non-zero bit-15
    ///     word, keeps E8BC, the pool's target): a swimmer climbing out of a pool whose voxel holds the flat 0x8006 (F:0, no
    ///     collider) stores the pool's target -85 through the clamp in sample 15 and after, and stands on the rim at offset
    ///     103.993, eye 60, through sample 27; stepping back it falls over the free square (armed at offset 84 in sample 28,
    ///     eye 56.078 in 29) and lands at -25 in sample 35, the whole walk equal to the same walk out of the plain pool. Near
    ///     misses (<c>receipts/review_near_misses.py</c>): storing the rim's 0 (the staged code before the review) stands at
    ///     60 over the free square; storing the depth but reporting the stored target bobs on the rim (airborne in sample 21,
    ///     56.078 in 22, 60 in 23, airborne again in 24).
    /// </summary>
    [Fact]
    public void RimStandIn_IsShownNotStored()
    {
        var samples = Samples(Forward, 15, Frame).Concat(Samples(Vector3.Zero, 12, Frame))
            .Concat(Samples(Backward, 2, Frame)).Concat(Samples(Vector3.Zero, 6, Frame)).ToList();

        var flat = Walk(Level((10, 10, 0x8006, 0x0D00)), Origin + 84, Swimmer, Origin + 64, samples);
        var plain = Walk(Level((10, 10, 0, 0x0D00)), Origin + 84, Swimmer, Origin + 64, samples);

        for (var sample = 15; sample <= 27; sample++)
        {
            Assert.Equal(Origin + 103.9928f, flat[sample].NativeX, Tolerance);
            Assert.Equal(60f, flat[sample].Eye, Tolerance);
            Assert.False(flat[sample].Airborne, "sample " + sample);
            Assert.Equal(PoolGround, Target(flat[sample]));
        }

        Assert.Equal(Origin + 84f, flat[28].NativeX, Tolerance);
        Assert.True(flat[28].Airborne);
        Assert.Equal(60f, flat[28].Eye, Tolerance);
        Assert.Equal(56.0782f, flat[29].Eye, Tolerance);
        Assert.True(flat[34].Airborne);
        Assert.False(flat[35].Airborne);
        Assert.Equal(Swimmer, flat[35].Eye, Tolerance);
        Assert.Equal(plain.Select(Comparable), flat.Select(Comparable));
    }

    /// <summary>
    ///     Review fix F2, the jump's chasm check reads the voxel the sample's move started from ([CB90], which only 0000:C923
    ///     writes, in the frame loop before the move; 2826:01FC..0211): a walker at 60 on the floor (9, 10), native x 1,270,
    ///     walking west onto the pool (10, 10) with jump held in that one sample launches in it (eye 71.418, rising at
    ///     207.88), its move ending on the rim at offset 9.993; a jump held in the next sample, which starts over the air
    ///     chasm, is refused. The move records the floor it left and the ground query clears it. Near miss: the voxel after
    ///     the move (the staged code before the review, and a fresh walker's answer there) refuses the crossing's jump.
    /// </summary>
    [Fact]
    public void Jump_ReadsTheVoxelTheMoveStartedFrom()
    {
        var token = TestContext.Current.CancellationToken;
        var pool = Level((10, 10, 0, 0x0D00));
        var step = ArenaWalkMotion.WalkSpeed * Frame;

        var launch = Walk(pool, 1270, 60, Origin + 64, Samples(Forward, 1, Frame, jump: true));
        var control = Walk(pool, 1270, 60, Origin + 64,
            Samples(Forward, 1, Frame).Concat(Samples(Forward, 1, Frame, jump: true)));

        Assert.Equal(Origin + 9.9928f, launch[1].NativeX, Tolerance);
        Assert.True(launch[1].Airborne);
        Assert.Equal(207.882f, launch[1].Velocity, 0.01f);
        Assert.Equal(71.418f, launch[1].Eye, Tolerance);
        Assert.Equal(Origin + 29.9856f, control[2].NativeX, Tolerance);
        Assert.False(control[2].Airborne);
        Assert.Equal(60f, control[2].Eye, Tolerance);

        var move = pool.ResolveWalkerHorizontal(Document(1270, 60, Origin + 64), new Vector3(-step, 0, 0), Up,
            new CameraWalkerStep(pool.CreateWalkerState(), West, Frame), token);
        Assert.False(Assert.IsType<ArenaWalkerState>(move.State).StartOverAirChasm);
        var ground = pool.SampleWalkerGround(Document(1270 + step, 60, Origin + 64), Up,
            new CameraWalkerStep(move.State, West, Frame), token);
        Assert.True(ground.JumpAdmitted);
        Assert.Null(Assert.IsType<ArenaWalkerState>(ground.State).StartOverAirChasm);
        Assert.False(Admitted(pool, 1270 + step, 60));
    }

    /// <summary>
    ///     Review fix F3, a pure z climb is held in its clamp frame (0000:F478 fills all three tests at F483..F49A and tests
    ///     each, F49D, F4AF and F4C1, so the X-only test of a pure z move is the current point, free at 60): a swimmer at native
    ///     z offset 44 of the pool, facing north (heading 0x100) and walking forward, is held at 44 while it rises (samples 1
    ///     to 14), stands at 60 without moving in the clamp sample 15, then moves to 24.007, 4.014 and -15.978, leaving the
    ///     voxel in sample 18 where the same climb walking west leaves in 17
    ///     (<see cref="Climb_RisesSixAFrame_HeldInPlace_ThenMovesAtSixty" />): the investigator's emulated runs, +x facing 0x80
    ///     left in frame 17 and -z facing 0x100 in 18. A zero test of a refused move takes the +x window (0000:F649's
    ///     <c>jns</c> counts 0 as positive). Near misses: skipping the zero test (the staged code before the review) moves in
    ///     the clamp sample and leaves in 17; the old sign rule gives (0x180, 0, 0) the -x window.
    /// </summary>
    [Fact]
    public void Climb_PureZ_HoldsTheClampFrame()
    {
        var walk = Walk(Level((10, 10, 0, 0x0D00)), Origin + 64, Swimmer, Origin + 44, Samples(Forward, 18, Frame), North);

        for (var sample = 1; sample <= 14; sample++)
        {
            Assert.Equal(Origin + 44f, walk[sample].NativeZ, Tolerance);
            Assert.Equal(Swimmer + ArenaWalkMotion.ClimbRisePerFrame * sample, walk[sample].Eye, Tolerance);
            Assert.False(walk[sample].Airborne);
        }

        Assert.Equal(Origin + 44f, walk[15].NativeZ, Tolerance);
        Assert.Equal(60f, walk[15].Eye, Tolerance);
        Assert.Equal(ArenaWalkMotion.HoverSeconds, Assert.IsType<ArenaWalkerState>(walk[15].Walker).HoldSeconds);
        Assert.Equal(Origin + 24.0072f, walk[16].NativeZ, Tolerance);
        Assert.Equal(Origin + 4.0144f, walk[17].NativeZ, Tolerance);
        Assert.Equal(Origin - 15.9784f, walk[18].NativeZ, Tolerance);
        Assert.Equal(18, walk.FindIndex(static step => step.NativeZ < Origin));
        Assert.All(walk, static step => Assert.Equal(Origin + 64f, step.NativeX, Tolerance));
        Assert.True(ArenaVoxelCollision.ClimbAdmits(0x080, 0, 0));
        Assert.False(ArenaVoxelCollision.ClimbAdmits(0x180, 0, 0));
    }

    /// <summary>
    ///     Review fix F4, a non-zero MAP1 word whose two bytes are equal gives the base target whatever bit 15 (0000:F9E6..F9FF:
    ///     <c>cmp ah, al</c> at F9F0 comes before F73B's bit-15 test, read from ACD.EXE v1.07 for the review): from the
    ///     platform 0x0801 at (8, 10) (eye 73) walking west over the passable edge 0xA0A0 (bit 0x100 clear) in (9, 10), over
    ///     water and over floor, the walker falls in voxel 9 as onto air, eyes 73 (armed), 69.078, 61.235 and 60 in samples 4
    ///     to 7 with the target 0, and walks on at 60 (over the water too: FLOR is never read there) to voxel 12. A swimmer
    ///     climbing west out of a pool under 0xA0A0 stores the target 0 in its clamp sample 15, at eye 60 (final recheck:
    ///     0000:F57C calls F9C4 after the move, so F9DF reads the clamped eye 60 and F9F0's equal bytes give E8BC = 60). Near
    ///     misses: 0xA0A1, one bit apart, keeps the target 13 and floats at 73 through voxel 9, as the edge 0xA005 does in
    ///     <see cref="StaleTarget_FloatsBesideAPlatform" />; reading bit 15 first (the staged code before the review) floats
    ///     over 0xA0A0 too; the target read at the eye before the climb (the staged code before the final recheck) stores
    ///     the pool's -85 in the clamp sample.
    /// </summary>
    [Fact]
    public void EqualByteWord_GivesTheBaseTarget()
    {
        ushort[] floors = [0x0D00, 0];
        foreach (var floor in floors)
        {
            var label = Label(0xA0A0, floor);
            var edge = Crossing(0xA0A0, floor);
            var walk = Walk(edge, 1088, 73, Origin + 64, Samples(Forward, 24, Frame));

            Assert.Equal(ArenaWalkShape.None, edge.ShapeAt(9, 10, 73));
            Assert.Equal(9, Voxel(walk[4].NativeX));
            Assert.True(walk[4].Airborne, label);
            Assert.Equal(73f, walk[4].Eye, Tolerance);
            Assert.Equal(69.0782f, walk[5].Eye, Tolerance);
            Assert.Equal(61.2345f, walk[6].Eye, Tolerance);
            Assert.Equal(60f, walk[7].Eye, Tolerance);
            Assert.False(walk[7].Airborne, label);
            Assert.All(walk.Skip(4).Take(4), static step => Assert.Equal(0f, Target(step)));
            Assert.All(walk.Skip(7).Where(static step => Voxel(step.NativeX) == 9), static step =>
            {
                Assert.Equal(60f, step.Eye, Tolerance);
                Assert.False(step.Airborne);
            });
            Assert.Equal(12, Voxel(walk[^1].NativeX));
            Assert.Equal(60f, walk[^1].Eye, Tolerance);

            var near = Walk(Crossing(0xA0A1, floor), 1088, 73, Origin + 64, Samples(Forward, 24, Frame))
                .Where(static step => Voxel(step.NativeX) == 9).ToList();
            Assert.Equal(6, near.Count);
            Assert.All(near, static step =>
            {
                Assert.Equal(73f, step.Eye, Tolerance);
                Assert.False(step.Airborne);
                Assert.Equal(13f, Target(step));
            });
        }

        var climb = Walk(Level((10, 10, 0xA0A0, 0x0D00)), Origin + 84, Swimmer, Origin + 64, Samples(Forward, 16, Frame));
        Assert.Equal(PoolGround, Target(climb[14]));
        Assert.Equal(60f, climb[15].Eye, Tolerance);
        Assert.False(climb[15].Airborne);
        Assert.Equal(0f, Target(climb[15]));
        Assert.Equal(0f, Target(climb[16]));
    }

    /// <summary>
    ///     A fresh walker is the stateless members: <see cref="ArenaVoxelCollision.CreateWalkerState" /> holds the base
    ///     floor's target, no hover and no climb; on the pool level and on the stale crossings over water, at points 16 units
    ///     apart over voxels 7..13 of rows 9..11, a fresh <see cref="ArenaVoxelCollision.SampleWalkerGround" /> at zero time
    ///     equals <see cref="ArenaVoxelCollision.SampleGround" /> at every eye, and
    ///     <see cref="ArenaVoxelCollision.ResolveWalkerHorizontal" /> facing along the request equals
    ///     <see cref="ArenaVoxelCollision.ResolveHorizontal" /> at six headings (the walker's state apart from the start voxel
    ///     the move records), except where cycle 14 climbs, where the walker is held and rises 6. Near miss: the target a fresh
    ///     walker took before cycle 14, the voxel's floor, is the pool's -85 under a flat over water, where the base floor's
    ///     target stands the walker at 60.
    /// </summary>
    [Fact]
    public void FreshWalker_IsTheStatelessMembers()
    {
        var token = TestContext.Current.CancellationToken;
        var pool = Level((10, 10, 0, 0x0D00));
        var fresh = Assert.IsType<ArenaWalkerState>(pool.CreateWalkerState());
        Assert.Same(pool, fresh.Provider);
        Assert.Equal(0f, fresh.TargetGround);
        Assert.Equal(0d, fresh.HoldSeconds);
        Assert.Null(fresh.ClimbEye);

        var climbs = StaleWords.Select(static word => Crossing(word, 0x0D00)).Prepend(pool).Sum(Sweep);
        Assert.True(climbs > 0, "no point of the sweep climbs");

        var flat = Crossing(0x8006, 0x0D00);
        var under = flat.SampleWalkerGround(Document(1152 + 64, 60, Origin + 64), Up,
            new CameraWalkerStep(flat.CreateWalkerState(), West, 0), token);
        Assert.Equal(0f, under.Height);
        Assert.Equal(PoolGround, flat.FloorAt(9, 10));
    }

    /// <summary>
    ///     Compares a fresh walker with the stateless members at points 16 units apart over voxels 7..13 of rows 9..11 (see
    ///     <see cref="FreshWalker_IsTheStatelessMembers" />); returns how many moves cycle 14 climbed.
    /// </summary>
    private static int Sweep(ArenaVoxelCollision level)
    {
        var state = level.CreateWalkerState();
        var climbs = 0;
        for (var nativeZ = 9 * 128 + 4; nativeZ < 12 * 128; nativeZ += 16)
        {
            for (var nativeX = 7 * 128 + 4; nativeX < 14 * 128; nativeX += 16)
            {
                climbs += ComparePoint(level, state, nativeX, nativeZ);
            }
        }

        return climbs;
    }

    /// <summary>
    ///     At one point: the fresh walker's ground at zero time against the stateless ground at seven eyes, and its moves
    ///     against the stateless moves at three eyes and six headings; returns how many of those moves cycle 14 climbed.
    /// </summary>
    private static int ComparePoint(ArenaVoxelCollision level, CameraWalkerState state, int nativeX, int nativeZ)
    {
        var token = TestContext.Current.CancellationToken;
        foreach (var eye in GroundEyes)
        {
            var position = Document(nativeX, eye, nativeZ);
            var walker = level.SampleWalkerGround(position, Up, new CameraWalkerStep(state, West, 0), token);
            Assert.Equal(level.SampleGround(position, Up, token), walker.Height);
        }

        var climbs = 0;
        foreach (var eye in MoveEyes)
        {
            foreach (var heading in Headings)
            {
                climbs += CompareMove(level, state, nativeX, eye, nativeZ, heading) ? 1 : 0;
            }
        }

        return climbs;
    }

    /// <summary>
    ///     Compares one move of a fresh walker facing along it with the stateless move; returns whether cycle 14 climbed
    ///     there (its move lands where the swim rule blocks), where the walker is held and rises 6 instead.
    /// </summary>
    private static bool CompareMove(ArenaVoxelCollision level, CameraWalkerState state, int nativeX, float eye,
        int nativeZ, int heading)
    {
        var token = TestContext.Current.CancellationToken;
        var facing = ArenaWorldFrame.HeadingForward(heading);
        var request = facing * 20;
        var position = Document(nativeX, eye, nativeZ);
        var stateless = level.ResolveHorizontal(position, request, Up, token);
        var walker = level.ResolveWalkerHorizontal(position, request, Up, new CameraWalkerStep(state, facing, Frame),
            token);
        var climbed = ArenaVoxelCollision.IsSwimming(eye) && stateless != Vector3.Zero &&
                      level.IsBlocked(nativeX - stateless.X, nativeZ + stateless.Z, eye);
        if (climbed)
        {
            Assert.Equal(Vector3.Zero, walker.Displacement);
            Assert.Equal(eye + ArenaWalkMotion.ClimbRisePerFrame, ClimbEye(walker), Tolerance);
        }
        else
        {
            Assert.Equal(stateless, walker.Displacement);
            Assert.Equal(state, Settled(walker));
        }

        return climbed;
    }

    /// <summary>
    ///     How many samples of a time a swimmer seated at offset 84 of a pool, walking west, needs to stand at 60, held at
    ///     offset 84 and never airborne before.
    /// </summary>
    private static int SamplesToSixty(ArenaVoxelCollision level, float eye, float seconds)
    {
        var walk = Walk(level, Origin + 84, eye, Origin + 64, Samples(Forward, 100, seconds));
        Assert.Equal(eye, walk[0].Eye);
        var reached = walk.FindIndex(static step => step.Eye >= 60 - Tolerance);
        Assert.InRange(reached, 1, 100);
        Assert.All(walk.Take(reached), static step =>
        {
            Assert.Equal(Origin + 84f, step.NativeX, Tolerance);
            Assert.False(step.Airborne);
        });
        return reached;
    }

    /// <summary>A walker's jump answer at a native point of row 10 (offset 64) for an eye, one frame on.</summary>
    private static bool Admitted(ArenaVoxelCollision level, float nativeX, float eye, ArenaWalkerState? state = null)
    {
        return level.SampleWalkerGround(Document(nativeX, eye, Origin + 64), Up,
            new CameraWalkerStep(state ?? level.CreateWalkerState(), West, Frame),
            TestContext.Current.CancellationToken).JumpAdmitted;
    }

    /// <summary>A fresh swimmer's move at -25 from a native x offset of voxel (10, 10), z offset 64, one frame.</summary>
    private static CameraWalkerMove Resolve(ArenaVoxelCollision level, float offsetX, Vector3 request, Vector3 facing)
    {
        return level.ResolveWalkerHorizontal(Document(Origin + offsetX, Swimmer, Origin + 64), request, Up,
            new CameraWalkerStep(level.CreateWalkerState(), facing, Frame), TestContext.Current.CancellationToken);
    }

    /// <summary>The eye a move's climb reached, or NaN when it climbed nothing.</summary>
    private static float ClimbEye(CameraWalkerMove move)
    {
        return Assert.IsType<ArenaWalkerState>(move.State).ClimbEye ?? float.NaN;
    }

    /// <summary>
    ///     A move's walker state without the start voxel the move records (<see cref="ArenaWalkerState.StartOverAirChasm" />),
    ///     which the same sample's ground query clears: what a stateless move's unchanged state compares with.
    /// </summary>
    private static ArenaWalkerState Settled(CameraWalkerMove move)
    {
        return Assert.IsType<ArenaWalkerState>(move.State) with { StartOverAirChasm = null };
    }

    /// <summary>The target a sample's walker state holds.</summary>
    private static float Target(Step step)
    {
        return Assert.IsType<ArenaWalkerState>(step.Walker).TargetGround;
    }

    /// <summary>A sample's outcome and the walker's target and hover, comparable across two levels' collisions.</summary>
    private static (float NativeX, float NativeZ, float Eye, bool Airborne, float Velocity, float Target, double Hold)
        Comparable(Step step)
    {
        var walker = Assert.IsType<ArenaWalkerState>(step.Walker);
        return (step.NativeX, step.NativeZ, step.Eye, step.Airborne, step.Velocity, walker.TargetGround,
            walker.HoldSeconds);
    }

    /// <summary>
    ///     Seats a camera facing native +x at a native point through the Shared camera (sample 0, zero time) and walks it
    ///     sample by sample; returns every sample's outcome.
    /// </summary>
    private static List<Step> Walk(ICameraCollisionProvider collision, float nativeX, float eye, float nativeZ,
        IEnumerable<(Vector3 Movement, bool Jump, float Seconds)> samples)
    {
        return Walk(collision, nativeX, eye, nativeZ, samples, West);
    }

    /// <summary>
    ///     Seats a camera facing a document ground-plane direction at a native point through the Shared camera (sample 0, zero
    ///     time) and walks it sample by sample; returns every sample's outcome.
    /// </summary>
    private static List<Step> Walk(ICameraCollisionProvider collision, float nativeX, float eye, float nativeZ,
        IEnumerable<(Vector3 Movement, bool Jump, float Seconds)> samples, Vector3 facing)
    {
        var token = TestContext.Current.CancellationToken;
        var position = Document(nativeX, eye, nativeZ);
        var camera = new CameraNavigationState(position, position + facing * 100, Vector3.UnitY,
            CameraLens.Perspective(1, 1, 100_000), new CameraNavigationLimits(0.01, 100_000, 0.01f, 100_000));
        var result = CameraMotion.Advance(camera,
            CameraMotion.Create(ArenaWalkMotion.Options, CameraMotionMode.Walk, collision), default, 0, collision, token);
        var walk = new List<Step> { Outcome(result) };
        foreach (var (movement, jump, seconds) in samples)
        {
            result = CameraMotion.Advance(result.Camera, result.Motion,
                new CameraMotionInput(movement, default, jump: jump), seconds, collision, token);
            walk.Add(Outcome(result));
        }

        return walk;
    }

    /// <summary>A sample's outcome in the native frame.</summary>
    private static Step Outcome(CameraMotionResult result)
    {
        var position = result.Camera.Pose.Position;
        return new Step(Size * 128f - position.X, position.Z, position.Y, result.Motion.IsAirborne,
            result.Motion.VerticalVelocity, result.Motion.Walker);
    }

    /// <summary>The same input for a number of samples of a time.</summary>
    private static IEnumerable<(Vector3 Movement, bool Jump, float Seconds)> Samples(Vector3 movement, int count,
        float seconds, bool jump = false)
    {
        return Enumerable.Repeat((Movement: movement, Jump: jump, Seconds: seconds), count);
    }

    /// <summary>The voxel column of a native x.</summary>
    private static int Voxel(float nativeX)
    {
        return (int)MathF.Floor(nativeX / 128);
    }

    /// <summary>The document position of a native point and height.</summary>
    private static Vector3 Document(float nativeX, float height, float nativeZ)
    {
        return new Vector3(Size * 128f - nativeX, height, nativeZ);
    }

    /// <summary>A case's name: the word in (9, 10) and the FLOR word under it.</summary>
    private static string Label(ushort word, ushort floor)
    {
        return "0x" + word.ToString("X4", CultureInfo.InvariantCulture) + " over 0x" +
               floor.ToString("X4", CultureInfo.InvariantCulture);
    }

    /// <summary>
    ///     Row 10 of the verifier's stale rig: the platform 0x0801 at (8, 10) (bottom 0, top 13), a word over a FLOR word at
    ///     (9, 10), air over floor elsewhere.
    /// </summary>
    private static ArenaVoxelCollision Crossing(ushort word, ushort floor)
    {
        return Level((8, 10, 0x0801, 0), (9, 10, word, floor));
    }

    /// <summary>A 21 x 21 interior with the fixture .INF and the given MAP1 and FLOR words, the rest floor and air.</summary>
    private static ArenaVoxelCollision Level(params (int Column, int Row, ushort Map1, ushort Floor)[] voxels)
    {
        return Level(ArenaMapKind.Interior, voxels);
    }

    /// <summary>A 21 x 21 level of a kind with the fixture .INF and the given MAP1 and FLOR words.</summary>
    private static ArenaVoxelCollision Level(ArenaMapKind kind,
        params (int Column, int Row, ushort Map1, ushort Floor)[] voxels)
    {
        var planes = ArenaWorldTestData.Planes(Size, Size);
        foreach (var (column, row, map1, floor) in voxels)
        {
            ArenaWorldTestData.Set(planes.Map1, Size, column, row, map1);
            ArenaWorldTestData.Set(planes.Floor, Size, column, row, floor);
        }

        var inf = ArenaInfFile.ParseText(FlatsInf, "WALK.INF");
        return new ArenaVoxelCollision(planes, kind, ArenaInfVoxelTextures.FromInf(inf), inf: inf);
    }

    /// <summary>One sample's outcome: the eye's native x, z and height, the fall or jump, and the walker state.</summary>
    private readonly record struct Step(float NativeX, float NativeZ, float Eye, bool Airborne, float Velocity,
        CameraWalkerState? Walker);

    /// <summary>
    ///     The collision behind a plain <see cref="ICameraCollisionProvider" />: the Shared camera then walks its stateless
    ///     members, which is cycle 14's walk (the near misses).
    /// </summary>
    private sealed class StatelessView(ArenaVoxelCollision collision) : ICameraCollisionProvider
    {
        public bool CanSampleGround => collision.CanSampleGround;

        public bool CanSampleCeiling => collision.CanSampleCeiling;

        public bool CanResolveHorizontal => collision.CanResolveHorizontal;

        public float? SampleGround(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
        {
            return collision.SampleGround(eye, worldUp, cancellationToken);
        }

        public float? SampleCeiling(Vector3 eye, Vector3 worldUp, CancellationToken cancellationToken)
        {
            return collision.SampleCeiling(eye, worldUp, cancellationToken);
        }

        public Vector3 ResolveHorizontal(Vector3 eye, Vector3 requestedDisplacement, Vector3 worldUp,
            CancellationToken cancellationToken)
        {
            return collision.ResolveHorizontal(eye, requestedDisplacement, worldUp, cancellationToken);
        }
    }
}
