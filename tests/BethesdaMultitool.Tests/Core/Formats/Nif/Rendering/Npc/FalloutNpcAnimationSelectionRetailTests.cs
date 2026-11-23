using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutNpcAnimationSelectionRetailTests
{
    [Theory]
    [InlineData(BethesdaGame.Fallout3, 0x00000A60u)] // Lucas Simms
    [InlineData(BethesdaGame.FalloutNewVegas, 0x00092BD2u)] // Boone
    public async Task SelectingTheForwardWalkMovesTheActorsFoot(BethesdaGame game, uint formId)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = game == BethesdaGame.Fallout3 ? RealAssetPaths.Masters.Fallout3() : RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage($"Installed {game} master and mesh archive"));
        var install = new FileInfo(master!).Directory!.Parent!.FullName;
        var token = TestContext.Current.CancellationToken;
        var opened = await ActorThumbnailInstall.OpenAsync(new(install, Path.GetTempPath()), token);
        using var service = opened.Service;
        Assert.Equal(game, service.Game);

        var scene = service.BuildViewerScene(formId, headOnly: false, noEquip: false, noWeapon: false,
            cancellationToken: token, includeModelFamilyAnimations: true);
        Assert.NotNull(scene);
        Assert.Equal(BethesdaViewerActorIdleOutcome.Playing, service.AttachAuthoredIdleAnimation(scene, token).Outcome);
        Assert.Null(scene.ModelFamilyAnimations);
        var catalog = service.DiscoverModelFamilyAnimations(scene, token);
        Assert.NotNull(catalog);
        scene.SetModelFamilyAnimations(catalog);
        const string walkPath = @"meshes\characters\_male\locomotion\male\mtforward.kf";
        var walk = Assert.Single(catalog.Animations,
            asset => string.Equals(asset.VirtualPath, walkPath, StringComparison.OrdinalIgnoreCase));
        var binding = service.LoadModelFamilyAnimation(scene, walk, token);
        var clip = Assert.Single(binding.AcceptedClips);
        Assert.True(clip.Duration > 0);
        Assert.True(scene.TryGetNodeIndex("Bip01 L Foot", out var foot));

        var evaluator = new BethesdaViewerAnimationPoseEvaluator(
            scene.Nodes.Select(static node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(static node => node.ParentIndex).ToArray(), clip);
        var worlds = new Matrix4x4[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0f, worlds);
        var start = worlds[foot].Translation;
        var furthest = 0f;
        for (var step = 1; step <= 3; step++)
        {
            evaluator.EvaluateNodeWorlds(clip.Duration * step / 4f, worlds);
            furthest = MathF.Max(furthest, Vector3.Distance(start, worlds[foot].Translation));
        }
        Assert.True(furthest > 0.001f, $"The selected walk moved the left foot only {furthest:G5} units.");
    }
}
