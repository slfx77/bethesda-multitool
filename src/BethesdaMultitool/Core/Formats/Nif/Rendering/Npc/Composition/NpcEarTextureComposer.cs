using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     Composes the diffuse texture used by a detached Oblivion, Fallout 3 or New Vegas ear mesh. Retail prepares
///     the head and ear face-part slots with the same skin shader family, so their generated albedos must both
///     include the FaceGenMap1 term before entering the one-texture scene contract.
/// </summary>
internal static class NpcEarTextureComposer
{
    internal static NpcEarTextureResolution Resolve(
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        string? baseTexturePath,
        bool applyEgt,
        Func<EgtDocument?> loadEgt, string? egtPath = null)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(textureResolver);
        ArgumentNullException.ThrowIfNull(loadEgt);

        if (FaceGenDetailMapResolver.AppliesTo(npc.Game) && !string.IsNullOrWhiteSpace(baseTexturePath))
        {
            return ResolveFalloutDefaultTile(npc, textureResolver, baseTexturePath);
        }

        if (npc.Game != BethesdaGame.Oblivion || string.IsNullOrWhiteSpace(baseTexturePath))
        {
            return new NpcEarTextureResolution(baseTexturePath, NpcHeadTextureSource.BaseDiffuse);
        }

        var baseTexture = textureResolver.GetTexture(baseTexturePath);
        if (baseTexture == null)
        {
            return new NpcEarTextureResolution(baseTexturePath, NpcHeadTextureSource.BaseDiffuse);
        }

        var texture = baseTexture;
        var source = NpcHeadTextureSource.BaseDiffuse;
        if (applyEgt && npc.FaceGenTextureCoeffs != null)
        {
            var egt = loadEgt();
            var morphed = egt == null
                ? null
                : FaceGenTextureMorpher.Apply(baseTexture, egt, npc.FaceGenTextureCoeffs,
                    FaceGenEngineTextureRecipe.For(npc.Game));
            if (morphed != null)
            {
                texture = morphed;
                source = NpcHeadTextureSource.GeneratedEgt;
            }
        }

        // The source shader samples Map1 once after BaseMap + Map0. The scene format carries a
        // single diffuse, so bake that final multiplication once here, after the optional ear EGT.
        texture = FaceGenHeadShaderFamilyResolver.ApplyDefaultDetailModulation(texture);
        var generatedTextureKey = NpcTextureHelpers.BuildNpcEarEgtTextureKey(npc);
        textureResolver.InjectTexture(generatedTextureKey, texture,
            new("Ear FaceGen / default Map1 modulation",
                source == NpcHeadTextureSource.GeneratedEgt && egtPath is not null ? [baseTexturePath, egtPath] : [baseTexturePath],
                source == NpcHeadTextureSource.GeneratedEgt, [new(baseTexturePath, [.. baseTexture.AssetReadReceipts])]));
        return new NpcEarTextureResolution(
            generatedTextureKey,
            source,
            NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture,
            generatedTextureKey);
    }

    /// <summary>
    ///     The Fallout 3 and New Vegas ear (face part 1). PrepareHeadForShaders gives parts 0 and 1 the FaceGen shader
    ///     and binds FaceGenMap1 on both, but looks up the age detail texture for part 0 only, so the ear always takes
    ///     BSFaceGenManager::GetDefaultDetailModulationTexture (facegen_textures_decompiled2.txt:1896, 1926-1933,
    ///     1983-1990, 2013; the getter's name at facegen_shader_binding_decompiled_pdb_xenon.txt:26). BMT adds no
    ///     FaceGenMap0 delta to the ear and reads no ear EGT. No retail Fallout 3 or New Vegas race names an ear model
    ///     (every INDX 1 MODL is empty), so only a modded race reaches this.
    /// </summary>
    /// <param name="npc">The resolved actor appearance.</param>
    /// <param name="textureResolver">The resolver the ear texture is read from and the result injected into.</param>
    /// <param name="baseTexturePath">The ear texture, the race's INDX 1 ICON.</param>
    /// <returns>The tiled ear texture, or the base texture unchanged when it does not load.</returns>
    private static NpcEarTextureResolution ResolveFalloutDefaultTile(
        NpcAppearance npc,
        NifTextureResolver textureResolver,
        string baseTexturePath)
    {
        var baseTexture = textureResolver.GetTexture(baseTexturePath);
        if (baseTexture == null)
        {
            return new NpcEarTextureResolution(baseTexturePath, NpcHeadTextureSource.BaseDiffuse);
        }

        var texture = FaceGenDetailMapResolver.ApplyDefaultTile(baseTexture);
        var generatedTextureKey = NpcTextureHelpers.BuildNpcEarEgtTextureKey(npc);
        textureResolver.InjectTexture(generatedTextureKey, texture,
            new("Ear base + Fallout default FaceGenMap1 tile", [baseTexturePath], false,
                [new(baseTexturePath, [.. baseTexture.AssetReadReceipts])]));
        return new NpcEarTextureResolution(
            generatedTextureKey,
            NpcHeadTextureSource.BaseDiffuse,
            NpcFaceGenMap1Source.DefaultDetailModFaceGenTexture,
            generatedTextureKey);
    }
}

/// <summary>The effective ear diffuse and its FaceGen texture provenance.</summary>
internal readonly record struct NpcEarTextureResolution(
    string? EffectiveTexturePath,
    NpcHeadTextureSource Source,
    NpcFaceGenMap1Source FaceGenMap1Source = NpcFaceGenMap1Source.None,
    string? FaceGenMap1EffectivePath = null);
