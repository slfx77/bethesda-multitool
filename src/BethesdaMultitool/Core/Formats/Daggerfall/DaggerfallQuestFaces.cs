namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The sex a face sheet draws: the first digit of <c>FACE{f}{r}I0.CIF</c>, bit 7 of the face table's code byte.
/// </summary>
internal enum DaggerfallQuestFaceSex
{
    /// <summary>f = 0: FACE00I0 and FACE01I0, KIDS00I0 records 0 and 2.</summary>
    Male = 0,

    /// <summary>f = 1: FACE10I0 and FACE11I0, KIDS00I0 records 1 and 3.</summary>
    Female = 1
}

/// <summary>
///     Whether a face action's target takes KIDS00I0 instead of a FACE sheet (op 55, for a non-Monster of faction 514).
/// </summary>
internal enum DaggerfallQuestFaceChildren
{
    /// <summary>
    ///     A FACE sheet: a foe (a Monster object, whether op 63 or op 55 names it), or an NPC of kind -1 whose faction
    ///     is not 514.
    /// </summary>
    No,

    /// <summary>KIDS00I0: an NPC of kind -1 whose value is faction 514.</summary>
    Yes,

    /// <summary>
    ///     Either: the record does not state the person's faction (every NPC kind but -1, kind -2's faction type
    ///     included), or op 55 names no NPC or foe of the program.
    /// </summary>
    Unstated
}

/// <summary>
///     One face the game may draw for a face action: record <paramref name="Record" /> of <paramref name="Sheet" />.
/// </summary>
/// <param name="Sheet">
///     The sheet's file name in ARENA2: one of <see cref="DaggerfallQuestMediaUse.FaceSheets" />, or
///     <see cref="DaggerfallQuestMediaUse.KidsSheet" />.
/// </param>
/// <param name="Record">The record of the sheet: 0 to 9 on a FACE sheet (picked at random), f + 2r on KIDS00I0.</param>
/// <param name="Sex">The sex the sheet or record draws.</param>
/// <param name="RaceByte">
///     The race byte (0 or 1) of the region the player is in when the face is added that selects the candidate.
/// </param>
internal sealed record DaggerfallQuestFaceCandidate(string Sheet, int Record, DaggerfallQuestFaceSex Sex,
    int RaceByte);

/// <summary>
///     One face action of a quest, op 55 (add npc face) or op 63 (add foe face), and every face it may draw
///     (<see cref="DaggerfallQuestFaces.Of" />).
/// </summary>
internal sealed record DaggerfallQuestFace
{
    /// <summary>The action's index.</summary>
    public required int ActionIndex { get; init; }

    /// <summary>55 (an NPC's face) or 63 (a foe's).</summary>
    public required int Opcode { get; init; }

    /// <summary>The NPC or foe slot 1 names, or null when the program has no record there.</summary>
    public DaggerfallQbnRecord? Target { get; init; }

    /// <summary>
    ///     The target's display name (<see cref="DaggerfallQuestView.Label" />), or slot 1 as the listing writes it.
    /// </summary>
    public required string TargetLabel { get; init; }

    /// <summary>The sexes the face may have: the one the NPC's record asks for, else both.</summary>
    public required IReadOnlyList<DaggerfallQuestFaceSex> Sexes { get; init; }

    /// <summary>Whether the face comes from KIDS00I0 instead of a FACE sheet.</summary>
    public required DaggerfallQuestFaceChildren Children { get; init; }

    /// <summary>
    ///     Every face the action may draw: the FACE sheets in sheet order with each image in order, then the KIDS00I0
    ///     records in record order.
    /// </summary>
    public required IReadOnlyList<DaggerfallQuestFaceCandidate> Candidates { get; init; }

    /// <summary>The candidates' sheets, once each, in candidate order.</summary>
    public IReadOnlyList<string> Sheets =>
        [.. Candidates.Select(candidate => candidate.Sheet).Distinct(StringComparer.Ordinal)];
}

/// <summary>
///     The faces a quest's face actions may draw on the HUD, from what the program states and what the format notes
///     read of FALL.EXE (docs/formats/daggerfall-qbn-20261013.md, section 4a): op 55 and op 63 add a face to the one
///     HUD face table, drawn from FACE00I0, FACE01I0, FACE10I0 or FACE11I0 (set 2f + r: f the sex, r the race byte of
///     the region the player is in when the face is added), a random image 0 to 9; op 55 takes KIDS00I0 record f + 2r
///     instead for a non-Monster of faction 514.
/// </summary>
/// <remarks>
///     <para>
///         Which face the game draws is chosen at run time, so every face it may draw is a candidate and none is
///         claimed: the race byte follows the region the player is in (a 62-entry table, 0 for 35 regions and 1 for
///         27); the image is random. What the program states narrows the set: an NPC's sex as its record asks for it
///         (<see cref="DaggerfallQbnNpc.Sex" />: 0x200 female, tested first, else 0x400 male, else either), and an NPC
///         of kind -1 states its FACTION.TXT faction, so faction 514 takes KIDS00I0 and any other a FACE sheet. Every
///         other NPC kind leaves the faction to the game, so both are candidates. A foe is a Monster object, so FACE
///         sheets only; its sex is the creature data's bit, which nothing read sets for a quest foe, so both.
///     </para>
///     <para>
///         Both narrowings are inferred from the record fields, not traced in FALL.EXE: that op 55 draws the face's sex
///         from the object the NPC record's 0x200/0x400 flags create, and that a kind -1 NPC's object belongs to the
///         faction in its value word. Were either wrong, the page would leave out faces the game can show (for the
///         sex, the other sex's sheets of 7 of Steam's 21 NPC faces).
///     </para>
///     <para>
///         Measured on Steam, both CDs, the 1996 demos and the 1995 demos: each FACE sheet holds ten records and
///         KIDS00I0 four (the 1995 demos have no KIDS00I0). Steam's quests hold 23 face actions (21 op 55, 2 op 63) in
///         21 quests; of the 21 NPCs, 6 ask for a female, 1 for a male and 14 leave it to chance, and 4 are kind -1
///         faction 514 (Children).
///     </para>
/// </remarks>
internal static class DaggerfallQuestFaces
{
    /// <summary>The images of a FACE sheet a face action picks among at random (0 to 9).</summary>
    public const int ImagesPerSheet = 10;

