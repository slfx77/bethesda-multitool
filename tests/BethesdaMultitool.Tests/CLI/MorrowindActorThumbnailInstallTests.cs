using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Thumbnails;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.CLI;

/// <summary>Opens the original installation through the thumbnail command's normal actor-service entry point.</summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class MorrowindActorThumbnailInstallTests
{
    [Fact]
    public async Task DefaultInstallUsesOnlyBaseMasterAndBuildsNpcAndCreatureScenes()
    {
        var master = RequireMaster();
        var options = Options(master);
        var opened = await ActorThumbnailInstall.OpenAsync(options, TestContext.Current.CancellationToken);
        using var service = opened.Service;

        Assert.Equal(BethesdaGame.Morrowind, service.Game);
        Assert.Equal(master, opened.Primary, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(master, Assert.Single(opened.Sources), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(ActorThumbnailSourceKind.Plugin, opened.Records.Kind);
        Assert.True(opened.Records.IsStated);
        Assert.Equal(master, Assert.Single(opened.Records.Files).FullPath, StringComparer.OrdinalIgnoreCase);
        var actors = service.GetNpcList();
        var caius = Assert.Single(actors, actor => !actor.IsCreature &&
            string.Equals(actor.EditorId, "caius cosades", StringComparison.OrdinalIgnoreCase));
        var mudcrab = Assert.Single(actors, actor => actor.IsCreature &&
            string.Equals(actor.EditorId, "mudcrab", StringComparison.OrdinalIgnoreCase));
        Assert.All(actors, actor => Assert.Equal(0u, actor.FormId >> 24));

        var npcScene = service.BuildViewerScene(caius.FormId, headOnly: false, noEquip: false, noWeapon: false,
            cancellationToken: TestContext.Current.CancellationToken);
        AssertDrawable(npcScene, BethesdaViewerScenePurpose.NpcAppearance);
        Assert.Null(service.MorrowindRefusal(caius.FormId));
        var creatureScene = service.BuildCreatureViewerScene(mudcrab.FormId,
            cancellationToken: TestContext.Current.CancellationToken);
        AssertDrawable(creatureScene, BethesdaViewerScenePurpose.CreatureAppearance);
        Assert.Null(service.MorrowindRefusal(mudcrab.FormId));
        Assert.False(Directory.Exists(options.Output));
    }

    [Fact]
    public async Task ExplicitBaseAndTribunalKeepTheirExactOrderAndIncludeExpansionActors()
    {
        var master = RequireMaster();
        var tribunal = RequireTribunal(master);
        var options = Options(master, ["Morrowind.esm;Tribunal.esm"]);
        var opened = await ActorThumbnailInstall.OpenAsync(options, TestContext.Current.CancellationToken);
        using var service = opened.Service;

        Assert.Equal(BethesdaGame.Morrowind, service.Game);
        Assert.Equal(master, opened.Primary, StringComparer.OrdinalIgnoreCase);
        string[] expected = [master, tribunal];
        Assert.Equal(expected, opened.Sources, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(ActorThumbnailSourceKind.LoadOrder, opened.Records.Kind);
        Assert.True(opened.Records.IsStated);
        Assert.Equal(expected, opened.Records.Files.Select(file => file.FullPath), StringComparer.OrdinalIgnoreCase);
        var actors = service.GetNpcList();
        Assert.Contains(actors, actor => !actor.IsCreature &&
            string.Equals(actor.EditorId, "caius cosades", StringComparison.OrdinalIgnoreCase));
        // Both masters define Achel. The thumbnail list must expose Tribunal's winning definition once.
        var achel = Assert.Single(actors, actor =>
            string.Equals(actor.EditorId, "achel", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1u, achel.FormId >> 24);
        Assert.All(actors, actor => Assert.InRange(actor.FormId >> 24, 0u, 1u));
        Assert.False(Directory.Exists(options.Output));
    }

    [Fact]
    public async Task ExplicitExpansionBeforeItsMasterIsRefusedWithoutOpeningAService()
    {
        var master = RequireMaster();
        RequireTribunal(master);
        var options = Options(master, ["Tribunal.esm;Morrowind.esm"]);

        var error = await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            var opened = await ActorThumbnailInstall.OpenAsync(options, TestContext.Current.CancellationToken);
            opened.Service.Dispose(); // Own an unexpected successful result too.
        });

        Assert.Contains("Morrowind.esm", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("must precede", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Tribunal.esm", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(options.Output));
    }

    private static void AssertDrawable(BethesdaViewerScene? scene, BethesdaViewerScenePurpose purpose)
    {
        Assert.NotNull(scene);
        Assert.Equal(BethesdaGame.Morrowind, scene.Game);
        Assert.Equal(purpose, scene.Purpose);
        Assert.Contains(scene.MeshParts, part => part.Submesh.Positions.Length >= 9);
    }

    private static ActorThumbnailBatchOptions Options(string master, string[]? loadOrder = null)
    {
        var install = Directory.GetParent(Path.GetDirectoryName(master)!)!.FullName;
        var unusedOutput = Path.Combine(Path.GetTempPath(), "morrowind-thumbnail-open-" + Guid.NewGuid().ToString("N"));
        return new ActorThumbnailBatchOptions(install, unusedOutput, loadOrder: loadOrder);
    }

    private static string RequireMaster()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Morrowind();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Morrowind.esm"));
        return master;
    }

    private static string RequireTribunal(string master)
    {
        var tribunal = Path.Combine(Path.GetDirectoryName(master)!, "Tribunal.esm");
        Assert.SkipWhen(!File.Exists(tribunal), RealAssetPaths.SkipMessage("Installed Tribunal.esm"));
        return tribunal;
    }
}
