using System.Numerics;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The model matrix of a placed object (BoS level plan, slices S9 and S9b; docs/formats/bos-level-worlds.md sections
///     14.2 and 15.4, V-OBJ 2026-10-12: investigator TestOutput/bos-vobj-20261012, independent verifier
///     TestOutput/bos-vobj-verify-20261012, every claim confirmed): <c>world = p + s Rz(phi) (v / 16)</c> with
///     <c>phi = 2 pi (a + 0x4000) / 65536</c>.
/// </summary>
/// <remarks>
///     <para>
///         Read [C 0x0017FBD8, 0x00182420, 0x00139710 axis 2, 0x00139F38, 0x00177200; Xbox FUN_0004FD20, FUN_0004DD80,
///         FUN_0006FE70]: the constructor stores the placement's s16 angle a at object <c>+0xF0</c>, the stored f32 position
///         p at <c>+0xE0</c> and the record scale s (<see cref="BosLevelSceneObjectRecord.Scale" />) at <c>+0x88</c>; the
///         draw builds the identity, adds 0x4000 to a, rotates about axis 2 (+z) by a 65,536-per-turn binary angle (turning
///         +x toward +y, the sense of the world elements, spec 5.2), scales the 3 x 3 by s and writes p as the translation
///         row, no centre or pivot subtracted. Matrix rows, the images of the model axes: s(cos phi, sin phi, 0),
///         s(-sin phi, cos phi, 0), (0, 0, s), then p. The object view is unscaled (the world view is it times 4), so a
///         model unit is the stored integer / 16 (VU1 program 66's ITOF4), which the mesh documents already apply
///         (<c>BosMeshModelFormat.StoredUnit</c>): this matrix maps a document position, not a stored integer.
///     </para>
///     <para>
///         ⚑ Measured (V-OBJ, PS2, 6,938 placed class-1 objects): object vertices within 0.25 of a world vertex, code 50,248
///         against the sign flip 35,023 (201 to 7 on the 1,767 placements the flip turns), no quarter turn 974; 322 of 565
///         doors meet their frames' walls under the code and 0 under any quarter-turn rival. The same rule in BMT's own
///         census (S9 scripts/census_objects.py, classes 1, 2, 3 and 13, each axis within 0.25): 53,153 against the flip's
///         36,340.
///     </para>
///     <para>
///         System.Numerics row-vector form: M11 = s cos phi, M12 = s sin phi, M21 = -s sin phi, M22 = s cos phi, M33 = s,
///         row 4 = p; cosine and sine in double, rounded once to float. The jitter (record <c>+0x28</c>, a random term the
///         engine draws per spawn) is not applied (<see cref="BosLevelSceneFormat.ObjectScaleRule" />): it is 0 on every
///         placed object of classes 1, 2, 3 and 13 of both discs and non-zero on 1,665 of the 2,568 PS2 actor placements.
///     </para>
///     <para>
///         Actors (class 0, slice S9b) take the same matrix: their constructors call 0x0017FBD8 first and both actor
///         vtables hold 0x00182420 at <c>+0x12C</c> (read 2026-10-12, S9b scripts/actor_vtables.py); the draw then
///         composes each bone with it, and the scene's actor documents hold the skinned frame 0 of the rest animation
///         (<see cref="BosLevelSceneFormat.ActorPoseRule" />, slice S9c), the held weapon's transform this matrix times
///         M_bone x H (<see cref="BosLevelSceneFormat.ActorWeaponRule" />). ⚑ Measured on the PS2 actors (S9b
///         scripts/census_actor_facing.py, mean free distance over five horizontal rays from mid height along the
///         heading, the image of model -y): the rule's heading sees more open space than the sign flip's on 1,217 of
///         the 1,968 placements the flip turns (the flip on 680), than no quarter turn's on 1,701 of 2,568 (772) and
///         than the half turn's on 1,660 (818).
///     </para>
/// </remarks>
internal static class BosLevelSceneObjectMatrix
{
    /// <summary>Binary angle units per turn.</summary>
    public const int UnitsPerTurn = 65536;

    /// <summary>The quarter turn the draw adds to the stored angle (0x00182420: <c>addiu a2, a2, 0x4000</c>).</summary>
    public const int QuarterTurn = 0x4000;

    /// <summary>The drawn rotation angle phi, in radians, of a stored placement angle: 2 pi (a + 0x4000) / 65536.</summary>
    /// <param name="angle">The placement's stored s16 angle.</param>
    /// <returns>phi in [0, 2 pi).</returns>
    public static double Phi(short angle)
    {
        var units = (angle + QuarterTurn) & (UnitsPerTurn - 1);
        return 2.0 * Math.PI * units / UnitsPerTurn;
    }

    /// <summary>The placement transform (see the type remarks).</summary>
    /// <param name="angle">The placement's stored s16 angle.</param>
    /// <param name="scale">The record's scale (<see cref="BosLevelSceneObjectRecord.Scale" />).</param>
    /// <param name="position">The placement's stored position, world units.</param>
    /// <returns>The row-vector transform from a mesh document (positions stored / 16) into the level.</returns>
    public static Matrix4x4 Of(short angle, float scale, Vector3 position)
    {
        var phi = Phi(angle);
        var cos = (float)(scale * Math.Cos(phi));
        var sin = (float)(scale * Math.Sin(phi));
        return new Matrix4x4(
            cos, sin, 0f, 0f,
            -sin, cos, 0f, 0f,
            0f, 0f, scale, 0f,
            position.X, position.Y, position.Z, 1f);
    }
}
