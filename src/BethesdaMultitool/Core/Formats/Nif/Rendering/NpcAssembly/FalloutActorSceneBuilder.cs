using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Scene;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Textures;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
/// Composes the authored Fallout 4/Fallout 76 bind pose for the native viewer and thumbnails. It does not
/// produce an editable skin or an inferred idle animation and is not the actor export route.
/// </summary>
internal static class FalloutActorSceneBuilder
{
    internal static BethesdaViewerScene? Build(NpcAppearance appearance, NpcCompositionOptions options,
        MeshArchiveSet meshArchives, NifTextureResolver textures, IReadOnlyList<string> textureSourcePaths,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (appearance.Game is not (BethesdaGame.Fallout4 or BethesdaGame.Fallout76))
        {
            throw new ArgumentException("The actor is not a supported modern Fallout source.", nameof(appearance));
        }
        if (appearance.SourcePreparationIssues.Count != 0)
        {
            throw new NotSupportedException(string.Join("; ", appearance.SourcePreparationIssues));
        }
        if (!string.IsNullOrWhiteSpace(options.AnimOverride))
        {
            throw new NotSupportedException("Fallout actor preview currently represents the authored bind pose only.");
        }
        if (string.IsNullOrWhiteSpace(appearance.SkeletonNifPath) ||
            string.IsNullOrWhiteSpace(appearance.FaceGenNifPath))
        {
            throw new NotSupportedException("Fallout actor preview requires the race skeleton and baked FaceGen mesh.");
        }
        var skeleton = Load(appearance.SkeletonNifPath, appearance.Game, meshArchives);
        var extractedSkeleton = NifExportExtractor.Extract(skeleton.Data, skeleton.Info);
        var scene = new GlbScene();
        var (byName, _) = NifExportSceneBuilder.AddNodes(scene, extractedSkeleton.Nodes);
        if (byName.Count == 0)
        {
            throw new NotSupportedException("The Fallout race skeleton has no named bones.");
        }
        var excludedHeadShapes = options.IncludeHair ? null : Fallout4ActorHair.PartNames(appearance, ownOnly: true);
        var headwear = options.HeadOnly || !options.IncludeEquipment ? null : Fallout4ActorHeadwear.Create(appearance);
        if (headwear?.HidesHead != true)
        {
            AddAsset(scene, appearance.FaceGenNifPath, null, byName, meshArchives, textures, excludedHeadShapes,
                appearance.Game, token, headwear);
        }
        if (!options.IncludeHair)
        {
            // The head need not hold the race's standard hair, so its absence is no fault.
            var standard = Fallout4ActorHair.PartNames(appearance);
            scene.MeshParts.RemoveAll(part => part.Name is not null && standard.Contains(part.Name));
        }
        foreach (var part in scene.MeshParts)
        {
            if (appearance.Game == BethesdaGame.Fallout4)
            {
                Fallout4ActorHair.Apply(part.Submesh, appearance);
            }
        }
        if (!options.HeadOnly)
        {
            foreach (var part in FalloutActorParts.Select(appearance, options.IncludeEquipment))
            {
                token.ThrowIfCancellationRequested();
                AddAsset(scene, part.MeshPath, part, byName, meshArchives, textures, null, appearance.Game, token);
            }
        }
        foreach (var part in scene.MeshParts)
        {
            Fallout4ActorSkinTint.Apply(part.Submesh, appearance);
        }
        scene.AssetUses = SceneAssetUses.WithMeshes(appearance.AssetUses, scene.MeshParts.Select(static part => part.Submesh));
        scene.AssetUses = SceneAssetUses.WithGeneratedInputs(scene.AssetUses, textures);
        return scene.MeshParts.Count == 0 ? null : BethesdaViewerSceneGlbAdapter.FromGlbScene(
            scene, appearance.EditorId ?? $"NPC_{appearance.NpcFormId:X8}",
            BethesdaViewerScenePurpose.NpcAppearance, game: appearance.Game,
            textureSourcePaths: textureSourcePaths);
    }

