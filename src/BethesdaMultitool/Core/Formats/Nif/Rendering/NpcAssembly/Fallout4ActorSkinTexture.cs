using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Puts a skin texture set on a worn piece or a body part. After the material swap the game replaces the textures
///     of every surface whose material is marked as skin tinted and leaves its other values and every other surface
///     alone (DoAdjustSkinComplexion, 1.10.155).
/// </summary>
internal static class Fallout4ActorSkinTexture
{
    private const int StoredSlots = 8;

    /// <summary>The set's textures in the engine's slot order.</summary>
    /// <param name="set">The TXST record.</param>
    /// <param name="textures">Reads the material file of a set that names one.</param>
    /// <returns>Eight paths; a set with a material file takes the first eight of that file
    ///     (BGSTextureSet::GetTexturesFromMaterial).</returns>
    internal static IReadOnlyList<string?> Read(TextureSetRecord set, NifTextureResolver textures)
    {
        if (string.IsNullOrWhiteSpace(set.MaterialPath))
        {
            return
            [
                set.DiffuseTexture, set.NormalTexture, set.EnvironmentTexture, set.GlowTexture,
                set.ParallaxTexture, set.EnvironmentMapTexture, set.Texture06, set.Texture07
            ];
        }
        return textures.TryGetMaterial(set.MaterialPath) is { IsEffect: false, Version: 2 } material
            ? Fallout4MaterialPrecedence.Resolve(new Fallout4LightingBlockFacts(), material).EngineSlots.Take(StoredSlots).ToArray()
            : throw new NotSupportedException($"Cannot read the Fallout 4 skin material '{set.MaterialPath}'.");
    }

    /// <summary>Gives a skin surface the textures. Every other surface keeps its own.</summary>
    /// <param name="mesh">One surface; changed in place.</param>
    /// <param name="slots">The textures in the engine's slot order.</param>
    /// <returns>Whether the surface took them.</returns>
    internal static bool Apply(RenderableSubmesh mesh, IReadOnlyList<string?> slots)
    {
        if (mesh.Fallout4Material is not { } material || (material.Flags1 & Fallout4MaterialPrecedence.SkinTintFlag1) == 0)
        {
            return false;
        }
        var textures = Fallout4MaterialPrecedence.Resolve(new Fallout4LightingBlockFacts
        {
            Flags1 = material.Flags1,
            Flags2 = material.Flags2,
            TextureSet = slots
        }, null);
        mesh.Fallout4Material = material with
        {
            EngineSlots = textures.EngineSlots,
            EngineDefaults = textures.EngineDefaults,
            EnvironmentCubePath = textures.EnvironmentCubePath
        };
        mesh.DiffuseTexturePath = textures.Slot(0);
        mesh.NormalMapTexturePath = textures.Slot(1);
        mesh.SpecularMapTexturePath = material.SpecularScale > 0f ? textures.Slot(7) : null;
        mesh.EnvironmentMapTexturePath = textures.EnvironmentCubePath;
        return true;
    }
}
