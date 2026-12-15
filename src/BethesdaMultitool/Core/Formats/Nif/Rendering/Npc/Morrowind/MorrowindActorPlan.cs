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

    /// <summary>A part an equipped CLOT names.</summary>
    Clothing,

    /// <summary>A part an equipped ARMO names.</summary>
    Armor,

    /// <summary>An equipped light (only through owner decision O4; the record walk equips none).</summary>
    Light
}

/// <summary>The program's three part layers per slot, numbered as the BODY's BYDT type (A R3.1).</summary>
internal enum MorrowindPartLayer
{
    /// <summary>BYDT type 0: the race skin, head and hair.</summary>
    Skin = 0,

    /// <summary>BYDT type 1: clothing parts.</summary>
    Clothing = 1,

    /// <summary>BYDT type 2: armor parts (and an equipped light, B R9-8).</summary>
    Armor = 2
}

/// <summary>Why an actor is not composed; <see cref="None" /> for a composed actor.</summary>
internal enum MorrowindActorRefusal
{
    /// <summary>Composed.</summary>
    None,

    /// <summary>No NPC_ or CREA definition has the FormID (or it is deleted).</summary>
    ActorNotFound,

    /// <summary>The NPC's RNAM names no RACE (ours: the program's behavior for it is not read).</summary>
    RaceNotFound,

    /// <summary>A creature with an empty MODL (ours).</summary>
    CreatureModelMissing,

    /// <summary>The skeleton NIF is not in the archives (reserved for the view package, MW-ACTORS-VIEW).</summary>
    SkeletonNotFound,

    /// <summary>A part's NIF is not in the archives (reserved for the view package).</summary>
    PartModelNotFound,

    /// <summary>
    ///     The skeleton loaded but none of the NPC's planned parts could be drawn (set by the view package,
    ///     MW-ACTORS-VIEW; ours: the game shows such an actor as nothing, and the viewer cannot publish an empty
    ///     scene); the subject is the count of planned parts.
    /// </summary>
    NoPartDrawable,

    /// <summary>
    ///     The creature's model loaded but holds nothing to draw (set by the view package, MW-ACTORS-VIEW; ours).
    /// </summary>
    CreatureNothingDrawable
}

/// <summary>What a composed plan leaves out or decides, with the source of each rule.</summary>
internal enum MorrowindActorNoteKind
{
    /// <summary>
    ///     A leveled list: not rolled, not worn (ours, owner decision O1; A R3.15: the program rolls them).
    /// </summary>
    LeveledListNotRolled,

    /// <summary>A weapon: not drawn at rest (read, B R9-4, R9-6).</summary>
    WeaponNotDrawnAtRest,

    /// <summary>A light: the record walk equips none (inferred, design 4.1.3; owner decision O4).</summary>
    LightNotEquippedByRecordWalk,

    /// <summary>A CLOT or ARMO the auto-equip does not choose (read, A R3.16, R3.17).</summary>
    NotChosenByAutoEquip,

    /// <summary>
    ///     An equipped item removed by a later one (read, A R3.18); subject "&lt;evicted&gt; by &lt;new&gt;".
    /// </summary>
    EvictedByLaterItem,

    /// <summary>An item a beast race cannot wear, by its INDX (read, A R6.2, R6.3).</summary>
    BeastCannotWear,

    /// <summary>An equipped item placing no part: a belt, ring or amulet, or no INDX (read, A R3.11).</summary>
    ItemWithoutParts,

    /// <summary>A part dropped on a Covered entry of its layer (read, A R3.4); subject "item@slot".</summary>
    PartRefusedByCover,

    /// <summary>An ARMO part of INDX 0 emptied the hair (read, A R3.13); subject the item.</summary>
    HairRemovedByHelmet,

    /// <summary>A non-empty BNAM or CNAM naming no BODY (inferred, A open 5); subject "item@slot:id".</summary>
    BodyPartNotFound,

    /// <summary>A BNAM or KNAM naming no BODY: nothing placed (inferred); subject the id.</summary>
    HeadOrHairNotFound,

