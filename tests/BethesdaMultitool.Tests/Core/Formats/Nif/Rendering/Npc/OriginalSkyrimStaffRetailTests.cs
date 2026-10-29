// SPDX-License-Identifier: 0BSD
using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Havok;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.D3D12.Viewer;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Original staff sources retain their masked neutral pose and native sheathed hiding, without claiming drawn gameplay.</summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class OriginalSkyrimStaffRetailTests
{
    private const string Directory = "meshes/actors/character/";
    private const string StaffClip = Directory + "Animations/StaffRight_Idle.hkx";
    private const string StaffModel = "meshes/weapons/staff01/staff01.nif";
    private const string StaffModelDigest = "5648ef204d88947ae391e0673e6f3937b431f4a12529afa1e901df18ee1f698f";

    /// <summary>The unchanged full Brelyna selection resolves templated clothing and the authored staff pose while retaining the hidden staff's source evidence.</summary>
    [Fact]
    public async Task DefaultBrelynaRetainsArmorTemplateProvenanceAndHiddenStaffThroughNativePreparationAsync()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        const uint brelyna = 0x0001C196;
        const string selectedStaffPath = @"meshes\Weapons\DragonPriest\DragonPriestStaff3rd.nif";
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
        Assert.Single(scan.MainRecords, item => item.FormId == brelyna && item.RecordType == "NPC_");
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(brelyna, "Skyrim.esm"));
        Assert.Equal("BrelynaMaryon", appearance.EditorId);
        Assert.True(appearance.IsFemale);
        Assert.Empty(appearance.SourcePreparationIssues);
        var robe = AssertTemplateEquipment(appearance, master!, 0x0010D670, 0x0010CEE4, 4, [0x0010D690]);
        // The parent has two authored hood ARMAs; normal race/sex selection decides which applies.
        var hood = AssertTemplateEquipment(appearance, master!, 0x0010DD3B, 0x0010D2B5, 0x1002,
            [0x0010D69C, 0x0010D69E]);
        var selected = Assert.IsType<WeaponVisual>(appearance.WeaponVisual);
        Assert.Equal(0x0004DEE3u, selected.WeaponFormId);
        Assert.Equal("StaffLightningBolt", selected.EditorId);
        Assert.Equal(OriginalSkyrimWeaponType.Staff, selected.SkyrimWeaponType);
        Assert.Equal(WeaponVisualSourceKind.EsmBestWeapon, selected.SourceKind);
        Assert.Equal(WeaponAttachmentMode.HolsterPose, selected.AttachmentMode);
        Assert.True(selected.IsVisible);
        Assert.True(SamePath(selectedStaffPath, selected.MeshPath));
        Assert.Null(selected.HolsterProfileKey);

        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        var scene = service.BuildViewerScene(brelyna, new NpcCompositionOptions(), cancellationToken: token);
        Assert.NotNull(scene);
        Assert.Empty(scene.AnimationClips);
        Assert.Empty(scene.FixedHavokAttachments);
        Assert.Contains(scene.MeshParts, part => SamePath(part.Submesh.SourceNifPath, appearance.FaceGenNifPath));
        var initial = Assert.IsType<BethesdaViewerHavokAnimation>(scene.InitialHavokPose);
        Assert.True(initial.IsInitialPose);
        Assert.NotEmpty(initial.BoundNodeIndices);
        var boundNodes = initial.BoundNodeIndices.ToHashSet();
        Assert.All(scene.MeshParts.Where(part => part.Skin is not null),
            part => Assert.All(part.Skin!.JointNodeIndices, joint => Assert.Contains(joint, boundNodes)));

        // This is the normal equipped staff context, not a weapon-disabled or bind-pose workaround.
        // Its selected animation is acquired, but original sheathed slot39 contributes no model geometry.
        AssertSelectedSourceRead(scene, StaffClip, "Skyrim - Animations.bsa",
            "a44966394361e33b4125b8580731e83deac3bd44e29ec6185fd0ba23c6b45cf5");
        AssertSelectedSourceRead(scene, selectedStaffPath, "Skyrim - Meshes.bsa");
        Assert.Contains(scene.AssetUses.Nodes, node => node.Owner?.Signature == "WEAP" &&
            node.Owner.FileLocalFormId == 0x0004DEE3 && SamePath(node.RequestedPath, selectedStaffPath));
        Assert.DoesNotContain(scene.MeshParts, part => SamePath(part.Submesh.SourceNifPath, selectedStaffPath));

        token.ThrowIfCancellationRequested();
        var decoded = BethesdaViewerSceneDecoder12.Decode(scene);
        var posed = BethesdaViewerScenePoseMaterializer12.Materialize(decoded);
        Assert.NotNull(posed.InitialNodeWorlds);
        Assert.True(posed.Bounds?.IsFinite == true);
        Assert.Empty(posed.UnsupportedMeshParts);
        foreach (var item in robe.Concat(hood))
        {
            var parts = scene.MeshParts.Select((part, index) => (part, index))
                .Where(value => SamePath(value.part.Submesh.SourceNifPath, item.MeshPath)).ToArray();
            Assert.NotEmpty(parts);
            Assert.Contains(parts, value => posed.IsPartVisible(value.index) && value.part.Submesh.TriangleCount > 0);
            AssertSelectedSourceRead(scene, item.MeshPath, "Skyrim - Meshes.bsa");
        }
        for (var index = 0; index < scene.MeshParts.Count; index++)
        {
            var part = scene.MeshParts[index];
            Assert.Equal(part.Submesh.VertexCount, posed.Mesh.Submeshes[index].Vertices.Length);
            Assert.Equal(part.Submesh.TriangleCount * 3, posed.Mesh.Submeshes[index].Indices.Length);
            Assert.All(posed.Mesh.Submeshes[index].Vertices, vertex => AssertFinite(vertex.Position));
        }
        Assert.All(initial.BoundNodeIndices, index => AssertFinite(posed.InitialNodeWorlds[index].Translation));
    }

    /// <summary>Both empty and shield left hands retain the authored staff overlay while its validated model stays hidden without a fabricated mount.</summary>
    [Fact]
    public void OriginalStaffUsesAuthoredMaskAndKeepsSheathedModelHidden()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes/animations"));
        var expected = ExpectedReads();
        var files = new Dictionary<string, Havok2010Packfile>(StringComparer.OrdinalIgnoreCase);
        var poses = new List<(OriginalSkyrimInitialPose Staff, OriginalSkyrimInitialPose Basis)>();
        using (var meshes = archives.MeshPlan is { } plan
            ? MeshArchiveSet.Open(plan)
            : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], archives.MeshesBsaPaths.Skip(1).ToArray()))
        {
            var project = Havok2010CharacterProjectResolver.Resolve(meshes.Selection, Directory + "defaultmale.hkx", token);
            Assert.Equal(new[]
            {
                "e9d6f2de5400c224a648a53753477f66751d866704a3fc81554894539538ee89",
                "23b975e934da1aec2fda84b6feac1852f06b240ad2065d3e1fe2aac59fac7e5c"
            }, project.SourceReceipts.Select(receipt => receipt.PayloadSha256));

            Havok2010Packfile Read(string path)
            {
                if (files.TryGetValue(path, out var cached)) return cached;
                Assert.True(expected.TryGetValue(path, out var digest), $"Unexpected active staff source: {path}");
                var selected = meshes.Selection.Read(path, 64 * 1024 * 1024, token);
                Assert.Equal(AssetSelectionStatus.Selected, selected.Receipt.Status);
                Assert.Equal(digest, selected.Receipt.PayloadSha256);
                Assert.NotNull(selected.Value);
                Assert.NotNull(selected.Receipt.Selected);
                Assert.EndsWith("Skyrim - Animations.bsa", selected.Receipt.Selected.SourcePath,
                    StringComparison.OrdinalIgnoreCase);
                var file = Havok2010PackfileReader.Read(selected.Value, token);
                files.Add(path, file);
                return file;
            }

            foreach (var leftHand in new[] { 0, 10 })
            {
                var staff = OriginalSkyrimInitialPosePreparation.Prepare(project, Read, .25f, 8, leftHand, token);
                var basis = OriginalSkyrimInitialPosePreparation.Prepare(project, Read, .25f, 1, leftHand, token);
                poses.Add((staff, basis));
                Assert.NotEqual(basis.SourceDigest, staff.SourceDigest);
                Assert.Contains(staff.SelectionTrace, line => line.EndsWith(":2:255792:hkbManualSelectorGenerator", StringComparison.Ordinal));
                Assert.Contains(staff.SelectionTrace, line => line.EndsWith(":2:256000:BSBoneSwitchGenerator", StringComparison.Ordinal));
                Assert.Contains(staff.SelectionTrace, line => line.EndsWith(":2:125968:hkbClipGenerator", StringComparison.Ordinal));
            }
            Assert.Equal(expected.Keys.Order(StringComparer.OrdinalIgnoreCase), files.Keys.Order(StringComparer.OrdinalIgnoreCase),
                StringComparer.OrdinalIgnoreCase);
            AssertOriginalMask(project);

            var selectedModel = meshes.Selection.Read(StaffModel, 16 * 1024 * 1024, token);
            Assert.Equal(AssetSelectionStatus.Selected, selectedModel.Receipt.Status);
            Assert.Equal(StaffModelDigest, selectedModel.Receipt.PayloadSha256);
            Assert.NotNull(selectedModel.Value);
            Assert.NotNull(selectedModel.Receipt.Selected);
            Assert.EndsWith("Skyrim - Meshes.bsa", selectedModel.Receipt.Selected.SourcePath, StringComparison.OrdinalIgnoreCase);
            var bytes = selectedModel.Value;
            Assert.Equal(31609, bytes.Length);
            var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
            var extracted = NifExportExtractor.Extract(bytes, info);
            var root = Assert.Single(extracted.Nodes, node => node.ParentBlockIndex is null);
            Assert.Equal(0, root.BlockIndex);
            Assert.Equal("Staff01", root.Name);
            Assert.Equal("WeaponStaff08", NifBlockParsers.ReadParentNodeExtraData(bytes, info.Blocks[root.BlockIndex], info));
            var part = Assert.Single(extracted.MeshParts);
            Assert.Equal(7, part.Submesh.SourceBlockIndex);
            Assert.Equal("Staff01:0", part.Name);
            Assert.Equal(638, part.Submesh.TriangleCount);
            Assert.Null(part.Skin);
            var positions = part.Submesh.Positions.ToArray();
            var scene = new GlbScene();
            var sceneRoot = Assert.Single(scene.Nodes);

            // Original slot39 overrides valid Prn and locally culls the clone when WeaponDrawn=false.
            // The preview therefore needs neither WeaponStaff08 nor an invented Weapon mount.
            OriginalSkyrimWeaponAttachment.Add(scene, bytes, info, extracted, StaffModel,
                OriginalSkyrimWeaponType.Staff, new Dictionary<string, int>(StringComparer.Ordinal));
            Assert.Same(sceneRoot, Assert.Single(scene.Nodes));
            Assert.Empty(scene.MeshParts);
            Assert.Equal(positions, part.Submesh.Positions);
            Assert.Equal(StaffModelDigest, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }

        var clipFile = files[StaffClip];
        var animation = Assert.Single(clipFile.SplineAnimations);
        Assert.Equal(8.966666221618652f, animation.Duration);
        Assert.Equal(270, animation.FrameCount);
        Assert.Equal(99, animation.TransformTrackCount);
        Assert.Equal(4, animation.FloatTrackCount);
        Assert.Null(animation.ExtractedMotion);
        var binding = Assert.Single(clipFile.AnimationBindings);
        Assert.Equal("NPC Root [Root]", binding.OriginalSkeletonName);
        Assert.Equal((sbyte)0, binding.BlendHint);
        Assert.Empty(binding.TransformTrackToBoneIndices);
        Assert.Equal(new short[] { 4, 5, 6, 7 }, binding.FloatTrackToFloatSlotIndices);
        var sampler = Havok2010SplineSampler.Create(animation, token);
        var first = sampler.Sample(0, token);
        foreach (var (staff, basis) in poses)
        {
            var skeleton = Assert.Single(staff.Skeleton.Skeletons, item => item.Name == "NPC Root [Root]");
            Assert.Equal("Weapon", skeleton.Bones[43].Name);
            Assert.Equal("NPC R MagicNode [RMag]", skeleton.Bones[48].Name);
            AssertOverlay(staff.Transforms, staff.Floats, basis.Transforms, basis.Floats, first.Transforms);
            Assert.True(new[] { 43, 48 }.Any(bone => staff.Transforms[bone] != basis.Transforms[bone]),
                "The original staff branch must change at least one selected bone, rather than silently aliasing the neutral branch.");

            Assert.True(staff.PreparedPlayback is not null, staff.PlaybackUnavailableReason);
            Assert.True(basis.PreparedPlayback is not null, basis.PlaybackUnavailableReason);
            var staffPlayback = Assert.IsType<OriginalSkyrimPoseDefinition>(staff.PreparedPlayback).CreatePlayback(token);
            var basisPlayback = Assert.IsType<OriginalSkyrimPoseDefinition>(basis.PreparedPlayback).CreatePlayback(token);
            for (var step = 0; step < 16; step++)
            {
                staffPlayback.Advance(.03125f, token);
                basisPlayback.Advance(.03125f, token);
            }
            var later = sampler.Sample(.5f, token);
            AssertOverlay(staffPlayback.CurrentSample.Transforms, staffPlayback.CurrentSample.Floats,
                basisPlayback.CurrentSample.Transforms, basisPlayback.CurrentSample.Floats, later.Transforms);
        }
    }

    /// <summary>Checks the selected child identity and each source-owned link from its template to its admitted clothing mesh.</summary>
    /// <param name="appearance">The unchanged default actor selection.</param>
    /// <param name="master">The hash-qualified original master path.</param>
    /// <param name="childId">The outfit's selected ARMO identity.</param>
    /// <param name="parentId">The independently dumped TNAM supplier.</param>
    /// <param name="slots">The supplier's authored worn-slot mask.</param>
    /// <param name="addons">The supplier's authored MODL identities before race/sex admission.</param>
    /// <returns>The selected clothing parts without replacing their child ownership.</returns>
    private static EquippedItem[] AssertTemplateEquipment(NpcAppearance appearance, string master,
        uint childId, uint parentId, uint slots, uint[] addons)
    {
        var items = (appearance.EquippedItems ?? []).Where(item => item.SkyrimArmature?.ArmorFormId == childId).ToArray();
        Assert.NotEmpty(items);
        var nodes = appearance.AssetUses.Nodes;
        foreach (var item in items)
        {
            var armature = Assert.IsType<OriginalSkyrimArmature>(item.SkyrimArmature);
            Assert.Contains(armature.AddonFormId, addons);
            Assert.Equal(slots, item.BipedFlags);
            Assert.Equal(slots, armature.OwningArmorFlags);
            Assert.Contains(item.AssetOwners, owner => owner.ArmorFormId == childId && owner.AddonFormId == armature.AddonFormId);
            var mesh = Assert.Single(nodes, node => node.Component == "equipment-mesh" &&
                node.Owner?.FileLocalFormId == armature.AddonFormId && SamePath(node.RequestedPath, item.MeshPath));
            Assert.Equal(armature.EffectiveFemale ? "FemaleModelPath" : "MaleModelPath", mesh.Field);
            var list = Assert.Single(nodes, node => node.Id == Assert.Single(mesh.Parents));
            Assert.Equal("equipment-addon", list.Component);
            Assert.Equal("MODL", list.Field);
            Assert.Equal(parentId, list.Owner?.FileLocalFormId);
            var supplier = Assert.Single(nodes, node => node.Id == Assert.Single(list.Parents));
            Assert.Equal("armor-template-source", supplier.Component);
            Assert.Equal("template-replacement", supplier.Relation);
            Assert.Equal(parentId, supplier.Owner?.FileLocalFormId);
            var template = Assert.Single(nodes, node => node.Id == Assert.Single(supplier.Parents));
            Assert.Equal("armor-template", template.Component);
            Assert.Equal("TNAM", template.Field);
            Assert.Equal("record-reference", template.Relation);
            Assert.Equal(childId, template.Owner?.FileLocalFormId);
            var selection = Assert.Single(nodes, node => node.Id == Assert.Single(template.Parents));
            Assert.Equal("equipment", selection.Component);
            Assert.Equal("selected-default-outfit-item", selection.Field);
            Assert.Equal(childId, selection.Owner?.FileLocalFormId);
            Assert.Contains(nodes, node => node.Component == "equipment-slot" && node.Field == "ETYP" &&
                node.Owner?.FileLocalFormId == parentId && node.Parents.Contains(supplier.Id));
            foreach (var node in new[] { mesh, list, supplier, template, selection })
            {
                var owner = Assert.IsType<AssetRecordOwner>(node.Owner);
                Assert.Equal(node == mesh ? "ARMA" : "ARMO", owner.Signature);
                Assert.Equal("Skyrim.esm", owner.Plugin, ignoreCase: true);
                Assert.Equal(master, owner.FilePath, ignoreCase: true);
                Assert.True(owner.RecordOffset >= 0);
            }
        }
        return items;
    }

    /// <summary>Requires a selected original member receipt, with an independent digest when one is already retained.</summary>
    /// <param name="scene">The full scene retaining acquisition evidence.</param>
    /// <param name="path">The selected virtual member.</param>
    /// <param name="archive">The original supplying archive.</param>
    /// <param name="digest">An optional existing independently recorded payload hash.</param>
    private static void AssertSelectedSourceRead(BethesdaViewerScene scene, string path, string archive, string? digest = null)
    {
        var reads = scene.AssetReadReceipts.Where(receipt => SamePath(receipt.RequestedPath, path)).ToArray();
        Assert.NotEmpty(reads);
        Assert.All(reads, receipt =>
        {
            Assert.Equal(AssetSelectionStatus.Selected, receipt.Status);
            Assert.False(string.IsNullOrWhiteSpace(receipt.PayloadSha256));
            if (digest is not null)
            {
                Assert.Equal(digest, receipt.PayloadSha256);
            }
            Assert.NotNull(receipt.Selected);
            Assert.EndsWith(archive, receipt.Selected.SourcePath, StringComparison.OrdinalIgnoreCase);
        });
    }

    /// <summary>Compares virtual member paths without changing their selected archive identities.</summary>
    /// <param name="first">An acquired source path.</param>
    /// <param name="second">The expected source path.</param>
    private static bool SamePath(string? first, string? second) => string.Equals(
        first?.Replace('\\', '/'), second?.Replace('\\', '/'), StringComparison.OrdinalIgnoreCase);

    /// <summary>Rejects nonfinite native positions or joint translations without creating a graphics device.</summary>
    /// <param name="value">The prepared native coordinate.</param>
    private static void AssertFinite(Vector3 value) =>
        Assert.True(float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z));

    /// <summary>Pins the independently read original character mask instead of trusting a production-selected mask.</summary>
    /// <param name="project">The original male project and character storage.</param>
    private static void AssertOriginalMask(Havok2010CharacterProject project)
    {
        var character = Assert.Single(project.CharacterFile.Characters);
        var strings = Assert.Single(project.CharacterFile.CharacterStrings, item => item.Address == character.StringData);
        Assert.Equal("RHStaffOnly", strings.CharacterPropertyNames[15]);
        Assert.Equal((sbyte)5, character.CharacterPropertyInfos[15].Type);
        var values = Assert.Single(project.CharacterFile.VariableValueSets, item => item.Address == character.CharacterPropertyValues);
        Assert.Equal(5u, values.WordVariableValues[15]);
        var mask = Assert.Single(project.CharacterFile.BoneWeightArrays, item => item.Address == values.VariantVariableValues[5]);
        Assert.Equal(99, mask.Weights.Length);
        Assert.Equal(new[] { 43, 48 }, mask.Weights.Select((weight, bone) => (weight, bone))
            .Where(item => item.weight == 1).Select(item => item.bone));
        Assert.All(mask.Weights, weight => Assert.True(weight is 0 or 1));
    }

    /// <summary>Requires only the two authored translation/rotation lanes to come from the staff clip; scales and floats retain the basis.</summary>
    /// <param name="actual">The prepared staff transforms.</param>
    /// <param name="actualFloats">The prepared staff float tracks.</param>
    /// <param name="basis">The corresponding complete neutral basis.</param>
    /// <param name="basisFloats">The corresponding neutral float tracks.</param>
    /// <param name="replacement">The independently selected original staff clip sample.</param>
    private static void AssertOverlay(IReadOnlyList<Havok2010SplineTransform> actual, IReadOnlyList<float> actualFloats,
        IReadOnlyList<Havok2010SplineTransform> basis, IReadOnlyList<float> basisFloats,
        IReadOnlyList<Havok2010SplineTransform> replacement)
    {
        Assert.Equal(99, actual.Count);
        Assert.Equal(basisFloats.ToArray(), actualFloats.ToArray());
        for (var bone = 0; bone < actual.Count; bone++)
        {
            var expected = bone is 43 or 48 ? replacement[bone] : basis[bone];
            Assert.Equal(expected.Translation, actual[bone].Translation);
            Assert.Equal(expected.Rotation, actual[bone].Rotation);
            Assert.Equal(basis[bone].Scale, actual[bone].Scale);
            var translation = actual[bone].Translation;
            Assert.True(float.IsFinite(translation.X) && float.IsFinite(translation.Y) && float.IsFinite(translation.Z));
            Assert.True(actual[bone].Rotation.LengthSquared() > 0);
        }
    }

    /// <summary>Returns independently retained original source hashes for the two left-hand contexts used by this fixture.</summary>
    /// <returns>Owned case-insensitive virtual member identities; no extracted payloads are stored by the test.</returns>
    private static Dictionary<string, string> ExpectedReads() => new(StringComparer.OrdinalIgnoreCase)
    {
        [Directory + "Behaviors/0_Master.hkx"] = "e8fc804e5ab87ba83b3aafbeaca3b7b71b14be2718145333f177448839b2a269",
        [Directory + "Behaviors/MT_Behavior.hkx"] = "f4e0e6b856ec66d8232a866723c7dc087040c0a27610437e918b62de20635449",
        [Directory + "Behaviors/IdleBehavior.hkx"] = "8be23ddabb59ddda520ff10495d7aa6e3f3b6f26294d006ca8036b5c96d1a54d",
        [Directory + "Character Assets/skeleton.hkx"] = "16a91abddbdcf4760e922a30f62ac5b1ee053e8ff904fc13470f7b5d52e5b04d",
        [Directory + "Animations/male/MT_Idle.HKX"] = "18cb036b010e6fadd9dc382e29bd9d5e1c19a26c6468056600e8e021141e9e89",
        [Directory + "Animations/male/weaponAdjustment.hkx"] = "2a652fc6a17745477ddce9ba8cd0553abd3246c6195e991d4c9a5ed9ed2c668d",
        [Directory + "Animations/MT_Idle_Skinny.hkx"] = "e142c274019a8a6ff0bc7ec27a08b2f8e478f8bb60d5e6dea0dce4c45c055236",
        [Directory + "Animations/MT_IdleMuscularOffset.hkx"] = "687df808549f43cf3b8f1a18ef59e9c6717ced46227b052a818e5e804aeb896f",
        [Directory + "Animations/Shd_BlockIdle.hkx"] = "8c629a786ec6de67f100361b834b51d275f8ae41b797effc63ffd6e501fe7bd6",
        [StaffClip] = "a44966394361e33b4125b8580731e83deac3bd44e29ec6185fd0ba23c6b45cf5"
    };
}
