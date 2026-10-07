using BethesdaMultitool.Core.Formats.Esm.Models.Records.Item;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Esm.Plugin.AssetPacking;

/// <summary>
///     The typed asset-path walk against the frozen reflection walker over the installed Fallout: New Vegas master.
///     Every shape a real parse stores must be one the collector walks (anything else throws), and walking it must give
///     the same paths, evidence and source references as reflection did.
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", TestCategories.BucketB)]
public sealed class AssetPathCollectorRetailParityTests
{
    /// <summary>
    ///     <c>Collect</c> and <c>CollectRecordSources</c> over the installed <c>FalloutNV.esm</c> match the reflection
    ///     walker; the morph siblings <c>Collect</c> derives after the record walk are checked as such.
    /// </summary>
    /// <returns>A task that completes when the comparison has run.</returns>
    [Fact]
    public async Task Collect_MatchesTheFrozenReflectionWalker_OnTheRetailFnvMaster()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var esm = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(esm is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));

        // Never disposed: RealAssetEsmCache owns the result and shares it across this collection.
        var result = await RealAssetEsmCache.LoadAsync(esm, TestContext.Current.CancellationToken);
        var run = AssetPathCollectorParityTests.Run(result.Records);

        AssetPathCollectorParityTests.AssertNoDifferences(run.Differences());
        Assert.NotEmpty(run.ExpectedPaths);
        Assert.Contains(run.ExpectedSources, static reference => reference.Owner is WeaponRecord);
    }
}
