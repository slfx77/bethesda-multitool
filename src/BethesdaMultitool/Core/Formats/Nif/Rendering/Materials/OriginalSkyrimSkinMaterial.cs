using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     Explicit original-TESV FacegenRGBTint skin inputs after actor texture-set selection.
///     The source adapter admits the engine profile and supplies TX00, TX01, TX03 and TX07
///     in that order. Tint is the quantized QNAM RGB divided by 255, not a generic mesh tint.
/// </summary>
internal sealed record OriginalSkyrimSkinMaterial(
    string DiffuseTexturePath,
    string NormalTexturePath,
    string SubsurfaceTexturePath,
    string SpecularTexturePath,
    Vector3 TintColor,
    bool ModelSpaceNormals)
{
    public bool SoftLightingEnabled { get; init; }
    public float SoftLightingRolloff { get; init; }
    public Vector4 Specular { get; init; }
}

/// <summary>Original BS83 inline fields; no defaults are substituted when the block is truncated.</summary>
internal readonly record struct OriginalSkyrimLightingParameters(
    float Glossiness, Vector3 SpecularColor, float SpecularStrength, float LightingEffect1);
