// SPDX-License-Identifier: 0BSD
using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Havok;

/// <summary>Original-source selection, completeness and ownership checks, without claiming native pose equivalence.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OriginalSkyrimInitialPoseRetailTests
{
    private const string Directory = "meshes/actors/character/";

    /// <summary>Both authored characters produce a complete owned generator pose through their own clip and rig bindings.</summary>
    /// <param name="female">Whether the selected project is the original female character.</param>
    /// <param name="leftHandType">The explicitly source-qualified empty or shield hand context.</param>
    /// <param name="rightHandType">The explicitly source-qualified sheathed physical weapon context.</param>
    [Theory]
    [InlineData(false, 0, 1)]
    [InlineData(true, 0, 1)]
    [InlineData(false, 10, 1)]
    [InlineData(true, 10, 1)]
    [InlineData(true, 0, 2)]
    [InlineData(false, 0, 3)]
    [InlineData(false, 10, 3)]
    [InlineData(true, 0, 3)]
    [InlineData(false, 0, 4)]
    [InlineData(true, 0, 4)]
    [InlineData(false, 0, 5)]
    [InlineData(true, 0, 5)]
    [InlineData(false, 0, 6)]
    [InlineData(true, 0, 6)]
    public void OriginalProjectsRetainSelectedSourcesAndCompleteOwnedPose(bool female, int leftHandType, int rightHandType)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes/animations"));
        var expected = ExpectedReads(female);
        if (leftHandType == 10)
        {
            expected.Add(Directory + "Animations/Shd_BlockIdle.hkx",
                "8c629a786ec6de67f100361b834b51d275f8ae41b797effc63ffd6e501fe7bd6");
        }
        var files = new Dictionary<string, Havok2010Packfile>(StringComparer.OrdinalIgnoreCase);
        var callerBuffers = new List<byte[]>();
        OriginalSkyrimInitialPose result;
        Havok2010CharacterProject project;
        string rigPath;
        string idlePath;
        using (var meshes = archives.MeshPlan is { } plan
            ? MeshArchiveSet.Open(plan)
            : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], archives.MeshesBsaPaths.Skip(1).ToArray()))
        {
            project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection,
                Directory + (female ? "defaultfemale.hkx" : "defaultmale.hkx"), token);
            Assert.Equal(female
                ? new[] { "4c36179ca05005706bf99e9fc1a746d6f585d2795847a7c7267c97d4d9cf5096", "600315c753c49b60023cb21038d3ca0f810889d31a33727d30fc8592a7da31f3" }
                : new[] { "e9d6f2de5400c224a648a53753477f66751d866704a3fc81554894539538ee89", "23b975e934da1aec2fda84b6feac1852f06b240ad2065d3e1fe2aac59fac7e5c" },
                project.SourceReceipts.Select(receipt => receipt.PayloadSha256));
            rigPath = project.RigPath;
            idlePath = project.ResolveAnimationPath(@"Animations\male\MT_Idle.HKX");
            Assert.Equal(Directory + (female ? "Character Assets Female/skeleton_female.hkx" : "Character Assets/skeleton.hkx"),
                rigPath, ignoreCase: true);
            Assert.Equal(Directory + (female ? "Animations/female/MT_Idle.hkx" : "Animations/male/MT_Idle.HKX"),
                idlePath, ignoreCase: true);

            // The reader owns each decoded member; the preparation must not retain the caller's mutable input buffers.
            Havok2010Packfile Read(string path)
            {
                Assert.True(expected.TryGetValue(path, out var digest), $"Unexpected active source: {path}");
                var selected = meshes.Selection.Read(path, 64 * 1024 * 1024, token);
                Assert.Equal(AssetSelectionStatus.Selected, selected.Receipt.Status);
                Assert.NotNull(selected.Value);
                Assert.NotNull(selected.Receipt.Selected);
                Assert.EndsWith("Skyrim - Animations.bsa", selected.Receipt.Selected.SourcePath,
                    StringComparison.OrdinalIgnoreCase);
                Assert.Equal(digest, selected.Receipt.PayloadSha256);
                callerBuffers.Add(selected.Value);
                var file = Havok2010PackfileReader.Read(selected.Value, token);
                Assert.True(files.TryAdd(path, file), $"An active source was read more than once: {path}");
                return file;
            }

            // At 0.25 both male offsets are active. Shield type10 must follow its authored state and bound mask.
            result = OriginalSkyrimInitialPosePreparation.Prepare(project, Read, 0.25f, rightHandType, leftHandType, token);
            Assert.Equal(expected.Keys.Order(StringComparer.OrdinalIgnoreCase),
                files.Keys.Order(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            if (rightHandType is 2 or 3 or 4 or 5 or 6)
            {
                // Independently read original graph: the admitted physical weapon subtypes alias the sword child.
                var graph = files[Directory + "Behaviors/0_Master.hkx"];
                Assert.Equal(414336, graph.SourceBytes.Length);
                var selector = Assert.Single(graph.ManualSelectors, item => item.Address == new Havok2010Address(2, 4160));
                Assert.Equal("RootBoneSwitch_MSG", selector.Name);
                Assert.Equal(12, selector.Generators.Length);
                Assert.Equal(new Havok2010Address(2, 4400), selector.Generators[1]);
                Assert.Equal(new Havok2010Address(2, 4400), selector.Generators[rightHandType]);
                var bindings = Assert.Single(graph.VariableBindingSets, item => item.Address == selector.VariableBindingSet);
                Assert.Equal(new Havok2010Address(2, 4304), bindings.Address);
                var selectorBinding = Assert.Single(bindings.Bindings);
                Assert.Equal("selectedGeneratorIndex", selectorBinding.MemberPath);
                Assert.Equal(35, selectorBinding.VariableIndex);
                Assert.Equal((sbyte)0, selectorBinding.BindingType);
                Assert.Equal("iRightHandType", Assert.Single(graph.BehaviorGraphStrings).VariableNames[selectorBinding.VariableIndex]);
                Assert.Contains(result.SelectionTrace, value => value.EndsWith(":2:4400:hkbManualSelectorGenerator", StringComparison.Ordinal));
            }
            if (leftHandType == 10)
            {
                Assert.Contains(result.SelectionTrace,
                    value => value.EndsWith(":2:22560:BSBoneSwitchGenerator", StringComparison.Ordinal));
                AssertShieldMask(project, files[Directory + "Behaviors/0_Master.hkx"]);
                var shield = files[Directory + "Animations/Shd_BlockIdle.hkx"];
                var shieldBinding = Assert.Single(shield.AnimationBindings);
                var shieldAnimation = Assert.Single(shield.SplineAnimations);
                Assert.Equal(99, shieldAnimation.TransformTrackCount);
                Assert.Equal(4, shieldAnimation.FloatTrackCount);
                Assert.Null(shieldAnimation.ExtractedMotion);
                Assert.Equal("NPC Root [Root]", shieldBinding.OriginalSkeletonName);
                Assert.Equal((sbyte)0, shieldBinding.BlendHint);
                Assert.Empty(shieldBinding.TransformTrackToBoneIndices);
                Assert.Equal(new short[] { 4, 5, 6, 7 }, shieldBinding.FloatTrackToFloatSlotIndices);
            }
            foreach (var bytes in callerBuffers)
            {
                Array.Clear(bytes);
            }
        }

        // Archive retirement and caller-buffer reuse must not invalidate the returned source storage or pose.
        Assert.Same(files[rigPath], result.Skeleton);
        Assert.Same(files[idlePath], result.BaseAnimation);
        Assert.Equal(expected[rigPath], Convert.ToHexStringLower(SHA256.HashData(result.Skeleton.SourceBytes.AsSpan())));
        Assert.Equal(expected[idlePath], Convert.ToHexStringLower(SHA256.HashData(result.BaseAnimation.SourceBytes.AsSpan())));
        Assert.Equal(2, result.Skeleton.Skeletons.Length);
        var skeleton = Assert.Single(result.Skeleton.Skeletons, value => value.Name == "NPC Root [Root]");
        Assert.Equal(99, skeleton.Bones.Length);
        Assert.Equal(99, result.Transforms.Length);
        Assert.All(result.Transforms, transform =>
        {
            AssertFinite(transform.Translation);
            AssertFinite(transform.Scale);
            AssertFinite(new Vector4(transform.Rotation.X, transform.Rotation.Y, transform.Rotation.Z, transform.Rotation.W));
            Assert.True(transform.Rotation.LengthSquared() > 0);
        });
        Assert.Equal(4, result.Floats.Length);
        Assert.All(result.Floats, value => Assert.True(float.IsFinite(value)));
        var binding = Assert.Single(result.BaseAnimation.AnimationBindings);
        Assert.Equal(skeleton.Name, binding.OriginalSkeletonName);
        Assert.Equal((sbyte)0, binding.BlendHint);
        Assert.Empty(binding.TransformTrackToBoneIndices);
        Assert.Equal(new short[] { 4, 5, 6, 7 }, binding.FloatTrackToFloatSlotIndices);
        Assert.Matches("^[0-9a-f]{64}$", result.SourceDigest);
        Assert.Contains(result.SelectionTrace, value => value.EndsWith(":2:4848:BSOffsetAnimationGenerator", StringComparison.Ordinal));
        Assert.Contains(result.SelectionTrace, value => value.EndsWith(":2:4896:hkbBlenderGenerator", StringComparison.Ordinal));
        Assert.Contains("BSLookAtModifier", result.ExcludedModifiers);
        Assert.Contains("hkbFootIkControlsModifier", result.ExcludedModifiers);
        Assert.True(result.PreparedPlayback is not null, result.PlaybackUnavailableReason);
        var definition = Assert.IsType<OriginalSkyrimPoseDefinition>(result.PreparedPlayback);
        Assert.Equal(float.PositiveInfinity, definition.EndExclusive);
        Assert.Equal(9.133333206176758f, definition.PresentationDuration);
        Assert.Contains(definition.SelectionTrace, value => value.StartsWith("PickNewIdle: source-qualified", StringComparison.Ordinal));
        var playback = definition.CreatePlayback(token);
        Assert.Equal(result.Transforms.ToArray(), playback.CurrentSample.Transforms.ToArray());
        Assert.Equal(result.Floats.ToArray(), playback.CurrentSample.Floats.ToArray());
        for (var step = 0; step < 16; step++) playback.Advance(.03125f, token);
        Assert.Equal(.5, playback.ElapsedSeconds);
        Assert.Equal(99, playback.CurrentSample.Transforms.Length);
        Assert.True(result.Transforms.Zip(playback.CurrentSample.Transforms).Any(pair => pair.First != pair.Second),
            "The source-qualified neutral graph must advance its actual owned motion after archive retirement.");
        Assert.Equal(4, playback.CurrentSample.Floats.Length);
        // Cross the external request, shield wrap and base-idle wrap using the actual update history.
        // This is a source-integration check, not a second implementation of the original executable oracle.
        foreach (var targetStep in new[] { 228, 229, 286, 287, 292, 293, 320 })
        {
            while (playback.Revision < targetStep) playback.Advance(.03125f, token);
            Assert.Equal(targetStep * .03125, playback.ElapsedSeconds);
            Assert.Equal(99, playback.CurrentSample.Transforms.Length);
            Assert.All(playback.CurrentSample.Transforms, transform =>
            {
                AssertFinite(transform.Translation);
                AssertFinite(transform.Scale);
                AssertFinite(new Vector4(transform.Rotation.X, transform.Rotation.Y, transform.Rotation.Z, transform.Rotation.W));
            });
            Assert.All(playback.CurrentSample.Floats, value => Assert.True(float.IsFinite(value)));
        }
        Assert.Equal(10d, playback.ElapsedSeconds);
        Assert.Equal(result.Transforms.ToArray(), definition.CreatePlayback(token).CurrentSample.Transforms.ToArray());
        // Even an edited parent with no ordinary transition arrays cannot borrow the child's exact event proof:
        // the original engine also has special event slots, whose values are not decoded by this bounded adapter.
        var editedFiles = new Dictionary<string, Havok2010Packfile>(files, StringComparer.OrdinalIgnoreCase);
        var parentPath = Directory + "Behaviors/0_Master.hkx";
        var parent = files[parentPath];
        editedFiles[parentPath] = parent with
        {
            SourceBytes = parent.SourceBytes.Add(0),
            StateMachines = parent.StateMachines.Select(machine => machine with { WildcardTransitions = null }).ToImmutableArray(),
            StateMachineStates = parent.StateMachineStates.Select(state => state with
                { Transitions = null, EnterNotifyEvents = null }).ToImmutableArray()
        };
        var edited = OriginalSkyrimInitialPosePreparation.Prepare(project, path => editedFiles[path],
            .25f, rightHandType, leftHandType, token);
        Assert.Equal(result.Transforms.ToArray(), edited.Transforms.ToArray());
        Assert.Null(edited.PreparedPlayback);
        Assert.Contains("source-qualified containing state machines", edited.PlaybackUnavailableReason, StringComparison.Ordinal);
    }

    /// <summary>The selected character's variant mask replaces the graph's placeholder by property name.</summary>
    private static void AssertShieldMask(Havok2010CharacterProject project, Havok2010Packfile graph)
    {
        var boneSwitch = Assert.Single(graph.BoneSwitchGenerators,
            item => item.Address == new Havok2010Address(2, 22560));
        Assert.Equal("MT_ShieldBoneSwitch", boneSwitch.Name);
        Assert.Equal(new Havok2010Address(2, 21936), boneSwitch.DefaultGenerator);
        var childAddress = Assert.Single(boneSwitch.Children);
        Assert.Equal(new Havok2010Address(2, 22672), childAddress);
        var child = Assert.Single(graph.BoneSwitchChildren, item => item.Address == childAddress);
        Assert.Equal(new Havok2010Address(2, 22800), child.Generator);
        Assert.Equal(new Havok2010Address(2, 23056), child.BoneWeights);
        var bindings = Assert.Single(graph.VariableBindingSets,
            item => item.Address == child.VariableBindingSet);
        var binding = Assert.Single(bindings.Bindings);
        Assert.Equal("spBoneWeight", binding.MemberPath);
        Assert.Equal(7, binding.VariableIndex);
        Assert.Equal((sbyte)1, binding.BindingType);
        var graphStrings = Assert.Single(graph.BehaviorGraphStrings);
        Assert.Equal("ShieldAndLeftFingers", graphStrings.CharacterPropertyNames[7]);
        var character = Assert.Single(project.CharacterFile.Characters);
        var strings = Assert.Single(project.CharacterFile.CharacterStrings,
            item => item.Address == character.StringData);
        Assert.Equal("ShieldAndLeftFingers", strings.CharacterPropertyNames[31]);
        Assert.Equal((sbyte)5, character.CharacterPropertyInfos[31].Type);
        var values = Assert.Single(project.CharacterFile.VariableValueSets,
            item => item.Address == character.CharacterPropertyValues);
        Assert.Equal(21u, values.WordVariableValues[31]);
        var mask = Assert.Single(project.CharacterFile.BoneWeightArrays,
            item => item.Address == values.VariantVariableValues[21]);
        Assert.Equal(new Havok2010Address(2, 9264), mask.Address);
        Assert.Equal(99, mask.Weights.Length);
        int[] selected = [40, 42, 47, 67, 68, 69, 70, 71, 72, 73, 74, 75, 76, 77, 78, 79, 80, 81];
        Assert.Equal(selected, mask.Weights.Select((weight, index) => (weight, index))
            .Where(value => value.weight == 1).Select(value => value.index));
        Assert.All(mask.Weights, value => Assert.True(value is 0 or 1));
        var stored = Assert.Single(graph.BoneWeightArrays,
            item => item.Address == new Havok2010Address(2, 23056));
        Assert.Equal(new[] { 1f }, stored.Weights);
    }

    /// <summary>Lists independently read original member hashes for the explicitly selected male or female path.</summary>
    private static Dictionary<string, string> ExpectedReads(bool female)
    {
        var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Directory + "Behaviors/0_Master.hkx"] = "e8fc804e5ab87ba83b3aafbeaca3b7b71b14be2718145333f177448839b2a269",
            [Directory + "Behaviors/MT_Behavior.hkx"] = "f4e0e6b856ec66d8232a866723c7dc087040c0a27610437e918b62de20635449",
            [Directory + "Behaviors/IdleBehavior.hkx"] = "8be23ddabb59ddda520ff10495d7aa6e3f3b6f26294d006ca8036b5c96d1a54d"
        };
        if (female)
        {
            expected.Add(Directory + "Character Assets Female/skeleton_female.hkx", "4478577f9cf8f02904b8d3538bf872f0251c1d0d81d38ae2b3d18a739af904f8");
            expected.Add(Directory + "Animations/female/MT_Idle.hkx", "348e928bc36a4410f61157d8110666ab8d7e4d684fa49c5ced22954c8b4ff835");
            expected.Add(Directory + "Animations/female/weaponAdjustment.hkx", "6aa573ba1c6a65dae6e577833db08fe66e6417ec25d56d77fad865b86d3ead7f");
        }
        else
        {
            expected.Add(Directory + "Character Assets/skeleton.hkx", "16a91abddbdcf4760e922a30f62ac5b1ee053e8ff904fc13470f7b5d52e5b04d");
            expected.Add(Directory + "Animations/male/MT_Idle.HKX", "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89");
            expected.Add(Directory + "Animations/male/weaponAdjustment.hkx", "2a652fc6a17745477ddce9ba8cd0553abd3246c6195e991d4c9a5ed9ed2c668d");
            expected.Add(Directory + "Animations/MT_Idle_Skinny.hkx", "e142c274019a8a6ff0bc7ec27a08b2f8e478f8bb60d5e6dea0dce4c45c055236");
            expected.Add(Directory + "Animations/MT_IdleMuscularOffset.hkx", "687df808549f43cf3b8f1a18ef59e9c6717ced46227b052a818e5e804aeb896f");
        }
        return expected;
    }

    /// <summary>Requires all retained source lanes to remain finite after preparation and source retirement.</summary>
    private static void AssertFinite(Vector4 value)
    {
        Assert.True(float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z) && float.IsFinite(value.W));
    }
}
