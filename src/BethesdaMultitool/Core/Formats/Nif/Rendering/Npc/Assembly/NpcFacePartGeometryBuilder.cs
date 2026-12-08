using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.FaceGen;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assets;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>
///     Builds the race face parts (ears, mouth, lower and upper teeth, tongue) for both head assemblers: the CLI
///     model (<c>NpcHeadPartAttacher.AttachRaceFaceParts</c>) and the GLB and viewer scene
///     (<c>NpcExportHeadAssembler</c>).
///     <para>
///         Fallout 3 and New Vegas follow BSFaceGenManager::CreateFaceGenHead. A part is built only when the RACE
///         names both its model (MODL) and its texture (ICON), and its slot 0 texture is the ICON under
///         <c>textures\</c> (facegen_shader_binding_decompiled_pdb_xenon.txt:2271-2295, 2447-2458). The EGM delta is
///         added in the geometry-data frame, so the NIF root rotation (about 90 degrees on every human mouth, teeth
///         and tongue mesh) is compensated before the morph and the head attachment follows with no second
///         compensation, the order <c>NpcExportHeadAssembler.AddEyes</c> already uses. The engine adds no offset of
///         its own. The teeth take the engine's shared alpha property (<see cref="FalloutFacePartAlphaPolicy" />).
///     </para>
///     <para>
///         Every other game keeps the order BMT used before: the EGM in the root-rotated frame, the inward mouth
///         inset, then the head attachment that compensates the rotated root.
///     </para>
/// </summary>
internal static class NpcFacePartGeometryBuilder
{
    private const string HeadBoneName = "Bip01 Head";

    /// <summary>The legacy inward mouth inset per unit of mean absolute symmetric FaceGen coefficient.</summary>
    private const float LegacyMouthInsetPerCoefficient = 0.15f;

    /// <summary>Mean absolute coefficient below which the legacy inset is not applied.</summary>
    private const float LegacyMouthInsetMinimumMagnitude = 0.01f;

    /// <summary>
    ///     Lists the race face parts the actor names, in assembly order: ears, mouth, lower teeth, upper teeth,
    ///     tongue. A part without a NIF path (an empty RACE MODL) is left out. On Fallout 3 and New Vegas the ears
    ///     carry their INDX 1 ICON like the other parts, which the appearance factory does not replace with the head
    ///     texture for those games.
    /// </summary>
    /// <param name="npc">The resolved actor appearance.</param>
    /// <returns>The parts to build, each with its RACE texture when the game textures parts from the RACE.</returns>
    internal static IReadOnlyList<NpcFacePartSource> EnumerateParts(NpcAppearance npc)
    {
        ArgumentNullException.ThrowIfNull(npc);
        var engineRules = UsesEngineFacePartRules(npc.Game);
        var parts = new List<NpcFacePartSource>(5);
        Add(NpcFacePartKind.Ears, npc.EarNifPath, npc.EarTexturePath);
        Add(NpcFacePartKind.Mouth, npc.MouthNifPath, npc.MouthTexturePath);
        Add(NpcFacePartKind.LowerTeeth, npc.LowerTeethNifPath, npc.LowerTeethTexturePath);
        Add(NpcFacePartKind.UpperTeeth, npc.UpperTeethNifPath, npc.UpperTeethTexturePath);
        Add(NpcFacePartKind.Tongue, npc.TongueNifPath, npc.TongueTexturePath);
        return parts;

        void Add(NpcFacePartKind kind, string? nifPath, string? raceTexturePath)
        {
            if (nifPath != null)
            {
                parts.Add(new NpcFacePartSource(kind, nifPath, engineRules ? raceTexturePath : null));
            }
        }
    }

