using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Enums;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance.Scanning;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

[Collection(SequentialIntegrationGroup.Name)]
public sealed class NpcCompositionCoreTests(SampleFileFixture samples)
{
    /// <summary>Ammunition preparation issues block the full equipped view, while head-only and no-weapon views retain normal behavior.</summary>
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, false)]
    public void SkyrimAmmunitionIssuesRespectCompositionScope(bool headOnly, bool includeWeapon, bool mustRefuse)
    {
        using var meshes = MeshArchiveSet.Open(new AssetSourcePlan([]));
        using var textures = new NifTextureResolver(_ => throw new InvalidOperationException("This scope test must not read textures."));
        var caches = new NpcCompositionCaches();
        NpcCompositionPlan Plan(bool hasIssue) => new()
        {
            Appearance = new NpcAppearance
            {
                Game = BethesdaGame.Skyrim, NpcFormId = 1,
                AmmunitionIssues = hasIssue ? ["Selected ammunition is unavailable."] : []
            },
            Options = new NpcCompositionOptions { HeadOnly = headOnly, IncludeWeapon = includeWeapon },
            Head = new NpcHeadCompositionPlan()
        };
        Assert.Null(NpcCompositionExportAdapter.BuildNpc(Plan(false), meshes, textures, caches));
        if (mustRefuse)
        {
            var exception = Assert.Throws<NotSupportedException>(() =>
                NpcCompositionExportAdapter.BuildNpc(Plan(true), meshes, textures, caches));
            Assert.Equal("Selected ammunition is unavailable.", exception.Message);
        }
        else
        {
            Assert.Null(NpcCompositionExportAdapter.BuildNpc(Plan(true), meshes, textures, caches));
        }
    }

    [Fact]
    public void CompositionOptions_RenderAndExportMappingsStayAligned()
    {
        var renderSettings = new NpcRenderSettings
        {
            MeshesBsaPath = "unused",
            EsmPath = "unused",
            OutputDir = Path.GetTempPath(),
            HeadOnly = false,
            NoEquip = false,
            NoWeapon = false,
            BindPose = true,
            NoEgm = false,
            NoEgt = false,
            AnimOverride = "specialidle.kf"
        };
        var exportSettings = new NpcExportSettings
        {
            MeshesBsaPath = "unused",
            EsmPath = "unused",
            OutputDir = Path.GetTempPath(),
            HeadOnly = false,
            NoEquip = false,
            IncludeWeapon = true,
            BindPose = true,
            NoEgm = false,
            NoEgt = false,
            AnimOverride = "specialidle.kf"
        };

        Assert.Equal(
            NpcCompositionOptions.From(renderSettings),
            NpcCompositionOptions.From(exportSettings));
        Assert.Equal(
            CreatureCompositionOptions.From(renderSettings),
            CreatureCompositionOptions.From(exportSettings));
    }

    [Fact]
    public void Tes4TailBodyPart_UsesAuthoredTextureAndHonorsTailCoverageSlot()
    {
        var appearance = new NpcAppearance
        {
            NpcFormId = 0x224EC,
            TailNifPath = @"meshes\characters\argonian\tail.nif",
            TailTexturePath = @"textures\characters\argonian\female\tail.dds"
        };

        var visible = NpcCompositionPlanner.BuildBodyParts(
            appearance,
            new NpcCompositionOptions(),
            0,
            null,
            null);
        var tail = Assert.Single(visible);
        Assert.Equal(appearance.TailNifPath, tail.MeshPath);
        Assert.Equal(appearance.TailTexturePath, tail.TextureOverride);

        var upperBodyCovered = NpcCompositionPlanner.BuildBodyParts(
            appearance,
            new NpcCompositionOptions(),
            0x04,
            null,
            null);
        Assert.Single(upperBodyCovered);

        var tailCovered = NpcCompositionPlanner.BuildBodyParts(
            appearance,
            new NpcCompositionOptions(),
            NpcCompositionPlanner.Tes4TailSlot,
            null,
            null);
        Assert.Empty(tailCovered);

        var headOnly = NpcCompositionPlanner.BuildBodyParts(
            appearance,
            new NpcCompositionOptions { HeadOnly = true },
            0,
            null,
            null);
        Assert.Empty(headOnly);
    }

    [Fact]
    public void Tes4LowerBodyPart_IsSuppressedWhenClothingOwnsTheLowerBodySlot()
    {
        var appearance = new NpcAppearance
        {
            NpcFormId = 0x000222A8,
            LowerBodyNifPath = @"meshes\characters\_male\lowerbody.nif",
            LowerBodyTexturePath = @"textures\characters\imperial\male\lowerbody.dds"
        };

        var parts = NpcCompositionPlanner.BuildBodyParts(
            appearance,
            new NpcCompositionOptions(),
            0x08,
            null,
            null);

        Assert.Empty(parts);
    }

    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void CreatePlan_FullBodyNpc_UsesHatHairFilter_AndSuppressesOverlappingBodyEquipment()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final ESM not available");

        using var assets = CreatePcAssets();
        var pluginName = Path.GetFileName(samples.PcFinalEsm!);
        var veronica = ResolveNpcAppearance(assets.AppearanceResolver, pluginName, "Veronica", "Veronica");
        Assert.NotNull(veronica);

        var appearance = WithOverrides(
            veronica,
            [
                new EquippedItem
                {
                    BipedFlags = NpcTextureHelpers.HatEquipmentFlags,
                    AttachmentMode = EquipmentAttachmentMode.None,
                    MeshPath = @"meshes\armor\testhat.nif"
                },
                new EquippedItem
                {
                    BipedFlags = 0x04,
                    AttachmentMode = EquipmentAttachmentMode.None,
                    MeshPath = @"meshes\armor\testtorso.nif"
                }
            ],
            new WeaponVisual
            {
                IsVisible = true,
                WeaponType = WeaponType.HandToHandMelee,
                AttachmentMode = WeaponAttachmentMode.EquippedHandMounted,
                MeshPath = @"meshes\weapons\testweapon.nif",
                AddonMeshes =
                [
                    new WeaponAddonVisual
                    {
                        BipedFlags = 0x04,
                        MeshPath = @"meshes\weapons\testaddon.nif"
                    }
                ]
            });

        var plan = NpcCompositionPlanner.CreatePlan(
            appearance,
            assets.MeshArchives,
            assets.TextureResolver,
            new NpcCompositionCaches(),
            NpcCompositionOptions.From(CreateRenderSettings(false)));

        Assert.Equal("Hat", plan.Head.HairFilter);
        Assert.Single(plan.Head.HeadEquipment);
        Assert.Empty(plan.BodyEquipment);
        Assert.NotNull(plan.Weapon);
        Assert.Single(plan.Weapon!.AddonMeshes);
        Assert.True((plan.CoveredSlots & 0x04) != 0);
        Assert.DoesNotContain(plan.BodyParts, part => string.Equals(
            part.MeshPath,
            appearance.UpperBodyNifPath,
            StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    [Trait("Category", BucketBTestGuard.Category)]
    public void VeronicaHeadPlan_DrivesCpuGpuAndGlbAdaptersFromSamePlan()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final ESM not available");

        using var assets = CreatePcAssets();
        var pluginName = Path.GetFileName(samples.PcFinalEsm!);
        var veronica = ResolveNpcAppearance(assets.AppearanceResolver, pluginName, "Veronica", "Veronica");
        Assert.NotNull(veronica);

        var compositionCaches = new NpcCompositionCaches();
        var renderModelCache = new NpcRenderModelCache();
        var plan = NpcCompositionPlanner.CreatePlan(
            veronica,
            assets.MeshArchives,
            assets.TextureResolver,
            compositionCaches,
            NpcCompositionOptions.From(CreateRenderSettings(true)));

        var model = NpcCompositionRenderAdapter.BuildNpc(
            plan,
            assets.MeshArchives,
            assets.TextureResolver,
            compositionCaches,
            renderModelCache);
        var scene = NpcCompositionExportAdapter.BuildNpc(
            plan,
            assets.MeshArchives,
            assets.TextureResolver,
            compositionCaches);

        Assert.NotNull(plan.Head.BaseHeadNifPath);
        Assert.NotNull(model);
        Assert.True(model.HasGeometry);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.MeshParts);
        Assert.Contains(model.Submeshes, submesh => submesh.DiffuseTexturePath != null);

        var cpuSprite = NifSpriteRenderer.Render(
            model,
            assets.TextureResolver,
            1.0f,
            32,
            64,
            90f,
            0f,
            48);
        AssertSpriteHasVisiblePixels(cpuSprite);

        using var gpu = GpuDevice12.Create();
        Assert.SkipWhen(gpu is null, "GPU backend not available");
        using var renderer = new GpuSpriteRenderer12(gpu);
        var gpuSprite = renderer.Render(
            model,
            assets.TextureResolver,
            1.0f,
            32,
            64,
            90f,
            0f,
            48);
        AssertSpriteHasVisiblePixels(gpuSprite);

        if (plan.Head.EffectiveHeadTexturePath != null)
        {
            Assert.Contains(model.Submeshes, submesh =>
                string.Equals(
                    submesh.DiffuseTexturePath,
                    plan.Head.EffectiveHeadTexturePath,
                    StringComparison.OrdinalIgnoreCase));
            Assert.Contains(scene.MeshParts, part =>
                string.Equals(
                    part.Submesh.DiffuseTexturePath,
                    plan.Head.EffectiveHeadTexturePath,
                    StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    [Trait("Category", BucketBTestGuard.Category)]
    public void CreaturePlan_DrivesRenderAndExportAdaptersWithSharedAttachmentPolicy()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final ESM not available");

        using var assets = CreatePcAssets();
        var creature = ResolveFirstRenderableCreature(assets.AppearanceResolver);
        Assert.NotNull(creature);

        var plan = CreatureCompositionPlanner.CreatePlan(
            creature,
            assets.MeshArchives,
            assets.AppearanceResolver,
            CreatureCompositionOptions.From(CreateRenderSettings(false)));

        Assert.NotNull(plan);
        Assert.NotEmpty(plan.BodyModelPaths);

        var model = NpcCompositionRenderAdapter.BuildCreature(plan, assets.MeshArchives, assets.TextureResolver);
        var scene = NpcCompositionExportAdapter.BuildCreature(plan, assets.MeshArchives);

        Assert.NotNull(model);
        Assert.True(model.HasGeometry);
        Assert.NotNull(scene);
        Assert.NotEmpty(scene.MeshParts);

        if (plan.BoneTransforms != null &&
            plan.BoneTransforms.TryGetValue("Bip01 Head", out var headBone))
        {
            Assert.True(plan.HeadAttachmentTransform.HasValue);
            Assert.Equal(headBone.Translation, plan.HeadAttachmentTransform.Value.Translation);
        }
    }

    private PcAssets CreatePcAssets()
    {
        var meshesBsa = SampleFileFixture.FindSamplePath(
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Meshes.bsa");
        var texturesBsa = SampleFileFixture.FindSamplePath(
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Textures.bsa");
        var textures2Bsa = SampleFileFixture.FindSamplePath(
            @"Sample\Builds\Fallout - New Vegas (2022-5-24, Steam - Final)\Data\Fallout - Textures2.bsa");

        Assert.SkipWhen(meshesBsa is null, "PC final meshes BSA not available");
        Assert.SkipWhen(texturesBsa is null, "PC final textures BSA not available");
        Assert.SkipWhen(textures2Bsa is null, "PC final textures2 BSA not available");

        var esm = EsmFileLoader.Load(samples.PcFinalEsm!, false);
        Assert.NotNull(esm);

        return new PcAssets(
            MeshArchiveSet.Open(meshesBsa, null),
            new NifTextureResolver(texturesBsa, textures2Bsa),
            NpcAppearanceResolver.Build(esm.Data, esm.IsBigEndian));
    }

    private static NpcAppearance? ResolveNpcAppearance(
        NpcAppearanceResolver resolver,
        string pluginName,
        string fullName,
        string editorIdFragment)
    {
        var match = resolver.GetAllNpcs().FirstOrDefault(entry =>
            string.Equals(entry.Value.FullName, fullName, StringComparison.OrdinalIgnoreCase) ||
            (entry.Value.EditorId?.Contains(editorIdFragment, StringComparison.OrdinalIgnoreCase) ?? false));

        return match.Value == null ? null : resolver.ResolveHeadOnly(match.Key, pluginName);
    }

    private static CreatureScanEntry? ResolveFirstRenderableCreature(NpcAppearanceResolver resolver)
    {
        return resolver.GetAllCreatures()
            .Select(entry => entry.Value)
            .FirstOrDefault(creature =>
                creature.SkeletonPath != null &&
                creature.BodyModelPaths is { Length: > 0 });
    }

    private NpcRenderSettings CreateRenderSettings(bool headOnly)
    {
        return new NpcRenderSettings
        {
            MeshesBsaPath = "unused",
            EsmPath = samples.PcFinalEsm ?? "unused",
            OutputDir = Path.GetTempPath(),
            HeadOnly = headOnly,
            ForceCpu = true,
            NoEgt = false,
            NoEgm = false
        };
    }

    private static NpcAppearance WithOverrides(
        NpcAppearance source,
        List<EquippedItem>? equippedItems = null,
        WeaponVisual? weaponVisual = null)
    {
        return new NpcAppearance
        {
            Game = source.Game,
            NpcFormId = source.NpcFormId,
            EditorId = source.EditorId,
            FullName = source.FullName,
            IsFemale = source.IsFemale,
            RenderVariantLabel = source.RenderVariantLabel,
            BaseHeadNifPath = source.BaseHeadNifPath,
            BaseHeadTriPath = source.BaseHeadTriPath,
            HeadDiffuseOverride = source.HeadDiffuseOverride,
            FaceGenNifPath = source.FaceGenNifPath,
            AuthoredFaceGenMap0Path = source.AuthoredFaceGenMap0Path,
            FaceGenSymmetricCoeffs = source.FaceGenSymmetricCoeffs,
            FaceGenAsymmetricCoeffs = source.FaceGenAsymmetricCoeffs,
            FaceGenTextureCoeffs = source.FaceGenTextureCoeffs,
            NpcFaceGenTextureCoeffs = source.NpcFaceGenTextureCoeffs,
            RaceFaceGenTextureCoeffs = source.RaceFaceGenTextureCoeffs,
            HairNifPath = source.HairNifPath,
            HairTexturePath = source.HairTexturePath,
            LeftEyeNifPath = source.LeftEyeNifPath,
            RightEyeNifPath = source.RightEyeNifPath,
            EyeTexturePath = source.EyeTexturePath,
            MouthNifPath = source.MouthNifPath,
            LowerTeethNifPath = source.LowerTeethNifPath,
            UpperTeethNifPath = source.UpperTeethNifPath,
            TongueNifPath = source.TongueNifPath,
            HeadPartNifPaths = source.HeadPartNifPaths,
            HairColor = source.HairColor,
            HairLength = source.HairLength,
            EquippedItems = equippedItems ?? source.EquippedItems,
            WeaponVisual = weaponVisual ?? source.WeaponVisual,
            UpperBodyNifPath = source.UpperBodyNifPath,
            TailNifPath = source.TailNifPath,
            LeftHandNifPath = source.LeftHandNifPath,
            RightHandNifPath = source.RightHandNifPath,
            BodyTexturePath = source.BodyTexturePath,
            HandTexturePath = source.HandTexturePath,
            TailTexturePath = source.TailTexturePath,
            SkeletonNifPath = source.SkeletonNifPath,
            BodyEgtPath = source.BodyEgtPath,
            LeftHandEgtPath = source.LeftHandEgtPath,
            RightHandEgtPath = source.RightHandEgtPath
        };
    }

    private static void AssertSpriteHasVisiblePixels(SpriteResult? sprite)
    {
        Assert.NotNull(sprite);
        Assert.Equal(sprite.Width * sprite.Height * 4, sprite.Pixels.Length);
        Assert.Contains(
            Enumerable.Range(0, sprite.Pixels.Length / 4)
                .Select(index => sprite.Pixels[index * 4 + 3]),
            alpha => alpha > 0);
    }

    private sealed record PcAssets(
        MeshArchiveSet MeshArchives,
        NifTextureResolver TextureResolver,
        NpcAppearanceResolver AppearanceResolver) : IDisposable
    {
        public void Dispose()
        {
            MeshArchives.Dispose();
            TextureResolver.Dispose();
        }
    }
}
