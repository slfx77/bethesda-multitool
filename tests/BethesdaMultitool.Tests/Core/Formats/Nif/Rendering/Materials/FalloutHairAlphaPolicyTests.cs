using System.Numerics;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Materials;

/// <summary>
///     HAIRLINE: FO3/FNV hair-program shapes that blend take the engine's route (FalloutHairAlphaPolicy): their authored
///     blend (SRC_ALPHA / INV_SRC_ALPHA on retail hair), never alpha to coverage. Tested hair (0x12ED) is a depth-writing
///     blend whose authored test keeps alpha-0 texels out of the depth buffer, as the engine's normal color pass draws
///     it; untested eyebrows (0x10ED) stay sorted with the other blends under the classifier's EngineZWriteOff. Oblivion
///     hair, hair-named FO3/FNV shapes without the Hair program, unblended hair programs, grass and foliage keep their
///     routes, and the exporters keep the blend they wrote before.
/// </summary>
[Collection(CpuSpriteRendererStateGroup.Name)]
public sealed class FalloutHairAlphaPolicyTests
{
    // The cached state of a plain blend (ReferenceMeshCache12.BuildAlphaState): no test, material alpha 1, blended.
    private static readonly Vector4 PlainBlend = new(0f, -1f, 1f, 1f);

    // The cached state of retail hair: GREATER 0 kept, material alpha 1, blended.
    private static readonly Vector4 TestedBlend = new(0f, 4f, 1f, 1f);

    // The sprite's fixed half vector: a fully lit normal for both the backing and the hair.
    private static readonly (float X, float Y, float Z) SpriteNormal =
        (RenderLightingConstants.HalfVec.X, RenderLightingConstants.HalfVec.Y, RenderLightingConstants.HalfVec.Z);

    /// <summary>
    ///     Retail hair, NiAlphaProperty 0x12ED: blend 6/7 and GREATER 0, a depth-writing blend with the test kept per
    ///     draw. The engine turns hair z-write off only in its constant-alpha render mode (FalloutHairAlphaPolicy).
    /// </summary>
    [Fact]
    public void RetailHairAlpha_TakesTheDepthWritingBlendWithItsTest()
    {
        var hair = Blended(FalloutHairTestData.Eyebrow(), alphaTest: true);
        Assert.NotNull(hair.FalloutHair);

        var state = NifAlphaClassifier.Classify(hair, null);

        Assert.Equal(NifAlphaRenderMode.Blend, state.RenderMode);
        Assert.True(state.HasAlphaBlend);
        Assert.True(state.HasAlphaTest);
        Assert.Equal((byte)0, state.AlphaTestThreshold);
        Assert.Equal((byte)4, state.AlphaTestFunction);
        Assert.Equal((byte)6, state.SrcBlendMode);
        Assert.Equal((byte)7, state.DstBlendMode);
        Assert.False(state.EngineZWriteOff);
        Assert.True(state.DepthWritingBlend);
        Assert.True(FalloutHairAlphaPolicy.TakesEngineBlend(hair.FalloutHair, hair.HasAlphaBlend));
        Assert.True(FalloutHairAlphaPolicy.WritesDepth(hair.FalloutHair, hair.HasAlphaBlend, hair.HasAlphaTest));

        // Near miss: the same blend and test on a shape with the Hair bit but no hair program (Oblivion's BS version)
        // keeps coverage and the bit-18 z-write rule.
        var oblivion = Blended(FalloutHairTestData.Eyebrow(bsVersion: 11), alphaTest: true);
        Assert.False(FalloutHairAlphaPolicy.WritesDepth(oblivion.FalloutHair, oblivion.HasAlphaBlend,
            oblivion.HasAlphaTest));
        Assert.True(NifAlphaClassifier.Classify(oblivion, null).EngineZWriteOff);
    }

