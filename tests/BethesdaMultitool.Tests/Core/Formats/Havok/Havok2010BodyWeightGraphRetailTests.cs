// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Original character-to-graph, mask and additive-clip relationships; no renderer or pose evaluation.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class Havok2010BodyWeightGraphRetailTests
{
    /// <summary>Retains the authored four-child blend and exact sparse maps without promoting them to a neutral pose.</summary>
    [Fact]
    public void OriginalMaleProjectRetainsBodyWeightLayersAndSparseAdditiveBindings()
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
            "meshes/actors/character/defaultmale.hkx", token);
        Assert.Equal(new[]
        {
            "e9d6f2de5400c224a648a53753477f66751d866704a3fc81554894539538ee89",
            "23b975e934da1aec2fda84b6feac1852f06b240ad2065d3e1fe2aac59fac7e5c"
        }, project.SourceReceipts.Select(receipt => receipt.PayloadSha256));

        // Read each exact original member through the retained source plan, with no extracted fixture copy.
        Havok2010Packfile Read(string path, string sha256)
        {
            var read = meshes.Selection.Read(path, 64 * 1024 * 1024, token);
            Assert.NotNull(read.Value);
            Assert.Equal(sha256, read.Receipt.PayloadSha256);
            Assert.EndsWith("Skyrim - Animations.bsa", read.Receipt.Selected!.SourcePath, StringComparison.OrdinalIgnoreCase);
            return Havok2010PackfileReader.Read(read.Value, token);
        }

        var masterGraph = Read(project.BehaviorPath, "e8fc804e5ab87ba83b3aafbeaca3b7b71b14be2718145333f177448839b2a269");
        var reference = Assert.Single(masterGraph.BehaviorReferences, item => item.Name == "MT_BehaviorBFR");
        Assert.Equal(@"Behaviors\MT_Behavior.hkx", reference.BehaviorName);
        var graph = Read("meshes/actors/character/" + reference.BehaviorName!.Replace('\\', '/'),
            "f4e0e6b856ec66d8232a866723c7dc087040c0a27610437e918b62de20635449");
        var blend = Assert.Single(graph.BlenderGenerators, value => value.Name == "BodyWeightBlend");
        Assert.Equal(new Havok2010Address(2, 4896), blend.Address);
        Assert.Equal(0f, blend.ReferencePoseWeightThreshold);
        Assert.Equal((short)0, blend.Flags);
        Assert.False(blend.SubtractLastChild);
        Assert.Equal(4, blend.Children.Length);
        var children = blend.Children.Select(address => Assert.Single(graph.BlenderChildren,
            child => child.Address == address)).ToArray();
        Assert.Equal(new[] { 1f, 0f, 0f, 0f }, children.Select(child => child.Weight));
        Assert.Null(children[0].BoneWeights);
        Assert.Null(children[3].VariableBindingSet);
        Assert.Equal("hkbStateMachine", Assert.Single(graph.Objects, item => item.Address == children[0].Generator).ClassName);
        var strings = Assert.Single(graph.BehaviorGraphStrings);
        Assert.Equal("bodyMorphWeight", strings.VariableNames[16]);
        Assert.Equal("weapAdj", strings.VariableNames[22]);
        Assert.Equal("bodyMorphMuscular", strings.VariableNames[28]);
        var modifier = Assert.Single(graph.ModifierGenerators, value => value.Generator == blend.Address);
        var expressions = Assert.Single(graph.ExpressionArrays, array => array.Address ==
            Assert.Single(graph.ExpressionModifiers, value => value.Address == modifier.Modifier).Expressions);
        Assert.Equal(new[]
        {
            "bodyMorphWeight = clamp((1 - 2*weapAdj), 0 , 1)",
            "bodyMorphMuscular = clamp((2*weapAdj), 0 , 1)"
        }, expressions.Expressions.Select(value => value.Expression));
        var rig = Read(project.RigPath, "16a91abddbdcf4760e922a30f62ac5b1ee053e8ff904fc13470f7b5d52e5b04d");
        var skeleton = Assert.Single(rig.Skeletons, value => value.Name == "NPC Root [Root]");
        Assert.Equal(99, skeleton.Bones.Length);
        var expectedMaps = new short[][]
        {
            [44, 28, 29, 38, 45, 31, 32, 39],
            [27, 44, 28, 29, 38, 30, 45, 31, 32, 39],
            [44, 28, 29, 38, 45, 31, 32, 39]
        };
        var expectedNames = new[] { @"Animations\MT_IdleMuscularOffset.hkx", @"Animations\MT_Idle_Skinny.hkx", @"Animations\FemaleBodyMorph.hkx" };
        var expectedHashes = new[]
        {
            "687df808549f43cf3b8f1a18ef59e9c6717ced46227b052a818e5e804aeb896f",
            "e142c274019a8a6ff0bc7ec27a08b2f8e478f8bb60d5e6dea0dce4c45c055236",
            "4df9ec7d3e09c9259df60c7681ef7171feadc07552c7966f4e75ba40b832db1c"
        };
        for (var index = 0; index < 3; index++)
        {
            var child = children[index + 1];
            var clip = Assert.Single(graph.ClipGenerators, value => value.Address == child.Generator);
            Assert.Equal(expectedNames[index], clip.AnimationName);
            Assert.Equal((short)-1, clip.AnimationBindingIndex);
            Assert.Equal(index == 2 ? (byte)2 : (byte)1, clip.Mode);
            Assert.Equal((byte)0, clip.Flags);
            Assert.Equal(index == 0 ? 0x3e1ba5e3u : index == 1 ? 0x3e4ccccdu : 0u,
                BitConverter.SingleToUInt32Bits(clip.CropStartAmountLocalTime));
            var mask = Assert.Single(graph.BoneWeightArrays, value => value.Address == child.BoneWeights);
            Assert.Equal(99, mask.Weights.Length);
            Assert.Equal(expectedMaps[index].Order().Select(value => (int)value), Enumerable.Range(0, 99)
                .Where(bone => mask.Weights[bone] != 0f));
            Assert.All(mask.Weights, value => Assert.True(value == 0f || value == 1f));
            if (index < 2)
            {
                var bindingSet = Assert.Single(graph.VariableBindingSets, value => value.Address == child.VariableBindingSet);
                var variable = Assert.Single(bindingSet.Bindings);
                Assert.Equal("weight", variable.MemberPath);
                Assert.Equal(index == 0 ? 28 : 16, variable.VariableIndex);
            }
            var file = Read(project.ResolveAnimationPath(clip.AnimationName!), expectedHashes[index]);
            var binding = Assert.Single(file.AnimationBindings);
            Assert.Equal((sbyte)1, binding.BlendHint);
            Assert.Equal(skeleton.Name, binding.OriginalSkeletonName);
            Assert.Equal(expectedMaps[index], binding.TransformTrackToBoneIndices);
            Assert.Empty(binding.FloatTrackToFloatSlotIndices);
            var animation = Assert.Single(file.SplineAnimations);
            Assert.Equal(binding.Animation, animation.Address);
            Assert.Equal(expectedMaps[index].Length, animation.TransformTrackCount);
            Assert.Equal(0, animation.FloatTrackCount);
            Assert.Null(animation.ExtractedMotion);
            Assert.Equal(index == 2 ? 21 : 11, animation.FrameCount);
        }
        var idle = Read(project.ResolveAnimationPath(@"Animations\MT_Idle.HKX"),
            "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89");
        var idleBinding = Assert.Single(idle.AnimationBindings);
        Assert.Equal((sbyte)0, idleBinding.BlendHint);
        Assert.Empty(idleBinding.TransformTrackToBoneIndices);
        Assert.Equal(new short[] { 4, 5, 6, 7 }, idleBinding.FloatTrackToFloatSlotIndices);
        Assert.Equal(99, Assert.Single(idle.SplineAnimations).TransformTrackCount);
        // The base state machine is retained; this test does not choose its active state or evaluate a neutral pose.
    }
}
