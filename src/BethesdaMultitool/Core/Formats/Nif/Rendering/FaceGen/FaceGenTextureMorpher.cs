using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Analysis.Geometry;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Orchestration;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;

/// <summary>
///     Applies EGT FaceGen texture morph deltas to a base head DDS texture.
///     Uses FGTS (symmetric) coefficients to blend per-texel int8 RGB deltas
///     onto the decoded RGBA texture pixels.
///     EGT is typically 256x256; base textures may be larger (e.g., 1024x1024).
///     Morphs are accumulated at native EGT resolution, then bilinear-upscaled once.
/// </summary>
internal static class FaceGenTextureMorpher
{
    private const float EngineCompressedDeltaMin = -255f;
    private const float EngineCompressedDeltaMax = 255f;
    private const float EngineCompressedDeltaScale = 0.5f;
    private const TextureAccumulationMode DefaultAccumulationMode = TextureAccumulationMode.EngineTruncated256;

    private const DeltaTextureEncodingMode DefaultDeltaEncodingMode =
        DeltaTextureEncodingMode.EngineCompressed255HalfTruncate;

    /// <summary>
    ///     When set, exports debug PNG files of the accumulated EGT deltas
    ///     at native EGT resolution and at upscaled base texture resolution.
    ///     Files: {Dir}/{NpcLabel}_egt_native_{W}x{H}.png,
    ///     {Dir}/{NpcLabel}_egt_upscaled_{W}x{H}.png
    /// </summary>
    internal static string? DebugExportDir { get; set; }

    /// <summary>Label used in debug filenames (e.g., NPC EditorID). Set before calling Apply.</summary>
    internal static string? DebugLabel { get; set; }

    /// <summary>
    ///     Applies EGT texture morphs to a base texture and returns a new morphed texture.
    ///     The base texture is NOT modified — a clone is returned.
    ///     Morphs are accumulated at native EGT resolution (256x256), then bilinear-upscaled
    ///     once to match the base texture resolution. This is ~5x faster than the previous
    ///     approach of bilinear-sampling at full texture resolution for each morph.
    ///     The recipe sets how many leading morphs contribute and how the delta is encoded; callers pass
    ///     <see cref="FaceGenEngineTextureRecipe.For" /> of the actor's game.
    /// </summary>
    /// <param name="baseTexture">The decoded base diffuse; it is not modified.</param>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The merged FGTS coefficients, one per symmetric morph.</param>
    /// <param name="recipe">The game's morph limit and delta encoding.</param>
    /// <returns>The composited texture, or null when the EGT or the base texture is empty.</returns>
    public static DecodedTexture? Apply(
        DecodedTexture baseTexture,
        EgtDocument egt,
        float[] textureCoeffs,
        FaceGenEngineTextureRecipe recipe)
    {
        return Apply(baseTexture, egt, textureCoeffs, DefaultAccumulationMode, recipe);
    }

    /// <summary>
    ///     As <see cref="Apply(DecodedTexture, EgtDocument, float[], FaceGenEngineTextureRecipe)" />, with an
    ///     explicit accumulation mode for comparisons against the engine's quantization paths.
    /// </summary>
    /// <param name="baseTexture">The decoded base diffuse; it is not modified.</param>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The merged FGTS coefficients, one per symmetric morph.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <param name="recipe">The game's morph limit and delta encoding.</param>
    /// <returns>The composited texture, or null when the EGT or the base texture is empty.</returns>
    internal static DecodedTexture? Apply(
        DecodedTexture baseTexture,
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode,
        FaceGenEngineTextureRecipe recipe)
    {
        ValidateRecipe(recipe);
        if (DebugExportDir != null)
        {
            ExportDebugCoefficients(textureCoeffs);
        }

        var encodedDeltaTexture = BuildNativeDeltaTexture(
            egt,
            textureCoeffs,
            accumulationMode,
            recipe.Encoding,
            recipe.MorphLimit);
        if (encodedDeltaTexture == null)
        {
            return null;
        }

        return ApplyEncodedDeltaTexture(baseTexture, encodedDeltaTexture);
    }

