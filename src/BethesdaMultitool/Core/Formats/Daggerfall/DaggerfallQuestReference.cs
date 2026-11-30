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
    Quest
}

/// <summary>How far the install's data names a reference.</summary>
internal enum DaggerfallQuestReferenceStatus
{
    /// <summary>
    ///     The data names it: one MAPS.BSA location, a FACTION.TXT id, a DAGGER.SND id, a file the install holds.
    /// </summary>
    Named,

    /// <summary>
    ///     More than one MAPS.BSA location carries the id and nothing read says which the game takes; every candidate
    ///     is listed and none is chosen.
    /// </summary>
    Ambiguous,

    /// <summary>
    ///     The data file is there and holds nothing for the value (or the value cannot form a file name).
    /// </summary>
    Missing,

    /// <summary>The data file the name would come from is not in the install, or is not loose there.</summary>
    Unavailable
}

/// <summary>Where a reference's name comes from.</summary>
internal enum DaggerfallQuestNameProvenance
{
    /// <summary>The install's own data files: MAPS.BSA, FACTION.TXT, the DAGGER.SND directory.</summary>
    GameData,

    /// <summary>
    ///     The file name FALL.EXE builds from the value with the format string its handler passes (<c>anim%04d.vid</c>,
    ///     <c>s%07d.qbn</c>; read from the executable). Whether the install holds that file is game data.
    /// </summary>
    ExecutableFormat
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
    ///     Where it sits: <see cref="DaggerfallQbnSection.Place" />, <see cref="DaggerfallQbnSection.Npc" /> or
    ///     <see cref="DaggerfallQbnSection.Action" />.
    /// </summary>
    public required DaggerfallQbnSection Section { get; init; }

    /// <summary>The place, NPC or action index.</summary>
    public required int RecordIndex { get; init; }

    /// <summary>The action's operand slot, or -1 for a record field.</summary>
    public int Slot { get; init; } = -1;

    /// <summary>The value as stored (op 8: the range's first number).</summary>
    public required int Value { get; init; }

    /// <summary>Op 8's last number (its slot 2); null for every other kind.</summary>
    public int? LastValue { get; init; }

    /// <summary>How far the data names it.</summary>
    public required DaggerfallQuestReferenceStatus Status { get; init; }

    /// <summary>Where the name comes from.</summary>
    public required DaggerfallQuestNameProvenance Provenance { get; init; }

    /// <summary>The name, or the reason there is none, in words.</summary>
    public required string Text { get; init; }

    /// <summary>
    ///     What it names: one target when named (several for a quest range), every candidate when ambiguous.
    /// </summary>
    public IReadOnlyList<DaggerfallQuestReferenceTarget> Targets { get; init; } = [];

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
        var value = LastValue is { } last && last != Value
            ? string.Create(culture, $"{Value}..{last}")
            : Value.ToString(culture);
        var name = Status == DaggerfallQuestReferenceStatus.Named ? " = " + Text : " (" + Text + ")";
        return where + " " + KindWord(Kind) + " " + value + name;
    }

    private static string KindWord(DaggerfallQuestReferenceKind kind)
    {
        return kind switch
        {
            DaggerfallQuestReferenceKind.Place => "place",
            DaggerfallQuestReferenceKind.Faction => "faction",
            DaggerfallQuestReferenceKind.Individual => "individual",
            DaggerfallQuestReferenceKind.Sound => "sound",
            DaggerfallQuestReferenceKind.Movie => "movie",
            _ => "quest"
        };
    }
}
