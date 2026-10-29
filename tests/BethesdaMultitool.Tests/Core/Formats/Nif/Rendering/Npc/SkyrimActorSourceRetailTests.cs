using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     A fixed original-Skyrim NPC selected independently by the existing CLI before preparation.
///     This verifies authored sources through full native-viewer preparation, not GPU pixels or speech binding.
/// </summary>
[Trait("Category", BucketBTestGuard.Category)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class SkyrimActorSourceRetailTests
{
    /// <summary>Original baked-head scars retain their authored tangent normals without inventing unused texture maps.</summary>
    /// <param name="formId">The exact original head member's file-local actor identity.</param>
    /// <param name="expectedBytes">The independently read decompressed member length.</param>
    /// <param name="expectedHash">The independently read complete member SHA-256.</param>
    /// <param name="firstScarBlock">The first independently located scar shape block.</param>
    /// <param name="secondScarBlock">The other scar shape block, or -1 when only one is authored.</param>
    [Theory]
    [InlineData("000a2c90", 356239, "1320c86ea6feb3a4b66d27608378cd0497799dd34f55336491644beea1ed6fbd", 60, 68)]
    [InlineData("00044237", 370637, "33ba33452542a85f6ecc0347971ab949d06fde4e4423116e87c0f4a7ddc1a2c4", 53, -1)]
    public void OriginalHeadScarsPreserveRequiredAndUnusedTextureLanes(string formId, int expectedBytes,
        string expectedHash, int firstScarBlock, int secondScarBlock)
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var token = TestContext.Current.CancellationToken;
        var master = RealAssetPaths.Masters.Skyrim();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed original Skyrim.esm"));
        var archives = BsaDiscovery.Discover(master!);
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes archive"));
        using var meshes = archives.MeshPlan is { } plan
            ? MeshArchiveSet.Open(plan)
            : MeshArchiveSet.Open(archives.MeshesBsaPaths[0], archives.MeshesBsaPaths.Skip(1).ToArray());
        var path = $"meshes/actors/character/facegendata/facegeom/skyrim.esm/{formId}.nif";
        var selected = meshes.Selection.Read(path, 4 * 1024 * 1024, token);
        Assert.Equal(AssetSelectionStatus.Selected, selected.Receipt.Status);
        var bytes = Assert.IsType<byte[]>(selected.Value);
        Assert.Equal(expectedBytes, bytes.Length);
        Assert.Equal(expectedHash, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        var info = Assert.IsType<NifInfo>(NifParser.Parse(bytes));
        Assert.False(info.IsBigEndian);
        Assert.Equal(83u, info.BsVersion);
        // Match actor assembly: original heads use dismember slots that generic mesh extraction excludes.
        var extracted = NifExportExtractor.Extract(bytes, info, preserveDismemberPartitions: true);
        var scars = extracted.MeshParts.Where(part =>
            ((part.Submesh.ShaderMetadata?.ShaderFlags ?? 0u) & (1u << 21)) != 0).ToArray();
        int[] expectedBlocks = secondScarBlock < 0 ? [firstScarBlock] : [firstScarBlock, secondScarBlock];
        Assert.Equal(expectedBlocks, scars.Select(part => part.Submesh.SourceBlockIndex).Order());
        foreach (var scar in scars)
        {
            token.ThrowIfCancellationRequested();
            var mesh = scar.Submesh;
            var metadata = mesh.ShaderMetadata!;
            Assert.Equal(0x8E600303u, metadata.ShaderFlags);
            Assert.Equal(0x00008080u, metadata.ShaderFlags2);
            Assert.Equal(8, metadata.TextureSlots.Count);
            Assert.All(metadata.TextureSlots.Skip(2), Assert.Null);
            Assert.EndsWith(".dds", metadata.GetTextureSlot(0)!, StringComparison.OrdinalIgnoreCase);
            Assert.EndsWith("_n.dds", metadata.GetTextureSlot(1)!, StringComparison.OrdinalIgnoreCase);
            OriginalSkyrimSkinMaterialPolicy.Apply(mesh, null, new Vector3(.5f));
            var material = Assert.IsType<OriginalSkyrimSkinMaterial>(mesh.OriginalSkyrimSkin);
            Assert.False(material.IsFacegenHead);
            Assert.False(material.ModelSpaceNormals);
            Assert.False(material.SoftLightingEnabled);
            Assert.Null(material.SubsurfaceTexturePath);
            Assert.Null(material.SpecularTexturePath);
            Assert.Equal(material.NormalTexturePath, mesh.NormalMapTexturePath);
            Assert.Same(metadata, mesh.ShaderMetadata);
        }

        var head = Assert.Single(extracted.MeshParts, part => part.Submesh.SourceBlockIndex == 14).Submesh;
        OriginalSkyrimSkinMaterialPolicy.Apply(head, null, null);
        var headMaterial = Assert.IsType<OriginalSkyrimSkinMaterial>(head.OriginalSkyrimSkin);
        Assert.True(headMaterial.IsFacegenHead);
        Assert.True(headMaterial.SoftLightingEnabled);
        Assert.Equal(@"textures\actors\character\male\malehead_sk.dds", headMaterial.SubsurfaceTexturePath);
        Assert.Equal(@"textures\actors\character\male\malehead_s.dds", headMaterial.SpecularTexturePath);
    }

    /// <summary>The actual selected shield reaches the original left-hand default through its authored EQUP parent.</summary>
    [Fact]
    public async Task SelectedLydiaShieldRetainsOriginalEquipmentSlotAncestry()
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
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, scan.MainRecords, scan.BigEndianRecords > 0, scan.Game,
            cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(0xA2C8E, "Skyrim.esm"));
        Assert.Equal(0xFF7E9u, appearance.DefaultOutfitFormId);
        Assert.NotNull(appearance.EquippedItems);
        Assert.Equal(new uint[] { 0x13951, 0x13952, 0x13953, 0x13955 },
            appearance.EquippedItems.Select(item => item.SkyrimArmature!.ArmorFormId));
        var shield = Assert.Single(appearance.EquippedItems,
            item => item.SkyrimArmature?.ArmorFormId == 0x13955);
        Assert.Equal(0x22964u, shield.SkyrimArmature!.AddonFormId);
        var slot = Assert.IsType<OriginalSkyrimEquipmentSlotResolution>(shield.SkyrimArmature.EquipmentSlot);
        Assert.True(slot.IncludesLeftHand);
        Assert.Equal(0x141E8u, slot.EquipSlotFormId);
        Assert.Equal(0x13F43u, slot.LeftHandSlotFormId);
        Assert.Null(slot.Reason);
        Assert.Equal(4, slot.Sources.Length);
        Assert.Contains(slot.Sources, owner => owner.Signature == "ARMO" &&
            owner.FileLocalFormId == 0x13955 && owner.RecordOffset == 0x420DF1);
        Assert.Contains(slot.Sources, owner => owner.Signature == "EQUP" &&
            owner.FileLocalFormId == 0x141E8 && owner.RecordOffset == 0xEAA1DD3);
        Assert.Contains(slot.Sources, owner => owner.Signature == "EQUP" &&
            owner.FileLocalFormId == 0x13F43 && owner.RecordOffset == 0xEAA1E8D);
        Assert.Contains(slot.Sources, owner => owner.Signature == "DOBJ" &&
            owner.FileLocalFormId == 0x31 && owner.RecordOffset == 0xEA09C5C);
        Assert.All(slot.Sources, owner => Assert.Equal(Path.GetFullPath(master!), owner.FilePath));
        Assert.All(appearance.EquippedItems.Where(item => item.SkyrimArmature!.ArmorFormId != 0x13955), item =>
        {
            var absent = Assert.IsType<OriginalSkyrimEquipmentSlotResolution>(item.SkyrimArmature!.EquipmentSlot);
            Assert.False(absent.IncludesLeftHand);
            Assert.Null(absent.EquipSlotFormId);
            Assert.Null(absent.LeftHandSlotFormId);
            Assert.Null(absent.Reason);
            Assert.Single(absent.Sources);
        });
    }

    [Fact]
    public async Task SelectedLydiaRetainsOriginalSourcesAndPreparesTheCompleteNativeViewerActor()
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
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        Assert.Equal(BethesdaGame.Skyrim, scan.Game);
        const uint lydia = 0x000A2C8E;
        // Pin the selected physical record independently before checking its authored schema projection.
        var original = Assert.Single(scan.MainRecords, record => record.FormId == lydia && record.RecordType == "NPC_");
        Assert.Equal(10526042L, original.Offset);
        Assert.Equal(24, original.HeaderSize);
        Assert.Equal(606u, original.DataSize);
        Assert.True(original.IsCompressed);
        Assert.False(original.IsBigEndian);
        var inspector = new ActorInspector(loaded.Records);
        var authored = inspector.Inspect(lydia, false, cancellationToken: token);
        Assert.NotNull(authored);
        Assert.Equal("158", Assert.Single(authored.Statistics, statistic => statistic.Key == "SkyrimHealth").Value);
        Assert.Equal("50", Assert.Single(authored.Statistics, statistic => statistic.Key == "SkyrimMagicka").Value);
        Assert.Equal("67", Assert.Single(authored.Statistics, statistic => statistic.Key == "SkyrimStamina").Value);
        string[] expectedSkills = ["31", "29", "22", "27", "20", "26", "20", "15", "15", "15", "15", "20", "15", "15", "15", "15", "15", "15"];
        Assert.Equal(expectedSkills, authored.Statistics.Where(statistic => statistic.Key.StartsWith("SkyrimSkill_", StringComparison.Ordinal))
            .Select(statistic => statistic.Value));
        var offsets = authored.Statistics.Where(statistic => statistic.Key.StartsWith("SkyrimSkillOffset_", StringComparison.Ordinal)).ToArray();
        Assert.Equal(18, offsets.Length);
        Assert.All(offsets, statistic => Assert.Equal("0", statistic.Value));
        Assert.Empty(authored.EffectiveStatistics);
        Assert.Null(authored.Generation);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, scan.MainRecords, scan.BigEndianRecords > 0, scan.Game,
            cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(lydia, "Skyrim.esm"));
        Assert.Equal("HousecarlWhiterun", appearance.EditorId);
        Assert.True(appearance.IsFemale);
        Assert.Equal(100f, appearance.Weight);
        Assert.Equal(0x00000D64u, appearance.SkinFormId);
        Assert.Equal(0x000FF7E9u, appearance.DefaultOutfitFormId);
        Assert.Equal(@"meshes\actors\Character\Character Assets Female\skeleton_female.nif", appearance.SkeletonNifPath);
        Assert.Equal(0x00051623u, appearance.BaseHeadPartFormId);
        Assert.Equal(@"meshes\Actors\Character\Character Assets\FemaleHead.nif", appearance.BaseHeadNifPath);
        Assert.Equal(@"meshes\Actors\Character\Character Assets\FemaleHead.tri", appearance.BaseHeadTriPath);
        Assert.Equal(@"meshes\actors\character\facegendata\facegeom\Skyrim.esm\000A2C8E.nif", appearance.FaceGenNifPath);
        RaceHeadPartReference[] expectedDefaults =
        [new(0, 0x51176), new(1, 0x51623), new(2, 0x5150F), new(3, 0x51548), new(4, 0xE4D7C)];
        Assert.Equal(expectedDefaults, appearance.DefaultHeadParts);
        var face = Assert.Single(appearance.HeadParts, part => part.FormId == 0x51623);
        Assert.Equal("Skyrim.esm", face.Owner.Plugin);
        Assert.Equal(0x51623u, face.Owner.FileLocalFormId);
        Assert.Equal(Path.GetFullPath(master!), face.Owner.FilePath);
        Assert.Equal("MappedRecord", face.Owner.Status);
        Assert.Equal(SkyrimHeadPartType.Face, face.Definition.PartType);
        Assert.Contains(appearance.AssetUses.Nodes, node => node.Component == "skeleton" &&
            node.Owner is { Signature: "RACE", FileLocalFormId: 0x13746 } && node.Relation == "record-field");
        AssertSkin(appearance, 0xD67, @"meshes\Actors\Character\Character Assets\FemaleBody_1.nif");
        AssertSkin(appearance, 0xD6C, @"meshes\Actors\Character\Character Assets\FemaleHands_1.nif");
        AssertSkin(appearance, 0xD6E, @"meshes\Actors\Character\Character Assets\FemaleFeet_1.nif");
        Assert.NotNull(appearance.EquippedItems);
        Assert.Collection(appearance.EquippedItems,
            boots => AssertOutfit(boots, 0x13951, 0x179AD, 0x80, @"meshes\Armor\Steel\F\Boots_1.nif"),
            torso => AssertOutfit(torso, 0x13952, 0x179AE, 0x04, @"meshes\Armor\Steel\F\CuirassLight_1.nif"),
            hands => AssertOutfit(hands, 0x13953, 0x179AF, 0x08, @"meshes\Armor\Steel\F\Gauntlets_1.nif"),
            shield => AssertOutfit(shield, 0x13955, 0x22964, 0x200, @"meshes\Armor\Steel\Shield.nif", "MaleModelPath"));
        Assert.Equal(new Vector3(0.8078432083129883f, 0.803921639919281f, 0.8000000715255737f), appearance.BodyTint);
        Assert.Empty(appearance.SourcePreparationIssues);
        Assert.DoesNotContain(appearance.SourcePreparationIssues, issue => issue.Contains("overlapping armor", StringComparison.Ordinal));
        Assert.DoesNotContain(appearance.SourcePreparationIssues, issue => issue.Contains("unambiguous Face", StringComparison.Ordinal));
        var weaponRecord = Assert.Single(scan.MainRecords, record => record.FormId == 0x13989 && record.RecordType == "WEAP");
        Assert.Equal(0x941CA7L, weaponRecord.Offset);
        Assert.Equal(502u, weaponRecord.DataSize);
        var weaponIndex = NpcAppearanceIndexBuilder.Build(new MmfMemoryAccessor(loaded.Accessor),
            loaded.RawResult.FileSize, [weaponRecord], false, BethesdaGame.Skyrim, cancellationToken: token);
        var weaponData = Assert.IsType<OriginalSkyrimWeaponScanData>(weaponIndex.Weapons[0x13989].SkyrimWeapon);
        Assert.Equal(OriginalSkyrimWeaponType.OneHandSword, weaponData.AnimationType);
        Assert.Equal((ushort)8, weaponData.Damage);
        Assert.Equal(1f, weaponData.Speed);
        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        var generated = Assert.IsType<ActorInventoryGeneration>(
            inspector.Inspect(lydia, false, playerLevel: 20, seed: 1, cancellationToken: token)!.Generation);
        Assert.True(generated.Complete);
        Assert.NotNull(generated.DefaultOutfitItems);
        Assert.Equal(new uint[] { 0x13951, 0x13952, 0x13953, 0x13955 },
            generated.DefaultOutfitItems.Select(item => item.ItemFormId));
        Assert.All(generated.DefaultOutfitItems, item => Assert.Equal(1, item.Count));
        var armed = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(lydia, "Skyrim.esm", 20, generated));
        Assert.Empty(armed.SourcePreparationIssues);
        Assert.NotNull(armed.EquippedItems);
        Assert.Equal(appearance.EquippedItems.Select(item => item.MeshPath),
            armed.EquippedItems.Select(item => item.MeshPath));
        Assert.NotNull(armed.WeaponVisual);
        Assert.Equal(0x13989u, armed.WeaponVisual.WeaponFormId);
        Assert.Equal(OriginalSkyrimWeaponType.OneHandSword, armed.WeaponVisual.SkyrimWeaponType);
        Assert.Null(armed.WeaponVisual.HolsterProfileKey);
        var viewer = service.BuildViewerScene(lydia, headOnly: false, noEquip: false, noWeapon: true,
            cancellationToken: token);
        Assert.NotNull(viewer);
        Assert.Contains(viewer.MeshParts, part => string.Equals(part.Submesh.SourceNifPath, appearance.FaceGenNifPath,
            StringComparison.OrdinalIgnoreCase));
        Assert.Contains(viewer.MeshParts, part => part.Submesh.SourceNifPath?.EndsWith(@"F\CuirassLight_1.nif",
            StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(viewer.MeshParts, part => part.Submesh.SourceNifPath?.EndsWith(@"F\Boots_1.nif",
            StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(viewer.MeshParts, part => part.Submesh.SourceNifPath?.EndsWith(@"F\Gauntlets_1.nif",
            StringComparison.OrdinalIgnoreCase) == true);
        var shieldParts = viewer.MeshParts.Where(part => part.Submesh.SourceNifPath?.EndsWith(
            @"Steel\Shield.nif", StringComparison.OrdinalIgnoreCase) == true).ToArray();
        Assert.NotEmpty(shieldParts);
        Assert.All(shieldParts, rigidShield =>
        {
            Assert.Null(rigidShield.Skin);
            Assert.NotNull(rigidShield.NodeIndex);
            var attachment = viewer.Nodes[rigidShield.NodeIndex.Value];
            Assert.NotNull(attachment.ParentIndex);
            Assert.Equal("SHIELD", viewer.Nodes[attachment.ParentIndex.Value].LookupName);
        });
        var armedViewer = service.BuildViewerScene(lydia, headOnly: false, noEquip: false, noWeapon: false,
            previewPlayerLevel: 20, generation: generated, cancellationToken: token);
        Assert.NotNull(armedViewer);
        Assert.Contains(armedViewer.MeshParts, part => string.Equals(part.Submesh.SourceNifPath, appearance.FaceGenNifPath,
            StringComparison.OrdinalIgnoreCase));
        Assert.All(appearance.EquippedItems, item => Assert.Contains(armedViewer.MeshParts,
            part => string.Equals(part.Submesh.SourceNifPath, item.MeshPath, StringComparison.OrdinalIgnoreCase)));
        var armedShieldParts = armedViewer.MeshParts.Where(part => part.Submesh.SourceNifPath?.EndsWith(
            @"Steel\Shield.nif", StringComparison.OrdinalIgnoreCase) == true).ToArray();
        Assert.NotEmpty(armedShieldParts);
        Assert.All(armedShieldParts, rigidShield =>
        {
            Assert.Null(rigidShield.Skin);
            var attachment = armedViewer.Nodes[rigidShield.NodeIndex!.Value];
            Assert.Equal("SHIELD", armedViewer.Nodes[attachment.ParentIndex!.Value].LookupName);
        });
        var weaponParts = armedViewer.MeshParts.Where(part => part.Submesh.SourceNifPath?.EndsWith(
            @"Steel\SteelSword.nif", StringComparison.OrdinalIgnoreCase) == true).ToArray();
        Assert.Equal(2, weaponParts.Length);
        var scabbard = Assert.Single(weaponParts, part => part.Submesh.SourceBlockIndex == 17);
        var blade = Assert.Single(weaponParts, part => part.Submesh.SourceBlockIndex == 21);
        var scabbardNode = armedViewer.Nodes[scabbard.NodeIndex!.Value];
        var bladeNode = armedViewer.Nodes[blade.NodeIndex!.Value];
        Assert.Equal("WeaponSword", armedViewer.Nodes[scabbardNode.ParentIndex!.Value].LookupName);
        var weaponRoot = armedViewer.Nodes[bladeNode.ParentIndex!.Value];
        Assert.Equal(0, weaponRoot.SourceBlockIndex);
        Assert.Equal(scabbardNode.ParentIndex, weaponRoot.ParentIndex);
        Assert.InRange(Vector3.Distance(new Vector3(15.292816f, 18.75768f, 0.028868437f),
            scabbardNode.LocalTransform.Translation), 0, 0.000001f);
        Assert.All(weaponParts, part => Assert.Null(part.Skin));
        Assert.Contains(viewer.MeshParts, part => part.Submesh.OriginalSkyrimSkin is { ModelSpaceNormals: true } skin &&
            skin.TintColor == new Vector3(0.8078432083129883f, 0.803921639919281f, 0.8000000715255737f) &&
            skin.SpecularTexturePath?.EndsWith("_S.dds", StringComparison.OrdinalIgnoreCase) == true);
        Assert.All(viewer.MeshParts, part => Assert.NotEmpty(part.Submesh.Triangles));
        Assert.All(armedViewer.MeshParts, part => Assert.NotEmpty(part.Submesh.Triangles));
    }

    /// <summary>Aela's actual selected dagger retains its authored attachment and complete neutral pose instead of becoming a sword or empty hand.</summary>
    [Fact]
    public async Task SelectedAelaDaggerRetainsOriginalSelectionAttachmentAndNeutralPose()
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
        Assert.SkipWhen(!archives.HasMeshes, RealAssetPaths.SkipMessage("Installed original Skyrim meshes archive"));
        var loaded = await RealAssetEsmCache.LoadAsync(master!, token);
        Assert.NotNull(loaded.Accessor);
        var scan = Assert.IsType<EsmRecordScanResult>(loaded.RawResult.EsmRecords);
        const uint aela = 0x1A696;
        var actorRecord = Assert.Single(scan.MainRecords, record => record.FormId == aela && record.RecordType == "NPC_");
        Assert.Equal(11697253L, actorRecord.Offset);
        Assert.Equal(704u, actorRecord.DataSize);
        var resolver = NpcAppearanceResolver.Build(new MmfMemoryAccessor(loaded.Accessor), loaded.RawResult.FileSize,
            scan.MainRecords, scan.BigEndianRecords > 0, scan.Game, cancellationToken: token);
        resolver.DescribeSingleSource(master!);
        var appearance = Assert.IsType<NpcAppearance>(resolver.ResolveHeadOnly(aela, "Skyrim.esm"));
        Assert.Equal("AelaTheHuntress", appearance.EditorId);
        Assert.Equal(20f, appearance.Weight);
        Assert.Equal(0xEA537u, appearance.DefaultOutfitFormId);
        Assert.Empty(appearance.SourcePreparationIssues);
        var selected = Assert.IsType<WeaponVisual>(appearance.WeaponVisual);
        Assert.Equal(0x9F25Du, selected.WeaponFormId);
        Assert.Equal("SkyforgeSteelDagger", selected.EditorId);
        Assert.Equal(OriginalSkyrimWeaponType.OneHandDagger, selected.SkyrimWeaponType);
        Assert.Equal(WeaponVisualSourceKind.EsmBestWeapon, selected.SourceKind);
        Assert.Equal(WeaponAttachmentMode.HolsterPose, selected.AttachmentMode);
        Assert.Equal(@"meshes\Weapons\Steel\SteelDagger.nif", selected.MeshPath, ignoreCase: true);
        Assert.Null(selected.AmmoFormId);
        Assert.Null(selected.HolsterProfileKey);

        using var service = NpcBrowserService.TryCreateFromResolver(resolver, master!, archives,
            cancellationToken: token, selectedSources: NpcOriginalSkyrimSources.FromParsedSource(loaded, token));
        Assert.NotNull(service);
        var viewer = service.BuildViewerScene(aela, headOnly: false, noEquip: false, noWeapon: false, cancellationToken: token);
        Assert.NotNull(viewer);
        Assert.Contains(viewer.MeshParts, part => string.Equals(part.Submesh.SourceNifPath, appearance.FaceGenNifPath,
            StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(appearance.EquippedItems);
        Assert.NotEmpty(appearance.EquippedItems);
        Assert.All(appearance.EquippedItems, item => Assert.Contains(viewer.MeshParts,
            part => string.Equals(part.Submesh.SourceNifPath, item.MeshPath, StringComparison.OrdinalIgnoreCase)));
        var weaponParts = viewer.MeshParts.Where(part => string.Equals(part.Submesh.SourceNifPath,
            selected.MeshPath, StringComparison.OrdinalIgnoreCase)).ToArray();
        Assert.Equal(2, weaponParts.Length); // Hidden EdgeBlood/EdgeBlood01 must not become visible geometry.
        var scabbard = Assert.Single(weaponParts, part => part.Submesh.SourceBlockIndex == 23);
        var blade = Assert.Single(weaponParts, part => part.Submesh.SourceBlockIndex == 27);
        var scabbardNode = viewer.Nodes[scabbard.NodeIndex!.Value];
        var bladeNode = viewer.Nodes[blade.NodeIndex!.Value];
        var weaponRoot = viewer.Nodes[bladeNode.ParentIndex!.Value];
        Assert.Equal("WeaponDagger", viewer.Nodes[scabbardNode.ParentIndex!.Value].LookupName);
        Assert.Equal(0, weaponRoot.SourceBlockIndex);
        Assert.Equal(scabbardNode.ParentIndex, weaponRoot.ParentIndex);
        Assert.Equal(new Vector3(9.7983f, 39.93327f, .050320625f), scabbardNode.LocalTransform.Translation);
        Assert.Equal(new Vector3(.000010025261872215196f, 13.602316856384277f, .031090974807739258f),
            bladeNode.LocalTransform.Translation);
        Assert.All(weaponParts, part => Assert.Null(part.Skin));
        Assert.Contains(viewer.AssetReadReceipts, receipt =>
            string.Equals(receipt.RequestedPath, selected.MeshPath, StringComparison.OrdinalIgnoreCase) &&
            receipt.Status == AssetSelectionStatus.Selected &&
            receipt.PayloadSha256 == "8abe315429bf42a2cd0038f124db9a404ed37881b66f76c0c0b433b2fcdc3b26");
        var initial = Assert.IsType<BethesdaViewerHavokAnimation>(viewer.InitialHavokPose);
        Assert.True(initial.IsInitialPose);
        Assert.True(string.IsNullOrEmpty(initial.NeutralPosePlaybackUnavailableReason));
        Assert.Equal(float.PositiveInfinity, initial.NeutralPosePlaybackEndExclusive);
        Assert.Equal(9.133333206176758f, initial.NeutralPosePlaybackDuration);
        Assert.Contains(initial.NeutralPoseSelectionTrace,
            value => value.EndsWith(":2:4400:hkbManualSelectorGenerator", StringComparison.Ordinal));
    }

    private static void AssertSkin(NpcAppearance appearance, uint addon, string path)
    {
        var part = Assert.Single(appearance.SkinParts,
            item => item.AssetOwners.Any(owner => owner.AddonFormId == addon));
        Assert.Equal(path, part.MeshPath);
        var owner = Assert.Single(part.AssetOwners);
        Assert.Equal(0xD64u, owner.ArmorFormId);
        Assert.Equal("FemaleModelPath", owner.Field);
    }

    private static void AssertOutfit(EquippedItem part, uint armor, uint addon, uint slots, string path, string field = "FemaleModelPath")
    {
        Assert.Equal(path, part.MeshPath);
        Assert.Equal(slots, part.BipedFlags);
        var owner = Assert.Single(part.AssetOwners);
        Assert.Equal(armor, owner.ArmorFormId);
        Assert.Equal(addon, owner.AddonFormId);
        Assert.Equal(field, owner.Field);
    }
}
