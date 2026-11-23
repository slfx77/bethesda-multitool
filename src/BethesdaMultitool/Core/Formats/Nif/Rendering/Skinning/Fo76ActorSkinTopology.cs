using BethesdaMultitool.Core.Formats.Nif.Parser;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Inspection;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Skinning;

/// <summary>Validates original scene-tree ownership for static actor skins with flattened bone references.</summary>
internal static class Fo76ActorSkinTopology
{
    internal static bool TryValidate(NifInfo nif, int skinRoot, IReadOnlyList<int> bones,
        IReadOnlyDictionary<int, List<int>> children, out string diagnostic)
    {
        var parents = new Dictionary<int, int>();
        foreach (var (parent, entries) in children)
        {
            if (!IsNode(parent))
            {
                diagnostic = "Actor skin hierarchy has a non-node parent.";
                return false;
            }
            foreach (var child in entries)
            {
                if (child == -1)
                {
                    continue;
                }
                if ((uint)child >= (uint)nif.Blocks.Count)
                {
                    diagnostic = "Actor skin hierarchy has an out-of-range child.";
                    return false;
                }
                if (IsNode(child) && !parents.TryAdd(child, parent))
                {
                    diagnostic = "Actor skin hierarchy has a duplicate or ambiguous node parent.";
                    return false;
                }
            }
        }
        var roots = new Dictionary<int, int>();
        if (!TryRoot(skinRoot, out var root))
        {
            diagnostic = "Actor skin root has a non-node or cyclic ancestry.";
            return false;
        }
        foreach (var bone in bones)
        {
            if (!TryRoot(bone, out var boneRoot) || boneRoot != root)
            {
                diagnostic = $"Actor skin bone {bone} is not in the skin root's unambiguous authored scene tree.";
                return false;
            }
        }
        diagnostic = string.Empty;
        return true;

        bool IsNode(int index) => (uint)index < (uint)nif.Blocks.Count &&
                                  NifSceneGraphWalker.NodeTypes.Contains(nif.Blocks[index].TypeName);

        bool TryRoot(int node, out int result)
        {
            var path = new HashSet<int>();
            while (true)
            {
                if (!IsNode(node) || !path.Add(node))
                {
                    result = -1;
                    return false;
                }
                if (roots.TryGetValue(node, out result))
                {
                    break;
                }
                if (!parents.TryGetValue(node, out var parent))
                {
                    result = node;
                    break;
                }
                node = parent;
            }
            foreach (var visited in path)
            {
                roots[visited] = result;
            }
            return true;
        }
    }
}
