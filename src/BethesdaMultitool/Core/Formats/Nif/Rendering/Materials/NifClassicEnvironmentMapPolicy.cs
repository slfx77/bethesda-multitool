namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     Resolves the separate FO3/FNV <c>BSShaderPPLightingProperty</c> environment pass and Skyrim's, whose
///     reflection takes the light that reaches the surface. In both, slot 4 is a cubemap and slot 5 an optional
///     red-channel mask; this is not the FO4/FO76 BGSM <c>_s</c> material route.
/// </summary>
internal static class NifClassicEnvironmentMapPolicy
{
    private const uint EnvironmentMappingFlag = 1u << 7;
    private const uint EyeEnvironmentMappingFlag = 1u << 17;
    private const uint WindowEnvironmentMappingFlag = 1u << 21;

    /// <summary>The reflection in a Skyrim eye, or null. It needs <see cref="SkyrimEyes" /> in the vertices.</summary>
    /// <param name="metadata">The shader block of the surface.</param>
    internal static NifClassicEnvironmentMapMaterial? ResolveEyes(NifShaderTextureMetadata? metadata)
    {
        return metadata is { SkyrimEyes.Reflection: > 0f and var strength } &&
               !string.IsNullOrWhiteSpace(metadata.EnvironmentMapPath)
            ? new NifClassicEnvironmentMapMaterial(
                metadata.EnvironmentMapPath,
                string.IsNullOrWhiteSpace(metadata.EnvironmentMaskPath) ? null : metadata.EnvironmentMaskPath,
                strength,
                false,
                true)
            : null;
    }

    internal static NifClassicEnvironmentMapMaterial? Resolve(NifShaderTextureMetadata? metadata)
    {
        if (metadata?.SkyrimEnvironmentMapScale is { } skyrimScale)
        {
            return skyrimScale > 0f && float.IsFinite(skyrimScale) &&
                   !string.IsNullOrWhiteSpace(metadata.EnvironmentMapPath)
                ? new NifClassicEnvironmentMapMaterial(
                    metadata.EnvironmentMapPath,
                    string.IsNullOrWhiteSpace(metadata.EnvironmentMaskPath) ? null : metadata.EnvironmentMaskPath,
                    skyrimScale,
                    false,
                    true)
                : null;
        }

        if (metadata is not
            {
                PropertyType: "BSShaderPPLightingProperty" or "Lighting30ShaderProperty",
                ShaderFlags: { } flags,
                EnvMapScale: { } scale
            } ||
            (flags & EnvironmentMappingFlag) == 0 ||
            (flags & EyeEnvironmentMappingFlag) != 0 ||
            !float.IsFinite(scale) || scale <= 0f ||
            string.IsNullOrWhiteSpace(metadata.EnvironmentMapPath))
        {
            return null;
        }

        return new NifClassicEnvironmentMapMaterial(
            metadata.EnvironmentMapPath,
            string.IsNullOrWhiteSpace(metadata.EnvironmentMaskPath) ? null : metadata.EnvironmentMaskPath,
            scale,
            (flags & WindowEnvironmentMappingFlag) != 0);
    }
}

internal readonly record struct NifClassicEnvironmentMapMaterial(
    string CubeMapTexturePath,
    string? MaskTexturePath,
    float Scale,
    bool UsesWindowReflection,
    bool TakesSurfaceLight = false);
