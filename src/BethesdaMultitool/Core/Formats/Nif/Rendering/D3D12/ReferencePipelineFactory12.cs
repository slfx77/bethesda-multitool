#if WINDOWS_GUI
using System.Diagnostics;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Abstractions;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using Vortice.DXGI;
using D12 = Vortice.Direct3D12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     Owns the GPU pipeline-state objects (PSOs) used by <see cref="ReferenceRenderer12" />:
///     compiles the reference shaders once, builds the two opaque (back-face / double-sided)
///     instanced PSOs up front, and lazily creates + caches blended PSOs keyed by blend mode.
///     This is a pure GPU-resource factory — it records no command-list work, so the renderer's
///     draw ordering is unaffected by the extraction.
/// </summary>
internal sealed class ReferencePipelineFactory12 : IDisposable
{
    private readonly GpuDevice12 _gpu;
    private readonly GpuRootSignature12 _rootSignature;

    // Blend shader routes. The shared reference pair is the always-active default route; a per-game
    // pair becomes a route that is active only while its shaders compiled, so the fallback stays
    // structural. Each route owns PSO caches SEPARATE from every other route's — the blend keys are
    // identical between routes, only the shaders differ, so one shared cache would hand back another
    // route's pipeline after the first draw. Adding per-game pair #2 = one more route field + one
    // more Set method.
    private readonly ShaderRoutePsos _sharedRoute;
    private readonly ShaderRoutePsos _grassRoute = new();

    // The INSTANCED + BLENDED grass route. Its shaders are the same per-game grass pair as
    // _grassRoute, compiled with GRASS_INSTANCED so the VS takes its world matrix from the t8
    // instance buffer instead of the head of b1. It exists because TES4 grass authors NiAlphaProperty
    // 0x12ED (blend AND test) — one bit different from FNV's 0x12EC — and blend is forced with no
    // policy layer, so the whole carpet was stuck on the per-draw path at roughly one draw, one
    // 256-byte ring allocation and three full list re-scans per blade. Nothing about the PSO itself
    // is new: blend and instancing are argument values on the same CreatePipelineState, over the same
    // root signature and the same input layout.
    private readonly ShaderRoutePsos _instancedGrassBlendRoute = new();

    // The INSTANCED grass route. Separate from _grassRoute because the ABIs differ: _grassRoute
    // serves blended per-draw PSOs (world matrix from the per-draw CB) while these shaders take
    // SV_InstanceID + the t8 instance buffer. Built lazily because the profile is only known once a
    // game loads, which is after this constructor runs.
    private GameShaderPair _instancedGrassProfile;
    private bool _instancedGrassCompileAttempted;
    private ID3D12PipelineState? _grassOpaqueBackPso;
    private ID3D12PipelineState? _grassOpaqueDoublePso;
    private ID3D12PipelineState? _grassOpaqueBackA2CPso;
    private ID3D12PipelineState? _grassOpaqueDoubleA2CPso;

    // Exact-quality A/B: only a fail-closed classifier can select these PSOs. They are optional
    // resources so a compile/driver rejection leaves every batch on the established uber shader.
    private ID3D12PipelineState? _modernStandardBackPso;
    private ID3D12PipelineState? _modernStandardBackCutoutPso;
    private ID3D12PipelineState? _modernStandardDoubleCutoutPso;
    private ID3D12PipelineState? _starfieldDiffuseLitBackPso;
    private ID3D12PipelineState? _starfieldDiffuseLitDoublePso;
    private ID3D12PipelineState? _starfieldDiffuseLitBackCutoutPso;
    private ID3D12PipelineState? _starfieldDiffuseLitDoubleCutoutPso;
    // Native Mesh/NPC viewer twins use reference.vert.hlsl's per-draw b1 world matrix. They cannot
    // alias the established instanced family: its VS reads SV_InstanceID + t8 and has a different
    // stage/input ABI even though the compact pixel signatures are identical.
    private ID3D12PipelineState? _directModernStandardBackPso;
    private ID3D12PipelineState? _directModernStandardBackCutoutPso;
    private ID3D12PipelineState? _directModernStandardDoubleCutoutPso;
    private ID3D12PipelineState? _directStarfieldDiffuseLitBackPso;
    private ID3D12PipelineState? _directStarfieldDiffuseLitDoublePso;
    private ID3D12PipelineState? _directStarfieldDiffuseLitBackCutoutPso;
    private ID3D12PipelineState? _directStarfieldDiffuseLitDoubleCutoutPso;
    private ID3D12PipelineState? _directClassicSkinBackPso;
    private ID3D12PipelineState? _directClassicSkinDoublePso;
    private ReadOnlyMemory<byte>? _directClassicSkinVertexShader;
    private ID3D12PipelineState? _directClassicSkinFactorOneBackPso;
    private ID3D12PipelineState? _directClassicSkinFactorOneDoublePso;
    private readonly Dictionary<(bool DoubleSided, bool FactorOne), ID3D12PipelineState> _independentSkinPipelines = [];
    private ID3D12PipelineState? _oblivionEyePso;

    // A throwing COM/shader call in this constructor prevents the session from ever receiving the
    // factory instance, so its ordinary Dispose path cannot run. Every PSO created while this bag is
    // active is transaction-owned; a successful constructor commits the bag to the fields below,
    // while a failure releases the partial graph in reverse creation order.
    private readonly PipelineConstructionTransaction? _constructionTransaction = new();
    private readonly HashSet<ID3D12PipelineState> _ownedMirrorPsos =
        new(ReferenceEqualityComparer.Instance);

    // DXBC precompilation removes FXC from startup, but CreateGraphicsPipelineState can still ask
    // the display driver to compile/link a hardware pipeline. Keep that cost separate from shader
    // lookup and scene materialization: native-viewer captures have shown multi-minute gaps after
    // the final shipped-DXBC hit, while ordinary profiler starts complete this same factory in a
    // few milliseconds. These counters also cover lazy blend/grass PSOs created after startup.
    private int _psoCreationCount;
    private double _psoCreationMilliseconds;
    private double _maxPsoCreationMilliseconds;

    private bool _disposed;