    /// <summary>
    ///     Retail eyebrows, NiAlphaProperty 0x10ED: blend 6/7 without a test. Nothing would clip their alpha-0 texels out
    ///     of the depth buffer, so they keep z-write off (the classifier's viewer-safety leg) and the -1 sentinel.
    /// </summary>
    [Fact]
    public void RetailEyebrowAlpha_TakesTheEngineBlendWithoutATest()
    {
        var eyebrow = Blended(FalloutHairTestData.Eyebrow(), alphaTest: false);

        var state = NifAlphaClassifier.Classify(eyebrow, null);

        Assert.Equal(NifAlphaRenderMode.Blend, state.RenderMode);
        Assert.False(state.HasAlphaTest);
        Assert.True(state.EngineZWriteOff);
        Assert.False(state.DepthWritingBlend);
        Assert.True(FalloutHairAlphaPolicy.TakesEngineBlend(eyebrow.FalloutHair, eyebrow.HasAlphaBlend));
        Assert.False(FalloutHairAlphaPolicy.WritesDepth(eyebrow.FalloutHair, eyebrow.HasAlphaBlend,
            eyebrow.HasAlphaTest));
    }

    /// <summary>
    ///     A tested hair-program blend with other factors (a modded additive 6/1 hair) takes the same depth-writing blend
    ///     with its own factors, as the engine draws them. Coverage ignored the factors, so the straight-alpha actor
    ///     capture admitted such a shape; the capture admits only SRC_ALPHA / INV_SRC_ALPHA among depth-writing blends
    ///     (<see cref="Viewer_DrawsTestedHairAsADepthWritingBlendAndEyebrowsSorted" />), so such an actor takes the
    ///     capture fallback without persistence. Every retail hair-program blend is 6/7 (FalloutHairAlphaRouteRetailTests).
    /// </summary>
    [Fact]
    public void ModdedHairFactors_TakeTheBlendRouteWithTheirOwnFactors()
    {
        var additive = Blended(FalloutHairTestData.Eyebrow(), alphaTest: true);
        additive.DstBlendMode = 1;

        var state = NifAlphaClassifier.Classify(additive, null);

        Assert.Equal(NifAlphaRenderMode.Blend, state.RenderMode);
        Assert.Equal((byte)6, state.SrcBlendMode);
        Assert.Equal((byte)1, state.DstBlendMode);
        Assert.False(state.EngineZWriteOff);
        Assert.True(state.DepthWritingBlend);
    }

    /// <summary>
    ///     Near misses: the same blended hair under an Oblivion header, and a FO3/FNV hair-named shape without the Hair
    ///     flag, resolve no hair program and keep alpha to coverage and their cached state.
    /// </summary>
    /// <param name="bsVersion">The header's BS version.</param>
    /// <param name="shaderFlags">BSShaderFlags of the shape.</param>
    [Theory]
    [InlineData(11u, FalloutHairTestData.EyebrowShaderFlags)]
    [InlineData(34u, FalloutHairTestData.NonHairShaderFlags)]
    public void HairWithoutTheHairProgram_KeepsCoverage(uint bsVersion, uint shaderFlags)
    {
        var hair = Blended(FalloutHairTestData.Eyebrow(shaderFlags, bsVersion), alphaTest: true);
        Assert.Null(hair.FalloutHair);

        var state = NifAlphaClassifier.Classify(hair, null);
        Assert.Equal(NifAlphaRenderMode.AlphaToCoverage, state.RenderMode);
        Assert.False(state.DepthWritingBlend);
        Assert.False(FalloutHairAlphaPolicy.TakesEngineBlend(hair.FalloutHair, hair.HasAlphaBlend));
        Assert.False(FalloutHairAlphaPolicy.WritesDepth(hair.FalloutHair, hair.HasAlphaBlend, hair.HasAlphaTest));
    }

