using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
/// The fixed properties of a transparent draw that can make its per-draw constants change from frame to frame.
/// Any one of them set means the draw cannot keep a persistent constant block.
/// </summary>
internal readonly record struct BlendedStaticDrawFacts(
    bool IsBillboard, bool HasRigidNodeAnimation, bool HasPhysicsLiteSway, bool HasMaterialAlphaController,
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
            || facts.HasMaterialAlphaController || facts.IsGrass || facts.IsTallGrass || facts.HasLiveParticles
            || facts.HasParticleCenters || facts.HasFlipbook || facts.IsLeafBillboard || facts.SoftParticleEnabled
            || facts.HasSkin);

    /// <summary>
    /// Lanes are eligible when the shader reads no camera-dependent input for them: the camera basis is read
    /// only when TextureState.y is above 0.5, and the specular fade depends on the camera when it is enabled
    /// and Specular.w is positive. A NaN in either lane counts as camera-dependent.
    /// </summary>
    internal static bool AreLanesEligible(in BlendedMaterialPass12.Material lanes, bool specularLodFadeEnabled) =>
        lanes.TextureState.Y <= 0.5f && !(specularLodFadeEnabled && !(lanes.Specular.W <= 0f));
}
