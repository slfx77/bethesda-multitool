using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Tests.Helpers;
using Xunit;

namespace BethesdaMultitool.Tests.Core.Formats.Nif.Rendering.Npc;

public sealed class NpcHeadTextureComposerTests
{
    private const string BaseTexturePath = @"textures\characters\imperial\headhuman.dds";
    private const string AuthoredMap0Path = @"textures\faces\oblivion.esm\000222A8_0.dds";
    private const string FalloutHeadTexturePath = @"textures\characters\male\headhuman.dds";
    private const string FalloutDetailPath = @"textures\characters\male\headhumanM10.dds";
    private const string FalloutFaceModPath = @"textures\characters\facemods\fallout3.esm\000222A8_0.dds";

    [Fact]
    public void Resolve_PrefersAuthoredMap0WithoutRequiringFgtsOrLoadingEgt()
    {
        var textures = CreateBaseAndAuthoredTextures();
        using var resolver = CreateResolver(textures);
        var egtRequested = false;
        var npc = CreateNpc(null);

        var result = NpcHeadTextureComposer.Resolve(
            npc,
            resolver,
            BaseTexturePath,
            true,
            () =>
            {
                egtRequested = true;
                return CreateEgt();
            });

        Assert.Equal(NpcHeadTextureSource.AuthoredMap0, result.Source);
        Assert.Equal(
            NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture,
            result.FaceGenMap1Source);
        Assert.False(egtRequested);
        Assert.Equal(@"facegen_egt\000222A8.dds", result.EffectiveTexturePath);
        Assert.Equal(result.EffectiveTexturePath, result.FaceGenMap1EffectivePath);
        var composite = Assert.IsType<DecodedTexture>(resolver.GetTexture(result.EffectiveTexturePath!));
        // (Base + 2 * (Map0 - 0.5)) * (4 * DefaultFaceGenMap1).
        Assert.Equal<byte>([121, 101, 121, 255], composite.Pixels);
        Assert.Equal<byte>([100, 110, 120, 255], textures[BaseTexturePath].Pixels);
        Assert.Equal<byte>([138, 123, 128, 255], textures[AuthoredMap0Path].Pixels);
    }

    [Theory]
    [InlineData(BethesdaGame.Oblivion, new byte[] { 100, 111, 120, 37 })]
    [InlineData(BethesdaGame.Fallout3, new byte[] { 97, 113, 117, 37 })]
    [InlineData(BethesdaGame.FalloutNewVegas, new byte[] { 97, 113, 117, 37 })]
    public void Resolve_AuthoredMap0PreservesFractionalSampling(BethesdaGame game, byte[] expected)
    {
        var textures = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase)
        {
            [BaseTexturePath] = TestTextures.Single(100, 110, 120, 37),
            [AuthoredMap0Path] = TestTextures.FromTexels(2, 1,
                (127, 127, 0, 0), (128, 129, 255, 255))
        };
        using var resolver = CreateResolver(textures);
        var npc = CreateNpc(null, game: game);

        var result = NpcHeadTextureComposer.Resolve(
            npc, resolver, BaseTexturePath, true,
            () => throw new InvalidOperationException("The authored map must not request EGT."));

