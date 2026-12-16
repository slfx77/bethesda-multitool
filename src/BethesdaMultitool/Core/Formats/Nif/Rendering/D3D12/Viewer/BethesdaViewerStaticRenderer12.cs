#if WINDOWS_GUI
using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Effects;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Lighting;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Water;
using Vortice.Direct3D;
using Vortice.Direct3D12;
using static BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.ReferenceRendererConstants12;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;

/// <summary>
///     Small direct-draw front end over the established reference shader/material ABI. Viewer
///     geometry is already baked into assembled scene space, so each draw uses the non-instanced
///     b1 world-matrix path while retaining the same cached texture and render-state payload.
/// </summary>
internal sealed class BethesdaViewerStaticRenderer12
{
    private const uint PerFrameByteSize = 64 + 256;
    private const uint PerDrawByteSize = 256;
    private const float GreaterAlphaTest = 4f;

    private readonly GpuDescriptorHeapAllocator12 _descriptorHeap;
    private readonly int _alphaToCoverageFallbackCount;
    private readonly string? _alphaToCoverageFallbackReason;
    private readonly int _classicSkinSpecializationEligibleCount;
    private readonly int _classicSkinSpecializationUsedCount;
    private readonly DepthOrderedDraw[] _depthOrdered;
    private readonly ViewerDraw[] _oblivionEyes;
    private readonly OblivionEyeGpuBinding12? _eyeBinding;
    private readonly ID3D12PipelineState? _eyePipeline;
    private readonly int _falloutSpecializationEligibleCount;
    private readonly int _falloutSpecializationUsedCount;
    private readonly uint _neutralTextureIndex;
    private readonly ReferencePipelineFactory12 _pipelines;
    private readonly bool _requiresContinuousFrames;
    private readonly GpuRingBuffer12 _ringBuffer;
    private readonly ViewerDraw[] _sky;
    private readonly ViewerDraw[] _wireframeDraws;
    private readonly int _starfieldSpecializationEligibleCount;
    private readonly int _starfieldSpecializationUsedCount;
    // SF-LAYERS Part B (N3, item 19): this renderer's Starfield layer-stack records, bound to root slot 13 every frame
    // before its opaque draws (the 448-byte zero record alone when no stack draws; the frame's constant buffer, which
    // no draw reads, when the ring cannot hold even that).
    private readonly StarfieldLayerStackFrameTable12 _starfieldStacks = new();
    // The GPU address of the per-frame constant buffer BindFrame bound last (slot 13's full-ring binding).
    private ulong _perFrameCbvAddress;
    private readonly ViewerDraw[] _transparent;
    private readonly (int Start, int Length)[] _transparentRenderOrderRanges;
    private readonly float[] _transparentSortKeys;
    private readonly int[] _transparentSortOrder;
    private readonly Func<int, bool>? _isPartVisible;
    private readonly Func<int, Vector3?>? _posedPartCenter;
    private readonly Func<int, Vector3?>? _posedPartFront;
    private readonly Func<int, Matrix4x4?>? _posedPartMove;
    private readonly BethesdaViewerGhostLayer12? _ghost;

