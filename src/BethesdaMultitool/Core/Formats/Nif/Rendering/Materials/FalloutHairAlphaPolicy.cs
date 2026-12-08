namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     The alpha route of the FO3/FNV hair programs (SM3002, SM3003 and their siblings, <see cref="FalloutHairMaterial" />).
///     A hair-program shape whose NiAlphaProperty enables blending draws its authored blend (SRC_ALPHA / INV_SRC_ALPHA on
///     retail hair and eyebrows) with its authored alpha test. A shape that authors a test writes depth; one without a
///     test does not. It never takes alpha to coverage.
///     <para>
///         Blend and test. BSShader::SetupGeometryAlphaBlending takes the blend enable from NiAlphaProperty bit 0 and
///         the factors from bits 1 to 8; BSShader::SetupGeometryRenderStates and SetupGeometryAlphaTesting take the test
///         enable from bit 9, the function from bits 10 to 12 and the threshold byte
///         (tools/GhidraProject/shader_zwrite_decompiled.txt:9-113). The one Hair-only override, threshold 0x80 with
///         the blend bit cleared (nif_shader_parity_decompiled_xbox360.txt:901-905; on PC
///         pc_temp_child_gate_decompiled.txt:661442-661445), runs only while the shader level is below 5, the ps_2_a
///         step of FalloutNV.exe's ps_2_0 / ps_2_a / ps_2_b / ps_3_0 ladder. The SM3 programs BMT reproduces therefore
///         keep the authored state: retail hair 0x12ED (blend 6/7, GREATER 0) and eyebrows 0x10ED (blend 6/7, no test).
///     </para>
///     <para>
///         Depth. Z-write is on when a draw starts and is turned off in two ways (Xbox 360 MemDebug executable, read
///         2026-12-08): the 16 direct callers of BSRenderState::SetZWriteEnable, and pass render-state groups (state
///         0x30) applied through NiD3DRenderStateGroup::SetRenderStates. Retail hair is a Lighting30 shape
///         (BSShaderPPLightingProperty::ClarifyShader converts its Hair branch to Lighting30ShaderProperty; SM3002 and
///         SM3003 are Lighting30Shader programs). Of the callers, ShadowLightShader::SetupGeometryConstants turns z-write
///         and color write off for techniques 6 and 8 with hair and blend, and Lighting30Shader::SetupGeometryConstants
///         turns z-write off for techniques 395 to 398 with blend, any shape; GetRenderPasses adds both only in the
///         constant-alpha render mode (render mode 8; pass types 6 and 8 are BSSM_CONSTALPHA and BSSM_CONSTALPHA_S). Of
///         the groups, Lighting30Shader::PresetStages sets state 0x30 to 0 on 16 passes, and Lighting30Shader::GetPass
///         gives the normal-mode hair techniques 0x13B, 0x14A, 0x159 and 0x168 four other passes whose groups set no
///         render state. The test runs too: the shader's vtable slot that BSBatchRenderer calls per geometry is
///         BSShader::SetupGeometryRenderStates, which enables it from NiAlphaProperty bit 9. In the normal color pass the hair keeps z-write, and its
///         GREATER 0 test leaves alpha-0 texels out of the depth buffer. Retail eyebrows author no test; BMT keeps their z-write off (the classifier's viewer-safety leg: its
///         depth-writing blend has no alpha clip of its own).
///     </para>
///     <para>
///         Alpha to coverage, the viewer route these shapes took before, sharpens the threshold into a ramp that is 0.5
///         where alpha equals the threshold, so under GREATER 0 every alpha-0 texel covered half the samples: the brown
///         band along the FO3/FNV hairline (Veronica 0x000E32AA, Agatha 0x0003D34A).
///     </para>
/// </summary>
internal static class FalloutHairAlphaPolicy
{
    /// <summary>Whether a shape takes the engine's blend route: a FO3/FNV hair-program shape that blends.</summary>
    /// <param name="hair">The shape's resolved hair material, or null for every other shape.</param>
    /// <param name="hasAlphaBlend">NiAlphaProperty bit 0.</param>
    /// <returns>True for a hair-program blend; false for every other shape, Oblivion and Skyrim hair included.</returns>
    internal static bool TakesEngineBlend(FalloutHairMaterial? hair, bool hasAlphaBlend) =>
        hair is not null && hasAlphaBlend;

    /// <summary>
    ///     Whether a hair-program blend writes depth: it authors a test (NiAlphaProperty bit 9), which the depth-writing
    ///     blend runs per draw (ReferenceMeshCache12.BuildAlphaState), so the texels it discards leave no depth.
    /// </summary>
    /// <param name="hair">The shape's resolved hair material, or null for every other shape.</param>
    /// <param name="hasAlphaBlend">NiAlphaProperty bit 0.</param>
    /// <param name="hasAlphaTest">NiAlphaProperty bit 9.</param>
    /// <returns>True for a tested hair-program blend (retail hair 0x12ED); false for eyebrows and every other shape.</returns>
    internal static bool WritesDepth(FalloutHairMaterial? hair, bool hasAlphaBlend, bool hasAlphaTest) =>
        TakesEngineBlend(hair, hasAlphaBlend) && hasAlphaTest;
}