    private static void AddAsset(GlbScene scene, string path, EquippedItem? source,
        IReadOnlyDictionary<string, int> canonical, MeshArchiveSet meshes,
        NifTextureResolver textures, HashSet<string>? excludedShapes, BethesdaGame game, CancellationToken token,
        Fallout4ActorHeadwear? headwear = null)
    {
        token.ThrowIfCancellationRequested();
        var raw = Load(path, game, meshes);
        var extracted = NifExportExtractor.Extract(raw.Data, raw.Info,
            storedActorBindPose: game == BethesdaGame.Fallout76);
        var worlds = FalloutActorSkeleton.AddSourceNodes(scene, extracted.Nodes, canonical, path, token);
        if (excludedShapes is not null && excludedShapes.Any(name =>
                !extracted.MeshParts.Any(part => string.Equals(part.Name, name, StringComparison.Ordinal))))
        {
            throw new NotSupportedException("The baked Fallout head does not expose every selected hair part by its original identity.");
        }
        var materialModel = NifGeometryExtractor.Extract(raw.Data, raw.Info, textures, skipSkinning: true,
                materialSwaps: source?.FalloutArmature?.MaterialSwap)
            ?? throw new InvalidDataException($"Fallout actor mesh has no renderable material geometry: {path}");
        var texture = source?.FalloutArmature?.TextureSet;
        var skinTextures = game == BethesdaGame.Fallout4 && texture is not null
            ? Fallout4ActorSkinTexture.Read(texture, textures)
            : null;
        if (skinTextures is null && !string.IsNullOrWhiteSpace(texture?.MaterialPath))
        {
            // Reuse the normal material reader before it produces draw state; replacing texture
            // strings alone would retain the old material's alpha, culling and lighting settings.
            var swaps = MaterialSwapTable.Create(materialModel.Submeshes
                .Select(static mesh => mesh.ShaderMetadata?.MaterialPath)
                .Where(static material => !string.IsNullOrWhiteSpace(material))
                .Select(material => new MaterialSwapPair(NifTexturePathUtility.Normalize(material!), texture.MaterialPath)));
            if (swaps is null || textures.TryGetMaterial(texture.MaterialPath) is null)
            {
                throw new NotSupportedException($"Cannot apply Fallout skin material '{texture.MaterialPath}'.");
            }
            materialModel = NifGeometryExtractor.Extract(raw.Data, raw.Info, textures,
                skipSkinning: true, materialSwaps: swaps)
                ?? throw new InvalidDataException("Fallout skin material extraction failed.");
        }
        var asset = new GlbScene();
        foreach (var part in extracted.MeshParts)
        {
            token.ThrowIfCancellationRequested();
            if (excludedShapes?.Contains(part.Name) == true)
            {
                continue;
            }
            var skin = game == BethesdaGame.Fallout4
                ? Fallout4ActorSkin.Read(raw.Data, raw.Info, part.Submesh.SourceBlockIndex, token)
                : part.Skin;
            if (skin is null)
            {
                var mesh = RenderableSubmeshCloner.DeepClone(part.Submesh);
                mesh.SourceNifPath = path;
                NpcRenderHelpers.TransformSubmesh(mesh, part.ShapeWorldTransform);
                mesh.LocalBounds = null;
                asset.MeshParts.Add(new GlbMeshPart { Name = part.Name, Submesh = mesh });
            }
            else
            {
                var mesh = RenderableSubmeshCloner.DeepClone(part.Submesh);
                mesh.SourceNifPath = path;
                FalloutActorBindPose.Bake(mesh, skin, worlds, token);
                asset.MeshParts.Add(new GlbMeshPart { Name = part.Name, Submesh = mesh });
            }
        }
        if (asset.MeshParts.Count == 0)
        {
            throw new InvalidDataException($"Fallout actor source has no supported geometry: {path}");
        }
        foreach (var mesh in materialModel.Submeshes.Where(static mesh => !mesh.HasSwapGradientMapV))
        {
            mesh.GradientMapV = source?.FalloutArmature?.ColorRemappingIndex ?? mesh.GradientMapV;
        }
        // Material indices are scoped to one NIF. Applying this after merging would collide with
        // identical block numbers in the head, body and outfit files.
        NifExportSceneBuilder.ApplyModernMaterialState(asset, materialModel);
        foreach (var part in asset.MeshParts)
        {
            if (skinTextures is not null)
            {
                Fallout4ActorSkinTexture.Apply(part.Submesh, skinTextures);
            }
            else if (texture is not null && string.IsNullOrWhiteSpace(texture.MaterialPath))
            {
                var selected = Fallout76ActorMaterial.ApplyInlineSkin(part.Submesh, texture);
                scene.MeshParts.Add(new GlbMeshPart
                {
                    Name = part.Name, NodeIndex = part.NodeIndex, Submesh = selected,
                    Skin = part.Skin, FollowBoneName = part.FollowBoneName
                });
                continue;
            }
            if (headwear is null)
            {
                scene.MeshParts.Add(part);
            }
            else if (headwear.Show(part.Submesh, part.Name, raw.Data, raw.Info) is { } visible)
            {
                // Only now: the material model above finds its shapes by their full triangle count.
                scene.MeshParts.Add(new GlbMeshPart
                {
                    Name = part.Name,
                    NodeIndex = part.NodeIndex,
                    Submesh = visible,
                    Skin = part.Skin,
                    FollowBoneName = part.FollowBoneName
                });
            }
        }
    }

    private static (byte[] Data, NifInfo Info) Load(string path, BethesdaGame game, MeshArchiveSet meshes)
    {
        var source = NpcMeshHelpers.LoadNifRawFromBsa(path, meshes)
            ?? throw new InvalidDataException($"Required Fallout actor source is unavailable: {path}");
        var expectedVersion = game == BethesdaGame.Fallout4 ? 130u : 155u;
        if (source.Info.BsVersion != expectedVersion)
        {
            throw new NotSupportedException($"{game} actor source is not a BS{expectedVersion} NIF: {path}");
        }
        return source;
    }
}