    internal BethesdaViewerStaticRenderer12(
        CachedNifMesh12 mesh,
        BethesdaViewerPosedScene12 posedScene,
        ReferencePipelineFactory12 pipelines,
        GpuRingBuffer12 ringBuffer,
        GpuDescriptorHeapAllocator12 descriptorHeap,
        uint neutralTextureIndex,
        bool classicSkinFactorOneRequested = false,
        bool independentSkinAlbedoRequested = false,
        Func<int, ClassicSkinAuthoredAlbedo, ClassicSkinIndependentGpuBinding12>? acquireIndependentAlbedo = null,
        bool oblivionEyesRequested = false,
        Func<OblivionEyeGpuBinding12>? acquireEyeCube = null,
        Func<int, bool>? isPartVisible = null,
        Func<int, Vector3?>? posedPartCenter = null,
        Func<int, Vector3?>? posedPartFront = null,
        Func<int, Matrix4x4?>? posedPartMove = null,
        BethesdaViewerGhostLayer12? ghost = null)
    {
        ArgumentNullException.ThrowIfNull(mesh);
        ArgumentNullException.ThrowIfNull(posedScene);
        _pipelines = pipelines ?? throw new ArgumentNullException(nameof(pipelines));
        _ringBuffer = ringBuffer ?? throw new ArgumentNullException(nameof(ringBuffer));
        _descriptorHeap = descriptorHeap ?? throw new ArgumentNullException(nameof(descriptorHeap));
        _neutralTextureIndex = neutralTextureIndex;
        _isPartVisible = isPartVisible;
        _posedPartCenter = posedPartCenter;
        _posedPartFront = posedPartFront;
        _posedPartMove = posedPartMove;
        _ghost = ghost;

        var draws = mesh.Submeshes
            .Where(static submesh => submesh.IndexCount > 0)
            .Select(submesh => CreateViewerDraw(posedScene, submesh))
            .ToArray();
        // Exact RawNif Sky/Stars/Clouds layers are owned by SkyGeometryRenderer12. Do not leave a
        // second copy in this generic path: it would draw once as a camera-centred sky and again as
        // ordinary material geometry. Sky tags in assembled NPC/creature scenes deliberately remain.
        _wireframeDraws = draws;
        var routedDraws = draws
            .Where(draw => !BethesdaViewerNativeSkyPolicy.IsDedicatedRawNifLayer(
                posedScene.Source.Purpose,
                draw.NativeSemantics.SkyType))
            .ToArray();
        _oblivionEyes = routedDraws.Where(draw => BethesdaViewerOblivionEyePolicy.IsEnabledFor(
            oblivionEyesRequested, posedScene.Source.Game, posedScene.Source.Purpose,
            draw.NativeSemantics.HasReviewedOblivionEyeSource,
            draw.NativeSemantics.NativeAlphaRenderMode == NifAlphaRenderMode.Opaque &&
                !draw.Submesh.AlphaBlend && !draw.Submesh.AlphaTest && !draw.Submesh.DoubleSided &&
                !draw.Submesh.DepthTestOff,
            draw.Submesh.IsBillboard) && draw.OblivionEyeBounds is not null).ToArray();
        if (_oblivionEyes.Length > 0)
        {
            _eyeBinding = (acquireEyeCube ??
                throw new InvalidOperationException("Eye cube acquisition is unavailable."))();
            _eyePipeline = pipelines.GetOblivionEyePso();
        }
        Logger.Instance.Info("BethesdaSceneViewer: ordinary-eye diagnostic requested={0} selectedDraws={1}",
            oblivionEyesRequested, _oblivionEyes.Length);
        var alphaToCoverageMode = BethesdaViewerAlphaToCoveragePolicy.Resolve(
            _pipelines.AlphaToCoverageAvailable,
            Environment.GetEnvironmentVariable(BethesdaViewerAlphaToCoveragePolicy.EnvironmentVariable));
        var alphaToCoverageAvailable = alphaToCoverageMode == BethesdaViewerAlphaToCoverageMode.Hardware;
        _alphaToCoverageFallbackReason =
            BethesdaViewerAlphaToCoveragePolicy.DescribeFallback(alphaToCoverageMode);
        if (alphaToCoverageMode == BethesdaViewerAlphaToCoverageMode.BlendFallbackDisabled)
        {
            Logger.Instance.Info(
                "BethesdaSceneViewer: native alpha-to-coverage disabled by {0}=0; " +
                "using the established blend fallback while retaining scene MSAA.",
                BethesdaViewerAlphaToCoveragePolicy.EnvironmentVariable);
        }
        _alphaToCoverageFallbackCount = alphaToCoverageAvailable
            ? 0
            : routedDraws.Count(static draw =>
                draw.NativeSemantics.SkyType is null &&
                draw.NativeSemantics.NativeAlphaRenderMode == NifAlphaRenderMode.AlphaToCoverage);
        _sky = routedDraws
            .Where(static draw => draw.NativeSemantics.SkyType is not null)
            .OrderBy(static draw => draw.NativeSemantics.RenderOrder)
            .ThenBy(static draw => draw.Submesh.MaterializationSourceIndex)
            .ToArray();
        var depthOrdered = new List<DepthOrderedDraw>();
        var transparent = new List<ViewerDraw>();
        var falloutEligible = 0;
        var falloutUsed = 0;
        var classicSkinEligible = 0;
        var classicSkinUsed = 0;
        var classicSkinFactorOneUsed = 0;
        var independentSkinUsed = 0;
        var starfieldEligible = 0;
        var starfieldUsed = 0;
        foreach (var draw in routedDraws)
        {
            if (draw.NativeSemantics.SkyType is not null)
            {
                continue;
            }

            var nativeAlphaToCoverage =
                draw.NativeSemantics.NativeAlphaRenderMode == NifAlphaRenderMode.AlphaToCoverage;
            if (!draw.Submesh.AlphaBlend || (alphaToCoverageAvailable && nativeAlphaToCoverage))
            {
                var specialization = ResolveOpaqueSpecialization(
                    posedScene.Source.Game,
                    draw,
                    _pipelines,
                    classicSkinFactorOneRequested,
                    independentSkinAlbedoRequested,
                    posedScene.Source.Purpose);
                ClassicSkinIndependentGpuBinding12? independentAlbedo = null;
                if (specialization.Family is OpaqueSpecializationFamily.ClassicSkinIndependent or
                    OpaqueSpecializationFamily.ClassicSkinIndependentFactorOne)
                {
                    independentAlbedo = (acquireIndependentAlbedo ??
                        throw new InvalidOperationException("Independent skin texture acquisition is unavailable."))(
                        draw.Submesh.MaterializationSourceIndex, draw.NativeSemantics.AuthoredSkinAlbedo!);
                    independentSkinUsed++;
                }
                switch (specialization.Family)
                {
                    case OpaqueSpecializationFamily.ClassicSkinFactorOne:
                    case OpaqueSpecializationFamily.ClassicSkinIndependent:
                    case OpaqueSpecializationFamily.ClassicSkinIndependentFactorOne:
                    case OpaqueSpecializationFamily.ClassicSkin:
                        classicSkinEligible++;
                        if (specialization.Pipeline is not null)
                        {
                            classicSkinUsed++;
                            if (specialization.Family is OpaqueSpecializationFamily.ClassicSkinFactorOne or
                                OpaqueSpecializationFamily.ClassicSkinIndependentFactorOne)
                            {
                                classicSkinFactorOneUsed++;
                            }
                        }
                        break;
                    case OpaqueSpecializationFamily.FalloutModernStandard:
                        falloutEligible++;
                        if (specialization.Pipeline is not null) falloutUsed++;
                        break;
                    case OpaqueSpecializationFamily.StarfieldDiffuseLit:
                        starfieldEligible++;
                        if (specialization.Pipeline is not null) starfieldUsed++;
                        break;
                }
                depthOrdered.Add(new DepthOrderedDraw(
                    draw,
                    DepthDrawKind.Opaque,
                    specialization.Pipeline,
                    independentAlbedo,
                    DrawsStarfieldStack: specialization.Family == OpaqueSpecializationFamily.StarfieldDiffuseLit &&
                                         specialization.Pipeline is not null));
            }
            else if (!nativeAlphaToCoverage && !draw.Submesh.EngineZWriteOff)
            {
                depthOrdered.Add(new DepthOrderedDraw(
                    draw,
                    DepthDrawKind.DepthWritingBlend,
                    SpecializedPipeline: null));
            }
            else
            {
                transparent.Add(draw);
            }
        }

        // RenderOrder is the primary Bethesda layer boundary. Within each group, establish depth
        // with opaque/cutout/A2C first and then apply engine depth-writing blends. Sorting the two
        // categories independently would incorrectly move every z-writing layer after later groups.
        _depthOrdered = depthOrdered
            .OrderBy(static entry => entry.Draw.NativeSemantics.RenderOrder)
            .ThenBy(static entry => entry.Kind)
            .ThenBy(static entry => entry.Draw.Submesh.IsDecal)
            .ThenBy(static entry => entry.Draw.Submesh.MaterializationSourceIndex)
            .ToArray();
        _transparent = transparent
            .OrderBy(static draw => draw.NativeSemantics.RenderOrder)
            .ThenBy(static draw => draw.Submesh.MaterializationSourceIndex)
            .ToArray();
        var renderOrderRanges = new List<(int Start, int Length)>();
        for (var start = 0; start < _transparent.Length;)
        {
            var renderOrder = _transparent[start].NativeSemantics.RenderOrder;
            var end = start + 1;
            while (end < _transparent.Length &&
                   _transparent[end].NativeSemantics.RenderOrder == renderOrder)
            {
                end++;
            }

            renderOrderRanges.Add((start, end - start));
            start = end;
        }
        _transparentRenderOrderRanges = renderOrderRanges.ToArray();
        _transparentSortKeys = new float[_transparent.Length];
        _transparentSortOrder = new int[_transparent.Length];
        HasSoftEffects = _transparent.Any(static draw => IsSoft(draw.Submesh));
        _classicSkinSpecializationEligibleCount = classicSkinEligible;
        _classicSkinSpecializationUsedCount = classicSkinUsed;
        ClassicSkinFactorOneDrawCount = classicSkinFactorOneUsed;
        IndependentSkinAlbedoDrawCount = independentSkinUsed;
        _falloutSpecializationEligibleCount = falloutEligible;
        _falloutSpecializationUsedCount = falloutUsed;
        _starfieldSpecializationEligibleCount = starfieldEligible;
        _starfieldSpecializationUsedCount = starfieldUsed;
        ghost?.Measure(posedScene, routedDraws.Select(static draw => draw.Submesh));
        _requiresContinuousFrames = ghost?.Moves == true || routedDraws.Any(static draw =>
            draw.Submesh.UvScrollVelocity != Vector2.Zero ||
            draw.Submesh.MaterialAlphaController is not null ||
            draw.Submesh.MaterialGlow is not null ||
            draw.Submesh.Flipbook is not null);
    }

    /// <summary>Whether some part fades out where it meets the solid ones, as its own material asks.</summary>
    internal bool HasSoftEffects { get; }

