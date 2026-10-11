using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Battlespire;

/// <summary>
///     Battlespire's walk in the Shared camera's terms: GAME.EXE's eye, body and motion (B7a, 2026-10-10; investigator and
///     verifier, <c>TestOutput/game-exe-walk-re-20261010</c> and <c>-verify</c>; docs/formats/battlespire-game-exe-walk-20261010.md
///     sections 2 to 4), each value stated in world units (a BS6 world unit, POSI's unit) beside the code it is read from.
///     The scene documents are in native units (a world unit is 256), so the options carry a unit scale of 256 and every
///     dimensioned value, the Shared defaults included, reads as world units.
/// </summary>
/// <remarks>
///     <para>
///         <b>Collision.</b> A Battlespire scene supplies no document collision, so the world presenter walks the geometry
///         it shows with <see cref="Body" />: the placed OBJD meshes, GAME.EXE's type-6 objects (the only type its walk
///         tests). The drawn flats are billboards, which the presenter's geometry collision leaves out, as GAME.EXE never
///         collides with a flat; markers and lights are not geometry. What the shown geometry holds that the game would
///         not collide with: the placements GAME.EXE removes at load (a STRU 0x7A record) or hides (mask 0x02 at +0x14), and
///         every face the walk reaches at once, where GAME.EXE tests only the 3 x 3 cells around the player; what it lacks:
///         the door sub-levels GAME.EXE loads with a level.
///     </para>
///     <para>
///         <b>Approximations</b> (the Shared camera's model, stated): one vertical cylinder of the largest sphere's radius in
///         place of the three spheres; a fixed 60-degree ground limit in place of GAME.EXE's slope rule, which depends on
///         the move per call (climbs up to 72, 70 and 60 degrees at 6, 10 and 14-unit calls); one walking speed in every
///         direction (GAME.EXE backs at (S + 200) / 2 and strafes at S + 100); continuous motion in place of whole-unit
///         steps (6 units a frame is 200 a second, not 212); no 1,000 units-per-second fall cap (CameraMotionOptions has no
///         terminal speed; a fall reaches it only after 1,275.5 units, 2.55 s); no crouch (35) or riding (36) eye.
///     </para>
/// </remarks>
internal static class BattlespireWalkMotion
{
    /// <summary>Native (document) units per world unit: the options' unit scale.</summary>
    public const float UnitScale = BattlespireWorldFrame.NativeUnitsPerWorldUnit;

    /// <summary>The eye above the feet: [0xDA610] = 72, the camera at (x, y - 72, z) (0x3D0B8..0x3D0E4).</summary>
    public const float EyeHeight = 72f;

    /// <summary>
    ///     The forward speed at Speed 50: S = Speed x 435 / 256 = 84, forward S + 128 = 212 per second (sub_3f4bd,
    ///     sub_3f654; EMULATED 212). Shared walks at it by default.
    /// </summary>
    public const float RunSpeed = 212f;

    /// <summary>The walk bit (+0x226 0x40) halves the speed: 106 per second, the Shared slow modifier.</summary>
    public const float WalkFactor = 0.5f;

    /// <summary>The jump's launch speed at Speed 50, Strength 50, Jumping 0: (50 + 50) / 2 + 120 = 170 per second (sub_40df9).</summary>
    public const float JumpSpeed = 170f;

    /// <summary>Gravity: 0x18800 per second in 1/256 units, 392 per second squared (sub_3fa97; cap 0x3E800 = 1,000 per second, not modeled).</summary>
    public const float Gravity = 392f;

    /// <summary>The fall's speed cap, 1,000 per second (0x3E800 in 1/256 units), which the Shared camera has no option for.</summary>
    public const float FallSpeedCap = 1000f;

    /// <summary>A floor up to 25 below the feet is snapped onto ([0xD5BB4]; 26 or more falls): the fall threshold.</summary>
    public const float FallThreshold = 25f;

    /// <summary>
    ///     The step: risers under 30 climb, 30 or more never ([0xD5B90], the horizontal segment 30 above the feet that refuses a
    ///     crossing). 29, not 27 or 28: 27 is where sphere 0's bottom meets the riser edge, so 28 and 29 climb on some
    ///     moves and not others (12/20/22 and 6/16/19 of 30 at 6, 10 and 14-unit calls); a step of 29 admits every whole-unit
    ///     riser the game ever climbs, and refuses none it always climbs. A riser between 29 and 30 (a fractional height) is
    ///     refused.
    /// </summary>
    public const float StepHeight = 29f;

    /// <summary>The body's radius: the largest of GAME.EXE's three spheres (16, at 65 above the feet; 0xED6EA).</summary>
    public const float Radius = 16f;

    /// <summary>
    ///     The body above the eye: the ceiling probe needs the lowest surface at least 90 above the feet (0x40314..0x40369; a
    ///     ceiling at 90 refuses, 91 passes), 18 above the 72 eye. Also the eye's clearance below a ceiling.
    /// </summary>
    public const float HeadClearance = 18f;

    /// <summary>The retreat from a wall: a wall stops GAME.EXE's feet 16.25 to 16.5 short (verifier v10), radius plus 0.25.</summary>
    public const float ContactOffset = 0.25f;

    /// <summary>The longest step in time: 142 ms (the clock caps dt there; 200 Hz ticks of 5 ms).</summary>
    public const float MaximumDeltaSeconds = 0.142f;

    /// <summary>A rise or a snap is instant (the floor probe sets the feet onto the truncated hit): a rate that closes any gap at once.</summary>
    public const float StepSmoothingRate = 1_000_000f;

    /// <summary>A short line for the Inspection panel.</summary>
    public const string Summary =
        "GAME.EXE's (B7a): eye 72 above the feet; a 16-unit radius from 29 to 90 above the feet (the largest of three " +
        "spheres, a stated approximation); step under 30, snap within 25; run 212 per second at Speed 50, walk half; jump " +
        "170 per second; gravity 392 per second squared (the 1,000 per second cap not modeled); the placed meshes collide, " +
        "the flats, markers and lights do not";

    /// <summary>The options a Battlespire scene document carries (see the type remarks); the rest are the Shared defaults.</summary>
    public static CameraMotionOptions Options { get; } = new(BattlespireWorldFrame.WorldUp, UnitScale,
        walkSpeed: RunSpeed, slowMultiplier: WalkFactor, eyeHeight: EyeHeight, jumpSpeed: JumpSpeed, gravity: Gravity,
        ceilingHeadroom: HeadClearance, stepSmoothingRate: StepSmoothingRate, fallThreshold: FallThreshold,
        maximumDeltaSeconds: MaximumDeltaSeconds);

    /// <summary>The body the presenter's geometry collision walks with, in native units (its eye is the options').</summary>
    public static SceneWalkBody Body { get; } = new(Options.EyeHeight, StepHeight * UnitScale, Radius * UnitScale,
        HeadClearance * UnitScale, ContactOffset * UnitScale);
}
