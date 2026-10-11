using Slfx77.Multitool.Core.Inspection;
using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Redguard;

/// <summary>
///     Redguard's walk in the Shared camera's terms: Cyrus's body and where RG.EXE aims its camera (B6, 2026-10-10;
///     investigator and verifier, <c>TestOutput/rg-exe-b6-re-20261010</c> and <c>-verify</c>;
///     docs/formats/redguard-rg-exe-scape-shading-20261010.md section 5), each value stated in world units beside its
///     source. The scene documents are in native units (a world unit is 256), so the options carry a unit scale of 256 and
///     every dimensioned value, the Shared defaults included, reads as world units.
/// </summary>
/// <remarks>
///     <para>
///         <b>Eye.</b> Redguard is played from behind Cyrus, so no value of RG.EXE is an eye: Cyrus's ORIGIN stands 62 above
///         his feet (the collision origin his spheres hang from) and the camera aims at its TARGET, SYSTEM.INI
///         <c>[camera] target_offset_y=-14000</c> native units from the origin (Y down): 54.6875 world units above it,
///         116.6875 above the feet. The walk mode stands its eye at that target, the height the game looks from; the Shared
///         contract needs only that the walk body and the options agree on it. (CYRUS's attribute byte 105 gives
///         (105 - 127) x 500 = -11,000 native units instead, about 105 above the feet, through FUN_00021C74; which camera
///         mode uses which was not traced.)
///     </para>
///     <para>
///         <b>Body.</b> Two spheres of radius 24 at y -42 and -12 from the origin (BuildSphereObject on CYRUS's MPSZ row,
///         emulated), so Cyrus's body runs from 50 above his feet (the post_collide_height gap, SYSTEM.INI 50) to 128;
///         the walk body is one vertical cylinder of radius 24 over that span: <see cref="StepHeight" /> 50 below it,
///         <see cref="HeadClearance" /> above the eye to 128. A floor more than 50 below the feet is not taken
///         (SurfaceUnder's 50, 0x82234 to FUN_00026C73): <see cref="FallThreshold" />.
///     </para>
///     <para>
///         <b>Collision.</b> No document collision: the world presenter walks the shown geometry with <see cref="Body" />, the
///         terrain, the statics and the objects (the flats are billboards, which it leaves out). RG.EXE collides with the
///         statics (3,883 of 4,161 by faces, 104 by spheres, 174 never), the objects, other actors and ropes, and walks the
///         terrain only as a floor: it never stops Cyrus as a wall and its floor search has no upper bound on the terrain.
///         The presenter instead treats terrain steeper than 45 degrees as a wall where it rises more than the step within
///         the radius (steeper than about 64 degrees here) and stands on faces up to 60 degrees, where RG.EXE stands on
///         51.18 degrees, slides Cyrus down to 80.67 and treats steeper faces as walls (attribute bit 1, which CYRUS has).
///         Gained over the terrain-only collision this replaces (<see cref="RedguardTerrainCollision" />): houses, walls and
///         rocks stop the walker and docks, bridges, stairs and floors carry it, as they carry Cyrus.
///     </para>
///     <para>
///         <b>Not read</b>: the walking and running speeds (Cyrus's animations move him), gravity and the jump (SYSTEM.INI's
///         <c>jump_height=80</c> and <c>jump_time=6</c> are not traced to units), and swimming (swim_depth 40): the Shared
///         defaults apply, read as world units (100 a second walking, 700 a second jumping, 1,500 a second squared falling).
///     </para>
/// </remarks>
internal static class RedguardWalkMotion
{
    /// <summary>Native (document) units per world unit: the options' unit scale.</summary>
    public const float UnitScale = RedguardWorldFrame.NativeUnitsPerWorldUnit;

    /// <summary>Cyrus's origin above his feet: his spheres hang from it (see the type remarks).</summary>
    public const float OriginHeight = 62f;

    /// <summary>The camera target above the origin: SYSTEM.INI <c>target_offset_y=-14000</c> native units, Y down.</summary>
    public const float CameraTargetAboveOrigin = 14_000f / 256f;

    /// <summary>The walk mode's eye above the feet: the camera target, 116.6875.</summary>
    public const float EyeHeight = OriginHeight + CameraTargetAboveOrigin;

    /// <summary>The gap below Cyrus's lower sphere: post_collide_height 50 (the step a mesh floor may rise).</summary>
    public const float StepHeight = 50f;

    /// <summary>The radius of both of Cyrus's spheres.</summary>
    public const float Radius = 24f;

    /// <summary>The top of Cyrus's upper sphere above his feet: 62 + 42 + 24 = 128.</summary>
    public const float BodyTop = OriginHeight + 42f + Radius;

    /// <summary>The body above the eye: 128 - 116.6875 = 11.3125, also the eye's clearance below a ceiling.</summary>
    public const float HeadClearance = BodyTop - EyeHeight;

    /// <summary>A floor more than 50 below the feet is not taken, and the walker falls (SurfaceUnder's 50).</summary>
    public const float FallThreshold = 50f;

    /// <summary>The retreat from a wall: the Shared derived body's 0.05, read as world units (RG.EXE's slide was not traced to a distance).</summary>
    public const float ContactOffset = 0.05f;

    /// <summary>A short line for the Inspection panel.</summary>
    public const string Summary =
        "RG.EXE's (B6): eye 116.7 above the feet, the camera target (Cyrus's origin 62 above them plus SYSTEM.INI's " +
        "target_offset_y); a 24-unit radius from 50 to 128 above the feet (Cyrus's two spheres); the terrain, statics and " +
        "objects collide, where RG.EXE walks the terrain only as a floor; speeds, gravity and the jump not read";

    /// <summary>The options a Redguard scene document carries (see the type remarks); the rest are the Shared defaults.</summary>
    public static CameraMotionOptions Options { get; } = new(RedguardWorldFrame.WorldUp, UnitScale,
        eyeHeight: EyeHeight, ceilingHeadroom: HeadClearance, fallThreshold: FallThreshold);

    /// <summary>The body the presenter's geometry collision walks with, in native units (its eye is the options').</summary>
    public static SceneWalkBody Body { get; } = new(Options.EyeHeight, StepHeight * UnitScale, Radius * UnitScale,
        HeadClearance * UnitScale, ContactOffset * UnitScale);
}
