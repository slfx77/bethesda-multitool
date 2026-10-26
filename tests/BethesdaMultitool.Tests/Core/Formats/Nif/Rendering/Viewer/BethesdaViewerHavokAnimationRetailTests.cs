// SPDX-License-Identifier: 0BSD
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Original clip/skeleton binding to the original installed NIF graph, without running a renderer or export.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class BethesdaViewerHavokAnimationRetailTests
{
    /// <summary>All 99 original tracks survive named native application, including the authored nonunit NIF hand scales.</summary>
    [Fact]
    public async Task OriginalFemaleIdleBindsCompleteHkxHierarchyToOriginalNif()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var directory = Environment.GetEnvironmentVariable("BMT_HAVOK2010_ORACLE_DIR");
        Assert.SkipWhen(string.IsNullOrWhiteSpace(directory), "Set BMT_HAVOK2010_ORACLE_DIR to the retained original source directory.");
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes"));
        var token = TestContext.Current.CancellationToken;
        var clipBytes = await File.ReadAllBytesAsync(Path.Combine(directory!, "meshes", "actors", "character",
            "animations", "female", "mt_idle.hkx"), token);
        var skeletonBytes = await File.ReadAllBytesAsync(Path.Combine(directory!, "meshes", "actors", "character",
            "character assets female", "skeleton_female.hkx"), token);
        Assert.Equal("348e928bc36a4410f61157d8110666ab8d7e4d684fa49c5ced22954c8b4ff835",
            Convert.ToHexStringLower(SHA256.HashData(clipBytes)));
        Assert.Equal("4478577f9cf8f02904b8d3538bf872f0251c1d0d81d38ae2b3d18a739af904f8",
            Convert.ToHexStringLower(SHA256.HashData(skeletonBytes)));
        using var meshes = archives.MeshPlan is { } plan
            ? MeshArchiveSet.Open(plan)
            : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], archives.MeshesBsaPaths.Skip(1).ToArray());
        var source = NpcMeshHelpers.LoadNifRawFromBsa(
            @"meshes\actors\Character\Character Assets Female\skeleton_female.nif", meshes);
        Assert.NotNull(source);
        Assert.False(source.Value.Info.IsBigEndian);
        Assert.Equal(0x14020007u, source.Value.Info.BinaryVersion);
        Assert.Equal(12u, source.Value.Info.UserVersion);
        Assert.Equal(83u, source.Value.Info.BsVersion);
        var extracted = NifExportExtractor.Extract(source.Value.Data, source.Value.Info);
        var originalNodes = new GlbScene();
        NifExportSceneBuilder.AddNodes(originalNodes, extracted.Nodes, GlbNodeKind.Skeleton);
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(originalNodes, "Original female skeleton",
            BethesdaViewerScenePurpose.NpcAppearance, game: BethesdaGame.Skyrim);
        var payload = BethesdaViewerHavokAnimation.Create(Havok2010PackfileReader.Read(clipBytes, token),
            Havok2010PackfileReader.Read(skeletonBytes, token), scene.Nodes, token);
        Assert.Equal(99, payload.Skeleton.Bones.Length);
        Assert.Equal(new[] { 0, 97 }, Enumerable.Range(0, payload.Skeleton.Bones.Length)
            .Where(index => payload.Skeleton.ParentIndices[index] == -1));
        Assert.Equal("Camera3rd [Cam3]", payload.Skeleton.Bones[97].Name);
        Assert.Equal("NPC Root [Root]", scene.Nodes[payload.RootNodeIndex].LookupName);
        Assert.Equal(94, payload.Skeleton.Bones.Count(bone => bone.LockTranslation));
        Assert.Equal(4, payload.VisibilityNodeIndices.Length);
        Assert.Equal(new[] { "SHIELD", "NPC L MagicNode [LMag]", "NPC R MagicNode [RMag]", "Weapon" },
            payload.VisibilityNodeIndices.Select(index => scene.Nodes[index].LookupName!), StringComparer.OrdinalIgnoreCase);
        var clip = new BethesdaViewerAnimationClip("Explicit mt_idle", 0, payload.Duration, false, [], [], [],
            HavokAnimation: payload);
        var evaluator = new BethesdaViewerAnimationPoseEvaluator(scene.Nodes.Select(node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(node => node.ParentIndex).ToArray(), clip);
        var first = new Matrix4x4[scene.Nodes.Count];
        var later = new Matrix4x4[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0, first);
        evaluator.EvaluateNodeWorlds(1, later);
        Assert.Contains(payload.BoundNodeIndices, index => first[index] != later[index]);
        Assert.All(later, world => Assert.Equal(1f, world.M44));
        var raw = payload.SampleSource(1);
        Assert.Equal(99, raw.Transforms.Length);
        Assert.Equal(4, raw.Floats.Length);
        foreach (var handName in new[] { "NPC L Hand [LHnd]", "NPC R Hand [RHnd]" })
        {
            var node = Assert.Single(Enumerable.Range(0, scene.Nodes.Count),
                index => scene.Nodes[index].LookupName == handName);
            var parent = Assert.IsType<int>(scene.Nodes[node].ParentIndex);
            Assert.True(Matrix4x4.Decompose(scene.Nodes[node].LocalTransform, out var sourceScale, out _, out _));
            Assert.InRange(sourceScale.X, .85167f, .85169f);
            Assert.Equal(new Vector4(1, 1, 1, 0), raw.Transforms[payload.BoneForNode(node)].Scale);
            Assert.True(Matrix4x4.Invert(later[parent], out var parentInverse));
            Assert.True(Matrix4x4.Decompose(later[node] * parentInverse, out var appliedScale, out _, out _));
            Assert.InRange(Vector3.Distance(sourceScale, appliedScale), 0f, .00001f);
        }
        var visible = new bool[scene.Nodes.Count];
        evaluator.EvaluateNodeVisibility(1, visible);
        Assert.All(payload.VisibilityNodeIndices, index => Assert.True(visible[index]));
    }
}
