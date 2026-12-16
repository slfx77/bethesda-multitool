using System.Numerics;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.FaceGen.Egm;
using BethesdaMultitool.Core.Formats.FaceGen.Egt;
using BethesdaMultitool.Core.Formats.Nif.Conversion;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;
using BethesdaMultitool.Core.Formats.Nif.Skinning;
using BethesdaMultitool.Core.Modeling.Nif;

namespace BethesdaMultitool.CLI.Rendering.Npc;

/// <summary>
///     BSA mesh/EGM/EGT/TRI loading and model cloning utilities.
/// </summary>
internal static class NpcMeshHelpers
{
    private static readonly Logger Log = Logger.Instance;

    /// <summary>
    ///     Loads a NIF from BSA, converts BE->LE if needed, and extracts renderable geometry.
    /// </summary>
    internal static NifRenderableModel? LoadNifFromBsa(
        string bsaPath,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, Matrix4x4>? externalBoneTransforms = null,
        string? filterShapeName = null,
        Dictionary<string, Matrix4x4>? externalPoseDeltas = null,
        bool useDualQuaternionSkinning = false)
    {
        var result = LoadNifRawFromBsa(bsaPath, meshArchives);
        if (result == null)
            return null;

        return NifGeometryExtractor.Extract(result.Value.Data, result.Value.Info, textureResolver,
            externalBoneTransforms: externalBoneTransforms, filterShapeName: filterShapeName,
            externalPoseDeltas: externalPoseDeltas,
            useDualQuaternionSkinning: useDualQuaternionSkinning);
    }

    /// <summary>
    ///     Loads and converts a NIF from BSA, returning the raw byte data, parsed NifInfo,
    ///     and any packed geometry data extracted before conversion (for Xbox 360 NIFs).
    /// </summary>
    internal static (byte[] Data, NifInfo Info)? LoadNifRawFromBsa(
        string bsaPath,
        MeshArchiveSet meshArchives,
        bool skipConversion = false)
    {
        if (!meshArchives.TryExtractFile(bsaPath, out var nifData, out var archivePath))
        {
            Log.Warn("NIF not found in BSA: {0}", bsaPath);
            return null;
        }

        if (nifData.Length == 0)
        {
            Log.Warn("NIF extracted but empty (0 bytes): {0}", bsaPath);
            return null;
        }

        var nif = NifParser.Parse(nifData);
        if (nif == null)
        {
            Log.Warn("NIF parse failed ({0} bytes): {1}", nifData.Length, bsaPath);
            return null;
        }

        // Convert Xbox 360 big-endian NIFs (skip for animation KF files whose
        // data is parsed with endian-aware readers — BulkSwap32 fallback corrupts
        // NiBSplineData int16 arrays and NiControllerSequence mixed-size fields)
        if (nif.IsBigEndian && !skipConversion)
        {
            // Packed vertex colors read in the order of the install that holds the serving archive.
            var converted = NifConverter.Convert(nifData, NifPackedPlatformSources.ForSource(archivePath));
            if (!converted.Success || converted.OutputData == null)
            {
                Log.Warn("NIF BE->LE conversion failed: {0}", bsaPath);
                return null;
            }

            nifData = converted.OutputData;
            nif = NifParser.Parse(nifData);
            if (nif == null)
            {
                Log.Warn("NIF re-parse failed after BE->LE conversion: {0}", bsaPath);
                return null;
            }
        }

        // Oblivion's Xbox 360 disc keeps its skinned models in a form of its own, little-endian like the PC's.
        if (!NifOblivionXboxSkinExpander.TryExpand(ref nifData, ref nif, out var refusal))
        {
            Log.Warn("{0}: {1}", bsaPath, refusal);
            return null;
        }

        return (nifData, nif);
    }

    /// <summary>
    ///     Returns the strict EGT document for a requested path, reading it once per cache through
    ///     <see cref="EgtRenderSource.Read" />. Null when no archive in the set supplies the path (a warning is logged
    ///     once, as before). A path that resolves but fails strict validation throws <see cref="InvalidDataException" />
    ///     on every call, naming the path, the archive and the reason, so the actor fails visibly instead of drawing an
    ///     untinted face, ear or body; each refusal is also logged, for callers that skip a failed actor.
    /// </summary>
    internal static EgtDocument? LoadAndCacheEgt(
        string egtPath,
        MeshArchiveSet meshArchives,
        Dictionary<string, EgtRenderSource> egtCache)
    {
        if (!egtCache.TryGetValue(egtPath, out var source))
        {
            source = EgtRenderSource.Read(egtPath, meshArchives);
            egtCache[egtPath] = source;
            if (source.Status == EgtRenderSourceStatus.Missing)
            {
                Log.Warn("EGT not found in BSA: {0}", egtPath);
            }
            else if (source.Document is { } document)
            {
                Log.Debug("EGT '{0}' read from {1}: {2}x{3}, {4} sym + {5} asym morphs, SHA-256 {6}",
                    egtPath, source.SourceLocator, document.Cols, document.Rows, document.SymmetricMorphs.Length,
                    document.AsymmetricMorphs.Length, document.SourceHash);
            }
        }

        if (source.Status == EgtRenderSourceStatus.Rejected)
        {
            Log.Error("EGT refused by the strict reader: {0} from {1}: {2}",
                egtPath, source.SourceLocator, source.Failure);
        }

        return source.RequireDocument();
    }

