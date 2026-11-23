using System.Numerics;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Export;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

/// <summary>Retains source-owned cloth/hair bones alongside the selected race skeleton.</summary>
internal static class FalloutActorSkeleton
{
    internal static IReadOnlyDictionary<string, Matrix4x4> AddSourceNodes(GlbScene scene,
        IReadOnlyList<NifExportExtractor.ExtractedNode> source, IReadOnlyDictionary<string, int> canonical,
        string path, CancellationToken token)
    {
        var worlds = canonical.ToDictionary(static item => item.Key,
            item => scene.Nodes[item.Value].WorldTransform, StringComparer.OrdinalIgnoreCase);
        var mapped = new Dictionary<int, int>();
        var pending = new List<NifExportExtractor.ExtractedNode>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var node in source)
        {
            token.ThrowIfCancellationRequested();
            if (node.LookupName is { Length: > 0 } name && !names.Add(name))
            {
                throw new NotSupportedException($"Actor source has an ambiguous bone name '{name}': {path}");
            }
            if (node.LookupName is { } lookup && canonical.TryGetValue(lookup, out var canonicalIndex))
            {
                mapped.Add(node.BlockIndex, canonicalIndex);
            }
            else
            {
                pending.Add(node);
            }
        }
        while (pending.Count != 0)
        {
            var progress = false;
            for (var i = pending.Count - 1; i >= 0; i--)
            {
                token.ThrowIfCancellationRequested();
                var node = pending[i];
                var parent = GlbScene.RootNodeIndex;
                if (node.ParentBlockIndex is { } parentBlock && !mapped.TryGetValue(parentBlock, out parent))
                {
                    continue;
                }
                // Flattened FaceGen/outfit bones keep their stored root-relative frame. A sibling
                // HEAD or chest is not an authored parent and must not be invented as an attachment.
                var world = node.LocalTransform * scene.Nodes[parent].WorldTransform;
                var index = scene.AddNode($"{path}:{node.Name}_{node.BlockIndex}", parent,
                    node.LocalTransform, world, GlbNodeKind.Skeleton, node.LookupName, node.BlockIndex);
                mapped.Add(node.BlockIndex, index);
                if (node.LookupName is { Length: > 0 } name)
                {
                    worlds.Add(name, world);
                }
                pending.RemoveAt(i);
                progress = true;
            }
            if (!progress)
            {
                throw new InvalidDataException($"Actor source contains an unresolved or cyclic skeleton: {path}");
            }
        }
        return worlds;
    }
}
