using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     Explicit original-TESV Facegen or FacegenRGBTint inputs after actor texture-set selection.
///     The source adapter supplies diffuse/normal maps and only the additional sampled texture lanes.
///     RGB-tint uses quantized QNAM; baked heads use their authored tint and detail maps.
/// </summary>
internal sealed record OriginalSkyrimSkinMaterial(
    string DiffuseTexturePath,
    string NormalTexturePath,
    string? SubsurfaceTexturePath,
    string? SpecularTexturePath,
    Vector3 TintColor,
    bool ModelSpaceNormals)
{
    /// <summary>Source revision for this carrier; SSE uses explicitly assumed K5/TESV shader math, not TESV identity.</summary>
    public SkyrimActorSourceProfile SourceProfile { get; init; }

    /// <summary>Whether the authored Facegen texture overlay replaces the QNAM RGB-tint operation.</summary>
    public bool IsFacegenHead { get; init; }

    /// <summary>Authored Facegen slot 3, sampled after the diffuse/tint overlay; null for RGB-tint skin.</summary>
    public string? DetailTexturePath { get; init; }

    /// <summary>Authored Facegen slot 6, supplying the overlay tint; null for RGB-tint skin.</summary>
    public string? TintTexturePath { get; init; }

    public bool SoftLightingEnabled { get; init; }
    public float SoftLightingRolloff { get; init; }
    public Vector4 Specular { get; init; }
}

/// <summary>Original BS83 inline fields; no defaults are substituted when the block is truncated.</summary>
internal readonly record struct OriginalSkyrimLightingParameters(
    float Glossiness, Vector3 SpecularColor, float SpecularStrength, float LightingEffect1);
