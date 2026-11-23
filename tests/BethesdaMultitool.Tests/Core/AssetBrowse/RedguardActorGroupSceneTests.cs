using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Tests.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Tests.Core.Worlds.Redguard;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.AssetBrowse;

public sealed class RedguardActorGroupSceneTests
{
    [Fact]
    public void RepeatedOccurrencesReuseCompleteMaterialPartsAcrossTwoSources()
    {
        using var install = new RedguardWorldTestData.Install();
        foreach (var (path, bytes) in RedguardSceneTestInstall.Standard().Files) install.Write(path, bytes);
        var actor = new RedguardActorModel("TEST", "AVIK", "actor", 1, null);
        var group = new RedguardActorGroupSequence(7, 3,
            [new(1, "wall", 0, 2), new(0, "actor", 0, 0), new(0, "ACTOR", 1, 1), new(0, "ACTOR", 0, 0)], 1);
        var token = TestContext.Current.CancellationToken;
        var scene = RedguardActorPreviewSource.LoadGroup(install.Root, actor, group, 12, token);
        var clip = Assert.Single(scene.AnimationClips);
        var frames = Assert.IsType<BethesdaViewerMeshFrameSequence>(clip.MeshFrames);
        Assert.Equal(1f, clip.EndTime);
        Assert.Equal(0.25f, frames.LoopStartTime);
        Assert.True(clip.Loops);

        var wall = frames.FrameAt(0f);
        var first = frames.FrameAt(0.25f);
        var rest = frames.FrameAt(0.5f);
        Assert.Equal(0, rest.FirstPart);
        Assert.Equal(rest.PartCount, scene.RestMeshPartCount);
        Assert.Equal(first.FirstPart, frames.FrameAt(0.75f).FirstPart);
        Assert.Equal(rest.PartCount + first.PartCount + wall.PartCount, scene.MeshParts.Count);
        Compare(wall, "wall", 0);
        Compare(first, "actor", 0);
        Compare(rest, "actor", 1);

        void Compare(BethesdaViewerMeshFrame pose, string stem, int frame)
        {
            var still = RedguardActorPreviewSource.Load(install.Root, actor with { Mesh = stem, Frame = frame }, token);
            Assert.Equal(still.MeshParts.Count, pose.PartCount);
            for (var i = 0; i < pose.PartCount; i++)
            {
                var expected = still.MeshParts[i].Submesh;
                var actual = scene.MeshParts[pose.FirstPart + i].Submesh;
                Assert.Equal(expected.Positions, actual.Positions);
                Assert.Equal(expected.Normals, actual.Normals);
                Assert.Equal(expected.UVs, actual.UVs);
                Assert.Equal(expected.Triangles, actual.Triangles);
                Assert.Equal(expected.DiffuseTexturePath, actual.DiffuseTexturePath);
                if (actual.DiffuseTexturePath is { Length: > 0 } texture)
                {
                    // A scene keys its generated textures by the normalized lookup path, as the renderer asks for them.
                    Assert.True(still.TryGetGeneratedTexture(texture, out var expectedTexture));
                    Assert.True(scene.TryGetGeneratedTexture(texture, out var actualTexture));
                    Assert.Equal(expectedTexture!.Pixels, actualTexture!.Pixels);
                }
            }
        }
    }

    [Fact]
    public void InlineMeshCannotSupplyAnotherPoseAndSourceBudgetPrecedesLooseDecode()
    {
        using var install = new RedguardWorldTestData.Install();
        foreach (var (path, bytes) in RedguardSceneTestInstall.Standard().Files) install.Write(path, bytes);
        var actor = new RedguardActorModel("TEST", "AVIK", "actor", 1, null);
        var token = TestContext.Current.CancellationToken;
        var bad = new RedguardActorGroupSequence(1, 1, [new(0, "wall", 1, 1)], null);
        Assert.Throws<InvalidDataException>(() => RedguardActorPreviewSource.LoadGroup(install.Root, actor, bad, 12, token));

        var archive = Path.Combine(install.Root, RedguardSceneTestInstall.RobPath);
        using var library = RedguardMeshLibrary.Open(archive, install.Root, token);
        Assert.Throws<NotSupportedException>(() => library.MeasureFrameSource("actor", 1, remainingBytes: 1));
        Assert.NotNull(library.ResolveFrame("actor", 1));
    }

    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void IslandAvikPlaybackUsesTheOriginalFifteenPoses()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var token = TestContext.Current.CancellationToken;
        var actor = new RedguardActorModel("ISLAND", "AVIK", "avika001", 1, null);
        var catalog = RedguardActorAnimationCatalog.Load(root, actor, token);
        var group = Assert.Single(catalog.Groups, item => item.GroupId == 1);
        var scene = RedguardActorPreviewSource.LoadGroup(root, actor, group, catalog.TicksPerSecond, token);
        var clip = Assert.Single(scene.AnimationClips);
        var sequence = Assert.IsType<BethesdaViewerMeshFrameSequence>(clip.MeshFrames);
        Assert.Equal(15f / catalog.TicksPerSecond, clip.EndTime);
        Assert.Equal(0f, sequence.LoopStartTime);
        var poses = Enumerable.Range(0, 15).Select(index =>
            sequence.FrameAt((index + 0.5f) / catalog.TicksPerSecond)).ToArray();
        Assert.Equal(15, poses.Select(pose => (pose.FirstPart, pose.PartCount)).Distinct().Count());
        Assert.NotEmpty(scene.GeneratedTextures);
        foreach (var index in new[] { 0, 7, 14 })
        {
            var expected = RedguardActorPreviewSource.Load(root, actor with { Frame = 35 + index }, token);
            var pose = poses[index];
            Assert.Equal(expected.MeshParts.Count, pose.PartCount);
            for (var part = 0; part < pose.PartCount; part++)
                Assert.Equal(expected.MeshParts[part].Submesh.Positions, scene.MeshParts[pose.FirstPart + part].Submesh.Positions);
        }
    }
}
