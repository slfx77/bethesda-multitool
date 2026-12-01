using System.Globalization;

namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     What a quest program value points at, among the ones <see cref="DaggerfallQuestReferenceIndex" /> names.
/// </summary>
internal enum DaggerfallQuestReferenceKind
{
    /// <summary>
    ///     A permanent place (scope 0): its +4 word is a MAPS.BSA location id, an exterior's or a dungeon's.
    /// </summary>
    Place,

    /// <summary>
    ///     An NPC of kind -1: its value word is a FACTION.TXT faction id. The record is a person of the faction, not
    ///     the faction, and takes the faction's name as its display name all the same
    ///     (<see cref="DaggerfallQbnNames" />).
    /// </summary>
    Faction,

    /// <summary>An NPC of kind -8: its value word is one FACTION.TXT individual, which the NPC is.</summary>
    Individual,

    /// <summary>Slot 1 of op 60 (play sound) or op 84 (play sound every): a DAGGER.SND sound id.</summary>
    Sound,

    /// <summary>Slot 1 of op 50 (play video): the movie <c>anim%04d.vid</c>.</summary>
    Movie,

    /// <summary>
    ///     Slots 1 and 2 of op 8 (start quest): the quest <c>s%07d.qbn</c> for a number in [slot 1, slot 2].
    /// </summary>
    Quest,

    /// <summary>
    ///     A foe's monster id (+3): a creature below 0x80, a class from 0x80 (FALL.EXE's name tables,
    ///     <see cref="DaggerfallQuestValueTables" />).
    /// </summary>
    Foe,

    /// <summary>
    ///     A non-gold item's template group (+3, the value) and subgroup (+5,
    ///     <see cref="DaggerfallQuestReference.Subgroup" />): FALL.EXE's template lists, or MAGIC.DEF for groups 4
    ///     and 5.
    /// </summary>
    Item,

    /// <summary>
    ///     A MAPS.BSA building type: an NPC's kind 0..20 (a people group; 21 is the questor and has none), kind -6 (any
    ///     building but a home), or a local or remote building place's type (+6).
    /// </summary>
    Building,

    /// <summary>
    ///     An NPC of kind -2: its value word is a faction type (FACTION.TXT's <c>type:</c>; 10 is FALL.EXE's own list).
    /// </summary>
    FactionType,

    /// <summary>
    ///     An NPC of kind -7, -5, -4 or -3: its value word is another NPC record of the same program, whose sex or
    ///     faction the game takes from.
    /// </summary>
    Person
}

/// <summary>How far the install's data names a reference.</summary>
internal enum DaggerfallQuestReferenceStatus
{
    /// <summary>
    ///     The data names it: one MAPS.BSA location, a FACTION.TXT id, a DAGGER.SND id, a file the install holds, an
    ///     entry of a FALL.EXE table, or what the game's rule for the value selects.
    /// </summary>
    Named,

    /// <summary>
    ///     More than one MAPS.BSA location carries the id and nothing read says which the game takes; every candidate
    ///     is listed and none is chosen.
    /// </summary>
    Ambiguous,

    /// <summary>
    ///     The data file is there and holds nothing for the value (or the value cannot form a file name, or the
    ///     FALL.EXE table has no entry for it).
    /// </summary>
    Missing,

    /// <summary>The data file the name would come from is not in the install, or is not loose there.</summary>
    Unavailable
}

/// <summary>Where a reference's name comes from.</summary>
internal enum DaggerfallQuestNameProvenance
{
    /// <summary>The install's own data files: MAPS.BSA, FACTION.TXT, the DAGGER.SND directory, MAGIC.DEF.</summary>
    GameData,

    /// <summary>
    ///     The file name FALL.EXE builds from the value with the format string its handler passes (<c>anim%04d.vid</c>,
    ///     <c>s%07d.qbn</c>; read from the executable). Whether the install holds that file is game data.
    /// </summary>
    ExecutableFormat,

