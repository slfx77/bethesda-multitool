namespace BethesdaMultitool.Core.Formats.Arena;

/// <summary>The four menus of Arena's town conversation, each a group of the Dialogue view.</summary>
internal enum ArenaTownTalkMenu
{
    /// <summary>"Who are you?", asked of a person in the street.</summary>
    WhoAreYou = 1,

    /// <summary>"Where is...", asked of a person in the street.</summary>
    WhereIs,

    /// <summary>"Rumors", asked of a person in the street (General or Work).</summary>
    Rumors,

    /// <summary>The tavern keeper's "Rumors" (General or Work).</summary>
    TavernRumors
}

/// <summary>
///     One TEMPLATE.DAT entry a town conversation menu answers with: its key, its title and when the game chooses it.
///     <paramref name="NameKey" /> fills the title's <c>{0}</c> with a catalog word; otherwise
///     <paramref name="Number" /> fills the title's and the condition's <c>{0}</c>.
/// </summary>
internal sealed record ArenaTownTalkEntry(
    int Key,
    string TitleKey,
    string? NameKey,
    int? Number,
    string WhenKey,
    bool Unused = false);

/// <summary>
///     Arena's town conversation as ACD.EXE v1.07 answers it (read at 2194:DD00..E7FD): each menu's TEMPLATE.DAT
///     entries in menu order. The game shows one '&amp;'-terminated variant of the chosen entry, uniformly at random
///     (2194:A5FE and 0000:6EEA; the text after the last '&amp;' is never shown). Distances are in blocks, the longer
///     of the two axis distances plus a quarter of the shorter (2194:E702).
///     <list type="bullet">
///         <item>
///             Who are you? (2194:DF01): a person with an occupation answers #0100 the first time, #0115 later; any
///             other person's kind (the 16-entry list at DGROUP:C944) gives cx from DGROUP:84E4, then #0102 + cx the
///             first time and #0117 + cx later, one less (#0101, #0116) for a courtesan (cx 0) asked by a female player
///             character ([01AB]). No kind gives cx 11 or 12, so #0113, #0114, #0128 and #0129 are never chosen. The
///             kinds are named from their entries' own text.
///         </item>
///         <item>
///             Where is... (2194:DF86, answered at 2194:E680): in a city #0261 under 16 blocks (the place is marked on
///             the map), #0260 at 16 or more; outside a city the nearest inn, temple or dungeon is always #0260
///             (217B:0682). Inside a building, outside a city for a city's place, and where nothing is found the game
///             answers with a line of its program (DGROUP:85A9, 84B0, 849A, 3870), not of TEMPLATE.DAT. #0259 is never
///             chosen.
///         </item>
///         <item>
///             Rumors (2194:E26B): pending palace news ([0F3E] bits 6 and 7) answers either type with #0161 + job
///             (job 0: #0168). Otherwise General is #0159 for a person marked as having nothing to tell, #0185 when
///             rand() % 100 is above min(2 x level, 20), else the next artifact's rumor #0204 + [0FDD] (#0159 when
///             none is left); Work is #0160 for a person marked as knowing no work or when no job is open, else by the
///             nearest open job (four records at 0DCA): #0191 + kind within 40 blocks, #0187 + kind within 80,
///             #0186 beyond.
///         </item>
///         <item>
///             The tavern keeper's Rumors (2194:E3F7): General is #0159 when the low byte of (game minutes + player
///             X) / 8 has an odd number of set bits, else the pending palace news #0161 + job (then forgotten) or
///             #0185; Work is #0197 + job for the first open palace job of four (0E6E), else #0196.
///         </item>
///     </list>
/// </summary>
internal static class ArenaTownTalk
{
    private const string FirstMeeting = "Dialogue_Arena_Town_FirstMeeting";
    private const string MetBefore = "Dialogue_Arena_Town_MetBefore";

    // DGROUP:84E4's cx order, named from each entry's own text; cx 0 (the courtesan) is listed apart.
    private static readonly string[] Kinds =
    [
        "Jester", "Firebreather", "SnakeCharmer", "Beggar", "Peddler", "Merchant", "Thug", "Wizard", "Monk",
        "Musician"
    ];

    private static readonly string[] Jobs = ["Delivery", "Retrieval", "Protection", "Escort"];

    /// <summary>The artifacts whose rumors General gives: #0204 to #0219, in [0FDD] order.</summary>
    internal const int ArtifactCount = 16;

    /// <summary>Each menu's entries, in menu order.</summary>
    internal static IReadOnlyList<(ArenaTownTalkMenu Menu, IReadOnlyList<ArenaTownTalkEntry> Entries)> Menus { get; } =
    [
        (ArenaTownTalkMenu.WhoAreYou, WhoAreYou()),
        (ArenaTownTalkMenu.WhereIs,
        [
            new(261, "Dialogue_Arena_Town_Nearby", null, null, "Dialogue_Arena_Town_WhenNearby"),
            new(260, "Dialogue_Arena_Town_Farther", null, null, "Dialogue_Arena_Town_WhenFarther"),
            new(259, "Dialogue_Arena_Town_NoIdea", null, null, "Dialogue_Arena_Town_WhenNeverChosen", true)
        ]),
        (ArenaTownTalkMenu.Rumors, Rumors()),
        (ArenaTownTalkMenu.TavernRumors, TavernRumors())
    ];

    /// <summary>The catalog key of a menu's name.</summary>
    internal static string MenuKey(ArenaTownTalkMenu menu) => menu switch
    {
        ArenaTownTalkMenu.WhoAreYou => "Dialogue_Arena_Town_WhoAreYou",
        ArenaTownTalkMenu.WhereIs => "Dialogue_Arena_Town_WhereIs",
        ArenaTownTalkMenu.Rumors => "Dialogue_Arena_Town_Rumors",
        ArenaTownTalkMenu.TavernRumors => "Dialogue_Arena_Town_TavernRumors",
        _ => throw new ArgumentOutOfRangeException(nameof(menu), menu, null)
    };

