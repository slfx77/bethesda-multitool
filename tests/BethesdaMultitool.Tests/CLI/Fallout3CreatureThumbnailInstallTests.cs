using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Fallout3CreatureThumbnailInstallTests
{
    [Fact]
    public async Task InstallFolderComposesTheRadroachWithItsSourceMeshAndIdle()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));
        var data = Path.GetDirectoryName(master)!;
        var install = Directory.GetParent(data)!.FullName;
        var options = new ActorThumbnailBatchOptions(install, Path.GetTempPath(), size: 96, filter: "0001CF7C");
        var token = TestContext.Current.CancellationToken;
        var opened = await ActorThumbnailInstall.OpenAsync(options, token);
        using var service = opened.Service;
        Assert.Equal(BethesdaGame.Fallout3, service.Game);
        var actor = Assert.Single(ActorThumbnailBatch.Select(service.GetNpcList(), options.Filter, options.Limit));
        Assert.True(actor.IsCreature);
        Assert.Equal(0x0001CF7Cu, actor.FormId);
        Assert.Equal("CrRadroach", actor.EditorId);
        NpcNativeCapturePolicy.ValidateSelection(service.Game, hasNpcs: false, hasCreatures: true);

        var scene = service.BuildCreatureViewerScene(actor.FormId, cancellationToken: token);
        Assert.NotNull(scene);
        Assert.Equal(BethesdaViewerScenePurpose.CreatureAppearance, scene.Purpose);
        Assert.Contains(scene.MeshParts, part => part.Skin is not null && part.Submesh.Triangles.Length >= 3 &&
            string.Equals(part.Submesh.SourceNifPath, @"meshes\creatures\radroach\roach.nif",
                StringComparison.OrdinalIgnoreCase));
        const string idle = @"meshes\creatures\radroach\mtidle.kf";
        Assert.Equal(idle, scene.ActorIdlePose?.SourcePath, StringComparer.OrdinalIgnoreCase);
        Assert.Null(scene.ModelFamilyAnimations);

        var interactive = service.BuildCreatureViewerScene(actor.FormId, cancellationToken: token,
            includeModelFamilyAnimations: true);
        Assert.NotNull(interactive);
        Assert.Null(interactive.ModelFamilyAnimations);
        var catalog = service.DiscoverModelFamilyAnimations(interactive, token);
        Assert.NotNull(catalog);
        interactive.SetModelFamilyAnimations(catalog);
        var asset = Assert.Single(catalog.Animations,
            entry => string.Equals(entry.VirtualPath, idle, StringComparison.OrdinalIgnoreCase));
        var binding = service.LoadModelFamilyAnimation(interactive, asset, token);
        Assert.True(binding.HasAcceptedClips, binding.Summary);
        Assert.Contains(binding.Reports, report => report.BoundTrackCount > 0);
    }
}