    /// <summary>
    ///     A FALL.EXE table restated in BMT (<see cref="DaggerfallQuestValueTables" />: creature and class names, item
    ///     templates and group lists, the talk menu's building names, the knightly orders), or the rule FALL.EXE's code
    ///     applies to the value (what NPC kinds -7 to -3 select). The 1.0 CD's and the 1996-10-21 demo's FALL.EXE hold
    ///     identical creature, class, template and group tables (compared entry by entry); the 1.0 CD's also holds the
    ///     talk building types and the knightly-order ids (found by content), which were not compared in the demo.
    /// </summary>
    ExecutableTable
}

/// <summary>
///     One thing a reference names, by the keys BMT's records and worlds already use, so a caller can compose their
///     identities without this layer depending on them: a MAPS.BSA region and location index with the exterior or the
///     dungeon (the <c>DLOC</c> FormID and the Explore &gt; Maps entries), a FACTION.TXT id, a DAGGER.SND entry index
///     (the <c>DSND</c> FormID), an ARENA2 movie's position among the install's VID files in name order (the
///     <c>DVID</c> FormID) or a quest name (the <c>DQST</c> editor id).
/// </summary>
/// <param name="Name">
///     The target's name: the location's MAPNAMES name, the FACTION.TXT name(s), a file or quest name.
/// </param>
internal sealed record DaggerfallQuestReferenceTarget(string Name)
{
    /// <summary>The MAPS.BSA region index of a location.</summary>
    public int? RegionIndex { get; init; }

    /// <summary>The location's index in its region's MAPNAMES table.</summary>
    public int? LocationIndex { get; init; }

    /// <summary>Whether the id named the location's dungeon rather than its exterior.</summary>
    public bool IsDungeon { get; init; }

    /// <summary>The FACTION.TXT id.</summary>
    public int? FactionId { get; init; }

    /// <summary>The DAGGER.SND directory index the engine plays (the first entry carrying the id).</summary>
    public int? SoundIndex { get; init; }

    /// <summary>A movie's position among the install's VID files in name order.</summary>
    public int? FileIndex { get; init; }
}

/// <summary>
///     A value a quest program points at, named from the install's data where it can be
///     (<see cref="DaggerfallQuestReferenceIndex.Resolve" />).
/// </summary>
internal sealed record DaggerfallQuestReference
{
    /// <summary>What the value is.</summary>
    public required DaggerfallQuestReferenceKind Kind { get; init; }

    /// <summary>
    ///     Where it sits: <see cref="DaggerfallQbnSection.Place" />, <see cref="DaggerfallQbnSection.Npc" />,
    ///     <see cref="DaggerfallQbnSection.Item" />, <see cref="DaggerfallQbnSection.Foe" /> or
    ///     <see cref="DaggerfallQbnSection.Action" />.
    /// </summary>
    public required DaggerfallQbnSection Section { get; init; }

    /// <summary>The place, NPC, item, foe or action index.</summary>
    public required int RecordIndex { get; init; }

    /// <summary>The action's operand slot, or -1 for a record field.</summary>
    public int Slot { get; init; } = -1;

    /// <summary>The value as stored (op 8: the range's first number).</summary>
    public required int Value { get; init; }

    /// <summary>Op 8's last number (its slot 2); null for every other kind.</summary>
    public int? LastValue { get; init; }

    /// <summary>
    ///     An item's subgroup word (+5) beside its group in <see cref="Value" />; null for every other kind.
    /// </summary>
    public int? Subgroup { get; init; }

    /// <summary>How far the data names it.</summary>
    public required DaggerfallQuestReferenceStatus Status { get; init; }

    /// <summary>Where the name comes from.</summary>
    public required DaggerfallQuestNameProvenance Provenance { get; init; }

    /// <summary>The name, or the reason there is none, in words.</summary>
    public required string Text { get; init; }

