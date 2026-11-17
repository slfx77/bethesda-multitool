namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     The kinds of carried items the Actors view says it does not draw, in the order the line lists them.
/// </summary>
internal enum MorrowindNotDrawnKind
{
    /// <summary>Weapons: never attached at rest (read, B R9-4, R9-6).</summary>
    WeaponAtRest,

    /// <summary>Lights: the record walk equips none (inferred; owner decision O4 at its default).</summary>
    Light,

    /// <summary>
    ///     Leveled lists: not rolled (ours; owner decision O1 at its default; the game rolls them, A R3.15).
    /// </summary>
    LeveledList,

    /// <summary>Items a beast race cannot wear (read, A R6.2, R6.3).</summary>
    BeastCannotWear,

    /// <summary>Clothing and armor the auto-equip does not choose (read, A R3.16, R3.17).</summary>
    NotChosen,

    /// <summary>A creature's weapons and armor: a creature is its one NIF (ours).</summary>
    CreatureEquipment,

    /// <summary>
    ///     Parts the view could not draw: a missing part file, a slot node the skeleton lacks, a skinned part with no
    ///     matching shape or a missing bone (<see cref="MorrowindSceneSkip" />, MW-ACTORS-VIEW fix B2). Listed last.
    /// </summary>
    MissingParts
}

/// <summary>One kind of the line with the names it shows.</summary>
/// <param name="Kind">The kind.</param>
/// <param name="Names">
///     The distinct names in plan order (an item's display name where the record stores one, else its id; a slot node's
///     name for a skin part), at most <see cref="MorrowindNotDrawnLine.MaximumNames" />.
/// </param>
/// <param name="More">Whether more names of the kind were left off.</param>
internal sealed record MorrowindNotDrawnGroup(MorrowindNotDrawnKind Kind, IReadOnlyList<string> Names, bool More)
{
    /// <summary>The ids joined by ", ", then "..." when more were left off.</summary>
    internal string NamesText => string.Join(", ", Names) + (More ? ", ..." : "");
}

/// <summary>
///     The one "not drawn" line under the Morrowind actor preview (MW-ACTORS-VIEW, ruling 2 and delta item 13): the
///     plan's notes of the kinds a person would look for on the actor, grouped by kind in a fixed order, each kind's
///     ids distinct (ignoring case) in plan order. The App words each kind from a resource; no decoder term reaches the
///     window. Notes of other kinds (an evicted item, a part refused by a cover, a removed hair, a female part from the
///     male) describe how the drawn actor was composed, not a missing item, and are left to the JSON of <c>esm
///     actor-details</c>.
/// </summary>
internal static class MorrowindNotDrawnLine
{
    /// <summary>The most ids one kind names (ours: one short line).</summary>
    internal const int MaximumNames = 3;

    /// <summary>
    ///     The kinds present in <paramref name="notes" /> and, as <see cref="MorrowindNotDrawnKind.MissingParts" />, in
    ///     <paramref name="skips" /> (a planned light excepted: its note already says it), in
    ///     <see cref="MorrowindNotDrawnKind" /> order. Each id or label passes through <paramref name="displayName" />
    ///     (the item's display name, MW-ACTORS-VIEW fix B10); names are distinct ignoring case.
    /// </summary>
    internal static List<MorrowindNotDrawnGroup> Groups(IReadOnlyList<MorrowindActorNote> notes,
        IReadOnlyList<MorrowindSceneSkip>? skips = null, Func<string, string>? displayName = null)
    {
        ArgumentNullException.ThrowIfNull(notes);
        var name = displayName ?? (static id => id);
        var groups = new List<MorrowindNotDrawnGroup>();
        foreach (var kind in Enum.GetValues<MorrowindNotDrawnKind>())
        {
            var names = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var subjects = kind == MorrowindNotDrawnKind.MissingParts
                ? (skips ?? []).Where(static skip => skip.Kind != MorrowindSceneSkipKind.LightNotPlaced)
                    .Select(static skip => skip.Label)
                : notes.Where(note => KindOf(note.Kind) == kind).Select(static note => note.Subject);
            foreach (var subject in subjects)
            {
                if (subject.Length > 0 && name(subject) is { Length: > 0 } shown && seen.Add(shown))
                {
                    names.Add(shown);
                }
            }

            if (names.Count > 0)
            {
                groups.Add(new MorrowindNotDrawnGroup(kind, names.Take(MaximumNames).ToArray(),
                    names.Count > MaximumNames));
            }
        }

        return groups;
    }

    /// <summary>The resource key of a kind's phrase, shared by the Actors tab and the CLI.</summary>
    internal static string ResourceKey(MorrowindNotDrawnKind kind) => "NpcBrowser_MorrowindNotDrawn_" + kind;

    /// <summary>The resource key of a refusal's one sentence, shared by the Actors tab and the CLI.</summary>
    internal static string RefusalResourceKey(MorrowindActorRefusal refusal) =>
        "NpcBrowser_MorrowindRefusal_" + refusal;

    /// <summary>The line's kind of a plan note; null for a note the line does not show.</summary>
    internal static MorrowindNotDrawnKind? KindOf(MorrowindActorNoteKind kind) => kind switch
    {
        MorrowindActorNoteKind.WeaponNotDrawnAtRest => MorrowindNotDrawnKind.WeaponAtRest,
        MorrowindActorNoteKind.LightNotEquippedByRecordWalk => MorrowindNotDrawnKind.Light,
        MorrowindActorNoteKind.LeveledListNotRolled => MorrowindNotDrawnKind.LeveledList,
        MorrowindActorNoteKind.BeastCannotWear => MorrowindNotDrawnKind.BeastCannotWear,
        MorrowindActorNoteKind.NotChosenByAutoEquip => MorrowindNotDrawnKind.NotChosen,
        MorrowindActorNoteKind.CreatureEquipmentNotDrawn => MorrowindNotDrawnKind.CreatureEquipment,
        _ => null
    };
}
