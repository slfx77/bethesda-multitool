namespace BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Morrowind;

/// <summary>
///     Morrowind.exe's own slot tables, read as DATA from the Steam 2026-6-15 executable (4,325,376 bytes, image base
///     0x400000; measured, program data): the skeleton node names (VA 0x7894a0, 25 pointers), the slot to node index
///     (VA 0x789664, 27 int32), the node side (VA 0x7896d0, 25 int32: -1 none, 0 right, 1 left) and the race skin rows
///     (VA 0x789508, 20 rows of BODY part, side, slot). Every value is copied from the ACTORS-MW-BODYPARTS design's
///     script outputs (design/scripts/exe_arrays_dump.txt and exe_tables_after.txt, named beside each table) and
///     compared with them by MW-ACTORS-PLAN's design/scripts/mw_compare_slot_tables.py.
///     <para>
///         How the program USES these tables is not read (the design's reads R1 and R5): that a part for slot s
///         hangs from node NodeNames[SlotNodeIndex[s]], and that the race skin fills the slots of the skin rows, is
///         Inferred. BMT uses them as its slot map until those reads.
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
    ///     The skeleton's own helper shapes, drawn by no slot. Morrowind.exe names them as strings (file 0x389910
    ///     "Tri Bip", 0x389918 "Tri Bounding Box", 0x38992c "Tri Shadow", 0x3a8bb0 "Tri EditorMarker": the design's
    ///     exe_strings_mw.json); that it hides them by name is Inferred (read R8).
    /// </summary>
    private static readonly string[] HelperShapePrefixes =
    [
        "Tri Shadow",
        "Tri Bip",
        "Tri Bounding Box",
        "Tri EditorMarker"
    ];

    /// <summary>
    ///     The skeleton node a part for <paramref name="slot" /> hangs from (the table's map; its use Inferred).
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

    /// <summary>"Tri " + the slot node's name: the name a skinned part's shapes carry for this slot (M10).</summary>
    internal static string ShapeName(MorrowindPartSlot slot)
    {
        return ShapePrefix + NodeName(slot);
    }

    /// <summary>
    ///     Whether a shape name names any slot node: "Tri " + one of <see cref="NodeNames" />, optionally followed by
    ///     a space and digits, compared ordinal-ignore-case.
    /// </summary>
    internal static bool IsSlotShapeName(string? shapeName)
    {
        foreach (var nodeName in NodeNames)
        {
            if (NamesNode(shapeName, nodeName))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     Whether <paramref name="shapeName" /> is <see cref="ShapeName" />(slot), optionally followed by a space
    ///     and digits ("Tri Left Hand 2"), ordinal-ignore-case.
    /// </summary>
    internal static bool IsShapeForSlot(string? shapeName, MorrowindPartSlot slot)
    {
        return NamesNode(shapeName, NodeName(slot));
    }

    /// <summary>Whether a shape is one of the skeleton's helper shapes (prefix match, ordinal-ignore-case).</summary>
    internal static bool IsHelperShapeName(string? shapeName)
    {
        if (shapeName is null)
        {
            return false;
        }

        foreach (var prefix in HelperShapePrefixes)
        {
            if (shapeName.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool NamesNode(string? shapeName, string nodeName)
    {
        if (shapeName is null || !shapeName.StartsWith(ShapePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rest = shapeName.AsSpan(ShapePrefix.Length);
        if (!rest.StartsWith(nodeName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var suffix = rest[nodeName.Length..];
        if (suffix.IsEmpty)
        {
            return true;
        }

        if (suffix.Length < 2 || suffix[0] != ' ')
        {
            return false;
        }

        foreach (var c in suffix[1..])
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
