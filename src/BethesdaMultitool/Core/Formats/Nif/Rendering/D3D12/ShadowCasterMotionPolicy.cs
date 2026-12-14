namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Which captured sun-shadow casters one cascade replay submits.</summary>
internal enum ShadowCasterSet
{
    /// <summary>Every caster: the cascades without a static cache.</summary>
    All,

    /// <summary>Casters whose depth cannot change while the cascade's published frustum holds.</summary>
    Static,

    /// <summary>Casters that can move or change coverage from one frame to the next.</summary>
    Dynamic
}

/// <summary>
///     Structural facts about one captured sun-shadow caster, read from its submesh and batch. None of them
///     depends on the GUI Animations switch, the wind strength or the skinning budget: those change between
///     frames, and a caster must never change sides between the frame that filled a static cache and a later
///     refresh that copies it — it would then either lose its shadow or keep a stale copy beside the moving one.
/// </summary>
internal readonly record struct ShadowCasterMotionFacts(
    bool IsLeafBillboard,
    bool HasSpeedTree,
    bool HasSkinOrCpuPose,
    bool HasKeyframeAnimation,
    bool HasPhysicsLiteSway,
    bool HasRigidNodeAnimation,
    bool UsesTallGrassWind,
    bool UsesBendableSplineWind,
    bool HasLiveParticles,
    bool AlphaTested,
    bool HasUvScroll,
    bool HasFlipbook,
    bool HasMaterialAlphaController);

/// <summary>
///     Splits sun-shadow casters into the static set, drawn once into a near cascade's static cache when the
///     cascade refits or its content changes, and the dynamic set, redrawn over a copy of that cache on every
///     animated refresh. A static caster's depth depends only on its mesh, its placement, the published light
///     frustum and the render origin, all of which are part of the cache key; anything the vertex or depth
///     pixel shader varies with the clock makes the caster dynamic. Reversed-Z depth keeps the nearest
///     fragment whatever the draw order, so a copied static cache plus the dynamic draws equals one replay
///     of every caster.
/// </summary>
internal static class ShadowCasterMotionPolicy
{
    internal static bool IsDynamic(in ShadowCasterMotionFacts facts)
    {
        // Geometry moved in the vertex shader (leaf rock/rustle, SpeedTree wind matrices, tall-grass and
        // bendable-spline wind), on the CPU (skinning, keyframe poses, live particles) or by per-instance
        // matrices (physics-lite sway, rigid node animation).
        if (facts.IsLeafBillboard || facts.HasSpeedTree || facts.HasSkinOrCpuPose || facts.HasKeyframeAnimation ||
            facts.HasPhysicsLiteSway || facts.HasRigidNodeAnimation || facts.UsesTallGrassWind ||
            facts.UsesBendableSplineWind || facts.HasLiveParticles)
        {
            return true;
        }

        // Coverage that follows the clock. Only the alpha-tested depth pass reads the texture, its UVs and
        // the material alpha; an opaque caster's depth ignores all three.
        return facts.AlphaTested && (facts.HasUvScroll || facts.HasFlipbook || facts.HasMaterialAlphaController);
    }

    /// <summary>True when <paramref name="set" /> submits a caster with the given classification.</summary>
    internal static bool Includes(ShadowCasterSet set, bool isDynamic) => set switch
    {
        ShadowCasterSet.Static => !isDynamic,
        ShadowCasterSet.Dynamic => isDynamic,
        _ => true
    };
}
