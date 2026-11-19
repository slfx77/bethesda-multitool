namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;

/// <summary>
/// Placement-dependent routing and mutable material inputs within one batch-build advance.
/// The material object supplies the remaining immutable facts; renderer and pipeline context
/// are fixed for that advance. Specular bits preserve every floating-point input exactly.
/// </summary>
internal readonly record struct ReferenceOpaqueBatchRoute(
    bool IsGrass,
    bool InstancedBlendGrass,
    bool UsesGrassDistanceEnvelope,
    bool UsesTallGrassWind,
    float GrassWaveMultiplier,
    uint ExternalEmittanceFormId,
    uint TextureFeatures,
    int SpecularExponentBits);