    /// <summary>
    ///     Builds a neutral-gray RGBA texture representing the EGT deltas at native resolution, with the
    ///     recipe's morph limit and encoding. RGB is 128-centered, alpha is opaque.
    /// </summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The merged FGTS coefficients, one per symmetric morph.</param>
    /// <param name="recipe">The game's morph limit and delta encoding.</param>
    /// <returns>The encoded delta texture, or null when the EGT is empty.</returns>
    internal static DecodedTexture? BuildNativeDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        FaceGenEngineTextureRecipe recipe)
    {
        ValidateRecipe(recipe);
        return BuildNativeDeltaTexture(
            egt,
            textureCoeffs,
            DefaultAccumulationMode,
            recipe.Encoding,
            recipe.MorphLimit);
    }

    /// <summary>
    ///     Builds the native delta texture from every morph with the truncating encoding, the analysis default
    ///     the EGT tools compare against.
    /// </summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The FGTS coefficients, one per symmetric morph.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <returns>The encoded delta texture, or null when the EGT is empty.</returns>
    internal static DecodedTexture? BuildNativeDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode)
    {
        return BuildNativeDeltaTexture(
            egt,
            textureCoeffs,
            accumulationMode,
            DefaultDeltaEncodingMode,
            FaceGenEngineTextureRecipe.AllMorphs);
    }

    /// <summary>Builds the native delta texture from every morph with an explicit encoding.</summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The FGTS coefficients, one per symmetric morph.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <param name="encodingMode">How the signed delta is encoded into bytes.</param>
    /// <returns>The encoded delta texture, or null when the EGT is empty.</returns>
    internal static DecodedTexture? BuildNativeDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode,
        DeltaTextureEncodingMode encodingMode)
    {
        return BuildNativeDeltaTexture(
            egt,
            textureCoeffs,
            accumulationMode,
            encodingMode,
            FaceGenEngineTextureRecipe.AllMorphs);
    }

    /// <summary>Builds the native delta texture from the first <paramref name="morphLimit" /> morphs.</summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The FGTS coefficients, one per symmetric morph.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <param name="encodingMode">How the signed delta is encoded into bytes.</param>
    /// <param name="morphLimit">How many leading symmetric morphs contribute.</param>
    /// <returns>The encoded delta texture, or null when the EGT is empty.</returns>
    internal static DecodedTexture? BuildNativeDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode,
        DeltaTextureEncodingMode encodingMode,
        int morphLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(morphLimit);
        var egtW = egt.Cols;
        var egtH = egt.Rows;
        if (egtW <= 0 || egtH <= 0)
        {
            return null;
        }

        var (nativeR, nativeG, nativeB) = AccumulateNativeDeltas(egt, textureCoeffs, accumulationMode, morphLimit);
        if (DebugExportDir != null)
        {
            ExportDebugNative(nativeR, nativeG, nativeB, egtW, egtH, encodingMode);
        }

        return DecodedTexture.FromBaseLevel(
            EncodeNativeDeltaPixels(nativeR, nativeG, nativeB, egtW, egtH, encodingMode),
            egtW,
            egtH);
    }

    /// <summary>Accumulates the recipe's leading morphs into unencoded native-resolution delta buffers.</summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The merged FGTS coefficients, one per symmetric morph.</param>
    /// <param name="recipe">The game's morph limit; its encoding does not apply to raw buffers.</param>
    /// <returns>The R, G and B delta buffers, or null when the EGT is empty.</returns>
    internal static (float[] R, float[] G, float[] B)? BuildNativeDeltaBuffers(
        EgtDocument egt,
        float[] textureCoeffs,
        FaceGenEngineTextureRecipe recipe)
    {
        ValidateRecipe(recipe);
        return BuildNativeDeltaBuffers(
            egt,
            textureCoeffs,
            DefaultAccumulationMode,
            recipe.MorphLimit);
    }

    /// <summary>Accumulates every morph into unencoded float delta buffers, the EGT tools' analysis default.</summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The FGTS coefficients, one per symmetric morph.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <returns>The R, G and B delta buffers, or null when the EGT is empty.</returns>
    internal static (float[] R, float[] G, float[] B)? BuildNativeDeltaBuffers(
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode)
    {
        return BuildNativeDeltaBuffers(
            egt,
            textureCoeffs,
            accumulationMode,
            FaceGenEngineTextureRecipe.AllMorphs);
    }

    /// <summary>Accumulates the first <paramref name="morphLimit" /> morphs into unencoded delta buffers.</summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The FGTS coefficients, one per symmetric morph.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <param name="morphLimit">How many leading symmetric morphs contribute.</param>
    /// <returns>The R, G and B delta buffers, or null when the EGT is empty.</returns>
    internal static (float[] R, float[] G, float[] B)? BuildNativeDeltaBuffers(
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode,
        int morphLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(morphLimit);
        var egtW = egt.Cols;
        var egtH = egt.Rows;
        if (egtW <= 0 || egtH <= 0)
        {
            return null;
        }

        return AccumulateNativeDeltas(egt, textureCoeffs, accumulationMode, morphLimit);
    }

    /// <summary>
    ///     Builds a neutral-gray RGBA texture representing the EGT deltas upscaled to an output size.
    ///     RGB is 128-centered, alpha is opaque.
    /// </summary>
    internal static DecodedTexture? BuildUpscaledDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        int outputWidth,
        int outputHeight)
    {
        return BuildUpscaledDeltaTexture(
            egt,
            textureCoeffs,
            outputWidth,
            outputHeight,
            DefaultAccumulationMode,
            DefaultDeltaEncodingMode,
            FaceGenEngineTextureRecipe.AllMorphs);
    }

    /// <summary>Builds the upscaled delta texture with the recipe's morph limit and encoding.</summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The merged FGTS coefficients, one per symmetric morph.</param>
    /// <param name="outputWidth">The output width in texels.</param>
    /// <param name="outputHeight">The output height in texels.</param>
    /// <param name="recipe">The game's morph limit and delta encoding.</param>
    /// <returns>The encoded delta texture, or null when the EGT or the output size is empty.</returns>
    internal static DecodedTexture? BuildUpscaledDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        int outputWidth,
        int outputHeight,
        FaceGenEngineTextureRecipe recipe)
    {
        ValidateRecipe(recipe);
        return BuildUpscaledDeltaTexture(
            egt,
            textureCoeffs,
            outputWidth,
            outputHeight,
            DefaultAccumulationMode,
            recipe.Encoding,
            recipe.MorphLimit);
    }

    internal static DecodedTexture? BuildUpscaledDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        int outputWidth,
        int outputHeight,
        TextureAccumulationMode accumulationMode)
    {
        return BuildUpscaledDeltaTexture(
            egt,
            textureCoeffs,
            outputWidth,
            outputHeight,
            accumulationMode,
            DefaultDeltaEncodingMode,
            FaceGenEngineTextureRecipe.AllMorphs);
    }

    internal static DecodedTexture? BuildUpscaledDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        int outputWidth,
        int outputHeight,
        TextureAccumulationMode accumulationMode,
        DeltaTextureEncodingMode encodingMode)
    {
        return BuildUpscaledDeltaTexture(
            egt,
            textureCoeffs,
            outputWidth,
            outputHeight,
            accumulationMode,
            encodingMode,
            FaceGenEngineTextureRecipe.AllMorphs);
    }

    /// <summary>Builds the upscaled delta texture from the first <paramref name="morphLimit" /> morphs.</summary>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The FGTS coefficients, one per symmetric morph.</param>
    /// <param name="outputWidth">The output width in texels.</param>
    /// <param name="outputHeight">The output height in texels.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <param name="encodingMode">How the signed delta is encoded into bytes.</param>
    /// <param name="morphLimit">How many leading symmetric morphs contribute.</param>
    /// <returns>The encoded delta texture, or null when the EGT or the output size is empty.</returns>
    internal static DecodedTexture? BuildUpscaledDeltaTexture(
        EgtDocument egt,
        float[] textureCoeffs,
        int outputWidth,
        int outputHeight,
        TextureAccumulationMode accumulationMode,
        DeltaTextureEncodingMode encodingMode,
        int morphLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(morphLimit);
        var egtW = egt.Cols;
        var egtH = egt.Rows;
        if (egtW <= 0 || egtH <= 0 || outputWidth <= 0 || outputHeight <= 0)
        {
            return null;
        }

        var (nativeR, nativeG, nativeB) = AccumulateNativeDeltas(egt, textureCoeffs, accumulationMode, morphLimit);
        if (DebugExportDir != null)
        {
            ExportDebugNative(nativeR, nativeG, nativeB, egtW, egtH, encodingMode);
        }

        var (deltaR, deltaG, deltaB) = UpscaleNativeDeltas(
            nativeR,
            nativeG,
            nativeB,
            egtW,
            egtH,
            outputWidth,
            outputHeight);
        if (DebugExportDir != null)
        {
            ExportDebugUpscaled(deltaR, deltaG, deltaB, outputWidth, outputHeight, encodingMode);
        }

        return DecodedTexture.FromBaseLevel(
            EncodeUpscaledDeltaPixels(deltaR, deltaG, deltaB, outputWidth, outputHeight, encodingMode),
            outputWidth,
            outputHeight);
    }

    /// <summary>
    ///     Applies EGT texture morphs and returns a texture at the EGT's native resolution.
    ///     The base texture is bilinear-resampled to EGT dimensions first, then the native
    ///     morph deltas are applied without an upscaling step.
    /// </summary>
    /// <param name="baseTexture">The decoded base diffuse; it is not modified.</param>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The merged FGTS coefficients, one per symmetric morph.</param>
    /// <param name="recipe">The game's morph limit; this diagnostic adds the raw deltas without encoding them.</param>
    /// <returns>The composited texture at EGT resolution, or null when either input is empty.</returns>
    internal static DecodedTexture? ApplyNativeResolution(
        DecodedTexture baseTexture,
        EgtDocument egt,
        float[] textureCoeffs,
        FaceGenEngineTextureRecipe recipe)
    {
        ValidateRecipe(recipe);
        return ApplyNativeResolution(baseTexture, egt, textureCoeffs, DefaultAccumulationMode, recipe.MorphLimit);
    }

    /// <summary>As the recipe overload, with an explicit accumulation mode and morph limit.</summary>
    /// <param name="baseTexture">The decoded base diffuse; it is not modified.</param>
    /// <param name="egt">The EGT whose symmetric morphs are blended.</param>
    /// <param name="textureCoeffs">The FGTS coefficients, one per symmetric morph.</param>
    /// <param name="accumulationMode">How the per-morph deltas are accumulated.</param>
    /// <param name="morphLimit">How many leading symmetric morphs contribute.</param>
    /// <returns>The composited texture at EGT resolution, or null when either input is empty.</returns>
    internal static DecodedTexture? ApplyNativeResolution(
        DecodedTexture baseTexture,
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode,
        int morphLimit)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(morphLimit);
        var texW = baseTexture.Width;
        var texH = baseTexture.Height;
        var egtW = egt.Cols;
        var egtH = egt.Rows;

        if (texW <= 0 || texH <= 0 || egtW <= 0 || egtH <= 0)
        {
            return null;
        }

        var (nativeR, nativeG, nativeB) = AccumulateNativeDeltas(egt, textureCoeffs, accumulationMode, morphLimit);

        if (DebugExportDir != null)
        {
            ExportDebugNative(nativeR, nativeG, nativeB, egtW, egtH, DefaultDeltaEncodingMode);
        }

        var pixels = new byte[egtW * egtH * 4];
        ParallelWork.For("facegen-rows", 0, egtH, ConcurrencyPolicy.FullCores, y =>
        {
            var srcFy = (y + 0.5f) * texH / egtH - 0.5f;

            for (var x = 0; x < egtW; x++)
            {
                var srcFx = (x + 0.5f) * texW / egtW - 0.5f;
                var nativeIndex = y * egtW + x;
                var pixelIndex = (y * egtW + x) * 4;
                var (r, g, b, a) = BilinearSampleTexture(baseTexture.Pixels, srcFx, srcFy, texW, texH);

                pixels[pixelIndex] = ClampByte(r + nativeR[nativeIndex]);
                pixels[pixelIndex + 1] = ClampByte(g + nativeG[nativeIndex]);
                pixels[pixelIndex + 2] = ClampByte(b + nativeB[nativeIndex]);
                pixels[pixelIndex + 3] = a;
            }
        });

        return DecodedTexture.FromBaseLevel(pixels, egtW, egtH);
    }

    /// <summary>
    ///     Applies a precomputed 128-centered RGB delta texture to a base texture.
    ///     This is used for shipped facemod textures, which store the standalone
    ///     EGT delta rather than the already-applied diffuse.
    /// </summary>
    internal static DecodedTexture? ApplyEncodedDeltaTexture(
        DecodedTexture baseTexture,
        DecodedTexture deltaTexture)
    {
        var texW = baseTexture.Width;
        var texH = baseTexture.Height;
        var deltaW = deltaTexture.Width;
        var deltaH = deltaTexture.Height;

        if (texW <= 0 || texH <= 0 || deltaW <= 0 || deltaH <= 0)
        {
            return null;
        }

        var pixels = (byte[])baseTexture.Pixels.Clone();
        ParallelWork.For("facegen-rows", 0, texH, ConcurrencyPolicy.FullCores, y =>
        {
            var srcFy = (y + 0.5f) * deltaH / texH - 0.5f;

            for (var x = 0; x < texW; x++)
            {
                var srcFx = (x + 0.5f) * deltaW / texW - 0.5f;
                var pixelIndex = (y * texW + x) * 4;
                var (deltaR, deltaG, deltaB) = BilinearSampleEncodedDeltaTexture(
                    deltaTexture.Pixels,
                    srcFx,
                    srcFy,
                    deltaW,
                    deltaH);

                pixels[pixelIndex] = ClampByte(pixels[pixelIndex] + deltaR);
                pixels[pixelIndex + 1] = ClampByte(pixels[pixelIndex + 1] + deltaG);
                pixels[pixelIndex + 2] = ClampByte(pixels[pixelIndex + 2] + deltaB);
            }
        });

        if (DebugExportDir != null)
        {
            var label = DebugLabel ?? "unknown";
            Directory.CreateDirectory(DebugExportDir);
            PngWriter.SaveRgba(pixels, texW, texH,
                Path.Combine(DebugExportDir, $"{label}_egt_composite_{texW}x{texH}.png"));
        }

        return DecodedTexture.FromBaseLevel(pixels, texW, texH);
    }

    /// <summary>
    ///     Dumps every FaceGen coefficient array on the appearance (merged + raw
    ///     NPC/race) to {DebugExportDir}/{label}_facegen_coeffs.txt. No-op unless
    ///     <see cref="DebugExportDir" /> is set (--export-egt).
    /// </summary>
    internal static void ExportDebugAppearanceCoefficients(NpcAppearance npc)
    {
        if (DebugExportDir == null)
        {
            return;
        }

        Directory.CreateDirectory(DebugExportDir);
        var label = DebugLabel ?? "unknown";
        var lines = new List<string>();
        foreach (var (name, arr) in new[]
                 {
                     ("FGGS(merged)", npc.FaceGenSymmetricCoeffs),
                     ("FGGA(merged)", npc.FaceGenAsymmetricCoeffs),
                     ("FGTS(merged)", npc.FaceGenTextureCoeffs),
                     ("FGTS(npc)", npc.NpcFaceGenTextureCoeffs),
                     ("FGTS(race)", npc.RaceFaceGenTextureCoeffs)
                 })
        {
            if (arr == null)
            {
                lines.Add($"{name}: (null)");
                continue;
            }

            var rms = Math.Sqrt(arr.Sum(v => (double)v * v) / Math.Max(1, arr.Length));
            lines.Add($"{name}: count={arr.Length} rms={rms:F6}");
            for (var row = 0; row < arr.Length; row += 10)
            {
                var end = Math.Min(row + 10, arr.Length);
                lines.Add("  " + string.Join(" ",
                    Enumerable.Range(row, end - row).Select(i => arr[i].ToString("F6"))));
            }
        }

        File.WriteAllLines(
            Path.Combine(DebugExportDir, $"{label}_facegen_coeffs.txt"),
            lines);
    }

    private static void ExportDebugCoefficients(float[] textureCoeffs)
    {
        var label = DebugLabel ?? "unknown";
        Directory.CreateDirectory(DebugExportDir!);
        var rms = Math.Sqrt(textureCoeffs.Sum(v => (double)v * v) / Math.Max(1, textureCoeffs.Length));
        var lines = new List<string>
        {
            $"count: {textureCoeffs.Length}",
            $"rms: {rms:F6}",
            "values:"
        };
        for (var row = 0; row < textureCoeffs.Length; row += 10)
        {
            var end = Math.Min(row + 10, textureCoeffs.Length);
            lines.Add("  " + string.Join(" ",
                Enumerable.Range(row, end - row).Select(i => textureCoeffs[i].ToString("F6"))));
        }

        File.WriteAllLines(
            Path.Combine(DebugExportDir!, $"{label}_egt_coeffs.txt"),
            lines);
    }

    private static void ExportDebugNative(
        float[] nativeR, float[] nativeG, float[] nativeB,
        int egtW, int egtH,
        DeltaTextureEncodingMode encodingMode)
    {
        var label = DebugLabel ?? "unknown";
        Directory.CreateDirectory(DebugExportDir!);
        var nativePx = EncodeNativeDeltaPixels(
            nativeR,
            nativeG,
            nativeB,
            egtW,
            egtH,
            encodingMode);

        PngWriter.SaveRgba(nativePx, egtW, egtH,
            Path.Combine(DebugExportDir!, $"{label}_egt_native_{egtW}x{egtH}.png"));
    }

    private static void ExportDebugUpscaled(
        float[] deltaR, float[] deltaG, float[] deltaB,
        int texW, int texH,
        DeltaTextureEncodingMode encodingMode)
    {
        var label = DebugLabel ?? "unknown";
        Directory.CreateDirectory(DebugExportDir!);
        var upscaledPx = EncodeUpscaledDeltaPixels(
            deltaR,
            deltaG,
            deltaB,
            texW,
            texH,
            encodingMode);

        PngWriter.SaveRgba(upscaledPx, texW, texH,
            Path.Combine(DebugExportDir!, $"{label}_egt_upscaled_{texW}x{texH}.png"));
    }

    /// <summary>
    ///     A recipe always names at least one morph; a zero limit means a default-constructed recipe, whose
    ///     encoding would silently fall back to the first enum value.
    /// </summary>
    private static void ValidateRecipe(FaceGenEngineTextureRecipe recipe)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(recipe.MorphLimit, 1, nameof(recipe));
    }

    /// <summary>
    ///     The number of morphs every accumulation loop blends: the engine caps its loop at the setting before
    ///     reading coefficients (facegen_esm_to_texture_pipeline_decompiled_pdb_xenon.txt:678-739).
    /// </summary>
    private static int CountMorphs(EgtDocument egt, float[] textureCoeffs, int morphLimit)
    {
        return Math.Min(morphLimit, Math.Min(textureCoeffs.Length, egt.SymmetricMorphs.Length));
    }

    private static (float[] R, float[] G, float[] B) AccumulateNativeDeltas(
        EgtDocument egt,
        float[] textureCoeffs,
        TextureAccumulationMode accumulationMode,
        int morphLimit)
    {
        return accumulationMode switch
        {
            TextureAccumulationMode.CurrentFloat => AccumulateNativeDeltasFloat(egt, textureCoeffs, morphLimit),
            TextureAccumulationMode.EngineQuantized256 => AccumulateNativeDeltasQuantized256(egt, textureCoeffs,
                morphLimit),
            TextureAccumulationMode.EngineTruncated256 => AccumulateNativeDeltasQuantized256(egt, textureCoeffs,
                morphLimit),
            TextureAccumulationMode.EngineQuantized256Double => AccumulateNativeDeltasQuantized256Double(egt,
                textureCoeffs, morphLimit),
            TextureAccumulationMode.EngineQuantizedCombined256 => AccumulateNativeDeltasQuantizedCombined(egt,
                textureCoeffs, 256, morphLimit),
            TextureAccumulationMode.EngineQuantizedCombined65536 => AccumulateNativeDeltasQuantizedCombined(egt,
                textureCoeffs, 65536, morphLimit),
            _ => throw new ArgumentOutOfRangeException(nameof(accumulationMode), accumulationMode, null)
        };
    }

    private static (float[] R, float[] G, float[] B) AccumulateNativeDeltasFloat(
        EgtDocument egt,
        float[] textureCoeffs,
        int morphLimit)
    {
        // Accumulate morph deltas at NATIVE EGT resolution (256x256) — no bilinear needed.
        // This is O(M × egtW × egtH) instead of O(M × texW × texH), a ~16x reduction per morph.
        var nativeSize = egt.Cols * egt.Rows;
        var nativeR = new float[nativeSize];
        var nativeG = new float[nativeSize];
        var nativeB = new float[nativeSize];

        var count = CountMorphs(egt, textureCoeffs, morphLimit);
        for (var m = 0; m < count; m++)
        {
            var coeff = textureCoeffs[m];
            if (MathF.Abs(coeff) < 1e-7f)
                continue;

            var morph = egt.SymmetricMorphs[m];
            var scale = morph.Scale * coeff;

            for (var i = 0; i < nativeSize; i++)
            {
                nativeR[i] += morph.DeltaR[i] * scale;
                nativeG[i] += morph.DeltaG[i] * scale;
                nativeB[i] += morph.DeltaB[i] * scale;
            }
        }

        return (nativeR, nativeG, nativeB);
    }

    private static (float[] R, float[] G, float[] B) AccumulateNativeDeltasQuantized256(
        EgtDocument egt,
        float[] textureCoeffs,
        int morphLimit)
    {
        var nativeSize = egt.Cols * egt.Rows;
        var accumR = new int[nativeSize];
        var accumG = new int[nativeSize];
        var accumB = new int[nativeSize];

        var count = CountMorphs(egt, textureCoeffs, morphLimit);
        for (var morphIndex = 0; morphIndex < count; morphIndex++)
        {
            var coeff256 = (int)(textureCoeffs[morphIndex] * 256f);
            if (coeff256 == 0)
            {
                continue;
            }

            var morph = egt.SymmetricMorphs[morphIndex];
            var scale256 = (int)(morph.Scale * 256f);
            if (scale256 == 0)
            {
                continue;
            }

            for (var pixelIndex = 0; pixelIndex < nativeSize; pixelIndex++)
            {
                accumR[pixelIndex] += morph.DeltaR[pixelIndex] * coeff256 * scale256;
                accumG[pixelIndex] += morph.DeltaG[pixelIndex] * coeff256 * scale256;
                accumB[pixelIndex] += morph.DeltaB[pixelIndex] * coeff256 * scale256;
            }
        }

        const float normalization = 1f / 65536f;
        var nativeR = new float[nativeSize];
        var nativeG = new float[nativeSize];
        var nativeB = new float[nativeSize];
        for (var pixelIndex = 0; pixelIndex < nativeSize; pixelIndex++)
        {
            nativeR[pixelIndex] = accumR[pixelIndex] * normalization;
            nativeG[pixelIndex] = accumG[pixelIndex] * normalization;
            nativeB[pixelIndex] = accumB[pixelIndex] * normalization;
        }

        return (nativeR, nativeG, nativeB);
    }

    private static (float[] R, float[] G, float[] B) AccumulateNativeDeltasQuantized256Double(
        EgtDocument egt,
        float[] textureCoeffs,
        int morphLimit)
    {
        var nativeSize = egt.Cols * egt.Rows;
        var accumR = new int[nativeSize];
        var accumG = new int[nativeSize];
        var accumB = new int[nativeSize];

        var count = CountMorphs(egt, textureCoeffs, morphLimit);
        for (var morphIndex = 0; morphIndex < count; morphIndex++)
        {
            var coeff256 = (int)(textureCoeffs[morphIndex] * 256.0);
            if (coeff256 == 0)
            {
                continue;
            }

            var morph = egt.SymmetricMorphs[morphIndex];
            var scale256 = (int)(morph.Scale * 256.0);
            if (scale256 == 0)
            {
                continue;
            }

            for (var pixelIndex = 0; pixelIndex < nativeSize; pixelIndex++)
            {
                accumR[pixelIndex] += morph.DeltaR[pixelIndex] * coeff256 * scale256;
                accumG[pixelIndex] += morph.DeltaG[pixelIndex] * coeff256 * scale256;
                accumB[pixelIndex] += morph.DeltaB[pixelIndex] * coeff256 * scale256;
            }
        }

        const float normalization = 1f / 65536f;
        var nativeR = new float[nativeSize];
        var nativeG = new float[nativeSize];
        var nativeB = new float[nativeSize];
        for (var pixelIndex = 0; pixelIndex < nativeSize; pixelIndex++)
        {
            nativeR[pixelIndex] = accumR[pixelIndex] * normalization;
            nativeG[pixelIndex] = accumG[pixelIndex] * normalization;
            nativeB[pixelIndex] = accumB[pixelIndex] * normalization;
        }

        return (nativeR, nativeG, nativeB);
    }

    private static (float[] R, float[] G, float[] B) AccumulateNativeDeltasQuantizedCombined(
        EgtDocument egt,
        float[] textureCoeffs,
        int quantizationFactor,
        int morphLimit)
    {
        var nativeSize = egt.Cols * egt.Rows;
        var accumR = new long[nativeSize];
        var accumG = new long[nativeSize];
        var accumB = new long[nativeSize];

        var count = CountMorphs(egt, textureCoeffs, morphLimit);
        for (var morphIndex = 0; morphIndex < count; morphIndex++)
        {
            var morph = egt.SymmetricMorphs[morphIndex];
            var combinedWeight = (int)(textureCoeffs[morphIndex] * morph.Scale * quantizationFactor);
            if (combinedWeight == 0)
            {
                continue;
            }

            for (var pixelIndex = 0; pixelIndex < nativeSize; pixelIndex++)
            {
                accumR[pixelIndex] += morph.DeltaR[pixelIndex] * (long)combinedWeight;
                accumG[pixelIndex] += morph.DeltaG[pixelIndex] * (long)combinedWeight;
                accumB[pixelIndex] += morph.DeltaB[pixelIndex] * (long)combinedWeight;
            }
        }

        var normalization = 1f / quantizationFactor;
        var nativeR = new float[nativeSize];
        var nativeG = new float[nativeSize];
        var nativeB = new float[nativeSize];
        for (var pixelIndex = 0; pixelIndex < nativeSize; pixelIndex++)
        {
            nativeR[pixelIndex] = accumR[pixelIndex] * normalization;
            nativeG[pixelIndex] = accumG[pixelIndex] * normalization;
            nativeB[pixelIndex] = accumB[pixelIndex] * normalization;
        }

        return (nativeR, nativeG, nativeB);
    }

    private static byte[] EncodeNativeDeltaPixels(
        float[] nativeR,
        float[] nativeG,
        float[] nativeB,
        int egtW,
        int egtH,
        DeltaTextureEncodingMode encodingMode)
    {
        var nativePx = new byte[egtW * egtH * 4];
        for (var i = 0; i < egtW * egtH; i++)
        {
            var pi = i * 4;
            nativePx[pi] = EncodeDeltaChannel(nativeR[i], encodingMode);
            nativePx[pi + 1] = EncodeDeltaChannel(nativeG[i], encodingMode);
            nativePx[pi + 2] = EncodeDeltaChannel(nativeB[i], encodingMode);
            nativePx[pi + 3] = 255;
        }

        return nativePx;
    }

    private static byte[] EncodeUpscaledDeltaPixels(
        float[] deltaR,
        float[] deltaG,
        float[] deltaB,
        int texW,
        int texH,
        DeltaTextureEncodingMode encodingMode)
    {
        var upscaledPx = new byte[texW * texH * 4];
        for (var i = 0; i < texW * texH; i++)
        {
            var pi = i * 4;
            upscaledPx[pi] = EncodeDeltaChannel(deltaR[i], encodingMode);
            upscaledPx[pi + 1] = EncodeDeltaChannel(deltaG[i], encodingMode);
            upscaledPx[pi + 2] = EncodeDeltaChannel(deltaB[i], encodingMode);
            upscaledPx[pi + 3] = 255;
        }

        return upscaledPx;
    }

    private static byte EncodeDeltaChannel(
        float delta,
        DeltaTextureEncodingMode encodingMode)
    {
        return encodingMode switch
        {
            DeltaTextureEncodingMode.Centered128 => ClampByte(128 + delta),
            DeltaTextureEncodingMode.EngineCompressed255Half => EncodeEngineCompressedChannel(delta),
            DeltaTextureEncodingMode.EngineCompressed255HalfTruncate => EncodeEngineCompressedChannelTruncate(delta),
            _ => throw new ArgumentOutOfRangeException(nameof(encodingMode), encodingMode, null)
        };
    }

    private static byte EncodeEngineCompressedChannel(float delta)
    {
        var clamped = Math.Clamp(delta, EngineCompressedDeltaMin, EngineCompressedDeltaMax);
        var integral = MathF.Floor(clamped);
        var encoded = (integral - EngineCompressedDeltaMin) * EngineCompressedDeltaScale;
        if (encoded <= 0f) return 0;
        if (encoded >= 255f) return 255;
        return (byte)encoded;
    }

    private static byte EncodeEngineCompressedChannelTruncate(float delta)
    {
        var clamped = Math.Clamp(delta, EngineCompressedDeltaMin, EngineCompressedDeltaMax);
        var integral = MathF.Truncate(clamped);
        var encoded = (integral - EngineCompressedDeltaMin) * EngineCompressedDeltaScale;
        if (encoded <= 0f) return 0;
        if (encoded >= 255f) return 255;
        return (byte)encoded;
    }

    private static (float[] R, float[] G, float[] B) UpscaleNativeDeltas(
        float[] nativeR,
        float[] nativeG,
        float[] nativeB,
        int egtW,
        int egtH,
        int outputWidth,
        int outputHeight)
    {
        // Single bilinear upscale from native EGT resolution to the output resolution.
        // Rows are independent → parallelized across available cores.
        var deltaR = new float[outputWidth * outputHeight];
        var deltaG = new float[outputWidth * outputHeight];
        var deltaB = new float[outputWidth * outputHeight];

        ParallelWork.For("facegen-rows", 0, outputHeight, ConcurrencyPolicy.FullCores, y =>
        {
            // The parser already materializes EGT rows in top-to-bottom image order.
            var egtFy = (y + 0.5f) * egtH / outputHeight - 0.5f;

            for (var x = 0; x < outputWidth; x++)
            {
                var egtFx = (x + 0.5f) * egtW / outputWidth - 0.5f;
                var ti = y * outputWidth + x;

                var (dr, dg, db) = BilinearSampleBuffers(
                    nativeR, nativeG, nativeB, egtFx, egtFy, egtW, egtH);
                deltaR[ti] = dr;
                deltaG[ti] = dg;
                deltaB[ti] = db;
            }
        });

        return (deltaR, deltaG, deltaB);
    }

    /// <summary>
    ///     Bilinear-samples from pre-accumulated float delta buffers (R, G, B).
    /// </summary>
    private static (float R, float G, float B) BilinearSampleBuffers(
        float[] bufR, float[] bufG, float[] bufB,
        float fx, float fy, int w, int h)
    {
        fx = Math.Clamp(fx, 0, w - 1);
        fy = Math.Clamp(fy, 0, h - 1);

        var x0 = (int)fx;
        var y0 = (int)fy;
        var x1 = Math.Min(x0 + 1, w - 1);
        var y1 = Math.Min(y0 + 1, h - 1);

        var sx = fx - x0;
        var sy = fy - y0;

        var i00 = y0 * w + x0;
        var i10 = y0 * w + x1;
        var i01 = y1 * w + x0;
        var i11 = y1 * w + x1;

        var w00 = (1 - sx) * (1 - sy);
        var w10 = sx * (1 - sy);
        var w01 = (1 - sx) * sy;
        var w11 = sx * sy;

        var r = bufR[i00] * w00 + bufR[i10] * w10 + bufR[i01] * w01 + bufR[i11] * w11;
        var g = bufG[i00] * w00 + bufG[i10] * w10 + bufG[i01] * w01 + bufG[i11] * w11;
        var b = bufB[i00] * w00 + bufB[i10] * w10 + bufB[i01] * w01 + bufB[i11] * w11;

        return (r, g, b);
    }

    private static (byte R, byte G, byte B, byte A) BilinearSampleTexture(
        byte[] pixels,
        float fx,
        float fy,
        int width,
        int height)
    {
        var (r, g, b, a) = BilinearSampleTextureChannels(pixels, fx, fy, width, height);
        return ((byte)r, (byte)g, (byte)b, (byte)a);
    }

    private static (float R, float G, float B, float A) BilinearSampleTextureChannels(
        byte[] pixels,
        float fx,
        float fy,
        int width,
        int height)
    {
        fx = Math.Clamp(fx, 0, width - 1);
        fy = Math.Clamp(fy, 0, height - 1);

        var x0 = (int)fx;
        var y0 = (int)fy;
        var x1 = Math.Min(x0 + 1, width - 1);
        var y1 = Math.Min(y0 + 1, height - 1);

        var sx = fx - x0;
        var sy = fy - y0;
        var i00 = (y0 * width + x0) * 4;
        var i10 = (y0 * width + x1) * 4;
        var i01 = (y1 * width + x0) * 4;
        var i11 = (y1 * width + x1) * 4;
        var w00 = (1 - sx) * (1 - sy);
        var w10 = sx * (1 - sy);
        var w01 = (1 - sx) * sy;
        var w11 = sx * sy;

        return (
            pixels[i00] * w00 + pixels[i10] * w10 + pixels[i01] * w01 + pixels[i11] * w11,
            pixels[i00 + 1] * w00 + pixels[i10 + 1] * w10 + pixels[i01 + 1] * w01 + pixels[i11 + 1] * w11,
            pixels[i00 + 2] * w00 + pixels[i10 + 2] * w10 + pixels[i01 + 2] * w01 + pixels[i11 + 2] * w11,
            pixels[i00 + 3] * w00 + pixels[i10 + 3] * w10 + pixels[i01 + 3] * w01 + pixels[i11 + 3] * w11);
    }

    private static (float R, float G, float B) BilinearSampleEncodedDeltaTexture(
        byte[] pixels,
        float fx,
        float fy,
        int width,
        int height)
    {
        // Retail texld filters Map0 before its floating-point decode. Quantizing that sample
        // first makes a 127/128 midpoint become 127 (-1 delta), instead of 127.5 (zero delta).
        // Keep the fractional channels until ApplyEncodedDeltaTexture clamps the composed RGB.
        var (r, g, b, _) = BilinearSampleTextureChannels(pixels, fx, fy, width, height);
        // Shader decode: (sample - 0.5) * 2.0, where sample = byte/255.
        // In byte-space: byte * 2 - 255. Maps byte 0→-255, 127→-1, 128→1, 255→255.
        // Matches EncodeEngineCompressedChannel inverse: encode = (delta + 255) * 0.5
        // Citation: SKIN2000.pso (SKIN2000_annotated.txt:77-78) — additive delta decode
        return (r * 2f - 255f, g * 2f - 255f, b * 2f - 255f);
    }

    private static byte ClampByte(float value)
    {
        if (value <= 0f) return 0;
        if (value >= 255f) return 255;
        return (byte)(value + 0.5f);
    }

    /// <summary>
    ///     How per-actor face-tint deltas are accumulated onto the base texture, mirroring the various engine
    ///     quantization paths (used to A/B test against the Xbox engine's output).
    /// </summary>
    internal enum TextureAccumulationMode
    {
        CurrentFloat,
        EngineQuantized256,
        EngineTruncated256,
        EngineQuantized256Double,
        EngineQuantizedCombined256,
        EngineQuantizedCombined65536
    }

    /// <summary>
    ///     How a FaceGen delta texture's signed values are encoded into unsigned bytes (centered at 128, or the engine's
    ///     compressed half-range schemes).
    /// </summary>
    internal enum DeltaTextureEncodingMode
    {
        Centered128,
        EngineCompressed255Half,
        EngineCompressed255HalfTruncate
    }
}
