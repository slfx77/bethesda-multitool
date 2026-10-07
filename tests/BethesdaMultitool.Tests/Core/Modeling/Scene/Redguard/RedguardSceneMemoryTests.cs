using BethesdaMultitool.Core.Modeling;
using BethesdaMultitool.Core.Modeling.Scene;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Sources;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;

/// <summary>The Redguard pre-pass charges the bounds the read enforces, and the scene workflow routes a map to it.</summary>
public sealed class RedguardSceneMemoryTests
{
    /// <summary>
    ///     An admission-POLICY pin, not a measurement: selected payloads are charged per distinct mesh up to the aggregate
    ///     ceiling and every fixed allowance once, and ISLAND's counts (798,907 bytes, 468 meshes, 2,777 placements) land
    ///     on the 4 GiB floor. The values are hand-computed from the stated allowances, so this fact proves the formula is
    ///     the documented one and nothing about whether the bounds suffice; that ISLAND's conversion read fits its
    ///     estimate is measured by <see cref="RedguardSceneMemoryRetailTests" /> (Bucket-B).
    /// </summary>
    [Fact]
    public void Estimate_PinsTheAdmissionPolicy_SelectedPayloadsUpToTheAggregateCeiling()
    {
        const long mebibyte = 1024L * 1024;
        var small = RedguardSceneMemory.Estimate(1000, 3, 10);
        Assert.Equal(1000 + 3 * mebibyte, small.SourceBytes);
        Assert.Equal(16 * mebibyte + 8 * mebibyte + 1024 * mebibyte + 64 * mebibyte + 11 * 4096L +
                     BethesdaModelWorkflow.WriterWorkspaceBytes, small.CompanionBytes);
        Assert.Equal(1000 + 16 * mebibyte, RedguardSceneMemory.Estimate(1000, 100, 10).SourceBytes);
        var island = RedguardSceneMemory.Estimate(798907, 468, 2777);
        Assert.Equal(798907 + 16 * mebibyte, island.SourceBytes);
        Assert.Equal(ModelMemoryEstimate.MinimumAvailableBytes, island.RequiredAvailableBytes);
    }

    /// <summary>
    ///     The pre-pass answers for an RGM only (three distinct meshes charge three per-mesh bounds); the workflow estimate
    ///     routes the map to it, a BS6 level to the Battlespire pre-pass and anything else to the generic estimate.
    /// </summary>
    [Fact]
    public async Task TryEstimate_AnswersForMapsOnly_AndTheWorkflowRoutesThem()
    {
        var token = TestContext.Current.CancellationToken;
        await using var source = new InMemoryAssetSource("redguard-estimate");
        var map = RedguardSceneTestInstall.Map();
        var mapItem = ModelInputItem.File(new ModelSourceItem(source, source.Add("TEST.RGM", map)),
            Path.Combine(Path.GetTempPath(), "TEST.RGM"));
        Assert.True(RedguardSceneMemory.TryEstimate(mapItem, out var estimate, token));
        Assert.Equal(map.Length + 3L * RedguardSceneRob.MaximumMeshBytes, estimate!.SourceBytes);
        Assert.StartsWith("Redguard map pre-pass", BethesdaSceneWorkflow.EstimateMemory(mapItem, token).Evidence,
            StringComparison.Ordinal);

        var levelItem = ModelInputItem.File(new ModelSourceItem(source, source.Add("LEVEL.BS6",
            new Bs6TestLevelBuilder().Build())), Path.Combine(Path.GetTempPath(), "LEVEL.BS6"));
        Assert.False(RedguardSceneMemory.TryEstimate(levelItem, out var none, token));
        Assert.Null(none);
        Assert.StartsWith("Battlespire level pre-pass", BethesdaSceneWorkflow.EstimateMemory(levelItem, token).Evidence,
            StringComparison.Ordinal);

        var junkItem = ModelInputItem.File(new ModelSourceItem(source, source.Add("JUNK.RGM", [1, 2, 3])),
            Path.Combine(Path.GetTempPath(), "JUNK.RGM"));
        Assert.False(RedguardSceneMemory.TryEstimate(junkItem, out _, token));
        Assert.StartsWith("Scene item without a format pre-pass",
            BethesdaSceneWorkflow.EstimateMemory(junkItem, token).Evidence, StringComparison.Ordinal);
    }

    /// <summary>A canceled pre-pass opens nothing.</summary>
    [Fact]
    public async Task TryEstimate_PreCanceled_DoesNotOpen()
    {
        await using var source = new Bs6SceneTestSource();
        var item = ModelInputItem.File(new ModelSourceItem(source, source.Add("TEST.RGM", RedguardSceneTestInstall.Map())),
            Path.Combine(Path.GetTempPath(), "TEST.RGM"));
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => RedguardSceneMemory.TryEstimate(item, out _, cancellation.Token));
        Assert.Equal(0, source.Opens);
    }
}
