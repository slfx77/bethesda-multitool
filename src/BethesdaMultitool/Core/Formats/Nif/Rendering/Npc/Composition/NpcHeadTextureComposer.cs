using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Dds;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     Selects and composites the texture delta used for an NPC head. Stock Oblivion actors prefer
///     their shipped FaceGenMap0, and Fallout 3 and New Vegas actors their shipped facemod; EGT regeneration
///     remains the fallback and explicit comparison path. Fallout 3 and New Vegas regenerate with their engine
///     recipe (<see cref="FaceGenEngineTextureRecipe" />) and bake their FaceGen detail map
///     (<see cref="FaceGenDetailMapResolver" />) into the albedo.
/// </summary>
internal static class NpcHeadTextureComposer
{
    internal static NpcHeadTextureResolution Resolve(
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        string? baseTexturePath,
        bool applyEgt,
        Func<EgtDocument?> loadGeneratedEgt, string? egtPath = null)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(textureResolver);
        ArgumentNullException.ThrowIfNull(loadGeneratedEgt);

        if (string.IsNullOrWhiteSpace(baseTexturePath))
        {
            return new NpcHeadTextureResolution(baseTexturePath, NpcHeadTextureSource.BaseDiffuse);
        }

        var baseTexture = textureResolver.GetTexture(baseTexturePath);
        if (baseTexture == null)
        {
            return new NpcHeadTextureResolution(baseTexturePath, NpcHeadTextureSource.BaseDiffuse);
        }

        if (!applyEgt)
        {
            return ResolveBaseDiffuse(npc, textureResolver, baseTexturePath, baseTexture);
        }

        // A comparison variant explicitly asks the renderer to rebake from its supplied FGTS array.
        // The ordinary stock-NPC path instead consumes the exact authored retail delta.
        string? missingFaceMod = null;
        FalloutFaceModResolution? faceModLookup = null;
        if (string.IsNullOrWhiteSpace(npc.RenderVariantLabel) &&
            !string.IsNullOrWhiteSpace(npc.AuthoredFaceGenMap0Path))
        {
            var authoredDelta = textureResolver.GetTexture(npc.AuthoredFaceGenMap0Path);
            // The Fallout record-side outcome is probed here, by the load itself, so the log names what was drawn.
            if (npc.FaceGenMap0Outcome is { } recordedFaceMod)
            {
                faceModLookup = FalloutFaceModPathResolver.Confirm(recordedFaceMod, _ => authoredDelta != null);
            }

            if (authoredDelta != null)
            {
                var authoredComposite = FaceGenTextureMorpher.ApplyEncodedDeltaTexture(baseTexture, authoredDelta);
                if (authoredComposite != null)
                {
                    return Inject(
                        npc,
                        textureResolver,
                        baseTexturePath,
                        authoredComposite,
                        NpcHeadTextureSource.AuthoredMap0,
                        ClassicSkinAuthoredAlbedo.Create(npc.Game, baseTexturePath, npc.AuthoredFaceGenMap0Path),
                        new("Authored FaceGen Map0", [baseTexturePath, npc.AuthoredFaceGenMap0Path],
                            ObservedInputs:
                            [
                                new(baseTexturePath, [.. baseTexture.AssetReadReceipts]),
                                new(npc.AuthoredFaceGenMap0Path, [.. authoredDelta.AssetReadReceipts])
                            ]))
                        with { FaceGenMap0Outcome = faceModLookup };
                }
            }
            else if (IsFalloutFaceGenGame(npc.Game))
            {
                // A Fallout 3 or New Vegas facemod the record names but the archives lack. The engine logs that miss
                // and binds its neutral texture; BMT regenerates and labels the result instead.
                missingFaceMod = npc.AuthoredFaceGenMap0Path;
            }
        }

