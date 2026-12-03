namespace BethesdaMultitool.Core.Formats.Daggerfall;

/// <summary>
///     October 1995 FALL.EXE's 52 tick cases at 0x5FEA5, and the six cases of its event walker at 0x60672.
///     November's tick targets (table 0x604C6) all move by +0x621. Addresses below name the October handlers.
///     See df-1995-qbn/verify/VERIFY.md, claims 36–45, 57 and 60–69, and exe_tables.txt.
/// </summary>
internal static class DaggerfallQbn1995Opcodes
{
    public const int CaseCount = 52;

    public static string Name(ushort opcode) => opcode switch
    {
        0 => "Place item at location",
        1 => "Event: carrying item and clicked NPC",
        2 => "Event: handler 0x5FC50 (purpose unresolved)",
        3 => "Event: clicked item",
        4 => "Give items to player",
        5 => "Event: dropped item at location",
        6 => "End quest",
        7 => "Clear state",
        8 => "Quest loader (0x334DF)",
        9 => "Periodic foe creation (0x5FCDD)",
        10 => "Register dialog topic",
        11 => "Remove registered dialog topic",
        12 => "Start clock",
        13 => "Stop clock",
        14 => "Topic answer (mask 1)",
        15 => "Topic answer (mask 2)",
        16 => "Day window",
        17 => "Handler 0x5F9DF (purpose unresolved)",
        18 => "Handler 0x3369C (purpose unresolved)",
        19 => "Handler 0x33706 with 1 (purpose unresolved)",
        20 => "Handler 0x33706 with 0 (purpose unresolved)",
        21 => "Event: handler 0x5FBEA (purpose unresolved)",
        22 => "Place foe at location",
        23 => "Write journal entry",
        24 => "Handler 0x3392C (purpose unresolved)",
        25 => "Handler 0x60AF1 (purpose unresolved)",
        26 or 27 or 30 or 31 => "Minute window",
        28 => "Event: clicked NPC",
        29 => "Ask yes/no question",
        32 or 33 or 36 => "Handler 0x61DC8 (purpose unresolved)",
        34 => "Handler 0x619C3 (purpose unresolved)",
        35 => "Handler 0x618C4 (purpose unresolved)",
        37 or 38 or 39 or 41 or 42 or 43 => "Complete if handler 0x5F88D succeeds (purpose unresolved)",
        40 => "Handler 0x6217C (purpose unresolved)",
        >= 44 and <= 50 => "Empty dispatch case",
        51 => "Say",
        _ => "No dispatch case"
    };

    private static bool IsEvent(ushort opcode) => opcode is 1 or 2 or 3 or 5 or 21 or 28;

    private static bool IsWindow(ushort opcode) => opcode is 16 or 26 or 27 or 30 or 31;

    // The event walker calls done after a matching opcode, even when the event did not set the output state.
    // Op 29 calls done inside 0x61BC8. The window cases and op 40 have no such path in the verified dispatch.
    public static bool UsesCompletion(ushort opcode) => (opcode <= 43 || opcode == 51) &&
                                                         opcode != 40 && !IsWindow(opcode);

    /// <summary>The verified use of an in-count slot. Section numbers come from the handlers' constants.</summary>
    internal static (string Role, int? Section) Operand(ushort opcode, int slot, ushort flags)
    {
        if (opcode >= CaseCount || opcode is >= 44 and <= 50)
        {
            return ("Unused", null);
        }

        if (slot == 0)
        {
            // 0x61D2E tests the state or its negation. Window setter 0x33481 applies bit 0 to a write.
            // Event handlers set the output directly. None of these writers calls the gate.
            if (IsEvent(opcode))
            {
                return ("Event output state", 9);
            }

            if (IsWindow(opcode))
            {
                return ((flags & 1) == 0 ? "Window output state" : "Inverted window output state", 9);
            }

            return ((flags & 1) == 0 ? "State gate" : "Negated state gate", 9);
        }

        if (IsWindow(opcode))
        {
            // Signed inclusive day bounds at 0x604ED/0x604F8, minute-of-day bounds at 0x6057A/0x60585.
            return slot switch
            {
                1 => ("Lower bound (inclusive)", null),
                2 => ("Upper bound (inclusive)", null),
                _ => ("Unused", null)
            };
        }

        return (opcode, slot) switch
        {
            // 0x631E1, 0x5FA50, 0x5FB00, 0x335AB and 0x5F73F.
            (0 or 1 or 3 or 5, 1) or (4, >= 1 and <= 4) => ("Item", 0),
            (1, 2) => ("NPC (-1 selects the default object)", 3),
            (0 or 5 or 22, 2) => ("Place", 4),
            (7, 1) => ("State to clear", 9),
            // 0x334DF loads the low words of slots 1 and 2; the nonnegative second-word branch calls 0x33009.
            (8, 1 or 2) => ("Quest loader argument", null),
            // 0x5FD0F/0x33559 select the foe. 0x5FD50 checks elapsed minutes, 0x5FD6B tests rand % 100,
            // and 0x5FD76 decrements the number remaining when the check succeeds.
            (9 or 22, 1) => ("Foe", 7),
            (9, 2) => ("Interval in minutes", null),
            (9, 3) => ("Inclusive random threshold (0–99 roll)", null),
            (9, 4) => ("Remaining creations", null),
            (10 or 11, 1) or (14 or 15, 2) => ("Dialog topic", 5),
            (12 or 13, 1) => ("Clock", 6),
            (14 or 15, 1) => ("Answer output state", 9),
            (14 or 15, 4) => ("Topic answer message block", null),
            // 0x338AB uses slot 2 as the journal line. 0x338C1/0x338D9 read slot 1's entry zero.
            (23, 1) => ("Journal message block", null),
            (23, 2) => ("Journal line", null),
            (28, 1) => ("Clicked NPC", 3),
            // The deferred response at 0x61C3C indexes slots 1 and 2, independently of the question block.
            (29, 1) => ("Yes output state", 9),
            (29, 2) => ("No output state", 9),
            (29, 3) => ("Question message block", null),
            // The listed handlers have further operands whose uses have not been established in this read.
            (2 or 17 or 18 or 19 or 20 or 21 or 24 or 25 or >= 32 and <= 43, _) =>
                ("Handler use unresolved", null),
            _ => ("Unused", null)
        };
    }
}
