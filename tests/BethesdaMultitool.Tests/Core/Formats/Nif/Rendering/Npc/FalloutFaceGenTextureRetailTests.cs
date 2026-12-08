using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

/// <summary>
///     The Fallout 3 and New Vegas FaceGen texture recipe and facemod owner rule against the retail data (opt-in with
///     <c>RUN_BUCKET_B=1</c>; each test skips without its game).
///     <para>
///         Parity: for six actors whose facemod ships, the FaceGenMap0 regenerated from the head EGT with
///         <see cref="FaceGenEngineTextureRecipe.For" /> (first 30 morphs, floor encode) must match the shipped facemod
///         to about one encoded unit, and the old recipe (all 50 morphs, truncating encode) must miss the lips by more
///         than five. The read-only survey of December 8, 2026 measured, in the same boxes, face MAE 1.05 to 1.22 and
///         lips MAE 1.27 to 1.67 with the engine recipe, and lips MAE 5.8 to 16.5 with all 50 morphs.
///     </para>
///     <para>
///         Owner rule: with BrokenSteel.esm loaded after Fallout3.esm, Butch (0x00027F65) takes the facemod of the last
///         master-flagged file that contains his record, which ships as
///         <c>textures\characters\facemods\brokensteel.esm\00027f65_0.dds</c> in <c>BrokenSteel - Main.bsa</c>.
///     </para>
/// </summary>
[Trait("Category", TestCategories.BucketB)]
[Collection(SequentialIntegrationGroup.Name)]
public sealed class FalloutFaceGenTextureRetailTests
{
    /// <summary>The face box of the 256 by 256 FaceGenMap0, x 80 to 175 and y 60 to 169.</summary>
    private static readonly TexelBox FaceBox = new(80, 60, 176, 170);

    /// <summary>The lips box of the 256 by 256 FaceGenMap0, x 108 to 147 and y 142 to 156.</summary>
    private static readonly TexelBox LipsBox = new(108, 142, 148, 157);

    private const double FaceLimit = 1.5;
    private const double LipsLimit = 2.0;
    private const double AllMorphsLipsFloor = 5.0;

