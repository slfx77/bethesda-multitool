using Slfx77.Multitool.Core.Models;

namespace BethesdaMultitool.Core.Modeling.Scene.Battlespire;

/// <summary>
///     Copies a material with another name, base texture and lit flag, every other property kept: how a lit scene binds a
///     texture variant (<see cref="Bs6SceneLighting" />) and how the composed scene shares one image row per variant
///     (<see cref="Bs6SceneLightBindings" />).
/// </summary>
internal static class Bs6SceneLitMaterials
{
    /// <summary>The copy (see the type remarks).</summary>
    /// <param name="source">The material to copy.</param>
    /// <param name="name">The copy's name.</param>
    /// <param name="texture">The copy's base texture binding.</param>
    /// <param name="unlit">Whether the copy is unlit.</param>
    /// <returns>The copy.</returns>
    public static SceneMaterial With(SceneMaterial source, string name, SceneTextureBinding? texture, bool unlit)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(name);
        return new SceneMaterial(name, source.BaseColor, texture, source.AlphaMode, source.AlphaCutoff,
            source.DoubleSided, unlit, source.ExtrasJson)
        {
            LightingModel = source.LightingModel,
            Source = source.Source,
            RenderState = source.RenderState,
            NormalTexture = source.NormalTexture,
            NormalScale = source.NormalScale,
            MetallicRoughnessTexture = source.MetallicRoughnessTexture,
            MetallicFactor = source.MetallicFactor,
            RoughnessFactor = source.RoughnessFactor,
            IndexOfRefraction = source.IndexOfRefraction,
            TransmissionFactor = source.TransmissionFactor,
            TransmissionTexture = source.TransmissionTexture,
            ClearcoatFactor = source.ClearcoatFactor,
            ClearcoatRoughnessFactor = source.ClearcoatRoughnessFactor,
            ClearcoatTexture = source.ClearcoatTexture,
            ClearcoatRoughnessTexture = source.ClearcoatRoughnessTexture,
            ClearcoatNormalTexture = source.ClearcoatNormalTexture,
            ClearcoatNormalScale = source.ClearcoatNormalScale,
            SpecularTexture = source.SpecularTexture,
            SpecularFactor = source.SpecularFactor,
            SpecularColorTexture = source.SpecularColorTexture,
            SpecularColorFactor = source.SpecularColorFactor,
            OcclusionTexture = source.OcclusionTexture,
            OcclusionStrength = source.OcclusionStrength,
            EmissiveTexture = source.EmissiveTexture,
            EmissiveFactor = source.EmissiveFactor,
            EmissiveStrength = source.EmissiveStrength
        };
    }
}
