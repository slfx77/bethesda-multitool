// SPDX-License-Identifier: 0BSD
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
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

    /// <summary>The original male animation project binds to female geometry by name without requiring identical reference worlds.</summary>
    [Fact]
    public void OriginalAuthoredMaleIdleBindsToFemaleGeometrySkeleton()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes/animations"));
        using var meshes = archives.MeshPlan is { } plan
            ? MeshArchiveSet.Open(plan)
            : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], archives.MeshesBsaPaths.Skip(1).ToArray());
        var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection,
            @"meshes\Actors\Character\DefaultMale.hkx", token);
        Assert.Equal("meshes/Actors/Character/Character Assets/skeleton.HKX", project.RigPath,
            ignoreCase: true);
        var clip = ReadOriginalAnimation(meshes,
            project.ResolveAnimationPath(@"Animations\male\MT_Idle.HKX"),
            "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89", token);
        var rig = ReadOriginalAnimation(meshes, project.RigPath,
            "16a91abddbdcf4760e922a30f62ac5b1ee053e8ff904fc13470f7b5d52e5b04d", token);
        var source = NpcMeshHelpers.LoadNifRawFromBsa(
            @"meshes\actors\Character\Character Assets Female\skeleton_female.nif", meshes);
        Assert.NotNull(source);
        Assert.Equal("6f6b7a00758592a70db2daee94abd9275d553d650fa7a1d8068826b0fc35e44d",
            Convert.ToHexStringLower(SHA256.HashData(source.Value.Data)));
        var extracted = NifExportExtractor.Extract(source.Value.Data, source.Value.Info);
        var originalNodes = new GlbScene();
        NifExportSceneBuilder.AddNodes(originalNodes, extracted.Nodes, GlbNodeKind.Skeleton);
        var scene = BethesdaViewerSceneGlbAdapter.FromGlbScene(originalNodes, "Original mixed authored pair",
            BethesdaViewerScenePurpose.NpcAppearance, game: BethesdaGame.Skyrim);

        // Original SetTarget/CreateBoneMapping resolves names; it never compares HKX and NIF reference poses.
        // The actual pair differs by 0.000316619873046875 at the calf reference world, so the former
        // 0.0001 equality gate rejected a source-authored pairing before any animation could be applied.
        var binding = BethesdaViewerHavokAnimation.Create(clip, rig, scene.Nodes, token);
        Assert.Equal(99, binding.Skeleton.Bones.Length);
        Assert.False(binding.IsInitialPose);
        var calf = Assert.Single(Enumerable.Range(0, scene.Nodes.Count),
            index => scene.Nodes[index].LookupName == "NPC R Calf [RClf]");
        var locals = scene.Nodes.Select(node => node.LocalTransform).ToArray();
        var visible = new bool[locals.Length];
        binding.Evaluate(0, locals, visible);
        var sampled = binding.SampleSource(0).Transforms[binding.BoneForNode(calf)];
        // This original calf's separately stored NiTransform scalar is exactly one. Applying source
        // T/Q directly must not multiply by a reference-pose delta or retain the female bind rotation.
        var expected = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(sampled.Rotation));
        expected.Translation = new(sampled.Translation.X, sampled.Translation.Y, sampled.Translation.Z);
        Assert.Equal(expected, locals[calf]);
        Assert.NotEqual(scene.Nodes[calf].LocalTransform, locals[calf]);
    }

    /// <summary>The actual opposite-animation actor composes a static owned pose while retaining her female geometry and equipment.</summary>
    [Fact]
    public async Task OriginalLydiaCompositionBindsAuthoredInitialPoseToFemaleGeometry()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        Assert.Equal(249371467L, new FileInfo(master!).Length);
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes/animations"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var selectedSources = NpcOriginalSkyrimSources.FromParsedSource(loaded, token);
        BethesdaViewerScene scene;
        using (var service = NpcBrowserService.TryCreateFromAnalyzedEsm(new MmfMemoryAccessor(loaded.Accessor),
                   loaded.RawResult.FileSize, scan, false, master!, archives,
                   cancellationToken: token, selectedSources: selectedSources))
        {
            Assert.NotNull(service);
            var project = service.ResolveAuthoredHavokProject(0x000A2C8E, token);
            Assert.Equal("meshes/Actors/Character/Characters/DefaultMale.hkx", project.CharacterPath,
                ignoreCase: true);
            scene = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(0x000A2C8E,
                headOnly: false, noEquip: false, noWeapon: false, cancellationToken: token));
        }

        var pose = Assert.IsType<BethesdaViewerHavokAnimation>(scene.InitialHavokPose);
        Assert.True(pose.IsInitialPose);
        Assert.Empty(scene.AnimationClips);
        Assert.Equal(99, pose.Skeleton.Bones.Length);
        Assert.Contains(scene.AssetReadReceipts, receipt => receipt.Status == AssetSelectionStatus.Selected &&
            receipt.PayloadSha256 == "16a91abddbdcf4760e922a30f62ac5b1ee053e8ff904fc13470f7b5d52e5b04d");
        Assert.Contains(scene.AssetReadReceipts, receipt => receipt.Status == AssetSelectionStatus.Selected &&
            receipt.PayloadSha256 == "6f6b7a00758592a70db2daee94abd9275d553d650fa7a1d8068826b0fc35e44d");
        Assert.DoesNotContain(scene.AssetReadReceipts,
            receipt => receipt.PayloadSha256 == "4478577f9cf8f02904b8d3538bf872f0251c1d0d81d38ae2b3d18a739af904f8");
        Assert.Contains(scene.MeshParts, part => part.Submesh.SourceNifPath?.EndsWith(
            @"F\CuirassLight_1.nif", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(scene.MeshParts, part => part.Submesh.SourceNifPath?.EndsWith(
            @"Steel\Shield.nif", StringComparison.OrdinalIgnoreCase) == true);

        // The source owners are retired above. The static pose remains complete and does not become
        // a fabricated looping clip merely because presentation asks for a later time.
        var evaluator = Assert.IsType<BethesdaViewerAnimationPoseEvaluator>(
            BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
                scene.Nodes.Select(node => node.LocalTransform).ToArray(),
                scene.Nodes.Select(node => node.ParentIndex).ToArray(), null, pose));
        Assert.Null(evaluator.Clip);
        var first = new Matrix4x4[scene.Nodes.Count];
        var later = new Matrix4x4[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(0, first);
        evaluator.EvaluateNodeWorlds(7, later);
        Assert.Equal(first, later);
        Assert.All(first, world => Assert.Equal(1f, world.M44));
        Assert.Contains(pose.BoundNodeIndices, index => first[index] != scene.Nodes[index].WorldTransform);
    }

    /// <summary>Reads one exact original member through the owning asset-selection session.</summary>
    private static Havok2010Packfile ReadOriginalAnimation(MeshArchiveSet meshes, string path,
        string expectedSha256, CancellationToken token)
    {
        var source = meshes.Selection.Read(path, 64 * 1024 * 1024, token);
        Assert.Equal(AssetSelectionStatus.Selected, source.Receipt.Status);
        Assert.NotNull(source.Value);
        Assert.NotNull(source.Receipt.Selected);
        Assert.EndsWith("Skyrim - Animations.bsa", source.Receipt.Selected.SourcePath,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(expectedSha256, source.Receipt.PayloadSha256);
        Assert.Single(source.Receipt.Attempts);
        return Havok2010PackfileReader.Read(source.Value, token);
    }
}