    /// <summary>Fallout 3: Lucas Simms, Paul Hannon and Red.</summary>
    [Fact]
    public async Task Fallout3_EngineRecipeRegeneratesTheShippedFacemods()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));

        await AssertRecipeMatchesShippedFacemodsAsync(master, BethesdaGame.Fallout3,
            [0x00000A60u, 0x0001CE28u, 0x00025251u], TestContext.Current.CancellationToken);
    }

    /// <summary>New Vegas: Astor, Jean-Baptiste Cutting and Gloria Van Graff.</summary>
    [Fact]
    public async Task FalloutNewVegas_EngineRecipeRegeneratesTheShippedFacemods()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.FalloutNv();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed FalloutNV.esm"));

        await AssertRecipeMatchesShippedFacemodsAsync(master, BethesdaGame.FalloutNewVegas,
            [0x0013FE78u, 0x0010C681u, 0x0010C67Du], TestContext.Current.CancellationToken);
    }

    /// <summary>Butch's facemod belongs to BrokenSteel.esm once that master is loaded.</summary>
    [Fact]
    public void Fallout3_BrokenSteelOwnsButchsFacemod()
    {
        BucketBTestGuard.SkipUnlessEnabled();
        var master = RealAssetPaths.Masters.Fallout3();
        Assert.SkipWhen(master is null, RealAssetPaths.SkipMessage("Installed Fallout3.esm"));
        var brokenSteel = Path.Combine(Path.GetDirectoryName(master)!, "BrokenSteel.esm");
        Assert.SkipWhen(!File.Exists(brokenSteel), RealAssetPaths.SkipMessage("BrokenSteel.esm beside Fallout3.esm"));
        const uint butch = 0x00027F65;
        const string expectedPath = @"textures\characters\facemods\brokensteel.esm\00027F65_0.dds";
        var cancellationToken = TestContext.Current.CancellationToken;

        var order = PluginLoadOrder.Open([master, brokenSteel]);
        var selection = LoadOrderRecordIndex.Build(order, cancellationToken);
        var index = NpcAppearanceSelection.Build(order, selection, cancellationToken);
        var resolution = FalloutFaceModPathResolver.ResolveForAppearance(index, butch, "Fallout3.esm");
        var npc = new NpcAppearanceFactory(index).Build(butch, Assert.Contains(butch, index.Npcs), "Fallout3.esm");

        var files = Assert.Contains(butch, index.NpcSourceFiles);
        Assert.Equal("BrokenSteel.esm", files.Last(file => file.IsMaster).PluginName, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(FalloutFaceModOutcome.Authored, resolution.Outcome);
        Assert.Equal(expectedPath, resolution.Path, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(expectedPath, npc.AuthoredFaceGenMap0Path, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Builds each actor from the master alone, checks its facemod path, then compares the regenerated FaceGenMap0
    ///     with the shipped facemod in the face and lips boxes.
    /// </summary>
    private static async Task AssertRecipeMatchesShippedFacemodsAsync(string master, BethesdaGame game,
        uint[] formIds, CancellationToken cancellationToken)
    {
        var archives = BsaDiscovery.Discover(master);
        Assert.SkipWhen(archives.MeshesBsaPaths.Length == 0 || archives.TexturesBsaPaths.Length == 0,
            RealAssetPaths.SkipMessage($"The meshes and textures archives beside {Path.GetFileName(master)}"));

        var loaded = await RealAssetEsmCache.LoadAsync(master, cancellationToken);
        var records = loaded.RawResult.EsmRecords ??
                      throw new InvalidOperationException("Retail record descriptors are missing.");
        var accessor = loaded.Accessor ?? throw new InvalidOperationException("Retail ESM memory mapping is missing.");
        var index = NpcAppearanceIndexBuilder.Build(new MmfMemoryAccessor(accessor), loaded.RawResult.FileSize,
            records.MainRecords, records.BigEndianRecords > 0, records.Game, cancellationToken: cancellationToken);
        var factory = new NpcAppearanceFactory(index);
        var plugin = Path.GetFileName(master);
        var recipe = FaceGenEngineTextureRecipe.For(game);

        using var meshes = MeshArchiveSet.Open(archives.MeshesBsaPaths[0],
            archives.MeshesBsaPaths.Length > 1 ? archives.MeshesBsaPaths[1..] : null);
        using var textures = new NifTextureResolver(archives.TexturesBsaPaths);
        var egtCache = new Dictionary<string, EgtRenderSource>(StringComparer.OrdinalIgnoreCase);

        Assert.Equal(game, index.Game);
        Assert.Equal(FaceGenEngineTextureRecipe.FalloutEgtClampSize, recipe.MorphLimit);
        foreach (var formId in formIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var npc = factory.Build(formId, Assert.Contains(formId, index.Npcs), plugin);
            var label = $"{npc.EditorId} 0x{formId:X8}";
            var expectedPath = FalloutFaceModPathResolver.BuildPath(plugin, formId);
            Assert.Equal(FalloutFaceModOutcome.Authored, npc.FaceGenMap0Outcome?.Outcome);
            Assert.Equal(expectedPath, npc.AuthoredFaceGenMap0Path, StringComparer.OrdinalIgnoreCase);

            var shipped = Assert.IsType<DecodedTexture>(textures.GetTexture(expectedPath));
            var coefficients = Assert.IsType<float[]>(npc.FaceGenTextureCoeffs);
            var egtPath = Path.ChangeExtension(Assert.IsType<string>(npc.BaseHeadNifPath), ".egt");
            var egt = Assert.IsType<EgtDocument>(NpcMeshHelpers.LoadAndCacheEgt(egtPath, meshes, egtCache));
            var regenerated = Assert.IsType<DecodedTexture>(
                FaceGenTextureMorpher.BuildNativeDeltaTexture(egt, coefficients, recipe));
            var allMorphs = Assert.IsType<DecodedTexture>(FaceGenTextureMorpher.BuildNativeDeltaTexture(
                egt,
                coefficients,
                FaceGenTextureMorpher.TextureAccumulationMode.EngineTruncated256,
                FaceGenTextureMorpher.DeltaTextureEncodingMode.EngineCompressed255HalfTruncate,
                FaceGenEngineTextureRecipe.AllMorphs));
            Assert.Equal((shipped.Width, shipped.Height), (regenerated.Width, regenerated.Height));

            var face = MeanAbsoluteError(regenerated, shipped, FaceBox);
            var lips = MeanAbsoluteError(regenerated, shipped, LipsBox);
            var allMorphsLips = MeanAbsoluteError(allMorphs, shipped, LipsBox);
            TestContext.Current.TestOutputHelper?.WriteLine(
                $"{label}: face MAE {face:F3}, lips MAE {lips:F3}, all-morph lips MAE {allMorphsLips:F3}");
            Assert.True(face <= FaceLimit, $"{label}: face MAE {face:F3} exceeds {FaceLimit}.");
            Assert.True(lips <= LipsLimit, $"{label}: lips MAE {lips:F3} exceeds {LipsLimit}.");
            Assert.True(allMorphsLips > AllMorphsLipsFloor,
                $"{label}: the all-morph recipe's lips MAE {allMorphsLips:F3} is not above "
                + $"{AllMorphsLipsFloor}, so the comparison cannot tell the recipes apart.");
        }
    }

    /// <summary>The mean absolute RGB difference of two same-size RGBA textures inside a box.</summary>
    private static double MeanAbsoluteError(DecodedTexture actual, DecodedTexture expected, TexelBox box)
    {
        var actualPixels = actual.Pixels;
        var expectedPixels = expected.Pixels;
        long sum = 0;
        long count = 0;
        for (var y = box.Top; y < box.Bottom; y++)
        {
            for (var x = box.Left; x < box.Right; x++)
            {
                var offset = (y * actual.Width + x) * 4;
                for (var channel = 0; channel < 3; channel++)
                {
                    sum += Math.Abs(actualPixels[offset + channel] - expectedPixels[offset + channel]);
                    count++;
                }
            }
        }

        return (double)sum / count;
    }

    /// <summary>A texel box: left and top inclusive, right and bottom exclusive.</summary>
    private sealed record TexelBox(int Left, int Top, int Right, int Bottom);
}
