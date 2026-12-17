// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Retail Fallout 4 people stand in their body subgraph's idle instead of the skeleton's pose.</summary>
/// <param name="output">Receives each person's scene notes and extent.</param>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutStandingPoseRetailTests(ITestOutputHelper output)
{
    /// <summary>
    ///     Piper (a confident woman) and Nick Valentine (a race that borrows the human table) each stand in their idle:
    ///     the arms come down, so the person is less than half as wide as tall, where the skeleton's pose is wider.
    /// </summary>
    [Fact]
    public Task PiperAndNickStandInTheirIdles() => StandInTheirIdles(RealAssetPaths.Masters.Fallout4(),
        "Installed Fallout4.esm", [(0x00002F1Eu, @"\mt\confident\female\"), (0x00002F24u, @"\mt\neutral\")]);

    /// <summary>Fallout 76 keeps its idles and rigs as Havok 2015.1 tag files: Duchess, a woman, stands in the player's female idle.</summary>
    [Fact]
    public Task DuchessStandsInHerIdle() => StandInTheirIdles(RealAssetPaths.Masters.SeventySix(),
        "Installed SeventySix.esm", [(0x00405EA1u, @"\mt\player\female\")]);

    private async Task StandInTheirIdles(string? master, string what, (uint FormId, string Folder)[] people)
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
        foreach (var (formId, folder) in people)
        {
            foreach (var bindPose in new[] { true, false })
            {
                var scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(formId, false, false, false,
                    bindPose, cancellationToken: token));
                var size = Assert.NotNull(scene.Bounds).Size;
                output.WriteLine($"{formId:X8} bind pose {bindPose}: {size.X:F1} x {size.Y:F1} x {size.Z:F1}");
                foreach (var note in scene.SourceNotes)
                {
                    output.WriteLine($"  {note}");
                }
                Assert.Empty(scene.AnimationClips);
                var posed = scene.SourceNotes.Where(note => note.StartsWith("Posed with the standing clip ", StringComparison.Ordinal));
                if (bindPose)
                {
                    Assert.Empty(posed);
                    Assert.True(size.X > size.Z * 0.55f);
                }
                else
                {
                    Assert.Contains(folder + FalloutActorStandingPose.StandingClip, Assert.Single(posed),
                        StringComparison.OrdinalIgnoreCase);
                    Assert.True(size.X < size.Z * 0.45f);
                }
            }
        }
    }
}
