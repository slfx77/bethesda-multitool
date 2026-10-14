using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.BrotherhoodOfSteel;

/// <summary>
///     Brotherhood of Steel's walk in the Shared camera's terms, read from SLUS_205.39 (the walk reverse engineering of
///     2026-10-13, TestOutput/bos-walk-re-20261013, and its independent verifier, TestOutput/bos-walk-re-verify-20261013,
///     which binds where the two differ): the metrics of NADIA, the engine's fallback player, in BoS world units (the scene
///     documents' own, so the unit scale is 1). With no character chosen, 0x0012D670 assigns the static word
///     <c>DAT_0020A48C</c> = 0xAD84A160, the name hash of "Nadia", and the player spawn 0x001485E8 falls back to the same
///     word; the viewer has no session, so it walks as Nadia.
/// </summary>
/// <remarks>
///     <para>
///         Read [C]: <b>height</b> 66, record <c>+0x1C</c> x scale <c>+0x24</c> (1; 0x00182988); the <b>eye</b> 49.5,
///         0.75 x height, the engine's only eye (the sight-line origin, 0x0013E870, and the same expression at 22 sites;
///         the game has no first-person view); the <b>radius</b> 22.68 (<see cref="BosGroundFloorSearch.PlayerRadius" />,
///         the same for all six playable characters); the <b>step</b>, a rise of 11 passes and 12 blocks
///         (<see cref="BosGroundSweep.RiseLimit" />, 0x001AA370, 0x001AA438; the floor snap 0x00181FAC..0x00181FF0); the
///         <b>full-stick speed</b> 180 a second, record <c>+0x13C</c> read at 0x001121F8 (no scale; walking is a partial
///         stick, and the AI's walk field <c>+0xD8</c> is never read by the player controller); <b>slow</b> 0.5, the
///         controller's throttle cap in some modes (0x0010EDF8; which modes is open); <b>boost</b> 1 (no sprint; stamina is
///         stubbed to 1.0, 0x00145C48); <b>gravity</b> 771.6528 a second squared (float 0x4440E9C7 at 0x0018229C; the Xbox
///         the same); the <b>jump</b> launches at 300 a second (0x001130C8, 0x001499C0), which the Shared walk's
///         semi-implicit integration carries to the game's per-frame arc (the shipped chain peaks at 55.89 and lands after
///         45 frames at 60 Hz; 58.3 is the continuous limit).
///     </para>
///     <para>
///         Stated choices for the Shared walk (Assumed only in being Shared knobs): a <b>fall threshold</b> of 0.01, so every
///         drop is a fall (the engine has no snap down: 0x00181958 integrates every drop under gravity); a <b>step
///         smoothing rate</b> of 1,000,000 a second, so a step up is instant as the engine's landing on the floor
///         (0x00181FA4); the <b>ceiling headroom</b> 16.5 (the height above the eye), unused, because the collision samples
///         no ceiling. The walls and the floor live in the collision (<see cref="BosLevelWorldCollision" />), which takes
///         the feet as the eye minus <see cref="EyeHeight" />; no <c>SceneWalkBody</c> is declared, as the Shared world
///         view consults none under a full collision.
///     </para>
///     <para>
///         Inferred, not applied: the PS2 clock divides its counter by 585,937.5 (a 150 MHz bus) while the bus runs at
///         147.456 MHz (a public hardware fact), so the game runs at 0.98304 of real time; the Xbox clock runs true. The
///         speeds and gravity here are the game's per game second, applied per real second as the Xbox runs them.
///     </para>
///     <para>
///         Not reproduced, because the Shared walk cannot express it: <see cref="NotReproduced" />.
///     </para>
/// </remarks>
internal static class BosLevelWorldWalkMotion
{
    /// <summary>The character the metrics are read from: the engine's fallback player.</summary>
    public const string Character = "Nadia";