    /// <summary>The depth of the solid parts, set only while the see-through parts of one frame are drawn.</summary>
    internal NifSceneDepthView? SceneDepth { get; set; }

    internal int DrawableCount =>
        _sky.Length + _depthOrdered.Length + _transparent.Length;

    internal bool RequiresContinuousFrames => _requiresContinuousFrames;

    internal int ClassicSkinFactorOneDrawCount { get; }
    internal int IndependentSkinAlbedoDrawCount { get; }

    internal int ClassicSkinEligibleDrawCount => _classicSkinSpecializationEligibleCount;

    internal int AlphaToCoverageFallbackCount => _alphaToCoverageFallbackCount;

    internal string? AlphaToCoverageFallbackReason => _alphaToCoverageFallbackReason;

    /// <summary>Reason this draw set cannot be captured even over the stated model-tile backdrop.</summary>
    internal string? StatedBackdropCaptureUnsupportedReason
    {
        get
        {
            if (_sky.Length > 0)
            {
                return "Authored sky layers are outside the transparent actor capture contract.";
            }
            if (_oblivionEyes.Length > 0)
            {
                return "The additive eye overlay is outside the transparent actor capture contract.";
            }
            if (_alphaToCoverageFallbackCount > 0)
            {
                return "Native alpha-to-coverage is unavailable for one or more actor parts.";
            }
            foreach (var entry in _depthOrdered)
            {
                if (((uint)MathF.Round(entry.Draw.Submesh.TextureState.Z) & FnvActiveAdtBasePolicy.RuntimeActiveAdtFlag) != 0)
                {
                    return "The active ADT material writes unassociated alpha outside the transparent actor capture contract.";
                }
            }
            return null;
        }
    }

    /// <summary>Reason this draw set cannot produce associated scene color for straight-alpha capture.</summary>
    internal string? StraightAlphaCaptureUnsupportedReason =>
        StatedBackdropCaptureUnsupportedReason ?? UnsupportedCaptureBlendReason;

    /// <summary>Whether a surface adds light, so that a capture has to give it opacity where nothing is behind it.</summary>
    internal bool CaptureAddsLight =>
        _ghost?.AddsLight == true ||
        _transparent.Any(static draw => AddsLight(draw.Submesh)) ||
        _depthOrdered.Any(static entry => entry.Kind == DepthDrawKind.DepthWritingBlend && AddsLight(entry.Draw.Submesh));

    /// <summary>The first draw whose factors are neither SRC_ALPHA/INV_SRC_ALPHA nor added light, or null.</summary>
    private string? UnsupportedCaptureBlendReason
    {
        get
        {
            foreach (var entry in _depthOrdered)
            {
                if (entry.Kind == DepthDrawKind.DepthWritingBlend && !IsCaptureBlend(entry.Draw.Submesh))
                {
                    return DescribeUnsupportedCaptureBlend(entry.Draw.Submesh);
                }
            }
            foreach (var draw in _transparent)
            {
                if (!IsCaptureBlend(draw.Submesh))
                {
                    return DescribeUnsupportedCaptureBlend(draw.Submesh);
                }
            }
            return _ghost?.UnsupportedInCapture is { } glow
                ? $"The glow over the body uses unsupported capture blend factors {glow.SourceBlend}/{glow.DestinationBlend}."
                : null;
        }
    }

    private static bool IsCaptureBlend(CachedSubmesh12 submesh) =>
        (submesh.SrcBlendMode == 6 && submesh.DstBlendMode == 7) || AddsLight(submesh);

    private static bool AddsLight(CachedSubmesh12 submesh) =>
        ReferencePipelineRecipe12.AddsLight(submesh.SrcBlendMode, submesh.DstBlendMode);

    private static string DescribeUnsupportedCaptureBlend(CachedSubmesh12 submesh) =>
        $"Actor part {submesh.MaterializationSourceIndex} uses unsupported capture blend factors " +
        $"{submesh.SrcBlendMode}/{submesh.DstBlendMode}; only SRC_ALPHA/INV_SRC_ALPHA and added light are admitted.";

    /// <summary>
    ///     One-time scene census for the narrow direct classic-skin/FO76/Starfield opaque families.
    ///     Eligibility is material-authored and independent of texture residency; a used count below
    ///     eligible therefore means activation was disabled or the complete PSO family failed to compile.
    /// </summary>
    internal string? DescribeOpaqueSpecialization()
    {
        var messages = new List<string>(3);
        if (_classicSkinSpecializationEligibleCount > 0)
        {
            messages.Add(DescribeSpecializationFamily(
                ClassicSkinFactorOneDrawCount > 0
                    ? "classic-skin factor-one diagnostic"
                    : "classic-skin SKIN2000",
                _classicSkinSpecializationEligibleCount,
                _classicSkinSpecializationUsedCount,
                _pipelines.DirectClassicSkinRequested,
                _pipelines.DirectClassicSkinAvailable,
                "the Oblivion game profile"));
        }
        if (_falloutSpecializationEligibleCount > 0)
        {
            messages.Add(DescribeSpecializationFamily(
                "FO4/FO76 modern-standard",
                _falloutSpecializationEligibleCount,
                _falloutSpecializationUsedCount,
                _pipelines.DirectModernStandardOpaqueRequested,
                _pipelines.DirectModernStandardOpaqueAvailable,
                "FALLOUT_VIEWER_REFERENCE_MODERN_STANDARD_SHADER=1"));
        }
        if (_starfieldSpecializationEligibleCount > 0)
        {
            messages.Add(DescribeSpecializationFamily(
                "Starfield diffuse-lit",
                _starfieldSpecializationEligibleCount,
                _starfieldSpecializationUsedCount,
                _pipelines.DirectStarfieldDiffuseLitRequested,
                _pipelines.DirectStarfieldDiffuseLitOpaqueAvailable,
                "the Starfield default/override"));
        }

        return messages.Count == 0 ? null : string.Join(" ", messages);
    }

    /// <summary>Draws the current indexed triangles, including posed vertices, without sampling materials.</summary>
    internal void RenderWireframe(in BethesdaSceneViewerFrame12 frame, float elapsedSeconds)
    {
        var camera = frame.Camera;
        if (!BindFrame(frame.CommandList, frame.FrameIndex, camera.ViewProjection)) return;
        var pipeline = _pipelines.GetWireframePipeline();
        ID3D12PipelineState? bound = null;
        foreach (var draw in _wireframeDraws)
        {
            Draw(frame.CommandList, frame.FrameIndex, draw.Submesh, pipeline, camera.Position, camera.Forward,
                camera.Right, camera.Up, elapsedSeconds, false, ref bound, wireframe: true);
        }
    }