    private static List<ArenaTownTalkEntry> WhoAreYou()
    {
        const string person = "Dialogue_Arena_Person_";
        List<ArenaTownTalkEntry> entries =
        [
            new(100, FirstMeeting, person + "Townsperson", null, "Dialogue_Arena_Town_WhenTownspersonFirst"),
            new(115, MetBefore, person + "Townsperson", null, "Dialogue_Arena_Town_WhenTownspersonMet"),
            new(102, FirstMeeting, person + "Courtesan", null, "Dialogue_Arena_Town_WhenFirstMale"),
            new(101, FirstMeeting, person + "Courtesan", null, "Dialogue_Arena_Town_WhenFirstFemale"),
            new(117, MetBefore, person + "Courtesan", null, "Dialogue_Arena_Town_WhenMetMale"),
            new(116, MetBefore, person + "Courtesan", null, "Dialogue_Arena_Town_WhenMetFemale")
        ];
        for (var cx = 1; cx <= Kinds.Length; cx++)
        {
            entries.Add(new ArenaTownTalkEntry(102 + cx, FirstMeeting, person + Kinds[cx - 1], null,
                "Dialogue_Arena_Town_WhenFirst"));
            entries.Add(new ArenaTownTalkEntry(117 + cx, MetBefore, person + Kinds[cx - 1], null,
                "Dialogue_Arena_Town_WhenMet"));
        }

        entries.Add(new ArenaTownTalkEntry(113, FirstMeeting, person + "StreetCleaner", null,
            "Dialogue_Arena_Town_WhenNoKind", true));
        entries.Add(new ArenaTownTalkEntry(128, MetBefore, person + "StreetCleaner", null,
            "Dialogue_Arena_Town_WhenNoKind", true));
        entries.Add(new ArenaTownTalkEntry(114, FirstMeeting, person + "Slaver", null,
            "Dialogue_Arena_Town_WhenNoKind", true));
        entries.Add(new ArenaTownTalkEntry(129, MetBefore, person + "Slaver", null,
            "Dialogue_Arena_Town_WhenNoKind", true));
        return entries;
    }

    private static List<ArenaTownTalkEntry> Rumors()
    {
        List<ArenaTownTalkEntry> entries =
        [
            new(159, "Dialogue_Arena_Town_NothingHeard", null, null, "Dialogue_Arena_Town_WhenNothingHeard"),
            new(185, "Dialogue_Arena_Town_TownRumor", null, null, "Dialogue_Arena_Town_WhenTownRumor")
        ];
        for (var artifact = 0; artifact < ArtifactCount; artifact++)
        {
            entries.Add(new ArenaTownTalkEntry(204 + artifact, "Dialogue_Arena_Town_ArtifactRumor", null, artifact,
                "Dialogue_Arena_Town_WhenArtifact"));
        }

        // #0161 + job; job 0 also asks #0168 here (2194:E306).
        for (var job = 1; job <= 7; job++)
        {
            entries.Add(new ArenaTownTalkEntry(161 + job, "Dialogue_Arena_Town_PalaceNews", null, job,
                job == 7 ? "Dialogue_Arena_Town_WhenNewsLast" : "Dialogue_Arena_Town_WhenNews"));
        }

        entries.Add(new ArenaTownTalkEntry(160, "Dialogue_Arena_Town_NoWork", null, null,
            "Dialogue_Arena_Town_WhenNoWork"));
        entries.Add(new ArenaTownTalkEntry(186, "Dialogue_Arena_Town_WorkFar", null, null,
            "Dialogue_Arena_Town_WhenWorkFar"));
        for (var kind = 0; kind < Jobs.Length; kind++)
        {
            entries.Add(new ArenaTownTalkEntry(187 + kind, "Dialogue_Arena_Town_WorkWithin80",
                "Dialogue_Arena_Job_" + Jobs[kind], null, "Dialogue_Arena_Town_WhenWork80"));
        }

        for (var kind = 0; kind < Jobs.Length; kind++)
        {
            entries.Add(new ArenaTownTalkEntry(191 + kind, "Dialogue_Arena_Town_WorkWithin40",
                "Dialogue_Arena_Job_" + Jobs[kind], null, "Dialogue_Arena_Town_WhenWork40"));
        }

        return entries;
    }

    private static List<ArenaTownTalkEntry> TavernRumors()
    {
        List<ArenaTownTalkEntry> entries =
        [
            new(159, "Dialogue_Arena_Town_NothingHeard", null, null, "Dialogue_Arena_Town_WhenTavernNothing"),
            new(185, "Dialogue_Arena_Town_TownRumor", null, null, "Dialogue_Arena_Town_WhenTavernRumor")
        ];
        // #0161 + job; job 0 would ask #0161, which TEMPLATE.DAT does not hold.
        for (var job = 1; job <= 7; job++)
        {
            entries.Add(new ArenaTownTalkEntry(161 + job, "Dialogue_Arena_Town_PalaceNews", null, job,
                "Dialogue_Arena_Town_WhenTavernNews"));
        }

        entries.Add(new ArenaTownTalkEntry(196, "Dialogue_Arena_Town_NoPalaceWork", null, null,
            "Dialogue_Arena_Town_WhenNoPalaceWork"));
        for (var job = 0; job <= 6; job++)
        {
            entries.Add(new ArenaTownTalkEntry(197 + job, "Dialogue_Arena_Town_PalaceJob", null, job,
                "Dialogue_Arena_Town_WhenPalaceJob"));
        }

        return entries;
    }
}
