using BethesdaMultitool.Core.Formats.SaveGame.Models;
using BethesdaMultitool.Core.Formats.SaveGame.Reading;

namespace BethesdaMultitool.Core.Formats.SaveGame.Decoding;

/// <summary>
///     Decodes the part that changed NPC_ and CREA records share, in the order TESActorBase::SaveGame writes it
///     (0x8242EAC0 in the 2010-8-22 MemDebug executable): form flags, base data, spells, attributes, AI data, name.
///     The order is not that of the change flag bits.
/// </summary>
internal static class ActorBaseDecoder
{
    /// <summary>Reads every shared part that <paramref name="flags" /> marks as changed.</summary>
    internal static void Decode(ref FormDataReader r, uint flags, DecodedFormData result)
    {
        if (FormFieldWriter.HasFlag(flags, 0x00000001)) // FORM_FLAGS, from TESForm::SaveGame
        {
            FormFieldWriter.AddUInt32Field(ref r, result, "FORM_FLAGS");
        }

        if (FormFieldWriter.HasFlag(flags, 0x00000002)) // ACTOR_BASE_DATA
        {
            SharedFieldDecoder.DecodeActorBaseData(ref r, result);
        }

        if (FormFieldWriter.HasFlag(flags, 0x00000010)) // ACTOR_BASE_SPELLLIST
        {
            SharedFieldDecoder.DecodeSpellList(ref r, result);
        }

        if (FormFieldWriter.HasFlag(flags, 0x00000004)) // ACTOR_BASE_ATTRIBUTES
        {
            SharedFieldDecoder.DecodeActorBaseAttributes(ref r, result);
        }

        if (FormFieldWriter.HasFlag(flags, 0x00000008)) // ACTOR_BASE_AIDATA
        {
            SharedFieldDecoder.DecodeActorBaseAiData(ref r, result);
        }

        if (FormFieldWriter.HasFlag(flags, 0x00000020)) // ACTOR_BASE_FULLNAME
        {
            FormFieldWriter.AddLenStringField(ref r, result, "ACTOR_BASE_FULLNAME");
        }
    }
}