    internal static TriParser? LoadTriFromBsa(string bsaPath, MeshArchiveSet meshArchives)
    {
        if (!meshArchives.TryExtractFile(bsaPath, out var data, out _))
        {
            Log.Warn("TRI not found in BSA: {0}", bsaPath);
            return null;
        }

        if (data.Length == 0)
        {
            Log.Warn("TRI extracted but empty (0 bytes): {0}", bsaPath);
            return null;
        }

        return TriParser.Parse(data);
    }

    /// <summary>
    ///     Loads an EGM through the cache and applies its FaceGen morph in place to the model's largest submesh.
    ///     A missing EGM leaves the model unmorphed; a refused one throws (see <see cref="LoadAndCacheEgm" />).
    /// </summary>
    internal static void LoadAndApplyEgm(
        string egmPath,
        NifRenderableModel model,
        float[]? symCoeffs, float[]? asymCoeffs,
        MeshArchiveSet meshArchives,
        Dictionary<string, EgmRenderSource> egmCache,
        bool recalculateNormals = true)
    {
        var egm = LoadAndCacheEgm(egmPath, meshArchives, egmCache);
        if (egm != null)
        {
            Log.Debug("EGM '{0}': {1} sym + {2} asym morphs, {3} vertices",
                egmPath, egm.SymmetricModes.Count, egm.AsymmetricModes.Count, egm.VertexCount);
            FaceGenMeshMorpher.Apply(model, egm, symCoeffs, asymCoeffs, recalculateNormals);
        }
    }

    /// <summary>
    ///     Returns the strict EGM document for a requested path, reading it once per cache through
    ///     <see cref="EgmRenderSource.Read" />. Null when no archive in the set supplies the path (a warning is logged
    ///     once, as before). A path that resolves but fails strict validation throws <see cref="InvalidDataException" />
    ///     on every call, naming the path, the archive and the reason, so the actor fails visibly instead of rendering
    ///     unmorphed; each refusal is also logged, for callers that skip a failed actor.
    /// </summary>
    internal static EgmDocument? LoadAndCacheEgm(
        string egmPath,
        MeshArchiveSet meshArchives,
        Dictionary<string, EgmRenderSource> egmCache)
    {
        if (!egmCache.TryGetValue(egmPath, out var source))
        {
            source = EgmRenderSource.Read(egmPath, meshArchives);
            egmCache[egmPath] = source;
            if (source.Status == EgmRenderSourceStatus.Missing)
            {
                Log.Warn("EGM not found in BSA: {0}", egmPath);
            }
            else if (source.Document is { } document)
            {
                Log.Debug("EGM '{0}' read from {1}: basis {2}, {3} vertices, SHA-256 {4}",
                    egmPath, source.SourceLocator, document.BasisKey, document.VertexCount, document.SourceHash);
            }
        }

        if (source.Status == EgmRenderSourceStatus.Rejected)
        {
            Log.Error("EGM refused by the strict reader: {0} from {1}: {2}",
                egmPath, source.SourceLocator, source.Failure);
        }

        return source.RequireDocument();
    }

    /// <summary>
    ///     Loads a body EGT through <see cref="LoadAndCacheEgt" />, morphs the base texture using FaceGen texture
    ///     coefficients, and injects the result into the texture resolver under a unique per-NPC key.
    ///     Returns the injected key, or null when the EGT or the base texture is missing or the morph returns nothing;
    ///     a refused EGT throws. The recipe is the actor's game recipe: Fallout 3 and New Vegas cap body EGTs at the
    ///     same 30 morphs as the head (body_tint_decompiled.txt:1227).
    /// </summary>
    internal static string? ApplyBodyEgtMorph(
        string egtPath,
        string baseTexturePath,
        float[] textureCoeffs,
        FaceGenEngineTextureRecipe recipe,
        uint npcFormId,
        string partLabel,
        string? renderVariantLabel,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgtRenderSource> egtCache)
    {
        var egt = LoadAndCacheEgt(egtPath, meshArchives, egtCache);
        if (egt == null)
            return null;

        var baseTexture = textureResolver.GetTexture(baseTexturePath);
        if (baseTexture == null)
        {
            Log.Warn("Base body texture not found for EGT morph: {0}", baseTexturePath);
            return null;
        }

        var morphed = FaceGenTextureMorpher.Apply(baseTexture, egt, textureCoeffs, recipe);
        if (morphed == null)
        {
            Log.Warn("Body EGT morph returned null for NPC 0x{0:X8} (part: {1})", npcFormId, partLabel);
            return null;
        }

        var morphedKey = NpcTextureHelpers.BuildNpcBodyEgtTextureKey(npcFormId, partLabel, renderVariantLabel);
        textureResolver.InjectTexture(morphedKey, morphed,
            new($"FaceGen EGT ({recipe.Describe()})", [baseTexturePath, egtPath], true,
                [new(baseTexturePath, [.. baseTexture.AssetReadReceipts])]));
        Log.Debug("Body EGT morph applied: NPC 0x{0:X8} {1} -> {2}", npcFormId, partLabel, egtPath);
        return morphedKey;
    }

    internal static NifRenderableModel DeepCloneModel(NifRenderableModel source)
    {
        var clone = new NifRenderableModel
        {
            MinX = source.MinX,
            MinY = source.MinY,
            MinZ = source.MinZ,
            MaxX = source.MaxX,
            MaxY = source.MaxY,
            MaxZ = source.MaxZ,
            WasSkinned = source.WasSkinned,
            ContainsParticleSource = source.ContainsParticleSource
        };

        foreach (var sub in source.Submeshes)
        {
            clone.Submeshes.Add(RenderableSubmeshCloner.DeepClone(sub));
        }

        return clone;
    }
}
