using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;

/// <summary>
///     Derives the Starfield material-normal request at GPU upload time. Starfield NIFs put the
///     <c>.mat</c> reference in the diffuse lane and leave the ordinary normal-path lane empty, while
///     slot 1 of <c>materialsbeta.cdb</c> owns the actual normal. Keeping this policy after decoded-mesh
///     caching lets existing warm payloads gain the missing normal without invalidating that cache or
///     forcing a decoder-version cold start. A normal path equal to the material's own slot-1 request is not
///     authored: it is the normal this policy derives, so it is decided the same way.
/// </summary>
internal static class StarfieldMaterialNormalPolicy
{
    /// <summary>
    ///     Returns the authored normal unchanged, or derives a role-qualified Starfield material
    ///     request when a usable tangent basis exists. The pixel shader repeats the per-fragment
    ///     tangent guard; this one-time scan avoids paying for a normal sample on wholly tangentless
    ///     geometry.
    /// </summary>
    internal static Resolution Resolve(
        string? diffuseTexturePath,
        string? normalMapTexturePath,
        bool hasBump,
        ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices)
    {
        // SF-FAMILY-GATE: the asset routes (render model, Model Tools, the Assets preview and tile) add this .mat's own
        // slot-1 request before decode (NifBrowserService.AddStarfieldNormalMapRequests, written for the GLB preview). It
        // names the normal this policy derives on the world route, so it is decided the same way: dropped here and derived
        // below, with the same tangent guard. Any other normal path stays authored.
        if (IsOwnMaterialNormalRequest(diffuseTexturePath, normalMapTexturePath))
        {
            normalMapTexturePath = null;
            hasBump = false;
        }

        if (!string.IsNullOrEmpty(normalMapTexturePath))
        {
            return new Resolution(normalMapTexturePath, hasBump, false);
        }

        if (string.IsNullOrEmpty(diffuseTexturePath) ||
            !MaterialTexturePathResolver.IsStarfieldMaterialPath(diffuseTexturePath) ||
            !HasUsableTangentBasis(vertices))
        {
            return new Resolution(normalMapTexturePath, hasBump, false);
        }

        return new Resolution(
            MaterialTexturePathResolver.BuildStarfieldNormalMapRequest(diffuseTexturePath),
            true,
            true);
    }

    /// <summary>Identifies the selected material's derived normal request using case-insensitive path equality.</summary>
    private static bool IsOwnMaterialNormalRequest(string? diffuseTexturePath, string? normalMapTexturePath) =>
        !string.IsNullOrEmpty(normalMapTexturePath) &&
        !string.IsNullOrEmpty(diffuseTexturePath) &&
        MaterialTexturePathResolver.IsStarfieldMaterialPath(diffuseTexturePath) &&
        string.Equals(
            normalMapTexturePath,
            MaterialTexturePathResolver.BuildStarfieldNormalMapRequest(diffuseTexturePath),
            StringComparison.OrdinalIgnoreCase);

    private static bool HasUsableTangentBasis(ReadOnlySpan<GpuMeshUploader.GpuVertex> vertices)
    {
        foreach (ref readonly var vertex in vertices)
        {
            var tangentLengthSquared = vertex.Tangent.LengthSquared();
            var bitangentLengthSquared = vertex.Bitangent.LengthSquared();
            if (float.IsFinite(tangentLengthSquared) &&
                float.IsFinite(bitangentLengthSquared) &&
                tangentLengthSquared > 1e-6f &&
                bitangentLengthSquared > 1e-6f)
            {
                return true;
            }
        }

        return false;
    }

    internal readonly record struct Resolution(string? TexturePath, bool HasBump, bool IsDerived);
}
