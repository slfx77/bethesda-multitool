using System.Buffers;
using System.Text;
using System.Text.Json;
using BethesdaMultitool.Core.VersionTracking.Models;

namespace BethesdaMultitool.Core.VersionTracking.Reporting;

/// <summary>
///     Generates JSON reports from version tracking results.
///     <para>
///         Written with <see cref="Utf8JsonWriter" />, never the reflection-based <see cref="JsonSerializer" />: the
///         trimmed CLI turns reflection-based serialization off by default, and the anonymous-type document this
///         writer used to hand to it can only be described by reflection. The text is the earlier document's, byte
///         for byte: the same camelCase names in the same order, two-space indentation, explicit nulls,
///         <c>sourceType</c> as the enum's number, <c>changeType</c> as its name, the build date formatted exactly
///         as before, and the same default escaping.
///     </para>
/// </summary>
public static class JsonTimelineWriter
{
    private static readonly JsonWriterOptions WriterOptions = new() { Indented = true };

    /// <summary>
    ///     Generates a full timeline report as JSON.
    /// </summary>
    public static string WriteTimeline(
        List<VersionSnapshot> snapshots,
        List<VersionDiffResult> diffs)
    {
        return WriteTimeline(snapshots, diffs, DateTimeOffset.UtcNow);
    }

    /// <summary>
    ///     Generates a full timeline report as JSON, stamped with <paramref name="generatedAt" />.
    /// </summary>
    internal static string WriteTimeline(
        List<VersionSnapshot> snapshots,
        List<VersionDiffResult> diffs,
        DateTimeOffset generatedAt)
    {
        ArgumentNullException.ThrowIfNull(snapshots);
        ArgumentNullException.ThrowIfNull(diffs);

        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteString("generatedAt", generatedAt);
            writer.WriteStartArray("builds");
            foreach (var snapshot in snapshots)
            {
                WriteBuild(writer, snapshot);
            }

            writer.WriteEndArray();
            writer.WriteStartArray("diffs");
            foreach (var diff in diffs)
            {
                WriteDiff(writer, diff);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    private static void WriteBuild(Utf8JsonWriter writer, VersionSnapshot snapshot)
    {
        var build = snapshot.Build;
        writer.WriteStartObject();
        writer.WriteString("label", build.Label);
        writer.WriteString("date", build.BuildDate?.ToString("yyyy-MM-dd HH:mm:ss"));
        writer.WriteNumber("sourceType", (int)build.SourceType);
        writer.WriteString("buildType", build.BuildType);
        writer.WriteBoolean("isAuthoritative", build.IsAuthoritative);
        writer.WriteStartObject("recordCounts");
        writer.WriteNumber("quests", snapshot.Quests.Count);
        writer.WriteNumber("npcs", snapshot.Npcs.Count);
        writer.WriteNumber("dialogues", snapshot.Dialogues.Count);
        writer.WriteNumber("weapons", snapshot.Weapons.Count);
        writer.WriteNumber("armor", snapshot.Armor.Count);
        writer.WriteNumber("items", snapshot.Items.Count);
        writer.WriteNumber("scripts", snapshot.Scripts.Count);
        writer.WriteNumber("locations", snapshot.Locations.Count);
        writer.WriteNumber("placements", snapshot.Placements.Count);
        writer.WriteNumber("creatures", snapshot.Creatures.Count);
        writer.WriteNumber("perks", snapshot.Perks.Count);
        writer.WriteNumber("ammo", snapshot.Ammo.Count);
        writer.WriteNumber("leveledLists", snapshot.LeveledLists.Count);
        writer.WriteNumber("notes", snapshot.Notes.Count);
        writer.WriteNumber("terminals", snapshot.Terminals.Count);
        writer.WriteNumber("total", snapshot.TotalRecordCount);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    private static void WriteDiff(Utf8JsonWriter writer, VersionDiffResult diff)
    {
        writer.WriteStartObject();
        writer.WriteString("from", diff.FromBuild.Label);
        writer.WriteString("to", diff.ToBuild.Label);
        writer.WriteStartObject("summary");
        writer.WriteNumber("totalAdded", diff.TotalAdded);
        writer.WriteNumber("totalRemoved", diff.TotalRemoved);
        writer.WriteNumber("totalChanged", diff.TotalChanged);
        writer.WriteEndObject();
        WriteChanges(writer, "quests", diff.QuestChanges);
        WriteChanges(writer, "npcs", diff.NpcChanges);
        WriteChanges(writer, "dialogues", diff.DialogueChanges);
        WriteChanges(writer, "weapons", diff.WeaponChanges);
        WriteChanges(writer, "armor", diff.ArmorChanges);
        WriteChanges(writer, "items", diff.ItemChanges);
        WriteChanges(writer, "scripts", diff.ScriptChanges);
        WriteChanges(writer, "locations", diff.LocationChanges);
        WriteChanges(writer, "placements", diff.PlacementChanges);
        WriteChanges(writer, "creatures", diff.CreatureChanges);
        WriteChanges(writer, "perks", diff.PerkChanges);
        WriteChanges(writer, "ammo", diff.AmmoChanges);
        WriteChanges(writer, "leveledLists", diff.LeveledListChanges);
        WriteChanges(writer, "notes", diff.NoteChanges);
        WriteChanges(writer, "terminals", diff.TerminalChanges);
        writer.WriteEndObject();
    }

    private static void WriteChanges(Utf8JsonWriter writer, string propertyName, List<RecordChange> changes)
    {
        writer.WriteStartArray(propertyName);
        foreach (var change in changes)
        {
            writer.WriteStartObject();
            writer.WriteString("formId", $"0x{change.FormId:X8}");
            writer.WriteString("editorId", change.EditorId);
            writer.WriteString("fullName", change.FullName);
            writer.WriteString("recordType", change.RecordType);
            writer.WriteString("changeType", change.ChangeType.ToString());
            writer.WriteStartArray("fields");
            foreach (var field in change.FieldChanges)
            {
                writer.WriteStartObject();
                writer.WriteString("fieldName", field.FieldName);
                writer.WriteString("oldValue", field.OldValue);
                writer.WriteString("newValue", field.NewValue);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }
}
