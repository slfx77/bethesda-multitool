using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Compile-inventory and production-seam contracts for the Starfield diffuse-lit shader family.
/// </summary>
public sealed class StarfieldDiffuseLitShaderIntegrationContractTests
{
    private const string FamilyMacro = "REFERENCE_STARFIELD_DIFFUSE_LIT";
    private const string CutoutMacro = "REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER";
    private const string DoubleSidedMacro = "REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED";

    [Fact]
    public void ProductionPermutationInventoryCoversAllFourVariantsAndTheirPcfCrossProduct()
    {
        var expectedVariantKeys = new[]
        {
            FamilyMacro,
            $"{FamilyMacro},{CutoutMacro}",
            $"{FamilyMacro},{CutoutMacro},{DoubleSidedMacro}",
            $"{FamilyMacro},{DoubleSidedMacro}"
        }.Order(StringComparer.Ordinal).ToArray();

        var referenceVariants = ShaderPermutations.Reference
            .Where(permutation => IsStarfieldDiffuseLit(permutation) && permutation.Profile == "ps_5_1")
            .ToArray();
        Assert.Equal(
            expectedVariantKeys,
            referenceVariants.Select(VariantKey).Order(StringComparer.Ordinal));
        Assert.All(referenceVariants, AssertReferencePixelShader);

        var instancedVertexVariants = ShaderPermutations.Reference
            .Where(permutation =>
                IsStarfieldDiffuseLit(permutation) &&
                permutation.Profile == "vs_5_1" &&
                permutation.File == "reference_instanced.vert.hlsl")
            .ToArray();
        Assert.Equal(
            new[] { FamilyMacro, $"{FamilyMacro},{CutoutMacro}" },
            instancedVertexVariants.Select(VariantKey).Order(StringComparer.Ordinal));
        Assert.All(instancedVertexVariants, AssertReferenceInstancedVertexShader);

        var directVertexVariants = ShaderPermutations.Reference
            .Where(permutation =>
                IsStarfieldDiffuseLit(permutation) &&
                permutation.Profile == "vs_5_1" &&
                permutation.File == "reference.vert.hlsl")
            .ToArray();
        Assert.Equal(
            new[] { FamilyMacro, $"{FamilyMacro},{CutoutMacro}" },
            directVertexVariants.Select(VariantKey).Order(StringComparer.Ordinal));
        Assert.All(directVertexVariants, AssertReferenceDirectVertexShader);

        var pcfVariants = ShaderPermutations.ShadowComparisonPcf
            .Where(IsStarfieldDiffuseLit)
            .ToArray();
        Assert.Equal(
            expectedVariantKeys,
            pcfVariants.Select(VariantKey).Order(StringComparer.Ordinal));
        Assert.All(pcfVariants, permutation =>
        {
            AssertReferencePixelShader(permutation);
            Assert.Contains(
                permutation.Macros,
                macro => macro.Name == ShadowComparisonPcf12.ShaderMacroName && macro.Definition == "1");
        });

        // RenderingShaderCompilationTests compiles All, making these twelve inventory entries the
        // gate for both direct and instanced compact VS pairs and every PS under both shadow modes.
        Assert.Equal(12, ShaderPermutations.All.Count(IsStarfieldDiffuseLit));
    }

