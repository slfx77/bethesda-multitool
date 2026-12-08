using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;

namespace BethesdaMultitool.Core.WorldData;

internal enum WorldspaceComponent { Water = 3, Climate = 4, ImageSpace = 5 }

internal sealed record WorldspaceComponentRoute(
    WorldspaceRecord? Source, IReadOnlyList<uint> Path, string Status);

/// <summary>Follows a world component through retained WRLD records without modifying stored fields.</summary>
internal static class WorldspaceInheritanceResolver
{
    internal static WorldspaceComponentRoute Resolve(WorldspaceRecord? world,
        IReadOnlyList<WorldspaceRecord>? worlds, WorldspaceComponent component, bool useParentFlags = true,
        bool useLocalWithoutParentId = false)
    {
        if (world is null) return new(null, [], "unavailable");
        var path = new List<uint>();
        var seen = new HashSet<uint>();
        var current = world;
        while (seen.Add(current.FormId))
        {
            path.Add(current.FormId);
            var parentId = current.ParentWorldspaceFormId.GetValueOrDefault();
            var followsParent = useParentFlags
                ? (current.ParentUseFlags.GetValueOrDefault() & (1 << (int)component)) != 0
                : parentId != 0;
            if (!followsParent)
                return new(current, path, path.Count == 1 ? "direct" : "inherited");
            if (parentId == 0)
            {
                return useLocalWithoutParentId ? new(current, path, "no-parent-id") : new(null, path, "missing-parent");
            }
            WorldspaceRecord? parent = null;
            foreach (var candidate in worlds ?? [])
            {
                if (candidate.FormId != parentId) continue;
                if (parent is not null)
                {
                    path.Add(parentId);
                    return new(null, path, "ambiguous-parent");
                }
                parent = candidate;
            }
            if (parent is null)
            {
                path.Add(parentId);
                return new(null, path, "missing-parent");
            }
            current = parent;
        }
        path.Add(current.FormId);
        return new(null, path, "parent-cycle");
    }
}
