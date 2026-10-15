using Slfx77.Multitool.Core.Presentation;

namespace BethesdaMultitool.Core.Worlds.Arena;

/// <summary>
///     What ACD.EXE keeps about its walker between frames, as the Shared camera's per-walker state
///     (<see cref="CameraWalkerState" />): the eye target E8BC, the hover E39F and, within one sample, the eye a climb
///     has risen to (C3D2 with C398 bit 0x200) and whether the voxel the move started from is a chasm under MAP1 0
///     ([CB90]). <see cref="ArenaVoxelCollision" /> creates it and returns a new one for every change;
///     <see cref="CameraMotion" /> hands it to the collision's walker queries each sample and publishes it with the
///     camera, or not at all (plan F1, owner ruling "always engine-faithful"; the walker-state design,
///     <c>TestOutput/arena-walker-state-design-20261013/DESIGN.txt</c>, on the walk-masks investigator's and verifier's
///     emulation, <c>TestOutput/arena-walk-masks-re-20261013</c> and <c>arena-walk-masks-re-verify-20261013</c>).
/// </summary>
/// <remarks>
///     A fresh walker (level entry, a teleport, a new view, a change of mode or of collision) holds the base floor's
///     target, 0, no hover and no climb. The game never initializes E8BC: only 0000:F766 and 0000:FA62 write it, and level
///     entry stores the eye C3D2 = 60 alone (0000:A24A), so a walker entering a level keeps the target it had before; BMT
///     starting at the base floor is a stated choice.
/// </remarks>
internal sealed record ArenaWalkerState : CameraWalkerState
{
    /// <summary>Creates a fresh walker: the base floor's target, no hover, no climb.</summary>
    /// <param name="collision">The collision that owns the state.</param>
    public ArenaWalkerState(ArenaVoxelCollision collision)
        : base(collision)
    {
    }

    /// <summary>
    ///     The eye target E8BC less the eye height: the ground the walker last took a target from. 0000:FA62 stores the
    ///     target every frame, and a voxel that sets none keeps it: a raised platform walked under or failing the ceiling
    ///     test (0000:F73B), and any other MAP1 word with bit 15 (0000:F9F4..F9F9; a word whose two bytes are equal gives
    ///     the base floor, 0000:F9F0), at an eye of 60 or more. The game's own target: the stated rim (ground 0 on a
    ///     chasm voxel's rim, see <see cref="ArenaVoxelCollision" />) changes the ground the walker is shown, never this.
    /// </summary>
    public float TargetGround { get; init; }

    /// <summary>
    ///     The hover E39F as the time it has left, in seconds: <see cref="ArenaWalkMotion.HoverSeconds" /> when a climb
    ///     reaches 60 (0000:F9B0..F9BB), then counted down by each sample's time from the next sample on, as 0000:F57C counts
    ///     it down first in every frame. While it runs the eye does not fall (0000:FA79) and no jump starts (2826:01E2).
    /// </summary>
    public double HoldSeconds { get; init; }

    /// <summary>
    ///     The eye this sample's climb has reached (C3D2 after 0000:F98B, clamped to 60 at 0000:F9B0), or null when the move
    ///     climbed nothing: set only by <see cref="ArenaVoxelCollision.ResolveWalkerHorizontal" /> and cleared by the same
    ///     sample's <see cref="ArenaVoxelCollision.SampleWalkerGround" />. While it is set the eye does not fall (C398 bit
    ///     0x200, 0000:F9BC), the ground stands the walker at least there and the eye target is read at it: 0000:F57C makes
    ///     the move (F5A0) before F9C4 (F5A4) reads C3D2, 60 in the clamp frame.
    /// </summary>
    public float? ClimbEye { get; init; }

    /// <summary>
    ///     Whether the voxel this sample's move started from is a chasm under MAP1 0, the voxel whose words the jump
    ///     check reads at [CB90] (2826:01FC..0211): only 0000:C923 writes [CB90] (at C960 and C976), and the frame loop
    ///     calls it at 0000:A385, before F57C at A3B3 and so before the move; 2294:01E8, its only other writer, runs at
    ///     mode entry. Set only by <see cref="ArenaVoxelCollision.ResolveWalkerHorizontal" />, from the eye before the
    ///     move, and cleared by the same sample's <see cref="ArenaVoxelCollision.SampleWalkerGround" />; null when the
    ///     sample resolved no move, where the eye's own voxel is the one it started in.
    /// </summary>
    public bool? StartOverAirChasm { get; init; }
}