    /// <summary>A hair program that does not blend keeps its cutout and its cached state.</summary>
    [Fact]
    public void UnblendedHairProgram_KeepsItsCutout()
    {
        var hair = FalloutHairTestData.Eyebrow();
        hair.HasAlphaTest = true;
        hair.AlphaTestThreshold = 128;
        hair.AlphaTestFunction = 4;

        var state = NifAlphaClassifier.Classify(hair, null);
        Assert.Equal(NifAlphaRenderMode.Cutout, state.RenderMode);
        Assert.False(state.DepthWritingBlend);
        Assert.False(FalloutHairAlphaPolicy.TakesEngineBlend(hair.FalloutHair, hair.HasAlphaBlend));
        Assert.False(FalloutHairAlphaPolicy.WritesDepth(hair.FalloutHair, hair.HasAlphaBlend, hair.HasAlphaTest));
        Assert.Equal(new Vector4(128f / 255f, 4f, 1f, 0f), FalloutHairTestData.CachedAlphaState(Decode(hair)));
    }

    /// <summary>FNV grass keeps its cutout and NVSeaPlant02-style foliage its depth-writing blend.</summary>
    [Fact]
    public void GrassAndFoliage_KeepTheirRoutes()
    {
        var grass = new RenderableSubmesh
        {
            ShapeName = "GrassWasteland02:0",
            DiffuseTexturePath = @"textures\landscape\grass\GrassWastelandComp01.dds",
            Positions = [],
            Triangles = [],
            HasAlphaTest = true,
            AlphaTestThreshold = 128,
            AlphaTestFunction = 4,
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = "TallGrassShaderProperty", ShaderFlags = 0x82000000u, ShaderFlags2 = 0x1u
            }
        };
        var plant = new RenderableSubmesh
        {
            ShapeName = "NVSeaPlant02:0",
            DiffuseTexturePath = @"textures\effects\nv\NVSeaPlant02.dds",
            Positions = [],
            Triangles = [],
            HasAlphaBlend = true,
            HasAlphaTest = true,
            AlphaTestThreshold = 124,
            AlphaTestFunction = 4,
            SrcBlendMode = 6,
            DstBlendMode = 7,
            ShaderMetadata = new NifShaderTextureMetadata
            {
                PropertyType = "BSShaderPPLightingProperty", ShaderFlags = 0x82000000u, ShaderFlags2 = 0x1u
            }
        };

