#if WINDOWS_GUI
using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Writes a playing material emission (<see cref="Animation.NifMaterialGlowAnimation" />) into the two constant
///     lanes the reference shader reads glow from. The placed-world renderer and the model viewer both use it, and a
///     submesh without one gets its stored constants back unchanged.
/// </summary>
internal static class MaterialGlowConstants12
{
    /// <summary>The specular lane: a full-bright shape's glow (color times multiplier) is in xyz, w stays.</summary>
    internal static Vector4 Specular(CachedSubmesh12 submesh, double clockSeconds, bool animationsEnabled)
    {
        var stored = submesh.EffectiveSpecular;
        if (submesh.MaterialGlow is not { } animation || !submesh.IsEmissive || submesh.IsLighting30)
        {
            return stored;
        }

        // A stored black emission draws unmodulated (the decoder puts white here); a multiplier alone cannot light it.
        if (animation.Color is null && animation.MaterialColor == Vector3.Zero)
        {
            return stored;
        }

        var glow = animation.Sample(clockSeconds, animationsEnabled);
        return new Vector4(glow.Color * glow.Multiplier, stored.W);
    }

    /// <summary>The Lighting30 lane: the raw emission color in xyz and the multiplier in w.</summary>
    internal static Vector4 Lighting30Emission(CachedSubmesh12 submesh, double clockSeconds, bool animationsEnabled)
    {
        if (submesh.MaterialGlow is not { } animation || !submesh.IsLighting30)
        {
            return submesh.Lighting30Emission;
        }

        var glow = animation.Sample(clockSeconds, animationsEnabled);
        return new Vector4(glow.Color, glow.Multiplier);
    }
}
#endif
