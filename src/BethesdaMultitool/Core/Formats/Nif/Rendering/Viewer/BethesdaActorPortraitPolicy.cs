// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.CLI.Rendering.Npc;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Games;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Viewer;

/// <summary>Exact assembled-part and skeleton addresses used only to frame a complete actor.</summary>
/// <param name="HeadNode">Unique authored head node.</param>
/// <param name="ChestNode">Unique upper-chest node validating the assembled anatomy.</param>
/// <param name="LeftShoulderNode">Authored left upper-arm origin.</param>
/// <param name="RightShoulderNode">Authored right upper-arm origin.</param>
/// <param name="HeadParts">Exact composed head, hair, face and admitted headwear part indices.</param>
/// <param name="TorsoParts">Composed chest-bound skins or source-qualified Fallout body parts.</param>
/// <param name="SuitParts">Body parts that also cover the head: their hood or cap counts, above the head joint.</param>
internal sealed record BethesdaActorPortraitBinding(
    int HeadNode, int ChestNode, int LeftShoulderNode, int RightShoulderNode,
    IReadOnlySet<int> HeadParts, IReadOnlySet<int> TorsoParts, IReadOnlySet<int>? SuitParts = null)
{
    /// <summary>Where the head ends below when a suit stands in for the skull or the chin, as on an old synth.</summary>
    internal int? NeckNode { get; init; }
}

/// <summary>Source-bound humanoid framing; unresolved rigs retain their complete-actor frame.</summary>
internal static class BethesdaActorPortraitPolicy
{
    /// <summary>Native compass bearing fifteen degrees off the established actor +Y front, facing image-right.</summary>
    internal const float AzimuthDegrees = 15f;

    /// <summary>Front-directed studio key for qualified actors, above and to the side of the face.</summary>
    internal static readonly Vector3 StudioKeyDirection = Vector3.Normalize(new Vector3(0.25f, 1f, 0.35f));

    /// <summary>Neutral fill that keeps the face readable while retaining authored shading and textures.</summary>
    internal const float StudioAmbientStrength = 0.5f;

    /// <summary>Neutral key strength; the material shader retains its ordinary energy and tone-map limits.</summary>
    internal const float StudioKeyStrength = 0.6f;