        Assert.Equal(NifAlphaRenderMode.Cutout, NifAlphaClassifier.Classify(grass, null).RenderMode);
        var plantState = NifAlphaClassifier.Classify(plant, null);
        Assert.Equal(NifAlphaRenderMode.Blend, plantState.RenderMode);
        Assert.True(plantState.DepthWritingBlend);
        Assert.False(plantState.EngineZWriteOff);
        foreach (var shape in new[] { grass, plant })
        {
            Assert.False(FalloutHairAlphaPolicy.TakesEngineBlend(shape.FalloutHair, shape.HasAlphaBlend));
        }
    }

    /// <summary>
    ///     The decoder draws a tested hair-program blend as a depth-writing blend with its test (z-write on) and an
    ///     untested eyebrow as a plain blend (z-write off). The cache's per-draw state keeps the test for every
    ///     depth-writing blend (ReferenceMeshCache12.BuildAlphaState), so the world, the viewer and the actor capture
    ///     submit one state, and the test leaves alpha-0 texels without depth. Near miss: the same tested shape under BS
    ///     version 11 resolves no hair program, keeps z-write off and caches the plain blend's state.
    /// </summary>
    [Fact]
    public void DecodedPayload_TakesTheDepthWritingBlendWithItsTest()
    {
        var hair = Decode(Blended(FalloutHairTestData.Eyebrow(), alphaTest: true));
        Assert.NotNull(hair.FalloutHair);
        Assert.Equal(NifAlphaRenderMode.Blend, hair.AlphaRenderMode);
        Assert.True(hair.AlphaBlend);
        Assert.True(hair.AlphaTest);
        Assert.Equal(0f, hair.AlphaTestThreshold);
        Assert.Equal((byte)4, hair.AlphaTestFunction);
        Assert.False(hair.EngineZWriteOff);
        Assert.True(hair.DepthWritingBlend);
        Assert.Equal(TestedBlend, FalloutHairTestData.CachedAlphaState(hair));

        var eyebrow = Decode(Blended(FalloutHairTestData.Eyebrow(), alphaTest: false));
        Assert.Equal(NifAlphaRenderMode.Blend, eyebrow.AlphaRenderMode);
        Assert.True(eyebrow.EngineZWriteOff);
        Assert.False(eyebrow.DepthWritingBlend);
        Assert.Equal(PlainBlend, FalloutHairTestData.CachedAlphaState(eyebrow));

        var coverageHair = Decode(Blended(FalloutHairTestData.Eyebrow(bsVersion: 11), alphaTest: true));
        Assert.Null(coverageHair.FalloutHair);
        Assert.Equal(NifAlphaRenderMode.Blend, coverageHair.AlphaRenderMode);
        Assert.True(coverageHair.AlphaTest);
        Assert.True(coverageHair.EngineZWriteOff);
        Assert.False(coverageHair.DepthWritingBlend);
        Assert.Equal(PlainBlend, FalloutHairTestData.CachedAlphaState(coverageHair));

        // ReferenceMeshCache12 is a Windows GUI source: the state it builds is pinned by its text, which
        // FalloutHairTestData.CachedAlphaState repeats.
        var cache = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceMeshCache12.cs");
        SourceContract.AssertOrderIgnoringWhitespace(cache,
            "private static Vector4 BuildAlphaState(DecodedSubmesh12 sub)",
            "var alphaTestEnabled = (sub.AlphaRenderMode != NifAlphaRenderMode.Blend || sub.DepthWritingBlend) " +
            "&& sub.AlphaTest;",
            "var alphaTestThreshold = sub.StarfieldMaterialAlpha.IsLayer0OpacityCutout",
            "? sub.StarfieldMaterialAlpha.AlphaTestThreshold",
            ": sub.AlphaTestThreshold;",
            "alphaTestEnabled ? alphaTestThreshold : 0f,",
            "alphaTestEnabled ? sub.AlphaTestFunction : -1f,",
            "Math.Clamp(sub.MaterialAlpha, 0f, 8f),",
            "sub.AlphaRenderMode == NifAlphaRenderMode.Blend ? 1f : 0f);");
        // The cached draw carries exactly that state.
        SourceContract.AssertContainsIgnoringWhitespace("AlphaState = BuildAlphaState(sub),", cache);
    }

    /// <summary>
    ///     The world renderer draws tested hair in the sorted blended list with a PSO that writes depth on both stream
    ///     routes, as the game draws it in its sorted alpha pass with z-write on. With the stream off it stays out of the
    ///     pre-water hoist that foliage cards take, so fire, glass or smoke behind it is drawn first and blended under its
    ///     soft edges instead of failing the depth test there. Stream on, the engine rule already writes its depth
    ///     (EngineZWriteOff false); eyebrows and every other shape keep their routes.
    /// </summary>
    [Fact]
    public void World_KeepsTestedHairSortedAndWritingDepth()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceRenderer12.cs");
        SourceContract.AssertContainsIgnoringWhitespace(
            "private static bool IsSortedDepthWritingHair(CachedSubmesh12 submesh) => " +
            "submesh.FalloutHair is not null && submesh.DepthWritingBlend && !submesh.IsBillboard;", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "state.Target.AddBlendedDraw(in blendedDraw, " +
            "sub.DepthWritingBlend && !sub.IsBillboard && !state.StreamActive && !IsSortedDepthWritingHair(sub));",
            renderer);
        // The sorted loop and the static constants' classification resolve the same depth write.
        Assert.Equal(2, SourceContract.CountOccurrences(renderer,
            "var depthWrite = _lastBuildStreamActive ? writesDepth : IsSortedDepthWritingHair(draw.Submesh);"));
        SourceContract.AssertContainsIgnoringWhitespace(
            "blendPass.Resolve(_pipelines, material, depthWrite: depthWrite, grassRoute: draw.IsGrass);", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "statics.Classify(drawIndex, version, blendPass.Resolve(_pipelines, key, " +
            "depthWrite: depthWrite, grassRoute: draw.IsGrass));", renderer);

        // The flags it reads: decoded tested hair is a hair-program depth-writing blend, the eyebrow is not.
        var hair = Decode(Blended(FalloutHairTestData.Eyebrow(), alphaTest: true));
        Assert.True(hair.FalloutHair is not null && hair.DepthWritingBlend);
        var eyebrow = Decode(Blended(FalloutHairTestData.Eyebrow(), alphaTest: false));
        Assert.False(eyebrow.FalloutHair is not null && eyebrow.DepthWritingBlend);
    }

    /// <summary>
    ///     The viewer draws a tested hair-program blend among the depth-ordered draws with PSOs that write depth, on
    ///     screen and in the straight-alpha capture, and submits the cached state that keeps its authored test; the
    ///     non-coverage shader variant those PSOs use honors that test, so alpha-0 texels write neither color nor depth.
    ///     An untested eyebrow stays in the sorted transparent list with PSOs that write no depth. The capture admits
    ///     only 6/7 among both kinds.
    /// </summary>
    [Fact]
    public void Viewer_DrawsTestedHairAsADepthWritingBlendAndEyebrowsSorted()
    {
        var renderer = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "Viewer",
            "BethesdaViewerStaticRenderer12.cs");
        // Route: a blend without coverage and without engine z-write off is a depth-writing blend; the rest is sorted.
        SourceContract.AssertOrderIgnoringWhitespace(renderer,
            "else if (!nativeAlphaToCoverage && !draw.Submesh.EngineZWriteOff)",
            "DepthDrawKind.DepthWritingBlend,",
            "transparent.Add(draw);");
        // The depth-writing blend's PSOs write depth on screen and in the capture.
        SourceContract.AssertOrderIgnoringWhitespace(renderer,
            "if (entry.Kind == DepthDrawKind.DepthWritingBlend)",
            "_pipelines.GetCaptureBlendPipeline(submesh.SrcBlendMode, submesh.DstBlendMode, " +
            "submesh.DoubleSided, submesh.IsDecal, submesh.DepthTestOff, depthWrite: true)",
            "_pipelines.GetBlendDepthWritePipeline(submesh.SrcBlendMode, submesh.DstBlendMode, " +
            "submesh.DoubleSided, submesh.IsDecal, depthTestOff: submesh.DepthTestOff);");
        // The sorted list's PSOs write none.
        SourceContract.AssertContainsIgnoringWhitespace(
            "_pipelines.GetCaptureBlendPipeline(submesh.SrcBlendMode, submesh.DstBlendMode, " +
            "submesh.DoubleSided, submesh.IsDecal, submesh.DepthTestOff, depthWrite: false)", renderer);
        SourceContract.AssertContainsIgnoringWhitespace(
            "_pipelines.GetBlendPipeline(submesh.SrcBlendMode, submesh.DstBlendMode, " +
            "submesh.DoubleSided, submesh.IsDecal, depthTestOff: submesh.DepthTestOff);", renderer);
        // The draw submits the cached state, which keeps a depth-writing blend's test; only a coverage draw restores
        // its test on top of it.
        SourceContract.AssertOrderIgnoringWhitespace(renderer,
            "var alphaState = submesh.AlphaState;",
            "if (nativeAlphaToCoverage && submesh.AlphaTest)",
            "alphaState.Y = submesh.AlphaTestFunction;",
            "if (submesh.MaterialAlphaController is { } alphaController)");
        // The straight-alpha capture admits only SRC_ALPHA / INV_SRC_ALPHA and added light among the depth-writing and
        // sorted blends.
        SourceContract.AssertOrderIgnoringWhitespace(renderer,
            "if (entry.Kind == DepthDrawKind.DepthWritingBlend && !IsCaptureBlend(entry.Draw.Submesh))",
            "foreach (var draw in _transparent)",
            "if (!IsCaptureBlend(draw.Submesh))",
            "private static bool IsCaptureBlend(CachedSubmesh12 submesh) =>",
            "(submesh.SrcBlendMode == 6 && submesh.DstBlendMode == 7) || AddsLight(submesh);");

        var factory = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferencePipelineFactory12.cs");
        var blend = SourceContract.Extract(factory, "    public ID3D12PipelineState GetBlendPipeline(",
            "    public ID3D12PipelineState GetBlendDepthWritePipeline(");
        Assert.Contains("return GetOrCreateBlendPipeline(route, key, depthWrite: false);", blend,
            StringComparison.Ordinal);
        var depthWritingBlend = SourceContract.Extract(factory,
            "    public ID3D12PipelineState GetBlendDepthWritePipeline(",
            "    internal ID3D12PipelineState GetOrCreateBlendPipeline(");
        Assert.Contains("return GetOrCreateBlendPipeline(route, key, depthWrite: true);", depthWritingBlend,
            StringComparison.Ordinal);
        // The flag reaches the PSO's depth state (ReferencePipelineRenderState12.DepthWriteEnabled), on screen and in
        // the capture.
        SourceContract.AssertOrderIgnoringWhitespace(factory,
            "internal ID3D12PipelineState GetOrCreateBlendPipeline(",
            "family, vs, ps, state.key, depthWriteEnabled: state.depthWrite));",
            "private ID3D12PipelineState CreateBlendPipelineState(",
            "bool depthWriteEnabled)",
            "var state = new ReferencePipelineRenderState12(",
            "key.DoubleSided,",
            "ReferencePipelineRecipe12.CreateBlendAttachment(key.SrcBlendMode, key.DstBlendMode),",
            "depthWriteEnabled,");
        var capture = SourceContract.Extract(factory, "    internal ID3D12PipelineState GetCaptureBlendPipeline(",
            "    internal ID3D12PipelineState GetWireframePipeline()");
        Assert.Contains("CompileEmbeddedShader(\"reference.frag.hlsl\", \"main\", \"ps_5_1\")", capture,
            StringComparison.Ordinal);
        Assert.DoesNotContain("ALPHA_TO_COVERAGE", capture, StringComparison.Ordinal);
        SourceContract.AssertContainsIgnoringWhitespace(
            "new ReferencePipelineRenderState12(state.key.Blend.DoubleSided, state.attachment, state.key.DepthWrite,",
            capture);

        var shader = SourceContract.ReadShaderSource("reference.frag.hlsl");
        Assert.Contains(
            "#else\n    if (!PassAlphaTest(testAlpha, input.vAlphaState.x, input.vAlphaState.y)) discard;\n#endif",
            shader, StringComparison.Ordinal);
    }

    /// <summary>
    ///     The CPU sprite runs a hair-program blend's authored test, then blends what passes. A blended eyebrow (6/7)
    ///     with GREATER 128 over an opaque backing: texels of alpha 0 and 100 fail the test and leave the backing
    ///     exact; alpha 200 passes and blends at 200/255 (a coverage dither would cover three of four samples, four or
    ///     more codes away here). Near miss: the same shape without its hair program keeps the coverage dither, which
    ///     covers part of every pixel at alpha 100 (Bayer thresholds 32 and 96).
    /// </summary>
    [Fact]
    public void CpuSprite_TestsHairBlendsAndBlendsTheRest()
    {
        var backingOnly = RenderOverBacking(null, hairProgram: true);
        var covered = Enumerable.Range(0, backingOnly.Pixels.Length / 4)
            .Where(pixel => backingOnly.Pixels[pixel * 4 + 3] == 255)
            .ToArray();
        Assert.NotEmpty(covered);

        Assert.Equal(backingOnly.Pixels, RenderOverBacking(0, hairProgram: true).Pixels);
        Assert.Equal(backingOnly.Pixels, RenderOverBacking(100, hairProgram: true).Pixels);

        const float weight = 200f / 255f;
        var full = RenderOverBacking(255, hairProgram: true);
        var partial = RenderOverBacking(200, hairProgram: true);
        foreach (var pixel in covered)
        {
            Assert.True(full.Pixels[pixel * 4] - backingOnly.Pixels[pixel * 4] >= 120,
                $"pixel {pixel}: the lit hair must stand well clear of the backing");
            for (var channel = 0; channel < 3; channel++)
            {
                var expected = full.Pixels[pixel * 4 + channel] * weight +
                               backingOnly.Pixels[pixel * 4 + channel] * (1f - weight);
                Assert.InRange((float)partial.Pixels[pixel * 4 + channel], expected - 2f, expected + 2f);
            }

            Assert.Equal((byte)255, partial.Pixels[pixel * 4 + 3]);
        }

        var dithered = RenderOverBacking(100, hairProgram: false);
        Assert.Contains(covered, pixel => dithered.Pixels[pixel * 4] != backingOnly.Pixels[pixel * 4]);
    }

    /// <summary>
    ///     The CPU sprite lets tested hair write depth where its test passes, as the game's hair pass does. A backing one
    ///     unit behind a fully opaque strand, drawn in a later layer (an armor collar under long hair), fails the depth
    ///     test under the strand, so the picture matches the strand drawn over the backing to within one code: the
    ///     bilinear sampler truncates a few texels of the opaque base map to alpha 254, and there the strand blends over
    ///     the empty background rather than the backing. Near miss: an untested hair-program blend (a retail eyebrow)
    ///     writes no depth, so the later backing paints over all of it.
    /// </summary>
    [Fact]
    public void CpuSprite_TestedHairWritesDepthOverLaterLayers()
    {
        var backingOnly = RenderOverBacking(null, hairProgram: true);
        var hairOverBacking = RenderOverBacking(255, hairProgram: true);
        Assert.NotEqual(backingOnly.Pixels, hairOverBacking.Pixels);

        var hairOverLaterBacking = RenderOverBacking(255, hairProgram: true, backingDrawnLater: true).Pixels;
        Assert.Equal(hairOverBacking.Pixels.Length, hairOverLaterBacking.Length);
        for (var index = 0; index < hairOverLaterBacking.Length; index++)
        {
            Assert.True(Math.Abs(hairOverBacking.Pixels[index] - hairOverLaterBacking[index]) <= 1,
                $"byte {index}: {hairOverLaterBacking[index]}, strand over backing {hairOverBacking.Pixels[index]}");
        }

        Assert.Equal(backingOnly.Pixels,
            RenderOverBacking(255, hairProgram: true, backingDrawnLater: true, alphaTest: false).Pixels);
    }

    /// <summary>
    ///     glTF has no coverage, so the exporters wrote these shapes as BLEND before; the packer keeps that BLEND rather
    ///     than turning a mostly binary base into a MASK. Near miss: a hair-program blend whose names carry no hair hint
    ///     was a blend before and keeps the mostly-binary cutout.
    /// </summary>
    [Fact]
    public void Packer_KeepsTheExportedBlend()
    {
        var binary = DecodedTexture.FromBaseLevel([90, 60, 30, 0, 90, 60, 30, 255], 2, 1, false);

        Assert.Equal(NifAlphaRenderMode.Blend,
            NpcGlbAlphaTexturePacker.Prepare(Blended(FalloutHairTestData.Eyebrow(), alphaTest: true), binary).RenderMode);
        Assert.Equal(NifAlphaRenderMode.Blend,
            NpcGlbAlphaTexturePacker.Prepare(Blended(FalloutHairTestData.Eyebrow(), alphaTest: false), binary).RenderMode);

        var metadata = FalloutHairTestData.Metadata();
        var unhinted = Blended(new RenderableSubmesh
        {
            ShapeName = "Plane01",
            Positions = [0f, 0f, 0f, 1f, 0f, 0f, 0f, 1f, 0f],
            Triangles = [0, 1, 2],
            DiffuseTexturePath = @"textures\x.dds",
            ShaderMetadata = metadata,
            FalloutHair = FalloutHairMaterialPolicy.Resolve(FalloutHairTestData.Nif(), metadata)
        }, alphaTest: true);
        Assert.NotNull(unhinted.FalloutHair);
        Assert.Equal(NifAlphaRenderMode.Blend, NifAlphaClassifier.Classify(unhinted, null).RenderMode);
        Assert.Equal(NifAlphaRenderMode.Cutout, NpcGlbAlphaTexturePacker.Prepare(unhinted, binary).RenderMode);
    }

    /// <summary>
    ///     The CPU sprite of an opaque dark backing one unit behind a blended hair-program eyebrow (6/7, GREATER 128)
    ///     whose uniform light base map has the given alpha, or of the backing alone. Both cover the same triangle, so
    ///     the framing never changes. Both share one layer unless the backing is drawn in a later one.
    /// </summary>
    /// <param name="hairAlpha">The hair base map's alpha, or null for the backing alone.</param>
    /// <param name="hairProgram">Whether the eyebrow keeps its resolved hair program.</param>
    /// <param name="backingDrawnLater">Whether the backing takes RenderOrder 2 behind the eyebrow's RenderOrder 1.</param>
    /// <param name="alphaTest">Whether the eyebrow authors its GREATER 128 test.</param>
    private static SpriteResult RenderOverBacking(byte? hairAlpha, bool hairProgram, bool backingDrawnLater = false,
        bool alphaTest = true)
    {
        const string backingPath = @"textures\characters\backing.dds";
        var hairTexture = TestTextures.Uniform(4, 4, 250, 250, 250, hairAlpha.GetValueOrDefault(255));
        var backingTexture = TestTextures.Uniform(4, 4, 20, 20, 20);
        var diffuse = NifTexturePathUtility.Normalize(FalloutHairTestData.Diffuse);
        var backing = NifTexturePathUtility.Normalize(backingPath);
        using var textures = new NifTextureResolver(path =>
            string.Equals(path, diffuse, StringComparison.OrdinalIgnoreCase) ? hairTexture :
            string.Equals(path, backing, StringComparison.OrdinalIgnoreCase) ? backingTexture : (DecodedTexture?)null);

        var (nx, ny, nz) = SpriteNormal;
        var model = new NifRenderableModel();
        var skin = new RenderableSubmesh
        {
            ShapeName = "Backing:0",
            Positions = [0f, 0f, -1f, 16f, 0f, -1f, 0f, 16f, -1f],
            Triangles = [0, 2, 1],
            Normals = [nx, ny, nz, nx, ny, nz, nx, ny, nz],
            UVs = [0f, 0f, 1f, 0f, 0f, 1f],
            DiffuseTexturePath = backingPath,
            MaterialAlpha = 1f,
            RenderOrder = backingDrawnLater ? 2 : 0
        };
        model.Submeshes.Add(skin);
        model.ExpandBounds(skin.Positions);
        if (hairAlpha is not null)
        {
            var hair = Blended(FalloutHairTestData.Eyebrow(normal: SpriteNormal, frontFacingOnSprite: true),
                alphaTest);
            hair.AlphaTestThreshold = 128;
            hair.RenderOrder = backingDrawnLater ? 1 : 0;
            if (!hairProgram)
            {
                hair.FalloutHair = null;
            }

            model.Submeshes.Add(hair);
            model.ExpandBounds(hair.Positions);
        }

        return Assert.IsType<SpriteResult>(NifSpriteRenderer.Render(model, textures, fixedSize: 32));
    }

    private static DecodedSubmesh12 Decode(RenderableSubmesh shape) =>
        ReferenceSubmeshDecoder12.Decode(shape,
            new ReferenceSubmeshDecodeOptions12(shape.DiffuseTexturePath, shape.NormalMapTexturePath));

    /// <summary>Gives a shape the retail hair alpha: blend 6/7 and, when asked, GREATER 0.</summary>
    private static RenderableSubmesh Blended(RenderableSubmesh shape, bool alphaTest)
    {
        shape.HasAlphaBlend = true;
        shape.SrcBlendMode = 6;
        shape.DstBlendMode = 7;
        shape.HasAlphaTest = alphaTest;
        shape.AlphaTestThreshold = 0;
        shape.AlphaTestFunction = 4;
        return shape;
    }
}
