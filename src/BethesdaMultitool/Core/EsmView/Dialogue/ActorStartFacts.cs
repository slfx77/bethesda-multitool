namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What a speaker's base record (NPC_ or CREA) STORES, as data only; what a condition function returns for it is
///     each game's rules class's. Fields: its record type, its factions with their ranks (SNAM), its race (RNAM, NPC_
///     only), its class (CNAM, NPC_ only), its voice type (VTCK, Fallout 3 and New Vegas only), whether it is female
///     (NPC_ ACBS flags bit 0x01, xEdit's label; always false for a CREA, whose bit 0x01 is Biped) and its inventory
///     (CNTO item and count, summed per item). UsesTemplate: a Fallout 3 or New Vegas record with a TPLT, so its
///     factions, race, class, voice, sex and inventory may come from the template, which is not read here.
/// </summary>
internal sealed record ActorStartFacts(
    bool IsCreature,
    IReadOnlyDictionary<uint, sbyte> Factions,
    uint? Race,
    uint? Class,
    uint? VoiceType,
    bool IsFemale,
    IReadOnlyDictionary<uint, int> Items,
    bool UsesTemplate);
