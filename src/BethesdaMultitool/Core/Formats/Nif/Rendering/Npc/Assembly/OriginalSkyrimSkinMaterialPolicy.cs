using System.Numerics;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Applies TESV's selected ARMA skin or authored head material only to its Facegen shader shapes.</summary>
internal static class OriginalSkyrimSkinMaterialPolicy
{
    private const uint Facegen = 1u << 10;
    private const uint FacegenRgbTint = 1u << 21;
    private const uint ModelSpaceNormal = 1u << 12;

    /// <summary>Retains authored head textures or applies selected biped textures and quantized QNAM tint.</summary>
    /// <remarks>
    ///     Only the color and the normal texture are required. Children's skin has no shine texture and gets no shine; skin
    ///     without a texture for the light below the surface gets no such light. A head without its own tint and detail
    ///     textures is a plain head part and is colored like the body.
    /// </remarks>
    /// <exception cref="NotSupportedException">A required texture or supported shader parameter is unavailable.</exception>
    internal static void Apply(RenderableSubmesh mesh, TextureSetRecord? textureSet, Vector3? bodyTint,
        SkyrimActorSourceProfile sourceProfile = SkyrimActorSourceProfile.OriginalSkyrim)
    {
        var shader = mesh.ShaderMetadata;
        if (shader?.PropertyType != "BSLightingShaderProperty" ||
            (shader.ShaderFlags.GetValueOrDefault() & (Facegen | FacegenRgbTint)) == 0)
        {
            return;
        }
        // AdjustSkinComplexion converts Facegen to RGB-tint only for an admitted biped material.
        // A baked Facegen head instead retains its tint/detail maps and never consumes QNAM.
        var facegenHead = textureSet is null && (shader.ShaderFlags.GetValueOrDefault() & FacegenRgbTint) == 0 &&
            !string.IsNullOrWhiteSpace(shader.GetTextureSlot(3)) && !string.IsNullOrWhiteSpace(shader.GetTextureSlot(6));
        // This bounded native profile implements ordinary directional skin plus optional SSS.
        // Preserve an explicit refusal for additional authored lighting/UV programs.
        if ((shader.ShaderFlags.GetValueOrDefault() & (1u << 23)) != 0 ||
            (shader.ShaderFlags2.GetValueOrDefault() & ((1u << 21) | (1u << 26) | (1u << 27))) != 0)
        {
            throw new NotSupportedException("Original Skyrim skin uses unprepared projected, anisotropic, rim or back lighting.");
        }
        var effectiveFlags = facegenHead
            ? shader.ShaderFlags.GetValueOrDefault()
            : (shader.ShaderFlags.GetValueOrDefault() & ~Facegen) | FacegenRgbTint;
        if (((NifSkyrimShaderTechnique.DetermineBase(effectiveFlags, shader.ShaderFlags2.GetValueOrDefault()) >> 21) & 0x3F) !=
            (facegenHead ? NifSkyrimShaderTechnique.Facegen : NifSkyrimShaderTechnique.FacegenRgbTint))
        {
            throw new NotSupportedException("Original Skyrim skin is overridden by another shader family.");
        }
        var tint = facegenHead ? Vector3.One : QuantizeBodyTint(bodyTint ??
            throw new NotSupportedException("Original Skyrim skin requires the selected NPC's QNAM body tint."));
        var diffuse = textureSet is null ? shader.GetTextureSlot(0) : textureSet.DiffuseTexture;
        var normal = textureSet is null ? shader.GetTextureSlot(1) : textureSet.NormalTexture;
        var subsurface = textureSet is null ? shader.GetTextureSlot(2) : textureSet.GlowTexture;
        var specular = textureSet is null ? shader.GetTextureSlot(7) : textureSet.Texture07;
        static string? Optional(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : NifTexturePathUtility.Normalize(value);
        static string Require(string? value, string role) => Optional(value) ??
            throw new NotSupportedException($"Original Skyrim skin requires an authored {role} texture.");
        var modelSpace = textureSet is null
            ? (shader.ShaderFlags.GetValueOrDefault() & ModelSpaceNormal) != 0
            : (textureSet.Flags & 4) != 0;
        // SSE reuses the declared K5/TESV math assumption, but never claims original-TESV source identity.
        OriginalSkyrimLightingParameters lighting;
        if (sourceProfile == SkyrimActorSourceProfile.SkyrimSpecialEdition)
        {
            var se = shader.SkyrimSeActorLighting ??
                throw new NotSupportedException("SSE skin has no strict authored BS100 lighting parameters.");
            lighting = new OriginalSkyrimLightingParameters(se.Glossiness, se.SpecularColor,
                se.SpecularStrength, se.LightingEffect1);
        }
        else
        {
            lighting = shader.OriginalSkyrimLighting ??
                throw new NotSupportedException("Original Skyrim skin has no supported authored lighting parameters.");
        }
        if (!float.IsFinite(lighting.LightingEffect1) || lighting.LightingEffect1 < 0f ||
            !float.IsFinite(lighting.Glossiness) || !float.IsFinite(lighting.SpecularStrength) || lighting.SpecularStrength < 0f ||
            !float.IsFinite(lighting.SpecularColor.X) || !float.IsFinite(lighting.SpecularColor.Y) ||
            !float.IsFinite(lighting.SpecularColor.Z))
        {
            throw new NotSupportedException("Original Skyrim skin lighting is not finite.");
        }
        var flags2 = shader.ShaderFlags2.GetValueOrDefault();
        var softLightingEnabled = (flags2 & (1u << 25)) != 0 && !string.IsNullOrWhiteSpace(subsurface);
        var specularEnabled = ((shader.ShaderFlags.GetValueOrDefault() & 1) != 0 || (flags2 & (1u << 9)) != 0) &&
            (!modelSpace || !string.IsNullOrWhiteSpace(specular));
        var glossiness = lighting.Glossiness;
        if ((shader.ShaderFlags.GetValueOrDefault() & 1) != 0 && glossiness <= 0f)
        {
            glossiness = 1f;
        }
        // Tangent-space scars use normal alpha for specular and omit unused skin maps.
        mesh.OriginalSkyrimSkin = new OriginalSkyrimSkinMaterial(Require(diffuse, "diffuse"), Require(normal, "normal"),
            facegenHead || softLightingEnabled ? Optional(subsurface) : null,
            modelSpace ? Optional(specular) : null, tint, modelSpace)
        {
            SourceProfile = sourceProfile,
            IsFacegenHead = facegenHead,
            DetailTexturePath = facegenHead ? Optional(shader.GetTextureSlot(3)) : null,
            TintTexturePath = facegenHead ? Optional(shader.GetTextureSlot(6)) : null,
            SoftLightingEnabled = softLightingEnabled,
            SoftLightingRolloff = lighting.LightingEffect1,
            Specular = new Vector4(lighting.SpecularColor * lighting.SpecularStrength,
                specularEnabled ? glossiness : 0f)
        };
        mesh.DiffuseTexturePath = mesh.OriginalSkyrimSkin.DiffuseTexturePath;
        // glTF and generic material paths interpret this lane as tangent-space. Native Skyrim
        // consumes the explicitly typed carrier, never a model-space map mislabeled as TBN.
        mesh.NormalMapTexturePath = modelSpace ? null : mesh.OriginalSkyrimSkin.NormalTexturePath;
    }

    internal static Vector3 QuantizeBodyTint(Vector3 authored)
    {
        static float Channel(float value)
        {
            if (!float.IsFinite(value) || value < 0f || value > 1f)
            {
                throw new NotSupportedException("Original Skyrim QNAM body tint is outside its supported finite unit range.");
            }
            // TESNPC::Load 005E7421–005E74F3 truncates float*255 to its stored byte.
            return (byte)(int)(value * 255f) * (1f / 255f);
        }
        return new Vector3(Channel(authored.X), Channel(authored.Y), Channel(authored.Z));
    }
}
