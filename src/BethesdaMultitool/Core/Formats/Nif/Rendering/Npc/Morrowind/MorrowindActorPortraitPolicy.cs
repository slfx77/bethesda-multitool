using BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The head-and-shoulders portrait binding of a Morrowind NPC as <see cref="MorrowindActorSceneBuilder" /> builds
///     it: the biped bones of the loaded skeleton (base_anim.nif, base_anim_female.nif, base_animKnA.nif or the NPC's
///     own MODL), found by exact name and immediate parent, and the parts of the head, hair and chest slots, found by
///     the planned part that placed each mesh part (<see cref="MorrowindSceneBuild.PartOwners" />). The slot nodes
///     ("Head", "Chest" and the others of <see cref="MorrowindSlotTable.NodeNames" />) are not anatomy and are not
///     used. A creature, a missing or duplicated bone, a wrong parent, geometry no planned part owns, a skinned head
///     part reaching below the head, or an actor with no drawn head or chest part keeps the complete-actor frame.
/// </summary>
internal static class MorrowindActorPortraitPolicy
{
    private const int HeadBone = 0;
    private const int ChestBone = 2;
    private const int LeftShoulderBone = 4;
    private const int RightShoulderBone = 6;

    /// <summary>
    ///     The Character Studio biped bones of the shipped skeletons (ours: the bone names of the earlier games' Bip01
    ///     rig without its "Bip01 Neck1"; the hierarchy is not yet read from the shipped files, see the
    ///     opt-in retail test).
    /// </summary>
    private static readonly string[] Names =
    [
        "Bip01 Head", "Bip01 Neck", "Bip01 Spine2", "Bip01 L Clavicle", "Bip01 L UpperArm", "Bip01 R Clavicle",
        "Bip01 R UpperArm"
    ];

    /// <summary>
    ///     The immediate parent of each of <see cref="Names" /> by index, -1 for the chest: the head and both
    ///     clavicles under the neck, the neck under the chest, each upper arm under its clavicle.
    /// </summary>
    private static readonly int[] Parents = [1, 2, -1, 1, 3, 1, 5];

    /// <summary>Resolves the qualified biped and the exact head and chest parts without changing geometry.</summary>
    /// <param name="scene">A Morrowind NPC scene with stable node and mesh-part indices.</param>
    /// <param name="partOwners">The planned part that placed each mesh part, in mesh-part order.</param>
    /// <returns>A portrait binding, or null when the rig, the purpose or the part ownership does not qualify.</returns>
    internal static BethesdaActorPortraitBinding? Bind(BethesdaViewerScene scene,
        IReadOnlyList<MorrowindPlannedPart> partOwners)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(partOwners);
        if (scene.Purpose != BethesdaViewerScenePurpose.NpcAppearance || scene.Game != BethesdaGame.Morrowind ||
            partOwners.Count == 0 || partOwners.Count != scene.MeshParts.Count)
        {
            return null;
        }

        var nodes = ResolveNodes(scene);
        if (nodes is null)
        {
            return null;
        }

        var head = nodes[HeadBone];
        var headParts = new HashSet<int>();
        var torsoParts = new HashSet<int>();
        for (var index = 0; index < partOwners.Count; index++)
        {
            var owner = partOwners[index];
            if (owner.Slot is MorrowindPartSlot.Head or MorrowindPartSlot.Hair)
            {
                // The head, the hair and any headwear the composer drew in their slots (a helmet of INDX 0 replaces
                // the head, A R3.13). A skinned one must stay on the head's own bones, or it would widen the crop.
                if (scene.MeshParts[index].Skin is { } skin &&
                    !skin.JointNodeIndices.All(joint => DescendsFrom(scene, joint, head)))
                {
                    return null;
                }

                headParts.Add(index);
            }
            else if (owner.Slot == MorrowindPartSlot.Chest)
            {
                torsoParts.Add(index);
            }
        }

        return headParts.Count == 0 || torsoParts.Count == 0
            ? null
            : new BethesdaActorPortraitBinding(head, nodes[ChestBone], nodes[LeftShoulderBone],
                nodes[RightShoulderBone], headParts, torsoParts);
    }

    /// <summary>Requires one skeleton node of each name and the exact immediate-parent chain.</summary>
    /// <param name="scene">The composed scene.</param>
    /// <returns>The seven bone indices, or null for a missing, duplicated or reparented bone.</returns>
    private static int[]? ResolveNodes(BethesdaViewerScene scene)
    {
        var indices = new int[Names.Length];
        for (var nameIndex = 0; nameIndex < Names.Length; nameIndex++)
        {
            var found = -1;
            for (var nodeIndex = 0; nodeIndex < scene.Nodes.Count; nodeIndex++)
            {
                var node = scene.Nodes[nodeIndex];
                if (node.Role != BethesdaViewerNodeRole.Skeleton ||
                    !string.Equals(node.LookupName, Names[nameIndex], StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (found >= 0)
                {
                    return null;
                }

                found = nodeIndex;
            }

            if (found < 0)
            {
                return null;
            }

            indices[nameIndex] = found;
        }

        for (var index = 0; index < Parents.Length; index++)
        {
            if (Parents[index] >= 0 && scene.Nodes[indices[index]].ParentIndex != indices[Parents[index]])
            {
                return null;
            }
        }

        return indices;
    }

    /// <summary>Checks exact ancestry with a finite traversal budget for malformed graphs.</summary>
    /// <param name="scene">The source node graph.</param>
    /// <param name="node">The potential descendant, including the ancestor itself.</param>
    /// <param name="ancestor">The resolved head bone.</param>
    /// <returns>True when the node belongs to that exact subtree.</returns>
    private static bool DescendsFrom(BethesdaViewerScene scene, int node, int ancestor)
    {
        for (var remaining = scene.Nodes.Count; remaining > 0 && (uint)node < (uint)scene.Nodes.Count; remaining--)
        {
            if (node == ancestor)
            {
                return true;
            }

            node = scene.Nodes[node].ParentIndex ?? -1;
        }

        return false;
    }
}
