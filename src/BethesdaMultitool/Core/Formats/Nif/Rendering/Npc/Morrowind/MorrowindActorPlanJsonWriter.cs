using System.Globalization;
using System.Text.Json;

namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Writes a <see cref="MorrowindActorPlan" /> as JSON with <see cref="Utf8JsonWriter" /> (no reflection: the CLI
///     is trimmed and reflection-based serialization throws there). The "rules" object is constant text naming, for
///     each rule of the composition, its source: read (Morrowind.exe, Steam 2026-6-15, with the claim ids), inferred,
///     measured, or ours (BMT's rule, with the read that would settle it), so every consumer of the JSON sees which
///     rules are the project's. None is read for the Xbox executable.
/// </summary>
internal static class MorrowindActorPlanJsonWriter
{
    /// <summary>The rule labels, in output order (design 6.10).</summary>
    internal static readonly (string Key, string Label)[] Rules =
    [
        ("wornSet",
            "read: auto-equip, one CLOT per type by value, one ARMO per type by rating, evictions, skirt and robe " +
            "last (A R3.16 to R3.19); NPCO stored order ours (A open 1)"),
        ("leveledLists", "ours: not rolled, not worn (the program rolls them first: A R3.15); owner decision"),
        ("armorRating",
            "read: A R3.17, A rule 1; its float rounding inferred (design 4.1.6); settings from GMST; defaults: " +
            "fUnarmoredBase1 0.05 and fUnarmoredBase2 0.1 the program's table (read; its falling back to them " +
            "inferred), the others ours"),
        ("autoCalculatedSkills", "ours: Light, Medium, Heavy Armor = iBaseArmorSkill, Unarmored 0 (A open 2)"),
        ("beastRestrictions", "read: CLOT INDX 15 or 16, ARMO INDX 0, 15 or 16 (A R6.1 to R6.3)"),
        ("layers",
            "read: three layers, covers, robe and skirt pre-covers, helmet removes hair (A R3.1 to R3.5, R3.9 to " +
            "R3.13)"),
        ("femaleParts", "read: CNAM, else BNAM; skin female, else male (A R4.1 to R4.4)"),
        ("raceSkin",
            "read: \".1st\" substring, FNAM race, vampire 0, a missing part leaves the slot empty (A R5.1 to R5.5); " +
            "object order ours (A R5.6)"),
        ("slotNodes",
            "read: X2 o X3 (A R1.1); a slot whose node the skeleton lacks draws nothing (A R1.1, R5.4): applied by " +
            "the view"),
        ("headAndHair",
            "read: BNAM into slot 0, KNAM into slot 1 (A R3.6); a missing BODY leaves the slot empty: inferred"),
        ("skeleton", "read: stored names cleared, then beast, female, default (B R7-2, R7-3)"),
        ("skeletonXFile", "read: the x file, which the program loads when its X<stem>.KF is there"),
        ("weapons", "read: not drawn at rest (B R9-4, R9-6)"),
        ("lights",
            "inferred: the record walk equips no light (A rule 1); an equipped light: slot 10, layer 2 (B R9-8)"),
        ("shapeNames", "read: Tri + side + part name, suffix walk (A R2.3 to R2.5): used by the view"),
        ("raceScale",
            "read: R x diag(W, W, H), skinned parts counter-scaled (B R10-1 to R10-5): applied by the view"),
        ("skinBlend", "read: linear (B R11-2): applied by the view"),
        ("pose", "measured: the skeleton's stored pose equals the Idle first frame (first design M15)"),
        ("creatures", "ours: the CREA's MODL alone, its equipment not drawn, XSCL not applied")
    ];

    /// <summary>
    ///     The rigid placement rule in rows (S the shape's own transform, K the part file's nodes between it and a node
    ///     root, N the slot node's translation and rotation, P the parent bone's world), written as the plan's
    ///     "placement" entry "rigidPlacement".
    /// </summary>
    internal const string RigidPlacementRule =
        "rigid parts, rows: S x K x N x P, on a left slot S x K x diag(-1, 1, 1) x N x P; a node root's own " +
        "translation, rotation and scale are dropped (its scale on the left: open); a shape root hangs in a new " +
        "identity node that takes N, keeping its own S (read: Morrowind.exe, the model cache builder and the part " +
        "attach)";

    /// <summary>The local rotation of a light at Shield Bone, by rows (read, B R9-8, A R1.2).</summary>
    private static readonly int[][] LightRotationRows =
    [
        [1, 0, 0],
        [0, 0, 1],
        [0, -1, 0]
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
        writer.WriteStartArray("skeletonFiles");
        foreach (var file in plan.SkeletonFiles)
        {
            writer.WriteStringValue(file);
        }

        writer.WriteEndArray();
        WriteRaceScale(writer, plan.RaceScale);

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

        writer.WriteStartArray("equipment");
        foreach (var item in plan.Equipment)
        {
            writer.WriteStartObject();
            writer.WriteString("item", item.ItemId);
            writer.WriteString("kind", item.Kind.ToString());
            writer.WriteNumber("type", item.Type);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        WriteParts(writer, plan.Parts);
        WriteSlots(writer, plan.Slots);

        writer.WriteStartArray("notes");
        foreach (var note in plan.Notes)
        {
            writer.WriteStartObject();
            writer.WriteString("kind", note.Kind.ToString());
            writer.WriteString("subject", note.Subject);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
        WritePlacement(writer);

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

    private static void WriteRaceScale(Utf8JsonWriter writer, MorrowindRaceScale? scale)
    {
        if (scale is not { } value)
        {
            writer.WriteNull("raceScale");
            return;
        }

        writer.WriteStartObject("raceScale");
        writer.WriteNumber("width", value.Width);
        writer.WriteNumber("height", value.Height);
        writer.WriteNumber("widthOffset", value.WidthOffset);
        writer.WriteNumber("heightOffset", value.HeightOffset);
        writer.WriteEndObject();
    }

    private static void WriteParts(Utf8JsonWriter writer, IReadOnlyList<MorrowindPlannedPart> parts)
    {
        writer.WriteStartArray("parts");
        foreach (var part in parts)
        {
            writer.WriteStartObject();
            writer.WriteString("slot", part.Slot.ToString());
            writer.WriteString("node", part.NodeName);
            writer.WriteString("side", SideName(part.Side));
            writer.WriteString("layer", part.Layer.ToString());
            writer.WriteString("bodyPart", part.BodyPartId);
            writer.WriteNumber("bodyPartIndex", part.BodyPartIndex);
            writer.WriteString("model", part.ModelPath);
            writer.WriteString("shapeName", part.ShapeName);
            writer.WriteString("source", part.Source.ToString());
            WriteStringOrNull(writer, "item", part.ItemId);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WriteSlots(Utf8JsonWriter writer, IReadOnlyList<MorrowindSlotState> slots)
    {
        writer.WriteStartArray("slots");
        foreach (var slot in slots)
        {
            writer.WriteStartObject();
            writer.WriteString("slot", slot.Slot.ToString());
            WriteStringOrNull(writer, "drawnLayer", slot.DrawnLayer?.ToString());
            writer.WriteStartArray("layers");
            foreach (var entry in slot.Layers)
            {
                writer.WriteStartObject();
                writer.WriteString("state", StateName(entry.State));
                if (entry.State == MorrowindSlotEntryState.BodyPart)
                {
                    WriteStringOrNull(writer, "bodyPart", entry.BodyPartId);
                    WriteStringOrNull(writer, "item", entry.ItemId);
                }
                else if (entry.State == MorrowindSlotEntryState.Light)
                {
                    WriteStringOrNull(writer, "item", entry.ItemId);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    private static void WritePlacement(Utf8JsonWriter writer)
    {
        writer.WriteStartObject("placement");
        writer.WriteString("leftSideMirror",
            "rigid parts on a left slot: world = parent x N x diag(-1, 1, 1), translation unmirrored (read: A R1.4 " +
            "to R1.6)");
        writer.WriteString("rigidPlacement", RigidPlacementRule);
        writer.WriteStartArray("lightRotationRows");
        foreach (var row in LightRotationRows)
        {
            writer.WriteStartArray();
            foreach (var value in row)
            {
                writer.WriteNumberValue(value);
            }

            writer.WriteEndArray();
        }

        writer.WriteEndArray();
        writer.WriteString("lightTranslation",
            "the light model's BoneOffset NiNode, else zero (read: B R9-8, A R1.2)");
        writer.WriteEndObject();
    }

    private static string StateName(MorrowindSlotEntryState state)
    {
        return state switch
        {
            MorrowindSlotEntryState.Covered => "covered",
            MorrowindSlotEntryState.BodyPart => "bodyPart",
            MorrowindSlotEntryState.Light => "light",
            _ => "empty"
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
