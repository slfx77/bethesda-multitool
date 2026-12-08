namespace BethesdaMultitool.Core.Formats.Nif.Materials;

internal sealed class StarfieldTerrainSettings
{
    internal readonly record struct Fields(float? Distance, float? Rotation);

    private readonly Dictionary<uint, Fields?> _fieldsByOwner = [];

    internal void Set(uint owner, Fields? fields)
    {
        // A malformed nearer component must not expose a lower material's UV.
        _fieldsByOwner[owner] = fields;
    }

    internal StarfieldTerrainUv? Resolve(uint root, Func<uint, uint> getBaseObject)
    {
        float? distance = null;
        float? rotation = null;
        var seen = new HashSet<uint>();
        for (var current = root; current != 0; current = getBaseObject(current))
        {
            if (!seen.Add(current)) return null;
            if (!_fieldsByOwner.TryGetValue(current, out var entry)) continue;
            if (entry is not { } fields) return null;
            distance ??= fields.Distance;
            rotation ??= fields.Rotation;
            if (distance.HasValue && rotation.HasValue) break;
        }

        return StarfieldTerrainUv.FromSettings(distance ?? 5f, rotation ?? 0f);
    }
}