    /// <summary>
    ///     Extracts, morphs, places, welds and textures one race face part. The returned model is not yet in any
    ///     scene: the caller captures it for speech and adds it, and must not move its vertices afterwards.
    /// </summary>
    /// <param name="npc">The resolved actor appearance.</param>
    /// <param name="source">The part, from <see cref="EnumerateParts" />.</param>
    /// <param name="usedBaseRaceMesh">True when the head is the race base mesh, so FaceGen morphs apply.</param>
    /// <param name="meshArchives">The archives the NIF and its EGM are read from.</param>
    /// <param name="textureResolver">The resolver the NIF's textures are bound through.</param>
    /// <param name="egmCache">The per-path EGM cache shared with the rest of the head.</param>
    /// <param name="effectiveEarTexturePath">The composed Oblivion ear texture, when one was made.</param>
    /// <param name="attachmentBoneTransforms">The skeleton bones; the part follows its <c>Bip01 Head</c>.</param>
    /// <param name="bonelessAttachmentTransform">The head attachment for parts without their own head bone.</param>
    /// <returns>The built part, or the reason it was not built.</returns>
    internal static NpcFacePartGeometry Build(
        NpcAppearance npc,
        NpcFacePartSource source,
        bool usedBaseRaceMesh,
        MeshArchiveSet meshArchives,
        NifTextureResolver textureResolver,
        Dictionary<string, EgmRenderSource> egmCache,
        string? effectiveEarTexturePath,
        Dictionary<string, Matrix4x4>? attachmentBoneTransforms,
        Matrix4x4? bonelessAttachmentTransform)
    {
        ArgumentNullException.ThrowIfNull(npc);
        ArgumentNullException.ThrowIfNull(meshArchives);
        ArgumentNullException.ThrowIfNull(textureResolver);
        ArgumentNullException.ThrowIfNull(egmCache);

        var engineRules = UsesEngineFacePartRules(npc.Game);
        if (engineRules && source.RaceTexturePath == null)
        {
            return new NpcFacePartGeometry { Source = source, Status = NpcFacePartBuildStatus.NoRaceTexture };
        }

        var raw = NpcMeshHelpers.LoadNifRawFromBsa(source.NifPath, meshArchives);
        if (raw == null)
        {
            return new NpcFacePartGeometry { Source = source, Status = NpcFacePartBuildStatus.NifUnavailable };
        }

        var (nifData, nifInfo) = raw.Value;
        var model = NifGeometryExtractor.Extract(nifData, nifInfo, textureResolver);
        if (model == null || !model.HasGeometry)
        {
            return new NpcFacePartGeometry { Source = source, Status = NpcFacePartBuildStatus.NoGeometry };
        }

        Action<NifRenderableModel>? applyEgm = null;
        if (usedBaseRaceMesh &&
            (npc.FaceGenSymmetricCoeffs != null || npc.FaceGenAsymmetricCoeffs != null))
        {
            var egmPath = Path.ChangeExtension(source.NifPath, ".egm");
            applyEgm = target => NpcMeshHelpers.LoadAndApplyEgm(
                egmPath,
                target,
                npc.FaceGenSymmetricCoeffs,
                npc.FaceGenAsymmetricCoeffs,
                meshArchives,
                egmCache,
                false);
        }

        Matrix4x4? headBone = attachmentBoneTransforms != null &&
                              attachmentBoneTransforms.TryGetValue(HeadBoneName, out var bone)
            ? bone
            : null;
        IReadOnlyList<Matrix4x4> appliedTransforms;
        if (engineRules)
        {
            appliedTransforms = PlaceInEngineOrder(
                model,
                nifData,
                nifInfo,
                source.NifPath,
                applyEgm,
                headBone,
                bonelessAttachmentTransform);
        }
        else
        {
            var legacyInset = usedBaseRaceMesh && npc.FaceGenSymmetricCoeffs != null &&
                              IsLegacyMouthPart(source.NifPath)
                ? npc.FaceGenSymmetricCoeffs
                : null;
            appliedTransforms = PlaceInLegacyOrder(
                model,
                nifData,
                nifInfo,
                source.NifPath,
                applyEgm,
                legacyInset,
                headBone,
                bonelessAttachmentTransform);
        }

        foreach (var submesh in model.Submeshes)
        {
            if (submesh.Normals != null)
            {
                FaceGenMeshMorpher.WeldSeamNormals(submesh.Positions, submesh.Normals);
            }

            ApplyMaterial(npc, source, submesh, textureResolver, effectiveEarTexturePath);
        }

        return new NpcFacePartGeometry
        {
            Source = source,
            Status = NpcFacePartBuildStatus.Built,
            NifData = nifData,
            NifInfo = nifInfo,
            Model = model,
            AppliedTransforms = appliedTransforms
        };
    }

    /// <summary>
    ///     Places an extracted Fallout 3 or New Vegas face part the way the engine does. A part without its own
    ///     <c>Bip01 Head</c> first has its root rotation undone, so its vertices are back in the geometry-data frame
    ///     the EGM was authored in; then the morph runs; then the head attachment, with no second root compensation.
    ///     A part with its own head bone keeps the authored-bone correction and is not root compensated.
    /// </summary>
    /// <param name="model">The model extracted from <paramref name="nifData" />; modified in place.</param>
    /// <param name="nifData">The raw NIF bytes.</param>
    /// <param name="nifInfo">The parsed NIF.</param>
    /// <param name="label">The part path, for logs.</param>
    /// <param name="applyEgm">The FaceGen geometry morph, or null when no morph applies.</param>
    /// <param name="headBoneTransform">The skeleton's head bone, or null when there is no skeleton.</param>
    /// <param name="bonelessAttachmentTransform">The head attachment for parts without a head bone.</param>
    /// <returns>The transforms applied to the model, in order, for ActorSpeechSceneCapture.CaptureRigid.</returns>
    internal static IReadOnlyList<Matrix4x4> PlaceInEngineOrder(
        NifRenderableModel model,
        byte[] nifData,
        NifInfo nifInfo,
        string label,
        Action<NifRenderableModel>? applyEgm,
        Matrix4x4? headBoneTransform,
        Matrix4x4? bonelessAttachmentTransform)
    {
        ArgumentNullException.ThrowIfNull(model);
        var applied = new List<Matrix4x4>(2);
        var hasOwnHeadBone = NifGeometryExtractor.ExtractNamedBoneTransforms(nifData, nifInfo)
            .ContainsKey(HeadBoneName);
        var rootCompensated = false;
        if (!hasOwnHeadBone &&
            NpcRenderHelpers.TryGetRootRotationCompensation(nifData, nifInfo, out var rootCompensation))
        {
            NpcRenderHelpers.TransformModel(model, rootCompensation);
            applied.Add(rootCompensation);
            rootCompensated = true;
        }

        applyEgm?.Invoke(model);

        if (headBoneTransform is { } headBone)
        {
            NpcRenderHelpers.ApplyHeadBoneCorrection(
                model,
                nifData,
                nifInfo,
                headBone,
                bonelessAttachmentTransform,
                label,
                rootCompensated
                    ? NpcRenderHelpers.HeadAttachmentRootPolicy.RootCompensatedByCaller
                    : NpcRenderHelpers.HeadAttachmentRootPolicy.CompensateRotatedRoot,
                applied.Add);
        }

        return applied;
    }

