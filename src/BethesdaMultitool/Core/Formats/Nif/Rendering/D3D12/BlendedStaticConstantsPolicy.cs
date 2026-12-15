using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// The fixed properties of a transparent draw that can make its per-draw constants change from frame to frame.
/// Any one of them set means the draw cannot keep a persistent constant block.
/// </summary>
internal readonly record struct BlendedStaticDrawFacts(
    bool IsBillboard, bool HasRigidNodeAnimation, bool HasPhysicsLiteSway, bool HasMaterialAlphaController,
    bool HasMaterialGlow,
    bool IsGrass, bool IsTallGrass, bool HasLiveParticles, bool HasParticleCenters, bool HasFlipbook,
    bool IsLeafBillboard, bool SoftParticleEnabled, bool HasSkin);

/// <summary>
/// Decides which transparent draws may keep their per-draw constants in a persistent block. Every rule fails
/// closed: a draw that is not provably static is drawn the dynamic way.
/// </summary>
internal static class BlendedStaticConstantsPolicy
{
    /// <summary>
    /// Morrowind only: the game whose transparent pass was measured and whose ordered indirect runs are on by
    /// default. Another game joins by being added here after its own measurement, not by a switch. Fallout:
    /// New Vegas must not be added while its telemetry observes every transparent draw individually, because a
    /// draw served from a persistent block is not observed.
    /// </summary>
    internal static bool IsEnabled(BethesdaGame game) => game == BethesdaGame.Morrowind;

    /// <summary>A draw is static-class only when none of the facts that animate its constants is set.</summary>
    internal static bool IsStaticClass(in BlendedStaticDrawFacts facts) =>
        !(facts.IsBillboard || facts.HasRigidNodeAnimation || facts.HasPhysicsLiteSway
            || facts.HasMaterialAlphaController || facts.HasMaterialGlow
            || facts.IsGrass || facts.IsTallGrass || facts.HasLiveParticles
            || facts.HasParticleCenters || facts.HasFlipbook || facts.IsLeafBillboard || facts.SoftParticleEnabled
            || facts.HasSkin);

    /// <summary>
    /// Lanes are eligible when the shader reads no camera-dependent input for them: the camera basis is read
    /// only when TextureState.y is above 0.5, and the specular fade depends on the camera when it is enabled
    /// and Specular.w is positive or TextureState.w is the FO3/FNV SM3003 hair tag, whose AnisoMap lobe takes the
    /// fade with Specular.w 0 (FalloutHairMaterialPolicy.TakesSpecularLodFade). A NaN in either lane counts as
    /// camera-dependent.
    /// </summary>
    internal static bool AreLanesEligible(in BlendedMaterialPass12.Material lanes, bool specularLodFadeEnabled) =>
        lanes.TextureState.Y <= 0.5f && !(specularLodFadeEnabled &&
            (!(lanes.Specular.W <= 0f) || lanes.TextureState.W == FalloutHairMaterialPolicy.SpecularTextureState));

    /// <summary>
    /// Whether the assignment in progress may copy slots and material entries from a set assigned earlier. The
    /// set's stamp must be set, name the tables' current generation (no clear since) and the set's current draw
    /// count (its list was not cleared or refilled), and lie 1 to <paramref name="assignmentsKept" /> assignments
    /// back: none of the sweeps that ended since can have freed a slot or entry the set names, and a live slot
    /// never changes its identity, so each one still belongs to the identity of the set's draw.
    /// </summary>
    /// <param name="stamp">The set's stamp, written when its own assignment ended.</param>
    /// <param name="assignment">The number of the assignment in progress.</param>
    /// <param name="assignmentsKept">The number of assignments in a row without a slot that free it.</param>
    /// <param name="tableGeneration">The tables' clear generation now.</param>
    /// <param name="drawCount">The number of transparent draws the set holds now.</param>
    internal static bool CanHintFrom(in BlendedStaticAssignmentStamp stamp, ulong assignment, int assignmentsKept,
        ulong tableGeneration, int drawCount) =>
        stamp.Assignment != 0
        && stamp.TableGeneration == tableGeneration
        && stamp.DrawCount == drawCount
        && assignmentsKept > 0
        && assignment > stamp.Assignment
        && assignment - stamp.Assignment <= (ulong)assignmentsKept;
}