    /// <summary>Draws authored sky and depth-writing geometry in Bethesda render order before water.</summary>
    internal int RenderDepthWriting(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        Matrix4x4 viewProjection,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 cameraRight,
        Vector3 cameraUp,
        float elapsedSeconds,
        GpuOffscreenSceneTarget12? coverageCaptureTarget = null)
    {
        if (coverageCaptureTarget is not null && StraightAlphaCaptureUnsupportedReason is { } unsupported)
        {
            throw new InvalidOperationException(unsupported);
        }
        if (_sky.Length == 0 && _depthOrdered.Length == 0)
        {
            return 0;
        }

        if (!BindFrame(commandList, frameIndex, viewProjection))
        {
            return 0;
        }

        BeginStarfieldLayerStacks(commandList, frameIndex);
        var draws = 0;
        ID3D12PipelineState? currentPipeline = null;
        foreach (var draw in _sky)
        {
            var submesh = draw.Submesh;
            // SkyShaderProperty geometry is an authored background layer: preserve its source order,
            // draw before scene geometry, and never test/write scene depth. Its authored alpha/blend
            // factors still select the existing material PSO.
            var pipeline = submesh.AlphaBlend
                ? _pipelines.GetBlendPipeline(
                    submesh.SrcBlendMode,
                    submesh.DstBlendMode,
                    submesh.DoubleSided,
                    submesh.IsDecal,
                    depthTestOff: true)
                : _pipelines.GetDirectOpaquePipeline(
                    submesh.DoubleSided,
                    submesh.IsDecal,
                    depthTestOff: true);
            if (Draw(
                    commandList,
                    frameIndex,
                    submesh,
                    pipeline,
                    cameraPosition,
                    cameraForward,
                    cameraRight,
                    cameraUp,
                    elapsedSeconds,
                    false,
                    ref currentPipeline))
            {
                draws++;
            }
        }

        // A see-through body shows what is behind the person, not its own far side: its depth comes first, then its color.
        foreach (var entry in _ghost is { IsSeeThrough: true } ? _depthOrdered : [])
        {
            var submesh = entry.Draw.Submesh;
            if (IsSeeThrough(entry) && !submesh.IsDecal && Draw(commandList, frameIndex, submesh,
                    coverageCaptureTarget is not null
                        ? _pipelines.GetCaptureBlendPipeline(1, 0, submesh.DoubleSided, false, submesh.DepthTestOff, depthWrite: true)
                        : _pipelines.GetBlendDepthWritePipeline(1, 0, submesh.DoubleSided, depthTestOff: submesh.DepthTestOff),
                    cameraPosition, cameraForward, cameraRight, cameraUp, elapsedSeconds,
                    entry.Draw.NativeSemantics.NativeAlphaRenderMode == NifAlphaRenderMode.AlphaToCoverage, ref currentPipeline,
                    depthOnly: true))
            {
                draws++;
            }
        }

        foreach (var entry in _depthOrdered)
        {
            var draw = entry.Draw;
            var submesh = draw.Submesh;
            var seeThrough = IsSeeThrough(entry);
            var nativeAlphaToCoverage =
                draw.NativeSemantics.NativeAlphaRenderMode == NifAlphaRenderMode.AlphaToCoverage;
            ID3D12PipelineState pipeline;
            if (seeThrough)
            {
                pipeline = coverageCaptureTarget is not null
                    ? _pipelines.GetCaptureBlendPipeline(6, 7, submesh.DoubleSided, submesh.IsDecal, submesh.DepthTestOff, depthWrite: false)
                    : _pipelines.GetBlendPipeline(6, 7, submesh.DoubleSided, submesh.IsDecal, depthTestOff: submesh.DepthTestOff);
            }
            else if (entry.Kind == DepthDrawKind.DepthWritingBlend)
            {
                pipeline = coverageCaptureTarget is not null
                    ? _pipelines.GetCaptureBlendPipeline(submesh.SrcBlendMode, submesh.DstBlendMode,
                        submesh.DoubleSided, submesh.IsDecal, submesh.DepthTestOff, depthWrite: true)
                    : _pipelines.GetBlendDepthWritePipeline(submesh.SrcBlendMode, submesh.DstBlendMode,
                        submesh.DoubleSided, submesh.IsDecal, depthTestOff: submesh.DepthTestOff);
            }
            else if (nativeAlphaToCoverage)
            {
                pipeline = coverageCaptureTarget is not null
                    ? _pipelines.GetCaptureAlphaToCoveragePipeline(
                        submesh.DoubleSided, submesh.IsDecal, submesh.DepthTestOff)
                    : _pipelines.GetDirectAlphaToCoveragePipeline(
                        submesh.DoubleSided, submesh.IsDecal, submesh.DepthTestOff);
            }
            else if (entry.SpecializedPipeline is { } specializedPipeline)
            {
                pipeline = specializedPipeline;
            }
            else
            {
                pipeline = _pipelines.GetDirectOpaquePipeline(
                    submesh.DoubleSided,
                    submesh.IsDecal,
                    submesh.DepthTestOff);
            }

            var separateCoverage = coverageCaptureTarget is not null && nativeAlphaToCoverage && !seeThrough &&
                entry.Kind != DepthDrawKind.DepthWritingBlend;
            try
            {
                if (separateCoverage)
                {
                    coverageCaptureTarget!.BindCoverageColorAndDepth(commandList);
                }
                if (Draw(
                        commandList,
                        frameIndex,
                        submesh,
                        pipeline,
                        cameraPosition,
                        cameraForward,
                        cameraRight,
                        cameraUp,
                        elapsedSeconds,
                        nativeAlphaToCoverage,
                        ref currentPipeline,
                        entry.IndependentAlbedo,
                        starfieldStackIndex: entry.DrawsStarfieldStack ? _starfieldStacks.IndexOf(submesh) : 0))
                {
                    draws++;
                }
            }
            finally
            {
                if (separateCoverage)
                {
                    coverageCaptureTarget!.Rebind(commandList);
                }
            }
        }

        // Apply the eye reflection after opaque depth is established and before transparent hair.
        // Each draw uses the same geometry/transform as its base pass and reversed-Z GreaterEqual.
        if (_eyeBinding is not null && _eyePipeline is not null)
        {
            foreach (var eye in _oblivionEyes)
            {
                if (Draw(commandList, frameIndex, eye.Submesh, _eyePipeline, cameraPosition,
                        cameraForward, cameraRight, cameraUp, elapsedSeconds, false, ref currentPipeline,
                        eyeBinding: _eyeBinding, eyeBounds: eye.OblivionEyeBounds))
                    draws++;
            }
        }

        foreach (var entry in _ghost is null ? [] : _depthOrdered)
        {
            draws += DrawGlow(commandList, frameIndex, entry.Draw.Submesh, elapsedSeconds, coverageCaptureTarget is not null,
                ref currentPipeline);
        }

        return draws;
    }

    /// <summary>Whether an otherwise solid part lets the light through because it belongs to a ghost.</summary>
    private bool IsSeeThrough(in DepthOrderedDraw entry) =>
        _ghost is { IsSeeThrough: true } && entry.Kind == DepthDrawKind.Opaque &&
        BethesdaViewerGhostLayer12.Covers(entry.Draw.Submesh);

    private int DrawGlow(ID3D12GraphicsCommandList commandList, int frameIndex, CachedSubmesh12 submesh, float elapsedSeconds,
        bool capture, ref ID3D12PipelineState? currentPipeline) =>
        _ghost is null || _isPartVisible?.Invoke(submesh.MaterializationSourceIndex) == false
            ? 0
            : _ghost.Draw(commandList, frameIndex, _ringBuffer, _pipelines, submesh, elapsedSeconds, capture, ref currentPipeline);

