using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>Model axes, not a UV tangent frame. Inject after deformation, before pose transforms.</summary>
internal static class BethesdaViewerOriginalSkyrimSkin12
{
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
}
