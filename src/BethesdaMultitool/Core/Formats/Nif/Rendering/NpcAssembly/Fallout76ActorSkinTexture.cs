using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Puts a skin texture set on a Fallout 76 piece or body part. As in Fallout 4 only the surfaces whose material is
///     marked as skin take it, and they keep their other values. Inferred for this game, whose program is not read: all
///     its body and hand meshes carry the mark, and the gloves of a set that names skin do not.
/// </summary>
internal static class Fallout76ActorSkinTexture
{
    private const int StoredSlots = 10;
    private const int GlowSlot = 2;
    private const int PaletteSlot = 3;
    private const int EnvironmentSlot = 4;
    private const int ReflectanceSlot = 8;
    private const int LightingSlot = 9;

    /// <summary>The set's ten textures in slot order.</summary>
    /// <param name="set">The TXST record.</param>
    /// <param name="textures">Reads the material file of a set that names one; its textures replace the record's.</param>
    internal static IReadOnlyList<string?> Read(TextureSetRecord set, NifTextureResolver textures)
    {
        if (string.IsNullOrWhiteSpace(set.MaterialPath))
        {
            return
            [
                set.DiffuseTexture, set.NormalTexture, set.EnvironmentTexture, set.GlowTexture, set.ParallaxTexture,
                set.EnvironmentMapTexture, set.Texture06, set.Texture07, set.Texture08, set.Texture09
            ];
        }
        return textures.TryGetMaterial(set.MaterialPath) is { IsEffect: false, Version: >= 20 } material
            ? Enumerable.Range(0, StoredSlots).Select(material.GetTexturePath).ToArray()
            : throw new NotSupportedException($"Cannot read the Fallout 76 skin material '{set.MaterialPath}'.");
    }

    /// <summary>A skin surface with the textures; every other surface comes back as it is.</summary>
    /// <param name="source">One surface. It is not changed.</param>
    /// <param name="slots">The textures in slot order.</param>
    internal static RenderableSubmesh Apply(RenderableSubmesh source, IReadOnlyList<string?> slots)
    {
        if (!source.IsFallout76Skin)
        {
            return source;
        }
        var metadata = source.ShaderMetadata
            ?? throw new NotSupportedException("A Fallout 76 skin texture set requires a source shader.");
        var mesh = RenderableSubmeshCloner.DeepCloneWithShaderMetadata(source, metadata.WithTextureSlots(slots));
        mesh.DiffuseTexturePath = slots[0];
        mesh.NormalMapTexturePath = slots[1];
        mesh.SpecularMapTexturePath = slots[ReflectanceSlot];
        mesh.LightingMapTexturePath = slots[ReflectanceSlot] is null ? null : slots[LightingSlot];
        if (mesh.GradientMapTexturePath is not null)
        {
            mesh.GradientMapTexturePath = slots[PaletteSlot];
        }
        if (mesh.BgsmGlowMapTexturePath is not null)
        {
            mesh.BgsmGlowMapTexturePath = slots[GlowSlot];
        }
        if (mesh.EnvironmentMapTexturePath is not null)
        {
            mesh.EnvironmentMapTexturePath = slots[EnvironmentSlot];
        }
        return mesh;
    }
}
