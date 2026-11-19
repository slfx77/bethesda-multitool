using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.D3D12;

/// <summary>Device-only call boundaries around the portable routing cache.</summary>
public sealed class ReferenceOpaqueBatchRoutingSourceContractTests
{
    [Fact]
    public void EveryAdvanceClearsBorrowedRoutesBeforeWorkAndOnAllExitPaths()
    {
        var advance = SourceContract.Extract(Renderer(), "private BatchBuildAdvanceResult AdvanceBatchBuild(",
            "private BatchMeshSnapshot ResolveBatchMesh(");
        SourceContract.AssertOrder(advance,
            "_opaqueRoutes.Clear();", "try", "while (true)", "catch", "finally",
            "_opaqueRoutes.Clear();");
        Assert.Contains("state.Target.ReleaseMeshSnapshots();", advance, StringComparison.Ordinal);
        var release = SourceContract.Extract(Renderer(), "private void ReleaseBatchResidency()",
            "private void RetainPublishedMeshesForRecording()");
        Assert.Contains("_opaqueRoutes.ReleaseScratch();", release, StringComparison.Ordinal);
    }

    [Fact]
    public void MainAndShadowShareOnlyRoutingAndKeepPerPlacementWork()
    {
        var renderer = Renderer();
        var main = SourceContract.Extract(renderer, "private void ProcessMainBatchReference(",
            "private void TraceReferenceTextureOverrides(");
        var shadow = SourceContract.Extract(renderer, "private void ProcessShadowBatchReference(",
            "private OpaqueBatchState ResolveOpaqueBatch(");
        SourceContract.AssertOrder(main, "ResolveBatchMesh(", "if (mesh is null)",
            "if (!snapshot.TexturesReady)", "var instancedGrass =", "new BlendedReferenceDraw(",
            "ResolveOpaqueBatch(state, sub, in r, externalEmittanceFormId, instancedGrass)",
            "OpaqueBatchRegistry12.ObserveFrontToBackDepth(", "batch.Instances.Add(relWorldMatrix);",
            "batch.InstanceBounds.Add(referenceBounds);");
        SourceContract.AssertOrder(shadow, "ResolveBatchMesh(", "if (mesh is null)",
            "if (sub.AlphaRenderMode == NifAlphaRenderMode.Blend || sub.IsBillboard || sub.IsDecal",
            "ResolveOpaqueBatch(state, sub, in r, externalEmittanceFormId, instancedGrass: false)",
            "batch.ShadowOnlyInstances.Add(relWorldMatrix);", "batch.ShadowOnlyPhysicsLiteSeeds.Add(r.FormId);");
    }

    [Fact]
    public void MutableMaterialAndAuthoredPlacementVariantsRemainInTheLookup()
    {
        var route = SourceContract.Extract(Renderer(), "private OpaqueBatchState ResolveOpaqueBatch(",
            "private ID3D12PipelineState ResolveOpaquePipeline(");
        SourceContract.AssertOrder(route, "new ReferenceOpaqueBatchRoute(",
            "reference.IsGrass,", "instancedGrass,",
            "GrassDistanceCullPolicy.UsesEnvelope(reference.IsGrass, in _grassDistanceEnvelope)",
            "usesTallGrassWind,", "FnvTallGrassWind.SanitizeWaveMultiplier(reference.GrassWaveMultiplier)",
            "externalEmittanceFormId,", "(uint)MathF.Round(sub.TextureState.Z)",
            "BitConverter.SingleToInt32Bits(sub.EffectiveSpecular.W)", "_opaqueRoutes.GetOrCreate(");
        SourceContract.AssertOrder(route, "ResolveOpaquePipeline(", "if (route.InstancedBlendGrass)",
            "_pipelines.GetBlendDepthWritePipeline(", "else if (route.IsGrass && sub.AlphaTest && !sub.IsDecal)",
            "_pipelines.GetGrassCutoutPso(sub.DoubleSided)", "state.Target.OpaqueBatches.GetOrCreate(");
    }

    private static string Renderer() => SourceContract.ReadSource(
        "src", "BethesdaMultitool", "Core", "Formats", "Nif", "Rendering", "D3D12", "ReferenceRenderer12.cs");
}
