using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>A placed actor's map-scoped authored pose, or the source's reason it has none.</summary>
internal sealed record RedguardActorModel(string Map, string Label, string? Mesh, int? Frame, string? UnavailableReason);

internal static class RedguardActors
{
    internal const string RestMeshField = "RestMesh";
    internal const string RestFrameField = "RestFrame";
    internal const string UnavailableField = "RestFrameUnavailable";

    internal static ClassicActorList Build(IEnumerable<GenericEsmRecord> records)
    {
        var actors = new List<ClassicActor>();
        foreach (var record in records)
        {
            var fields = record.Fields;
            if (record.RecordType != RedguardMapRecordSource.ObjectRecordType ||
                fields.GetValueOrDefault("Map") is not string map ||
                fields.GetValueOrDefault("Label") is not string label)
            {
                continue;
            }

            var mesh = fields.GetValueOrDefault(RestMeshField) as string;
            var frame = fields.GetValueOrDefault(RestFrameField) as int?;
            var reason = fields.GetValueOrDefault(UnavailableField) as string;
            if ((mesh is null || frame is null) && reason is null) continue;

            var stats = new List<ClassicActorStat> { new("Map", map, true) };
            if (fields.GetValueOrDefault("Placements") is int count)
            {
                stats.Add(new("Placements", count.ToString(CultureInfo.InvariantCulture), true));
            }

            actors.Add(new ClassicActor(record.FormId, $"{label} ({map})", record.EditorId ?? label, "Actor", stats)
            {
                RedguardModel = new RedguardActorModel(map, label, mesh, frame, reason)
            });
        }

        return new ClassicActorList("Redguard", actors);
    }
}