    /// <summary>Document units per world unit: the options' unit scale (the scene reader writes world units).</summary>
    public const float UnitScale = 1f;

    /// <summary>Nadia's height: record <c>+0x1C</c> x scale (1).</summary>
    public const float Height = 66f;

    /// <summary>The eye above the feet: 0.75 x the height, the engine's sight-line eye (0x0013E870).</summary>
    public const float EyeHeight = 49.5f;

    /// <summary>The body's radius for the floor search and the wall sweep (float 0x41B570A4).</summary>
    public const float Radius = BosGroundFloorSearch.PlayerRadius;

    /// <summary>The full-stick speed, world units a second: record <c>+0x13C</c> (0x001121F8).</summary>
    public const float WalkSpeed = 180f;

    /// <summary>No faster gait: there is no sprint and stamina is stubbed (0x00145C48).</summary>
    public const float BoostMultiplier = 1f;

    /// <summary>The controller's 0.5 throttle cap (0x0010EDF8).</summary>
    public const float SlowMultiplier = 0.5f;

    /// <summary>Gravity, world units a second squared (float 0x4440E9C7 at 0x0018229C).</summary>
    public const float Gravity = 771.6528f;

    /// <summary>The jump's launch speed, world units a second (0x001130C8).</summary>
    public const float JumpSpeed = 300f;

    /// <summary>Any drop is a fall: the smallest positive gap the Shared walk takes as one (the engine has no snap down).</summary>
    public const float FallThreshold = 0.01f;

    /// <summary>A step up completes at once, as the engine lands the body on the floor in the same substep.</summary>
    public const float StepSmoothingRate = 1_000_000f;

    /// <summary>The height above the eye (66 - 49.5); unused, since the collision samples no ceiling.</summary>
    public const float CeilingHeadroom = Height - EyeHeight;

    /// <summary>A short line for the Inspection panel: the values and where each is read.</summary>
    public const string Summary =
        "Nadia, the engine's fallback player (0x0012D670): eye 49.5 above the feet (0.75 x height 66, 0x0013E870), " +
        "radius 22.68 (0x00143EE4), rises of 11 pass and 12 block (0x001AA370), 180 a second at full stick " +
        "(record +0x13C, 0x001121F8), slow 0.5 (0x0010EDF8), no boost, gravity 771.6528 (0x0018229C), jump 300 " +
        "(0x001130C8); every drop is a fall and a step up is instant (the engine has no snap down); the PS2 clock's " +
        "0.98304 of real time (Inferred) is not applied";

    /// <summary>What the engine does that the Shared walk cannot express (the walk verifier's section 11).</summary>
    public const string NotReproduced =
        "the 45-per-update velocity clamp (acceleration over 4 updates, weak air control, a jump keeping 0.25 of the " +
        "horizontal speed); camera-relative, turn-rate-limited movement with the cos(heading error) throttle; the follow " +
        "camera (about 350 above the start ground, 100 behind); while rising, any higher floor is a wall; landing only " +
        "within 12 above the feet; falling through bit-1 holes to the level's fall height and dying (the Shared walk keeps " +
        "its height over ground the floor search does not find, and recovers a fall over it to the last safe pose); the " +
        "restitution and the 0.2 to 0.4 hover, the 0.5 push-off, the second-contact corner stop, friction, the skip below " +
        "speed 10, substeps, water, and the actor and object cylinders";

    /// <summary>The options a Brotherhood of Steel scene document carries (see the type remarks).</summary>
    public static CameraMotionOptions Options { get; } = new(BosLevelWorldFrame.WorldUp, UnitScale,
        walkSpeed: WalkSpeed, boostMultiplier: BoostMultiplier, slowMultiplier: SlowMultiplier, eyeHeight: EyeHeight,
        jumpSpeed: JumpSpeed, gravity: Gravity, ceilingHeadroom: CeilingHeadroom,
        stepSmoothingRate: StepSmoothingRate, fallThreshold: FallThreshold);
}
