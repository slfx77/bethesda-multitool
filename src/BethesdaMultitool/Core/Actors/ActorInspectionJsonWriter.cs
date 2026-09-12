using System.Text.Json;

namespace BethesdaMultitool.Core.Actors;

/// <summary>Writes actor inspection data without runtime reflection or graphics dependencies.</summary>
internal static class ActorInspectionJsonWriter
{
    /// <summary>Writes invariant actor fields, candidate provenance and any retained seeded preview without closing the output.</summary>
    /// <param name="output">Writable caller-owned stream; the writer flushes its JSON and leaves this stream open.</param>
    /// <param name="actor">One inspected actor with authored statistics, inventory trace and optional concrete generation.</param>
    /// <param name="source">Source label recorded verbatim in the machine-readable report.</param>
    /// <param name="playerLevel">Optional supplied preview level, retained under the legacy playerLevel JSON field for compatibility.</param>
    internal static void Write(Stream output, ActorInspection actor, string source, ushort? playerLevel)
    {
        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString("source", source);
        writer.WriteNumber("formId", actor.FormId);
        writer.WriteString("name", actor.Name);
        writer.WriteString("kind", actor.Kind);
        writer.WriteString("inventoryMode", actor.Generation is null ? "authored-and-eligible-candidates" : "seeded-preview");
        if (playerLevel is { } level) writer.WriteNumber("playerLevel", level);
        if (actor.InventoryNotice is { } notice) writer.WriteString("inventoryNotice", notice);
        writer.WriteStartArray("statistics");
        foreach (var statistic in actor.Statistics)
        {
            writer.WriteStartObject();
            writer.WriteString("key", statistic.Key);
            writer.WriteString("value", statistic.Value);
            if (statistic.Reference is { } reference) writer.WriteNumber("reference", reference);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteStartArray("inventory");
        foreach (var row in actor.Inventory)
        {
            writer.WriteStartObject();
            writer.WriteNumber("formId", row.ItemFormId);
            writer.WriteString("name", row.Name);
            writer.WriteNumber("count", row.Count);
            writer.WriteNumber("sourceActor", row.SourceActor);
            writer.WriteNumber("depth", row.Depth);
            writer.WriteString("status", row.Status);
            if (row.RequiredLevel is { } required) writer.WriteNumber("requiredLevel", required);
            if (row.ChanceNone is { } chance) writer.WriteNumber("chanceNone", chance);
            if (row.ResolvedChanceNone is { } resolvedChance) writer.WriteNumber("resolvedChanceNone", resolvedChance);
            if (row.Flags is { } flags) writer.WriteNumber("flags", flags);
            if (row.GlobalFormId is { } global) writer.WriteNumber("globalFormId", global);
            if (row.OwnerFormId is { } owner) writer.WriteNumber("ownerFormId", owner);
            if (row.ItemCondition is { } condition && float.IsFinite(condition)) writer.WriteNumber("condition", condition);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        if (actor.Generation is { } generation) WriteGeneration(writer, generation);
        writer.WriteEndObject();
    }

    /// <summary>Writes the seed, assumptions and exact concrete output independently of trace rows.</summary>
    /// <param name="writer">The caller-owned writer positioned within the actor report.</param>
    /// <param name="generation">The same immutable result passed to selected preview/export operations.</param>
    private static void WriteGeneration(Utf8JsonWriter writer, ActorInventoryGeneration generation)
    {
        writer.WriteStartObject("generation");
        writer.WriteString("algorithm", ActorInventoryGeneration.Algorithm);
        writer.WriteNumber("seed", generation.Seed);
        writer.WriteNumber("previewLevel", generation.Level);
        writer.WriteBoolean("complete", generation.Complete);
        writer.WriteStartArray("notices");
        foreach (var notice in generation.Notices) writer.WriteStringValue(notice);
        writer.WriteEndArray();
        writer.WriteStartArray("assumptions");
        foreach (var assumption in ActorInventoryGeneration.Assumptions) writer.WriteStringValue(assumption);
        writer.WriteEndArray();
        writer.WriteStartArray("items");
        foreach (var item in generation.Items)
        {
            writer.WriteStartObject();
            writer.WriteNumber("formId", item.ItemFormId);
            writer.WriteNumber("count", item.Count);
            if (item.OwnerFormId is { } owner) writer.WriteNumber("ownerFormId", owner);
            if (item.GlobalOrRank is { } global) writer.WriteNumber("ownerGlobalOrRank", global);
            if (item.ItemCondition is { } condition && float.IsFinite(condition)) writer.WriteNumber("condition", condition);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        writer.WriteEndObject();
    }
}