    [Fact]
    public void ShaderRetainsDiffuseOptionalNormalShadowAtmosphereAndFogOnly()
    {
        var shader = SourceContract.ReadShaderSource("reference.frag.hlsl");
        var input = SourceContract.Extract(
            shader,
            "struct StarfieldDiffuseLitPSInput",
            "// Reversed-Z [1,0] depth");
        var branch = SourceContract.Extract(
            shader,
            "#elif REFERENCE_STARFIELD_DIFFUSE_LIT\n",
            "#else\nfloat4 main(PSInput input)");

        Assert.Contains("float4 Position     : SV_Position;", input, StringComparison.Ordinal);
        Assert.Contains("float3 vWorldNormal : TEXCOORD0;", input, StringComparison.Ordinal);
        Assert.Contains("float2 vTexCoord    : TEXCOORD1;", input, StringComparison.Ordinal);
        Assert.Contains("float4 vVertexColor : TEXCOORD2;", input, StringComparison.Ordinal);
        Assert.Contains("float3 vTangent     : TEXCOORD3;", input, StringComparison.Ordinal);
        Assert.Contains("float3 vBitangent   : TEXCOORD4;", input, StringComparison.Ordinal);
        Assert.Contains("nointerpolation float4 vRenderState : TEXCOORD6;", input,
            StringComparison.Ordinal);
        Assert.Contains("nointerpolation float4 vTextureState : TEXCOORD7;", input,
            StringComparison.Ordinal);
        Assert.Contains("nointerpolation uint4 vTexIndices : TEXCOORD8;", input,
            StringComparison.Ordinal);
        Assert.Contains("float3 vWorldPos : TEXCOORD9;", input, StringComparison.Ordinal);
        Assert.Contains(
            "nointerpolation float4 vStarfieldMaterialColor : TEXCOORD10;",
            input,
            StringComparison.Ordinal);
        Assert.DoesNotContain("vSpecular", input, StringComparison.Ordinal);
        Assert.DoesNotContain("vEnvMap", input, StringComparison.Ordinal);
        Assert.DoesNotContain("vSpecularLodFade", input, StringComparison.Ordinal);
        // SF-LAYERS Part B: the stack index rides at TEXCOORD14 right after the material color, in the order both
        // vertex shaders declare it (D3D12 links the stages by register); the two includes close the family block.
        SourceContract.AssertOrder(
            input,
            "nointerpolation float4 vStarfieldMaterialColor : TEXCOORD10;",
            "nointerpolation float vStarfieldLayerStack : TEXCOORD14;",
            "#if REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED",
            "bool IsFrontFace : SV_IsFrontFace;",
            "#include \"starfield_layer_stack.hlsli\"",
            "#include \"starfield_layer_stack_draw.hlsli\"");
        Assert.Contains(
            "#include \"starfield_layer_stack.hlsli\"\n#include \"starfield_layer_stack_draw.hlsli\"\n#endif\n\n" +
            "// Reversed-Z [1,0] depth",
            shader,
            StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(shader, "#include \"starfield_layer_stack_draw.hlsli\""));
        SourceContract.AssertOrder(
            shader,
            "SamplerState sClampUV     : register(s6);",
            "#include \"starfield_layer_stack_draw.hlsli\"",
            "#elif REFERENCE_STARFIELD_DIFFUSE_LIT\nfloat4 main(StarfieldDiffuseLitPSInput input)");
        Assert.DoesNotContain("SF_LAYER_STACK_DRAW_EVALUATE_ONLY", shader, StringComparison.Ordinal);

        SourceContract.AssertOrder(
            branch,
            ".Sample(sDiffuse, input.vTexCoord);",
            "#if REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER",
            "float sampleAlpha = HasStarfieldOpacityMap(input.vTextureState.z)",
            "textures[NonUniformResourceIndex(input.vTexIndices.z)].Sample(sDiffuse, input.vTexCoord).r",
            ": saturate(sample.a);",
            "if (!(sampleAlpha > input.vAlphaState.x)) discard;",
            "float3 normal = normalize(input.vWorldNormal);",
            "#if REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED",
            "bool starfieldLayerStack = input.vStarfieldLayerStack > 0.5;",
            "if (starfieldLayerStack)",
            "stack = SfSampleStack((uint)round(input.vStarfieldLayerStack), input.vTexCoord, input.vVertexColor);",
            "mapN = stack.normal;",
            "else if (input.vRenderState.y > 0.5)",
            ".Sample(sNormalMap, input.vTexCoord);",
            "if (input.vTextureState.x > 0.5)",
            "mapN.xy *= input.vRenderState.z;",
            "if (applyMapN)",
            "if (tLenSq > 1e-6 && bLenSq > 1e-6)",
            "? ShadowFactor(input.vWorldPos)",
            "float3 shade = AtmosphereLight(",
            "float3 albedo = input.vTextureState.w == -2.0",
            "? lerp(sample.rgb, input.vStarfieldMaterialColor.rgb, input.vStarfieldMaterialColor.a)",
            ": input.vTextureState.w == -3.0",
            "? lerp(sample.rgb, input.vVertexColor.rgb, input.vVertexColor.a)",
            ": input.vTextureState.w == -5.0",
            "? sample.rgb * input.vStarfieldMaterialColor.rgb",
            ": input.vTextureState.w == -6.0",
            "? sample.rgb * input.vVertexColor.rgb",
            ": sample.rgb * input.vVertexColor.rgb;",
            "if (starfieldLayerStack)",
            "albedo = stack.albedo;",
            "float3 lit = albedo * shade;",
            "ApplyFog(lit, input.vWorldPos, 0.0)");
        Assert.DoesNotContain("min(lit, 1.0)", branch, StringComparison.Ordinal);
        Assert.Equal(3, SourceContract.CountOccurrences(branch, ".Sample("));
        // The stack's sampling lives in the include: the branch calls it once and never rescales its merged normal
        // (each layer's intensity is already in it), so today's HasBump scale stays the only one.
        Assert.Equal(1, SourceContract.CountOccurrences(branch, "SfSampleStack("));
        Assert.Equal(1, SourceContract.CountOccurrences(branch, "mapN.xy *= input.vRenderState.z;"));
        Assert.Equal(1, SourceContract.CountOccurrences(branch, "B = -B;"));
        // Vertex alpha must never scale the SAMPLE alpha in this branch — that is the FNV
        // behaviour this shader deliberately does not inherit. It IS used, by design, as the lerp
        // weight for the vTextureState.w == -3.0 vertex-colour route pinned in the order above,
        // so a blanket ban on the token would contradict that pin.
        Assert.DoesNotContain("sample.a * input.vVertexColor.a", branch, StringComparison.Ordinal);
        Assert.DoesNotContain("uClipPlane", branch, StringComparison.Ordinal);
        Assert.DoesNotContain("clip(", branch, StringComparison.Ordinal);

        foreach (var omittedTerm in new[]
                 {
                     "vSpecular",
                     "vEnvMap",
                     "vSpecularLodFade",
                     "specSample",
                     "specMask",
                     "specTerm",
                     "cubemaps[",
                     ".GetDimensions(",
                     ".SampleLevel(",
                     "pow(",
                     "reflect("
                 })
        {
            Assert.DoesNotContain(omittedTerm, branch, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void DirectVertexShaderPublishesTheSparseStarfieldColorUnionOnThePerDrawAbi()
    {
        var shader = SourceContract.ReadShaderSource("reference.vert.hlsl");
        var output = SourceContract.Extract(shader, "// The specialized PS inputs", "VSOutput main(");
        var main = SourceContract.Extract(shader, "VSOutput main(", "return o;\n}");

        Assert.Contains("#define REFERENCE_SPECIALIZED_DIRECT_VERTEX 1", output,
            StringComparison.Ordinal);
        Assert.Contains("#ifdef REFERENCE_STARFIELD_DIFFUSE_LIT", output,
            StringComparison.Ordinal);
        Assert.Contains(
            "nointerpolation float4 vStarfieldMaterialColor : TEXCOORD10;",
            output,
            StringComparison.Ordinal);
        Assert.Contains("#ifndef REFERENCE_SPECIALIZED_DIRECT_VERTEX", output,
            StringComparison.Ordinal);
        Assert.Contains("o.vStarfieldMaterialColor = uEffectFalloff;", main,
            StringComparison.Ordinal);
        Assert.DoesNotContain("SV_InstanceID", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("uInstanceWorlds", shader, StringComparison.Ordinal);
    }

    /// <summary>
    ///     SF-LAYERS Part B (item 23): both vertex shaders publish the layer stack index (the draw constant's
    ///     SoftParticle.y) inside the Starfield block right after the material color, at the TEXCOORD14 the compact
    ///     permutation leaves free (vSoftParticle is compiled out there), as the Starfield pixel input reads it. A
    ///     source contract in the default suite; the compiled registers are compared by
    ///     StarfieldLayerStackShaderTests (ShaderCompile).
    /// </summary>
    [Theory]
    [InlineData("reference.vert.hlsl", "#ifndef REFERENCE_SPECIALIZED_DIRECT_VERTEX")]
    [InlineData("reference_instanced.vert.hlsl", "#ifndef REFERENCE_SPECIALIZED_INSTANCED_VERTEX")]
    public void VertexShadersPublishTheLayerStackIndexBesideTheMaterialColor(string fileName, string compactGuard)
    {
        var shader = SourceContract.ReadShaderSource(fileName);
        var output = SourceContract.Extract(shader, "struct VSOutput", "VSOutput main(");
        var starfieldOutput = SourceContract.Extract(output, "#ifdef REFERENCE_STARFIELD_DIFFUSE_LIT\n", "#endif");
        var main = SourceContract.Extract(shader, "VSOutput main(", "return o;\n}");

        SourceContract.AssertOrder(
            starfieldOutput,
            "nointerpolation float4 vStarfieldMaterialColor : TEXCOORD10;",
            "nointerpolation float vStarfieldLayerStack : TEXCOORD14;");
        Assert.Equal(1, SourceContract.CountOccurrences(shader, "vStarfieldLayerStack : TEXCOORD14;"));
        Assert.Contains(compactGuard + "\n    nointerpolation float4 vSoftParticle  : TEXCOORD14;", output,
            StringComparison.Ordinal);
        Assert.Contains(
            "#ifdef REFERENCE_STARFIELD_DIFFUSE_LIT\n    o.vStarfieldMaterialColor = uEffectFalloff;\n" +
            "    o.vStarfieldLayerStack = uSoftParticle.y;\n#endif",
            main,
            StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(shader, "o.vStarfieldLayerStack = "));
    }

    /// <summary>Pins all Starfield specialization variants and their retained retirement without changing shader admission.</summary>
    [Fact]
    public void PipelineFactoryPublishesFourPsosAtomicallyAndExposesEveryVariant()
    {
        var source = D3D12Source("ReferencePipelineFactory12.cs");
        var create = SourceContract.Extract(
            source,
            "private void TryCreateStarfieldDiffuseLitPipelines(",
            "private void TryCreateDirectModernStandardOpaquePipelines(");
        var directCreate = SourceContract.Extract(
            source,
            "private void TryCreateDirectStarfieldDiffuseLitPipelines(",
            "private ID3D12PipelineState CreateShadowPipelineState(");
        var route = SourceContract.Extract(
            source,
            "public bool StarfieldDiffuseLitOpaqueAvailable",
            "/// <summary>Depth-only shadow-pass PSO");
        var retirement = SourceContract.Extract(
            source,
            "private RetiredResourceDisposal PrepareRetiredResources()",
            "private void VerifyAccess()");

        SourceContract.AssertOrder(
            source,
            "var shaderActivation = ModernStandardShaderActivationPolicy.Resolve(game, shaderOverride);",
            "StarfieldDiffuseLitRequested = shaderActivation.StarfieldDiffuseLitRequested;",
            "if (FalloutModernStandardRequested)",
            "TryCreateModernStandardOpaquePipelines();",
            "if (StarfieldDiffuseLitRequested)",
            "TryCreateStarfieldDiffuseLitPipelines();");
        Assert.Contains(
            "ReferencePipelineFactory12: opaque shader profile game={0} override={1}",
            source,
            StringComparison.Ordinal);
        Assert.Equal(6, SourceContract.CountOccurrences(
            create, $"new ShaderMacro(\"{FamilyMacro}\", \"1\")"));
        Assert.Equal(3, SourceContract.CountOccurrences(
            create, $"new ShaderMacro(\"{CutoutMacro}\", \"1\")"));
        Assert.Equal(2, SourceContract.CountOccurrences(
            create, $"new ShaderMacro(\"{DoubleSidedMacro}\", \"1\")"));
        Assert.Equal(2, SourceContract.CountOccurrences(
            create, "\"reference_instanced.vert.hlsl\", \"main\", \"vs_5_1\""));
        Assert.Contains("backVs, backPs, new ReferencePipelineRenderState12(\n                    DoubleSided: false", create, StringComparison.Ordinal);
        Assert.Contains("backVs, doublePs, new ReferencePipelineRenderState12(\n                    DoubleSided: true", create, StringComparison.Ordinal);
        Assert.Contains("cutoutVs, backCutoutPs, new ReferencePipelineRenderState12(\n                    DoubleSided: false", create,
            StringComparison.Ordinal);
        Assert.Contains("cutoutVs, doubleCutoutPs, new ReferencePipelineRenderState12(\n                    DoubleSided: true", create,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            create,
            "back = CreatePipelineState(",
            "doubleSided = CreatePipelineState(",
            "backCutout = CreatePipelineState(",
            "doubleCutout = CreatePipelineState(",
            "_starfieldDiffuseLitBackPso = back;",
            "_starfieldDiffuseLitDoublePso = doubleSided;",
            "_starfieldDiffuseLitBackCutoutPso = backCutout;",
            "_starfieldDiffuseLitDoubleCutoutPso = doubleCutout;",
            "published = true;",
            "finally",
            "if (!published && pipelineResources is not null)",
            "ReleaseUnpublishedPipelineFamily(pipelineResources);");
        Assert.Contains("catch (Exception ex) when (ex is not OutOfMemoryException)", create,
            StringComparison.Ordinal);

        Assert.Contains(
            "_starfieldDiffuseLitBackPso is not null &&\n" +
            "        _starfieldDiffuseLitDoublePso is not null &&\n" +
            "        _starfieldDiffuseLitBackCutoutPso is not null &&\n" +
            "        _starfieldDiffuseLitDoubleCutoutPso is not null;",
            route,
            StringComparison.Ordinal);
        Assert.Contains("(false, false) => _starfieldDiffuseLitBackPso", route,
            StringComparison.Ordinal);
        Assert.Contains("(false, true) => _starfieldDiffuseLitDoublePso", route,
            StringComparison.Ordinal);
        Assert.Contains("(true, false) => _starfieldDiffuseLitBackCutoutPso", route,
            StringComparison.Ordinal);
        Assert.Contains("(true, true) => _starfieldDiffuseLitDoubleCutoutPso", route,
            StringComparison.Ordinal);
        Assert.Contains("return pso is not null;", route, StringComparison.Ordinal);

        Assert.Contains(
            "DirectStarfieldDiffuseLitRequested = StarfieldDiffuseLitRequested;",
            source,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            source,
            "TryCreateStarfieldDiffuseLitPipelines();",
            "TryCreateDirectStarfieldDiffuseLitPipelines();");
        Assert.Equal(2, SourceContract.CountOccurrences(
            directCreate, "\"reference.vert.hlsl\", \"main\", \"vs_5_1\""));
        Assert.DoesNotContain("reference_instanced.vert.hlsl", directCreate, StringComparison.Ordinal);
        Assert.Equal(4, SourceContract.CountOccurrences(directCreate, "BlendAttachment: null"));
        Assert.Equal(4, SourceContract.CountOccurrences(directCreate, "DepthWriteEnabled: true"));
        Assert.DoesNotContain("AlphaToCoverage:", directCreate, StringComparison.Ordinal);
        Assert.DoesNotContain("Decal:", directCreate, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            directCreate,
            "back = CreatePipelineState(",
            "doubleSided = CreatePipelineState(",
            "backCutout = CreatePipelineState(",
            "doubleCutout = CreatePipelineState(",
            "_directStarfieldDiffuseLitBackPso = back;",
            "_directStarfieldDiffuseLitDoublePso = doubleSided;",
            "_directStarfieldDiffuseLitBackCutoutPso = backCutout;",
            "_directStarfieldDiffuseLitDoubleCutoutPso = doubleCutout;",
            "published = true;",
            "finally",
            "if (!published && pipelineResources is not null)",
            "ReleaseUnpublishedPipelineFamily(pipelineResources);");
        Assert.Contains("public bool DirectStarfieldDiffuseLitOpaqueAvailable =>", route,
            StringComparison.Ordinal);
        Assert.Contains("public bool TryGetDirectStarfieldDiffuseLitPso(", route,
            StringComparison.Ordinal);
        Assert.Contains("(false, false) => _directStarfieldDiffuseLitBackPso", route,
            StringComparison.Ordinal);
        Assert.Contains("(false, true) => _directStarfieldDiffuseLitDoublePso", route,
            StringComparison.Ordinal);
        Assert.Contains("(true, false) => _directStarfieldDiffuseLitBackCutoutPso", route,
            StringComparison.Ordinal);
        Assert.Contains("(true, true) => _directStarfieldDiffuseLitDoubleCutoutPso", route,
            StringComparison.Ordinal);

        Assert.Contains("_mirrorPsoMap[_starfieldDiffuseLitBackPso] = mirrorBack;", source,
            StringComparison.Ordinal);
        Assert.Contains("_mirrorPsoMap[_starfieldDiffuseLitDoublePso] = OpaqueDoublePso;", source,
            StringComparison.Ordinal);
        Assert.Contains("_mirrorPsoMap[_starfieldDiffuseLitBackCutoutPso] = mirrorBack;", source,
            StringComparison.Ordinal);
        Assert.Contains("_mirrorPsoMap[_starfieldDiffuseLitDoubleCutoutPso] = OpaqueDoublePso;", source,
            StringComparison.Ordinal);        SourceContract.AssertOrder(create, "pipelineResources = RetainPipelineFamily(4);", "CompileEmbeddedShader(");
        SourceContract.AssertOrder(directCreate, "pipelineResources = RetainPipelineFamily(4);", "CompileEmbeddedShader(");
        Assert.Contains("retired.Add(_pipelineFamilies[index],", retirement, StringComparison.Ordinal);
        Assert.DoesNotContain(".Dispose();", retirement, StringComparison.Ordinal);


    }

    [Fact]
    public void GameSpecificDefaultIsResolvedBeforePipelineCreationAndReportedByExistingTelemetry()
    {
        var factory = D3D12Source("ReferencePipelineFactory12.cs");
        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var livePipeline = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "App", "Controls", "WorldView3D",
            "WorldView3DControl.Pipeline.cs");
        var headless = SourceContract.ReadSource(
            "src", "BethesdaRendererProfiler", "NifHeadlessRenderer.cs");
        var environment = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "EnvironmentVariables.cs");

        Assert.Contains("GpuRootSignature12 rootSignature,\n        BethesdaGame game)", factory,
            StringComparison.Ordinal);
        SourceContract.AssertOrder(
            factory,
            "ModernStandardShaderActivationPolicy.Resolve(game, shaderOverride)",
            "if (FalloutModernStandardRequested)",
            "TryCreateModernStandardOpaquePipelines();",
            "if (StarfieldDiffuseLitRequested)",
            "TryCreateStarfieldDiffuseLitPipelines();",
            "_mirrorPsoMap = new Dictionary<ID3D12PipelineState, ID3D12PipelineState>");
        Assert.Contains("_pipelines = new ReferencePipelineFactory12(gpu, rootSignature, game);",
            renderer, StringComparison.Ordinal);
        var referenceInitialization = SourceContract.Extract(
            livePipeline,
            "private void TryInitReferencePipeline(",
            "internal string? TryResolveFallbackMeshPath(");
        SourceContract.AssertOrder(
            referenceInitialization,
            "var data = _data;",
            "if (data is null) return;",
            "_references = new BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceRenderer12(",
            "_deletionQueue12, data.Game,");
        Assert.Contains("gpu, recorder, ring, rootSig, heap, meshCache, deletion, game)", headless,
            StringComparison.Ordinal);
        Assert.Contains("ReferenceModernStandardShaderActive = _renderCache?.Game switch", renderer,
            StringComparison.Ordinal);
        Assert.Contains("BethesdaGame.Starfield => _pipelines.StarfieldDiffuseLitOpaqueAvailable",
            renderer, StringComparison.Ordinal);
        Assert.Contains("Starfield's diffuse-lit <c>.mat</c>", environment, StringComparison.Ordinal);
        Assert.Contains("exact \"0\" disables it", environment, StringComparison.Ordinal);
    }

    [Fact]
    public void SpecializedMainPsosCannotReachANonNeutralMirrorOrUndefinedHeadlessClipPlane()
    {
        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var mirrorReplay = SourceContract.Extract(
            renderer,
            "public bool RenderMirrorColor(",
            "public void Dispose()");
        var shadowReplay = SourceContract.Extract(
            renderer,
            "public bool RenderShadowDepth(",
            "public bool RenderMirrorColor(");
        var headless = SourceContract.ReadSource(
            "src", "BethesdaRendererProfiler", "NifHeadlessRenderer.cs");

        Assert.Contains("var pso = _pipelines.GetMirrorPso(draw.Pso);", mirrorReplay,
            StringComparison.Ordinal);
        Assert.Contains("? _pipelines.ShadowAlphaTestPso", shadowReplay,
            StringComparison.Ordinal);
        Assert.Contains(": _pipelines.ShadowOpaquePso", shadowReplay,
            StringComparison.Ordinal);

        Assert.Contains(
            "private const int AtmosphereClipPlaneFloat4Slot = AtmosphereConstantBufferLayout.ClipPlaneFloat4Slot;",
            headless,
            StringComparison.Ordinal);
        Assert.Contains(
            "private const int AtmosphereBytes = (int)AtmosphereConstantBufferLayout.ByteSize;",
            headless,
            StringComparison.Ordinal);
        Assert.Contains("cb[AtmosphereClipPlaneFloat4Slot * 4 + 3] = 1f;", headless,
            StringComparison.Ordinal);
        Assert.Contains("Put(AtmosphereClipPlaneFloat4Slot, 0f, 0f, 0f, 1f);", headless,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "const int atmosphereBytes = 10 * 16 + 4 * 64 + 4 * 16 + 6 * 16;",
            headless,
            StringComparison.Ordinal);
        Assert.Contains("case \"--game\": gameSpec = Next(args, ref i);", headless,
            StringComparison.Ordinal);
        Assert.Contains("value.Equals(\"FO76\", StringComparison.OrdinalIgnoreCase)", headless,
            StringComparison.Ordinal);
        Assert.Contains("new WorldRenderCache { Game = game }", headless,
            StringComparison.Ordinal);
        Assert.Contains("s.ReferenceModernStandardBatches", headless,
            StringComparison.Ordinal);
    }

    /// <summary>Pins opacity acquisitions to pre-registered rollback and the same owner retained by a published mesh.</summary>
    [Fact]
    public void OpacityTextureReferencesAreReleasedOnRollbackAndResidentMeshEviction()
    {
        var cache = D3D12Source("ReferenceMeshCache12.cs");
        var resources = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Gpu", "D3D12", "GpuMeshResources12.cs");
        var rollback = SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "Gpu", "D3D12", "GpuMeshMaterializationRollback12.cs");
        var residentMesh = D3D12Source("CachedNifMesh12.cs");
        var dispose = SourceContract.Extract(
            residentMesh,
            "public void Dispose()",
            "internal void ReleaseAfterRetirement()");

        SourceContract.AssertOrder(cache,
            "var resources = residencyResources ?? GpuMeshResources12.Begin(deletionQueue, geometryArena.Free, textureCache.Release);",
            "GpuTextureCache12.Entry? starfieldOpacity = null;",
            "starfieldOpacity = resources.AcquireTexture(() => ResolveTexture(sub.DecalOpacityTexturePath!));",
            "starfieldOpacity = resources.AcquireTexture(() => ResolveTexture(",
            "MaterialTexturePathResolver.BuildStarfieldOpacityMapRequest(",
            "StarfieldOpacity = starfieldOpacity",
            "var cached = new CachedNifMesh12(",
            "resources, deletionQueue,",
            "resources.Commit();");
        Assert.Contains("queue.EnqueueDispose(new GpuMeshMaterializationRollback12(resources));", resources,
            StringComparison.Ordinal);
        var acquire = SourceContract.Extract(resources,
            "internal GpuTextureCache12.Entry AcquireTexture(", "internal void Commit()");
        SourceContract.AssertOrder(acquire, "_cleanup.Add(", "_releaseTexture(entry);", "return entry = acquire();");
        Assert.Contains("public void Dispose() => resources.RollbackAfterRetirement();", rollback, StringComparison.Ordinal);
        Assert.Contains("if (!_committed) Dispose();", resources, StringComparison.Ordinal);
        Assert.Contains("_resources = resources;", residentMesh, StringComparison.Ordinal);
        SourceContract.AssertOrder(
            dispose,
            "if (_retirementQueued) return;",
            "_deletionQueue.EnqueueDispose(_resources);",
            "_retirementQueued = true;");
    }

    private static bool IsStarfieldDiffuseLit(ShaderPermutation permutation)
    {
        return permutation.Macros.Any(macro => macro.Name == FamilyMacro && macro.Definition == "1");
    }

    private static string VariantKey(ShaderPermutation permutation)
    {
        return string.Join(",", permutation.Macros
            .Where(macro => macro.Name != ShadowComparisonPcf12.ShaderMacroName)
            .Select(macro => macro.Name)
            .Order(StringComparer.Ordinal));
    }

    private static void AssertReferencePixelShader(ShaderPermutation permutation)
    {
        Assert.Equal("reference.frag.hlsl", permutation.File);
        Assert.Equal("main", permutation.EntryPoint);
        Assert.Equal("ps_5_1", permutation.Profile);
    }

    private static void AssertReferenceInstancedVertexShader(ShaderPermutation permutation)
    {
        Assert.Equal("reference_instanced.vert.hlsl", permutation.File);
        Assert.Equal("main", permutation.EntryPoint);
        Assert.Equal("vs_5_1", permutation.Profile);
    }

    private static void AssertReferenceDirectVertexShader(ShaderPermutation permutation)
    {
        Assert.Equal("reference.vert.hlsl", permutation.File);
        Assert.Equal("main", permutation.EntryPoint);
        Assert.Equal("vs_5_1", permutation.Profile);
    }

    private static string D3D12Source(string fileName)
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", fileName);
    }
}
