using BethesdaMultitool.Core.Formats.Nif.Rendering.Profiling;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>
///     End-to-end contracts around the specialized modern-standard opaque route, whose one family is
///     Starfield's diffuse-lit shader. The classifier's material matrix is covered separately; these
///     tests pin the production seams that can leave a correct classifier compiled but unused,
///     incorrectly batched, or invisible in a capture.
/// </summary>
public sealed class ModernStandardOpaqueShaderIntegrationContractTests
{
    [Fact]
    public void DirectVertexShaderPublishesTheSameSparseModernSignatureWithoutTheInstancedAbi()
    {
        var shader = SourceContract.ReadShaderSource("reference.vert.hlsl");
        var output = SourceContract.Extract(shader, "// The specialized PS inputs", "VSOutput main(");
        var main = SourceContract.Extract(shader, "VSOutput main(", "return o;\n}");

        Assert.Contains("#define REFERENCE_SPECIALIZED_DIRECT_VERTEX 1", output,
            StringComparison.Ordinal);
        Assert.Contains("#ifdef REFERENCE_DIRECT_OUTPUT_ALPHA_STATE", output,
            StringComparison.Ordinal);
        Assert.Contains("#ifdef REFERENCE_DIRECT_OUTPUT_MODERN_STATE", output,
            StringComparison.Ordinal);
        Assert.Contains("nointerpolation float4 vSpecular   : TEXCOORD10;", output,
            StringComparison.Ordinal);
        Assert.Contains("nointerpolation float4 vEnvMap        : TEXCOORD13;", output,
            StringComparison.Ordinal);
        Assert.Contains("nointerpolation float vSpecularLodFade : TEXCOORD15;", output,
            StringComparison.Ordinal);
        Assert.Contains("o.vSpecularLodFade = uUvScroll.z;", main, StringComparison.Ordinal);
        Assert.Contains("#ifndef REFERENCE_SPECIALIZED_DIRECT_VERTEX\n    // FormID-heatmap payload", main,
            StringComparison.Ordinal);
        Assert.Contains("#ifndef REFERENCE_SPECIALIZED_DIRECT_VERTEX\n    // The per-draw path uses", main,
            StringComparison.Ordinal);
        Assert.Contains("#ifndef REFERENCE_SPECIALIZED_DIRECT_VERTEX\n    float activeAdtUniformScale", main,
            StringComparison.Ordinal);
        Assert.Contains("#if !defined(REFERENCE_STARFIELD_DIFFUSE_LIT)\nbool IsTallGrassMaterial(",
            shader, StringComparison.Ordinal);
        Assert.DoesNotContain("SV_InstanceID", shader, StringComparison.Ordinal);
        Assert.DoesNotContain("uInstanceWorlds", shader, StringComparison.Ordinal);
    }

