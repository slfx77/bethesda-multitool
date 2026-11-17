namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>Where a planned part comes from.</summary>
internal enum MorrowindPartSource
{
    /// <summary>The NPC's BNAM head part.</summary>
    Head,

    /// <summary>The NPC's KNAM hair part.</summary>
    Hair,

    /// <summary>A skin BODY part of the NPC's race and sex.</summary>
    RaceSkin,

    /// <summary>A part a worn CLOT names.</summary>
    Clothing,

    /// <summary>A part a worn ARMO names.</summary>
    Armor
}

/// <summary>Why an actor is not composed; <see cref="None" /> for a composed actor.</summary>
internal enum MorrowindActorRefusal
{
    /// <summary>Composed.</summary>
    None,

    /// <summary>No NPC_ or CREA definition has the FormID (or it is deleted).</summary>
    ActorNotFound,

    /// <summary>The NPC's RNAM names no RACE with a RADT the reader understood.</summary>
    RaceNotFound,

    /// <summary>The NPC's BNAM names no BODY with a model.</summary>
    HeadNotFound,

    /// <summary>The NPC's KNAM names no BODY with a model.</summary>
    HairNotFound,

    /// <summary>
    ///     The race has no skin BODY of the actor's sex for a skin row (a woman falls back to the man's part); the
    ///     tail row is skipped for a race with no tail part in either sex.
    /// </summary>
    RaceSkinPartNotFound,

    /// <summary>A worn item's part names a BODY that is missing or has no model.</summary>
    ItemBodyPartNotFound,

    /// <summary>The skeleton NIF is not in the archives (set by the scene package, MW-ACTORS-VIEW).</summary>
    SkeletonNotFound,

    /// <summary>A part's NIF is not in the archives, or a creature has no MODL.</summary>
    PartModelNotFound,

    /// <summary>The skeleton has no node a planned part hangs from (set by the scene package).</summary>
    SlotNodeNotFound
}

/// <summary>What a composed plan leaves out or decides by a rule of ours, stated rather than hidden.</summary>
internal enum MorrowindActorNoteKind
{
    /// <summary>A leveled list (LEVI): not drawn, no entry chosen (ours, owner decision O1).</summary>
    LeveledListNotChosen,

    /// <summary>A weapon: not drawn (ours: a still with the weapon away, owner decision O2).</summary>
    WeaponNotDrawn,

    /// <summary>A light (a torch): not drawn (ours).</summary>
    LightNotDrawn,

    /// <summary>A worn item that names no body part (rings, amulets, belts), or a part INDX outside 0..26.</summary>
    ItemWithoutParts,

    /// <summary>Boots or shoes on a beast race: skipped (ours, read R6).</summary>
    BeastCannotWear,

    /// <summary>A slot another item holds by our precedence (subject "item@slot").</summary>
    SlotTakenByEarlierItem,

    /// <summary>An item part naming no BODY: the slot is covered with nothing (Inferred, read R3).</summary>
    SlotCoveredWithoutPart,

    /// <summary>
    ///     Reserved: an inventory id that no ARMO, CLOT, WEAP, LIGH or LEVI defines is silent today (misc items,
    ///     ingredients, keys).
    /// </summary>
    ItemNotFound,

    /// <summary>A creature's weapon or armor: a creature is its one NIF.</summary>
    CreatureEquipmentNotDrawn,

    /// <summary>A female slot drawn with the male part (ours, read R4 and R5).</summary>
    FemalePartFromMale
}

/// <summary>One part of a composed actor: the slot, the skeleton node it hangs from and the BODY drawn there.</summary>
/// <param name="Slot">The INDX slot.</param>
/// <param name="NodeName">The skeleton node of the slot (<see cref="MorrowindSlotTable.NodeName" />).</param>
/// <param name="Side">-1 none, 0 right, 1 left (<see cref="MorrowindSlotTable.Side" />).</param>
/// <param name="BodyPartId">The BODY id as the referring field stores it.</param>
/// <param name="ModelPath">The BODY's model as a "meshes\" virtual path.</param>
/// <param name="Source">Where the part comes from.</param>
/// <param name="ItemId">The worn item's id for a clothing or armor part; null otherwise.</param>
internal sealed record MorrowindPlannedPart(
    MorrowindPartSlot Slot,
    string NodeName,
    int Side,
    string BodyPartId,
    string ModelPath,
    MorrowindPartSource Source,
    string? ItemId);

/// <summary>One note of a plan.</summary>
/// <param name="Kind">What the note says.</param>
/// <param name="Subject">The item, slot or "item@slot" it is about.</param>
internal sealed record MorrowindActorNote(MorrowindActorNoteKind Kind, string Subject);

/// <summary>
///     The composition of one Morrowind actor (NPC_ or CREA): its skeleton, the BODY part on each slot and why,
///     and what was left out. Built by <see cref="MorrowindActorComposer" />; a refused plan keeps the parts found
///     before the refusal, and callers draw nothing for it.
/// </summary>
internal sealed record MorrowindActorPlan
{
    /// <summary>The NAME id as stored.</summary>
    public required string ActorId { get; init; }

    /// <summary>The record's FormID.</summary>
    public required uint FormId { get; init; }

    /// <summary>Whether the actor is a CREA.</summary>
    public required bool IsCreature { get; init; }

    /// <summary>FNAM.</summary>
    public string? Name { get; init; }

    /// <summary>The NPC's RNAM as stored; null for a creature.</summary>
    public string? RaceId { get; init; }

    /// <summary>Whether the NPC's FLAG has the female bit.</summary>
    public bool IsFemale { get; init; }

    /// <summary>Whether the NPC's race has the RADT beast flag.</summary>
    public bool IsBeast { get; init; }

    /// <summary>The skeleton (or creature) NIF as a "meshes\" virtual path; null when refused before it.</summary>
    public string? SkeletonPath { get; init; }

    /// <summary>The planned parts, by slot number, then source.</summary>
    public IReadOnlyList<MorrowindPlannedPart> Parts { get; init; } = [];

    /// <summary>The notes in the order the composition met them.</summary>
    public IReadOnlyList<MorrowindActorNote> Notes { get; init; } = [];

    /// <summary>Why the actor is not composed; <see cref="MorrowindActorRefusal.None" /> when it is.</summary>
    public MorrowindActorRefusal Refusal { get; init; }

    /// <summary>The id, path or "race/part" the refusal names.</summary>
    public string? RefusalSubject { get; init; }
}
