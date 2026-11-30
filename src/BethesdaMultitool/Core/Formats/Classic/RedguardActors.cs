using System.Globalization;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Misc;

namespace BethesdaMultitool.Core.Formats.Classic;

/// <summary>A placed actor's map-scoped authored pose, or the source's reason it has none.</summary>
internal sealed record RedguardActorModel(string Map, string Label, string? Mesh, int? Frame, string? UnavailableReason)
{
    /// <summary>The actor's RAGR group ids, in stored order (empty when its record states none).</summary>
    public IReadOnlyList<ushort> GroupIds { get; init; } = [];

    /// <summary>Value equality, the group ids compared in order.</summary>
    public bool Equals(RedguardActorModel? other) =>
        other is not null && Map == other.Map && Label == other.Label && Mesh == other.Mesh && Frame == other.Frame &&
        UnavailableReason == other.UnavailableReason && GroupIds.SequenceEqual(other.GroupIds);

    /// <inheritdoc />
    public override int GetHashCode() => HashCode.Combine(Map, Label, Mesh, Frame, UnavailableReason, GroupIds.Count);
}

internal static class RedguardActors
{
    internal const string RestMeshField = "RestMesh";
    internal const string RestFrameField = "RestFrame";
    internal const string UnavailableField = "RestFrameUnavailable";

    /// <summary>The actor's RAGR group ids, written as decimal numbers joined by ", " (<see cref="FormatGroupIds" />).</summary>
    internal const string AnimationGroupsField = "AnimationGroups";

    /// <summary>The <see cref="AnimationGroupsField" /> text of a group list: "0, 18, 19".</summary>
    internal static string FormatGroupIds(IEnumerable<ushort> ids) =>
        string.Join(", ", ids.Select(static id => id.ToString(CultureInfo.InvariantCulture)));

    /// <summary>The ids an <see cref="AnimationGroupsField" /> text states; null, empty or malformed text states none.</summary>
    internal static IReadOnlyList<ushort> ParseGroupIds(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var ids = new List<ushort>();
        foreach (var part in text.Split(',', StringSplitOptions.TrimEntries))
        {
            if (!ushort.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id)) return [];
            ids.Add(id);
        }

        return ids;
    }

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
                {
                    GroupIds = ParseGroupIds(fields.GetValueOrDefault(AnimationGroupsField) as string)
                }
            });
        }

        return new ClassicActorList("Redguard", actors);
    }
}
