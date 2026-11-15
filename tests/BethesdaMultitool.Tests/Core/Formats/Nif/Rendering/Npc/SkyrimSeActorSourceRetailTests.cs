using System.Numerics;
using System.Security.Cryptography;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Actors;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Materials;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>Checks the independently inspected original SSE Lydia selection through complete authored-pose viewer preparation.</summary>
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
}