    /// <summary>An INDX above 26: skipped (ours: the program has no bound, A R3.12); subject "item@index".</summary>
    PartIndexOutOfRange,

    /// <summary>A part after the first seven: ignored (read, A R3.12); subject "item@slot".</summary>
    PartBeyondSeventhIgnored,

    /// <summary>An item or BODY whose data has an unreadable length (ours); subject the item or BODY id.</summary>
    ItemDataMissing,

    /// <summary>A female slot drawn with the male part (read, A R4.1, R4.4); subject the slot name.</summary>
    FemalePartFromMale,

    /// <summary>
    ///     An autocalculated NPC's armor rated with assumed skills (ours, A open 2; owner decision O5); subject the
    ///     actor id.
    /// </summary>
    AutoCalculatedSkillsAssumed,

    /// <summary>
    ///     A game setting missing, of another kind or 0 took its default (ours, design D4); subject the setting.
    /// </summary>
    GameSettingDefaulted,

    /// <summary>A creature's weapon or armor: a creature is its one model (ours).</summary>
    CreatureEquipmentNotDrawn
}

/// <summary>What one layer of one slot holds (the program's slot entry, A R3.1).</summary>
internal enum MorrowindSlotEntryState
{
    /// <summary>Nothing.</summary>
    Empty,

    /// <summary>The program's -1: refuses a later part of its layer and draws nothing (A R3.4, R3.5).</summary>
    Covered,

    /// <summary>A BODY part.</summary>
    BodyPart,

    /// <summary>An equipped light (B R9-8).</summary>
    Light
}

/// <summary>One layer entry of one slot.</summary>
/// <param name="State">What the entry holds.</param>
/// <param name="BodyPartId">The BODY id as the referring field stores it; null unless a BODY part.</param>
/// <param name="BodyPartIndex">The BODY's BYDT part (0 head .. 14 tail); -1 for a light or no part.</param>
/// <param name="ModelPath">The stored model (the BODY's MODL, or the light's); null when none.</param>
/// <param name="Source">Where the entry comes from; null for Empty and Covered.</param>
/// <param name="ItemId">The equipped item's id; null for the skin, head, hair, Empty and Covered.</param>
internal sealed record MorrowindSlotEntry(MorrowindSlotEntryState State, string? BodyPartId, int BodyPartIndex,
    string? ModelPath, MorrowindPartSource? Source, string? ItemId)
{
    /// <summary>The empty entry.</summary>
    internal static readonly MorrowindSlotEntry Empty =
        new(MorrowindSlotEntryState.Empty, null, -1, null, null, null);

    /// <summary>The program's -1 entry.</summary>
    internal static readonly MorrowindSlotEntry Covered =
        new(MorrowindSlotEntryState.Covered, null, -1, null, null, null);
}

/// <summary>One slot of a composed NPC: its three layers (index = layer) and the layer drawn (null: none).</summary>
/// <param name="Slot">The INDX slot.</param>
/// <param name="Layers">Three entries, indexed by <see cref="MorrowindPartLayer" />.</param>
/// <param name="DrawnLayer">The layer the slot draws (A rule 6); null when no layer holds a part.</param>
internal sealed record MorrowindSlotState(MorrowindPartSlot Slot, IReadOnlyList<MorrowindSlotEntry> Layers,
    MorrowindPartLayer? DrawnLayer);

/// <summary>The record type of an equipped item.</summary>
internal enum MorrowindEquipmentKind
{
    /// <summary>CLOT.</summary>
    Clothing,

    /// <summary>ARMO.</summary>
    Armor,

    /// <summary>LIGH.</summary>
    Light
}

/// <summary>One equipped item, in the program's equipment order (A R3.7, R3.8).</summary>
/// <param name="ItemId">The item's id as the inventory stores it.</param>
/// <param name="FormId">The item record's FormID.</param>
/// <param name="Kind">CLOT, ARMO or LIGH.</param>
/// <param name="Type">The CTDT or AODT type; -1 for a light.</param>
internal sealed record MorrowindEquippedItem(string ItemId, uint FormId, MorrowindEquipmentKind Kind, int Type);

