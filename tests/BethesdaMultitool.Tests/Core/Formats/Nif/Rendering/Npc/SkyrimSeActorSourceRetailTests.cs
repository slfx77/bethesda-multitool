using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Checks independently inspected SSE actor selections through complete authored-pose viewer preparation.</summary>
/// <remarks>This is the first actor workflow discriminator, not general SSE actor or engine-rendering equivalence.</remarks>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimSeActorSourceRetailTests
{
    private static readonly uint[] ExpectedArmor = [0x13951, 0x13952, 0x13953, 0x13955];
    private static readonly uint[] ExpectedAddons = [0x179AD, 0x179AE, 0x179AF, 0x22964];
    // SSE SkinNaked MODL order at payload0x120/0x12A/0x134 is feet, hands, body; never sort selected armatures.
    private static readonly uint[] ExpectedSkinAddons = [0xD6E, 0xD6C, 0xD67];
    private static readonly uint[] ExpectedSkinTextures = [0x3EDE7, 0x3EDE9, 0x3EDE7];
    private static readonly string[] ExpectedSkinModels =
        [@"meshes\Actors\Character\Character Assets\FemaleFeet_1.nif",
            @"meshes\Actors\Character\Character Assets\FemaleHands_1.nif",
            @"meshes\Actors\Character\Character Assets\FemaleBody_1.nif"];
    private static readonly string[] ExpectedSkinCompanions =
        [@"meshes\Actors\Character\Character Assets\FemaleFeet_0.nif",
            @"meshes\Actors\Character\Character Assets\FemaleHands_0.nif",
            @"meshes\Actors\Character\Character Assets\FemaleBody_0.nif"];
    private static readonly string[] ExpectedEquipment =
        [@"meshes\Armor\Steel\F\Boots_1.nif", @"meshes\Armor\Steel\F\CuirassLight_1.nif",
            @"meshes\Armor\Steel\F\Gauntlets_1.nif", @"meshes\Armor\Steel\Shield.nif"];

    private static readonly uint[] _expectedAddvarArmor = [0x4223D, 0x4223C];
    private static readonly uint[] _expectedAddvarAddons = [0x42239, 0x42238];
    private static readonly string[] _expectedAddvarModels =
        [@"meshes\Actors\Character\Character Assets\MaleFeet_0.nif",
            @"meshes\Actors\Character\Character Assets\MaleHands_0.nif",
            @"meshes\Actors\Character\Character Assets\MaleBody_0.nif",
            @"meshes\Clothes\MerchantClothes\bootsm_0.nif",
            @"meshes\Clothes\MerchantClothes\outfitm_0.nif"];
    private static readonly string[] _expectedAddvarCompanions =
        [@"meshes\Actors\Character\Character Assets\MaleFeet_1.nif",
            @"meshes\Actors\Character\Character Assets\MaleHands_1.nif",
            @"meshes\Actors\Character\Character Assets\MaleBody_1.nif",
            @"meshes\Clothes\MerchantClothes\bootsm_1.nif",
            @"meshes\Clothes\MerchantClothes\outfitm_1.nif"];

    /// <summary>The original SSE record retains weight, equipment, source textures and complete initial-pose geometry before crop.</summary>
    /// <returns>Completion after the existing source loader and actor service finish.</returns>
    [Fact]
    public async Task OriginalSseLydiaPreparesFullActorWithEquipmentAndAuthoredInitialPose()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.SteamGameFile("Skyrim Special Edition", Path.Combine("Data", "Skyrim.esm"));
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed SSE Skyrim.esm"));
        Assert.Equal(249752131L, new FileInfo(master!).Length);
        await using (var stream = File.OpenRead(master!))
        {
            Assert.Equal("e198c3b85e5e48e0c92a6580d8f66e644256b68d812ee32b61735cf9b753df73",
                Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)));
        }
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.Equal(BethesdaGame.Skyrim, scan.Game); // Existing record-family identity includes SSE.
        const uint lydia = 0xA2C8E;
        var physical = Assert.Single(scan.MainRecords, record => record.FormId == lydia && record.RecordType == "NPC_");
        Assert.Equal(0xA0E0CCL, physical.Offset);
        Assert.Equal(603u, physical.DataSize);
        Assert.True(physical.IsCompressed);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, scan.MainRecords, scan.BigEndianRecords > 0, scan.Game,
            cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var inspector = new ActorInspector(loaded.Records);
        var inspected = inspector.Inspect(lydia, false, playerLevel: 20, seed: 1, cancellationToken: token);
        Assert.NotNull(inspected);
        var generated = Assert.IsType<ActorInventoryGeneration>(inspected.Generation);
        Assert.True(generated.Complete);
        Assert.Equal(ExpectedArmor, generated.DefaultOutfitItems!.Select(item => item.ItemFormId));
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(lydia, "Skyrim.esm", 20, generated));
        Assert.True(appearance.IsFemale);
        Assert.True(appearance.UsesOppositeGenderAnimations); // Original SSE ACBS payload +0x30: 0x000808B1.
        Assert.Equal(@"meshes\Actors\Character\DefaultMale.hkx", appearance.BehaviorProjectPath);
        Assert.Empty(appearance.BehaviorProjectIssues);
        Assert.Equal(100f, appearance.Weight);
        Assert.Contains(appearance.AssetUses.Nodes, node => node.Component == "skeleton" &&
            node.Owner is { Signature: "RACE", FileLocalFormId: 0x13746 });
        Assert.Equal(new Vector3(0.8078432083129883f, 0.803921639919281f, 0.8000000715255737f), appearance.BodyTint);
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Empty(appearance.AmmunitionIssues);
        Assert.Null(appearance.Ammunition);
        Assert.Equal(@"meshes\actors\Character\Character Assets Female\skeleton_female.nif", appearance.SkeletonNifPath);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Skyrim.esm\000A2C8E.nif", appearance.FaceGenNifPath);
        Assert.Equal(ExpectedSkinAddons, appearance.SkinParts!.Select(part => part.SkyrimArmature!.AddonFormId));
        Assert.Equal(ExpectedSkinTextures, appearance.SkinParts.Select(part => part.SkyrimArmature!.TextureSet!.FormId));
        Assert.Equal(ExpectedSkinModels, appearance.SkinParts.Select(part => part.MeshPath));
        Assert.Equal(ExpectedSkinCompanions, appearance.SkinParts.Select(part => part.SkyrimArmature!.RequiredCompanionPath));
        Assert.NotNull(appearance.EquippedItems);
        Assert.Equal(ExpectedArmor, appearance.EquippedItems.Select(part => part.SkyrimArmature!.ArmorFormId));
        Assert.Equal(ExpectedAddons, appearance.EquippedItems.Select(part => part.SkyrimArmature!.AddonFormId));
        Assert.Equal(ExpectedEquipment, appearance.EquippedItems.Select(part => part.MeshPath));
        Assert.All(appearance.SkinParts.Concat(appearance.EquippedItems), part =>
        {
            Assert.Null(part.SkyrimArmature!.NormalizedWeight);
            Assert.Empty(part.SkyrimArmature.AlternateTextures);
        });
        Assert.Equal(0x13989u, appearance.WeaponVisual!.WeaponFormId);
        Assert.Equal(OriginalSkyrimWeaponType.OneHandSword, appearance.WeaponVisual.SkyrimWeaponType);
        Assert.Equal(@"meshes\Weapons\Steel\SteelSword.nif", appearance.WeaponVisual.MeshPath);

        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed SSE mesh archives"));
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        var project = service.ResolveAuthoredHavokProject(lydia, token);
        Assert.Equal("meshes/actors/character/characters/defaultmale.hkx", project.CharacterPath, ignoreCase: true);
        Assert.Equal("meshes/actors/character/character assets/skeleton.hkx", project.RigPath, ignoreCase: true);
        Assert.Equal("meshes/actors/character/behaviors/0_master.hkx", project.BehaviorPath, ignoreCase: true);
        Assert.Equal("meshes/actors/character/animations/male/mt_idle.hkx",
            project.ResolveAnimationPath(@"Animations\male\MT_Idle.HKX"), ignoreCase: true);
        Assert.Equal("936a9e67975acb99847beee3ee915bb23a58b7e27215449615587c3064499e74",
            project.SourceReceipts[0].PayloadSha256);
        Assert.Equal("7be396b8d1658949800b4bc3ce963d999ff3b9ec9997a04c1a387f774c9e6395",
            project.SourceReceipts[1].PayloadSha256);
        var viewer = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(lydia,
            headOnly: false, noEquip: false, noWeapon: false, previewPlayerLevel: 20,
            generation: generated, cancellationToken: token));
        Assert.True(viewer.InitialHavokPose!.IsInitialPose);
        Assert.Equal(99, viewer.InitialHavokPose.Skeleton.Bones.Length);
        Assert.False(viewer.InitialHavokPose.IsNeutralPosePlayback);
        Assert.NotNull(viewer.InitialHavokPose.NeutralPosePlaybackUnavailableReason);
        Assert.All(appearance.EquippedItems, item => Assert.Contains(viewer.MeshParts,
            part => string.Equals(part.Submesh.SourceNifPath, item.MeshPath, StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(viewer.MeshParts, part => string.Equals(part.Submesh.SourceNifPath,
            appearance.FaceGenNifPath, StringComparison.OrdinalIgnoreCase));
        var swords = viewer.MeshParts.Where(part => string.Equals(part.Submesh.SourceNifPath,
            appearance.WeaponVisual.MeshPath, StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.NotEmpty(swords);
        Assert.All(swords, part => Assert.Null(part.Skin));
        var shields = viewer.MeshParts.Where(part => part.Submesh.SourceNifPath?.EndsWith(
            @"Steel\Shield.nif", StringComparison.OrdinalIgnoreCase) == true).ToArray();
        Assert.NotEmpty(shields);
        Assert.All(shields, part =>
        {
            Assert.Null(part.Skin);
            var node = viewer.Nodes[part.NodeIndex!.Value];
            Assert.Equal("SHIELD", viewer.Nodes[node.ParentIndex!.Value].LookupName);
        });
        Assert.Contains(viewer.MeshParts, part => part.Submesh.OriginalSkyrimSkin is
        { SourceProfile: SkyrimActorSourceProfile.SkyrimSpecialEdition, IsFacegenHead: true });
        Assert.Contains(viewer.MeshParts, part => part.Submesh.OriginalSkyrimSkin is
        { SourceProfile: SkyrimActorSourceProfile.SkyrimSpecialEdition, IsFacegenHead: false, ModelSpaceNormals: true });
        Assert.All(viewer.MeshParts, part =>
        {
            Assert.NotEmpty(part.Submesh.Triangles);
            Assert.Null(part.Submesh.ShaderMetadata?.OriginalSkyrimLighting);
        });
    }

    /// <summary>Prepares Addvar's five interior-weight source pairs, selected outfit, baked head and sheathed dagger with an authored static pose.</summary>
    /// <returns>Completion after the existing installed-source resolver and headless actor assembly finish.</returns>
    /// <remarks>This checks source selection and finite complete geometry, not GPU pixels or native-game rendering equivalence.</remarks>
    [Fact]
    public async Task OriginalSseAddvarPreparesInteriorWeightActorWithDaggerAndAuthoredInitialPose()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.SteamGameFile("Skyrim Special Edition", Path.Combine("Data", "Skyrim.esm"));
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed SSE Skyrim.esm"));
        await using (var stream = File.OpenRead(master!))
        {
            Assert.Equal("e198c3b85e5e48e0c92a6580d8f66e644256b68d812ee32b61735cf9b753df73",
                Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)));
        }
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.Equal(BethesdaGame.Skyrim, scan.Game);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, scan.MainRecords, scan.BigEndianRecords > 0, scan.Game,
            cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        const uint addvar = 0x13255;
        var inspector = new ActorInspector(loaded.Records);
        var inspected = inspector.Inspect(addvar, false, playerLevel: 20, seed: 1, cancellationToken: token);
        Assert.NotNull(inspected);
        var generated = Assert.IsType<ActorInventoryGeneration>(inspected.Generation);
        Assert.True(generated.Complete);
        Assert.Equal(_expectedAddvarArmor, generated.DefaultOutfitItems!.Select(item => item.ItemFormId));
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(addvar, "Skyrim.esm", 20, generated));
        Assert.False(appearance.IsFemale);
        Assert.False(appearance.UsesOppositeGenderAnimations);
        Assert.Equal(75f, appearance.Weight);
        Assert.Equal(@"meshes\Actors\Character\DefaultMale.hkx", appearance.BehaviorProjectPath);
        Assert.Empty(appearance.BehaviorProjectIssues);
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.Contains(appearance.AssetUses.Nodes, node => node.Component == "skeleton" &&
            node.Owner is { Signature: "RACE", FileLocalFormId: 0x13746 });
        Assert.Empty(appearance.AmmunitionIssues);
        Assert.Null(appearance.Ammunition);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Skyrim.esm\00013255.nif",
            appearance.FaceGenNifPath, ignoreCase: true);
        Assert.NotNull(appearance.SkinParts);
        Assert.NotNull(appearance.EquippedItems);
        Assert.Equal(ExpectedSkinAddons, appearance.SkinParts.Select(part => part.SkyrimArmature!.AddonFormId));
        Assert.Equal(_expectedAddvarArmor, appearance.EquippedItems.Select(part => part.SkyrimArmature!.ArmorFormId));
        Assert.Equal(_expectedAddvarAddons, appearance.EquippedItems.Select(part => part.SkyrimArmature!.AddonFormId));
        var pairs = appearance.SkinParts.Concat(appearance.EquippedItems).ToArray();
        Assert.Equal(_expectedAddvarModels, pairs.Select(part => part.MeshPath), StringComparer.OrdinalIgnoreCase);
        Assert.Equal(_expectedAddvarCompanions, pairs.Select(part => part.SkyrimArmature!.RequiredCompanionPath),
            StringComparer.OrdinalIgnoreCase);
        Assert.All(pairs, part => Assert.Equal(.75f, part.SkyrimArmature!.NormalizedWeight));
        Assert.Equal(0x1397Eu, appearance.WeaponVisual!.WeaponFormId);
        Assert.Equal(OriginalSkyrimWeaponType.OneHandDagger, appearance.WeaponVisual.SkyrimWeaponType);
        var weaponPath = appearance.WeaponVisual.MeshPath;
        Assert.NotNull(weaponPath);
        Assert.Equal(@"meshes\Weapons\Iron\IronDagger.nif", weaponPath, ignoreCase: true);

        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed SSE mesh archives"));
        NifExportExtractor.ExtractedScene sourceDagger;
        Matrix4x4 sourceMountLocal;
        using (var meshArchives = archives.MeshPlan is { } meshPlan ? MeshArchiveSet.Open(meshPlan) :
            MeshArchiveSet.Open(archives.MeshesBsaPaths[0],
                archives.MeshesBsaPaths.Length > 1 ? archives.MeshesBsaPaths[1..] : null))
        {
            Assert.True(meshArchives.TryExtractFile(weaponPath, out var daggerBytes,
                out var daggerArchive));
            Assert.Equal("Skyrim - Meshes1.bsa", Path.GetFileName(daggerArchive), ignoreCase: true);
            Assert.Equal("b8ff33680455b920ba9d671059759a458f56b7ec1d2a125c6cae1feb1d5e68ba",
                Convert.ToHexStringLower(SHA256.HashData(daggerBytes)));
            var daggerInfo = Assert.IsType<NifInfo>(NifParser.Parse(daggerBytes));
            sourceDagger = NifExportExtractor.Extract(daggerBytes, daggerInfo);
            var root = Assert.Single(sourceDagger.Nodes, node => node.ParentBlockIndex is null);
            Assert.Equal("WeaponDagger", NifBlockParsers.ReadParentNodeExtraData(daggerBytes,
                daggerInfo.Blocks[root.BlockIndex], daggerInfo));
            Assert.All(sourceDagger.MeshParts, part => Assert.Null(part.Skin));
            Assert.Single(sourceDagger.MeshParts, part => part.Name == "Scb");
            Assert.True(meshArchives.TryExtractFile(appearance.SkeletonNifPath!, out var skeletonBytes,
                out var skeletonArchive));
            Assert.Equal("Skyrim - Meshes0.bsa", Path.GetFileName(skeletonArchive), ignoreCase: true);
            Assert.Equal("139827f3ff6d60377314f761ea1d1ab675d5d25f8619d1ed7d2e06633c007928",
                Convert.ToHexStringLower(SHA256.HashData(skeletonBytes)));
            var skeletonInfo = Assert.IsType<NifInfo>(NifParser.Parse(skeletonBytes));
            var sourceSkeleton = NifExportExtractor.Extract(skeletonBytes, skeletonInfo);
            sourceMountLocal = Assert.Single(sourceSkeleton.Nodes, node => node.Name == "WeaponDagger").LocalTransform;
        }
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        var viewer = Assert.IsType<BethesdaViewerScene>(service.BuildViewerScene(addvar,
            headOnly: false, noEquip: false, noWeapon: false, previewPlayerLevel: 20,
            generation: generated, cancellationToken: token));
        Assert.All(appearance.EquippedItems, item => Assert.Contains(viewer.MeshParts,
            part => string.Equals(part.Submesh.SourceNifPath, item.MeshPath, StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(viewer.MeshParts, part => string.Equals(part.Submesh.SourceNifPath,
            appearance.FaceGenNifPath, StringComparison.OrdinalIgnoreCase) && part.Submesh.OriginalSkyrimSkin is
            { SourceProfile: SkyrimActorSourceProfile.SkyrimSpecialEdition, IsFacegenHead: true });
        var daggers = viewer.MeshParts.Where(part => string.Equals(part.Submesh.SourceNifPath,
            appearance.WeaponVisual.MeshPath, StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.NotEmpty(daggers);
        var mount = Assert.Single(viewer.Nodes, node => node.LookupName == "WeaponDagger");
        Assert.Equal(sourceMountLocal, mount.LocalTransform);
        var sourceRoot = Assert.Single(sourceDagger.Nodes, node => node.ParentBlockIndex is null);
        Assert.Equal(sourceDagger.MeshParts.Count, daggers.Length);
        Assert.All(daggers, part =>
        {
            Assert.Null(part.Skin);
            var sourcePart = Assert.Single(sourceDagger.MeshParts,
                item => item.Submesh.SourceBlockIndex == part.Submesh.SourceBlockIndex);
            var node = viewer.Nodes[part.NodeIndex!.Value];
            Assert.Equal(sourcePart.ShapeLocalTransform, node.LocalTransform);
            var parent = viewer.Nodes[node.ParentIndex!.Value];
            if (part.Name == "Scb")
            {
                // The shared rigid route preserves the authored local transform when reparenting Scb.
                Assert.Same(mount, parent);
            }
            else
            {
                Assert.Equal(sourceRoot.BlockIndex, parent.SourceBlockIndex);
                Assert.Equal(sourceRoot.LocalTransform, parent.LocalTransform);
                Assert.Same(mount, viewer.Nodes[parent.ParentIndex!.Value]);
            }
        });
        Assert.All(viewer.MeshParts, part =>
        {
            Assert.NotEmpty(part.Submesh.Triangles);
            Assert.NotEmpty(part.Submesh.Positions);
            Assert.All(part.Submesh.Positions, value => Assert.True(float.IsFinite(value)));
        });
        var pose = Assert.IsType<BethesdaViewerHavokAnimation>(viewer.InitialHavokPose);
        Assert.True(pose.IsInitialPose);
        Assert.Equal(99, pose.Skeleton.Bones.Length);
        Assert.False(pose.IsNeutralPosePlayback);
        Assert.Null(pose.CreateNeutralPosePlayback());
        Assert.Equal(string.Empty, pose.NeutralPosePlaybackUnavailableReason);
        Assert.Equal(float.PositiveInfinity, pose.NeutralPosePlaybackEndExclusive);
        Assert.Equal(9.133333206176758f, pose.NeutralPosePlaybackDuration);
        var selectedPlayback = pose.SelectNeutralPosePlayback().CreateNeutralPosePlayback();
        Assert.NotNull(selectedPlayback);
        selectedPlayback.Advance(.5f, token);
        Assert.Equal(.5f, selectedPlayback.ElapsedSeconds);
        selectedPlayback.Advance(7, token);
        Assert.Equal(7.5, selectedPlayback.ElapsedSeconds);
        selectedPlayback.Advance(2.5f, token);
        Assert.Equal(10d, selectedPlayback.ElapsedSeconds);
        Assert.All(selectedPlayback.CurrentSample.Transforms, transform =>
        {
            Assert.True(float.IsFinite(transform.Translation.X) && float.IsFinite(transform.Translation.Y) &&
                float.IsFinite(transform.Translation.Z) && float.IsFinite(transform.Translation.W));
            Assert.True(float.IsFinite(transform.Scale.X) && float.IsFinite(transform.Scale.Y) &&
                float.IsFinite(transform.Scale.Z) && float.IsFinite(transform.Scale.W));
            Assert.True(float.IsFinite(transform.Rotation.LengthSquared()) && transform.Rotation.LengthSquared() > 0);
        });
        var beforeRejectedUpdate = selectedPlayback.CurrentSample;
        var beforeRejectedRevision = selectedPlayback.Revision;
        Assert.Throws<ArgumentOutOfRangeException>(() => selectedPlayback.Advance(float.NaN, token));
        Assert.Same(beforeRejectedUpdate, selectedPlayback.CurrentSample);
        Assert.Equal(beforeRejectedRevision, selectedPlayback.Revision);
        Assert.Equal(10d, selectedPlayback.ElapsedSeconds);
        var restLocals = viewer.Nodes.Select(node => node.LocalTransform).ToArray();
        var posedLocals = (Matrix4x4[])restLocals.Clone();
        var visibility = new bool[viewer.Nodes.Count];
        pose.Evaluate(0, posedLocals, visibility);
        Assert.All(posedLocals, matrix =>
        {
            foreach (var value in new[] { matrix.M11, matrix.M12, matrix.M13, matrix.M14,
                matrix.M21, matrix.M22, matrix.M23, matrix.M24, matrix.M31, matrix.M32, matrix.M33, matrix.M34,
                matrix.M41, matrix.M42, matrix.M43, matrix.M44 })
            {
                Assert.True(float.IsFinite(value));
            }
        });
        Assert.Contains(pose.BoundNodeIndices, index => posedLocals[index] != restLocals[index]);
        var laterLocals = (Matrix4x4[])restLocals.Clone();
        pose.Evaluate(1, laterLocals, visibility);
        Assert.Equal(posedLocals, laterLocals);
    }
}