    /// <summary>
    ///     What it names: one target when named (several for a quest range, or for a value the game picks among
    ///     candidates: an item's random template, a faction type's factions; none for a rule that names no one thing,
    ///     as an NPC of kind -5 or a random item group), every candidate when ambiguous.
    /// </summary>
    public IReadOnlyList<DaggerfallQuestReferenceTarget> Targets { get; init; } = [];

    /// <summary>
    ///     Whether the one target's name is the text the game prints for the record itself where a quest's text writes
    ///     its macro, so <see cref="DaggerfallQbnNames" /> may show it as the record's name: a foe's creature or class
    ///     name (qkey, 0x2D4D5..0x2D517), a non-gold item's template name (the '%it' handler at 0x4847E returns the
    ///     item's name only when its first enchantment word, +0x43, is -1). Not for an enchanted item, an artifact
    ///     (group 5) or a magic item of group 4: it prints through <c>sub_4A56A</c>, which is not read, so its value is
    ///     named as the MAGIC.DEF record it selects and its record keeps its label. Not for a letter (the player reads
    ///     its message), a book (the game shows the title of the book it picks), group 28 (the amount is printed) or a
    ///     random pick.
    /// </summary>
    public bool IsPrintedName { get; init; }

    /// <summary>Where the value sits, as the listing labels it: <c>L0</c>, <c>P3</c> or <c>#12</c>.</summary>
    public string Location => Section == DaggerfallQbnSection.Action
        ? string.Create(CultureInfo.InvariantCulture, $"#{RecordIndex}")
        : DaggerfallQbnSections.Label(Section) + RecordIndex.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    ///     One line: where, what, the value and its name, e.g.
    ///     <c>L0 place 50026 = Daggerfall (exterior, Daggerfall region)</c> or
    ///     <c>#61 sound 19 = DAGGER.SND entry 17, 6.89 s</c>; a value the data does not name carries the reason in
    ///     parentheses.
    /// </summary>
    public string Summary => SummaryAt(Location);

    /// <summary>
    ///     <see cref="Summary" /> led by <paramref name="where" /> in place of the bare <see cref="Location" />: the
    ///     record's display name, e.g. <c>L0:castfort place 50026 = Daggerfall (exterior, Daggerfall region)</c>, which
    ///     ties the value to the macro the quest's text writes (<see cref="DaggerfallQuestView.ReferenceLines" />).
    /// </summary>
    /// <param name="where">What leads the line.</param>
    public string SummaryAt(string where)
    {
        ArgumentNullException.ThrowIfNull(where);

        var culture = CultureInfo.InvariantCulture;
        string value;
        if (Kind == DaggerfallQuestReferenceKind.Item)
        {
            value = string.Create(culture, $"group {Value}, subgroup {Subgroup ?? -1}");
        }
        else
        {
            value = LastValue is { } last && last != Value
                ? string.Create(culture, $"{Value}..{last}")
                : Value.ToString(culture);
        }

        var name = Status == DaggerfallQuestReferenceStatus.Named ? " = " + Text : " (" + Text + ")";
        return where + " " + KindWord(Kind) + " " + value + name;
    }

    /// <summary>
    ///     The kind in words. Each starts with its kind's name in lower case ("faction type" with Faction's), which the
    ///     record panel's split of a stored References field looks for (<c>DaggerfallRecordViews.StartsReference</c>).
    /// </summary>
    private static string KindWord(DaggerfallQuestReferenceKind kind)
    {
        return kind switch
        {
            DaggerfallQuestReferenceKind.Place => "place",
            DaggerfallQuestReferenceKind.Faction => "faction",
            DaggerfallQuestReferenceKind.Individual => "individual",
            DaggerfallQuestReferenceKind.Sound => "sound",
            DaggerfallQuestReferenceKind.Movie => "movie",
            DaggerfallQuestReferenceKind.Foe => "foe",
            DaggerfallQuestReferenceKind.Item => "item",
            DaggerfallQuestReferenceKind.Building => "building",
            DaggerfallQuestReferenceKind.FactionType => "faction type",
            DaggerfallQuestReferenceKind.Person => "person",
            _ => "quest"
        };
    }
}