        return ResolveGenerated(
                npc,
                textureResolver,
                baseTexturePath,
                baseTexture,
                loadGeneratedEgt,
                egtPath,
                missingFaceMod)
            with { FaceGenMap0Outcome = faceModLookup };
    }

    /// <summary>
    ///     Regenerates the delta from the head EGT, or falls back to the base diffuse when there are no texture
    ///     coefficients, no EGT or no result.
    /// </summary>
    /// <param name="npc">The resolved actor appearance.</param>
    /// <param name="textureResolver">The resolver the result is injected into.</param>
    /// <param name="baseTexturePath">The race head texture path.</param>
    /// <param name="baseTexture">The decoded race head texture.</param>
    /// <param name="loadGeneratedEgt">Loads the head EGT on demand.</param>
    /// <param name="egtPath">The head EGT path, for provenance.</param>
    /// <param name="missingFaceMod">The Fallout facemod the record names but the archives lack, if any.</param>
    /// <returns>The head texture resolution.</returns>
    private static NpcHeadTextureResolution ResolveGenerated(
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        string baseTexturePath,
        DecodedTexture baseTexture,
        Func<EgtDocument?> loadGeneratedEgt,
        string? egtPath,
        string? missingFaceMod)
    {
        if (npc.FaceGenTextureCoeffs == null)
        {
            return ResolveBaseDiffuse(npc, textureResolver, baseTexturePath, baseTexture);
        }

        var egt = loadGeneratedEgt();
        if (egt == null)
        {
            return ResolveBaseDiffuse(npc, textureResolver, baseTexturePath, baseTexture);
        }

        var recipe = FaceGenEngineTextureRecipe.For(npc.Game);
        var generatedComposite = FaceGenTextureMorpher.Apply(baseTexture, egt, npc.FaceGenTextureCoeffs, recipe);
        return generatedComposite == null
            ? ResolveBaseDiffuse(npc, textureResolver, baseTexturePath, baseTexture)
            : Inject(npc, textureResolver, baseTexturePath, generatedComposite,
                missingFaceMod is null
                    ? NpcHeadTextureSource.GeneratedEgt
                    : NpcHeadTextureSource.GeneratedEgtFaceModMissing,
                dependency: new(DescribeGeneratedRecipe(npc.Game, recipe, missingFaceMod),
                    egtPath is null ? [baseTexturePath] : [baseTexturePath, egtPath], true,
                    [new(baseTexturePath, [.. baseTexture.AssetReadReceipts])]));
    }

    /// <summary>
    ///     The generated-delta recipe text. Oblivion keeps its existing text; Fallout 3 and New Vegas name their morph
    ///     limit and encoding, and a facemod the record names but the archives lack.
    /// </summary>
    private static string DescribeGeneratedRecipe(
        BethesdaGame game,
        FaceGenEngineTextureRecipe recipe,
        string? missingFaceMod)
    {
        if (!IsFalloutFaceGenGame(game))
        {
            return "FaceGen EGT";
        }

        var text = $"FaceGen EGT ({recipe.Describe()})";
        return missingFaceMod is null ? text : $"{text}; facemod {missingFaceMod} not found";
    }

    private static bool IsFalloutFaceGenGame(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
    }

    private static NpcHeadTextureResolution ResolveBaseDiffuse(
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        string baseTexturePath,
        DecodedTexture baseTexture)
    {
        // --no-egt removes Map0/EGT only. Oblivion still binds the source-proven Map1 fallback,
        // so the control retains the same SKIN2000 texture family and lighting permutation.
        // Fallout 3 and New Vegas bind their detail map the same way.
        return npc.Game == BethesdaGame.Oblivion || FaceGenDetailMapResolver.AppliesTo(npc.Game)
            ? Inject(npc, textureResolver, baseTexturePath, baseTexture, NpcHeadTextureSource.BaseDiffuse, dependency:
                new("Base diffuse", [baseTexturePath], ObservedInputs: [new(baseTexturePath, [.. baseTexture.AssetReadReceipts])]))
            : new NpcHeadTextureResolution(baseTexturePath, NpcHeadTextureSource.BaseDiffuse);
    }

    private static NpcHeadTextureResolution Inject(
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        string baseTexturePath,
        DecodedTexture texture,
        NpcHeadTextureSource source,
        ClassicSkinAuthoredAlbedo? authoredAlbedo = null,
        BethesdaMultitool.Core.Assets.GeneratedAssetDependency? dependency = null)
    {
        // SKIN2000 samples BaseMap, FaceGenMap0, and FaceGenMap1 separately. The current scene
        // contract carries one diffuse texture, so preserve the exact texel-center algebra in the
        // generated albedo: (Base + 2 * (Map0 - 0.5)) * (4 * Map1). Map0 was applied by the caller;
        // this is the missing final term. Other games do not own Oblivion's fallback Map1.
        var map1Source = NpcFaceGenMap1Source.None;
        string? map1Path = null;
        if (npc.Game == BethesdaGame.Oblivion)
        {
            texture = FaceGenHeadShaderFamilyResolver.ApplyDefaultDetailModulation(texture);
            map1Source = NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture;
            if (dependency is not null)
                dependency = dependency with { Recipe = dependency.Recipe + " + Oblivion default FaceGenMap1 modulation" };
        }
        else if (FaceGenDetailMapResolver.AppliesTo(npc.Game))
        {
            // Fallout 3 and New Vegas apply the same final term with their own Map1: the age and sex detail texture
            // beside the race head texture, else the manager's default tile. PrepareHeadForShaders looks up the age
            // detail texture for the face (part 0) only; parts 0 and 1 both bind Map1, so the ears take the default
            // tile (facegen_textures_decompiled2.txt:1896, 1926-1933, 1983-1990, 2013), which
            // NpcEarTextureComposer bakes. This composer serves only the face.
            var detailMap = FaceGenDetailMapResolver.Resolve(textureResolver, baseTexturePath, npc.IsFemale);
            texture = FaceGenDetailMapResolver.Apply(texture, detailMap);
            map1Source = detailMap.IsDefaultTile
                ? NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture
                : NpcFaceGenMap1Source.AgeDetailTexture;
            map1Path = detailMap.Path;
            if (dependency is not null)
            {
                dependency = WithDetailMap(dependency, detailMap);
            }
        }

        var generatedTextureKey = NpcTextureHelpers.BuildNpcFaceEgtTextureKey(npc);
        textureResolver.InjectTexture(generatedTextureKey, texture, dependency);
        return new NpcHeadTextureResolution(
            generatedTextureKey,
            source,
            map1Source,
            map1Source == NpcFaceGenMap1Source.None ? null : map1Path ?? generatedTextureKey,
            authoredAlbedo);
    }

    /// <summary>Adds the Fallout detail map to a dependency: its path and read receipts, or the default tile.</summary>
    private static BethesdaMultitool.Core.Assets.GeneratedAssetDependency WithDetailMap(
        BethesdaMultitool.Core.Assets.GeneratedAssetDependency dependency,
        FaceGenDetailMap detailMap)
    {
        if (detailMap is not { Path: { } path, Texture: { } texture })
        {
            return dependency with { Recipe = dependency.Recipe + " + Fallout default FaceGenMap1 tile" };
        }

        System.Collections.Immutable.ImmutableArray<BethesdaMultitool.Core.Assets.GeneratedAssetInput> observed =
            dependency.ObservedInputs.IsDefault ? [] : dependency.ObservedInputs;
        System.Collections.Immutable.ImmutableArray<string> inputs =
            dependency.Inputs.IsDefault ? [] : dependency.Inputs;
        return dependency with
        {
            Recipe = dependency.Recipe + " + FaceGenMap1 " + path,
            Inputs = inputs.Add(path),
            ObservedInputs = observed.Add(new(path, [.. texture.AssetReadReceipts]))
        };
    }
}

/// <summary>
///     The effective diffuse path and provenance selected for an NPC head. For Fallout 3 and New Vegas,
///     <c>FaceGenMap0Outcome</c> is the facemod lookup after the composer's own load of the file (so a missing file
///     reads <see cref="FalloutFaceModOutcome.MissingFile" />); it is null when the composer did not look for one.
/// </summary>
internal readonly record struct NpcHeadTextureResolution(
    string? EffectiveTexturePath,
    NpcHeadTextureSource Source,
    NpcFaceGenMap1Source FaceGenMap1Source = NpcFaceGenMap1Source.None,
    string? FaceGenMap1EffectivePath = null,
    ClassicSkinAuthoredAlbedo? AuthoredAlbedo = null,
    FalloutFaceModResolution? FaceGenMap0Outcome = null);
