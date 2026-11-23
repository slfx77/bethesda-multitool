using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Materials;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Selection and skin texture replacement for explicitly resolved Fallout actor armatures.</summary>
internal static class FalloutActorParts
{
    internal static IReadOnlyList<EquippedItem> Select(NpcAppearance appearance, bool equipment)
    {
        var selected = new List<EquippedItem>();
        uint occupied = 0;
        if (equipment && appearance.EquippedItems is { } outfit)
        {
            foreach (var part in outfit)
            {
                RequirePart(part);
                if ((occupied & part.BipedFlags) != 0)
                {
                    throw new NotSupportedException("Overlapping Fallout outfit armatures require an explicit layered selection.");
                }
                occupied |= part.BipedFlags;
                selected.Add(part);
            }
        }
        foreach (var skin in appearance.SkinParts)
        {
            RequirePart(skin);
            // Suppress the body mesh as a whole when the selected clothing owns its slot. Do not
            // intersect unrelated ARMO aggregate flags or draw a second naked body underneath it.
            if ((skin.BipedFlags & occupied) == 0)
            {
                selected.Add(skin);
            }
        }
        return selected;
    }

    /// <summary>Returns the selected mesh, copying FO76 geometry when replacing its immutable shader descriptor.</summary>
    internal static RenderableSubmesh ApplyInlineSkin(RenderableSubmesh mesh, TextureSetRecord texture,
        BethesdaGame game = BethesdaGame.Fallout4)
    {
        if (!string.IsNullOrWhiteSpace(texture.MaterialPath))
        {
            throw new InvalidOperationException("Material-backed skin must be resolved before mesh extraction.");
        }
        if (game == BethesdaGame.Fallout76)
        {
            return Fallout76ActorMaterial.ApplyInlineSkin(mesh, texture);
        }
        var material = mesh.Fallout4Material
            ?? throw new NotSupportedException("A Fallout 4 skin texture set requires a lighting material.");
        string?[] slots =
        [
            texture.DiffuseTexture, texture.NormalTexture, texture.EnvironmentTexture,
            texture.GlowTexture, texture.ParallaxTexture, texture.EnvironmentMapTexture,
            texture.Texture06, texture.Texture07, null, null
        ];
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
        return mesh;
    }

    private static void RequirePart(EquippedItem part)
    {
        if (part.IsPowerArmor || part.FalloutArmature is null ||
            string.IsNullOrWhiteSpace(part.MeshPath) || part.BipedFlags == 0)
        {
            throw new NotSupportedException("Fallout actor preview requires an explicit ordinary third-person armature.");
        }
    }
}
