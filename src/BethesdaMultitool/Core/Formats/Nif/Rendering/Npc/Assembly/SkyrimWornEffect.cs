using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Assembly;

/// <summary>Hangs an effect model, such as smoke, glowing eyes or flying leaves, on the bones of a Skyrim person.</summary>
internal static class SkyrimWornEffect
{
    /// <summary>Adds one effect model.</summary>
    /// <param name="context">The scene with the skeleton's nodes.</param>
    /// <param name="path">The model.</param>
    /// <param name="archives">The open model archives.</param>
    /// <exception cref="InvalidDataException">The model is missing or cannot be read.</exception>
    internal static void Add(NpcExportSceneBuilder.SkeletonContext context, string path, MeshArchiveSet archives)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(archives);
        var (data, info) = NpcMeshHelpers.LoadNifRawFromBsa(path, archives)
            ?? throw new InvalidDataException("The effect model cannot be read.");
        var model = SkyrimModelStart.Apply(path, (data, info), archives.Selection);
        Add(context.Scene, context.NodeIndicesByBoneName, path, (byte[])model.Data.Clone(), model.Info);
    }

    /// <summary>Adds one effect model from an owned copy of its bytes.</summary>
    internal static void Add(GlbScene scene, IReadOnlyDictionary<string, int> bones, string path, byte[] data, NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(bones);
        var placement = new SkyrimEffectPlacement(data, info, bones.ContainsKey);
        var model = NifGeometryExtractor.Extract(data, info, collectBillboards: true);
        var nodes = new Dictionary<SkyrimEffectPiece, int>();
        foreach (var part in model?.Submeshes ?? [])
        {
            var piece = placement.PieceOf(part.ParticleRuntime?.Definition.BlockIndex ?? part.SourceBlockIndex);
            if (!nodes.TryGetValue(piece, out var node))
            {
                var parent = piece.Bone is { } bone ? bones[bone] : GlbScene.RootNodeIndex;
                node = scene.AddNode($"{Path.GetFileNameWithoutExtension(path)}_{piece.Block}", parent, piece.Local,
                    piece.Local * scene.Nodes[parent].WorldTransform, GlbNodeKind.Attachment);
                nodes.Add(piece, node);
            }

            part.SourceNifPath ??= path;
            part.BillboardNodeFrame *= scene.Nodes[node].WorldTransform;
            scene.MeshParts.Add(new GlbMeshPart
            {
                Name = part.ShapeName ?? Path.GetFileNameWithoutExtension(path),
                NodeIndex = node,
                Submesh = part,
                FollowBoneName = piece.Bone
            });
        }
    }
}
