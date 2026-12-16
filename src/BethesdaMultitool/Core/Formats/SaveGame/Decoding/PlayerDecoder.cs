using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes what PlayerCharacter::SaveGame of New Vegas adds to the player's reference: three tables of values in
///     front of the part that every actor has, and behind it the perks, the notes, the quest log and more.
/// </summary>
internal static class PlayerDecoder
{
    /// <summary>The player's reference in every save.</summary>
    internal const uint PlayerReference = 0x00000014;

    /// <summary>The number of values that an actor has in New Vegas.</summary>
    internal const int ValueCount = 77;

    private const int StoredNumber = sizeof(float) + 1;
    private const byte Pipe = 0x7C;

    private static readonly FieldLayout Mover = new("PLAYER_MOVER_",
        "SIDE:v MODE:x LAST_TURN:n MIN_TURN_TIME:f");

    private static readonly FieldLayout State = new("PLAYER_",
        """
        THIRD_PERSON:b TEMPORARY_THIRD_PERSON:b ALWAYS_RUN:b AUTO_MOVE:b SLEEP_TIME:n SECONDS_RUNNING:f
        SECONDS_SWIMMING:f SECONDS_SNEAKING:f ACTOR_IN_SNEAK_RANGE:b GREETING:b GREET_TIMER:f HOURS_TO_SLEEP:n
        MURDER:b STOLEN_SOLD:n ATTACKED:b BLOCK_ACTIVATE:b IS_YOUNG:b IS_TODDLER:b SIT_HEADING:f MAP_MARKER:v
        EYE_HEIGHT:f TRAININGS:n SKILL_ADVANCE:n SLEEPING:b FIELD_OF_VIEW:f FIRST_PERSON_FIELD_OF_VIEW:f
        WORLD_FIELD_OF_VIEW:f CHARACTER_GENERATION:b PROJECTILE_TIMER:f PLAYING_TIME:n CONTROLS_DISABLED:b
        CHASED:b GRAB_TYPE:n GRAB_WEIGHT:f GRAB_DISTANCE:f COMBAT_PURSUE:n SHOW_QUEST_ITEMS:b
        THIRD_PERSON_SWITCH_BACK:b CAN_FAST_TRAVEL:b CHARACTER_SEED:x GLOBAL_SEED:x COMBAT_TIMER:f YIELD_TIMER:f
        STEAL_WARNINGS:n STEAL_WARNING_TIMER:f PICKPOCKET_WARNINGS:n PICKPOCKET_WARNING_TIMER:f SPEAKING:b
        MEGATON_DESTROYED:b TEMPORARY_FIRST_PERSON:b FIRST_PERSON_SWITCH_BACK:b CAN_USE_POWER_ARMOR:b
        HOSTILE_DETECTION:b SANDMAN_DETECTION:n BLOCK_ACTIVATE_TIMER:f CRIMES_0:n CRIMES_1:n CRIMES_2:n CRIMES_3:n
        CRIMES_4:n READY_TO_LEVEL_UP:b NEXT_LEVEL_EXPERIENCE:n ACTIVE_QUEST:r CLASS:r MAP_MARKER_WORLDSPACE:r
        REGION:r REGION_WORLDSPACE:r CONVERSATION:r AI_CONVERSATION:r GRABBED_OBJECT:r LAST_EXTERIOR_DOOR:r
        AUTO_AIM_ACTOR:r TARGET_ACTOR:r
        """);

    private static readonly FieldLayout Caravan = new("PLAYER_CARAVAN_",
        "CAPS_WON:n CAPS_LOST:n GAMES_WON:n GAMES_LOST:n LARGEST_WINNING:n");

    private static readonly FieldLayout Fight = new("PLAYER_", "COMBAT_GROUP:x CAMERA_SHAKE:f CAMERA_SHAKE_TIME:f");

    private static readonly FieldLayout Modes = new("PLAYER_",
        """
        HARDCORE:b ALWAYS_HARDCORE:b CAN_WAIT:b HOTKEY_1_AMMO:x HOTKEY_2_AMMO:x HOTKEY_3_AMMO:x HOTKEY_4_AMMO:x
        HOTKEY_5_AMMO:x HOTKEY_6_AMMO:x HOTKEY_7_AMMO:x HOTKEY_8_AMMO:x
        """);

