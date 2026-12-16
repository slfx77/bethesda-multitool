using BethesdaMultitool.Core.Formats.SaveGame.Decoding;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>
///     What the save changed of one of the player's values. The current value is the player's own plus all three.
/// </summary>
/// <param name="Name">The value's name.</param>
/// <param name="Permanent">Changes that stay: level-ups, implants, books, scripts.</param>
/// <param name="Temporary">Changes of the effects that act at the moment.</param>
/// <param name="Damage">What is lost until it is restored, at most 0 for most values.</param>
public sealed record SavedPlayerValue(string Name, float Permanent, float Temporary, float Damage);

/// <summary>The player's reference in a New Vegas save: values, perks, notes, quest log, items and effects.</summary>
public sealed class SavedPlayer
{
    private const byte CharacterChange = 1;
    private const int Health = 16;

    private readonly Dictionary<string, DecodedField> _fields;

    private SavedPlayer(IEnumerable<DecodedField> fields) =>
        _fields = fields.GroupBy(field => field.Name, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);

    /// <summary>The values that the save changed, in the game's order.</summary>
    public IReadOnlyList<SavedPlayerValue> Values
    {
        get
        {
            var temporary = Table("PLAYER_TEMPORARY_VALUES");
            var permanent = Table("PLAYER_PERMANENT_VALUES");
            var damage = (float[])Table("PLAYER_DAMAGE_VALUES").Clone();
            damage[Health] += _fields.GetValueOrDefault("PLAYER_HEALTH_DAMAGE")?.Value as float? ?? 0;
            return
            [
                .. Enumerable.Range(0, PlayerDecoder.ValueCount)
                    .Where(i => permanent[i] != 0 || temporary[i] != 0 || damage[i] != 0)
                    .Select(i => new SavedPlayerValue(FormFieldWriter.ActorValueName((byte)i), permanent[i],
                        temporary[i], damage[i]))
            ];

            float[] Table(string name) =>
                _fields.GetValueOrDefault(name)?.Value as float[] ?? new float[PlayerDecoder.ValueCount];
        }
    }

    /// <summary>The perks that the player took: the perk and its rank.</summary>
    public IReadOnlyList<SavedListEntry> Perks => Entries<SavedListEntry>("PLAYER_PERKS");

    /// <summary>The perks that companions give.</summary>
    public IReadOnlyList<SavedListEntry> CompanionPerks => Entries<SavedListEntry>("PLAYER_COMPANION_PERKS");

    /// <summary>The notes and holodisks that the player has.</summary>
    public IReadOnlyList<SavedListEntry> Notes => Entries<SavedListEntry>("PLAYER_NOTES");

    /// <summary>The quest log: the quest, the stage's number and the place of the log entry in the stage.</summary>
    public IReadOnlyList<SavedListEntry> QuestLog => Entries<SavedListEntry>("PLAYER_QUEST_LOG");

    /// <summary>The objectives that the player was given: the quest and the objective's number.</summary>
    public IReadOnlyList<SavedListEntry> Objectives => Entries<SavedListEntry>("PLAYER_OBJECTIVES");

    /// <summary>The effects that act on the player.</summary>
    public IReadOnlyList<SavedActiveEffect> Effects => Entries<SavedActiveEffect>("PLAYER_ACTIVE_EFFECTS");

    /// <summary>The changes of the player's inventory.</summary>
    public IReadOnlyList<SaveCarriedItem> Items => Entries<SaveCarriedItem>("REFR_INVENTORY");

    /// <summary>The player of a save, or null when its player's reference is missing or has another layout.</summary>
    public static SavedPlayer? Read(SaveFile save, Dictionary<int, DecodedFormData>? decodedForms,
        uint[] formIdArray)
    {
        for (var index = 0; index < save.ChangedForms.Count; index++)
        {
            var form = save.ChangedForms[index];
            if (form.ChangeType == CharacterChange &&
                form.RefId.ResolveFormId(formIdArray) == PlayerDecoder.PlayerReference &&
                decodedForms?.GetValueOrDefault(index) is { } decoded &&
                decoded.Fields.Exists(field => field.Name == "PLAYER_PERMANENT_VALUES"))
            {
                return new SavedPlayer(decoded.Fields);
            }
        }

        return null;
    }

    private IReadOnlyList<T> Entries<T>(string name) =>
        [.. (_fields.GetValueOrDefault(name)?.Children ?? []).Select(entry => entry.Value).OfType<T>()];
}
