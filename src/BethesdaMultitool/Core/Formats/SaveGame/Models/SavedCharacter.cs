using BethesdaMultitool.Core.Formats.Esm.Models.Records.Character;
using BethesdaMultitool.Core.Formats.SaveGame.Decoding;

namespace BethesdaMultitool.Core.Formats.SaveGame.Models;

/// <summary>What the values of a <see cref="SavedCharacterPart" /> are.</summary>
public enum SavedCharacterValue
{
    /// <summary>A text.</summary>
    Text,

    /// <summary>One record ID.</summary>
    Record,

    /// <summary>A list of record IDs.</summary>
    Records,

    /// <summary>A number.</summary>
    Number,

    /// <summary>A list of numbers.</summary>
    Numbers,

    /// <summary>A color packed as the record's HCLR: red in the low byte.</summary>
    Color
}

/// <summary>One part of the player: what the save changed it to, and what the master file has.</summary>
/// <param name="Name">The part's name.</param>
/// <param name="Kind">What the two values are.</param>
/// <param name="Saved">The saved value, or null when the save did not change the part.</param>
/// <param name="Master">The master file's value, or null when no master file is loaded or it has none.</param>
public sealed record SavedCharacterPart(string Name, SavedCharacterValue Kind, object? Saved, object? Master);

/// <summary>
///     Puts the player of a Fallout 3 or New Vegas save together. A save holds only the parts that changed, so each
///     part stands beside the master file's.
/// </summary>
public static class SavedCharacter
{
    /// <summary>The player's NPC_ record in both games.</summary>
    public const uint PlayerRecord = 0x00000007;

    private const byte NpcChange = 10;

    /// <summary>Reads every part from the save's changed player record and from the master file's record.</summary>
    public static IReadOnlyList<SavedCharacterPart> Read(SaveFile save, Dictionary<int, DecodedFormData>? decodedForms,
        uint[] formIdArray, NpcRecord? master)
    {
        var fields = Fields(save, decodedForms, formIdArray);
        var name = save.Header.PlayerName;
        return
        [
            new("Name", SavedCharacterValue.Text, string.IsNullOrEmpty(name) ? null : name, master?.FullName),
            new("Sex", SavedCharacterValue.Text, Sex(Value("NPC_GENDER") as byte?), Sex(master?.Stats?.Flags & 1)),
            Record("Race", "NPC_RACE", master?.Race),
            Record("Class", "NPC_CLASS", master?.Class),
            Numbers("Attributes", "ACTOR_BASE_ATTRIBUTES", master?.SpecialStats),
            Numbers("Skills", "NPC_SKILLS", master?.Skills),
            Record("Hair", "FACE_HAIR", master?.HairFormId),
            Record("Eyes", "FACE_EYES", master?.EyesFormId),
            new("Hair length", SavedCharacterValue.Number, Value("FACE_HAIR_LENGTH"), master?.HairLength),
            new("Hair color", SavedCharacterValue.Color, Value("FACE_HAIR_COLOR"), master?.HairColor),
            new("Head parts", SavedCharacterValue.Records, HeadParts(), master?.HeadPartFormIds?.ToArray()),
            Numbers("Face shape", "FACE_SHAPE", master?.FaceGenGeometrySymmetric),
            Numbers("Face asymmetry", "FACE_ASYMMETRY", master?.FaceGenGeometryAsymmetric),
            Numbers("Face skin", "FACE_SKIN", master?.FaceGenTextureSymmetric)
        ];

        object? Value(string field) => fields.GetValueOrDefault(field)?.Value;

        uint? Resolve(object? value) => value is SaveRefId { IsNull: false } record
            ? record.ResolveFormId(formIdArray)
            : null;

        uint[]? HeadParts() => fields.GetValueOrDefault("FACE_HEAD_PARTS") is { } list
            ? (list.Children ?? []).Select(part => Resolve(part.Value)).OfType<uint>().ToArray()
            : null;

        SavedCharacterPart Record(string part, string field, uint? original) =>
            new(part, SavedCharacterValue.Record, Resolve(Value(field)), original);

        SavedCharacterPart Numbers(string part, string field, Array? original) =>
            new(part, SavedCharacterValue.Numbers, Value(field) as Array, original);
    }

    private static string? Sex(uint? value) => value switch
    {
        null => null,
        0 => "Male",
        _ => "Female"
    };

    /// <summary>The fields of the changed player record by name, those inside the face part included.</summary>
    private static Dictionary<string, DecodedField> Fields(SaveFile save,
        Dictionary<int, DecodedFormData>? decodedForms, uint[] formIdArray)
    {
        var fields = new Dictionary<string, DecodedField>(StringComparer.Ordinal);
        for (var index = 0; index < save.ChangedForms.Count; index++)
        {
            var form = save.ChangedForms[index];
            if (form.ChangeType != NpcChange || form.RefId.ResolveFormId(formIdArray) != PlayerRecord)
            {
                continue;
            }

            foreach (var field in decodedForms?.GetValueOrDefault(index)?.Fields ?? [])
            {
                fields[field.Name] = field;
                foreach (var part in field.Name == "NPC_FACE" ? field.Children ?? [] : [])
                {
                    fields[part.Name] = part;
                }
            }
        }

        return fields;
    }
}