/// <summary>The race scale (read, B R10-1, R10-2): the RADT floats and their offsets for the actor's sex.</summary>
/// <param name="Width">RADT weight of the sex (+128 male, +132 female): the X and Y scale.</param>
/// <param name="Height">RADT height of the sex (+120 male, +124 female): the Z scale.</param>
/// <param name="WidthOffset">The RADT offset of <paramref name="Width" />.</param>
/// <param name="HeightOffset">The RADT offset of <paramref name="Height" />.</param>
internal readonly record struct MorrowindRaceScale(float Width, float Height, int WidthOffset, int HeightOffset);

/// <summary>One drawn part of a composed actor: the slot, its node and the entry its drawn layer holds.</summary>
/// <param name="Slot">The INDX slot.</param>
/// <param name="NodeName">The skeleton node of the slot (<see cref="MorrowindSlotTable.NodeName" />).</param>
/// <param name="Side">-1 none, 0 right, 1 left (<see cref="MorrowindSlotTable.Side" />).</param>
/// <param name="Layer">The drawn layer.</param>
/// <param name="BodyPartId">The BODY id as the referring field stores it; "" for a light.</param>
/// <param name="BodyPartIndex">The BODY's BYDT part; -1 for a light.</param>
/// <param name="ModelPath">The model as a "meshes\" virtual path.</param>
/// <param name="ShapeName">
///     The skinned-shape base name the program searches (<see cref="MorrowindSlotTable.ShapeBaseName" />, A R2.3);
///     "" for a light.
/// </param>
/// <param name="Source">Where the part comes from.</param>
/// <param name="ItemId">The equipped item's id for an item part or a light; null otherwise.</param>
internal sealed record MorrowindPlannedPart(
    MorrowindPartSlot Slot,
    string NodeName,
    int Side,
    MorrowindPartLayer Layer,
    string BodyPartId,
    int BodyPartIndex,
    string ModelPath,
    string ShapeName,
    MorrowindPartSource Source,
    string? ItemId);

/// <summary>One note of a plan.</summary>
/// <param name="Kind">What the note says.</param>
/// <param name="Subject">The item, slot, setting or "item@slot" it is about.</param>
internal sealed record MorrowindActorNote(MorrowindActorNoteKind Kind, string Subject);

/// <summary>
///     The composition of one Morrowind actor (NPC_ or CREA) as the program composes it from its records: the
///     skeleton, the worn set, the three layers of every slot, the part each slot draws, the race scale, and what was
///     left out. Built by <see cref="MorrowindActorComposer" />. Every rule is read from the Steam executable of
///     2026-6-15 unless labeled otherwise; none is read for the Xbox executable (the Xbox row inherits them as
///     inferred), and nothing branches on the platform.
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

    /// <summary>
    ///     The skeleton (or creature) files to try in order: the x file first, then the plain one
    ///     (<see cref="MorrowindActorComposer.XMeshPath" />).
    /// </summary>
    public IReadOnlyList<string> SkeletonFiles { get; init; } = [];

    /// <summary>The race scale of the NPC's sex; null for a creature or a RADT that was not 140 bytes.</summary>
    public MorrowindRaceScale? RaceScale { get; init; }

    /// <summary>The worn set in equipment order (A R3.7, R3.8).</summary>
    public IReadOnlyList<MorrowindEquippedItem> Equipment { get; init; } = [];

    /// <summary>The 27 slots with their three layers for a composed NPC; empty otherwise.</summary>
    public IReadOnlyList<MorrowindSlotState> Slots { get; init; } = [];

    /// <summary>The drawn entries, by slot number.</summary>
    public IReadOnlyList<MorrowindPlannedPart> Parts { get; init; } = [];

    /// <summary>The notes in the order the composition met them.</summary>
    public IReadOnlyList<MorrowindActorNote> Notes { get; init; } = [];

    /// <summary>Why the actor is not composed; <see cref="MorrowindActorRefusal.None" /> when it is.</summary>
    public MorrowindActorRefusal Refusal { get; init; }

    /// <summary>The id or path the refusal names.</summary>
    public string? RefusalSubject { get; init; }
}
