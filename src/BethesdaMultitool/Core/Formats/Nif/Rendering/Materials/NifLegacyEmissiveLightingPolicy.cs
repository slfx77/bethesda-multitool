using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     The fixed-function lighting Oblivion.exe gives a TES4 shape whose NiVertexColorProperty is in lighting mode 0,
///     and what BMT draws for it (design FIRE-1 part A, TestOutput/oblivion-fire-billboards-20261026).
///     <para>
///         Read and emulated (binding verdict D-1, D-2): NiVertexColorProperty::LoadBinary (0x00706690) ORs a
///         pre-20.1.0.2 stream's u32 Vertex Mode and Lighting Mode, unmasked, into flags bits 4-5 and 3
///         (0x0070670C..0x0070675B). The render-state apply 0x00776880 turns D3DRS_LIGHTING off when bit 3 is clear
///         and the source bits are 1 or 3 (the vertex color shows), and keeps lighting on with no lights and zero
///         ambient when they are 0 or 2 (the material emissive shows; 0x007768D6..0x007769CA, 0x007763A0).
///     </para>
///     <para>
///         Inferred, a stated approximation: that a TES4 shape without a shader property reaches 0x00776880 at draw
///         time. Read (OB-FIRE2 verifier, O9a): 0x00776880 has exactly two callers, NiD3DDefaultShader slot 10
///         (0x0076C9A0, unconditional) and NiD3DShader slot 10 (0x0077A150, which returns -1 when shader+0x1C is 0 and
///         calls the apply only when shader+0x21 and renderer(+0x14)+0x8BC are set). BSShader (0x00800FE0) and the
///         0x007DF570 group (Particle, Water, Bolt, Debug, WaterShaderDisplacement, WaterShaderHeightMap: a jmp to
///         0x0077A150) reach it; Lighting30, the ShadowLight family, TallGrass, DistantLOD, the 0x008052A0 group and
///         Blur do not. NiDX9Renderer's draw entries (0x007672F0 and 0x00767520, from 0x007693E0 and 0x0076B160) bind
///         NiDynamicCast&lt;NiD3DShaderInterface&gt;(geometry+0xBC) and fall back to renderer+0xA94, the
///         NiD3DDefaultShader made at 0x0076A77F, whose slot 10 calls the apply (call sites 0x00767343, 0x007675A2;
///         a single read). Still Open (O9b): what writes geometry+0xBC for a TES4 shape with no shader property, and
///         whether such shapes are drawn through those entries or through BSShader passes. The texture stage was not
///         read either: every textured retail lighting-mode-0 shape uses APPLY_MODULATE, and the material alpha keeps
///         multiplying on the vertex-color route (approximation A-3, owner call OC-4).
///     </para>
/// </summary>
internal static class NifLegacyEmissiveLightingPolicy
{
    /// <summary>
    ///     The route for a shape: None unless the stream is TES4-era (above 4.2.2.0 through 20.0.0.5), the shape has
    ///     no shader property and its NiVertexColorProperty is in lighting mode 0. The two fields are composed as
    ///     LoadBinary composes them, so an out-of-range stored value spills as it does in the engine: lighting bit =
    ///     Lighting Mode bit 0, source bits = (Vertex Mode | Lighting Mode &gt;&gt; 1) &amp; 3 (verdict C-2; no
    ///     retail value is out of range).
    /// </summary>
    internal static NifLegacyEmissiveSource Resolve(
        uint binaryVersion,
        NifShaderTextureMetadata? shaderMetadata,
        NifRenderPropertyReader.VertexColorPropertyInfo? vertexColor)
    {
        if (!NifVersions.IsTes4Era(binaryVersion) || shaderMetadata is not null ||
            vertexColor is not { } property || (property.LightingMode & 1u) != 0)
        {
            return NifLegacyEmissiveSource.None;
        }

        var source = (property.SourceVertexMode | (property.LightingMode >> 1)) & 3u;
        return (source & 1u) != 0
            ? NifLegacyEmissiveSource.VertexColors
            : NifLegacyEmissiveSource.MaterialEmissive;
    }

    /// <summary>Whether the route draws the vertex RGB: false only for the material-emissive route.</summary>
    internal static bool UsesVertexColorRgb(NifLegacyEmissiveSource source)
    {
        return source != NifLegacyEmissiveSource.MaterialEmissive;
    }

    /// <summary>Whether the route draws the vertex alpha as opacity: false only for the material-emissive route.</summary>
    internal static bool UsesVertexAlpha(NifLegacyEmissiveSource source)
    {
        return source != NifLegacyEmissiveSource.MaterialEmissive;
    }

    /// <summary>
    ///     The glow the reference shader's full-bright lane multiplies into the texture. The vertex-color route has
    ///     none (white); the material-emissive route takes the animated emissive, else the stored one, black kept
    ///     (with no lights and zero ambient, D3D9 lights such a shape with its emissive alone). A material-emissive
    ///     shape without a NiMaterialProperty draws white (Assumed, approximation A-8; no retail shape has none).
    /// </summary>
    internal static Vector3 GlowColor(
        NifLegacyEmissiveSource source,
        (float R, float G, float B)? animated,
        (float R, float G, float B)? stored)
    {
        return source switch
        {
            NifLegacyEmissiveSource.VertexColors => Vector3.One,
            NifLegacyEmissiveSource.MaterialEmissive => (animated ?? stored) is { } color
                ? new Vector3(color.R, color.G, color.B)
                : Vector3.One,
            _ => throw new ArgumentOutOfRangeException(nameof(source), source,
                "Only a TES4 lighting-mode-0 route carries a legacy glow.")
        };
    }

    /// <summary>The legacy glow of an emissive submesh on a TES4 lighting-mode-0 route, or null for every other submesh.</summary>
    internal static Vector3? ResolveGlow(RenderableSubmesh submesh)
    {
        ArgumentNullException.ThrowIfNull(submesh);
        return submesh.IsEmissive && submesh.LegacyEmissiveSource != NifLegacyEmissiveSource.None
            ? GlowColor(submesh.LegacyEmissiveSource, submesh.AnimatedEmissiveColor, submesh.EmissiveColor)
            : null;
    }

    /// <summary>
    ///     The tint a sprite renderer multiplies into a shape's unlit texture: its EffectTint, times the legacy glow
    ///     on a TES4 lighting-mode-0 route, so the CPU and GPU sprites draw what the world view draws (a black
    ///     emissive adds nothing; design review FB-R6). Every other shape keeps its EffectTint.
    /// </summary>
    internal static (float R, float G, float B) ResolveSpriteTint(RenderableSubmesh submesh)
    {
        var tint = submesh.EffectTint;
        return ResolveGlow(submesh) is { } glow
            ? (tint.R * glow.X, tint.G * glow.Y, tint.B * glow.Z)
            : tint;
    }

    /// <summary>
    ///     The additive emissive the CPU sprite path adds: the animated controller color, as before, except on a TES4
    ///     lighting-mode-0 route, whose glow multiplies the texture instead (<see cref="ResolveSpriteTint" />).
    /// </summary>
    internal static (float R, float G, float B) ResolveSpriteAdditiveEmissive(RenderableSubmesh submesh)
    {
        return ResolveGlow(submesh) is not null || submesh.AnimatedEmissiveColor is not { } animated
            ? (0f, 0f, 0f)
            : animated;
    }
}
