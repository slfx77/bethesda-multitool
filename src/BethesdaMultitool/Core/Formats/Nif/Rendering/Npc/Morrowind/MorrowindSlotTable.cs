namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Morrowind.exe's own slot tables, read as DATA from the Steam 2026-6-15 executable (4,325,376 bytes, image base
///     0x400000; measured, program data): the skeleton node names (VA 0x7894a0, 25 pointers), the slot to node index
///     (VA 0x789664, 27 int32), the node side (VA 0x7896d0, 25 int32: -1 none, 0 right, 1 left) and the race skin rows
///     (VA 0x789508, 20 rows of BODY part, side, slot). Every value is copied from the ACTORS-MW-BODYPARTS design's
///     script outputs (design/scripts/exe_arrays_dump.txt and exe_tables_after.txt, named beside each table) and
///     compared with them by MW-ACTORS-PLAN's design/scripts/mw_compare_slot_tables.py.
///     <para>
///         Their use is read (A R1.1 node per slot, A R1.4 and R1.7 sides, A R5.3 skin rows); X5's side column is
///         never read (A R5.3). Read for the Steam executable only; the Xbox executable is not read.
///     </para>
/// </summary>
internal static class MorrowindSlotTable
{
    /// <summary>The number of INDX slots (Morrowind.exe's slot-name array at VA 0x7895f8 holds 27).</summary>
    internal const int SlotCount = 27;

    private const string ShapePrefix = "Tri ";

    /// <summary>
    ///     The 25 node names at VA 0x7894a0 (file 0x3894a0), in stored order. Source: exe_arrays_dump.txt lines 6-30
    ///     (entries 4 to 28 of the array dumped from file 0x389490).
    /// </summary>
    internal static readonly string[] NodeNames =
    [
        "Head",
        "Neck",
        "Chest",
        "Groin",
        "Right Hand",
        "Left Hand",
        "Right Wrist",
        "Left Wrist",
        "Right Forearm",
        "Left Forearm",
        "Right Upper Arm",
        "Left Upper Arm",
        "Right Foot",
        "Left Foot",
        "Right Ankle",
        "Left Ankle",
        "Right Knee",
        "Left Knee",
        "Right Upper Leg",
        "Left Upper Leg",
        "Right Clavicle",
        "Left Clavicle",
        "Weapon Bone",
        "Shield Bone",
        "Tail"
    ];

    /// <summary>
    ///     Per INDX slot, an index into <see cref="NodeNames" /> (27 int32 at VA 0x789664). Source:
    ///     exe_tables_after.txt line 4, its first 27 values.
    /// </summary>
    private static readonly int[] SlotNodeIndex =
    [
        0, 0, 1, 2, 3, 3, 4, 5, 6, 7, 23, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 24
    ];

    /// <summary>
    ///     Per node of <see cref="NodeNames" />, its side: -1 none, 0 right, 1 left (25 int32 at VA 0x7896d0, right
    ///     after <see cref="SlotNodeIndex" />). Source: exe_tables_after.txt line 4, its last 25 values.
    /// </summary>
    private static readonly int[] NodeSide =
    [
        -1, -1, -1, -1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, -1, 0, -1
    ];

