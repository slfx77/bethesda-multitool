// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Standing Fallout 4 and 76 people wear their cloth bones where each cloth's Animate state puts them.</summary>
/// <param name="output">Receives each person's scene notes.</param>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutClothBonesRetailTests(ITestOutputHelper output)
{
    /// <summary>A crouching Scorched in Mrs. Claus's dress (Fallout 76): the apron and skirt bones follow its legs.</summary>
    [Fact]
    public Task AScorchedInMrsClausDressPlacesItsApronAndSkirt() => Places(RealAssetPaths.Masters.SeventySix(),
        "Installed SeventySix.esm", 0x00509711u,
        ["Placed 12 bones of the cloth MrsClausM_Apron of ", "Placed 50 bones of the cloth MrsClausM_Skirt of "]);

    /// <summary>Nick Valentine (Fallout 4) wears his coat's duster and belt where they fall; the coat's model has 39 of the duster's 40 bones.</summary>
    [Fact]
    public Task NickValentinesCoatPlacesItsDusterAndBelt() => Places(RealAssetPaths.Masters.Fallout4(),
        "Installed Fallout4.esm", 0x00002F24u,
        ["Placed 39 bones of the cloth Duster of ", "Placed 3 bones of the cloth Belt of "]);

    private async Task Places(string? master, string what, uint formId, string[] expected)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage(what));
        var archives = BsaDiscovery.Discover(master!);
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        // The shared cache owns this result and its mapping: never disposed here.
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.NotNull(loaded.Accessor);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        using var service = Assert.IsType<NpcBrowserService>(NpcBrowserService.TryCreateFromResolver(resolver,
            master!, archives, cancellationToken: token));
        var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(formId, false, false, false, false,
            cancellationToken: token));
        foreach (var note in scene.SourceNotes)
        {
            output.WriteLine(note);
        }
        foreach (var start in expected)
        {
            Assert.Single(scene.SourceNotes, note => note.StartsWith(start, StringComparison.Ordinal));
        }
    }
}
