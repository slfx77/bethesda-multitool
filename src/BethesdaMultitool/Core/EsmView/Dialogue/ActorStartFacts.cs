namespace BethesdaMultitool.Core.EsmView.Dialogue;

/// <summary>
///     What a speaker's base record (NPC_ or CREA) STORES, as data only; what a condition function returns for it is
///     each game's rules class's. Fields: its record type, its factions with their ranks (SNAM), its race (RNAM, NPC_
///     only), its class (CNAM, NPC_ only), its voice type (VTCK, Fallout 3 and New Vegas only), whether it is female
///     (NPC_ ACBS flags bit 0x01, xEdit's label; always false for a CREA, whose bit 0x01 is Biped) and its inventory
///     (CNTO item and count, summed per item). Template: a Fallout 3 or New Vegas record's ACBS template flags and
///     TPLT, and for each group a condition reads, which record supplies it (its own, the actor its template chain
///     ends at, or none: <see cref="ActorTemplateSources" />); <see cref="ActorTemplateSources.None" /> for Oblivion.
///     The record's own lists are kept whatever its flags: the rules read them only for a group it authors.
/// </summary>
internal sealed record ActorStartFacts(
    bool IsCreature,
    IReadOnlyDictionary<uint, sbyte> Factions,
    uint? Race,
    uint? Class,
    uint? VoiceType,
    bool IsFemale,
    IReadOnlyDictionary<uint, int> Items,
    ActorTemplateSources Template);
