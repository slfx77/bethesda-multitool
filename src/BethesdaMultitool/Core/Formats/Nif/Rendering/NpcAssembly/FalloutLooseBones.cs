// SPDX-License-Identifier: 0BSD
using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>
///     Carries the loose bones of a model with a posed skeleton. A Fallout 4 head or outfit can hang bones that reach no
///     bone of the race skeleton straight on its root, such as the cloth bones of long hair; in the game the cloth
///     simulation keeps them on the body. Standing still, each moves rigidly with the skeleton bone it shares the most
///     vertex weight with, directly or through the loose bones it shares weight with; the bones a cloth sets are then
///     placed by it (<see cref="FalloutClothBones" />).
/// </summary>
internal static class FalloutLooseBones
{
    /// <summary>The bones of a model that are not, and do not hang below, a bone of the skeleton.</summary>
    /// <param name="nodes">The model's bones.</param>
    /// <param name="skeleton">The skeleton's bone names.</param>
    internal static HashSet<string> Find(IReadOnlyList<NifExportExtractor.ExtractedNode> nodes,
        IReadOnlyDictionary<string, int> skeleton)
    {
        var byBlock = nodes.ToDictionary(static node => node.BlockIndex);
        var loose = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in nodes)
        {
            if (node.LookupName is not { Length: > 0 } name)
            {
                continue;
            }
            var reaches = false;
            var steps = 0;
            for (NifExportExtractor.ExtractedNode? at = node; at is not null && steps <= nodes.Count; steps++)
            {
                if (at.LookupName is { } own && skeleton.ContainsKey(own))
                {
                    reaches = true;
                    break;
                }
                at = at.ParentBlockIndex is { } parent ? byBlock.GetValueOrDefault(parent) : null;
            }
            if (!reaches)
            {
                loose.Add(name);
            }
        }
        return loose;
    }

    /// <summary>The bone transforms to skin with: each loose bone moved as its skeleton bone moved from rest.</summary>
    /// <param name="worlds">The model's bone transforms, the skeleton's posed and the loose bones' stored.</param>
    /// <param name="loose">The loose bones.</param>
    /// <param name="skins">The model's skins.</param>
    /// <param name="rest">The skeleton's bone transforms before the pose.</param>
    /// <param name="held">Receives the loose bones that share weight with no skeleton bone; they keep their place.</param>
    internal static Dictionary<string, Matrix4x4> Carry(IReadOnlyDictionary<string, Matrix4x4> worlds,
        IReadOnlySet<string> loose, IEnumerable<NifExportExtractor.ExtractedSkinBinding> skins,
        IReadOnlyDictionary<string, Matrix4x4> rest, ICollection<string> held)
    {
        var shared = new Dictionary<string, Dictionary<string, double>>(StringComparer.OrdinalIgnoreCase);
        foreach (var skin in skins)
        {
            foreach (var influences in skin.PerVertexInfluences)
            {
                foreach (var (bone, weight) in influences)
                {
                    if (weight <= 0 || !loose.Contains(skin.BoneNames[bone]))
                    {
                        continue;
                    }
                    var row = shared.TryGetValue(skin.BoneNames[bone], out var found)
                        ? found : shared[skin.BoneNames[bone]] = new(StringComparer.OrdinalIgnoreCase);
                    foreach (var (other, otherWeight) in influences)
                    {
                        if (other != bone && otherWeight > 0)
                        {
                            row[skin.BoneNames[other]] = row.GetValueOrDefault(skin.BoneNames[other]) + otherWeight;
                        }
                    }
                }
            }
        }
        var anchors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var order = shared.Keys.Order(StringComparer.OrdinalIgnoreCase).ToArray();
        foreach (var bone in order)
        {
            if (Heaviest(shared[bone], rest.ContainsKey) is { } anchor)
            {
                anchors[bone] = anchor;
            }
        }
        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var bone in order.Where(bone => !anchors.ContainsKey(bone)))
            {
                if (Heaviest(shared[bone], anchors.ContainsKey) is { } neighbour)
                {
                    anchors[bone] = anchors[neighbour];
                    changed = true;
                }
            }
        }
        var carried = new Dictionary<string, Matrix4x4>(worlds, StringComparer.OrdinalIgnoreCase);
        foreach (var bone in loose.Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!worlds.ContainsKey(bone) || !shared.ContainsKey(bone))
            {
                continue;
            }
            if (!anchors.TryGetValue(bone, out var anchor))
            {
                held.Add(bone);
                continue;
            }
            if (!Matrix4x4.Invert(rest[anchor], out var fromRest))
            {
                throw new InvalidDataException($"The skeleton's bone '{anchor}' is singular at rest.");
            }
            carried[bone] = worlds[bone] * fromRest * worlds[anchor];
        }
        return carried;
    }

    private static string? Heaviest(Dictionary<string, double> row, Func<string, bool> admitted) => row
        .Where(pair => admitted(pair.Key)).OrderByDescending(static pair => pair.Value)
        .ThenBy(static pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(static pair => pair.Key).FirstOrDefault();
}
