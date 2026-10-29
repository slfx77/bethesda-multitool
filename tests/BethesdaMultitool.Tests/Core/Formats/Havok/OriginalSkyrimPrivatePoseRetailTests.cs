// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Original Bow startup source and ownership gates, without claiming drawn gameplay or native visual equivalence.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OriginalSkyrimPrivatePoseRetailTests
{
    /// <summary>The original project selects DrawHeavy at time zero using its private rig, preserving the differing binding name.</summary>
    [Fact]
    public void OriginalBowPreparesItsOwnedPrivateStartup()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim animations"));
        const string directory = "meshes/weapons/bow/";
        var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [directory + "Character Assets/skeleton.hkx"] = "762251a7c5e1eb06b3a55b2da7ee1ce6b852c3e09365b4931f98db6230072840",
            [directory + "Behaviors/BowBehavior.hkx"] = "8af2b33908926e53a2777ce70f4268bf527a85c9f099d1513744dbf63086b353",
            [directory + "Animations/Bow_DrawHeavy.hkx"] = "69646abf903d36ffc49b3721c22922dfd6bc2e09d83b20b1a9ca0159bfb58f5d"
        };
        var files = new Dictionary<string, Havok2010Packfile>(StringComparer.OrdinalIgnoreCase);
        OriginalSkyrimInitialPose result;
        using (var meshes = archives.MeshPlan is { } plan
            ? MeshArchiveSet.Open(plan)
            : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], archives.MeshesBsaPaths.Skip(1).ToArray()))
        {
            var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection, directory + "BowProject.hkx", token);
            Assert.Equal(new[]
            {
                "db7681125508e6e489bd975f16751f271a7e03be5b05203372a83d7ea8403278",
                "e514b0e9cdd24c4aef1fbe9673653b066d3c67c31b308c93b1051e7a789ba149"
            }, project.SourceReceipts.Select(receipt => receipt.PayloadSha256));
            var strings = Assert.Single(project.CharacterFile.CharacterStrings);
            Assert.Empty(strings.RetargetingSkeletonMapperFilenames);
            Assert.Empty(strings.AnimationFilenames);
            Assert.Equal(directory + "Animations/Bow_DrawHeavy.hkx", project.Animations[0].AssetPath, ignoreCase: true);

            Havok2010Packfile Read(string path)
            {
                Assert.True(expected.TryGetValue(path, out var digest), $"Unexpected active private source: {path}");
                var selected = meshes.Selection.Read(path, 64 * 1024 * 1024, token);
                Assert.Equal(AssetSelectionStatus.Selected, selected.Receipt.Status);
                Assert.Equal(digest, selected.Receipt.PayloadSha256);
                Assert.NotNull(selected.Value);
                var file = Havok2010PackfileReader.Read(selected.Value, token);
                Assert.True(files.TryAdd(path, file), $"Private source read more than once: {path}");
                return file;
            }

            result = OriginalSkyrimInitialPosePreparation.PreparePrivate(project, Read, token);
            Assert.Equal(expected.Keys.Order(StringComparer.OrdinalIgnoreCase), files.Keys.Order(StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
        }

        var rig = Assert.Single(result.Skeleton.Skeletons);
        Assert.Equal("Bow_MidBone", rig.Name);
        Assert.Equal(new[] { "Bow_MidBone", "Bow_LoBone1", "Bow_LoBone2", "Bow_StringBone1",
            "Bow_UpBone1", "Bow_UpBone2", "Bow_StringBone2" }, rig.Bones.Select(bone => bone.Name));
        Assert.Equal(7, result.Transforms.Length);
        Assert.Empty(result.Floats);
        Assert.Null(result.PreparedPlayback);
        var binding = Assert.Single(result.BaseAnimation.AnimationBindings);
        Assert.Equal("exp_Bow_MidBone", binding.OriginalSkeletonName);
        Assert.Empty(binding.TransformTrackToBoneIndices);
        Assert.Empty(binding.FloatTrackToFloatSlotIndices);
        Assert.Equal(0, binding.BlendHint);
        var graph = files[directory + "Behaviors/BowBehavior.hkx"];
        var clip = Assert.Single(graph.ClipGenerators, item => item.Address == new Havok2010Address(2, 4432));
        Assert.Equal(2, clip.Mode);
        Assert.Equal(0, clip.UserControlledTimeFraction);
        Assert.Equal(0, clip.CropStartAmountLocalTime);
        Assert.Equal(0, clip.CropEndAmountLocalTime);
        Assert.Contains(result.SelectionTrace, line => line.Contains("4432", StringComparison.Ordinal));
    }
}