    /// <summary>
    ///     SF-LAYERS Part B (N3, item 19): gives this frame's Starfield layer stacks their record indices, in draw
    ///     order over the opaque parts drawn by the direct Starfield diffuse-lit family, and binds root slot 13
    ///     (<see cref="GpuRootSignature12.Slots.StarfieldLayerStacksSrv" />) before the first draw of the frame, to the
    ///     448-byte zero record alone when no stack draws. The viewer has no heatmap, mirror replay or static packet.
    /// </summary>
    private void BeginStarfieldLayerStacks(ID3D12GraphicsCommandList commandList, int frameIndex)
    {
        _starfieldStacks.Begin(frameIndex);
        foreach (var stackEntry in _depthOrdered)
        {
            if (!stackEntry.DrawsStarfieldStack ||
                _isPartVisible?.Invoke(stackEntry.Draw.Submesh.MaterializationSourceIndex) == false)
            {
                continue;
            }

            _starfieldStacks.Add(stackEntry.Draw.Submesh, frameDrawsStacks: true);
        }

        _starfieldStacks.Bind(commandList, _ringBuffer, _perFrameCbvAddress);
    }

    private static string DescribeSpecializationFamily(
        string name,
        int eligible,
        int used,
        bool requested,
        bool available,
        string activation)
    {
        if (used == eligible)
        {
            return $"{used}/{eligible} eligible opaque part(s) use the direct {name} shader.";
        }

        string reason;
        if (!requested)
        {
            reason = $"{activation} is disabled";
        }
        else
        {
            reason = available
                ? "the specialized PSO lookup failed closed"
                : "the atomic direct PSO family was unavailable";
        }

        return $"{used}/{eligible} eligible opaque part(s) use the direct {name} shader; " +
               $"{eligible - used} use the generic material shader because {reason}.";
    }

    /// <summary>All non-depth-writing alpha geometry, sorted farthest first.</summary>
    internal int RenderTransparent(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        Matrix4x4 viewProjection,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 cameraRight,
        Vector3 cameraUp,
        float elapsedSeconds,
        bool straightAlphaCapture = false)
        => RenderTransparentCore(
            commandList,
            frameIndex,
            viewProjection,
            cameraPosition,
            cameraForward,
            cameraRight,
            cameraUp,
            elapsedSeconds,
            TransparentWaterPartition.All,
            waterProbe: null,
            straightAlphaCapture: straightAlphaCapture);

    /// <summary>
    ///     Draws only alpha geometry wholly below its local authored water surface. The water pass
    ///     writes no depth, so this complement must be recorded first or submerged decals/cards
    ///     composite over the surface.
    /// </summary>
    internal int RenderTransparentBelowWater(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        Matrix4x4 viewProjection,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 cameraRight,
        Vector3 cameraUp,
        float elapsedSeconds,
        IWaterHeightProbe waterProbe)
        => RenderTransparentCore(
            commandList,
            frameIndex,
            viewProjection,
            cameraPosition,
            cameraForward,
            cameraRight,
            cameraUp,
            elapsedSeconds,
            TransparentWaterPartition.WhollyBelow,
            waterProbe);

    /// <summary>Draws the intersecting/above-water complement after the authored water pass.</summary>
    internal int RenderTransparentAtOrAboveWater(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        Matrix4x4 viewProjection,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 cameraRight,
        Vector3 cameraUp,
        float elapsedSeconds,
        IWaterHeightProbe waterProbe)
        => RenderTransparentCore(
            commandList,
            frameIndex,
            viewProjection,
            cameraPosition,
            cameraForward,
            cameraRight,
            cameraUp,
            elapsedSeconds,
            TransparentWaterPartition.NotWhollyBelow,
            waterProbe);

    private int RenderTransparentCore(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        Matrix4x4 viewProjection,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 cameraRight,
        Vector3 cameraUp,
        float elapsedSeconds,
        TransparentWaterPartition waterPartition,
        IWaterHeightProbe? waterProbe,
        bool straightAlphaCapture = false)
    {
        if (_transparent.Length == 0 || !BindFrame(commandList, frameIndex, viewProjection))
        {
            return 0;
        }

        var draws = 0;
        ID3D12PipelineState? currentPipeline = null;
        foreach (var range in _transparentRenderOrderRanges)
        {
            var selectedCount = 0;
            for (var index = range.Start; index < range.Start + range.Length; index++)
            {
                var draw = _transparent[index];
                if (_isPartVisible?.Invoke(draw.Submesh.MaterializationSourceIndex) == false)
                {
                    continue;
                }
                if (!BelongsToWaterPartition(draw, cameraPosition.Z, waterPartition, waterProbe))
                {
                    continue;
                }

                var destination = range.Start + selectedCount++;
                _transparentSortOrder[destination] = index;
                // Ascending negative distance is farthest first, and avoids a closure/comparer per frame.
                _transparentSortKeys[destination] = -Vector3.DistanceSquared(
                    _posedPartCenter?.Invoke(draw.Submesh.MaterializationSourceIndex) ?? draw.Submesh.LocalBoundsCenter,
                    cameraPosition);
            }

            // RenderOrder is the primary authored layer boundary. Filter and depth-sort only within
            // that group: both water partitions therefore retain the Bethesda ordering contract.
            Array.Sort(
                _transparentSortKeys,
                _transparentSortOrder,
                range.Start,
                selectedCount);

            for (var position = range.Start; position < range.Start + selectedCount; position++)
            {
                var submesh = _transparent[_transparentSortOrder[position]].Submesh;
                var pipeline = straightAlphaCapture
                    ? _pipelines.GetCaptureBlendPipeline(submesh.SrcBlendMode, submesh.DstBlendMode,
                        submesh.DoubleSided, submesh.IsDecal, submesh.DepthTestOff, depthWrite: false)
                    : _pipelines.GetBlendPipeline(submesh.SrcBlendMode, submesh.DstBlendMode,
                        submesh.DoubleSided, submesh.IsDecal, depthTestOff: submesh.DepthTestOff);
                if (Draw(
                        commandList,
                        frameIndex,
                        submesh,
                        pipeline,
                        cameraPosition,
                        cameraForward,
                        cameraRight,
                        cameraUp,
                        elapsedSeconds,
                        false,
                        ref currentPipeline))
                {
                    draws++;
                    draws += DrawGlow(commandList, frameIndex, submesh, elapsedSeconds, straightAlphaCapture, ref currentPipeline);
                }
            }
        }

        return draws;
    }

    private static bool BelongsToWaterPartition(
        ViewerDraw draw,
        float cameraZ,
        TransparentWaterPartition partition,
        IWaterHeightProbe? probe)
    {
        if (partition == TransparentWaterPartition.All || probe is null)
        {
            return true;
        }

        var below = WaterTransparencyPartition.IsWhollyBelow(
            probe,
            draw.Submesh.LocalBoundsCenter.X,
            draw.Submesh.LocalBoundsCenter.Y,
            draw.BoundsMaxZ,
            cameraZ);
        return partition == TransparentWaterPartition.WhollyBelow ? below : !below;
    }

