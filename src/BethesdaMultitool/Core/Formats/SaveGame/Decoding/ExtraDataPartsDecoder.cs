using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes the kinds of extra data that hold the data of another class (ExtraDataList::SaveGame and the functions it
///     calls). Their parts become the entry's children.
/// </summary>
internal static class ExtraDataPartsDecoder
{
    private static readonly FieldLayout Trespass = new("", "Package:r");
    private static readonly FieldLayout Teleport = new("", "Position:v Rotation:v Flags:b Door:r");
    private static readonly FieldLayout LeveledCreature = new("", "OriginalBase:r Template:r ChangedParts:x");
    private static readonly FieldLayout MagicTarget = new("", "Reference:r");
    private static readonly FieldLayout Swimming = new("", "LeaderLocation:v LeaderNavMesh:r LeaderState:n");

    /// <summary>Reads one entry. False when the data cannot be followed any further.</summary>
    internal static bool Read(ref FormDataReader r, DecodedFormData parts, byte type, bool ofCharacter)
    {
        switch (type)
        {
            case 0x1A:
                // A package made during play follows with its whole definition, which is not read.
                Trespass.Read(ref r, parts);
                return parts.Fields is [{ Value: SaveRefId { IsNull: true } }];
            case 0x2B:
                Teleport.Read(ref r, parts);
                return true;
            case 0x2E:
                ReadLeveledCreature(ref r, parts, ofCharacter);
                return true;
            case 0x33:
                MagicTarget.Read(ref r, parts);
                ActiveEffectDecoder.ReadList(ref r, parts, "Effects");
                return true;
            case 0x45:
                FieldLayout.ReadList(ref r, parts, "Hits", "f");
                return true;
            case 0x70:
                ActorPackageDecoder.ReadProgress(ref r, parts);
                return true;
            case 0x8B:
                Swimming.Read(ref r, parts);
                FieldLayout.ReadList(ref r, parts, "Crumbs", "vrvrb");
                return true;
            default:
                return false;
        }
    }

    /// <summary>An actor from a leveled list has a base record of its own, whose changed parts follow.</summary>
    private static void ReadLeveledCreature(ref FormDataReader r, DecodedFormData parts, bool ofCharacter)
    {
        LeveledCreature.Read(ref r, parts);
        if (parts.Fields.Count < 3 || parts.Fields[2].Value is not uint changed || changed == 0)
        {
            return;
        }

        if (ofCharacter)
        {
            QuestNpcDecoder.DecodeNpc(ref r, changed, parts);
        }
        else
        {
            QuestNpcDecoder.DecodeCreature(ref r, changed, parts);
        }
    }
}
