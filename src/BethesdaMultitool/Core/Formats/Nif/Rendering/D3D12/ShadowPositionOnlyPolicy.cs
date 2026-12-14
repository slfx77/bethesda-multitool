using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Decides which captured sun-shadow casters the position-only shadow pipeline draws
///     (<c>shadow_position.vert.hlsl</c>). For them the general shadow vertex shader
///     (<c>reference_instanced.vert.hlsl</c>, SHADOW_CARD_LIGHT_FACING) evaluates nothing but
///     <c>mul(viewProj, float4(mul(world, float4(position, 1)).xyz, 1))</c>, so both shaders write the same depth.
/// </summary>
internal static class ShadowPositionOnlyPolicy
{
    /// <summary>Texture-state z bit the general shader reads as tall-grass wind (IsTallGrassMaterial, 32u).</summary>
    internal const uint TallGrassWindTextureFlag = 1u << 5;

    /// <summary>
    ///     Texture-state z bit the general shader reads as Fallout 4 bendable-spline wind (IsBendableSplineWindMaterial,
    ///     262144u); the submesh flag of the same value is CachedSubmesh12.BendableSplineWindTextureFlag.
    /// </summary>
    internal const uint BendableSplineWindTextureFlag = 1u << 18;

    /// <summary>
    ///     Whether the general shadow shader reduces to the plain transform for this caster.
    ///     <list type="bullet">
    ///         <item>An alpha-tested caster needs the cutout pixel shader and its texture coordinates.</item>
    ///         <item>
    ///             A dynamic caster (<see cref="ShadowCasterMotionPolicy" />) moves its vertices in the shader (leaf
    ///             cards, SpeedTree, wind) or draws from a per-frame vertex buffer.
    ///         </item>
    ///         <item>
    ///             A texture-state y away from zero selects the leaf-card corner rebuild (above 0.5) or the SpeedTree
    ///             branch decode (below -0.5). The Starfield blend tags and the Skyrim hair tag (-2 to -6) also take
    ///             that branch, where a bitangent longer than one would weight the wind matrices.
    ///         </item>
    ///         <item>The tall-grass and bendable-spline bits of texture-state z add wind after the transform.</item>
    ///     </list>
    /// </summary>
    /// <param name="alphaTested">The caster draws through the cutout pixel shader.</param>
    /// <param name="isDynamic">The caster belongs to the dynamic set.</param>
    /// <param name="textureState">The submesh's stored texture state (x BC5, y leaf or branch tag, z flags).</param>
    /// <returns>True when the position-only pipeline draws the caster exactly.</returns>
    internal static bool Qualifies(bool alphaTested, bool isDynamic, Vector4 textureState)
    {
        if (alphaTested || isDynamic)
        {
            return false;
        }

        if (!(textureState.Y > -0.5f && textureState.Y < 0.5f) || !float.IsFinite(textureState.Z))
        {
            return false;
        }

        // The shader rounds z to an unsigned integer before testing its bits.
        var flags = (uint)MathF.Round(textureState.Z);
        return (flags & (TallGrassWindTextureFlag | BendableSplineWindTextureFlag)) == 0;
    }
}
