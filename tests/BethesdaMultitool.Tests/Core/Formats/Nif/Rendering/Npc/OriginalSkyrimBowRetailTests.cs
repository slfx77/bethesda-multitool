// SPDX-License-Identifier: 0BSD
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original Faendal composition retains his selected bow's private startup rig and source-selected SteelArrow quiver, without claiming drawn gameplay.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OriginalSkyrimBowRetailTests
{
    private const uint Faendal = 0x00013480;
    private const string BowPath = @"meshes\Weapons\Steel\SteelBow.nif";
    private const string AmmunitionPath = @"meshes\Weapons\Steel\SteelArrow.nif";
    private const string ClothesPath = "meshes/Clothes/FarmClothes02/M/Torso_0.nif";
    private const string ClothesDiffuse = "textures/Clothes/FarmClothes02/Variant/FarmClothesVariantM.dds";
    private const string ClothesNormal = "textures/Clothes/FarmClothes02/M/Farmcloth02Body_n.dds";
    private const string ActorIdle = "meshes/actors/character/Animations/male/MT_Idle.HKX";
    private const string ActorRig = "meshes/actors/character/Character Assets/skeleton.hkx";

    /// <summary>The default bow, actual ammunition count, rigid quiver and private startup survive CPU presentation and an explicit actor-clip replacement.</summary>
    [Fact]
    public async Task DefaultFaendalBowRetainsPrivateStartupThroughNativePreparationAndActorClipReplacement()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        Assert.Equal(249371467L, new FileInfo(master!).Length);
        await using (var stream = File.OpenRead(master!))
        {
            Assert.Equal("bc84992ac392672ae38dfa400307baef1e5c84d7c19aea3a7caf552916a5b6ed",
                Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)));
        }
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes/animations"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var record = Assert.Single(scan.MainRecords, item => item.FormId == Faendal && item.RecordType == "NPC_");
        Assert.Equal(11841180L, record.Offset);
        Assert.Equal(703u, record.DataSize);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(Faendal, "Skyrim.esm"));
        Assert.Equal("Faendal", appearance.EditorId);
        Assert.Equal(40f, appearance.Weight);
        Assert.Empty(appearance.SourcePreparationIssues);
        var clothes = Assert.Single(appearance.EquippedItems!, item => item.SkyrimArmature?.AddonFormId == 0x0006C1D4);
        Assert.True(SamePath(ClothesPath, clothes.MeshPath));
        var clothingSwap = Assert.Single(clothes.SkyrimArmature!.AlternateTextures);
        Assert.Equal(0x0006C1BAu, clothingSwap.Key.TextureSetFormId);
        Assert.Equal(0, clothingSwap.Key.Index);
        Assert.Equal("Body", clothingSwap.Key.ShapeName);
        var selected = Assert.IsType<WeaponVisual>(appearance.WeaponVisual);
        Assert.Equal(0x00013985u, selected.WeaponFormId);
        Assert.Equal("HuntingBow", selected.EditorId);
        Assert.Equal(OriginalSkyrimWeaponType.Bow, selected.SkyrimWeaponType);
        Assert.Equal(WeaponVisualSourceKind.EsmBestWeapon, selected.SourceKind);
        Assert.Equal(WeaponAttachmentMode.HolsterPose, selected.AttachmentMode);
        Assert.True(selected.IsVisible);
        Assert.Equal(BowPath, selected.MeshPath, ignoreCase: true);
        // Original default ammunition is selected from unchanged CNTO inventory, independently of
        // WeaponVisual's Fallout-only weapon-to-ammo link. This does not model drawn-arrow gameplay.
        Assert.Null(selected.AmmoFormId);
        Assert.Null(selected.HolsterProfileKey);
        var ammunition = Assert.IsType<OriginalSkyrimAmmunitionVisual>(appearance.Ammunition);
        Assert.Equal(0x0001397Fu, ammunition.FormId);
        Assert.Equal(12, ammunition.Count);
        Assert.Equal(Faendal, ammunition.InventoryActorFormId);
        Assert.Equal(AmmunitionPath, ammunition.MeshPath, ignoreCase: true);
        Assert.Empty(ammunition.AlternateTextures);
        Assert.Empty(appearance.AmmunitionIssues);

        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        var scene = service.BuildViewerScene(Faendal, new NpcCompositionOptions(), cancellationToken: token);
        Assert.NotNull(scene);
        Assert.Empty(scene.AnimationClips);
        Assert.Contains(scene.MeshParts, part => SamePath(part.Submesh.SourceNifPath, appearance.FaceGenNifPath));
        var clothingParts = scene.MeshParts.Where(part => SamePath(part.Submesh.SourceNifPath, ClothesPath) &&
            part.Submesh.SourceBlockIndex == 27).ToArray();
        Assert.NotEmpty(clothingParts);
        Assert.Equal(2051, clothingParts.Sum(part => part.Submesh.TriangleCount));
        Assert.All(clothingParts, part =>
        {
            Assert.Equal(1338, part.Submesh.VertexCount);
            Assert.True(SamePath(ClothesDiffuse, part.Submesh.DiffuseTexturePath));
            Assert.True(SamePath(ClothesNormal, part.Submesh.NormalMapTexturePath));
            Assert.Null(part.Submesh.OriginalSkyrimSkin);
        });
        var exposedSkin = scene.MeshParts.Where(part => SamePath(part.Submesh.SourceNifPath, ClothesPath) &&
            part.Submesh.SourceBlockIndex == 34).ToArray();
        Assert.NotEmpty(exposedSkin);
        Assert.Equal(256, exposedSkin.Sum(part => part.Submesh.TriangleCount));
        Assert.All(exposedSkin, part =>
        {
            Assert.Equal(181, part.Submesh.VertexCount);
            var material = Assert.IsType<OriginalSkyrimSkinMaterial>(part.Submesh.OriginalSkyrimSkin);
            Assert.False(material.IsFacegenHead);
            Assert.False(SamePath(ClothesDiffuse, material.DiffuseTexturePath));
            Assert.True(SamePath(material.DiffuseTexturePath, part.Submesh.DiffuseTexturePath));
        });
        var quiver = scene.MeshParts.Where(part => SamePath(part.Submesh.SourceNifPath, AmmunitionPath))
            .OrderBy(part => part.Submesh.SourceBlockIndex).ToArray();
        Assert.Equal(new[] { 11, 15, 18, 21, 24, 27, 30 }, quiver.Select(part => part.Submesh.SourceBlockIndex));
        Assert.Equal(new[] { 88, 88, 88, 88, 88, 308, 216 }, quiver.Select(part => part.Submesh.TriangleCount));
        Assert.Equal(964, quiver.Sum(part => part.Submesh.TriangleCount));
        var quiverMount = Assert.Single(scene.Nodes.Select((node, index) => (node, index)),
            item => item.node.Role == BethesdaViewerNodeRole.Skeleton && item.node.LookupName == "QUIVER").index;
        var ammunitionRoot = Assert.Single(scene.Nodes.Select((node, index) => (node, index)),
            item => item.node.ParentIndex == quiverMount && item.node.Role == BethesdaViewerNodeRole.Attachment &&
                    item.node.SourceBlockIndex == 0 && item.node.Name == "Arrow").index;
        Assert.Equal(Matrix4x4.Identity, scene.Nodes[ammunitionRoot].LocalTransform);
        Assert.Equal(scene.Nodes[quiverMount].WorldTransform, scene.Nodes[ammunitionRoot].WorldTransform);
        Assert.Null(scene.Nodes[ammunitionRoot].LookupName);
        var quiverBranch = Assert.Single(scene.Nodes.Select((node, index) => (node, index)),
            item => item.node.ParentIndex == ammunitionRoot && item.node.Role == BethesdaViewerNodeRole.Attachment &&
                    item.node.SourceBlockIndex == 7 && item.node.Name == "ArrowQuiver").index;
        Assert.All(quiver, part =>
        {
            Assert.Null(part.Skin);
            Assert.NotNull(part.NodeIndex);
            var node = scene.Nodes[part.NodeIndex!.Value];
            Assert.Equal(BethesdaViewerNodeRole.Attachment, node.Role);
            Assert.Equal(part.Submesh.SourceBlockIndex, node.SourceBlockIndex);
            Assert.Null(node.LookupName);
            Assert.Equal(part.Submesh.SourceBlockIndex == 30 ? ammunitionRoot : quiverBranch, node.ParentIndex);
        });
        var bow = Assert.Single(scene.MeshParts, part => SamePath(part.Submesh.SourceNifPath, BowPath));
        Assert.Equal(15, bow.Submesh.SourceBlockIndex);
        Assert.Equal(1727, bow.Submesh.VertexCount);
        Assert.Equal(2054, bow.Submesh.TriangleCount);
        var skin = Assert.IsType<BethesdaViewerSkinBinding>(bow.Skin);
        var initial = Assert.IsType<BethesdaViewerHavokAnimation>(scene.InitialHavokPose);
        var privatePose = Assert.Single(scene.FixedHavokAttachments);
        Assert.True(initial.IsInitialPose);
        Assert.True(privatePose.IsInitialPose);
        Assert.False(privatePose.IsNeutralPosePlayback);
        Assert.Throws<NotSupportedException>(() => privatePose.SelectNeutralPosePlayback());
        Assert.Equal(2.633333444595337f, privatePose.Duration);
        Assert.Empty(privatePose.VisibilityNodeIndices);
        Assert.Equal("Bow_MidBone", privatePose.Skeleton.Name);
        string[] boneNames = ["Bow_MidBone", "Bow_LoBone1", "Bow_LoBone2", "Bow_StringBone1",
            "Bow_UpBone1", "Bow_UpBone2", "Bow_StringBone2"];
        int[] sourceBlocks = [5, 9, 10, 11, 12, 13, 14];
        Assert.Equal(boneNames, privatePose.Skeleton.Bones.Select(bone => bone.Name));
        Assert.Equal(new short[] { -1, 0, 1, 2, 0, 4, 5 }, privatePose.Skeleton.ParentIndices);
        Assert.Equal(7, privatePose.BoundNodeIndices.Length);
        Assert.Equal(7, skin.JointNodeIndices.Length);
        Assert.Equal(7, skin.JointNodeIndices.Distinct().Count());
        Assert.Equal(7, skin.InverseBindMatrices.Length);
        Assert.Equal(1727, skin.PerVertexInfluences.Length);
        Assert.Equal(boneNames, skin.JointNodeIndices.Select(index => scene.Nodes[index].LookupName));
        Assert.Equal(sourceBlocks, skin.JointNodeIndices.Select(index => scene.Nodes[index].SourceBlockIndex!.Value));
        Assert.Equal(skin.JointNodeIndices.Order(), privatePose.BoundNodeIndices.Order());
        for (var bone = 1; bone < boneNames.Length; bone++)
        {
            Assert.Equal(skin.JointNodeIndices[privatePose.Skeleton.ParentIndices[bone]],
                scene.Nodes[skin.JointNodeIndices[bone]].ParentIndex);
        }
        var privateNodes = privatePose.BoundNodeIndices.ToHashSet();
        var mount = Assert.Single(scene.Nodes.Select((node, index) => (node, index)),
            item => item.node.LookupName == "WeaponBow").index;
        Assert.True(initial.BoneForNode(mount) >= 0);
        foreach (var joint in privateNodes)
        {
            Assert.Equal(-1, initial.BoneForNode(joint));
            Assert.True(initial.WritesNode(joint));
            Assert.Equal(BethesdaViewerNodeRole.Attachment, scene.Nodes[joint].Role);
            var ancestor = joint;
            while (ancestor != mount)
            {
                var parent = scene.Nodes[ancestor].ParentIndex;
                Assert.True(parent is { } parentIndex && parentIndex >= 0 && parentIndex < ancestor,
                    "A private bow joint must remain below its exact actor mount.");
                ancestor = parent!.Value;
            }
        }
        Assert.All(scene.MeshParts.Where(part => !ReferenceEquals(part, bow) && part.Skin is not null),
            part => Assert.DoesNotContain(part.Skin!.JointNodeIndices, privateNodes.Contains));
        AssertCompleteSkinOwnership(scene, initial);
        AssertSourceRead(scene, BowPath, "0a28e27934c1332bde66fb5fb6f2b8f3e65564d47b91254d95d12d912bb71b88", "Skyrim - Meshes.bsa");
        AssertSourceRead(scene, AmmunitionPath, "be4525ece27be5887b3dd50460c811382ee5022ca43915848c5e50501a865e07", "Skyrim - Meshes.bsa");
        AssertSourceRead(scene, ClothesPath, "bd905c5592d640fae9cb4d1672e67d3b527e83c761f712a7ca60c0ebadcc0135", "Skyrim - Meshes.bsa");
        AssertSourceRead(scene, "meshes/Clothes/FarmClothes02/M/Torso_1.nif", "fa87b97a2388f1d462e93a701b1da34d39d2a5ce7eed5eb364382122e3310e68", "Skyrim - Meshes.bsa");
        foreach (var (path, digest) in ExpectedPrivateSources())
        {
            AssertSourceRead(scene, "meshes/weapons/bow/" + path, digest, "Skyrim - Animations.bsa");
        }

        // Decode and materialize the native viewer's CPU payload, without creating a D3D device.
        token.ThrowIfCancellationRequested();
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        var bowIndex = scene.MeshParts.IndexOf(bow);
        Assert.NotNull(posed.InitialNodeWorlds);
        Assert.True(posed.Bounds?.IsFinite == true);
        Assert.DoesNotContain(posed.UnsupportedMeshParts, part => part.MeshPartIndex == bowIndex);
        Assert.True(posed.IsPartVisible(bowIndex));
        Assert.Equal(1727, posed.Mesh.Submeshes[bowIndex].Vertices.Length);
        Assert.Equal(2054 * 3, posed.Mesh.Submeshes[bowIndex].Indices.Length);
        Assert.All(posed.Mesh.Submeshes[bowIndex].Vertices, vertex => AssertFinite(vertex.Position));
        Assert.Equal(posed.InitialNodeWorlds[quiverMount], posed.InitialNodeWorlds[ammunitionRoot]);
        Assert.All(quiver, part =>
        {
            var index = scene.MeshParts.IndexOf(part);
            Assert.DoesNotContain(posed.UnsupportedMeshParts, unsupported => unsupported.MeshPartIndex == index);
            Assert.True(posed.IsPartVisible(index));
            Assert.Equal(part.Submesh.VertexCount, posed.Mesh.Submeshes[index].Vertices.Length);
            Assert.Equal(part.Submesh.TriangleCount * 3, posed.Mesh.Submeshes[index].Indices.Length);
            Assert.All(posed.Mesh.Submeshes[index].Vertices, vertex => AssertFinite(vertex.Position));
        });

        var expectedPrivateLocals = scene.Nodes.Select(node => node.LocalTransform).ToArray();
        privatePose.Evaluate(0, expectedPrivateLocals, new bool[scene.Nodes.Count]);
        // The original DrawHeavy_Still mode2 activation samples fraction0, not the rig reference pose.
        var firstSample = privatePose.SampleSource(0);
        Assert.Equal(7, firstSample.Transforms.Length);
        Assert.Empty(firstSample.Floats);
        for (var bone = 0; bone < boneNames.Length; bone++)
        {
            var translation = firstSample.Transforms[bone].Translation;
            Assert.Equal(new Vector3(translation.X, translation.Y, translation.Z),
                expectedPrivateLocals[skin.JointNodeIndices[bone]].Translation);
        }
        // The automatic Actors request selects this already prepared composition, never a guessed single clip.
        Assert.True(float.IsFinite(initial.NeutralPosePlaybackDuration) && initial.NeutralPosePlaybackDuration > 0,
            initial.NeutralPosePlaybackUnavailableReason);
        var neutral = initial.SelectNeutralPosePlayback();
        AssertCompleteSkinOwnership(scene, neutral);
        Assert.Contains(privatePose.SourceDigest, neutral.SourceDigest, StringComparison.Ordinal);
        var neutralClip = new BethesdaViewerAnimationClip("Original prepared actor", 0, neutral.Duration,
            true, [], [], [], HavokAnimation: neutral);
        var neutralEvaluator = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
            scene.Nodes.Select(node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(node => node.ParentIndex).ToArray(), neutralClip, initial)!;
        var neutralStart = new Matrix4x4[scene.Nodes.Count];
        var neutralWorlds = new Matrix4x4[scene.Nodes.Count];
        neutralEvaluator.EvaluateNodeWorlds(0, neutralStart);
        neutralEvaluator.AdvanceSource(.5f, token);
        neutralEvaluator.EvaluateNodeWorlds(.5f, neutralWorlds);
        Assert.Equal(.5d, neutralEvaluator.NeutralPosePlaybackElapsedSeconds);
        Assert.Contains(initial.BoundNodeIndices, node => !privateNodes.Contains(node) &&
            neutralStart[node] != neutralWorlds[node]);
        Assert.All(privateNodes, joint =>
            Assert.Equal(expectedPrivateLocals[joint] * neutralWorlds[scene.Nodes[joint].ParentIndex!.Value],
                neutralWorlds[joint]));
        Assert.Equal(neutralWorlds[quiverMount], neutralWorlds[ammunitionRoot]);
        Assert.All(quiver, part => AssertFinite(neutralWorlds[part.NodeIndex!.Value].Translation));
        Assert.Same(initial, scene.InitialHavokPose);
        Assert.Empty(scene.AnimationClips); // Interactive selection never changes the static capture/export scene.

        var explicitBinding = service.AttachExplicitHavokAnimation(scene, ActorIdle, ActorRig, .5f, token);
        Assert.False(explicitBinding.IsInitialPose);
        Assert.Same(initial, scene.InitialHavokPose);
        Assert.Same(privatePose, Assert.Single(scene.FixedHavokAttachments));
        Assert.Same(explicitBinding, Assert.Single(scene.AnimationClips).HavokAnimation);
        Assert.Contains(privatePose.SourceDigest, explicitBinding.SourceDigest, StringComparison.Ordinal);
        AssertCompleteSkinOwnership(scene, explicitBinding);
        AssertSourceRead(scene, ActorIdle, "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89", "Skyrim - Animations.bsa");
        AssertSourceRead(scene, ActorRig, "16a91abddbdcf4760e922a30f62ac5b1ee053e8ff904fc13470f7b5d52e5b04d", "Skyrim - Animations.bsa");
        foreach (var time in new[] { 0f, .5f })
        {
            var locals = scene.Nodes.Select(node => node.LocalTransform).ToArray();
            explicitBinding.Evaluate(time, locals, new bool[scene.Nodes.Count]);
            Assert.All(privateNodes, joint => Assert.Equal(expectedPrivateLocals[joint], locals[joint]));
        }
        var evaluator = BethesdaViewerAnimationPoseEvaluator.CreateForPresentation(
            scene.Nodes.Select(node => node.LocalTransform).ToArray(),
            scene.Nodes.Select(node => node.ParentIndex).ToArray(), scene.AnimationClips[0], initial);
        Assert.NotNull(evaluator);
        Assert.Same(explicitBinding, evaluator.HavokAnimation);
        var worlds = new Matrix4x4[scene.Nodes.Count];
        evaluator.EvaluateNodeWorlds(.5f, worlds);
        Assert.All(privateNodes, joint => AssertFinite(worlds[joint].Translation));
        Assert.Equal(worlds[quiverMount], worlds[ammunitionRoot]);
        Assert.All(quiver, part => AssertFinite(worlds[part.NodeIndex!.Value].Translation));
    }

    /// <summary>Requires every original actor and private skin joint to be covered by the effective combined binding.</summary>
    /// <param name="scene">The complete original actor scene.</param>
    /// <param name="binding">The initial or explicit actor binding with fixed private attachments.</param>
    private static void AssertCompleteSkinOwnership(BethesdaViewerScene scene, BethesdaViewerHavokAnimation binding)
    {
        var owned = binding.BoundNodeIndices.ToHashSet();
        Assert.All(scene.MeshParts.Where(part => part.Skin is not null),
            part => Assert.All(part.Skin!.JointNodeIndices, joint => Assert.Contains(joint, owned)));
    }

    /// <summary>Checks independently retained member hashes and the selected original archive without copying payloads.</summary>
    /// <param name="scene">The scene retaining its acquisition receipts.</param>
    /// <param name="path">The expected virtual member path.</param>
    /// <param name="digest">The independently recorded decompressed payload SHA-256.</param>
    /// <param name="archive">The original archive supplying that member.</param>
    private static void AssertSourceRead(BethesdaViewerScene scene, string path, string digest, string archive)
    {
        var reads = scene.AssetReadReceipts.Where(receipt => SamePath(receipt.RequestedPath, path)).ToArray();
        Assert.NotEmpty(reads);
        Assert.All(reads, receipt =>
        {
            Assert.Equal(AssetSelectionStatus.Selected, receipt.Status);
            Assert.Equal(digest, receipt.PayloadSha256);
            Assert.NotNull(receipt.Selected);
            Assert.EndsWith(archive, receipt.Selected.SourcePath, StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>Retains the five independently inspected original Bow character startup sources.</summary>
    private static Dictionary<string, string> ExpectedPrivateSources() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["BowProject.hkx"] = "db7681125508e6e489bd975f16751f271a7e03be5b05203372a83d7ea8403278",
        ["Characters/BowCharacter.hkx"] = "e514b0e9cdd24c4aef1fbe9673653b066d3c67c31b308c93b1051e7a789ba149",
        ["Character Assets/skeleton.hkx"] = "762251a7c5e1eb06b3a55b2da7ee1ce6b852c3e09365b4931f98db6230072840",
        ["Behaviors/BowBehavior.hkx"] = "8af2b33908926e53a2777ce70f4268bf527a85c9f099d1513744dbf63086b353",
        ["Animations/Bow_DrawHeavy.hkx"] = "69646abf903d36ffc49b3721c22922dfd6bc2e09d83b20b1a9ca0159bfb58f5d"
    };

    /// <summary>Compares virtual source paths without changing their selected archive identity.</summary>
    /// <param name="first">The acquired source path.</param>
    /// <param name="second">The expected source path.</param>
    private static bool SamePath(string? first, string? second) => string.Equals(
        first?.Replace('\\', '/'), second?.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Rejects nonfinite native coordinates before any rendering or capture is attempted.</summary>
    /// <param name="value">A posed native position or joint translation.</param>
    private static void AssertFinite(Vector3 value) =>
        Assert.True(float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z));
}
