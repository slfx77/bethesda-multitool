using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;

/// <summary>
///     Pure chain walk LTEX FormID → texture-set paths, used by both the 2D map
///     (<c>LandscapeTexturePalette</c>, CPU-decode path) and the 3D viewer
///     (<c>TerrainTextureResolver</c>, GPU-upload path) so the lookup semantics stay in lock-step.
///     The following forms are supported:
///     <list type="bullet">
///         <item>
///             FO3 / FNV / Skyrim: LTEX → <see cref="LandscapeTextureRecord.TextureSetFormId" /> (TNAM)
///             → the linked <see cref="TextureSetRecord" /> → <see cref="TextureSetRecord.DiffuseTexture" />.
///         </item>
///         <item>
///             Fallout 4: LTEX → TNAM → TXST → MNAM material path when no inline diffuse is present.
///             The existing material loader resolves the material's diffuse; this walk does not open it.
///         </item>
///         <item>
///             Oblivion (TES4): LTEX has no TNAM/TXST — the diffuse path is the LTEX's
///             <see cref="LandscapeTextureRecord.IconPath" /> (ICON), authored relative to
///             <c>textures\landscape\</c>.
///         </item>
///     </list>
///     Returns null when no diffuse path can be derived. Caller owns any <c>.dds → .ddx</c> retry and
///     BSA-source lookup; those live in the loader, not the path walk.
/// </summary>
internal static class LandscapeTexturePathResolver
{
    /// <summary>
    ///     Resolves an LTEX FormID to its diffuse texture path, preferring the TNAM→TXST chain and
    ///     using the linked material path only when no inline diffuse is present, then falling back to
    ///     LTEX material or Oblivion ICON paths. Returns null when no authored source can be derived.
    /// </summary>
    internal static string? ResolveDiffuse(
        uint ltexFormId,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> ltexByFormId,
        IReadOnlyDictionary<uint, TextureSetRecord> txstByFormId)
    {
        if (!ltexByFormId.TryGetValue(ltexFormId, out var ltex)) return null;

        // Keep the existing inline diffuse precedence. The original FO4 LandscapeDebrisGround
        // TXST has MNAM but no TX00; hand that authored material to the same loader used by meshes.
        if (ltex.TextureSetFormId is uint txstFormId
            && txstByFormId.TryGetValue(txstFormId, out var txst))
        {
            if (!string.IsNullOrWhiteSpace(txst.DiffuseTexture))
            {
                return txst.DiffuseTexture;
            }
            if (!string.IsNullOrWhiteSpace(txst.MaterialPath))
            {
                return txst.MaterialPath;
            }
        }

        // Starfield: no TNAM/TXST at all — BNAM names a .mat, whose diffuse lives in the compiled
        // material database (materials\materialsbeta.cdb). Returned as the material path so the
        // caller's material resolver can take it, exactly as FO4/FO76 hand off a .bgsm path. Callers
        // WITHOUT a material resolver get a path that resolves to nothing, which is the same
        // untextured outcome as before — never a wrong texture.
        if (!string.IsNullOrWhiteSpace(ltex.MaterialPath))
        {
            return ltex.MaterialPath;
        }

        // Oblivion (TES4): no TNAM/TXST — the texture is the ICON path, relative to textures\landscape\.
        // Prefix it to the textures\-relative form the loader's Normalize expects (Normalize prepends
        // textures\), unless the path is already landscape\- or textures\-rooted.
        return string.IsNullOrWhiteSpace(ltex.IconPath) ? null : PrefixLandscape(ltex.IconPath);
    }

    /// <summary>
    ///     Resolves an LTEX FormID through TNAM to the linked TXST's slot-1 normal texture. Unlike
    ///     <see cref="ResolveDiffuse" />, there is no TES4 ICON fallback: an absent link or TX01 is a
    ///     genuinely missing authored normal and callers should retain the geometric surface normal.
    /// </summary>
    internal static string? ResolveNormal(
        uint ltexFormId,
        IReadOnlyDictionary<uint, LandscapeTextureRecord> ltexByFormId,
        IReadOnlyDictionary<uint, TextureSetRecord> txstByFormId)
    {
        if (!ltexByFormId.TryGetValue(ltexFormId, out var ltex) ||
            ltex.TextureSetFormId is not uint txstFormId ||
            !txstByFormId.TryGetValue(txstFormId, out var txst) ||
            string.IsNullOrWhiteSpace(txst.NormalTexture))
        {
            return null;
        }

        return txst.NormalTexture;
    }

    private static string PrefixLandscape(string iconPath)
    {
        var path = iconPath.Replace('/', '\\').Trim().TrimStart('\\');
        return path.StartsWith("landscape\\", StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith("textures\\", StringComparison.OrdinalIgnoreCase)
            ? path
            : "landscape\\" + path;
    }
}