    /// <summary>The FACTION.TXT faction whose non-Monster people op 55 draws from KIDS00I0 (Children).</summary>
    public const int ChildrenFaction = 514;

    /// <summary>The race bytes the region table holds.</summary>
    private static readonly int[] RaceBytes = [0, 1];

    private static readonly DaggerfallQuestFaceSex[] BothSexes =
        [DaggerfallQuestFaceSex.Male, DaggerfallQuestFaceSex.Female];

    /// <summary>Whether a file name is one of the sheets a face action draws from.</summary>
    public static bool IsFaceSheet(string? fileName)
    {
        return fileName is not null &&
               (DaggerfallQuestMediaUse.FaceSheets.Contains(fileName, StringComparer.OrdinalIgnoreCase) ||
                string.Equals(fileName, DaggerfallQuestMediaUse.KidsSheet, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The FACE sheet of a sex and race byte: <c>FACE{f}{r}I0.CIF</c>, set 2f + r.</summary>
    public static string FaceSheet(DaggerfallQuestFaceSex sex, int raceByte)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(raceByte);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(raceByte, 1);
        return DaggerfallQuestMediaUse.FaceSheets[2 * (int)sex + raceByte];
    }

    /// <summary>The face actions of a quest, in action order, each with every face it may draw.</summary>
    public static IReadOnlyList<DaggerfallQuestFace> Of(DaggerfallQuestView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        var faces = new List<DaggerfallQuestFace>();
        foreach (var use in view.Media.Where(media => media.Kind == DaggerfallQuestMediaKind.Face))
        {
            if (view.Steps.FirstOrDefault(candidate => candidate.Index == use.RecordIndex) is { } step)
            {
                faces.Add(Face(view, step, use));
            }
        }

        return [.. faces];
    }

    private static DaggerfallQuestFace Face(DaggerfallQuestView view, DaggerfallQuestStep step,
        DaggerfallQuestMediaUse use)
    {
        var target = use.Target?.Record;
        var label = target is null ? use.Target?.Text ?? "-" : view.Label(target.Section, target.Index);
        DaggerfallQuestFaceSex[] sexes;
        DaggerfallQuestFaceChildren children;
        if (step.Opcode == 55 && target is DaggerfallQbnNpc npc)
        {
            sexes = npc.Sex switch
            {
                DaggerfallQbnSex.Female => [DaggerfallQuestFaceSex.Female],
                DaggerfallQbnSex.Male => [DaggerfallQuestFaceSex.Male],
                _ => BothSexes
            };
            children = npc.KindClass switch
            {
                DaggerfallQbnNpcKind.Faction when npc.Value == ChildrenFaction => DaggerfallQuestFaceChildren.Yes,
                DaggerfallQbnNpcKind.Faction => DaggerfallQuestFaceChildren.No,
                _ => DaggerfallQuestFaceChildren.Unstated
            };
        }
        else
        {
            // Op 63 hands the worker a foe, a Monster object, and so does an op 55 slot naming a foe; an op 55 slot
            // naming no NPC or foe of the program states nothing.
            sexes = BothSexes;
            children = step.Opcode == 63 || target is DaggerfallQbnFoe
                ? DaggerfallQuestFaceChildren.No
                : DaggerfallQuestFaceChildren.Unstated;
        }

        return new DaggerfallQuestFace
        {
            ActionIndex = step.Index,
            Opcode = step.Opcode,
            Target = target,
            TargetLabel = label,
            Sexes = sexes,
            Children = children,
            Candidates = Candidates(sexes, children)
        };
    }

    private static DaggerfallQuestFaceCandidate[] Candidates(DaggerfallQuestFaceSex[] sexes,
        DaggerfallQuestFaceChildren children)
    {
        var wanted = BothSexes.Where(sex => sexes.Contains(sex)).ToArray();
        var candidates = new List<DaggerfallQuestFaceCandidate>();
        if (children != DaggerfallQuestFaceChildren.Yes)
        {
            foreach (var sex in wanted)
            {
                foreach (var race in RaceBytes)
                {
                    var sheet = FaceSheet(sex, race);
                    for (var image = 0; image < ImagesPerSheet; image++)
                    {
                        candidates.Add(new DaggerfallQuestFaceCandidate(sheet, image, sex, race));
                    }
                }
            }
        }

        if (children != DaggerfallQuestFaceChildren.No)
        {
            // Record f + 2r, in record order.
            foreach (var race in RaceBytes)
            {
                foreach (var sex in wanted)
                {
                    candidates.Add(new DaggerfallQuestFaceCandidate(DaggerfallQuestMediaUse.KidsSheet,
                        (int)sex + 2 * race, sex, race));
                }
            }
        }

        return [.. candidates];
    }
}