    /// <summary>
    ///     Reads the changes of the player's values: temporary, permanent and damage, and the damage of the health,
    ///     which the game keeps apart. False when the data holds no such tables, as in another game's save; nothing of
    ///     the record can be read then.
    /// </summary>
    internal static bool DecodeValues(ref FormDataReader r, DecodedFormData result)
    {
        if (!HoldsValues(ref r))
        {
            FormFieldWriter.AddRawBlobField(ref r, result, "PLAYER_DATA", "The player's record in an unknown layout");
            return false;
        }

        AddValues(ref r, result, "PLAYER_TEMPORARY_VALUES");
        AddValues(ref r, result, "PLAYER_PERMANENT_VALUES");
        AddValues(ref r, result, "PLAYER_DAMAGE_VALUES");
        FormFieldWriter.AddFloatField(ref r, result, "PLAYER_HEALTH_DAMAGE");
        return true;
    }

    /// <summary>Reads what PlayerMover adds to the movement state.</summary>
    internal static void DecodeMover(ref FormDataReader r, DecodedFormData result) => Mover.Read(ref r, result);

    /// <summary>Reads everything behind the part that every actor has.</summary>
    internal static void DecodeState(ref FormDataReader r, uint flags, DecodedFormData result)
    {
        if (FormFieldWriter.HasFlag(flags, 0x10000000))
        {
            RefrDecoder.DecodeRefrAnimation(ref r, result);
        }

        State.Read(ref r, result);
        FieldLayout.ReadList(ref r, result, "PLAYER_TOPICS", "r");
        FieldLayout.ReadList(ref r, result, "PLAYER_NOTES", "r");
        SharedFieldDecoder.DecodeInventory(ref r, result, "PLAYER_LAUNCHER_AMMO");
        FieldLayout.ReadList(ref r, result, "PLAYER_PERCEIVED_ACTORS", "rbb");
        FieldLayout.ReadList(ref r, result, "PLAYER_PERKS", "rb");
        FieldLayout.ReadList(ref r, result, "PLAYER_ACTIONS", "nfr");
        FieldLayout.ReadList(ref r, result, "PLAYER_CASINOS", "xnh");
        FieldLayout.ReadList(ref r, result, "PLAYER_CARAVAN_CARDS", "r");
        FieldLayout.ReadList(ref r, result, "PLAYER_CARAVAN_DECK", "r");
        Caravan.Read(ref r, result);
        FieldLayout.ReadList(ref r, result, "PLAYER_QUEST_LOG", "rbb");
        FieldLayout.ReadList(ref r, result, "PLAYER_OBJECTIVES", "rn");
        ActiveEffectDecoder.ReadList(ref r, result, "PLAYER_ACTIVE_EFFECTS");
        Fight.Read(ref r, result);
        FieldLayout.ReadList(ref r, result, "PLAYER_COMPANION_PERKS", "rb");
        Modes.Read(ref r, result);

        // Script::SavePendingReferences: what scripts asked for and the next frame does.
        FieldLayout.ReadList(ref r, result, "PLAYER_REFERENCES_TO_ENABLE", "r");
        FieldLayout.ReadList(ref r, result, "PLAYER_REFERENCES_TO_DISABLE", "r");
        FieldLayout.ReadList(ref r, result, "PLAYER_REFERENCES_TO_DELETE", "r");
        FieldLayout.ReadList(ref r, result, "PLAYER_REFERENCES_TO_FADE_OUT", "r");
    }

    private static bool HoldsValues(ref FormDataReader r)
    {
        const int numbers = 3 * ValueCount + 1;
        if (!r.HasData(numbers * StoredNumber))
        {
            return false;
        }

        var start = r.Position;
        var separated = true;
        for (var i = 1; i <= numbers && separated; i++)
        {
            r.Seek(start + i * StoredNumber - 1);
            separated = r.PeekByte() == Pipe;
        }

        r.Seek(start);
        return separated;
    }

    private static void AddValues(ref FormDataReader r, DecodedFormData result, string name)
    {
        var start = r.Position;
        var values = new float[ValueCount];
        var changed = new List<DecodedField>();
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = r.ReadFloat();
            r.TrySkipPipe();
            if (values[i] != 0)
            {
                changed.Add(new DecodedField
                {
                    Name = FormFieldWriter.ActorValueName((byte)i),
                    Value = values[i],
                    DisplayValue = FormFieldWriter.FormatFloat(values[i]),
                    DataOffset = r.Position - StoredNumber,
                    DataLength = StoredNumber
                });
            }
        }

        result.Fields.Add(new DecodedField
        {
            Name = name,
            Value = values,
            DisplayValue = $"{changed.Count} changed",
            DataOffset = start,
            DataLength = r.Position - start,
            Children = changed
        });
    }
}
