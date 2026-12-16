// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Portrait ownership for the verified Fallout 4 and Fallout 76 human bind-pose assemblies.</summary>
internal static class BethesdaFalloutActorPortraitPolicy
{
    private const string HumanSkeleton = @"actors\character\characterassets\skeleton.nif";
    // Hair top and long, head, headband, eyes, beard and mouth (30 to 32 and 46 to 49), with the neck beside them.
    private const uint HeadSlots = 0b111 | (0b1111 << 16);
    private const uint NeckSlot = 1 << 20;
    private const uint BodySlot = 1 << 3;
    private static readonly string[] Names =
        ["HEAD", "Neck", "Chest", "LArm_Collarbone", "LArm_UpperArm", "RArm_Collarbone", "RArm_UpperArm"];
    private static readonly int[] Parents = [1, 2, -1, 2, 3, 2, 5];

    /// <summary>Resolves authored human topology and the exact sources already present in the scene.</summary>
    /// <param name="scene">The Fallout 4 or Fallout 76 actor assembled by the native actor builder.</param>
    /// <param name="appearance">Its resolved skeleton, FaceGen and ordinary armature identities.</param>
    /// <returns>The regional binding, or null for an unknown skeleton or ambiguous part ownership.</returns>
    internal static BethesdaActorPortraitBinding? Bind(BethesdaViewerScene scene, NpcAppearance appearance)
    {
        if (!SamePath(appearance.SkeletonNifPath, HumanSkeleton) ||
            string.IsNullOrWhiteSpace(appearance.FaceGenNifPath))
        {
            return null;
        }

        // Both original HumanRace skeleton.nif files: HEAD -> Neck -> Chest, with each upper arm
        // under its collarbone and both collarbones under Chest. The separate *_skin
        // helper nodes and the flat FaceGen bone list are not anatomical substitutes.
        var nodes = ResolveNodes(scene);
        if (nodes is null)
        {
            return null;
        }
        var headParts = new HashSet<int>();
        var torsoParts = new HashSet<int>();
        var suitParts = new HashSet<int>();
        var ownedParts = new HashSet<int>();
        for (var index = 0; index < scene.MeshParts.Count; index++)
        {
            if (SamePath(scene.MeshParts[index].Submesh.SourceNifPath, appearance.FaceGenNifPath))
            {
                // Nick Valentine's stored head also holds his open chest and his bare metal hand.
                (ReachesBelow(scene, index, scene.Nodes[nodes[2]].WorldTransform.M43) ? torsoParts : headParts).Add(index);
                ownedParts.Add(index);
            }
        }
        if (headParts.Count == 0)
        {
            return null;
        }

        // The builder bakes BSSkin bind geometry and deliberately leaves Skin null. Its
        // resolved ARMA source and slot retain ownership; do not infer a chest joint.
        foreach (var item in appearance.SkinParts.Concat(appearance.EquippedItems ?? []))
        {
            for (var index = 0; index < scene.MeshParts.Count; index++)
            {
                var source = scene.MeshParts[index].Submesh.SourceNifPath;
                if (!SamePath(source, item.MeshPath) && !SamePath(source, Fallout4FaceBones.FittedPath(item.MeshPath)))
                {
                    continue;
                }
                var headwear = (item.BipedFlags & HeadSlots) != 0;
                var suit = headwear && (item.BipedFlags & BodySlot) != 0;
                if (item.IsPowerArmor || item.FalloutArmature is null || headParts.Contains(index) ||
                    headwear && !suit && (item.BipedFlags & ~(HeadSlots | NeckSlot)) != 0)
                {
                    return null;
                }
                if (suit)
                {
                    torsoParts.Add(index);
                    suitParts.Add(index);
                }
                else if (headwear)
                {
                    if (torsoParts.Contains(index))
                    {
                        return null;
                    }
                    headParts.Add(index);
                }
                else if ((item.BipedFlags & BodySlot) != 0)
                {
                    torsoParts.Add(index);
                }
                else if (item.BipedFlags == 0)
                {
                    return null;
                }
                // Anything else is worn below the head (gloves, armor pieces) and leaves the crop alone.
                ownedParts.Add(index);
            }
        }

        // A genuine HeadOnly assembly contains only FaceGen (and any qualified headwear).
        // Other assembled parts require a source-qualified torso, not just familiar names.
        if (ownedParts.Count != scene.MeshParts.Count ||
            torsoParts.Count == 0 && headParts.Count != scene.MeshParts.Count)
        {
            return null;
        }
        return new BethesdaActorPortraitBinding(nodes[0], nodes[2], nodes[4], nodes[6], headParts, torsoParts, suitParts)
        {
            NeckNode = nodes[1]
        };
    }

    /// <summary>Tells a body shape of a stored head file from the face, hair and neck beside it.</summary>
    /// <param name="scene">The composed scene in its bind pose.</param>
    /// <param name="index">The mesh part to measure.</param>
    /// <param name="height">The height of the chest joint, in the scene.</param>
    /// <returns>True when a vertex of the part lies below that height.</returns>
    private static bool ReachesBelow(BethesdaViewerScene scene, int index, float height)
    {
        var part = scene.MeshParts[index];
        var world = part.NodeIndex is { } node ? scene.Nodes[node].WorldTransform : Matrix4x4.Identity;
        var positions = part.Submesh.Positions;
        for (var i = 0; i + 2 < positions.Length; i += 3)
        {
            if (Vector3.Transform(new Vector3(positions[i], positions[i + 1], positions[i + 2]), world).Z < height)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>Requires unique source names and the actual immediate-parent chain.</summary>
    /// <param name="scene">The composed source skeleton.</param>
    /// <returns>The seven anatomical indices, or null for a missing or ambiguous chain.</returns>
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

    /// <summary>Matches one asset identity, allowing the optional archive meshes prefix.</summary>
    /// <param name="first">The source path recorded on a composed part.</param>
    /// <param name="second">The resolved record path.</param>
    /// <returns>True only for the same complete normalized relative asset path.</returns>
    private static bool SamePath(string? first, string? second) =>
        !string.IsNullOrWhiteSpace(first) && !string.IsNullOrWhiteSpace(second) &&
        string.Equals(Normalize(first), Normalize(second), StringComparison.OrdinalIgnoreCase);

    /// <summary>Normalizes archive-relative path spelling without matching by leaf name.</summary>
    /// <param name="path">A nonempty source path.</param>
    /// <returns>The full model path below meshes.</returns>
    private static string Normalize(string path)
    {
        var normalized = path.Replace('/', '\\');
        return normalized.StartsWith(@"meshes\", StringComparison.OrdinalIgnoreCase) ? normalized[7..] : normalized;
    }
}