    private static ViewerDraw CreateViewerDraw(
        BethesdaViewerPosedScene12 posedScene,
        CachedSubmesh12 submesh)
    {
        var semantics = ResolveNativeSemantics(posedScene, submesh);
        var center = submesh.LocalBoundsCenter;
        var minZ = center.Z - submesh.LocalBoundsRadius;
        var maxZ = center.Z + submesh.LocalBoundsRadius;

        // Current-pose vertices are already baked into viewer scene space. Their exact vertical
        // extent avoids the established sphere-apex false negative for flat decals. Billboards can
        // rotate out of that static AABB, so they deliberately retain the conservative sphere.
        var sourceIndex = submesh.MaterializationSourceIndex;
        if (!submesh.IsBillboard &&
            (uint)sourceIndex < (uint)posedScene.Mesh.Submeshes.Count)
        {
            var vertices = posedScene.Mesh.Submeshes[sourceIndex].Vertices;
            if (vertices.Length > 0)
            {
                minZ = float.PositiveInfinity;
                maxZ = float.NegativeInfinity;
                foreach (var vertex in vertices)
                {
                    minZ = MathF.Min(minZ, vertex.Position.Z);
                    maxZ = MathF.Max(maxZ, vertex.Position.Z);
                }
            }
        }

        var eyeBounds = BethesdaViewerScenePoseMaterializer12.ResolveReviewedEyeBounds(posedScene.Source, sourceIndex);
        return new ViewerDraw(submesh, semantics, minZ, maxZ, eyeBounds);
    }

    private static OpaqueSpecializationRoute ResolveOpaqueSpecialization(
        Core.Games.BethesdaGame game,
        ViewerDraw draw,
        ReferencePipelineFactory12 pipelines,
        bool classicSkinFactorOneRequested,
        bool independentSkinAlbedoRequested,
        BethesdaViewerScenePurpose purpose)
    {
        var submesh = draw.Submesh;
        // These axes require different depth/blend/raster state or generic interpolators. Keep the
        // specialized families ordinary opaque/cutout only, even if a future policy becomes broader.
        if (draw.NativeSemantics.SkyType is not null ||
            submesh.AlphaBlend ||
            submesh.IsDecal ||
            submesh.DepthTestOff ||
            draw.NativeSemantics.NativeAlphaRenderMode == NifAlphaRenderMode.AlphaToCoverage ||
            submesh.MaterialAlphaController is not null ||
            submesh.MaterialGlow is not null)
        {
            return default;
        }

        // The retail Oblivion SKIN2000 program is selected by the decoded FaceGen semantic, not
        // by inferred texture names or legacy subsurface metadata. Its generic vertex ABI remains
        // compatible with the direct viewer path, while its pixel program supplies the exact
        // unwrapped diffuse and cubic view-rim specialization.
        if (game == Core.Games.BethesdaGame.Oblivion && draw.NativeSemantics.IsFaceGen)
        {
            if (BethesdaViewerClassicSkinAlbedoPolicy.IsEnabledFor(independentSkinAlbedoRequested,
                    game, purpose, draw.NativeSemantics.IsFaceGen, draw.NativeSemantics.AuthoredSkinAlbedo))
            {
                return new OpaqueSpecializationRoute(
                    classicSkinFactorOneRequested ? OpaqueSpecializationFamily.ClassicSkinIndependentFactorOne :
                        OpaqueSpecializationFamily.ClassicSkinIndependent,
                    pipelines.GetDirectClassicSkinIndependentPso(submesh.DoubleSided, classicSkinFactorOneRequested));
            }
            if (BethesdaViewerClassicSkinDiagnosticPolicy.IsEnabledFor(
                    classicSkinFactorOneRequested, game, draw.NativeSemantics.IsFaceGen))
            {
                return new OpaqueSpecializationRoute(
                    OpaqueSpecializationFamily.ClassicSkinFactorOne,
                    pipelines.GetDirectClassicSkinFactorOnePso(submesh.DoubleSided));
            }

            pipelines.TryGetDirectClassicSkinPso(submesh.DoubleSided, out var classicSkinPipeline);
            return new OpaqueSpecializationRoute(
                OpaqueSpecializationFamily.ClassicSkin,
                classicSkinPipeline);
        }

        var facts = new ModernStandardOpaqueShaderFacts(
            Game: game,
            HeatmapEnabled: false,
            IsScatteredGrass: false,
            AlphaBlend: submesh.AlphaBlend,
            IsDecal: submesh.IsDecal,
            IsEmissive: submesh.IsEmissive,
            IsLighting30: submesh.IsLighting30,
            HasLighting30GlowMap: submesh.Lighting30GlowMap is not null,
            HasEffectFalloff: submesh.HasEffectFalloff,
            IsEffectTintNeutral: submesh.EffectTint == Vector3.One,
            HasSoftParticle: submesh.SoftParticle.Enabled,
            IsBillboard: submesh.IsBillboard,
            IsLeafBillboard: submesh.IsLeafBillboard,
            IsTallGrass: submesh.IsTallGrass,
            IsParticle: submesh.ParticleCenters is not null || submesh.LiveParticles is not null,
            HasRuntimeSpeedTreeLod: submesh.SpeedTreeLod is not null,
            HasClassicBasicShader: submesh.ClassicBasicShaderMode != FnvClassicBasicShaderMode.None,
            HasClassicEnvironmentMap:
                submesh.ClassicEnvMap is not null ||
                submesh.ClassicEnvMask is not null ||
                submesh.ClassicEnvMapUsesWindowReflection ||
                submesh.ClassicEnvMapIsSphereMap,
            HasClassicParallax: submesh.ClassicParallaxHeightMap is not null,
            HasGradientMap: submesh.GradientMap is not null,
            StarfieldMaterialPath: submesh.StarfieldMaterialPath,
            HasDerivedStarfieldNormal: submesh.HasDerivedStarfieldNormal,
            TextureFeatureMask: (uint)MathF.Round(submesh.TextureState.Z),
            HasBump: submesh.HasBump,
            HasSpecularMap: submesh.SpecularMap is not null,
            SpecularExponent: submesh.EffectiveSpecular.W,
            ModernEnvironmentMapDeclared: submesh.EnvMap is not null,
            ModernEnvironmentMapScale: submesh.EnvMapScale,
            WrapTextureU: !submesh.ClampTextureU,
            WrapTextureV: !submesh.ClampTextureV,
            AlphaTestEnabled: submesh.AlphaState.Y >= 0f,
            AlphaTestFunction: submesh.AlphaTestFunction,
            DoubleSided: submesh.DoubleSided);
        var variant = ModernStandardOpaqueShaderPolicy.Resolve(in facts);
        if (TryResolveStarfieldVariant(variant, out var alphaGreater, out var doubleSided))
        {
            pipelines.TryGetDirectStarfieldDiffuseLitPso(
                alphaGreater,
                doubleSided,
                out var starfieldPipeline);
            return new OpaqueSpecializationRoute(
                OpaqueSpecializationFamily.StarfieldDiffuseLit,
                starfieldPipeline);
        }

        if (variant is
            ModernStandardOpaqueShaderVariant.SingleSidedOpaque or
            ModernStandardOpaqueShaderVariant.SingleSidedGreaterCutout or
            ModernStandardOpaqueShaderVariant.DoubleSidedGreaterCutout)
        {
            pipelines.TryGetDirectModernStandardOpaquePso(variant, out var falloutPipeline);
            return new OpaqueSpecializationRoute(
                OpaqueSpecializationFamily.FalloutModernStandard,
                falloutPipeline);
        }

        return default;
    }