    [Fact]
    public void RendererAdmissionUsesAuthoredFactsAndFallsBackUnlessTheSpecializedPsoExists()
    {
        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var route = SourceContract.Extract(
            renderer,
            "private ID3D12PipelineState ResolveOpaquePipeline(",
            "private void ObserveBatchBuildActivity(");

        foreach (var factBinding in new[]
                 {
                     "HeatmapEnabled: _formIdHeatmapEnabled",
                     "IsScatteredGrass: isScatteredGrass",
                     "AlphaBlend: sub.AlphaBlend",
                     "IsDecal: sub.IsDecal",
                     "IsEmissive: sub.IsEmissive",
                     "IsLighting30: sub.IsLighting30",
                     "HasLighting30GlowMap: sub.Lighting30GlowMap is not null",
                     "HasEffectFalloff: sub.HasEffectFalloff",
                     "IsEffectTintNeutral: sub.EffectTint == Vector3.One",
                     "HasSoftParticle: sub.SoftParticle.Enabled",
                     "IsBillboard: sub.IsBillboard",
                     "IsLeafBillboard: sub.IsLeafBillboard",
                     "IsTallGrass: sub.IsTallGrass",
                     "IsParticle: sub.ParticleCenters is not null || sub.LiveParticles is not null",
                     "HasRuntimeSpeedTreeLod: sub.SpeedTreeLod is not null",
                     "HasClassicBasicShader: sub.ClassicBasicShaderMode != FnvClassicBasicShaderMode.None",
                     "HasClassicParallax: sub.ClassicParallaxHeightMap is not null",
                     "HasGradientMap: sub.GradientMap is not null",
                     "TextureFeatureMask: (uint)MathF.Round(sub.TextureState.Z)",
                     "HasBump: sub.HasBump",
                     "HasSpecularMap: sub.SpecularMap is not null",
                     "ModernEnvironmentMapDeclared: sub.EnvMap is not null",
                     "ModernEnvironmentMapScale: sub.EnvMapScale",
                     "WrapTextureU: !sub.ClampTextureU",
                     "WrapTextureV: !sub.ClampTextureV",
                     "AlphaTestEnabled: sub.AlphaState.Y >= 0f",
                     "AlphaTestFunction: sub.AlphaTestFunction",
                     "DoubleSided: sub.DoubleSided"
                 })
        {
            Assert.Contains(factBinding, route, StringComparison.Ordinal);
        }

        Assert.Contains("sub.ClassicEnvMap is not null ||", route, StringComparison.Ordinal);
        Assert.Contains("sub.ClassicEnvMask is not null ||", route, StringComparison.Ordinal);
        Assert.Contains("sub.ClassicEnvMapUsesWindowReflection ||", route, StringComparison.Ordinal);
        Assert.Contains("sub.ClassicEnvMapIsSphereMap", route, StringComparison.Ordinal);
        Assert.Contains("(!sub.UsesExternalEmittance || externalEmittanceFormId == 0)", route,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Resident", route, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Ready", route, StringComparison.OrdinalIgnoreCase);

        SourceContract.AssertOrder(
            route,
            "var facts = new ModernStandardOpaqueShaderFacts(",
            "var variant = ModernStandardOpaqueShaderPolicy.Resolve(in facts);",
            "_pipelines.TryGetStarfieldDiffuseLitPso(alphaGreater, doubleSided, out var starfieldPso)",
            "usesModernStandardShader = true;",
            "return starfieldPso!;",
            "usesModernStandardShader = false;",
            "return (sub.DoubleSided, sub.IsDecal) switch");

        // Both the normal build and shadow-only materialization must carry the immutable routing bit
        // into their batch. Residency may change later, but the authored classification must not.
        Assert.Equal(2, SourceContract.CountOccurrences(
            renderer, "ResolveOpaqueBatch(state, sub, in r, externalEmittanceFormId,"));
        Assert.Contains("sub, route.IsGrass, externalEmittanceFormId, out var usesModernStandardShader);",
            renderer, StringComparison.Ordinal);
        Assert.Equal(1, SourceContract.CountOccurrences(
            renderer, "state.Target.OpaqueBatches.GetOrCreate("));
        Assert.Equal(1, SourceContract.CountOccurrences(
            renderer, "usesModernStandardShader, externalEmittanceFormId);"));
        Assert.Contains("ResolveEffectTint(sub, batchState.ExternalEmittanceFormId)", renderer,
            StringComparison.Ordinal);
        Assert.Contains("ResolveEffectTint(draw.Submesh, draw.ExternalEmittanceFormId)", renderer,
            StringComparison.Ordinal);
        Assert.Contains("return source.TryResolve(", renderer, StringComparison.Ordinal);
    }

    [Fact]
    public void BatchIdentityFreezesSpecializationAndRendererReportsThePublicationCensus()
    {
        var registry = D3D12Source("OpaqueBatchRegistry12.cs");
        var order = SourceContract.Extract(
            registry,
            "public void OrderForSubmission(",
            "private static OpaqueSubmissionLane SubmissionLane(");
        var getOrCreate = SourceContract.Extract(
            registry,
            "public OpaqueBatchState GetOrCreate(",
            "private void PruneStaleBatches()");
        var renderer = D3D12Source("ReferenceRenderer12.cs");
        var draw = SourceContract.Extract(
            renderer,
            "private void DrawOpaqueBatches(",
            "private void DrawBlended(");

        Assert.Contains("bool UsesModernStandardShader,", registry, StringComparison.Ordinal);
        Assert.Contains("uint ExternalEmittanceFormId);", registry, StringComparison.Ordinal);
        Assert.Contains("public bool UsesModernStandardShader { get; } = usesModernStandardShader;",
            registry, StringComparison.Ordinal);
        Assert.Contains("usesModernStandardShader, externalEmittanceFormId);", getOrCreate,
            StringComparison.Ordinal);
        Assert.Contains("if (!batch.UsesModernStandardShader || batch.Instances.Count == 0)", order,
            StringComparison.Ordinal);
        Assert.Contains("ModernStandardBatchCount++;", order, StringComparison.Ordinal);
        Assert.Contains("ModernStandardInstanceCount += batch.Instances.Count;", order,
            StringComparison.Ordinal);

        SourceContract.AssertOrder(
            draw,
            "var activeBatches = _opaqueBatches.ActiveBatches;",
            "LastStats.ReferenceModernStandardShaderActive = _renderCache?.Game switch",
            "BethesdaGame.Starfield => _pipelines.StarfieldDiffuseLitOpaqueAvailable",
            "LastStats.ReferenceModernStandardBatches = _opaqueBatches.ModernStandardBatchCount;",
            "LastStats.ReferenceModernStandardInstances = _opaqueBatches.ModernStandardInstanceCount;",
            "var packetCensusDrawCursor = 0;");
        Assert.DoesNotContain("ReferenceModernStandardBatches++", draw, StringComparison.Ordinal);
        Assert.DoesNotContain("ReferenceModernStandardInstances +=", draw, StringComparison.Ordinal);
    }

