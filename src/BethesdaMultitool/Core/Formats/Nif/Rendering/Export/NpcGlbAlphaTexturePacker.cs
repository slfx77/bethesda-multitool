using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

/// <summary>
///     Prepares a submesh's diffuse texture and alpha settings for GLB export, picking the glTF alpha mode and
///     cutoff.
/// </summary>
internal static class NpcGlbAlphaTexturePacker
{
    internal static PreparedAlphaTexture Prepare(
        RenderableSubmesh submesh,
        DecodedTexture? diffuseTexture)
    {
        ArgumentNullException.ThrowIfNull(submesh);

        var alphaState = NifAlphaClassifier.Classify(submesh, diffuseTexture);
        var texture = diffuseTexture;
        var renderMode = alphaState.RenderMode;
        var threshold = alphaState.AlphaTestThreshold;
        var hasTextureTransform = false;

        // FO3/FNV hair-program blends that the classifier routed to coverage before they took the
        // engine's blend (FalloutHairAlphaPolicy) keep the BLEND both writers exported for
        // coverage: the route change corrects the viewer, not the exports.
        var engineBlendHair =
            FalloutHairAlphaPolicy.TakesEngineBlend(submesh.FalloutHair, alphaState.HasAlphaBlend) &&
            NifAlphaClassifier.IsHairLikeSubmesh(submesh);

        if (renderMode == NifAlphaRenderMode.Blend &&
            !engineBlendHair &&
            alphaState.HasAlphaTest &&
            diffuseTexture != null &&
            UsesStandardAlphaBlend(alphaState) &&
            !IsGlassLikeShape(submesh) &&
            HasMostlyBinaryAlpha(diffuseTexture))
        {
            renderMode = NifAlphaRenderMode.Cutout;
        }

        // Retain the existing mostly-binary hair approximation for unqualified profiles.
        // Original TESV blend-only hairlines and brows author ordinary blending; neither
        // their name nor texture histogram activates the stored alpha-test threshold.
        if (renderMode == NifAlphaRenderMode.Blend &&
            !engineBlendHair &&
            diffuseTexture != null &&
            !(submesh.ShaderMetadata?.OriginalSkyrimLighting is not null &&
              alphaState.HasAlphaBlend && !alphaState.HasAlphaTest) &&
            IsHairShape(submesh) &&
            HasMostlyBinaryAlpha(diffuseTexture))
        {
            renderMode = NifAlphaRenderMode.Cutout;
            // Default cutout threshold for hair: 128 (mid-range). The SM3002 shader uses
            // engine-specific alpha test thresholds we don't replicate exactly.
            threshold = 128;
        }

        if (renderMode == NifAlphaRenderMode.Cutout && diffuseTexture != null)
        {
            switch (alphaState.AlphaTestFunction)
            {
                case 0: // ALWAYS
                    renderMode = NifAlphaRenderMode.Opaque;
                    break;
                case 1: // LESS
                    texture = InvertAlpha(diffuseTexture);
                    threshold = (byte)Math.Clamp(255 - threshold + 1, 0, 255);
                    hasTextureTransform = true;
                    break;
                case 3: // LEQUAL
                    texture = InvertAlpha(diffuseTexture);
                    threshold = (byte)Math.Clamp(255 - threshold, 0, 255);
                    hasTextureTransform = true;
                    break;
                case 4: // GREATER: keep if α > threshold ≡ glTF "discard if α < threshold+1"
                    threshold = (byte)Math.Clamp(threshold + 1, 0, 255);
                    break;
                case 6: // GEQUAL
                    threshold = (byte)Math.Clamp(threshold - 1, 0, 255);
                    break;
                case 7: // NEVER
                    threshold = 255;
                    break;
            }
        }

        return new PreparedAlphaTexture(texture, renderMode, threshold, hasTextureTransform);
    }

    private static bool IsGlassLikeShape(RenderableSubmesh submesh)
    {
        return ContainsGlassHint(submesh.ShapeName) ||
               ContainsGlassHint(submesh.DiffuseTexturePath);

        static bool ContainsGlassHint(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value.Contains("glass", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("lens", StringComparison.OrdinalIgnoreCase);
        }
    }

    private static bool IsHairShape(RenderableSubmesh submesh)
    {
        if (submesh.TintColor.HasValue)
        {
            return true;
        }

        return ContainsHairHint(submesh.ShapeName) || ContainsHairHint(submesh.DiffuseTexturePath);

        static bool ContainsHairHint(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            return value.Contains("hair", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("brow", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("lash", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("beard", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("mustache", StringComparison.OrdinalIgnoreCase) ||
                   value.Contains("goatee", StringComparison.OrdinalIgnoreCase);
        }
    }

    private static bool UsesStandardAlphaBlend(NifAlphaRenderState alphaState)
    {
        return alphaState.SrcBlendMode == 6 &&
               alphaState.DstBlendMode == 7;
    }

    private static bool HasMostlyBinaryAlpha(DecodedTexture texture)
    {
        var pixels = texture.Pixels;
        if (pixels.Length < 4)
        {
            return false;
        }

        var total = 0;
        var transitional = 0;
        var step = Math.Max(1, pixels.Length / (4 * 4096));
        for (var index = 3; index < pixels.Length; index += 4 * step)
        {
            var alpha = pixels[index];
            total++;
            if (alpha > 16 && alpha < 239)
            {
                transitional++;
            }
        }

        return total > 0 &&
               transitional <= Math.Max(1, total / 20);
    }

    private static DecodedTexture InvertAlpha(DecodedTexture texture)
    {
        var inverted = new byte[texture.Pixels.Length];
        for (var index = 0; index < texture.Pixels.Length; index += 4)
        {
            inverted[index] = texture.Pixels[index];
            inverted[index + 1] = texture.Pixels[index + 1];
            inverted[index + 2] = texture.Pixels[index + 2];
            inverted[index + 3] = (byte)(255 - texture.Pixels[index + 3]);
        }

        return DecodedTexture.FromBaseLevel(
            inverted,
            texture.Width,
            texture.Height,
            false);
    }

    /// <summary>
    ///     A diffuse texture prepared for GLB export plus its resolved alpha mode, cutoff, and whether a UV transform
    ///     applies.
    /// </summary>
    internal readonly record struct PreparedAlphaTexture(
        DecodedTexture? Texture,
        NifAlphaRenderMode RenderMode,
        byte AlphaThreshold,
        bool HasTextureTransform);
}
