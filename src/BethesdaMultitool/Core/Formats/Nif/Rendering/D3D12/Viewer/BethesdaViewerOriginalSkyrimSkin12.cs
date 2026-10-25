using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using static BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceRendererConstants12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>Model axes, not a UV tangent frame. Inject after deformation, before pose transforms.</summary>
internal static class BethesdaViewerOriginalSkyrimSkin12
{
    /// <summary>Writes the existing native skin union without changing the draw, sampler, or vertex state.</summary>
    /// <param name="constants">The draw constants updated in place.</param>
    /// <param name="material">The admitted authored head or QNAM-tinted biped material.</param>
    /// <param name="textures">Diffuse, normal, specular, and subsurface descriptor indices.</param>
    /// <param name="detailIndex">Head detail descriptor; ignored by RGB-tint skin.</param>
    /// <param name="tintIndex">Head tint descriptor; ignored by RGB-tint skin.</param>
    internal static void ApplyMaterialConstants(ref PerDrawConstants constants, OriginalSkyrimSkinMaterial material,
        TexIndexQuad textures, uint detailIndex, uint tintIndex)
    {
        constants.TexIndices = textures;
        const uint skinFlags = (1u << 20) | (1u << 21) | (1u << 22);
        constants.TextureState.Z = ((uint)constants.TextureState.Z & ~skinFlags) | (1u << 20) |
            (material.ModelSpaceNormals ? 1u << 21 : 0u) | (material.IsFacegenHead ? 1u << 22 : 0u);
        constants.TextureState.W = -1f;
        constants.EffectTint = new Vector4(material.TintColor, 0f);
        constants.Specular = material.Specular;
        // D3D12 descriptor heap indices fit exactly in float. The last two lanes are used only
        // by this Facegen union; RGB-tint retains its existing zero lanes and fixed RGB scale.
        constants.EffectFalloff = new Vector4(material.SoftLightingRolloff,
            material.SoftLightingEnabled ? 1f : 0f,
            material.IsFacegenHead ? detailIndex : 0f,
            material.IsFacegenHead ? tintIndex : 0f);
    }

    internal static void SetModelBasis(Span<GpuMeshUploader.GpuVertex> vertices)
    {
        foreach (ref var vertex in vertices)
        {
            vertex.Tangent = Vector3.UnitX;
            vertex.Bitangent = Vector3.UnitY;
            vertex.Normal = Vector3.UnitZ;
        }
    }

    internal static Vector3 DecodeModelNormal(Vector3 sample, in GpuMeshUploader.GpuVertex posed)
    {
        var model = new Vector3(sample.X, sample.Z, sample.Y) * 2f - Vector3.One;
        return Vector3.Normalize(model.X * posed.Tangent + model.Y * posed.Bitangent + model.Z * posed.Normal);
    }

    internal static float SoftLightingFactor(float signedNdotL, float rolloff)
    {
        var a = Math.Clamp(signedNdotL, 0f, 1f);
        var u = Math.Clamp((signedNdotL + rolloff) / (1f + rolloff), 0f, 1f);
        return Math.Clamp(u * u * (3f - 2f * u) - a * a * (3f - 2f * a), 0f, 1f);
    }

    internal static Vector3 Overlay(Vector3 diffuse, Vector3 tint) =>
        (diffuse * diffuse + 2f * diffuse * tint * (Vector3.One - diffuse)) *
        new Vector3(1.01171875f, 0.99609375f, 1.01171875f);

    /// <summary>Evaluates original TESV Facegen's tint overlay followed by its authored detail factor.</summary>
    internal static Vector3 FacegenOverlay(Vector3 diffuse, Vector3 tint, Vector3 detail)
    {
        var overlay = diffuse * tint;
        overlay += overlay;
        overlay = overlay * -diffuse + overlay;
        overlay = diffuse * diffuse + overlay;
        return overlay * ((detail + new Vector3(1f / 255f, 0f, 1f / 255f)) * 3.984375f);
    }
}