    private static bool TryResolveStarfieldVariant(
        ModernStandardOpaqueShaderVariant variant,
        out bool alphaGreater,
        out bool doubleSided)
    {
        (alphaGreater, doubleSided) = variant switch
        {
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque => (false, false),
            ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedOpaque => (false, true),
            ModernStandardOpaqueShaderVariant.StarfieldSingleSidedGreaterCutout => (true, false),
            ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedGreaterCutout => (true, true),
            _ => default,
        };
        return variant is >= ModernStandardOpaqueShaderVariant.StarfieldSingleSidedOpaque and
            <= ModernStandardOpaqueShaderVariant.StarfieldDoubleSidedGreaterCutout;
    }

    private static DecodedBethesdaViewerSubmeshSemantics12 ResolveNativeSemantics(
        BethesdaViewerPosedScene12 posedScene,
        CachedSubmesh12 submesh)
    {
        var sourceIndex = submesh.MaterializationSourceIndex;
        if ((uint)sourceIndex >= (uint)posedScene.Source.MeshParts.Count)
        {
            throw new InvalidDataException(
                $"Materialized submesh has no matching native viewer semantics (source index {sourceIndex}).");
        }

        return posedScene.Source.MeshParts[sourceIndex].NativeSemantics;
    }

    private unsafe bool BindFrame(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        Matrix4x4 viewProjection)
    {
        if (!_ringBuffer.TryAllocate(
                frameIndex,
                PerFrameByteSize,
                out var allocation,
                GpuRingBuffer12.CbAlignment))
        {
            return false;
        }

        *(Matrix4x4*)allocation.CpuPtr = viewProjection;
        var windMatrices = (Matrix4x4*)((byte*)allocation.CpuPtr + 64);
        for (var index = 0; index < 4; index++)
        {
            windMatrices[index] = Matrix4x4.Identity;
        }

        commandList.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
        commandList.SetGraphicsRootConstantBufferView(
            GpuRootSignature12.Slots.PerFrameCbv,
            allocation.GpuAddress);
        _perFrameCbvAddress = allocation.GpuAddress;
        GpuRootSignature12.SetGraphicsBindlessTables(
            commandList,
            _descriptorHeap.BindlessHeapStartGpu);
        return true;
    }

    private unsafe bool Draw(
        ID3D12GraphicsCommandList commandList,
        int frameIndex,
        CachedSubmesh12 submesh,
        ID3D12PipelineState pipeline,
        Vector3 cameraPosition,
        Vector3 cameraForward,
        Vector3 cameraRight,
        Vector3 cameraUp,
        float elapsedSeconds,
        bool nativeAlphaToCoverage,
        ref ID3D12PipelineState? currentPipeline,
        ClassicSkinIndependentGpuBinding12? independentAlbedo = null,
        OblivionEyeGpuBinding12? eyeBinding = null,
        NifLocalBounds? eyeBounds = null,
        int starfieldStackIndex = 0, bool wireframe = false, bool depthOnly = false)
    {
        if (_isPartVisible?.Invoke(submesh.MaterializationSourceIndex) == false) return false;
        // SF-LAYERS Part B (B16, owner choice 7, provisional): a draw without a stack index draws B17's fallback;
        // a stack-only submesh (a material that names no color) draws nothing then, on every route of this renderer.
        if (!wireframe && starfieldStackIndex == 0 &&
            StarfieldLayerStackFrameTable12.ChoiceWithoutStack(submesh) == StarfieldLayerDrawChoice.Nothing)
        {
            return false;
        }
        if (independentAlbedo is not null && !independentAlbedo.AdmitDraw()) return false;
        if (eyeBinding is not null && (eyeBounds is null || !eyeBinding.AdmitDraw(submesh.Normal))) return false;
        var indexCount = submesh.EffectiveIndexCount;
        if (indexCount <= 0 ||
            !_ringBuffer.TryAllocate(
                frameIndex,
                PerDrawByteSize,
                out var allocation,
                GpuRingBuffer12.CbAlignment))
        {
            return false;
        }

        var alphaState = submesh.AlphaState;
        if (nativeAlphaToCoverage && submesh.AlphaTest)
        {
            // The shared decoded payload intentionally downgrades A2C to Blend for placed-world
            // compatibility, which disables its alpha-test constants during cache materialization.
            // Restore the viewer's authored comparison for the dedicated A2C PSO. Hair without an
            // authored test keeps the -1 sentinel and lets output alpha drive hardware coverage.
            alphaState.X = submesh.AlphaTestThreshold;
            alphaState.Y = submesh.AlphaTestFunction;
        }
        if (depthOnly && nativeAlphaToCoverage)
        {
            // Brows and the thin ends of hair must not hide the face of a ghost: only what is mostly there has a depth.
            alphaState.X = submesh.AlphaTest ? MathF.Max(submesh.AlphaTestThreshold, 0.5f) : 0.5f;
            alphaState.Y = GreaterAlphaTest;
        }
        if (submesh.MaterialAlphaController is { } alphaController)
        {
            alphaState.Z = alphaController.ResolveTargetAlpha(elapsedSeconds, animationsEnabled: true);
        }
        if (_ghost is { IsSeeThrough: true } ghost && BethesdaViewerGhostLayer12.Covers(submesh))
        {
            alphaState.Z *= ghost.BodyOpacity;
            alphaState.W = 1f;
        }

        var world = ResolveWorld(submesh, cameraPosition, cameraForward);
        // Static posters submit zero frame deltas and retain the authored base texture. Live
        // standalone playback uses the stored controller phase, never a placed-reference phase.
        var diffuseIndex = elapsedSeconds > 0f
            ? submesh.ResolveDiffuseIndex(elapsedSeconds, animationsEnabled: true, referenceFormId: 0)
            : submesh.Diffuse.BindlessIndex;
        var constants = new PerDrawConstants
        {
            World = world,
            AlphaState = alphaState,
            RenderState = submesh.RenderState,
            TextureState = submesh.TextureState,
            TexIndices = new TexIndexQuad(
                independentAlbedo?.BaseMap.BindlessIndex ?? diffuseIndex,
                submesh.Normal.BindlessIndex,
                independentAlbedo?.DeltaMap.BindlessIndex ?? submesh.ResolveAuxiliaryTextureIndex(_neutralTextureIndex),
                submesh.GradientMap?.BindlessIndex ??
                submesh.FalloutHairAniso?.BindlessIndex ??
                submesh.Lighting30GlowMap?.BindlessIndex ?? _neutralTextureIndex),
            Specular = MaterialGlowConstants12.Specular(submesh, elapsedSeconds, animationsEnabled: true),
            CameraRight = new Vector4(cameraRight, 0f),
            CameraUp = new Vector4(cameraUp, 0f),
            EffectTint = new Vector4(submesh.EffectTint, submesh.EffectMode),
            EffectFalloff = ResolveEffectFalloff(submesh, elapsedSeconds),
            EnvMap = submesh.EnvMapState,
            UvScroll = new Vector4(
                WrapUv(submesh.UvScrollVelocity.X, elapsedSeconds),
                WrapUv(submesh.UvScrollVelocity.Y, elapsedSeconds),
                1f,
                0f),
            // SF-LAYERS Part B (item 19): without a depth slot y carries the Starfield layer-stack record index of a
            // Starfield family draw (0 = none).
            SoftParticle = starfieldStackIndex == 0 && SceneDepth is { } sceneDepth && IsSoft(submesh)
                ? sceneDepth.Lane(submesh.SoftParticle)
                : new Vector4(0f, starfieldStackIndex, 0f, 0f),
        };

        if (submesh.OriginalSkyrimSkin is { } originalSkin)
        {
            BethesdaViewerOriginalSkyrimSkin12.ApplyMaterialConstants(ref constants, originalSkin,
                new TexIndexQuad(diffuseIndex,
                    submesh.Normal.BindlessIndex,
                    submesh.OriginalSkyrimSpecular?.BindlessIndex ?? _neutralTextureIndex,
                    submesh.OriginalSkyrimSubsurface?.BindlessIndex ?? _neutralTextureIndex),
                submesh.OriginalSkyrimFacegenDetail?.BindlessIndex ?? _neutralTextureIndex,
                submesh.OriginalSkyrimFacegenTint?.BindlessIndex ?? _neutralTextureIndex);
        }

        if (eyeBinding is not null && eyeBounds is { } bound)
        {
            constants.TexIndices = new TexIndexQuad(diffuseIndex,
                submesh.Normal.BindlessIndex, eyeBinding.Cube.BindlessIndex, _neutralTextureIndex);
            constants.EnvMap = new Vector4(bound.Center, bound.Radius);
            constants.UvScroll = new Vector4(BethesdaViewerOblivionEyePolicy.DistanceFade(
                cameraPosition, bound.Center, bound.Radius), 0f, 0f, 0f);
            eyeBinding.ObserveBound(bound);
        }
        *(PerDrawConstants*)allocation.CpuPtr = constants;
        if (!ReferenceEquals(currentPipeline, pipeline))
        {
            commandList.SetPipelineState(pipeline);
            currentPipeline = pipeline;
        }
        commandList.SetGraphicsRootConstantBufferView(
            GpuRootSignature12.Slots.PerDrawCbv,
            allocation.GpuAddress);
        commandList.IASetVertexBuffers(0, submesh.EffectiveVertexBufferView);
        commandList.IASetIndexBuffer(submesh.EffectiveIndexBufferView);
        commandList.DrawIndexedInstanced((uint)indexCount, 1, 0, 0, 0);
        return true;
    }

