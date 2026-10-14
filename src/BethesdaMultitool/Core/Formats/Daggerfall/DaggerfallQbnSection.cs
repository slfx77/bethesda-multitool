namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     The ten record sections of a compiled quest (<c>.QBN</c>), numbered as FALL.EXE numbers them: the header's
///     count word for section s sits at 0x10 + 2s, its offset word at 0x24 + 2s, and the record size comes from the
///     word table <c>sub_4BA70</c> writes (1.07 0x4BA70, 1.0 0x4A580, identical; read and independently verified
///     2026-10-13, <c>TestOutput/daggerfall-qbn-re-verify-20261013/REPORT.md</c>).
/// </summary>
internal enum DaggerfallQbnSection
{
    /// <summary>Items, 19 bytes each.</summary>
    Item = 0,

    /// <summary>Section 1, 94 bytes each: no 1.07 code reads it and it is empty in every retail file.</summary>
    Unused1 = 1,

    /// <summary>Section 2, 34 bytes each: unread and empty; the writer leaves its offset 0.</summary>
    Unused2 = 2,

    /// <summary>NPCs (people), 20 bytes each.</summary>
    Npc = 3,

    /// <summary>Places, 24 bytes each.</summary>
    Place = 4,

    /// <summary>Section 5, 16 bytes each: unread and empty.</summary>
    Unused5 = 5,

    /// <summary>Clocks (timers), 33 bytes each.</summary>
    Clock = 6,

    /// <summary>Foes, 14 bytes each.</summary>
    Foe = 7,

    /// <summary>Actions (the program), 87 bytes each.</summary>
    Action = 8,

    /// <summary>States (tasks and variables), 8 bytes each.</summary>
    State = 9
}

/// <summary>Layout facts for <see cref="DaggerfallQbnSection" />.</summary>
internal static class DaggerfallQbnSections
{
    /// <summary>How many sections the header describes.</summary>
    public const int Count = 10;

    private static readonly int[] Sizes = [19, 94, 34, 20, 24, 16, 33, 14, 87, 8];

    private static readonly int[] HashOffsets = [7, -1, -1, 8, 0xC, -1, 0x1D, 6, -1, 4];

    private static readonly string[] Labels = ["I", "U1", "U2", "P", "L", "U5", "C", "F", "A", "S"];

    /// <summary>
    ///     The order the quest compiler writes sections in (measured 232/232 Steam and 231/231 CD): item, place, NPC, the
    ///     empty sections 1 and 5 at the start of the next written section, clock, state, foe, action. Section 2's offset is
    ///     always 0. The order of 1 and 5 cannot be told apart (both are empty everywhere).
    /// </summary>
    public static IReadOnlyList<DaggerfallQbnSection> WriterOrder { get; } =
    [
        DaggerfallQbnSection.Item, DaggerfallQbnSection.Place, DaggerfallQbnSection.Npc,
        DaggerfallQbnSection.Unused1, DaggerfallQbnSection.Unused5, DaggerfallQbnSection.Clock,
        DaggerfallQbnSection.State, DaggerfallQbnSection.Foe, DaggerfallQbnSection.Action
    ];

    /// <summary>
    ///     The order FALL.EXE's symbol lookup (qkey, <c>sub_2CE9E</c>) searches records by name hash: items, places, NPCs,
    ///     foes, clocks; the first match is the game's. States are never searched there (only clock expiry reads them).
    /// </summary>
    public static IReadOnlyList<DaggerfallQbnSection> KeyLookupOrder { get; } =
    [
        DaggerfallQbnSection.Item, DaggerfallQbnSection.Place, DaggerfallQbnSection.Npc,
        DaggerfallQbnSection.Foe, DaggerfallQbnSection.Clock
    ];

    /// <summary>The six sections whose records carry a symbol-name hash, in section order.</summary>
    public static IReadOnlyList<DaggerfallQbnSection> Named { get; } =
    [
        DaggerfallQbnSection.Item, DaggerfallQbnSection.Npc, DaggerfallQbnSection.Place,
        DaggerfallQbnSection.Clock, DaggerfallQbnSection.Foe, DaggerfallQbnSection.State
    ];

    /// <summary>The record size of a section.</summary>
    public static int RecordSize(DaggerfallQbnSection section)
    {
        return Sizes[(int)section];
    }

    /// <summary>Whether a section number names one of the ten sections.</summary>
    public static bool IsDefined(int section)
    {
        return section is >= 0 and < Count;
    }

    /// <summary>Whether a section's records carry a name hash (and so have a typed record here).</summary>
    public static bool IsNamed(DaggerfallQbnSection section)
    {
        return HashOffsets[(int)section] >= 0;
    }

    /// <summary>The record offset of the name hash, or -1 for a section without one.</summary>
    public static int HashOffset(DaggerfallQbnSection section)
    {
        return HashOffsets[(int)section];
    }

    /// <summary>The short label the dump writer uses: I, P, L, C, F, S (U1, U2, U5, A for the others).</summary>
    public static string Label(DaggerfallQbnSection section)
    {
        return Labels[(int)section];
    }
}
