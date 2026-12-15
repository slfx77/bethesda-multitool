using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Animation;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     Puts the stored and the playing emission of a Fallout 3 or New Vegas material on its shape. The map's extractor
///     and the model preview's extractor both call it, so a sign or a console has one set of rules in both places.
/// </summary>
internal static class NifFalloutEmission
{
    private const uint ExternalEmittanceFlag = 0x20000000u;

    /// <summary>
    ///     Whether the placed reference may replace the emission color (BSShaderFlags bit 29, also on Skyrim's effect
    ///     shader).
    /// </summary>
    internal static bool UsesExternalColor(NifShaderTextureMetadata? metadata)
    {
        return metadata is
        {
            PropertyType: "BSShaderPPLightingProperty" or "Lighting30ShaderProperty" or
            "BSShaderNoLightingProperty" or "BSEffectShaderProperty",
            ShaderFlags: { } flags
        } && (flags & ExternalEmittanceFlag) != 0;
    }

    /// <summary>Marks a standard Lighting30 shape and names its glow map.</summary>
    /// <returns>Whether the shape is one.</returns>
    internal static bool MarkLighting30(NifInfo nif, NifShaderTextureMetadata? metadata, RenderableSubmesh submesh)
    {
        submesh.IsLighting30 = NifLighting30EmissionPolicy.IsStandardLighting30(nif, metadata);
        submesh.Lighting30GlowMapTexturePath = NifLighting30EmissionPolicy.ResolveGlowMapPath(nif, metadata);
        return submesh.IsLighting30;
    }

    /// <summary>Reads the emission of a shape that <see cref="MarkLighting30" /> marked.</summary>
    /// <param name="data">The source bytes.</param>
    /// <param name="nif">Their block table.</param>
    /// <param name="propertyRefs">The property blocks of the shape, or null without any.</param>
    /// <param name="usesExternalColor">The shape's <see cref="UsesExternalColor" />.</param>
    /// <param name="externalColor">The color of the placed reference, or null when there is none.</param>
    /// <param name="submesh">The shape that receives the values.</param>
    internal static void ApplyLighting30(
        byte[] data,
        NifInfo nif,
        List<int>? propertyRefs,
        bool usesExternalColor,
        Vector3? externalColor,
        RenderableSubmesh submesh)
    {
        var material = propertyRefs is null
            ? null
            : NifBlockParsers.ReadMaterialEmissionSource(data, nif, propertyRefs);
        var selected = NifLighting30EmissionPolicy.SelectEmission(
            material is { } source ? new Vector3(source.R, source.G, source.B) : null,
            material?.Mult ?? 1f,
            usesExternalColor,
            externalColor);
        if (selected.Color is { } color)
        {
            submesh.Lighting30EmissionColor = (color.X, color.Y, color.Z);
        }

        // HDR multiplies either selected RGB source by this authored value. SDR ignores it in the pixel shader. A
        // material-less external source uses the neutral 1.
        submesh.Lighting30EmissionMultiplier = selected.MaterialMultiplier;
    }

    /// <summary>
    ///     The same emission while it plays (signs, consoles, slot machine lights). A Lighting30 shape keeps its
    ///     multiplier's curve under External_Emittance; a full-bright one takes the external color alone.
    /// </summary>
    internal static void ApplyPlaying(
        List<int>? propertyRefs,
        IReadOnlyDictionary<int, NifMaterialGlowAnimation> glowByMaterial,
        bool usesExternalColor,
        RenderableSubmesh submesh)
    {
        if (propertyRefs is null || glowByMaterial.Count == 0 ||
            !(submesh.IsLighting30 || (submesh.IsEmissive && !usesExternalColor)))
        {
            return;
        }

        foreach (var propertyRef in propertyRefs)
        {
            if (glowByMaterial.TryGetValue(propertyRef, out var glow))
            {
                submesh.MaterialGlow = glow;
                return;
            }
        }
    }

    /// <summary>
    ///     The emission of a model shown by itself. Without a placed reference, a shape that asks for an external color
    ///     keeps the material's own. Whether the shape is full-bright stays as the caller set it, and so does
    ///     everything an export reads for its materials.
    /// </summary>
    internal static void ApplyToModel(
        byte[] data,
        NifInfo nif,
        List<int>? propertyRefs,
        IReadOnlyDictionary<int, NifMaterialGlowAnimation> glowByMaterial,
        RenderableSubmesh submesh)
    {
        if (propertyRefs is null || nif.BsVersion is <= 26 or > 34)
        {
            return;
        }

        var usesExternalColor = UsesExternalColor(submesh.ShaderMetadata);
        if (MarkLighting30(nif, submesh.ShaderMetadata, submesh))
        {
            ApplyLighting30(data, nif, propertyRefs, usesExternalColor, null, submesh);
        }
        else if (submesh.IsEmissive && !usesExternalColor)
        {
            submesh.AnimatedEmissiveColor = NifBlockParsers.ReadAnimatedEmissiveColor(data, nif, propertyRefs);
            submesh.EmissiveColor = NifBlockParsers.ReadMaterialEmissive(data, nif, propertyRefs);
        }

        ApplyPlaying(propertyRefs, glowByMaterial, usesExternalColor, submesh);
    }
}
