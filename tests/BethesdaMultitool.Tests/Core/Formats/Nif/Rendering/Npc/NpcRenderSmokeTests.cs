using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Analysis.FileAnalysis;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Gpu.D3D12;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Rasterization;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

[Collection(SequentialIntegrationGroup.Name)]
[Trait("Category", BucketBTestGuard.Category)]
public sealed class NpcRenderSmokeTests(SampleFileFixture samples)
{
    private const uint RedLucyFormId = 0x001347D9;
    private const string LucyOutfitDiffusePath = @"textures\armor\lucassimms\OutfitF.dds";
    private const string LucyOutfitNormalPath = @"textures\armor\lucassimms\OutfitF_n.dds";

    [Fact]
    [Trait("Category", GpuTestGuard.Category)]
    public void BuildAndRenderVeronicaHead_CpuAndGpuReturnNonEmptySprites()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        GpuTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final ESM not available");

        using var assets = CreatePcAssets();
        var pluginName = Path.GetFileName(samples.PcFinalEsm!);
        var veronica = ResolveNpcAppearance(
            assets.AppearanceResolver,
            pluginName,
            "Veronica",
            "Veronica");

        Assert.NotNull(veronica);

        var headMeshCache = NpcRenderModelCache.CreateHeadMeshCache();
        var egmCache =
            new Dictionary<string, EgmRenderSource>(StringComparer.OrdinalIgnoreCase);
        var egtCache =
            new Dictionary<string, EgtRenderSource>(StringComparer.OrdinalIgnoreCase);

        var model = NpcHeadBuilder.Build(
            veronica,
            assets.MeshArchives,
            assets.TextureResolver,
            headMeshCache,
            egmCache,
            egtCache,
            CreateSettings(true));

        Assert.NotNull(model);
        Assert.True(model.HasGeometry);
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
        Assert.True(cpuSprite!.HasTexture);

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
        Assert.True(gpuSprite!.HasTexture);
    }

    [Fact]
    public void BuildAndRenderRedLucyBody_KeepsStaticOutfitTextureChoice()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        Assert.SkipWhen(samples.PcFinalEsm is null, "PC final ESM not available");

        using var assets = CreatePcAssets();
        var pluginName = Path.GetFileName(samples.PcFinalEsm!);
        // Red Lucy herself (VMS38RedLucy). Matching her name found "Red Lucy Face Holder" (0x001599C0) first, which
        // carries only the duster. Red Lucy lists the negligee before the duster and wears the duster by the game's
        // armor choice.
        var lucy = assets.AppearanceResolver.ResolveHeadOnly(RedLucyFormId, pluginName);

        Assert.NotNull(lucy);

        var headMeshCache = NpcRenderModelCache.CreateHeadMeshCache();
        var egmCache =
            new Dictionary<string, EgmRenderSource>(StringComparer.OrdinalIgnoreCase);
        var egtCache =
            new Dictionary<string, EgtRenderSource>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, Matrix4x4>? skeletonBoneCache = null;
        Dictionary<string, Matrix4x4>? poseDeltaCache = null;

        var model = NpcBodyBuilder.Build(
            lucy,
            assets.MeshArchives,
            assets.TextureResolver,
            headMeshCache,
            egmCache,
            egtCache,
            ref skeletonBoneCache,
            ref poseDeltaCache,
            CreateSettings(false));

        Assert.NotNull(model);
        Assert.True(model.HasGeometry);

        var outfitSubmeshes = model.Submeshes
            .Where(submesh =>
                string.Equals(
                    submesh.DiffuseTexturePath,
                    LucyOutfitDiffusePath,
                    StringComparison.OrdinalIgnoreCase))
            .ToList();

        Assert.NotEmpty(outfitSubmeshes);
        Assert.All(
            outfitSubmeshes,
            submesh =>
            {
                var metadata = Assert.IsType<NifShaderTextureMetadata>(submesh.ShaderMetadata);
                Assert.Equal(LucyOutfitDiffusePath, metadata.DiffusePath);
                Assert.Equal(LucyOutfitNormalPath, metadata.NormalMapPath);
                for (var slot = 2; slot < 8; slot++)
                {
                    Assert.Null(metadata.GetTextureSlot(slot));
                }
            });

        var sprite = NifSpriteRenderer.Render(
            model,
            assets.TextureResolver,
            1.0f,
            32,
            64,
            90f,
            0f,
            48);

        AssertSpriteHasVisiblePixels(sprite);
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
            string.Equals(
                entry.Value.FullName,
                fullName,
                StringComparison.OrdinalIgnoreCase) ||
            (entry.Value.EditorId?.Contains(
                editorIdFragment,
                StringComparison.OrdinalIgnoreCase) ?? false));

        return match.Value == null
            ? null
            : resolver.ResolveHeadOnly(match.Key, pluginName);
    }

    private NpcRenderSettings CreateSettings(bool headOnly)
    {
        return new NpcRenderSettings
        {
            MeshesBsaPath = "unused",
            EsmPath = samples.PcFinalEsm!,
            OutputDir = Path.GetTempPath(),
            HeadOnly = headOnly,
            ForceCpu = true,
            NoEgt = false,
            NoEgm = false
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