    /// <summary>
    ///     The placement BMT used before for every game, kept for every game but Fallout 3 and New Vegas: the morph in
    ///     the root-rotated frame, the inward mouth inset, then the head attachment that compensates the rotated root.
    /// </summary>
    private static IReadOnlyList<Matrix4x4> PlaceInLegacyOrder(
        NifRenderableModel model,
        byte[] nifData,
        NifInfo nifInfo,
        string label,
        Action<NifRenderableModel>? applyEgm,
        float[]? legacyInsetCoefficients,
        Matrix4x4? headBoneTransform,
        Matrix4x4? bonelessAttachmentTransform)
    {
        var applied = new List<Matrix4x4>(1);
        applyEgm?.Invoke(model);
        if (legacyInsetCoefficients != null)
        {
            ApplyLegacyMouthInset(model, legacyInsetCoefficients);
        }

        if (headBoneTransform is { } headBone)
        {
            NpcRenderHelpers.ApplyHeadBoneCorrection(
                model,
                nifData,
                nifInfo,
                headBone,
                bonelessAttachmentTransform,
                label,
                NpcRenderHelpers.HeadAttachmentRootPolicy.CompensateRotatedRoot,
                applied.Add);
        }

        return applied;
    }

    /// <summary>
    ///     The legacy inward offset of mouth, teeth and tongue: negative Y in the root-rotated frame, 0.15 per unit of
    ///     mean absolute symmetric coefficient. It is not an engine behavior; it stays only where the legacy order
    ///     stays.
    /// </summary>
    private static void ApplyLegacyMouthInset(NifRenderableModel model, float[] symmetricCoefficients)
    {
        var magnitude = MeanAbsolute(symmetricCoefficients);
        if (magnitude <= LegacyMouthInsetMinimumMagnitude)
        {
            return;
        }

        var yOffset = -magnitude * LegacyMouthInsetPerCoefficient;
        foreach (var submesh in model.Submeshes)
        {
            for (var i = 1; i < submesh.Positions.Length; i += 3)
            {
                submesh.Positions[i] += yOffset;
            }
        }
    }

    private static bool IsLegacyMouthPart(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.Contains("mouth", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("teeth", StringComparison.OrdinalIgnoreCase) ||
               name.Contains("tongue", StringComparison.OrdinalIgnoreCase);
    }

    private static float MeanAbsolute(float[] coefficients)
    {
        if (coefficients.Length == 0)
        {
            return 0f;
        }

        var sum = 0f;
        foreach (var coefficient in coefficients)
        {
            sum += MathF.Abs(coefficient);
        }

        return sum / coefficients.Length;
    }

    private static void ApplyMaterial(
        NpcAppearance npc,
        NpcFacePartSource source,
        RenderableSubmesh submesh,
        NifTextureResolver textureResolver,
        string? effectiveEarTexturePath)
    {
        if (source.Kind == NpcFacePartKind.Ears)
        {
            if (npc.Game == BethesdaGame.Oblivion)
            {
                _ = OblivionNpcFacePartMaterialResolver.ApplyClassicSkin2000(
                    submesh,
                    textureResolver,
                    npc.EarTexturePath,
                    effectiveEarTexturePath);
            }
            else if ((effectiveEarTexturePath ?? npc.EarTexturePath) is { } earTexturePath)
            {
                // Fallout 3 and New Vegas: the ICON with the default FaceGenMap1 tile baked in by
                // NpcEarTextureComposer. Other games: the planner leaves the ear texture as it is.
                submesh.DiffuseTexturePath = earTexturePath;
            }

            return;
        }

        if (source.RaceTexturePath != null)
        {
            submesh.DiffuseTexturePath = source.RaceTexturePath;
        }

        if (FalloutFacePartAlphaPolicy.AppliesTo(npc.Game, source.Kind))
        {
            FalloutFacePartAlphaPolicy.Apply(submesh);
        }
    }

    private static bool UsesEngineFacePartRules(BethesdaGame game)
    {
        return game is BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas;
    }
}
