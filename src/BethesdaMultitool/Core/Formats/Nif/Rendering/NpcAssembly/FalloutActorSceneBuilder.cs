using System.Numerics;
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
/// Composes a Fallout 4/Fallout 76 person for the native viewer and thumbnails, standing in the first frame of the
/// body subgraph's idle where it can be read, else in the authored bind pose. It does not produce an editable skin
/// or a playing animation and is not the actor export route.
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
        if (string.IsNullOrWhiteSpace(appearance.SkeletonNifPath))
        {
            throw new NotSupportedException("Fallout actor preview requires the race skeleton.");
        }
        // No FaceGen path: the race has no FaceGen head, and the body is all skin and clothes.
        var facePath = string.IsNullOrWhiteSpace(appearance.FaceGenNifPath) ? null : appearance.FaceGenNifPath;
        if (facePath is null && options.HeadOnly)
        {
            throw new NotSupportedException("The race has no FaceGen head to show alone.");
        }
        var skeleton = Load(appearance.SkeletonNifPath, appearance.Game, meshArchives);
        var extractedSkeleton = NifExportExtractor.Extract(skeleton.Data, skeleton.Info);
        var scene = new GlbScene();
        var (byName, _) = NifExportSceneBuilder.AddNodes(scene, extractedSkeleton.Nodes);
        if (byName.Count == 0)
        {
            throw new NotSupportedException("The Fallout race skeleton has no named bones.");
        }
        // Before any model: each one is skinned to the bones as they stand now.
        var rest = options.BindPose || options.HeadOnly
            ? null : FalloutActorStandingPose.Apply(scene, byName, appearance, meshArchives, token);
        var excludedHeadShapes = options.IncludeHair ? null : Fallout4ActorHair.PartNames(appearance, ownOnly: true);
        var headwear = options.HeadOnly || !options.IncludeEquipment ? null : Fallout4ActorHeadwear.Create(appearance);
        if (facePath is not null && headwear?.HidesHead != true)
        {
            AddAsset(scene, facePath, null, byName, meshArchives, textures, excludedHeadShapes,
                appearance.Game, token, headwear, rest: rest);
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
        var face = options.HeadOnly ? null : Fallout4FaceBones.Create(appearance, meshArchives);
        if (!options.HeadOnly)
        {
            foreach (var part in FalloutActorParts.Select(appearance, options.IncludeEquipment))
            {
                token.ThrowIfCancellationRequested();
                AddAsset(scene, part.MeshPath, part, byName, meshArchives, textures, null, appearance.Game, token,
                    face: face, rest: rest);
            }
        }
        foreach (var part in scene.MeshParts)
        {
            Fallout4ActorSkinTint.Apply(part.Submesh, appearance);
        }
        var uses = face is null ? appearance.AssetUses : SceneAssetUses.WithFittedModels(appearance.AssetUses, face.Fitted);
        scene.AssetUses = SceneAssetUses.WithMeshes(uses, scene.MeshParts.Select(static part => part.Submesh));
        scene.AssetUses = SceneAssetUses.WithGeneratedInputs(scene.AssetUses, textures);
        return scene.MeshParts.Count == 0 ? null : BethesdaViewerSceneGlbAdapter.FromGlbScene(
            scene, appearance.EditorId ?? $"NPC_{appearance.NpcFormId:X8}",
            BethesdaViewerScenePurpose.NpcAppearance, game: appearance.Game,
            textureSourcePaths: textureSourcePaths);
    }

    private static void AddAsset(GlbScene scene, string path, EquippedItem? source,
        IReadOnlyDictionary<string, int> canonical, MeshArchiveSet meshes,
        NifTextureResolver textures, HashSet<string>? excludedShapes, BethesdaGame game, CancellationToken token,
        Fallout4ActorHeadwear? headwear = null, Fallout4FaceBones? face = null,
        IReadOnlyDictionary<string, Matrix4x4>? rest = null)
    {
        token.ThrowIfCancellationRequested();
        path = face?.ModelFor(path) ?? path;
        var raw = Load(path, game, meshes);
        var extracted = NifExportExtractor.Extract(raw.Data, raw.Info,
            storedActorBindPose: game == BethesdaGame.Fallout76);
        var bones = face?.Place(extracted.Nodes) ?? extracted.Nodes;
        var worlds = FalloutActorSkeleton.AddSourceNodes(scene, bones, canonical, path, token);
        if (excludedShapes is not null && excludedShapes.Any(name =>
                !extracted.MeshParts.Any(part => string.Equals(part.Name, name, StringComparison.Ordinal))))
        {
            throw new NotSupportedException("The baked Fallout head does not expose every selected hair part by its original identity.");
        }
        var materialModel = NifGeometryExtractor.Extract(raw.Data, raw.Info, textures, skipSkinning: true,
                materialSwaps: source?.FalloutArmature?.MaterialSwap);
        if (materialModel is null)
        {
            // A worn piece may be empty by itself, such as a power armor helmet (ArmorPAHead.nif), whose look its
            // object modifications give; those are not applied.
            throw source is not null
                ? new NotSupportedException($"The worn piece {path} has no shapes of its own; object modifications are not applied.")
                : new InvalidDataException($"Fallout actor mesh has no renderable material geometry: {path}");
        }
        var texture = source?.FalloutArmature?.TextureSet;
        IReadOnlyList<string?>? skinTextures = null;
        if (texture is not null)
        {
            skinTextures = game == BethesdaGame.Fallout4
                ? Fallout4ActorSkinTexture.Read(texture, textures)
                : Fallout76ActorSkinTexture.Read(texture, textures);
        }
        var asset = new GlbScene();
        // By position: the material state below replaces each part with a new one in its place.
        var skinned = new List<bool>();
        var parts = new List<(NifExportExtractor.ExtractedMeshPart Part, NifExportExtractor.ExtractedSkinBinding? Skin)>();
        foreach (var part in extracted.MeshParts)
        {
            token.ThrowIfCancellationRequested();
            if (excludedShapes?.Contains(part.Name) == true)
            {
                continue;
            }
            parts.Add((part, game == BethesdaGame.Fallout4
                ? Fallout4ActorSkin.Read(raw.Data, raw.Info, part.Submesh.SourceBlockIndex, token)
                : part.Skin));
        }
        if (rest is not null)
        {
            var held = new List<string>();
            worlds = FalloutLooseBones.Carry(worlds, FalloutLooseBones.Find(bones, canonical),
                parts.Select(static item => item.Skin).OfType<NifExportExtractor.ExtractedSkinBinding>(), rest, held);
            if (held.Count != 0)
            {
                scene.SourceNotes.Add($"{held.Count} loose bones of {path} share no weight with the skeleton and keep its rest pose.");
            }
            worlds = FalloutClothBones.Place(raw.Data, raw.Info, worlds, path, scene.SourceNotes, token);
        }
        foreach (var (part, skin) in parts)
        {
            token.ThrowIfCancellationRequested();
            if (skin is null)
            {
                var mesh = RenderableSubmeshCloner.DeepClone(part.Submesh);
                mesh.SourceNifPath = path;
                NpcRenderHelpers.TransformSubmesh(mesh, part.ShapeWorldTransform);
                mesh.LocalBounds = null;
                asset.MeshParts.Add(new GlbMeshPart { Name = part.Name, Submesh = mesh });
                skinned.Add(false);
            }
            else
            {
                var mesh = RenderableSubmeshCloner.DeepClone(part.Submesh);
                mesh.SourceNifPath = path;
                FalloutActorBindPose.Bake(mesh, skin, worlds, token);
                asset.MeshParts.Add(new GlbMeshPart { Name = part.Name, Submesh = mesh });
                skinned.Add(true);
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
        for (var index = 0; index < asset.MeshParts.Count; index++)
        {
            var part = asset.MeshParts[index];
            var surface = part.Submesh;
            if (skinTextures is not null && game == BethesdaGame.Fallout4)
            {
                Fallout4ActorSkinTexture.Apply(surface, skinTextures);
            }
            else if (skinTextures is not null)
            {
                surface = Fallout76ActorSkinTexture.Apply(surface, skinTextures);
            }
            // Only now: the material model above finds its shapes by their full triangle count.
            RenderableSubmesh? visible = surface;
            if (source is not null && skinned[index])
            {
                visible = FalloutHiddenSubSegments.WithoutCaps(surface,
                    NifSubIndexSegments.Read(raw.Data, raw.Info, part.Submesh.SourceBlockIndex));
            }
            if (visible is not null && headwear is not null)
            {
                visible = headwear.Show(visible, part.Name, raw.Data, raw.Info);
            }
            if (visible is not null)
            {
                scene.MeshParts.Add(ReferenceEquals(visible, part.Submesh) ? part : new GlbMeshPart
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