    /// <summary>
    ///     Which race skin BODY part fills which slot: 20 rows of (BODY part, side, INDX slot) at VA 0x789508.
    ///     Source: exe_tables_after.txt line 2, values 2 to 61 (its first value is the int32 at VA 0x789504, before
    ///     the table). No row names the head and hair (they come from the NPC record) or a clavicle (no race has one).
    /// </summary>
    internal static readonly (int BodyPart, int Side, MorrowindPartSlot Slot)[] SkinRows =
    [
        (2, 0, MorrowindPartSlot.Neck),
        (3, 0, MorrowindPartSlot.Chest),
        (4, 0, MorrowindPartSlot.Groin),
        (5, 0, MorrowindPartSlot.RightHand),
        (5, 1, MorrowindPartSlot.LeftHand),
        (6, 0, MorrowindPartSlot.RightWrist),
        (6, 1, MorrowindPartSlot.LeftWrist),
        (7, 0, MorrowindPartSlot.RightForearm),
        (7, 1, MorrowindPartSlot.LeftForearm),
        (8, 0, MorrowindPartSlot.RightUpperArm),
        (8, 1, MorrowindPartSlot.LeftUpperArm),
        (9, 0, MorrowindPartSlot.RightFoot),
        (9, 1, MorrowindPartSlot.LeftFoot),
        (10, 0, MorrowindPartSlot.RightAnkle),
        (10, 1, MorrowindPartSlot.LeftAnkle),
        (11, 0, MorrowindPartSlot.RightKnee),
        (11, 1, MorrowindPartSlot.LeftKnee),
        (12, 0, MorrowindPartSlot.RightUpperLeg),
        (12, 1, MorrowindPartSlot.LeftUpperLeg),
        (14, 0, MorrowindPartSlot.Tail)
    ];

    /// <summary>
    ///     The program's part names by BYDT part 0..14 (VA 0x79267c, measured: A-verify section 2); the shape a
    ///     skinned part's slot searches is "Tri " + side + this name (A R2.3).
    /// </summary>
    internal static readonly string[] PartNames =
    [
        "Head",
        "Hair",
        "Neck",
        "Chest",
        "Groin",
        "Hand",
        "Wrist",
        "Forearm",
        "Upper Arm",
        "Foot",
        "Ankle",
        "Knee",
        "Upper Leg",
        "Clavicle",
        "Tail"
    ];

    /// <summary>
    ///     The creature shape prefixes the program hides by name (read, B rule 5: B R8-3, R8-5), compared ignoring
    ///     case.
    /// </summary>
    private static readonly string[] HiddenCreatureShapePrefixes =
    [
        "Tri Shadow",
        "Tri Bip"
    ];

    /// <summary>
    ///     The skeleton node a part for <paramref name="slot" /> hangs from (X2 o X3; read, A R1.1).
    /// </summary>
    internal static string NodeName(MorrowindPartSlot slot)
    {
        return NodeNames[SlotNodeIndex[(int)slot]];
    }

    /// <summary>-1 none, 0 right, 1 left: the side the program's table gives the slot's node.</summary>
    internal static int Side(MorrowindPartSlot slot)
    {
        return NodeSide[SlotNodeIndex[(int)slot]];
    }

    /// <summary>
    ///     A R2.3: "Tri " + ("Right " for node side 0, "Left " for side 1, "" for side -1 of the slot's node) +
    ///     <see cref="PartNames" />[bodyPart]; "" for a part outside 0..14. The suffixes " 0", " 1", ... are the
    ///     view's walk (A R2.5).
    /// </summary>
    internal static string ShapeBaseName(MorrowindPartSlot slot, int bodyPart)
    {
        if (bodyPart < 0 || bodyPart >= PartNames.Length)
        {
            return "";
        }

        var side = Side(slot) switch
        {
            0 => "Right ",
            1 => "Left ",
            _ => ""
        };
        return ShapePrefix + side + PartNames[bodyPart];
    }

    /// <summary>
    ///     B rule 5 (B R8-3, R8-5): a creature model's geometry named "Tri Shadow..." or "Tri Bip..." (prefix,
    ///     ignoring case) is not drawn; a null name and "Tri Bounding Box" are drawn. The "Tri EditorMa" rule of
    ///     models with an "MRK" string extra data is the view's (it needs the extra data).
    /// </summary>
    internal static bool IsCreatureShapeHiddenByName(string? shapeName)
    {
        if (shapeName is null)
        {
            return false;
        }

        foreach (var prefix in HiddenCreatureShapePrefixes)
        {
            if (shapeName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