    private static bool IsSoft(CachedSubmesh12 submesh) =>
        submesh.SoftParticle is { Enabled: true, Source: NifSoftParticleSource.AuthoredSoftEffect };

    private Matrix4x4 ResolveWorld(
        CachedSubmesh12 submesh,
        Vector3 cameraPosition,
        Vector3 cameraForward)
    {
        if (!submesh.IsBillboard)
        {
            return Matrix4x4.Identity;
        }

        // TES4 rotate-about-up cards face in their recorded node frame, as the world view's reference renderer
        // faces them (FIRE-1 part C); the standalone viewer draws the model at its origin, so the placement is
        // identity. TES4 native previews retain this frame during their hierarchy-preserving extraction;
        // explicit GLB export keeps the authored transforms instead of opting into camera-facing geometry.
        // Skyrim's rigid cards turn about their node too, and that node goes along with the bone it hangs on.
        if (submesh.BillboardNodeFrame is { } nodeFrame && NifBillboardFacing.TurnsAboutNode(submesh.BillboardMode))
        {
            if (NifBillboardFacing.TakesCameraAxes(submesh.BillboardMode) &&
                _posedPartMove?.Invoke(submesh.MaterializationSourceIndex) is { } move)
            {
                nodeFrame *= move;
            }

            return NifBillboardFacing.ResolveNodeWorld(
                submesh.BillboardMode, nodeFrame, Matrix4x4.Identity, cameraPosition, cameraForward, Vector3.Zero);
        }

        var center = _posedPartCenter?.Invoke(submesh.MaterializationSourceIndex) ?? submesh.LocalBoundsCenter;
        var rotation = NifBillboardFacing.ResolveRotation(
            submesh.BillboardMode,
            _posedPartFront?.Invoke(submesh.MaterializationSourceIndex) ?? submesh.BillboardFrontNormal,
            cameraPosition - center,
            cameraForward);
        rotation.Translation = center - Vector3.TransformNormal(center, rotation);
        return rotation;
    }

    private static Vector4 ResolveEffectFalloff(CachedSubmesh12 submesh, float elapsedSeconds)
    {
        // SF-LAYERS Part B (item 19): the constant Lerp and the layer stack's constant Multiply fallback (B17) share
        // the EffectFalloff lane.
        if (submesh.MorrowindSphereRotation is { } sphere)
        {
            return new Vector4(sphere.X, sphere.Y, sphere.Z, sphere.W);
        }

        if (submesh.StarfieldMaterialColor.UsesEffectFalloffLane)
        {
            return submesh.StarfieldMaterialColor.LinearTint;
        }

        if (submesh.HasBgsmEmission)
        {
            return submesh.EmissionParams;
        }

        if (submesh.Fallout4SkinTint is { } skinTint)
        {
            return skinTint;
        }

        if (submesh.HasHairLight)
        {
            return submesh.HairLightParams;
        }

        return submesh.HasEffectFalloff
            ? submesh.EffectFalloffParams
            : MaterialGlowConstants12.Lighting30Emission(submesh, elapsedSeconds, animationsEnabled: true);
    }

    private static float WrapUv(float velocity, float elapsedSeconds)
    {
        var value = velocity * elapsedSeconds;
        return value - MathF.Floor(value);
    }

    private enum DepthDrawKind
    {
        Opaque = 0,
        DepthWritingBlend = 1,
    }

    private readonly record struct DepthOrderedDraw(
        ViewerDraw Draw,
        DepthDrawKind Kind,
        ID3D12PipelineState? SpecializedPipeline,
        ClassicSkinIndependentGpuBinding12? IndependentAlbedo = null,
        bool DrawsStarfieldStack = false);

    private enum OpaqueSpecializationFamily
    {
        None,
        ClassicSkin,
        ClassicSkinFactorOne,
        ClassicSkinIndependent,
        ClassicSkinIndependentFactorOne,
        FalloutModernStandard,
        StarfieldDiffuseLit,
    }

    private readonly record struct OpaqueSpecializationRoute(
        OpaqueSpecializationFamily Family,
        ID3D12PipelineState? Pipeline);

    private enum TransparentWaterPartition
    {
        All,
        WhollyBelow,
        NotWhollyBelow,
    }

    private readonly record struct ViewerDraw(
        CachedSubmesh12 Submesh,
        DecodedBethesdaViewerSubmeshSemantics12 NativeSemantics,
        float BoundsMinZ,
        float BoundsMaxZ,
        NifLocalBounds? OblivionEyeBounds);
}
#endif
