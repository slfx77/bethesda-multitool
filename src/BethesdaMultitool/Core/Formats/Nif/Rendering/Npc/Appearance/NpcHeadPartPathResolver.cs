using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;

/// <summary>Resolves the mesh/texture paths for an NPC's head parts (HDPT records) by FormID.</summary>
internal sealed class NpcHeadPartPathResolver
{
    private readonly IReadOnlyDictionary<uint, HdptScanEntry> _headParts;

    internal NpcHeadPartPathResolver(
        IReadOnlyDictionary<uint, HdptScanEntry> headParts)
    {
        _headParts = headParts;
    }

    internal List<string>? Resolve(List<uint>? headPartFormIds)
    {
        if (headPartFormIds is not { Count: > 0 })
        {
            return null;
        }

        var paths = new List<string>();
        foreach (var headPartFormId in headPartFormIds)
        {
            if (_headParts.TryGetValue(headPartFormId, out var headPart) &&
                headPart.ModelPath != null)
            {
                var meshPath = NpcAppearancePathDeriver.AsMeshPath(headPart.ModelPath);
                if (meshPath != null)
                {
                    paths.Add(meshPath);
                }
            }
        }

        return paths.Count > 0 ? paths : null;
    }

    internal IReadOnlyList<NpcHeadPartSource> ResolveSources(
        List<uint>? headPartFormIds,
        NpcAppearanceIndex index,
        string pluginName,
        List<string> issues,
        IReadOnlyList<uint>? defaultHeadPartFormIds = null)
    {
        var sources = new List<NpcHeadPartSource>();
        var seen = new HashSet<uint>();
        var ancestors = new HashSet<uint>();
        foreach (var id in headPartFormIds ?? [])
        {
            Visit(id, required: true);
        }

        foreach (var id in defaultHeadPartFormIds ?? [])
        {
            Visit(id, required: false);
        }

        return sources.AsReadOnly();

        void Visit(uint id, bool required)
        {
            if (ancestors.Count >= 128)
            {
                issues.Add("HDPT extra-part nesting exceeds the supported source traversal depth.");
                return;
            }

            if (ancestors.Contains(id))
            {
                issues.Add($"Cyclic HDPT extra-part reference at {id:X8}.");
                return;
            }

            if (!seen.Add(id))
            {
                return;
            }

            if (!_headParts.TryGetValue(id, out var part))
            {
                issues.Add($"Referenced HDPT {id:X8} is unavailable.");
                return;
            }

            var owner = index.Owner(id, "HDPT");
            if (owner.Plugin is null && owner.Status is "StoredBytes" or "MappedRecord")
            {
                owner = owner with { Plugin = pluginName };
            }

            sources.Add(new NpcHeadPartSource(id, owner, part,
                NpcAppearancePathDeriver.AsMeshPath(part.ModelPath)) { IsRaceDefaultOnly = !required });
            if (part.HasMalformedMorphReferences)
            {
                issues.Add($"HDPT {id:X8} has unpaired or malformed NAM0/NAM1 references.");
            }

            ancestors.Add(id);
            foreach (var extra in part.ExtraPartFormIds)
            {
                Visit(extra, required);
            }

            ancestors.Remove(id);
        }
    }
}
