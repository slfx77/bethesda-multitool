using System.Numerics;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>Strict typed BS100 shader values retained only by the admitted actor route; rendering math remains K5-assumed.</summary>
internal readonly record struct SkyrimSeActorLightingParameters(
    float Glossiness, Vector3 SpecularColor, float SpecularStrength, float LightingEffect1, Vector3? HairTint);
