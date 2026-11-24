using System.Numerics;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Classic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Camera;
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

    /// <summary>
    ///     GUARDCT1's sword is not an attached item: it is part of his own vertex-animated mesh, the GARDA001.3DC planes of
    ///     texture archive 404, record 34, and every pose of group 8 (GARDA001 frames 88 to 99) draws it. Group 8 holds the
    ///     blade almost straight along the actor viewer's opening sight line (the asset orbit, azimuth 315 and elevation
    ///     30), so from that eye it is seen end on, behind the hilt: the farthest pair of blade vertices lies 12.3 degrees
    ///     off that line in each of the twelve poses and 50.0 degrees off it at rest (measured 2026-11-24).
    /// </summary>
    [Fact]
    [Trait("Category", TestCategories.BucketB)]
    public void CatacombGuardHoldsHisSwordAlongTheOpeningSightLineInGroupEight()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var root = RealAssetPaths.Classics.Redguard();
        Assert.SkipWhen(root is null, RealAssetPaths.SkipMessage("Redguard"));
        var token = TestContext.Current.CancellationToken;
        var actor = new RedguardActorModel("CATACOMB", "GUARDCT1", "garda001", 1, null);
        var catalog = RedguardActorAnimationCatalog.Load(root, actor, token);
        var group = Assert.Single(catalog.Groups, item => item.GroupId == 8);
        Assert.Equal(Enumerable.Range(88, 12), group.Frames.Select(frame => frame.Frame));
        var scene = RedguardActorPreviewSource.LoadGroup(root, actor, group, catalog.TicksPerSecond, token);
        var sequence = Assert.IsType<BethesdaViewerMeshFrameSequence>(Assert.Single(scene.AnimationClips).MeshFrames);
        var orbit = BethesdaViewerPresentationPolicy.ResolveInitialOrbit(scene.Purpose, dedicatedRawSky: false);
        var sight = -OrthoViewProjBuilder.EyeDirection(orbit.AzimuthDegrees, orbit.ElevationDegrees);

        Assert.True(BladeAlignment(0, scene.RestMeshPartCount!.Value) < MathF.Cos(40f * MathF.PI / 180f));
        for (var index = 0; index < group.Frames.Count; index++)
        {
            var pose = sequence.FrameAt((index + 0.5f) * group.TicksPerFrame / catalog.TicksPerSecond);
            Assert.True(BladeAlignment(pose.FirstPart, pose.PartCount) > MathF.Cos(15f * MathF.PI / 180f));
        }

        // The absolute cosine between the sight line and the farthest pair of one pose's blade vertices.
        float BladeAlignment(int firstPart, int partCount)
        {
            var blade = Assert.Single(Enumerable.Range(firstPart, partCount),
                part => scene.MeshParts[part].Submesh.ShapeName == "archive404_record34");
            var positions = scene.MeshParts[blade].Submesh.Positions;
            var axis = Vector3.Zero;
            for (var a = 0; a < positions.Length; a += 3)
            {
                for (var b = a + 3; b < positions.Length; b += 3)
                {
                    var between = new Vector3(positions[b] - positions[a], positions[b + 1] - positions[a + 1],
                        positions[b + 2] - positions[a + 2]);
                    if (between.LengthSquared() > axis.LengthSquared())
                    {
                        axis = between;
                    }
                }
            }

            return MathF.Abs(Vector3.Dot(Vector3.Normalize(axis), sight));
        }
    }
}
