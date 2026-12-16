using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Composition;

/// <summary>
///     Where the pieces of a creature stand that no skin moves: saws, screens, domes, tracks, eyes. The game hangs such
///     a model on the node that the root of the model names in its string "Prn" (BipedAnim::AttachToParent). The node
///     may belong to a piece that was hung before. A model whose node does not exist is left out, as in the game.
/// </summary>
internal sealed class CreaturePieceAttachments(CreatureCompositionPlan plan)
{
    private readonly Dictionary<string, (Matrix4x4 World, string Bone)> _pieces = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Finds the place of a piece and makes the nodes of the piece known to the next ones.</summary>
    /// <returns>The place; null for a model that names no node.</returns>
    internal CreaturePiecePlace? Find(byte[] data, NifInfo info)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(info);
        if (info.Blocks.Count == 0 || !NifSceneGraphWalker.NodeTypes.Contains(info.Blocks[0].TypeName) ||
            NifBlockParsers.ReadParentNodeExtraData(data, info.Blocks[0], info) is not { } named ||
            string.IsNullOrWhiteSpace(named))
        {
            return null;
        }

        (Matrix4x4 World, string Bone) node;
        if (plan.BoneTransforms is { } bones && bones.TryGetValue(named, out var bone))
        {
            node = (bone, named);
        }
        else if (!_pieces.TryGetValue(named, out node))
        {
            return new CreaturePiecePlace(false, Matrix4x4.Identity, null);
        }

        foreach (var (name, local) in NifGeometryExtractor.ExtractNamedBoneTransforms(data, info))
        {
            if (name != NifGeometryExtractor.RootTransformKey)
            {
                _pieces.TryAdd(name, (local * node.World, node.Bone));
            }
        }

        return new CreaturePiecePlace(true, node.World, node.Bone);
    }
}

/// <summary>The place of a creature's piece.</summary>
/// <param name="Found">Whether the creature has the node that the piece names.</param>
/// <param name="World">The place of that node.</param>
/// <param name="Bone">The bone of the skeleton that carries the piece.</param>
internal readonly record struct CreaturePiecePlace(bool Found, Matrix4x4 World, string? Bone);
