using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     Arena's walk motion in the Shared camera's terms (<see cref="CameraMotionOptions" />: native units, seconds): each
///     value a stated choice, with the game's rule it stands for beside it (B7b, 2026-10-10; investigator and verifier,
///     <c>TestOutput/arena-light-walk-re-20261010</c> and <c>-verify</c>; docs/formats/arena-light-and-walk-20261010.md).
///     Where the walk STOPS is the collision's (<see cref="ArenaVoxelCollision" />: ACD.EXE's rules, with the approximations
///     it states); these are its pace. A swimmer's climb out of a pool rises <see cref="ClimbRisePerFrame" /> units a frame
///     through the collision's walker state (<see cref="ArenaWalkerState" />), which the instant
///     <see cref="StepSmoothingRate" /> settles each sample, and the hover after it lasts <see cref="HoverFrames" /> frames.
/// </summary>
/// <remarks>
///     The game moves the walker once per rendered frame and renders at most one frame per timer tick: its loop waits for
///     the tick counter [0151] to change (0000:A428), which only the INT 08 handler writes, and ACD.EXE never reprograms
///     the timer chip (READ by the verifier). So 18.2 frames per second, the PC timer's default rate, is a CAP, INFERRED,
///     and every per-second figure below an upper bound.
/// </remarks>
internal static class ArenaWalkMotion
{
    /// <summary>The PC timer's default tick rate, 1,193,182 / 65,536 Hz: the game's frame-rate cap (INFERRED).</summary>
    public const double TimerTicksPerSecond = 1193182.0 / 65536.0;

    /// <summary>
    ///     Forward walking speed in native units per second. Game: 20 + ((s x (256 - burden)) &gt;&gt; 8) units per frame
    ///     with s = (Speed x 20) &gt;&gt; 8 (2294:1125; EMULATED 400 of 400 by the verifier), 20..27 for Speed 0..100, reached
    ///     over an 8-frame ramp (2826:0D20). Choice: the base 20 that every character moves, at the 18.2 Hz cap: 364 (the
    ///     cap gives 364..491 for Speed 0..100). The ramp, the mouse bands, the half-speed back step and the quarter-speed
    ///     swim are not modeled.
    /// </summary>
    public const float WalkSpeed = 364f;

    /// <summary>
    ///     Gravity in native units per second squared, standing for the game's fall (0000:F9C4, EMULATED): the eye drops 4
    ///     units a frame, the step doubling after every odd frame, until it reaches its target. Choice: the gravity whose
    ///     fall times best match that fall at the 18.2 Hz cap over drops of 4 to 256 units, 1,300 (root mean square of the
    ///     log time ratio 0.097, about 1% slow on average; the Shared default 1,500 scores 0.114 and falls 6% fast). A deep
    ///     fall still lands later than the game's, whose speed keeps doubling (400 units: 0.78 s against 0.60..0.66 s).
    /// </summary>
    public const float Gravity = 1300f;

    /// <summary>
    ///     The jump's apex above the standing eye. Game: ten frames of +10, +8, +6, +4, +2, -2, -4, -6, -8, -10
    ///     (2826:01DB, the table at DGROUP:7A58; READ), an apex of 30 after 5 frames.
    /// </summary>
    public const float JumpApex = 30f;

    /// <summary>
    ///     How fast a rise settles, per second. Game: the step is instant (0000:FADA writes the new eye in the frame the
    ///     walker reaches the platform). A rate this high closes the whole gap in any sample, so the eye a climb has risen to
    ///     in a sample (<see cref="ClimbRiseSpeed" />) is the eye the camera shows after it.
    /// </summary>
    public const float StepSmoothingRate = 1_000_000f;

    /// <summary>
    ///     The drop that starts a fall, in native units. Game: the eye falls toward any lower target (0000:F9C4). Choice:
    ///     one unit (the Shared camera needs a positive threshold), so every drop of more than a unit falls under
    ///     <see cref="Gravity" /> and a smaller one settles at once.
    /// </summary>
    public const float FallThreshold = 1f;

    /// <summary>
    ///     The eye's clearance below a ceiling: none. The walker's body runs from its feet to its eye with nothing above:
    ///     the game caps a jump's eye at the ceiling D80C itself (2826:01DB) and lets the walker under a platform whose
    ///     bottom is above its eye (0000:FB81), and a walker whose eye reaches a platform's bottom stands on its top
    ///     (<see cref="ArenaVoxelCollision" />).
    /// </summary>
    public const float CeilingHeadroom = 0f;

    /// <summary>
    ///     How far a swimmer's climb out of a pool raises the eye each frame: 6 (0000:F98B..F99B, READ and EMULATED by the
    ///     walk-masks investigator and verifier: 15, 24, 19 and 12 frames out of an interior, dry, city and wilderness pit).
    ///     The fast climber's 24 (18 more with C398 bit 0) is not modeled.
    /// </summary>
    public const int ClimbRisePerFrame = 6;

    /// <summary>
    ///     The climb's rise in native units per second: <see cref="ClimbRisePerFrame" /> a frame at the 18.2 Hz cap, 109.24,
    ///     as <see cref="WalkSpeed" /> is 20 a frame there. The collision raises the eye by it times each sample's time
    ///     (<see cref="ArenaWalkerState.ClimbEye" />), so one sample per frame at the cap rises frame for frame with the
    ///     game, and a faster sample rate reaches 60 within the game's last rise frame (the rise is continuous, a stated
    ///     choice).
    /// </summary>
    public const double ClimbRiseSpeed = ClimbRisePerFrame * TimerTicksPerSecond;

    /// <summary>
    ///     The hover after a climb reaches 60, in frames: E39F = 6 (0000:F9B6), which holds the eye for the clamp frame and 5
    ///     more because 0000:F57C counts it down first in every frame (the verifier's C1).
    /// </summary>
    public const int HoverFrames = 6;

    /// <summary>
    ///     The hover in seconds: <see cref="HoverFrames" /> frames at the 18.2 Hz cap, 0.3296, during which the eye does not
    ///     fall (0000:FA79) and no jump starts (2826:01E2; <see cref="ArenaWalkerState.HoldSeconds" />).
    /// </summary>
    public const double HoverSeconds = HoverFrames / TimerTicksPerSecond;

    /// <summary>
    ///     The jump's launch speed in native units per second: sqrt(2 x <see cref="Gravity" /> x <see cref="JumpApex" />),
    ///     279.3, whose apex under that gravity is 30. Choice: the apex, not the duration, which a single gravity cannot
    ///     also match: the game's jump takes 10 frames (0.55 s at the cap), this one 0.43 s; the Shared camera's
    ///     semi-implicit integration also lands the apex lower by about speed x frame time / 2 (28 at 60 frames per second).
    /// </summary>
    public static float JumpSpeed { get; } = MathF.Sqrt(2 * Gravity * JumpApex);

    /// <summary>
    ///     The options an Arena scene document carries: Y up, the eye <see cref="ArenaVoxelCollision.EyeHeight" /> (60) above
    ///     its feet, the values above, and the Shared defaults for flight, the speed range and the wheel.
    /// </summary>
    public static CameraMotionOptions Options { get; } = new(ArenaWorldFrame.WorldUp, walkSpeed: WalkSpeed,
        eyeHeight: ArenaVoxelCollision.EyeHeight, jumpSpeed: JumpSpeed, gravity: Gravity, ceilingHeadroom: CeilingHeadroom,
        stepSmoothingRate: StepSmoothingRate, fallThreshold: FallThreshold);
}