    [Fact]
    public void ModernTelemetrySurvivesSnapshotTraceAndAggregateReset()
    {
        var stats = new WorldRenderStats
        {
            ReferenceModernStandardShaderActive = true,
            ReferenceModernStandardBatches = 17,
            ReferenceModernStandardInstances = 4096
        };

        var snapshot = stats.Snapshot();
        Assert.True(snapshot.ReferenceModernStandardShaderActive);
        Assert.Equal(17, snapshot.ReferenceModernStandardBatches);
        Assert.Equal(4096, snapshot.ReferenceModernStandardInstances);

        var fields = RendererProfilerTrace.StatsFields("refs.", snapshot);
        Assert.True(Assert.IsType<bool>(fields["refs.refModernStandardShaderActive"]));
        Assert.Equal(17, Assert.IsType<int>(fields["refs.refModernStandardBatches"]));
        Assert.Equal(4096, Assert.IsType<int>(fields["refs.refModernStandardInstances"]));

        stats.Reset();
        Assert.False(stats.ReferenceModernStandardShaderActive);
        Assert.Equal(0, stats.ReferenceModernStandardBatches);
        Assert.Equal(0, stats.ReferenceModernStandardInstances);

        var accumulator = SourceContract.ReadAppSource("FrameProfileAccumulator.cs");
        var add = SourceContract.Extract(accumulator, "internal void Add(", "internal bool TryFlush(");
        var reset = SourceContract.Extract(
            accumulator,
            "private void Reset()",
            "private static void IncrementHistogram");

        Assert.Contains("if (references.ReferenceModernStandardShaderActive)", add,
            StringComparison.Ordinal);
        Assert.Contains("_refModernStandardShaderActiveFrames++;", add, StringComparison.Ordinal);
        Assert.Contains("_refModernStandardBatches += references.ReferenceModernStandardBatches;", add,
            StringComparison.Ordinal);
        Assert.Contains("_refModernStandardInstances += references.ReferenceModernStandardInstances;", add,
            StringComparison.Ordinal);
        Assert.Contains(
            "[\"refsModernStandardShaderActiveRate\"] =\n" +
            "                Rate(_refModernStandardShaderActiveFrames, _refSampleFrames),",
            accumulator,
            StringComparison.Ordinal);
        Assert.Contains("[\"refsModernStandardBatchesAvg\"] = Avg(_refModernStandardBatches),",
            accumulator, StringComparison.Ordinal);
        Assert.Contains("[\"refsModernStandardInstancesAvg\"] = Avg(_refModernStandardInstances),",
            accumulator, StringComparison.Ordinal);
        Assert.Contains("modern={Avg(_refModernStandardBatches):0.0}/{Avg(_refModernStandardInstances):0.0}",
            accumulator, StringComparison.Ordinal);
        Assert.Contains("_refModernStandardShaderActiveFrames = 0;", reset, StringComparison.Ordinal);
        Assert.Contains("_refModernStandardBatches = 0;", reset, StringComparison.Ordinal);
        Assert.Contains("_refModernStandardInstances = 0;", reset, StringComparison.Ordinal);
    }

    private static string D3D12Source(string fileName)
    {
        return SourceContract.ReadSource(
            "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", fileName);
    }
}