    public ReferencePipelineFactory12(
        GpuDevice12 gpu,
        GpuRootSignature12 rootSignature,
        BethesdaGame game)
    {
        var constructionStarted = Stopwatch.GetTimestamp();
        var constructionSucceeded = false;
        _gpu = gpu;
        _rootSignature = rootSignature;
        try
        {
        var shaderOverride =
            EnvironmentVariables.Get(EnvironmentVariables.Viewer.ReferenceModernStandardShader);
        var shaderActivation = ModernStandardShaderActivationPolicy.Resolve(game, shaderOverride);
        FalloutModernStandardRequested = shaderActivation.FalloutModernStandardRequested;
        StarfieldDiffuseLitRequested = shaderActivation.StarfieldDiffuseLitRequested;
        DirectModernStandardOpaqueRequested = FalloutModernStandardRequested;
        DirectStarfieldDiffuseLitRequested = StarfieldDiffuseLitRequested;
        DirectClassicSkinRequested = game == BethesdaGame.Oblivion;

        var blendedVsBytecode = CompileEmbeddedShader("reference.vert.hlsl", "main", "vs_5_1");
        var instancedVsBytecode = CompileEmbeddedShader("reference_instanced.vert.hlsl", "main", "vs_5_1");
        var psBytecode = CompileEmbeddedShader("reference.frag.hlsl", "main", "ps_5_1");
        _sharedRoute = new ShaderRoutePsos(blendedVsBytecode, psBytecode);
        var basePsoGroup = BeginPsoGroup("base-opaque", game);
        // Standalone Bethesda scenes carry one authored world transform per mesh part rather than
        // thousands of repeated placements. Reuse the established per-draw vertex ABI for their
        // opaque path instead of manufacturing one-element instance buffers in the viewer.
        DirectOpaqueBackPso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: false, blendAttachment: null,
            depthWriteEnabled: true);
        DirectOpaqueDoublePso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: true, blendAttachment: null,
            depthWriteEnabled: true);
        DirectOpaqueBackDecalPso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: false, blendAttachment: null,
            depthWriteEnabled: true, decal: true);
        DirectOpaqueDoubleDecalPso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: true, blendAttachment: null,
            depthWriteEnabled: true, decal: true);
        DirectOpaqueBackNoDepthPso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: false, blendAttachment: null,
            depthWriteEnabled: false, depthTestEnabled: false);
        DirectOpaqueDoubleNoDepthPso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: true, blendAttachment: null,
            depthWriteEnabled: false, depthTestEnabled: false);
        DirectOpaqueBackDecalNoDepthPso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: false, blendAttachment: null,
            depthWriteEnabled: false, decal: true, depthTestEnabled: false);
        DirectOpaqueDoubleDecalNoDepthPso = CreatePipelineState(
            blendedVsBytecode, psBytecode, doubleSided: true, blendAttachment: null,
            depthWriteEnabled: false, decal: true, depthTestEnabled: false);
        OpaqueBackPso = CreatePipelineState(instancedVsBytecode, psBytecode, doubleSided: false, blendAttachment: null,
            depthWriteEnabled: true);
        OpaqueDoublePso = CreatePipelineState(instancedVsBytecode, psBytecode, doubleSided: true, blendAttachment: null,
            depthWriteEnabled: true);
        OpaqueBackDecalPso = CreatePipelineState(instancedVsBytecode, psBytecode, doubleSided: false,
            blendAttachment: null, depthWriteEnabled: true, decal: true);
        OpaqueDoubleDecalPso = CreatePipelineState(instancedVsBytecode, psBytecode, doubleSided: true,
            blendAttachment: null, depthWriteEnabled: true, decal: true);
        CompletePsoGroup("base-opaque", game, basePsoGroup);

        if (FalloutModernStandardRequested)
        {
            var specializationPsoGroup = BeginPsoGroup("fallout-specializations", game);
            TryCreateModernStandardOpaquePipelines();
            TryCreateDirectModernStandardOpaquePipelines();
            CompletePsoGroup("fallout-specializations", game, specializationPsoGroup);
        }
        if (StarfieldDiffuseLitRequested)
        {
            var specializationPsoGroup = BeginPsoGroup("starfield-specializations", game);
            TryCreateStarfieldDiffuseLitPipelines();
            TryCreateDirectStarfieldDiffuseLitPipelines();
            CompletePsoGroup("starfield-specializations", game, specializationPsoGroup);
        }
        if (DirectClassicSkinRequested)
        {
            var specializationPsoGroup = BeginPsoGroup("classic-skin-specialization", game);
            TryCreateDirectClassicSkinPipelines();
            CompletePsoGroup("classic-skin-specialization", game, specializationPsoGroup);
        }

        BethesdaMultitool.Core.Diagnostics.Logger.Instance.Info(
            "ReferencePipelineFactory12: opaque shader profile game={0} override={1} " +
            "falloutRequested={2} falloutAvailable={3} falloutDirectAvailable={4} " +
            "starfieldRequested={5} starfieldAvailable={6} starfieldDirectAvailable={7} " +
            "classicSkinRequested={8} classicSkinDirectAvailable={9}.",
            game,
            shaderOverride ?? "<unset>",
            FalloutModernStandardRequested,
            ModernStandardOpaqueAvailable,
            DirectModernStandardOpaqueAvailable,
            StarfieldDiffuseLitRequested,
            StarfieldDiffuseLitOpaqueAvailable,
            DirectStarfieldDiffuseLitOpaqueAvailable,
            DirectClassicSkinRequested,
            DirectClassicSkinAvailable);

        // Grass cutouts and native-viewer hair/brow/lash: alpha-to-coverage variants (engine
        // mechanism — BSRenderState::SetAlphaToCoverageEnable) so MSAA converts authored alpha
        // into per-sample coverage instead of stacking transparent cards. The direct viewer set
        // retains the full culling/decal/depth-test matrix; the placed-world set keeps its existing
        // two variants. When the scene is single-sampled all A2C properties alias the corresponding
        // plain PSOs. The viewer detects that case and explicitly routes native A2C through blend.
        AlphaToCoverageAvailable = _gpu.SceneSampleCount > 1;
        if (AlphaToCoverageAvailable)
        {
            var a2cPsBytecode = CompileEmbeddedShader("reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("ALPHA_TO_COVERAGE", "1"));
            var alphaToCoveragePsoGroup = BeginPsoGroup("alpha-to-coverage", game);
            DirectOpaqueBackA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: false,
                blendAttachment: null, depthWriteEnabled: true, alphaToCoverage: true);
            DirectOpaqueDoubleA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: true,
                blendAttachment: null, depthWriteEnabled: true, alphaToCoverage: true);
            DirectOpaqueBackDecalA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: false,
                blendAttachment: null, depthWriteEnabled: true, decal: true, alphaToCoverage: true);
            DirectOpaqueDoubleDecalA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: true,
                blendAttachment: null, depthWriteEnabled: true, decal: true, alphaToCoverage: true);
            DirectOpaqueBackNoDepthA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: false,
                blendAttachment: null, depthWriteEnabled: true, alphaToCoverage: true,
                depthTestEnabled: false);
            DirectOpaqueDoubleNoDepthA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: true,
                blendAttachment: null, depthWriteEnabled: true, alphaToCoverage: true,
                depthTestEnabled: false);
            DirectOpaqueBackDecalNoDepthA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: false,
                blendAttachment: null, depthWriteEnabled: true, decal: true, alphaToCoverage: true,
                depthTestEnabled: false);
            DirectOpaqueDoubleDecalNoDepthA2CPso = CreatePipelineState(
                blendedVsBytecode, a2cPsBytecode, doubleSided: true,
                blendAttachment: null, depthWriteEnabled: true, decal: true, alphaToCoverage: true,
                depthTestEnabled: false);
            OpaqueBackA2CPso = CreatePipelineState(instancedVsBytecode, a2cPsBytecode, doubleSided: false,
                blendAttachment: null, depthWriteEnabled: true, alphaToCoverage: true);
            OpaqueDoubleA2CPso = CreatePipelineState(instancedVsBytecode, a2cPsBytecode, doubleSided: true,
                blendAttachment: null, depthWriteEnabled: true, alphaToCoverage: true);
            CompletePsoGroup("alpha-to-coverage", game, alphaToCoveragePsoGroup);
        }
        else
        {
            DirectOpaqueBackA2CPso = DirectOpaqueBackPso;
            DirectOpaqueDoubleA2CPso = DirectOpaqueDoublePso;
            DirectOpaqueBackDecalA2CPso = DirectOpaqueBackDecalPso;
            DirectOpaqueDoubleDecalA2CPso = DirectOpaqueDoubleDecalPso;
            DirectOpaqueBackNoDepthA2CPso = DirectOpaqueBackNoDepthPso;
            DirectOpaqueDoubleNoDepthA2CPso = DirectOpaqueDoubleNoDepthPso;
            DirectOpaqueBackDecalNoDepthA2CPso = DirectOpaqueBackDecalNoDepthPso;
            DirectOpaqueDoubleDecalNoDepthA2CPso = DirectOpaqueDoubleDecalNoDepthPso;
            OpaqueBackA2CPso = OpaqueBackPso;
            OpaqueDoubleA2CPso = OpaqueDoublePso;
        }

        // Sun-shadow depth pass: the instanced VS replayed against the light's viewProj into a
        // depth-only target — compiled as the SHADOW_CARD_LIGHT_FACING variant, whose extended b0
        // carries a light-perpendicular leaf-card basis (camera-facing cards can be edge-on to the
        // sun and cast nothing). Opaque batches need no pixel shader at all; alpha-tested batches
        // (foliage/leaf cards) run a minimal PS that discards the transparent cutout texels.
        var shadowVsBytecode = CompileEmbeddedShader("reference_instanced.vert.hlsl", "main", "vs_5_1",
            new ShaderMacro("SHADOW_CARD_LIGHT_FACING", "1"));
        var shadowPsBytecode = CompileEmbeddedShader("shadow.frag.hlsl", "main", "ps_5_1");
        var shadowPsoGroup = BeginPsoGroup("shadow", game);
        ShadowOpaquePso = CreateShadowPipelineState(shadowVsBytecode, psBytecode: null);
        ShadowAlphaTestPso = CreateShadowPipelineState(shadowVsBytecode, shadowPsBytecode);
        CompletePsoGroup("shadow", game, shadowPsoGroup);

        // Mirror-winding twins for the water-reflection color replay: only the BACK-CULLED opaque
        // PSOs need one (a mirrored viewProj flips screen-space winding); CullMode.None PSOs are
        // winding-agnostic and map to themselves. Decals are excluded from the replay entirely.
        var mirrorPsoGroup = BeginPsoGroup("mirror", game);
        var mirrorBack = CreatePipelineState(instancedVsBytecode, psBytecode, doubleSided: false,
            blendAttachment: null, depthWriteEnabled: true, mirrorWinding: true);
        _ownedMirrorPsos.Add(mirrorBack);
        _mirrorPsoMap = new Dictionary<ID3D12PipelineState, ID3D12PipelineState>
        {
            [OpaqueBackPso] = mirrorBack,
        };
        // Mirror capture is deliberately kept on the established uber shader. Its per-draw state
        // is identical, while the generic twins already encode the winding/clip-plane contract.
        if (_modernStandardBackPso is not null)
        {
            _mirrorPsoMap[_modernStandardBackPso] = mirrorBack;
        }
        if (_modernStandardBackCutoutPso is not null)
        {
            _mirrorPsoMap[_modernStandardBackCutoutPso] = mirrorBack;
        }
        if (_modernStandardDoubleCutoutPso is not null)
        {
            _mirrorPsoMap[_modernStandardDoubleCutoutPso] = OpaqueDoublePso;
        }
        if (_starfieldDiffuseLitBackPso is not null)
        {
            _mirrorPsoMap[_starfieldDiffuseLitBackPso] = mirrorBack;
        }
        if (_starfieldDiffuseLitDoublePso is not null)
        {
            _mirrorPsoMap[_starfieldDiffuseLitDoublePso] = OpaqueDoublePso;
        }
        if (_starfieldDiffuseLitBackCutoutPso is not null)
        {
            _mirrorPsoMap[_starfieldDiffuseLitBackCutoutPso] = mirrorBack;
        }
        if (_starfieldDiffuseLitDoubleCutoutPso is not null)
        {
            _mirrorPsoMap[_starfieldDiffuseLitDoubleCutoutPso] = OpaqueDoublePso;
        }
        if (AlphaToCoverageAvailable && !ReferenceEquals(OpaqueBackA2CPso, OpaqueBackPso))
        {
            var a2cPsBytecodeMirror = CompileEmbeddedShader("reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("ALPHA_TO_COVERAGE", "1"));
            var mirrorA2C = CreatePipelineState(instancedVsBytecode,
                a2cPsBytecodeMirror, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true, alphaToCoverage: true, mirrorWinding: true);
            _ownedMirrorPsos.Add(mirrorA2C);
            _mirrorPsoMap[OpaqueBackA2CPso] = mirrorA2C;
        }
        CompletePsoGroup("mirror", game, mirrorPsoGroup);

        _constructionTransaction!.Commit();
        _constructionTransaction = null;
        constructionSucceeded = true;
        }
        catch
        {
            _constructionTransaction?.Dispose();
            _constructionTransaction = null;
            throw;
        }
        finally
        {
            var totalMilliseconds = Stopwatch.GetElapsedTime(constructionStarted).TotalMilliseconds;
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Info(
                "ReferencePipelineFactory12: construction timing game={0} outcome={1} total={2:F2} ms " +
                "driverPso={3:F2} ms count={4} maxSingle={5:F2} ms.",
                game,
                constructionSucceeded ? "ready" : "failed",
                totalMilliseconds,
                _psoCreationMilliseconds,
                _psoCreationCount,
                _maxPsoCreationMilliseconds);
            RendererProfilerTrace.Event("d3d12-reference-pso-construction", new Dictionary<string, object?>
            {
                ["game"] = game.ToString(),
                ["outcome"] = constructionSucceeded ? "ready" : "failed",
                ["totalMilliseconds"] = totalMilliseconds,
                ["psoCreationMilliseconds"] = _psoCreationMilliseconds,
                ["psoCreationCount"] = _psoCreationCount,
                ["maxSinglePsoMilliseconds"] = _maxPsoCreationMilliseconds,
            });
        }
    }

    // Original opaque PSO -> winding-flipped twin for the mirrored reflection replay.
    private readonly Dictionary<ID3D12PipelineState, ID3D12PipelineState> _mirrorPsoMap;

    /// <summary>The winding-flipped twin of <paramref name="original" /> for a mirrored view, or
    /// the original itself when it is winding-agnostic (double-sided / CullMode.None).</summary>
    public ID3D12PipelineState GetMirrorPso(ID3D12PipelineState original) =>
        _mirrorPsoMap.TryGetValue(original, out var mirror) ? mirror : original;

    /// <summary>Instanced opaque PSO with back-face culling (single-sided submeshes).</summary>
    public ID3D12PipelineState OpaqueBackPso { get; }

    /// <summary>Instanced opaque PSO with no culling (double-sided submeshes).</summary>
    public ID3D12PipelineState OpaqueDoublePso { get; }

    /// <summary>Depth-biased variant of <see cref="OpaqueBackPso" /> for decal overlay submeshes.</summary>
    public ID3D12PipelineState OpaqueBackDecalPso { get; }

    /// <summary>Depth-biased variant of <see cref="OpaqueDoublePso" /> for decal overlay submeshes.</summary>
    public ID3D12PipelineState OpaqueDoubleDecalPso { get; }

    /// <summary>Non-instanced opaque PSOs sharing the reference per-draw b1 ABI. These are used by
    /// the native Mesh/NPC viewer, whose scene parts already have distinct authored transforms.</summary>
    public ID3D12PipelineState DirectOpaqueBackPso { get; }

    public ID3D12PipelineState DirectOpaqueDoublePso { get; }

    public ID3D12PipelineState DirectOpaqueBackDecalPso { get; }

    public ID3D12PipelineState DirectOpaqueDoubleDecalPso { get; }

    public ID3D12PipelineState DirectOpaqueBackNoDepthPso { get; }

    public ID3D12PipelineState DirectOpaqueDoubleNoDepthPso { get; }

    public ID3D12PipelineState DirectOpaqueBackDecalNoDepthPso { get; }

    public ID3D12PipelineState DirectOpaqueDoubleDecalNoDepthPso { get; }

    /// <summary>Non-instanced depth-writing A2C variants for native viewer hair/brow/lash geometry.</summary>
    public ID3D12PipelineState DirectOpaqueBackA2CPso { get; }

    public ID3D12PipelineState DirectOpaqueDoubleA2CPso { get; }

    public ID3D12PipelineState DirectOpaqueBackDecalA2CPso { get; }

    public ID3D12PipelineState DirectOpaqueDoubleDecalA2CPso { get; }

    public ID3D12PipelineState DirectOpaqueBackNoDepthA2CPso { get; }

    public ID3D12PipelineState DirectOpaqueDoubleNoDepthA2CPso { get; }

    public ID3D12PipelineState DirectOpaqueBackDecalNoDepthA2CPso { get; }

    public ID3D12PipelineState DirectOpaqueDoubleDecalNoDepthA2CPso { get; }

    public ID3D12PipelineState GetDirectAlphaToCoveragePipeline(
        bool doubleSided,
        bool decal,
        bool depthTestOff = false) =>
        (doubleSided, decal, depthTestOff) switch
        {
            (true, true, true) => DirectOpaqueDoubleDecalNoDepthA2CPso,
            (true, false, true) => DirectOpaqueDoubleNoDepthA2CPso,
            (false, true, true) => DirectOpaqueBackDecalNoDepthA2CPso,
            (false, false, true) => DirectOpaqueBackNoDepthA2CPso,
            (true, true, false) => DirectOpaqueDoubleDecalA2CPso,
            (true, false, false) => DirectOpaqueDoubleA2CPso,
            (false, true, false) => DirectOpaqueBackDecalA2CPso,
            _ => DirectOpaqueBackA2CPso,
        };

    public ID3D12PipelineState GetDirectOpaquePipeline(
        bool doubleSided,
        bool decal,
        bool depthTestOff = false) =>
        (doubleSided, decal, depthTestOff) switch
        {
            (true, true, true) => DirectOpaqueDoubleDecalNoDepthPso,
            (true, false, true) => DirectOpaqueDoubleNoDepthPso,
            (false, true, true) => DirectOpaqueBackDecalNoDepthPso,
            (false, false, true) => DirectOpaqueBackNoDepthPso,
            (true, true, false) => DirectOpaqueDoubleDecalPso,
            (true, false, false) => DirectOpaqueDoublePso,
            (false, true, false) => DirectOpaqueBackDecalPso,
            _ => DirectOpaqueBackPso,
        };

    /// <summary>True when the scene target is multisampled and the A2C PSOs are distinct variants;
    /// false = <see cref="OpaqueBackA2CPso" />/<see cref="OpaqueDoubleA2CPso" /> alias the plain PSOs.</summary>
    public bool AlphaToCoverageAvailable { get; }

    /// <summary>Alpha-to-coverage variant of <see cref="OpaqueBackPso" /> (grass cutout edges).</summary>
    public ID3D12PipelineState OpaqueBackA2CPso { get; }

    /// <summary>Alpha-to-coverage variant of <see cref="OpaqueDoublePso" /> (grass cutout edges).</summary>
    public ID3D12PipelineState OpaqueDoubleA2CPso { get; }

    /// <summary>Effective Fallout 4/76 opt-in resolved when this game-specific factory was built.</summary>
    public bool FalloutModernStandardRequested { get; }

    /// <summary>Effective Starfield default/override resolved when this game-specific factory was built.</summary>
    public bool StarfieldDiffuseLitRequested { get; }

    /// <summary>Whether the native direct-viewer Fallout specialization was requested. This is an
    /// explicit API (rather than making viewer integration infer it from the instanced family).</summary>
    public bool DirectModernStandardOpaqueRequested { get; }

    /// <summary>Whether the native direct-viewer Starfield specialization was requested.</summary>
    public bool DirectStarfieldDiffuseLitRequested { get; }

    /// <summary>Whether this game owns Oblivion's native direct-viewer SKIN2000 specialization.</summary>
    public bool DirectClassicSkinRequested { get; }

    /// <summary>True only when the A/B was requested and all three specialized PSOs were created.</summary>
    public bool ModernStandardOpaqueAvailable =>
        _modernStandardBackPso is not null &&
        _modernStandardBackCutoutPso is not null &&
        _modernStandardDoubleCutoutPso is not null;

    /// <summary>Resolves a classifier-approved specialized PSO; false preserves the uber path.</summary>
    public bool TryGetModernStandardOpaquePso(
        ModernStandardOpaqueShaderVariant variant,
        out ID3D12PipelineState? pso)
    {
        pso = variant switch
        {
            ModernStandardOpaqueShaderVariant.SingleSidedOpaque => _modernStandardBackPso,
            ModernStandardOpaqueShaderVariant.SingleSidedGreaterCutout => _modernStandardBackCutoutPso,
            ModernStandardOpaqueShaderVariant.DoubleSidedGreaterCutout => _modernStandardDoubleCutoutPso,
            _ => null
        };
        return pso is not null;
    }

    /// <summary>True only when all four fail-soft Starfield diffuse-lit PSOs were created.</summary>
    public bool StarfieldDiffuseLitOpaqueAvailable =>
        _starfieldDiffuseLitBackPso is not null &&
        _starfieldDiffuseLitDoublePso is not null &&
        _starfieldDiffuseLitBackCutoutPso is not null &&
        _starfieldDiffuseLitDoubleCutoutPso is not null;

    /// <summary>Resolves a future policy-approved Starfield variant; false preserves the uber path.</summary>
    public bool TryGetStarfieldDiffuseLitPso(
        bool alphaGreater,
        bool doubleSided,
        out ID3D12PipelineState? pso)
    {
        pso = (alphaGreater, doubleSided) switch
        {
            (false, false) => _starfieldDiffuseLitBackPso,
            (false, true) => _starfieldDiffuseLitDoublePso,
            (true, false) => _starfieldDiffuseLitBackCutoutPso,
            (true, true) => _starfieldDiffuseLitDoubleCutoutPso
        };
        return pso is not null;
    }

    /// <summary>True only when all three ordinary depth-writing, non-blended direct Fallout PSOs
    /// were published as one family.</summary>
    public bool DirectModernStandardOpaqueAvailable =>
        _directModernStandardBackPso is not null &&
        _directModernStandardBackCutoutPso is not null &&
        _directModernStandardDoubleCutoutPso is not null;

    /// <summary>Resolves a classifier-approved native-viewer Fallout PSO. Unsupported variants and
    /// a family compile failure return false so the caller can keep the direct uber shader.</summary>
    public bool TryGetDirectModernStandardOpaquePso(
        ModernStandardOpaqueShaderVariant variant,
        out ID3D12PipelineState? pso)
    {
        pso = variant switch
        {
            ModernStandardOpaqueShaderVariant.SingleSidedOpaque => _directModernStandardBackPso,
            ModernStandardOpaqueShaderVariant.SingleSidedGreaterCutout => _directModernStandardBackCutoutPso,
            ModernStandardOpaqueShaderVariant.DoubleSidedGreaterCutout => _directModernStandardDoubleCutoutPso,
            _ => null
        };
        return pso is not null;
    }

    /// <summary>True only when all four ordinary depth-writing, non-blended direct Starfield PSOs
    /// were published as one family.</summary>
    public bool DirectStarfieldDiffuseLitOpaqueAvailable =>
        _directStarfieldDiffuseLitBackPso is not null &&
        _directStarfieldDiffuseLitDoublePso is not null &&
        _directStarfieldDiffuseLitBackCutoutPso is not null &&
        _directStarfieldDiffuseLitDoubleCutoutPso is not null;

    /// <summary>Resolves a policy-approved native-viewer Starfield PSO; false keeps the direct uber
    /// shader without ever crossing into the instanced VS ABI.</summary>
    public bool TryGetDirectStarfieldDiffuseLitPso(
        bool alphaGreater,
        bool doubleSided,
        out ID3D12PipelineState? pso)
    {
        pso = (alphaGreater, doubleSided) switch
        {
            (false, false) => _directStarfieldDiffuseLitBackPso,
            (false, true) => _directStarfieldDiffuseLitDoublePso,
            (true, false) => _directStarfieldDiffuseLitBackCutoutPso,
            (true, true) => _directStarfieldDiffuseLitDoubleCutoutPso
        };
        return pso is not null;
    }

    /// <summary>True only when both culling forms of the native Oblivion SKIN2000 PSO exist.</summary>
    public bool DirectClassicSkinAvailable =>
        _directClassicSkinBackPso is not null &&
        _directClassicSkinDoublePso is not null;

    /// <summary>
    ///     Resolves an <c>IsFaceGen</c>-approved native-viewer classic-skin PSO. Failure is explicit
    ///     so the caller can retain the generic material shader without a partial family.
    /// </summary>
    public bool TryGetDirectClassicSkinPso(
        bool doubleSided,
        out ID3D12PipelineState? pso)
    {
        pso = doubleSided
            ? _directClassicSkinDoublePso
            : _directClassicSkinBackPso;
        return pso is not null;
    }

    /// <summary>
    ///     Lazily resolves the explicitly requested diagnostic. Ordinary sessions never call this
    ///     method. Its PSOs are separate cache entries; creation failure propagates to the requesting
    ///     session instead of silently substituting an ordinary image for the diagnostic.
    /// </summary>
    public ID3D12PipelineState GetDirectClassicSkinFactorOnePso(bool doubleSided)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!DirectClassicSkinRequested || !DirectClassicSkinAvailable ||
            _directClassicSkinVertexShader is null)
        {
            throw new InvalidOperationException(
                "The skin factor-one diagnostic requires the complete Oblivion classic-skin pair.");
        }

        if (_directClassicSkinFactorOneBackPso is null || _directClassicSkinFactorOneDoublePso is null)
        {
            CreateDirectClassicSkinFactorOnePipelines(_directClassicSkinVertexShader.Value);
        }

        return (doubleSided ? _directClassicSkinFactorOneDoublePso : _directClassicSkinFactorOneBackPso)
            ?? throw new InvalidOperationException("The skin factor-one diagnostic pipeline is unavailable.");
    }

    /// <summary>Exact ordinary skin vertex/PSO state with the requested independent-albedo pixel entry.</summary>
    internal ID3D12PipelineState GetDirectClassicSkinIndependentPso(bool doubleSided, bool factorOne)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (!DirectClassicSkinRequested || !DirectClassicSkinAvailable || _directClassicSkinVertexShader is null)
            throw new InvalidOperationException("Independent skin sampling requires the complete Oblivion skin pipeline.");
        var key = (doubleSided, factorOne);
        if (_independentSkinPipelines.TryGetValue(key, out var existing)) return existing;
        var pixelShader = CompileEmbeddedShader(
            factorOne ? "reference_classic_skin_independent_factor_one.frag.hlsl" : "reference_classic_skin_independent.frag.hlsl",
            factorOne ? "mainIndependentFactorOne" : "mainIndependent", "ps_5_1");
        var pipeline = CreatePipelineState(_directClassicSkinVertexShader.Value, pixelShader, doubleSided,
            blendAttachment: null, depthWriteEnabled: true);
        try { _independentSkinPipelines.Add(key, pipeline); }
        catch { pipeline.Dispose(); throw; }
        return pipeline;
    }

    /// <summary>Ordinary TES4 eye overlay: ONE/ONE, depth test on, no depth write or stencil.</summary>
    internal ID3D12PipelineState GetOblivionEyePso()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (_oblivionEyePso is not null) return _oblivionEyePso;
        var vertexShader = CompileEmbeddedShader("reference_oblivion_eye.vert.hlsl", "main", "vs_5_1");
        var pixelShader = CompileEmbeddedShader("reference_oblivion_eye.frag.hlsl", "main", "ps_5_1");
        var blend = new D12.RenderTargetBlendDescription
        {
            BlendEnable = true,
            SourceBlend = D12.Blend.One,
            DestinationBlend = D12.Blend.One,
            BlendOperation = D12.BlendOperation.Add,
            SourceBlendAlpha = D12.Blend.One,
            DestinationBlendAlpha = D12.Blend.One,
            BlendOperationAlpha = D12.BlendOperation.Add,
            RenderTargetWriteMask = D12.ColorWriteEnable.All
        };
        _oblivionEyePso = CreatePipelineState(vertexShader, pixelShader, doubleSided: false,
            blendAttachment: blend, depthWriteEnabled: false);
        return _oblivionEyePso;
    }

    /// <summary>Depth-only shadow-pass PSO for opaque batches (instanced VS, no pixel shader).</summary>
    public ID3D12PipelineState ShadowOpaquePso { get; }

    /// <summary>Depth-only shadow-pass PSO for alpha-tested batches (cutout discard PS).</summary>
    public ID3D12PipelineState ShadowAlphaTestPso { get; }

    /// <summary>
    ///     Selects the per-game grass shader pair for the loaded game, compiling it on first use.
    ///     Call once per ESM load, before any draw. A no-op when the profile is unchanged, and
    ///     FAIL-SOFT: a compile failure logs and reverts to the shared shaders rather than throwing,
    ///     because the caller's catch would take down the entire reference pipeline (and with it every
    ///     placed object) over one game's grass.
    /// </summary>
    public void SetGrassShaderProfile(GameShaderPair profile) =>
        _grassRoute.Set(profile, nameof(ReferencePipelineFactory12) + " grass route");

    /// <summary>True when a per-game grass pair compiled and is available to <c>grassRoute</c> callers.</summary>
    public bool GrassShaderAvailable => _grassRoute.Active;

    /// <summary>
    ///     Selects the per-game grass pair for the INSTANCED + BLENDED route, compiling its VS with
    ///     GRASS_INSTANCED. Call once per ESM load, before any draw; FAIL-SOFT like every other route,
    ///     so a compile failure just leaves <see cref="InstancedBlendGrassShaderAvailable" /> false and
    ///     the renderer keeps grass on the per-draw path.
    /// </summary>
    public void SetInstancedBlendGrassShaderProfile(GameShaderPair profile) =>
        _instancedGrassBlendRoute.Set(
            profile,
            nameof(ReferencePipelineFactory12) + " instanced blended grass route",
            [new ShaderMacro("GRASS_INSTANCED", "1")]);

    /// <summary>True when the instanced+blended grass pair compiled. The renderer MUST consult this
    /// before routing grass to the batch path — the two paths need different vertex shaders, so
    /// batching grass without this would draw it through a VS reading the wrong cbuffer layout.</summary>
    public bool InstancedBlendGrassShaderAvailable => _instancedGrassBlendRoute.Active;

    /// <summary>
    ///     Selects the per-game INSTANCED grass pair (the opaque cutout route FO3/FNV grass draws
    ///     through). Call once per ESM load, before any draw. Compilation is deferred to the first
    ///     grass draw and is FAIL-SOFT: on failure the shared instanced PSOs are used instead.
    /// </summary>
    public void SetInstancedGrassShaderProfile(GameShaderPair profile)
    {
        if (profile.Equals(_instancedGrassProfile)) return;

        DisposeInstancedGrassPipelines();
        _instancedGrassProfile = profile;
        _instancedGrassCompileAttempted = false;
    }

    /// <summary>True when the per-game instanced grass pair compiled and its PSOs are live.</summary>
    public bool InstancedGrassShaderAvailable => EnsureInstancedGrassPipelines();

    /// <summary>
    ///     The PSO for an alpha-tested grass cutout submesh: the per-game instanced grass pair when
    ///     one is available, else the shared A2C pipelines this route has always used. Both grass
    ///     draw sites call this so the batch key (which includes the PSO) stays coherent.
    /// </summary>
    public ID3D12PipelineState GetGrassCutoutPso(bool doubleSided)
    {
        if (EnsureInstancedGrassPipelines())
        {
            return doubleSided ? _grassOpaqueDoubleA2CPso! : _grassOpaqueBackA2CPso!;
        }

        return doubleSided ? OpaqueDoubleA2CPso : OpaqueBackA2CPso;
    }

    private bool EnsureInstancedGrassPipelines()
    {
        if (_grassOpaqueBackA2CPso is not null) return true;
        if (_instancedGrassCompileAttempted || !_instancedGrassProfile.Enabled) return false;

        _instancedGrassCompileAttempted = true;
        var plain = _instancedGrassProfile.TryCompile(
            nameof(ReferencePipelineFactory12) + " instanced grass route", [], []);
        if (plain is not ({ } vs, { } ps)) return false;

        _grassOpaqueBackPso = CreatePipelineState(vs, ps, doubleSided: false, blendAttachment: null,
            depthWriteEnabled: true);
        _grassOpaqueDoublePso = CreatePipelineState(vs, ps, doubleSided: true, blendAttachment: null,
            depthWriteEnabled: true);

        if (!AlphaToCoverageAvailable)
        {
            // Single-sampled scene: A2C aliases the plain variants exactly as the shared PSOs do,
            // so grass keeps its per-game shader when MSAA is off instead of silently reverting.
            _grassOpaqueBackA2CPso = _grassOpaqueBackPso;
            _grassOpaqueDoubleA2CPso = _grassOpaqueDoublePso;
            return true;
        }

        var a2c = _instancedGrassProfile.TryCompile(
            nameof(ReferencePipelineFactory12) + " instanced grass A2C route",
            [],
            [new ShaderMacro("ALPHA_TO_COVERAGE", "1")]);
        if (a2c is not (_, { } a2cPs))
        {
            DisposeInstancedGrassPipelines();
            return false;
        }

        _grassOpaqueBackA2CPso = CreatePipelineState(vs, a2cPs, doubleSided: false, blendAttachment: null,
            depthWriteEnabled: true, alphaToCoverage: true);
        _grassOpaqueDoubleA2CPso = CreatePipelineState(vs, a2cPs, doubleSided: true, blendAttachment: null,
            depthWriteEnabled: true, alphaToCoverage: true);
        return true;
    }

    private void DisposeInstancedGrassPipelines()
    {
        // A2C aliases the plain PSOs when the scene is single-sampled — dispose each object once.
        if (!ReferenceEquals(_grassOpaqueBackA2CPso, _grassOpaqueBackPso))
        {
            _grassOpaqueBackA2CPso?.Dispose();
        }

        if (!ReferenceEquals(_grassOpaqueDoubleA2CPso, _grassOpaqueDoublePso))
        {
            _grassOpaqueDoubleA2CPso?.Dispose();
        }

        _grassOpaqueBackPso?.Dispose();
        _grassOpaqueDoublePso?.Dispose();
        _grassOpaqueBackA2CPso = null;
        _grassOpaqueDoubleA2CPso = null;
        _grassOpaqueBackPso = null;
        _grassOpaqueDoublePso = null;
    }

    public ID3D12PipelineState GetBlendPipeline(
        byte srcBlendMode, byte dstBlendMode, bool doubleSided, bool decal = false, bool grassRoute = false,
        bool depthTestOff = false, bool instancedGrass = false)
    {
        var route = SelectBlendRoute(grassRoute, instancedGrass);
        return route.GetOrCreate(
            new BlendPipelineKey(srcBlendMode, dstBlendMode, doubleSided, decal, depthTestOff),
            depthWrite: false,
            (self: this, srcBlendMode, dstBlendMode, doubleSided, decal, depthTestOff),
            static (s, vs, ps) => s.self.CreateBlendPipelineState(
                vs, ps, s.srcBlendMode, s.dstBlendMode, s.doubleSided, s.decal, depthWriteEnabled: false,
                depthTestEnabled: !s.depthTestOff));
    }

    /// <summary>
    ///     Depth-WRITING variant of <see cref="GetBlendPipeline" />: the same alpha blend, but it also
    ///     writes depth. Used for effects-folder foliage the engine marks ZBuffer_Write (e.g. NVSeaPlant02).
    ///     The renderer draws these inline BEFORE the water pass so the water surface occludes them from
    ///     above — which a no-depth blend (drawn after water) can't do.
    /// </summary>
    public ID3D12PipelineState GetBlendDepthWritePipeline(byte srcBlendMode, byte dstBlendMode, bool doubleSided,
        bool decal = false, bool grassRoute = false, bool depthTestOff = false, bool instancedGrass = false)
    {
        var route = SelectBlendRoute(grassRoute, instancedGrass);
        return route.GetOrCreate(
            new BlendPipelineKey(srcBlendMode, dstBlendMode, doubleSided, decal, depthTestOff),
            depthWrite: true,
            (self: this, srcBlendMode, dstBlendMode, doubleSided, decal, depthTestOff),
            static (s, vs, ps) => s.self.CreateBlendPipelineState(
                vs, ps, s.srcBlendMode, s.dstBlendMode, s.doubleSided, s.decal, depthWriteEnabled: true,
                depthTestEnabled: !s.depthTestOff));
    }

    /// <summary>
    ///     Picks the shader route a blended draw compiles against. The instanced arm wins over the
    ///     per-draw grass arm because the two differ in the b1 LAYOUT the vertex shader reads, not
    ///     merely in lighting — handing an instanced batch a per-draw grass PSO would read the world
    ///     matrix out of AlphaState. Both fall back to the shared route when unavailable, so the
    ///     fallback stays structural and no call site branches.
    /// </summary>
    private ShaderRoutePsos SelectBlendRoute(bool grassRoute, bool instancedGrass)
    {
        if (!grassRoute) return _sharedRoute;
        if (instancedGrass) return InstancedBlendGrassShaderAvailable ? _instancedGrassBlendRoute : _sharedRoute;
        return GrassShaderAvailable ? _grassRoute : _sharedRoute;
    }

    /// <summary>
    ///     The alpha-blend PSO recipe shared by both blend getters and every shader route: the
    ///     authored src/dst colour blend, One/Max alpha accumulation, and the standard depth/decal
    ///     handling from <see cref="CreatePipelineState" />.
    /// </summary>
    private ID3D12PipelineState CreateBlendPipelineState(
        ReadOnlyMemory<byte> vsBytecode, ReadOnlyMemory<byte> psBytecode, byte srcBlendMode, byte dstBlendMode, bool doubleSided,
        bool decal, bool depthWriteEnabled, bool depthTestEnabled = true)
    {
        var rtBlend = new D12.RenderTargetBlendDescription
        {
            BlendEnable = true,
            SourceBlend = NifD3D12BlendMapper.ResolveBlendFactor(srcBlendMode),
            DestinationBlend = NifD3D12BlendMapper.ResolveBlendFactor(dstBlendMode),
            BlendOperation = D12.BlendOperation.Add,
            SourceBlendAlpha = D12.Blend.One,
            DestinationBlendAlpha = D12.Blend.One,
            BlendOperationAlpha = D12.BlendOperation.Max,
            RenderTargetWriteMask = D12.ColorWriteEnable.All
        };

        return CreatePipelineState(
            vsBytecode, psBytecode, doubleSided, rtBlend, depthWriteEnabled, decal,
            depthTestEnabled: depthTestEnabled);
    }

    /// <summary>Creates a reference-material pipeline using borrowed read-only shaders and explicit render state.</summary>
    /// <returns>An owned native pipeline; shader memory is borrowed only during creation.</returns>
    private ID3D12PipelineState CreatePipelineState(
        ReadOnlyMemory<byte> vsBytecode,
        ReadOnlyMemory<byte> psBytecode,
        bool doubleSided,
        D12.RenderTargetBlendDescription? blendAttachment,
        bool depthWriteEnabled,
        bool decal = false,
        bool alphaToCoverage = false,
        bool depthTestEnabled = true,
        bool mirrorWinding = false)
    {
        var rasterizer = new D12.RasterizerDescription
        {
            FillMode = D12.FillMode.Solid,
            CullMode = doubleSided ? D12.CullMode.None : D12.CullMode.Back,
            // A mirrored (negative-determinant) viewProj flips triangle orientation in screen
            // space; the water-reflection replay uses winding-flipped twins of the back-culled
            // opaque PSOs so single-sided geometry keeps its front faces in the mirror.
            FrontCounterClockwise = !mirrorWinding,
            DepthClipEnable = true,
            // Antialias triangle edges on the multisampled scene RT (no-op when scene isn't MSAA).
            MultisampleEnable = _gpu.SceneSampleCount > 1,
        };

        if (decal)
        {
            // Decal overlays are authored coplanar with their backing surface; bias them TOWARD the
            // camera so they win the depth tie. Reversed-Z (GreaterEqual, near→1) means "closer" is a
            // LARGER depth value, so the bias is positive. Small relative to the navmesh overlay's
            // 2000/2.0 — a decal must only clear its own backing wall, not float over nearby props.
            rasterizer.DepthBias = 64;
            rasterizer.DepthBiasClamp = 0f;
            rasterizer.SlopeScaledDepthBias = 1f;
        }

        var depth = new D12.DepthStencilDescription
        {
            // NoLighting "zbuffer test" Shader Flags bit 31 CLEAR ⇒ test OFF (engine-honored for
            // the NoLighting family only; every other route passes the default true).
            DepthEnable = depthTestEnabled,
            DepthWriteMask = depthWriteEnabled ? D12.DepthWriteMask.All : D12.DepthWriteMask.Zero,
            DepthFunc = ComparisonFunction.GreaterEqual, // reversed-Z (near→1, far→0); depth clear = 0
            StencilEnable = false,
        };

        var blend = new D12.BlendDescription
        {
            AlphaToCoverageEnable = alphaToCoverage,
            IndependentBlendEnable = false,
        };
        blend.RenderTarget[0] = blendAttachment ?? new D12.RenderTargetBlendDescription
        {
            BlendEnable = false,
            SourceBlend = D12.Blend.One,
            DestinationBlend = D12.Blend.Zero,
            BlendOperation = D12.BlendOperation.Add,
            SourceBlendAlpha = D12.Blend.One,
            DestinationBlendAlpha = D12.Blend.Zero,
            BlendOperationAlpha = D12.BlendOperation.Add,
            RenderTargetWriteMask = D12.ColorWriteEnable.All,
        };

        var psoDesc = new GraphicsPipelineStateDescription
        {
            RootSignature = _rootSignature.RootSignature,
            VertexShader = vsBytecode,
            PixelShader = psBytecode,
            BlendState = blend,
            RasterizerState = rasterizer,
            DepthStencilState = depth,
            InputLayout = new InputLayoutDescription(GpuMeshBufferFactory12.InputElements),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = new[] { Gpu.D3D12.GpuSceneFormats.SceneColor },
            DepthStencilFormat = Format.D32_Float,
            SampleDescription = new SampleDescription((uint)_gpu.SceneSampleCount, 0),
            SampleMask = uint.MaxValue,
        };
        var psoStarted = Stopwatch.GetTimestamp();
        var succeeded = false;
        try
        {
            var pipeline = TrackConstructionPipeline(_gpu.Device.CreateGraphicsPipelineState(psoDesc));
            succeeded = true;
            return pipeline;
        }
        finally
        {
            RecordPsoCreation("graphics", psoStarted, succeeded);
        }
    }

    private void TryCreateDirectClassicSkinPipelines()
    {
        ID3D12PipelineState? back = null;
        ID3D12PipelineState? doubleSided = null;
        try
        {
            // Only the TES4 FaceGen direct PSO receives the recovered centroid light/eye varyings.
            // The generic, FNV, modern and instanced vertex permutations retain their existing ABI.
            var vertexShader = CompileEmbeddedShader(
                "reference.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_OBLIVION_CLASSIC_SKIN", "1"));
            var pixelShader = CompileEmbeddedShader(
                "reference_classic_skin.frag.hlsl", "main", "ps_5_1");

            back = CreatePipelineState(
                vertexShader, pixelShader, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleSided = CreatePipelineState(
                vertexShader, pixelShader, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);

            _directClassicSkinBackPso = back;
            _directClassicSkinDoublePso = doubleSided;
            _directClassicSkinVertexShader = vertexShader;
            back = null;
            doubleSided = null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
                "ReferencePipelineFactory12: direct classic-skin SKIN2000 specialization disabled: {0}",
                ex.Message);
        }
        finally
        {
            DisposeAbandonedConstructionPipeline(ref doubleSided);
            DisposeAbandonedConstructionPipeline(ref back);
        }
    }

    /// <summary>Creates both culling variants of the classic-skin factor-one diagnostic from cached vertex bytecode.</summary>
    /// <param name="vertexShader">Read-only vertex bytecode borrowed during native pipeline creation.</param>
    private void CreateDirectClassicSkinFactorOnePipelines(ReadOnlyMemory<byte> vertexShader)
    {
        ID3D12PipelineState? back = null;
        ID3D12PipelineState? doubleSided = null;
        try
        {
            // Reuse the exact ordinary SKIN vertex bytecode and all ordinary PSO state. Only the
            // separately inventoried pixel entry replaces the final RGB lighting factor with one.
            var pixelShader = CompileEmbeddedShader(
                "reference_classic_skin_factor_one.frag.hlsl", "mainFactorOne", "ps_5_1");
            back = CreatePipelineState(
                vertexShader, pixelShader, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleSided = CreatePipelineState(
                vertexShader, pixelShader, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);
            _directClassicSkinFactorOneBackPso = back;
            _directClassicSkinFactorOneDoublePso = doubleSided;
            back = null;
            doubleSided = null;
        }
        finally
        {
            DisposeAbandonedConstructionPipeline(ref doubleSided);
            DisposeAbandonedConstructionPipeline(ref back);
        }
    }

    private void TryCreateModernStandardOpaquePipelines()
    {
        ID3D12PipelineState? back = null;
        ID3D12PipelineState? backCutout = null;
        ID3D12PipelineState? doubleCutout = null;
        try
        {
            // FXC assigns physical stage-link registers densely. Compile the instanced VS with
            // the same family/alpha axes as its PS so their sparse TEXCOORD semantics land on
            // identical hardware registers; a generic VS cannot link to these compact PS inputs.
            var backVs = CompileEmbeddedShader(
                "reference_instanced.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"));
            var cutoutVs = CompileEmbeddedShader(
                "reference_instanced.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_ALPHA_GREATER", "1"));
            var backPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"));
            var backCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_ALPHA_GREATER", "1"));
            var doubleCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_ALPHA_GREATER", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_DOUBLE_SIDED", "1"));

            back = CreatePipelineState(
                backVs, backPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            backCutout = CreatePipelineState(
                cutoutVs, backCutoutPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleCutout = CreatePipelineState(
                cutoutVs, doubleCutoutPs, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);

            _modernStandardBackPso = back;
            _modernStandardBackCutoutPso = backCutout;
            _modernStandardDoubleCutoutPso = doubleCutout;
            back = null;
            backCutout = null;
            doubleCutout = null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
                "ReferencePipelineFactory12: modern-standard opaque specialization disabled: {0}",
                ex.Message);
        }
        finally
        {
            DisposeAbandonedConstructionPipeline(ref doubleCutout);
            DisposeAbandonedConstructionPipeline(ref backCutout);
            DisposeAbandonedConstructionPipeline(ref back);
        }
    }

    private void TryCreateStarfieldDiffuseLitPipelines()
    {
        ID3D12PipelineState? back = null;
        ID3D12PipelineState? doubleSided = null;
        ID3D12PipelineState? backCutout = null;
        ID3D12PipelineState? doubleCutout = null;
        try
        {
            var backVs = CompileEmbeddedShader(
                "reference_instanced.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"));
            var cutoutVs = CompileEmbeddedShader(
                "reference_instanced.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1"));
            var backPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"));
            var doublePs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED", "1"));
            var backCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1"));
            var doubleCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED", "1"));

            back = CreatePipelineState(
                backVs, backPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleSided = CreatePipelineState(
                backVs, doublePs, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);
            backCutout = CreatePipelineState(
                cutoutVs, backCutoutPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleCutout = CreatePipelineState(
                cutoutVs, doubleCutoutPs, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);

            _starfieldDiffuseLitBackPso = back;
            _starfieldDiffuseLitDoublePso = doubleSided;
            _starfieldDiffuseLitBackCutoutPso = backCutout;
            _starfieldDiffuseLitDoubleCutoutPso = doubleCutout;
            back = null;
            doubleSided = null;
            backCutout = null;
            doubleCutout = null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
                "ReferencePipelineFactory12: Starfield diffuse-lit specialization disabled: {0}",
                ex.Message);
        }
        finally
        {
            DisposeAbandonedConstructionPipeline(ref doubleCutout);
            DisposeAbandonedConstructionPipeline(ref backCutout);
            DisposeAbandonedConstructionPipeline(ref doubleSided);
            DisposeAbandonedConstructionPipeline(ref back);
        }
    }

    private void TryCreateDirectModernStandardOpaquePipelines()
    {
        ID3D12PipelineState? back = null;
        ID3D12PipelineState? backCutout = null;
        ID3D12PipelineState? doubleCutout = null;
        try
        {
            // Compile the per-draw VS with the same family/alpha macros as the compact PS. This is
            // deliberately reference.vert.hlsl, never an alias of the t8/SV_InstanceID ABI.
            var backVs = CompileEmbeddedShader(
                "reference.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"));
            var cutoutVs = CompileEmbeddedShader(
                "reference.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_ALPHA_GREATER", "1"));
            var backPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"));
            var backCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_ALPHA_GREATER", "1"));
            var doubleCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_MODERN_STANDARD", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_ALPHA_GREATER", "1"),
                new ShaderMacro("REFERENCE_MODERN_STANDARD_DOUBLE_SIDED", "1"));

            back = CreatePipelineState(
                backVs, backPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            backCutout = CreatePipelineState(
                cutoutVs, backCutoutPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleCutout = CreatePipelineState(
                cutoutVs, doubleCutoutPs, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);

            // Publish only after the complete direct family exists. A partially-created family is
            // never observable, and its tracked PSOs are synchronously abandoned in finally.
            _directModernStandardBackPso = back;
            _directModernStandardBackCutoutPso = backCutout;
            _directModernStandardDoubleCutoutPso = doubleCutout;
            back = null;
            backCutout = null;
            doubleCutout = null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
                "ReferencePipelineFactory12: direct modern-standard opaque specialization disabled: {0}",
                ex.Message);
        }
        finally
        {
            DisposeAbandonedConstructionPipeline(ref doubleCutout);
            DisposeAbandonedConstructionPipeline(ref backCutout);
            DisposeAbandonedConstructionPipeline(ref back);
        }
    }

    private void TryCreateDirectStarfieldDiffuseLitPipelines()
    {
        ID3D12PipelineState? back = null;
        ID3D12PipelineState? doubleSided = null;
        ID3D12PipelineState? backCutout = null;
        ID3D12PipelineState? doubleCutout = null;
        try
        {
            var backVs = CompileEmbeddedShader(
                "reference.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"));
            var cutoutVs = CompileEmbeddedShader(
                "reference.vert.hlsl", "main", "vs_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1"));
            var backPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"));
            var doublePs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED", "1"));
            var backCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1"));
            var doubleCutoutPs = CompileEmbeddedShader(
                "reference.frag.hlsl", "main", "ps_5_1",
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_ALPHA_GREATER", "1"),
                new ShaderMacro("REFERENCE_STARFIELD_DIFFUSE_LIT_DOUBLE_SIDED", "1"));

            back = CreatePipelineState(
                backVs, backPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleSided = CreatePipelineState(
                backVs, doublePs, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);
            backCutout = CreatePipelineState(
                cutoutVs, backCutoutPs, doubleSided: false, blendAttachment: null,
                depthWriteEnabled: true);
            doubleCutout = CreatePipelineState(
                cutoutVs, doubleCutoutPs, doubleSided: true, blendAttachment: null,
                depthWriteEnabled: true);

            _directStarfieldDiffuseLitBackPso = back;
            _directStarfieldDiffuseLitDoublePso = doubleSided;
            _directStarfieldDiffuseLitBackCutoutPso = backCutout;
            _directStarfieldDiffuseLitDoubleCutoutPso = doubleCutout;
            back = null;
            doubleSided = null;
            backCutout = null;
            doubleCutout = null;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
                "ReferencePipelineFactory12: direct Starfield diffuse-lit specialization disabled: {0}",
                ex.Message);
        }
        finally
        {
            DisposeAbandonedConstructionPipeline(ref doubleCutout);
            DisposeAbandonedConstructionPipeline(ref backCutout);
            DisposeAbandonedConstructionPipeline(ref doubleSided);
            DisposeAbandonedConstructionPipeline(ref back);
        }
    }

    /// <summary>
    ///     Depth-only PSO for the sun-shadow pass: no render targets, single-sample D32 depth
    ///     (the shadow map is never MSAA regardless of the scene's sample count), no culling
    ///     (single-sided planes must still occlude from the light's side), and a NEGATIVE
    ///     rasterizer depth bias — reversed-Z stores larger values nearer the light, so pushing
    ///     the stored depth away from the light (the acne fix) means biasing it SMALLER.
    /// </summary>
    private ID3D12PipelineState CreateShadowPipelineState(ReadOnlyMemory<byte> vsBytecode, ReadOnlyMemory<byte>? psBytecode)
    {
        var rasterizer = new D12.RasterizerDescription
        {
            FillMode = D12.FillMode.Solid,
            CullMode = D12.CullMode.None,
            FrontCounterClockwise = true,
            DepthClipEnable = true,
            DepthBias = -1000,
            DepthBiasClamp = 0f,
            SlopeScaledDepthBias = -2f,
        };

        var depth = new D12.DepthStencilDescription
        {
            DepthEnable = true,
            DepthWriteMask = D12.DepthWriteMask.All,
            DepthFunc = ComparisonFunction.GreaterEqual, // reversed-Z, same as the scene PSOs
            StencilEnable = false,
        };

        var psoDesc = new GraphicsPipelineStateDescription
        {
            RootSignature = _rootSignature.RootSignature,
            VertexShader = vsBytecode,
            PixelShader = psBytecode ?? ReadOnlyMemory<byte>.Empty,
            BlendState = D12.BlendDescription.Opaque,
            RasterizerState = rasterizer,
            DepthStencilState = depth,
            InputLayout = new InputLayoutDescription(GpuMeshBufferFactory12.InputElements),
            PrimitiveTopologyType = PrimitiveTopologyType.Triangle,
            RenderTargetFormats = Array.Empty<Format>(),
            DepthStencilFormat = Format.D32_Float,
            SampleDescription = new SampleDescription(1, 0),
            SampleMask = uint.MaxValue,
        };
        var psoStarted = Stopwatch.GetTimestamp();
        var succeeded = false;
        try
        {
            var pipeline = TrackConstructionPipeline(_gpu.Device.CreateGraphicsPipelineState(psoDesc));
            succeeded = true;
            return pipeline;
        }
        finally
        {
            RecordPsoCreation("shadow", psoStarted, succeeded);
        }
    }

    private (int Count, double Milliseconds, long Timestamp) BeginPsoGroup(
        string group,
        BethesdaGame game)
    {
        BethesdaMultitool.Core.Diagnostics.Logger.Instance.Debug(
            "ReferencePipelineFactory12: driver PSO group started game={0} group={1}.",
            game,
            group);
        return (_psoCreationCount, _psoCreationMilliseconds, Stopwatch.GetTimestamp());
    }

    private void CompletePsoGroup(
        string group,
        BethesdaGame game,
        (int Count, double Milliseconds, long Timestamp) before)
    {
        var count = _psoCreationCount - before.Count;
        var psoMilliseconds = _psoCreationMilliseconds - before.Milliseconds;
        var wallMilliseconds = Stopwatch.GetElapsedTime(before.Timestamp).TotalMilliseconds;
        BethesdaMultitool.Core.Diagnostics.Logger.Instance.Debug(
            "ReferencePipelineFactory12: driver PSO group completed game={0} group={1} " +
            "count={2} driverPso={3:F2} ms wall={4:F2} ms.",
            game,
            group,
            count,
            psoMilliseconds,
            wallMilliseconds);
        RendererProfilerTrace.Event("d3d12-reference-pso-group", new Dictionary<string, object?>
        {
            ["game"] = game.ToString(),
            ["group"] = group,
            ["psoCreationCount"] = count,
            ["psoCreationMilliseconds"] = psoMilliseconds,
            ["wallMilliseconds"] = wallMilliseconds,
        });
    }

    private void RecordPsoCreation(string kind, long started, bool succeeded)
    {
        var elapsedMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        _psoCreationCount++;
        _psoCreationMilliseconds += elapsedMilliseconds;
        _maxPsoCreationMilliseconds = Math.Max(_maxPsoCreationMilliseconds, elapsedMilliseconds);

        // Keep routine startup quiet. A single call above this threshold is already several frames
        // and is exactly the driver-side stall that a shipped DXBC pack cannot eliminate.
        if (elapsedMilliseconds < 100d)
        {
            return;
        }

        BethesdaMultitool.Core.Diagnostics.Logger.Instance.Warn(
            "ReferencePipelineFactory12: slow driver PSO call kind={0} outcome={1} elapsed={2:F2} ms.",
            kind,
            succeeded ? "ready" : "failed",
            elapsedMilliseconds);
        RendererProfilerTrace.Event("d3d12-reference-pso-slow", new Dictionary<string, object?>
        {
            ["kind"] = kind,
            ["outcome"] = succeeded ? "ready" : "failed",
            ["elapsedMilliseconds"] = elapsedMilliseconds,
        });
    }

    private ID3D12PipelineState TrackConstructionPipeline(ID3D12PipelineState pipeline)
    {
        _constructionTransaction?.Track(pipeline);
        return pipeline;
    }

    private void DisposeAbandonedConstructionPipeline(ref ID3D12PipelineState? pipeline)
    {
        if (pipeline is null)
        {
            return;
        }

        _constructionTransaction?.Forget(pipeline);
        pipeline.Dispose();
        pipeline = null;
    }

    /// <summary>Gets an embedded shader permutation through the application cache and Shared compiler.</summary>
    /// <param name="name">Embedded shader file name.</param>
    /// <param name="entryPoint">HLSL entry point.</param>
    /// <param name="profile">Native compiler target profile.</param>
    /// <param name="macros">Definitions selecting the shader permutation.</param>
    /// <returns>Read-only cached DXBC passed directly to native pipeline creation without a payload copy.</returns>
    private static ReadOnlyMemory<byte> CompileEmbeddedShader(
        string name, string entryPoint, string profile, params ShaderMacro[] macros) =>
        GpuShaderCompiler12.Compile(name, entryPoint, profile, macros);

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _sharedRoute.DisposeAll();
        _grassRoute.DisposeAll();
        _instancedGrassBlendRoute.DisposeAll();
        DisposeInstancedGrassPipelines();
        foreach (var mirror in _ownedMirrorPsos)
        {
            mirror.Dispose();
        }
        _ownedMirrorPsos.Clear();
        _directClassicSkinFactorOneDoublePso?.Dispose();
        foreach (var pipeline in _independentSkinPipelines.Values) pipeline.Dispose();
        _independentSkinPipelines.Clear();
        _oblivionEyePso?.Dispose();
        _oblivionEyePso = null;
        _directClassicSkinFactorOneBackPso?.Dispose();
        _directClassicSkinVertexShader = null;
        _directClassicSkinDoublePso?.Dispose();
        _directClassicSkinBackPso?.Dispose();
        _directStarfieldDiffuseLitDoubleCutoutPso?.Dispose();
        _directStarfieldDiffuseLitBackCutoutPso?.Dispose();
        _directStarfieldDiffuseLitDoublePso?.Dispose();
        _directStarfieldDiffuseLitBackPso?.Dispose();
        _directModernStandardDoubleCutoutPso?.Dispose();
        _directModernStandardBackCutoutPso?.Dispose();
        _directModernStandardBackPso?.Dispose();
        _starfieldDiffuseLitDoubleCutoutPso?.Dispose();
        _starfieldDiffuseLitBackCutoutPso?.Dispose();
        _starfieldDiffuseLitDoublePso?.Dispose();
        _starfieldDiffuseLitBackPso?.Dispose();
        _modernStandardDoubleCutoutPso?.Dispose();
        _modernStandardBackCutoutPso?.Dispose();
        _modernStandardBackPso?.Dispose();
        ShadowAlphaTestPso.Dispose();
        ShadowOpaquePso.Dispose();
        if (AlphaToCoverageAvailable)
        {
            // Distinct variants only — when MSAA is off these alias the plain opaque PSOs below.
            OpaqueDoubleA2CPso.Dispose();
            OpaqueBackA2CPso.Dispose();
            DirectOpaqueDoubleA2CPso.Dispose();
            DirectOpaqueBackA2CPso.Dispose();
            DirectOpaqueDoubleDecalA2CPso.Dispose();
            DirectOpaqueBackDecalA2CPso.Dispose();
            DirectOpaqueDoubleNoDepthA2CPso.Dispose();
            DirectOpaqueBackNoDepthA2CPso.Dispose();
            DirectOpaqueDoubleDecalNoDepthA2CPso.Dispose();
            DirectOpaqueBackDecalNoDepthA2CPso.Dispose();
        }
        OpaqueDoubleDecalPso.Dispose();
        OpaqueBackDecalPso.Dispose();
        OpaqueDoublePso.Dispose();
        OpaqueBackPso.Dispose();
        DirectOpaqueDoubleDecalPso.Dispose();
        DirectOpaqueBackDecalPso.Dispose();
        DirectOpaqueDoublePso.Dispose();
        DirectOpaqueBackPso.Dispose();
        DirectOpaqueDoubleDecalNoDepthPso.Dispose();
        DirectOpaqueBackDecalNoDepthPso.Dispose();
        DirectOpaqueDoubleNoDepthPso.Dispose();
        DirectOpaqueBackNoDepthPso.Dispose();
    }

    private sealed class PipelineConstructionTransaction : IDisposable
    {
        private readonly List<ID3D12PipelineState> _creationOrder = new(48);
        private readonly HashSet<ID3D12PipelineState> _owned =
            new(48, ReferenceEqualityComparer.Instance);

        internal void Track(ID3D12PipelineState pipeline)
        {
            if (_owned.Add(pipeline))
            {
                _creationOrder.Add(pipeline);
            }
        }

        internal void Forget(ID3D12PipelineState pipeline)
        {
            _owned.Remove(pipeline);
        }

        internal void Commit()
        {
            _owned.Clear();
            _creationOrder.Clear();
        }

        public void Dispose()
        {
            for (var index = _creationOrder.Count - 1; index >= 0; index--)
            {
                var pipeline = _creationOrder[index];
                if (_owned.Remove(pipeline))
                {
                    pipeline.Dispose();
                }
            }

            _creationOrder.Clear();
        }
    }

    private readonly record struct BlendPipelineKey(
        byte SrcBlendMode, byte DstBlendMode, bool DoubleSided, bool Decal, bool DepthTestOff = false);

    /// <summary>
    ///     One blend shader route: a vertex+pixel bytecode pair plus its OWN blend and
    ///     depth-writing-blend PSO caches. The shared reference pair is the always-active route; a
    ///     per-game <see cref="GameShaderPair" /> (grass is pair #1) becomes a route that is active
    ///     only while its shaders compiled. Routes never share a cache: the
    ///     <see cref="BlendPipelineKey" />s are identical between routes — only the shaders differ —
    ///     so one cache would hand back another route's pipeline after the first draw.
    /// </summary>
    private sealed class ShaderRoutePsos
    {
        private readonly Dictionary<BlendPipelineKey, ID3D12PipelineState> _blendPsos = new();
        private readonly Dictionary<BlendPipelineKey, ID3D12PipelineState> _blendDepthWritePsos = new();
        private GameShaderPair _profile;
        private ReadOnlyMemory<byte>? _vsBytecode;
        private ReadOnlyMemory<byte>? _psBytecode;

        /// <summary>A per-game route: inactive (= shared path) until <see cref="Set" /> compiles a pair.</summary>
        public ShaderRoutePsos()
        {
        }

        /// <summary>The always-active route over the pre-compiled shared shaders.</summary>
        public ShaderRoutePsos(ReadOnlyMemory<byte> vsBytecode, ReadOnlyMemory<byte> psBytecode)
        {
            _vsBytecode = vsBytecode;
            _psBytecode = psBytecode;
        }

        /// <summary>True when this route's shaders are available to draw with.</summary>
        public bool Active => _vsBytecode is not null && _psBytecode is not null;

        /// <summary>
        ///     Selects this route's shader pair, compiling it on first use. A no-op when the profile
        ///     is unchanged; a change drops the bytecode and every cached PSO. FAIL-SOFT on a compile
        ///     failure (<see cref="GameShaderPair.TryCompile(string)" /> logs and returns null): the route
        ///     goes inactive so callers keep the shared shaders, and the stored profile resets so a
        ///     later Set of the same pair retries the compile instead of no-oping on the equality
        ///     check.
        /// </summary>
        /// <param name="vsMacros">
        ///     Preprocessor defines for the VERTEX stage only — how one shader text serves two ABIs
        ///     (see GRASS_INSTANCED in reference_grass_oblivion.vert.hlsl). The pixel stage is shared
        ///     between the variants, so it deliberately takes none.
        /// </param>
        public void Set(GameShaderPair profile, string consumerName, ShaderMacro[]? vsMacros = null)
        {
            if (profile.Equals(_profile)) return;

            _profile = profile;
            _vsBytecode = null;
            _psBytecode = null;
            DisposeAll();

            if (!profile.Enabled) return;

            var compiled = vsMacros is { Length: > 0 }
                ? profile.TryCompile(consumerName, vsMacros, [])
                : profile.TryCompile(consumerName);
            if (compiled is null)
            {
                _profile = default;
                return;
            }

            (_vsBytecode, _psBytecode) = compiled.Value;
        }

        /// <summary>
        ///     Route-local PSO lookup; builds via <paramref name="create" /> (handed this route's
        ///     bytecode) on first miss. <paramref name="state" /> keeps call sites closure-free —
        ///     this runs per blended draw, so a capturing lambda would allocate every frame.
        /// </summary>
        public ID3D12PipelineState GetOrCreate<TState>(
            BlendPipelineKey key,
            bool depthWrite,
            TState state,
            Func<TState, ReadOnlyMemory<byte>, ReadOnlyMemory<byte>, ID3D12PipelineState> create)
        {
            var cache = depthWrite ? _blendDepthWritePsos : _blendPsos;
            if (cache.TryGetValue(key, out var existing))
            {
                return existing;
            }

            var pso = create(state, _vsBytecode!.Value, _psBytecode!.Value);
            cache[key] = pso;
            return pso;
        }

        public void DisposeAll()
        {
            foreach (var pso in _blendPsos.Values)
            {
                pso.Dispose();
            }
            _blendPsos.Clear();
            foreach (var pso in _blendDepthWritePsos.Values)
            {
                pso.Dispose();
            }
            _blendDepthWritePsos.Clear();
        }
    }
}
#endif
