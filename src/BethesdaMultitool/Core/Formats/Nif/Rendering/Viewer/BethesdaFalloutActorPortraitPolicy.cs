// SPDX-License-Identifier: 0BSD
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Portrait ownership for the verified Fallout 4 and Fallout 76 human bind-pose assemblies.</summary>
internal static class BethesdaFalloutActorPortraitPolicy
{
    private const string HumanSkeleton = @"actors\character\characterassets\skeleton.nif";
    private const uint CapSlot = 1;
    private const uint BodySlot = 1 << 3;
    private const uint HandSlots = (1 << 4) | (1 << 5);
    // Piper's original gloves ARMA owns both hands plus bit 21: 0x00200030.
    private const uint HandAccessorySlot = 1 << 21;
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
        var ownedParts = new HashSet<int>();
        for (var index = 0; index < scene.MeshParts.Count; index++)
        {
            if (SamePath(scene.MeshParts[index].Submesh.SourceNifPath, appearance.FaceGenNifPath))
            {
                headParts.Add(index);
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
                if (!SamePath(scene.MeshParts[index].Submesh.SourceNifPath, item.MeshPath))
                {
                    continue;
                }
                if (item.IsPowerArmor || item.FalloutArmature is null || headParts.Contains(index) ||
                    (item.BipedFlags & CapSlot) != 0 && item.BipedFlags != CapSlot)
                {
                    return null;
                }
                if (item.BipedFlags == CapSlot)
                {
                    if (torsoParts.Contains(index))
                    {
                        return null;
                    }
                    headParts.Add(index);
                }
                else if ((item.BipedFlags & BodySlot) != 0 && (item.BipedFlags & 7) == 0)
                {
                    torsoParts.Add(index);
                }
                else if ((item.BipedFlags & ~(HandSlots | HandAccessorySlot)) != 0 ||
                         (item.BipedFlags & HandSlots) == 0)
                {
                    // The current verified assembly admits a cap, body and hands. An
                    // unfamiliar headwear/attachment slot retains complete-model framing.
                    return null;
                }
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
        return new BethesdaActorPortraitBinding(nodes[0], nodes[2], nodes[4], nodes[6], headParts, torsoParts);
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
