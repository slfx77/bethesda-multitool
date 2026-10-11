using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Slfx77.Multitool.Core.Browsing;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

/// <summary>
///     The installed New Vegas master's plugin node lists exactly the actors the Actors tab lists (plan slice A9, opt-in with
///     <c>RUN_BUCKET_B=1</c>): the record source is built through the Actors tab's own route for an opened plugin
///     (<see cref="AssetSourceDiscovery" /> with loose files mounted, then <see cref="NpcBrowserService.TryCreateFromAnalyzedEsm" />),
///     the tree is the one Explore mounts for the plugin (<see cref="ExploreSourcePlanner" />, <see cref="BethesdaBrowseSource" />),
///     and the plugin node is found by its loose file.
///     <para>
///         Pinned counts: 3,816 NPC_ and 1,578 CREA records, measured on 2026-10-10 with read-only Python over the installed
///         FalloutNV.esm (245,650,747 bytes) by walking every GRUP and counting the records of each type; none carries the
///         deleted flag. The appearance index admits every NPC_ record whose data decodes and every CREA record with an
///         Editor ID, a name, a skeleton or a body model, which every retail record has, so the list and the census agree.
///         The equalities with the service's own counts are asserted first, so a changed master fails on the pin alone.
///     </para>
/// </summary>
[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class AssetActorBranchRetailTests
{
    private const int MeasuredNpcRecords = 3816;
    private const int MeasuredCreatureRecords = 1578;

    [Fact]
    public async Task FalloutNewVegas_ThePluginNodeListsExactlyTheActorsTabsActors()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));
        var cancellationToken = TestContext.Current.CancellationToken;

        // The Actors tab's record source for the opened plugin.
        var discovery = AssetSourceDiscovery.Discover(master, includeLooseFiles: true,
            cancellationToken: cancellationToken);
        var loaded = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var accessor = loaded.Accessor ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        using var service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(accessor),
            loaded.RawResult.FileSize, scan, scan.BigEndianRecords > 0, master, discovery,
            cancellationToken: cancellationToken);
        Assert.NotNull(service);
        var rows = service.GetNpcList();

        // The Assets pane's tree for the same opening.
        await using var browser = new BrowserSession();
        var source = BethesdaBrowseSource.Open(ExploreSourcePlanner.Create(master, cancellationToken));
        await browser.ReplaceAsync(source, cancellationToken);
        var plugin = AssetActorBranch.FindPlugin(source.Session.Root, master);
        Assert.NotNull(plugin);
        Assert.Equal(AssetNodeKind.Plugin, plugin.Kind);

        var branch = AssetActorBranch.Create(plugin, rows, static _ => null);

        Assert.Equal(service.NpcCount + service.CreatureCount, rows.Count);
        Assert.Equal(rows.Count, branch.Actors.Count);
        Assert.Equal(service.NpcCount, branch.NpcCount);
        Assert.Equal(service.CreatureCount, branch.CreatureCount);
        Assert.Equal(rows.Select(static row => row.FormId).Order(),
            branch.Actors.Select(node => Actor(branch, node).FormId).Order());
        Assert.Equal(rows.Count,
            Assert.Single(AssetKindCensus.Present(source.Session.Root, branch), count => count.Kind == AssetNodeKind.Actor)
                .Count);
        Assert.Equal(MeasuredNpcRecords, branch.NpcCount);
        Assert.Equal(MeasuredCreatureRecords, branch.CreatureCount);
    }

    private static NpcListItem Actor(AssetActorBranch branch, AssetNode node)
    {
        Assert.True(branch.TryGetActor(node, out var actor));
        return actor;
    }
}
