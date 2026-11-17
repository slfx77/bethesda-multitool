using System.Globalization;
using System.Text.Json;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Writes a <see cref="MorrowindActorPlan" /> as JSON with <see cref="Utf8JsonWriter" /> (no reflection: the CLI
///     is trimmed and reflection-based serialization throws there). The "rules" object is constant text naming,
///     for each rule of the composition, whether it is measured from the files or the program's data, inferred, or
///     ours (BMT's rule until Morrowind.exe is read), so every consumer of the JSON sees which rules are the
///     project's.
/// </summary>
internal static class MorrowindActorPlanJsonWriter
{
    /// <summary>
    ///     The rule labels, in output order. The first eight are the design's (5.3); the next five name the
    ///     composition rules the design labels in its rule list (section 3) and the eight leave out; the last is
    ///     the stager's tail rule (MorrowindActorComposer, step 7).
    /// </summary>
    internal static readonly (string Key, string Label)[] Rules =
    [
        ("slotTable", "measured: Morrowind.exe data; its use inferred"),
        ("raceSkin", "measured table; its use inferred; selection ours"),
        ("itemPrecedence", "ours"),
        ("leftSideMirror", "ours"),
        ("leveledLists", "ours: not drawn"),
        ("weaponsAndLights", "ours: not drawn"),
        ("beastFootwear", "ours"),
        ("pose", "measured: Idle first frame"),
        ("skeleton", "measured: the MODL as stored; base_anim.nif for an empty MODL inferred, for women too ours"),
        ("headAndHair", "measured: BNAM and KNAM"),
        ("femaleFallback", "ours: a female slot without a female part takes the male part"),
        ("itemPartWithoutBody", "inferred: covers its slot with nothing"),
        ("scale", "ours: XSCL and the race height and weight not applied"),
        ("raceWithoutTail", "ours: a race with no tail part in either sex skips the skin table's tail row; read R5")
    ];

    /// <summary>Writes <paramref name="plan" /> to <paramref name="output" />, which stays open.</summary>
    /// <param name="output">A writable caller-owned stream; the writer flushes its JSON and leaves it open.</param>
    /// <param name="plan">The composed (or refused) actor.</param>
    /// <param name="sourcePath">The source recorded verbatim.</param>
    internal static void Write(Stream output, MorrowindActorPlan plan, string sourcePath)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(plan);
        using var writer = new Utf8JsonWriter(output, new JsonWriterOptions { Indented = true });
        writer.WriteStartObject();
        writer.WriteString("game", "Morrowind");
        writer.WriteString("source", sourcePath);

        writer.WriteStartObject("actor");
        writer.WriteString("id", plan.ActorId);
        writer.WriteString("formId", string.Create(CultureInfo.InvariantCulture, $"0x{plan.FormId:X8}"));
        writer.WriteString("kind", plan.IsCreature ? "Creature" : "NPC");
        WriteStringOrNull(writer, "name", plan.Name);
        WriteStringOrNull(writer, "race", plan.RaceId);
        writer.WriteBoolean("female", plan.IsFemale);
        writer.WriteBoolean("beast", plan.IsBeast);
        writer.WriteEndObject();

        WriteStringOrNull(writer, "skeleton", plan.SkeletonPath);
        if (plan.Refusal == MorrowindActorRefusal.None)
        {
            writer.WriteNull("refusal");
        }
        else
        {
            writer.WriteStartObject("refusal");
            writer.WriteString("kind", plan.Refusal.ToString());
            WriteStringOrNull(writer, "subject", plan.RefusalSubject);
            writer.WriteEndObject();
        }

        writer.WriteStartArray("parts");
        foreach (var part in plan.Parts)
        {
            writer.WriteStartObject();
            writer.WriteString("slot", part.Slot.ToString());
            writer.WriteString("node", part.NodeName);
            writer.WriteString("side", SideName(part.Side));
            writer.WriteString("bodyPart", part.BodyPartId);
            writer.WriteString("model", part.ModelPath);
            writer.WriteString("source", part.Source.ToString());
            WriteStringOrNull(writer, "item", part.ItemId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartArray("notes");
        foreach (var note in plan.Notes)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", note.Kind.ToString());
            writer.WriteString("subject", note.Subject);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();

        writer.WriteStartObject("rules");
        foreach (var (key, label) in Rules)
        {
            writer.WriteString(key, label);
        }

        writer.WriteEndObject();
        writer.WriteEndObject();
        writer.Flush();
    }

    /// <summary>"none", "right" or "left" for the program table's -1, 0 and 1.</summary>
    internal static string SideName(int side)
    {
        return side switch
        {
            0 => "right",
            1 => "left",
            _ => "none"
        };
    }

    private static void WriteStringOrNull(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is null)
        {
            writer.WriteNull(name);
        }
        else
        {
            writer.WriteString(name, value);
        }
    }
}
