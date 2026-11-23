using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Applies an explicitly selected Fallout 76 skin TXST to existing native material state.</summary>
internal static class Fallout76ActorMaterial
{
    internal static RenderableSubmesh ApplyInlineSkin(RenderableSubmesh source, TextureSetRecord texture)
    {
        var metadata = source.ShaderMetadata
            ?? throw new NotSupportedException("A Fallout 76 skin texture set requires a source shader.");
        string?[] slots =
        [
            texture.DiffuseTexture, texture.NormalTexture, texture.EnvironmentTexture,
            texture.GlowTexture, texture.ParallaxTexture, texture.EnvironmentMapTexture,
            texture.Texture06, texture.Texture07, texture.Texture08, texture.Texture09
        ];
        var mesh = RenderableSubmeshCloner.DeepCloneWithShaderMetadata(source, metadata.WithTextureSlots(slots));
        mesh.DiffuseTexturePath = texture.DiffuseTexture;
        mesh.NormalMapTexturePath = texture.NormalTexture;
        // The existing FO76 viewer consumes reflectance from slot 8. Retain all ten source slots,
        // including lighting slot 9, without inventing another shader or changing its enable flags.
        mesh.SpecularMapTexturePath = texture.Texture08;
        if (mesh.GradientMapTexturePath is not null)
        {
            mesh.GradientMapTexturePath = texture.GlowTexture;
        }
        if (mesh.BgsmGlowMapTexturePath is not null)
        {
            mesh.BgsmGlowMapTexturePath = texture.EnvironmentTexture;
        }
        if (mesh.EnvironmentMapTexturePath is not null)
        {
            mesh.EnvironmentMapTexturePath = texture.ParallaxTexture;
        }
        return mesh;
    }
}