        Assert.Equal(NpcHeadTextureSource.AuthoredMap0, result.Source);
        var composite = Assert.IsType<DecodedTexture>(resolver.GetTexture(result.EffectiveTexturePath!));
        // Filtered Map0 gives deltas 0, 1, 0. Oblivion's existing 256/255 Map1 gain does not
        // change these low-channel byte results. Fallout 3 and New Vegas find no detail file here and
        // multiply by four times their default tile (0x3E, 0x41, 0x3E); all callers preserve the base alpha.
        Assert.Equal(expected, composite.Pixels);
        Assert.Equal<byte>([100, 110, 120, 37], textures[BaseTexturePath].Pixels);
    }

    [Fact]
    public void Resolve_MissingAuthoredMap0FallsBackToGeneratedEgt()
    {
        var textures = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase)
        {
            [BaseTexturePath] = TestTextures.Uniform(1, 1, 100, 110, 120)
        };
        using var resolver = CreateResolver(textures);
        var egtRequested = false;
        var npc = CreateNpc([1f / 256f]);

        var result = NpcHeadTextureComposer.Resolve(
            npc,
            resolver,
            BaseTexturePath,
            true,
            () =>
            {
                egtRequested = true;
                return CreateEgt();
            });

        Assert.Equal(NpcHeadTextureSource.GeneratedEgt, result.Source);
        Assert.True(egtRequested);
        Assert.Equal(@"facegen_egt\000222A8.dds", result.EffectiveTexturePath);
        Assert.NotNull(resolver.GetTexture(result.EffectiveTexturePath!));
    }

    [Fact]
    public void Resolve_NoEgtOmitsMap0ButRetainsRetailMap1Fallback()
    {
        var textures = CreateBaseAndAuthoredTextures();
        textures[BaseTexturePath] = TestTextures.Single(128, 192, 254, 137);
        using var resolver = CreateResolver(textures);
        var npc = CreateNpc([1f]);

        var result = NpcHeadTextureComposer.Resolve(
            npc,
            resolver,
            BaseTexturePath,
            false,
            () => throw new InvalidOperationException("No-EGT must not request an EGT."));

        Assert.Equal(NpcHeadTextureSource.BaseDiffuse, result.Source);
        Assert.Equal(
            NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture,
            result.FaceGenMap1Source);
        Assert.Equal(@"facegen_egt\000222A8.dds", result.EffectiveTexturePath);
        Assert.Equal(result.EffectiveTexturePath, result.FaceGenMap1EffectivePath);
        var composite = Assert.IsType<DecodedTexture>(resolver.GetTexture(result.EffectiveTexturePath!));
        Assert.Equal<byte>([129, 193, 255, 137], composite.Pixels);
        var repeated = NpcHeadTextureComposer.Resolve(
            npc,
            resolver,
            BaseTexturePath,
            false,
            () => throw new InvalidOperationException("No-EGT must not request an EGT."));
        Assert.Equal(result, repeated);
        Assert.Equal<byte>([129, 193, 255, 137], resolver.GetTexture(repeated.EffectiveTexturePath!)!.Pixels);
        Assert.Equal<byte>([128, 192, 254, 137], textures[BaseTexturePath].Pixels);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3, false)]
    [InlineData(BethesdaGame.FalloutNewVegas, false)]
    [InlineData(BethesdaGame.Fallout3, true)]
    [InlineData(BethesdaGame.FalloutNewVegas, true)]
    public void Resolve_FalloutBakesItsDefaultDetailTileWhenNoDetailFileExists(BethesdaGame game, bool applyEgt)
    {
        var textures = CreateBaseAndAuthoredTextures();
        textures[BaseTexturePath] = TestTextures.Single(128, 192, 254, 23);
        textures[AuthoredMap0Path] = TestTextures.Single(128, 128, 128, 255);
        using var resolver = CreateResolver(textures);
        var npc = CreateNpc(null, game: game);

        var result = NpcHeadTextureComposer.Resolve(
            npc, resolver, BaseTexturePath, applyEgt,
            () => throw new InvalidOperationException("The supplied authored map or no-EGT route must not load EGT."));

        Assert.Equal(NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture, result.FaceGenMap1Source);
        Assert.Equal(@"facegen_egt\000222A8.dds", result.EffectiveTexturePath);
        Assert.Equal(result.EffectiveTexturePath, result.FaceGenMap1EffectivePath);
        Assert.Equal(applyEgt ? NpcHeadTextureSource.AuthoredMap0 : NpcHeadTextureSource.BaseDiffuse, result.Source);
        var composite = Assert.IsType<DecodedTexture>(resolver.GetTexture(result.EffectiveTexturePath!));
        // Map0 128 adds 1 to each channel; no headhumanM10.dds exists, so the default tile multiplies the
        // channels by 4 * 0x3E / 255, 4 * 0x41 / 255 and 4 * 0x3E / 255.
        byte[] expected = applyEgt ? [125, 197, 248, 23] : [124, 196, 247, 23];
        Assert.Equal(expected, composite.Pixels);
        Assert.Equal<byte>([128, 192, 254, 23], textures[BaseTexturePath].Pixels);
        var dependency = Assert.IsType<GeneratedAssetDependency>(resolver.GeneratedInput(result.EffectiveTexturePath!));
        Assert.EndsWith(" + Fallout default FaceGenMap1 tile", dependency.Recipe, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Resolve_FalloutBakesTheAgeDetailTextureBesideTheHeadTexture(BethesdaGame game)
    {
        var textures = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase)
        {
            [FalloutHeadTexturePath] = TestTextures.Single(100, 110, 120, 41),
            [FalloutFaceModPath] = TestTextures.Single(128, 128, 128, 255),
            [FalloutDetailPath] = TestTextures.Single(0x20, 0x40, 0x60, 0xFF)
        };
        using var resolver = CreateResolver(textures);
        var npc = CreateNpc(null, game: game, authoredMap0Path: FalloutFaceModPath,
            faceGenMap0Outcome: RecordedFaceMod());

        var result = NpcHeadTextureComposer.Resolve(
            npc, resolver, FalloutHeadTexturePath, true,
            () => throw new InvalidOperationException("The shipped facemod must not request EGT."));

        Assert.Equal(NpcHeadTextureSource.AuthoredMap0, result.Source);
        Assert.Equal(RecordedFaceMod(), result.FaceGenMap0Outcome);
        Assert.Equal(NpcFaceGenMap1Source.AgeDetailTexture, result.FaceGenMap1Source);
        Assert.Equal(FalloutDetailPath, result.FaceGenMap1EffectivePath, StringComparer.OrdinalIgnoreCase);
        var composite = Assert.IsType<DecodedTexture>(resolver.GetTexture(result.EffectiveTexturePath!));
        // Map0 128 gives 101, 111, 121; the detail texel then scales each channel by 4 * Map1 / 255.
        Assert.Equal<byte>([51, 111, 182, 41], composite.Pixels);
        var dependency = Assert.IsType<GeneratedAssetDependency>(resolver.GeneratedInput(result.EffectiveTexturePath!));
        Assert.Contains(" + FaceGenMap1 ", dependency.Recipe, StringComparison.Ordinal);
        Assert.Contains(dependency.Inputs, input => string.Equals(
            input, FalloutDetailPath, StringComparison.OrdinalIgnoreCase));
        Assert.Contains(dependency.ObservedInputs, input => string.Equals(
            input.RequestedPath, FalloutDetailPath, StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData(BethesdaGame.Fallout3)]
    [InlineData(BethesdaGame.FalloutNewVegas)]
    public void Resolve_FalloutMissingFaceModRegeneratesWithTheEngineRecipeAndSaysSo(BethesdaGame game)
    {
        var textures = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase)
        {
            [FalloutHeadTexturePath] = TestTextures.Single(100, 110, 120, 41)
        };
        using var resolver = CreateResolver(textures);
        var egtRequested = false;
        var npc = CreateNpc([1f], game: game, authoredMap0Path: FalloutFaceModPath,
            faceGenMap0Outcome: RecordedFaceMod());

        var result = NpcHeadTextureComposer.Resolve(
            npc,
            resolver,
            FalloutHeadTexturePath,
            true,
            () =>
            {
                egtRequested = true;
                return CreateEgt();
            });

        Assert.True(egtRequested);
        Assert.Equal(NpcHeadTextureSource.GeneratedEgtFaceModMissing, result.Source);
        // The recorded Authored outcome becomes MissingFile once the load fails, so the log matches the head drawn.
        var lookup = Assert.NotNull(result.FaceGenMap0Outcome);
        Assert.Equal(FalloutFaceModOutcome.MissingFile, lookup.Outcome);
        Assert.Equal(FalloutFaceModPath, lookup.Path);
        Assert.Equal(NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture, result.FaceGenMap1Source);
        var composite = Assert.IsType<DecodedTexture>(resolver.GetTexture(result.EffectiveTexturePath!));
        // The floor encoder stores +127/0/0 as 191/127/127, which decodes to +127/-1/-1; the default tile follows.
        Assert.Equal<byte>([221, 111, 116, 41], composite.Pixels);
        var dependency = Assert.IsType<GeneratedAssetDependency>(resolver.GeneratedInput(result.EffectiveTexturePath!));
        Assert.Equal(
            $"FaceGen EGT (first 30 EGT morphs, floor encode); facemod {FalloutFaceModPath} not found"
            + " + Fallout default FaceGenMap1 tile",
            dependency.Recipe);
        Assert.True(dependency.UsesFaceGenCoefficients);
    }

    [Fact]
    public void Resolve_OblivionMissingAuthoredMap0KeepsItsGeneratedEgtSourceAndRecipe()
    {
        var textures = new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase)
        {
            [BaseTexturePath] = TestTextures.Uniform(1, 1, 100, 110, 120)
        };
        using var resolver = CreateResolver(textures);
        var npc = CreateNpc([1f]);

        var result = NpcHeadTextureComposer.Resolve(npc, resolver, BaseTexturePath, true, CreateEgt);

        Assert.Equal(NpcHeadTextureSource.GeneratedEgt, result.Source);
        var dependency = Assert.IsType<GeneratedAssetDependency>(resolver.GeneratedInput(result.EffectiveTexturePath!));
        Assert.Equal("FaceGen EGT + Oblivion default FaceGenMap1 modulation", dependency.Recipe);
    }

    [Fact]
    public void Resolve_ExplicitCoefficientComparisonVariantUsesGeneratedEgt()
    {
        var textures = CreateBaseAndAuthoredTextures();
        using var resolver = CreateResolver(textures);
        var egtRequested = false;
        var npc = CreateNpc([1f / 256f], "npc_plus_race");

        var result = NpcHeadTextureComposer.Resolve(
            npc,
            resolver,
            BaseTexturePath,
            true,
            () =>
            {
                egtRequested = true;
                return CreateEgt();
            });

        Assert.Equal(NpcHeadTextureSource.GeneratedEgt, result.Source);
        Assert.True(egtRequested);
        Assert.Equal(@"facegen_egt\000222A8_npc_plus_race.dds", result.EffectiveTexturePath);
    }

    private static NpcAppearance CreateNpc(
        float[]? faceGenTextureCoeffs,
        string? renderVariantLabel = null,
        BethesdaGame game = BethesdaGame.Oblivion,
        string authoredMap0Path = AuthoredMap0Path,
        FalloutFaceModResolution? faceGenMap0Outcome = null)
    {
        return new NpcAppearance
        {
            Game = game,
            NpcFormId = 0x000222A8,
            RenderVariantLabel = renderVariantLabel,
            AuthoredFaceGenMap0Path = authoredMap0Path,
            FaceGenMap0Outcome = faceGenMap0Outcome,
            FaceGenTextureCoeffs = faceGenTextureCoeffs
        };
    }

    /// <summary>The record-side outcome the appearance factory stores for a master-owned Fallout NPC.</summary>
    private static FalloutFaceModResolution RecordedFaceMod()
    {
        return new FalloutFaceModResolution(FalloutFaceModOutcome.Authored, FalloutFaceModPath, "recorded");
    }

    private static Dictionary<string, DecodedTexture> CreateBaseAndAuthoredTextures()
    {
        return new Dictionary<string, DecodedTexture>(StringComparer.OrdinalIgnoreCase)
        {
            [BaseTexturePath] = TestTextures.Uniform(1, 1, 100, 110, 120),
            [AuthoredMap0Path] = TestTextures.Uniform(1, 1, 138, 123, 128)
        };
    }

    private static NifTextureResolver CreateResolver(
        Dictionary<string, DecodedTexture> textures)
    {
        return new NifTextureResolver(path => textures.TryGetValue(path, out var texture) ? texture : null);
    }

    private static EgtDocument CreateEgt()
    {
        return EgtDocument.CreateFromMorphs(
            1,
            1,
            [
                new EgtMorph
                {
                    Scale = 1f,
                    DeltaR = [127],
                    DeltaG = [0],
                    DeltaB = [0]
                }
            ]);
    }
}