    /// <summary>Resolves qualified skeleton topology and exact composed source ownership without changing geometry.</summary>
    /// <param name="scene">Complete assembled scene with stable node and mesh-part indices.</param>
    /// <param name="appearance">The source appearance used to compose that exact scene.</param>
    /// <returns>A portrait binding, or null when identity, topology or equipment ownership is ambiguous.</returns>
    internal static BethesdaActorPortraitBinding? Bind(BethesdaViewerScene scene, NpcAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(appearance);
        if (scene.Purpose != BethesdaViewerScenePurpose.NpcAppearance || scene.Game != appearance.Game)
        {
            return null;
        }
        if (scene.Game is BethesdaGame.Oblivion or BethesdaGame.FalloutNewVegas)
            scene.DialogueBaseHeadParts = PartsForPath(scene, appearance.BaseHeadNifPath).ToArray();
        if (scene.Game is BethesdaGame.Fallout4 or BethesdaGame.Fallout76)
        {
            return BethesdaFalloutActorPortraitPolicy.Bind(scene, appearance);
        }

        string[] names;
        int[] parents;
        int chest;
        int left;
        int right;
        if (scene.Game == BethesdaGame.Skyrim)
        {
            names = ["NPC Head [Head]", "NPC Neck [Neck]", "NPC Spine2 [Spn2]",
                "NPC L Clavicle [LClv]", "NPC L UpperArm [LUar]", "NPC R Clavicle [RClv]", "NPC R UpperArm [RUar]"];
            parents = [1, 2, -1, 2, 3, 2, 5];
            chest = 2;
            left = 4;
            right = 6;
        }
        else if (scene.Game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
        {
            names = ["Bip01 Head", "Bip01 Neck1", "Bip01 Neck", "Bip01 Spine2",
                "Bip01 L Clavicle", "Bip01 L UpperArm", "Bip01 R Clavicle", "Bip01 R UpperArm"];
            parents = [1, 2, 3, -1, 2, 4, 2, 6];
            chest = 3;
            left = 5;
            right = 7;
        }
        else
        {
            return null;
        }

        var nodes = new int[names.Length];
        for (var i = 0; i < names.Length; i++)
        {
            var matches = scene.Nodes.Select((node, index) => (node, index)).Where(pair =>
                pair.node.Role == BethesdaViewerNodeRole.Skeleton &&
                string.Equals(pair.node.LookupName, names[i], StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1)
            {
                return null;
            }
            nodes[i] = matches[0].index;
        }
        for (var i = 0; i < parents.Length; i++)
        {
            // Modded Skyrim skeletons put an extra bone between neck and head, so any ancestor counts.
            if (parents[i] >= 0 && !DescendsFrom(scene, nodes[i], nodes[parents[i]]))
            {
                return null;
            }
        }

        var primaryHeadPath = scene.Game == BethesdaGame.Skyrim ? appearance.FaceGenNifPath : appearance.BaseHeadNifPath;
        var headParts = PartsForPath(scene, primaryHeadPath).ToHashSet();
        if (headParts.Count == 0 && scene.Game == BethesdaGame.Skyrim)
        {
            // A person without a finished head file is drawn with the plain models of the head parts.
            foreach (var path in appearance.HeadPartNifPaths ?? [])
            {
                headParts.UnionWith(PartsForPath(scene, path));
            }
        }

        // A mask in the head slot of a Skyrim person leaves no head; the mask is framed in its place.
        if (headParts.Count == 0 && scene.Game != BethesdaGame.Skyrim)
        {
            return null;
        }
        var hoods = new HashSet<int>();
        if (scene.Game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
        {
            string?[] paths = [appearance.HairNifPath, appearance.LeftEyeNifPath, appearance.RightEyeNifPath,
                appearance.EarNifPath, appearance.MouthNifPath, appearance.LowerTeethNifPath,
                appearance.UpperTeethNifPath, appearance.TongueNifPath];
            foreach (var path in paths.Concat(appearance.HeadPartNifPaths ?? []))
            {
                headParts.UnionWith(PartsForPath(scene, path));
            }
        }

        foreach (var item in appearance.EquippedItems ?? [])
        {
            foreach (var index in PartsForPath(scene, item.MeshPath))
            {
                if (scene.Game is BethesdaGame.Oblivion or BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)
                {
                    // TES4 BMDT names only bits 0/1 Head/Hair. Fallout's other headwear bits
                    // instead address TES4 Weapon, Back Weapon, Side Weapon and Torch slots.
                    var headEquipment = scene.Game == BethesdaGame.Oblivion
                        ? (item.BipedFlags & 0x0003) != 0
                        : NpcTextureHelpers.IsHeadEquipment(item.BipedFlags);
                    if (headEquipment)
                    {
                        headParts.Add(index);
                    }
                    continue;
                }

                // TESV slots are not the legacy head mask. Use the actual composed joint/attachment
                // ownership; OriginalSkyrimShieldAttachment parents the admitted shield to "Shield".
                var part = scene.MeshParts[index];
                if (part.Skin is { JointNodeIndices.Length: > 0 } skin)
                {
                    if (skin.JointNodeIndices.Any(joint => DescendsFrom(scene, joint, nodes[0])))
                    {
                        // A hat follows head and neck. A hood lies on the shoulders as well and counts above the head joint.
                        (skin.JointNodeIndices.Contains(nodes[chest]) ? hoods : headParts).Add(index);
                    }
                }
                else if (part.NodeIndex is { } node && DescendsFrom(scene, node, nodes[0]))
                {
                    headParts.Add(index);
                }
                else if (part.NodeIndex is not { } attachment || !HasAncestorName(scene, attachment, "Shield"))
                {
                    return null;
                }
            }
        }

        var torsoParts = scene.MeshParts.Select((part, index) => (part, index))
            .Where(pair => !headParts.Contains(pair.index) &&
                           pair.part.Skin?.JointNodeIndices.Contains(nodes[chest]) == true)
            .Select(pair => pair.index).ToHashSet();
        return torsoParts.Count == 0 || headParts.Count + hoods.Count == 0 ? null : new BethesdaActorPortraitBinding(
            nodes[0], nodes[chest], nodes[left], nodes[right], headParts, torsoParts, hoods)
        {
            NeckNode = headParts.Count == 0 ? nodes[1] : null
        };
    }

    /// <summary>Resolves a Morrowind NPC, which has no TES4-family appearance, from its own composition.</summary>
    /// <param name="scene">The Morrowind actor scene built by <see cref="MorrowindActorSceneBuilder" />.</param>
    /// <param name="partOwners">The planned part that placed each mesh part, in mesh-part order.</param>
    /// <returns>A portrait binding, or null for a creature, an unresolved biped or unowned geometry.</returns>
    internal static BethesdaActorPortraitBinding? Bind(BethesdaViewerScene scene,
        IReadOnlyList<MorrowindPlannedPart> partOwners) => MorrowindActorPortraitPolicy.Bind(scene, partOwners);

    /// <summary>Fits the posed head, hair and headwear without widening the crop for arms or equipment.</summary>
    /// <param name="binding">Previously resolved exact anatomical and source-part addresses.</param>
    /// <param name="posedNodeWorld">World transforms from the same pose as the supplied vertices.</param>
    /// <param name="posedVertices">World-space vertices after the renderer's skinning and boundary stitching.</param>
    /// <param name="bounds">Finite regional bounds on success; never replaces the complete scene bounds.</param>
    /// <returns>True only when the qualified anatomy and posed head geometry form a usable region.</returns>
    internal static bool TryResolveBounds(BethesdaActorPortraitBinding binding,
        Func<int, Matrix4x4> posedNodeWorld, IEnumerable<(int Part, Vector3 Position)> posedVertices,
        out BethesdaViewerBounds bounds)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(posedNodeWorld);
        ArgumentNullException.ThrowIfNull(posedVertices);
        bounds = default;
        var head = posedNodeWorld(binding.HeadNode).Translation;
        var chest = posedNodeWorld(binding.ChestNode).Translation;
        var left = posedNodeWorld(binding.LeftShoulderNode).Translation;
        var right = posedNodeWorld(binding.RightShoulderNode).Translation;
        if (!Finite(head) || !Finite(chest) || !Finite(left) || !Finite(right) ||
            head.Z <= chest.Z || Vector3.DistanceSquared(left, right) <= 1e-8f)
        {
            return false;
        }
        var minimum = binding.SuitParts?.Count > 0 && binding.NeckNode is { } neck
            ? Vector3.Min(head, posedNodeWorld(neck).Translation)
            : head;
        var maximum = head;
        var headCount = 0;
        foreach (var (part, position) in posedVertices)
        {
            if (!binding.HeadParts.Contains(part) &&
                !(position.Z > head.Z && binding.SuitParts?.Contains(part) == true))
            {
                continue;
            }
            if (!Finite(position))
            {
                return false;
            }
            minimum = Vector3.Min(minimum, position);
            maximum = Vector3.Max(maximum, position);
            headCount++;
        }
        bounds = new BethesdaViewerBounds(minimum, maximum);
        return headCount > 0 && bounds.IsFinite && Finite(bounds.Size) &&
               bounds.Size.X > 0f && bounds.Size.Z > 0f;
    }

    /// <summary>Matches source identities while retaining every primitive from a composed source.</summary>
    /// <param name="scene">The complete source-bound scene.</param>
    /// <param name="path">An authored head or equipment source path.</param>
    /// <returns>Stable mesh-part indices, with slash and case differences normalized.</returns>
    private static IEnumerable<int> PartsForPath(BethesdaViewerScene scene, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            yield break;
        }
        var normalized = path.Replace('/', '\\');
        for (var i = 0; i < scene.MeshParts.Count; i++)
        {
            if (string.Equals(scene.MeshParts[i].Submesh.SourceNifPath?.Replace('/', '\\'), normalized,
                    StringComparison.OrdinalIgnoreCase))
            {
                yield return i;
            }
        }
    }

    /// <summary>Checks exact ancestry with a finite traversal budget for malformed graphs.</summary>
    /// <param name="scene">The source node graph.</param>
    /// <param name="node">The potential descendant, including the ancestor itself.</param>
    /// <param name="ancestor">The uniquely resolved anatomical node.</param>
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

    /// <summary>Recognizes the existing authored Skyrim shield attachment independently of legacy biped flags.</summary>
    /// <param name="scene">The source node graph.</param>
    /// <param name="node">The composed rigid attachment.</param>
    /// <param name="name">The exact source lookup name admitted by the existing assembler.</param>
    /// <returns>True when that source owner occurs in the attachment ancestry.</returns>
    private static bool HasAncestorName(BethesdaViewerScene scene, int node, string name)
    {
        for (var remaining = scene.Nodes.Count; remaining > 0 && (uint)node < (uint)scene.Nodes.Count; remaining--)
        {
            if (string.Equals(scene.Nodes[node].LookupName, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            node = scene.Nodes[node].ParentIndex ?? -1;
        }
        return false;
    }

    /// <summary>Rejects non-finite coordinates before they enter camera arithmetic.</summary>
    /// <param name="value">A pose-space coordinate or extent.</param>
    /// <returns>True when every component is finite.</returns>
    private static bool Finite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
