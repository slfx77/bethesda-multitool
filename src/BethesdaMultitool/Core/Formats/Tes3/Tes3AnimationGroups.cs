using System.Globalization;
using System.Text;

namespace BethesdaMultitool.Core.Formats.Tes3;

/// <summary>What one note of a Morrowind text key is to Morrowind.exe's text-key parser (0x4c30f0).</summary>
internal enum Tes3TextNoteKind
{
    /// <summary>"&lt;Group&gt;: &lt;Key&gt;": a key of the group's own key list.</summary>
    GroupKey,

    /// <summary>A note the parser reports as 'Bad note string': no group prefix, or a key outside the group's list.</summary>
    BadNote,

    /// <summary>"Sound: &lt;id&gt;" after a group key: a sound record id (resolved at run time, not here).</summary>
    Sound,

    /// <summary>"SoundGen: &lt;name&gt;" after a group key, the name one of the eight sound-generator kinds.</summary>
    SoundGen,

    /// <summary>A "Sound:" or "SoundGen:" note before any group key: the parser passes over it without a warning.</summary>
    IgnoredSound
}

/// <summary>The order problem Morrowind.exe warns about after a text-key block (0x4c39d4..0x4c3a5a).</summary>
internal enum Tes3TextKeyOrderProblem
{
    /// <summary>A kind-1 group's Loop Stop frame is before its Loop Start frame.</summary>
    LoopStopBeforeLoopStart,

    /// <summary>A kind-0 or kind-1 group's Stop frame is before its Start frame.</summary>
    StopBeforeStart
}

/// <summary>One parsed note of a text key.</summary>
/// <param name="KeyIndex">The stored text key the note belongs to (several notes share a key, split at LF).</param>
/// <param name="Time">The key's stored time.</param>
/// <param name="Text">The note as the warning prints it: from its start to the first CR, LF or NUL.</param>
/// <param name="Kind">The parser's verdict.</param>
/// <param name="Group">The group index (0..149), the current group for a sound note, or -1.</param>
/// <param name="Key">The key index into the kind's column (table[kind + 8 key]), or -1.</param>
/// <param name="Frame">ROUND(float32(time x 15)), the frame the parser stores or prints.</param>
/// <param name="SoundName">The sound id or sound-generator name of a sound note, else null.</param>
internal readonly record struct Tes3TextKey(
    int KeyIndex,
    float Time,
    string Text,
    Tes3TextNoteKind Kind,
    int Group,
    int Key,
    int Frame,
    string? SoundName);

/// <summary>The frames one group's keys stored, in the kind's key order (slot k = key k), zero where none was set.</summary>
/// <param name="Group">The group index.</param>
/// <param name="Frames">One slot per leading non-empty key name of the group's kind.</param>
internal sealed record Tes3TextKeyGroupFrames(int Group, IReadOnlyList<int> Frames);

/// <summary>One order warning, as the parser raises it after the block.</summary>
/// <param name="Group">The group index.</param>
/// <param name="Problem">Which frames are out of order.</param>
internal readonly record struct Tes3TextKeyOrderWarning(int Group, Tes3TextKeyOrderProblem Problem);

/// <summary>One stored text key: its time and its label bytes as stored (inline at 4.0.0.2).</summary>
/// <param name="Time">The stored time.</param>
/// <param name="Label">The stored label bytes.</param>
internal readonly record struct Tes3TextKeyInput(float Time, ReadOnlyMemory<byte> Label);

/// <summary>A whole text-key block as the parser reads it.</summary>
/// <param name="Notes">Every note, in key and note order.</param>
/// <param name="Groups">The groups a group key touched, in group-table order.</param>
/// <param name="Warnings">The order warnings, in group-table order.</param>
/// <param name="RetainedTextCharacters">Characters allocated for note text and sound names.</param>
internal sealed record Tes3TextKeyParse(
    IReadOnlyList<Tes3TextKey> Notes,
    IReadOnlyList<Tes3TextKeyGroupFrames> Groups,
    IReadOnlyList<Tes3TextKeyOrderWarning> Warnings,
    int RetainedTextCharacters);

/// <summary>
///     Morrowind.exe's animation-group tables and its text-key parser (Steam 2026-6-15 build, plain x86 PE, base
///     0x400000; MW-K8, docs/formats/morrowind-fixed-function-20261028.md section 6).
/// </summary>
/// <remarks>
///     <para>
///         Tables, read from the executable's data (game data, kept as stored): 150 group-name pointers at 0x78a970
///         (ending exactly at 0x78abc8, verifier K8-6a), a u32 kind per group at 0x78b0a8 (kind 1 x 112, 0 x 22, 2 x
///         6, 7 x 4, 3 x 3, 4, 5 and 6 one each), the key-name table at 0x78abc8, 8 kinds wide and 39 rows deep (312
///         entries ending exactly at 0x78b0a8, design D-3; name = table[kind + 8 key], K8-6a), and one key-index list
///         per group at 0x78b300 (39 u32 each, stride 0x9c, -1 terminated, ending exactly at 0x790e68; design review
///         DR-1, re-read by the stager). 145 of the 150 lists equal the kind's non-empty names; SpellCast and
///         HandToHand lack Equip Attach and Unequip Detach, Crossbow and ThrowWeapon lack Shoot Attach, BowAndArrow
///         lacks Shoot Follow Attach, and three lists fill all 39 slots without a terminator.
///     </para>
///     <para>
///         Parse, Read (verifier REA pseudocode of 0x4c30f0, the design review's capstone read of 0x4c3303..0x4c3381
///         and the stager's of 0x4c39c2..0x4c3a5a, 0x4928f0 and 0x492c70; the per-group lists and the kind gate of the
///         warnings are not in the verifier's verdict): a key's label is a C string. Its first note starts at the
///         label, or, when the label starts with CR, past the CR/LF run after its first LF; each later note starts past
///         the CR/LF run after the next LF. A note that begins, ASCII case folded, with "Sound:" or "SoundGen:" is a
///         sound note: passed over before any group key, else its id is the text after "Sound: " or "SoundGen: " (7 or
///         10 characters, the note ended at its first CR) up to the first ',' or else the first ' ', and a SoundGen
///         name must equal, folded, one of eight names (0x7b064c), else the note is bad. Any other note takes the first
///         group whose "%s:" is a folded prefix of it (no second group can match: no name holds a ':'), then the first
///         key of that group's list whose "%s: %s" is a folded prefix of it; no group or no key is a bad note. A group
///         key makes that group current and, when the time is above -1, stores ROUND(float32(time x 15)) in the group's
///         slot for that key: the product is stored to a float before its fistp (Read by the review, capstone,
///         0x4c34a6..0x4c34b2; the bad-note frames take the same float store at 0x4c35a2, 0x4c35f9 and 0x4c3761), so
///         0.3 s gives frame 4, not 5 (slots: the kind's leading non-empty names, zero-initialized; a key beyond them
///         is not stored); in a kind-1 group a Start key then sets Loop Start to the Start slot, and a Stop key Loop
///         Stop to the Stop slot, while those slots are still 0. After the block, per group in table order: kind 1
///         warns when Loop Stop is before Loop Start, kinds 0 and 1 when Stop is before Start (signed compares), other
///         kinds never.
///     </para>
///     <para>
///         Stated approximations: ROUND of the float32 product is taken as round half to even, and the float store as
///         round to nearest (the x87 control word in play is Assumed); a non-finite or out-of-range product gives
///         int.MinValue (the x87 integer indefinite, Inferred); a label that is only line breaks, or that starts with
///         CR and has no LF, yields no note (the engine would hand a null note to its compare; no retail label does); a
///         sound note shorter than its skip gives an empty id; whether a Sound id names a sound record, and whether the
///         creature has the SoundGen, are run-time lookups not modeled here (the engine reports a miss as a bad note).
///         The shared open-group list (kinds 0 to 2, at most five) that sound notes also reach is not modeled. Which
///         group a placed reference plays, its window and its phase are Open (K8-6b).
///     </para>
/// </remarks>
internal static class Tes3AnimationGroups
{
    /// <summary>The number of groups (0x78a970..0x78abc8).</summary>
    public const int GroupCount = 150;

    /// <summary>The kinds the key-name table is wide.</summary>
    public const int KindCount = 8;

    /// <summary>The rows the key-name table is deep and the slots each group's key list holds.</summary>
    public const int KeyRows = 39;

    /// <summary>The engine's text for a kind-1 loop-order warning (0x7a6f7c): group name, then model name.</summary>
    public const string LoopOrderWarningFormat = "{0}: Loop Stop frame is before Loop Start frame in \"{1}\".";

    /// <summary>The engine's text for a start-order warning (0x7a6f4c): group name, then model name.</summary>
    public const string StopOrderWarningFormat = "{0}: Stop frame is before Start frame in \"{1}\".";

    /// <summary>The engine's text for a bad note (0x7a6fc8): note, frame, model name.</summary>
    public const string BadNoteFormat = "Bad note string \"{0}\" frame {1} in \"{2}\".";

    private const string SoundPrefix = "Sound:";
    private const string SoundGenPrefix = "SoundGen:";
    private const int SoundSkip = 7;
    private const int SoundGenSkip = 10;
    private const byte Cr = 0x0D;
    private const byte Lf = 0x0A;

    /// <summary>The eight sound-generator names a SoundGen note may name (0x7b064c..0x7b066c).</summary>
    private static readonly string[] SoundGenNames =
        ["Left", "Right", "SwimLeft", "SwimRight", "Moan", "Roar", "Scream", "Land"];

    private static readonly string[] GroupNames =
    [
        "Idle", "Idle2", "Idle3", "Idle4", "Idle5", "Idle6", "Idle7", "Idle8", "Idle9", "Idlehh", "Idle1h", "Idle2c",
        "Idle2w", "IdleSwim", "IdleSpell", "IdleCrossbow", "IdleSneak", "IdleStorm", "Torch", "Hit1", "Hit2", "Hit3",
        "Hit4", "Hit5", "SwimHit1", "SwimHit2", "SwimHit3", "Death1", "Death2", "Death3", "Death4", "Death5",
        "DeathKnockDown", "DeathKnockOut", "KnockDown", "KnockOut", "SwimDeath", "SwimDeath2", "SwimDeath3",
        "SwimDeathKnockDown", "SwimDeathKnockOut", "SwimKnockOut", "SwimKnockDown", "SwimWalkForward",
        "SwimWalkBack", "SwimWalkLeft", "SwimWalkRight", "SwimRunForward", "SwimRunBack", "SwimRunLeft",
        "SwimRunRight", "SwimTurnLeft", "SwimTurnRight", "WalkForward", "WalkBack", "WalkLeft", "WalkRight",
        "TurnLeft", "TurnRight", "RunForward", "RunBack", "RunLeft", "RunRight", "SneakForward", "SneakBack",
        "SneakLeft", "SneakRight", "Jump", "WalkForwardhh", "WalkBackhh", "WalkLefthh", "WalkRighthh", "TurnLefthh",
        "TurnRighthh", "RunForwardhh", "RunBackhh", "RunLefthh", "RunRighthh", "SneakForwardhh", "SneakBackhh",
        "SneakLefthh", "SneakRighthh", "Jumphh", "WalkForward1h", "WalkBack1h", "WalkLeft1h", "WalkRight1h",
        "TurnLeft1h", "TurnRight1h", "RunForward1h", "RunBack1h", "RunLeft1h", "RunRight1h", "SneakForward1h",
        "SneakBack1h", "SneakLeft1h", "SneakRight1h", "Jump1h", "WalkForward2c", "WalkBack2c", "WalkLeft2c",
        "WalkRight2c", "TurnLeft2c", "TurnRight2c", "RunForward2c", "RunBack2c", "RunLeft2c", "RunRight2c",
        "SneakForward2c", "SneakBack2c", "SneakLeft2c", "SneakRight2c", "Jump2c", "WalkForward2w", "WalkBack2w",
        "WalkLeft2w", "WalkRight2w", "TurnLeft2w", "TurnRight2w", "RunForward2w", "RunBack2w", "RunLeft2w",
        "RunRight2w", "SneakForward2w", "SneakBack2w", "SneakLeft2w", "SneakRight2w", "Jump2w", "SpellCast",
        "SpellTurnLeft", "SpellTurnRight", "Attack1", "Attack2", "Attack3", "SwimAttack1", "SwimAttack2",
        "SwimAttack3", "HandToHand", "Crossbow", "BowAndArrow", "ThrowWeapon", "WeaponOneHand", "WeaponTwoHand",
        "WeaponTwoWide", "Shield", "PickProbe", "InventoryHandToHand", "InventoryWeaponOneHand",
        "InventoryWeaponTwoHand", "InventoryWeaponTwoWide"
    ];

    private static readonly int[] GroupKinds =
    [
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1,
        0, 0, 0, 0, 0, 1, 0, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1,
        1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 6, 1, 1, 2, 2, 2, 2, 2, 2, 7, 3, 3, 3, 7, 7, 7,
        4, 5, 1, 1, 1, 1
    ];

    private static readonly string[] KeyNames =
    [
        "Start", "Start", "Start", "Equip Start", "Block Start", "Equip Start", "Equip Start", "Equip Start",
        "Stop", "Stop", "Hit", "Equip Attach", "Block Hit", "Equip Attach", "Equip Attach", "Equip Attach",
        "", "Loop Start", "Stop", "Equip Stop", "Block Stop", "Equip Stop", "Equip Stop", "Equip Stop",
        "", "Loop Stop", "", "Unequip Start", "", "Unequip Start", "Unequip Start", "Unequip Start",
        "", "", "", "Unequip Detach", "", "Unequip Detach", "Unequip Detach", "Unequip Detach",
        "", "", "", "Unequip Stop", "", "Unequip Stop", "Unequip Stop", "Unequip Stop",
        "", "", "", "Shoot Start", "", "Start", "Self Start", "Slash Start",
        "", "", "", "Shoot Attach", "", "Stop", "Self Release", "Slash Min Attack",
        "", "", "", "Shoot Min Attack", "", "", "Self Stop", "Slash Max Attack",
        "", "", "", "Shoot Max Attack", "", "", "Touch Start", "Slash Min Hit",
        "", "", "", "Shoot Min Hit", "", "", "Touch Release", "Slash Hit",
        "", "", "", "Shoot Release", "", "", "Touch Stop", "Slash Small Follow Start",
        "", "", "", "Shoot Follow Start", "", "", "Target Start", "Slash Small Follow Stop",
        "", "", "", "Shoot Follow Attach", "", "", "Target Release", "Slash Medium Follow Start",
        "", "", "", "Shoot Follow Stop", "", "", "Target Stop", "Slash Medium Follow Stop",
        "", "", "", "", "", "", "", "Slash Large Follow Start",
        "", "", "", "", "", "", "", "Slash Large Follow Stop",
        "", "", "", "", "", "", "", "Chop Start",
        "", "", "", "", "", "", "", "Chop Min Attack",
        "", "", "", "", "", "", "", "Chop Max Attack",
        "", "", "", "", "", "", "", "Chop Min Hit",
        "", "", "", "", "", "", "", "Chop Hit",
        "", "", "", "", "", "", "", "Chop Small Follow Start",
        "", "", "", "", "", "", "", "Chop Small Follow Stop",
        "", "", "", "", "", "", "", "Chop Medium Follow Start",
        "", "", "", "", "", "", "", "Chop Medium Follow Stop",
        "", "", "", "", "", "", "", "Chop Large Follow Start",
        "", "", "", "", "", "", "", "Chop Large Follow Stop",
        "", "", "", "", "", "", "", "Thrust Start",
        "", "", "", "", "", "", "", "Thrust Min Attack",
        "", "", "", "", "", "", "", "Thrust Max Attack",
        "", "", "", "", "", "", "", "Thrust Min Hit",
        "", "", "", "", "", "", "", "Thrust Hit",
        "", "", "", "", "", "", "", "Thrust Small Follow Start",
        "", "", "", "", "", "", "", "Thrust Small Follow Stop",
        "", "", "", "", "", "", "", "Thrust Medium Follow Start",
        "", "", "", "", "", "", "", "Thrust Medium Follow Stop",
        "", "", "", "", "", "", "", "Thrust Large Follow Start",
        "", "", "", "", "", "", "", "Thrust Large Follow Stop"
    ];

    private static readonly int[][] GroupKeyLists =
    [
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1, 2, 3],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1],
        [0, 1, 2, 3],
        [0, 1],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 2, 6, 7, 8, 9, 10, 11, 12, 13, 14, 3, 5],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2],
        [0, 1, 2],
        [0, 1, 2],
        [0, 1, 2],
        [0, 1, 2],
        [0, 1, 2],
        [
            0, 2, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31,
            32, 33, 34, 35, 36, 37, 38, 3, 5
        ],
        [0, 1, 2, 6, 8, 9, 10, 11, 12, 13, 14, 3, 4, 5],
        [0, 1, 2, 6, 7, 8, 9, 10, 11, 12, 14, 3, 4, 5],
        [0, 1, 2, 6, 8, 9, 10, 11, 12, 13, 14, 3, 4, 5],
        [
            0, 1, 2, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30,
            31, 32, 33, 34, 35, 36, 37, 38, 3, 4, 5
        ],
        [
            0, 1, 2, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30,
            31, 32, 33, 34, 35, 36, 37, 38, 3, 4, 5
        ],
        [
            0, 1, 2, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30,
            31, 32, 33, 34, 35, 36, 37, 38, 3, 4, 5
        ],
        [0, 1, 2],
        [0, 1, 2, 6, 7, 3, 4, 5],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3],
        [0, 1, 2, 3]
    ];

    /// <summary>The group's name as stored (0x78a970).</summary>
    internal static string GroupName(int group)
    {
        return GroupNames[group];
    }

    /// <summary>The group's kind, 0 to 7 (0x78b0a8).</summary>
    internal static int Kind(int group)
    {
        return GroupKinds[group];
    }

    /// <summary>The key name table[kind + 8 key] (0x78abc8), empty for an unused slot.</summary>
    internal static string KeyName(int kind, int key)
    {
        return KeyNames[kind + KindCount * key];
    }

    /// <summary>The group's key-index list (0x78b300), up to its -1 terminator or all 39 slots.</summary>
    internal static IReadOnlyList<int> KeyList(int group)
    {
        return GroupKeyLists[group];
    }

    /// <summary>A kind's frame slots: its leading non-empty key names, at most 39 (0x4928f0).</summary>
    internal static int FrameSlots(int kind)
    {
        var count = 0;
        while (count < KeyRows && KeyName(kind, count).Length > 0)
        {
            count++;
        }

        return count;
    }

    /// <summary>
    ///     ROUND(float32(time x 15)), the frame the parser stores and prints: the engine stores the product to a float
    ///     before its fistp (0x4c34a6..0x4c34b2), so the double product is rounded to float32 first (see the remarks'
    ///     approximations).
    /// </summary>
    internal static int Frame(float time)
    {
        var stored = (float)(time * 15.0);
        var product = Math.Round(stored, MidpointRounding.ToEven);
        return double.IsFinite(product) && product >= int.MinValue && product <= int.MaxValue
            ? (int)product
            : int.MinValue;
    }

    /// <summary>Parses keys given as text, each encoded as Latin-1 (a convenience for tests and tools).</summary>
    internal static Tes3TextKeyParse Parse(params (float Time, string Text)[] keys)
    {
        ArgumentNullException.ThrowIfNull(keys);
        var inputs = new Tes3TextKeyInput[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            inputs[i] = new Tes3TextKeyInput(keys[i].Time, Encoding.Latin1.GetBytes(keys[i].Text));
        }

        return Parse(inputs);
    }

    /// <summary>Parses one text-key block in stored key order, as 0x4c30f0 does (see the remarks).</summary>
    /// <param name="keys">Stored keys; each label may expand to several notes.</param>
    /// <param name="cancellationToken">Observed before each key, note and group.</param>
    /// <param name="maximumNotes">Remaining expanded-note admission budget; no note is silently dropped.</param>
    /// <param name="maximumTextCharacters">Remaining character budget for note text and sound names.</param>
    /// <exception cref="NotSupportedException">Expansion exceeds a supplied budget.</exception>
    internal static Tes3TextKeyParse Parse(IReadOnlyList<Tes3TextKeyInput> keys,
        CancellationToken cancellationToken = default, int maximumNotes = int.MaxValue,
        int maximumTextCharacters = int.MaxValue)
    {
        ArgumentNullException.ThrowIfNull(keys);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumNotes);
        ArgumentOutOfRangeException.ThrowIfNegative(maximumTextCharacters);
        cancellationToken.ThrowIfCancellationRequested();
        var remainingTextCharacters = maximumTextCharacters;
        var notes = new List<Tes3TextKey>();
        var frames = new int[]?[GroupCount];
        var current = -1;
        for (var keyIndex = 0; keyIndex < keys.Count; keyIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var label = keys[keyIndex].Label.Span;
            var nul = label.IndexOf((byte)0);
            if (nul >= 0)
            {
                label = label[..nul];
            }

            if (label.Length == 0)
            {
                continue;
            }

            var start = 0;
            if (label[0] == Cr)
            {
                var firstLf = label.IndexOf(Lf);
                if (firstLf < 0)
                {
                    continue;
                }

                start = SkipBreaks(label, firstLf);
                if (start >= label.Length)
                {
                    continue;
                }
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (notes.Count == maximumNotes)
                {
                    throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                        $"Morrowind text-key expansion exceeds its {maximumNotes}-note admission budget."));
                }

                var note = label[start..];
                notes.Add(ParseNote(keyIndex, keys[keyIndex].Time, note, frames, ref current,
                    ref remainingTextCharacters));
                var lf = note.IndexOf(Lf);
                if (lf < 0)
                {
                    break;
                }

                var next = SkipBreaks(note, lf);
                if (next >= note.Length)
                {
                    break;
                }

                start += next;
            }
        }

        var groups = new List<Tes3TextKeyGroupFrames>();
        var warnings = new List<Tes3TextKeyOrderWarning>();
        for (var group = 0; group < GroupCount; group++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (frames[group] is not { } slots)
            {
                continue;
            }

            groups.Add(new Tes3TextKeyGroupFrames(group, slots));
            var kind = GroupKinds[group];
            if (kind == 1 && slots[3] < slots[2])
            {
                warnings.Add(new Tes3TextKeyOrderWarning(group, Tes3TextKeyOrderProblem.LoopStopBeforeLoopStart));
            }

            if (kind is 0 or 1 && slots[1] < slots[0])
            {
                warnings.Add(new Tes3TextKeyOrderWarning(group, Tes3TextKeyOrderProblem.StopBeforeStart));
            }
        }

        return new Tes3TextKeyParse(notes.AsReadOnly(), groups.AsReadOnly(), warnings.AsReadOnly(),
            maximumTextCharacters - remainingTextCharacters);
    }

    /// <summary>The engine's warning text for an order problem.</summary>
    internal static string OrderWarningText(Tes3TextKeyOrderWarning warning, string modelName)
    {
        return string.Format(CultureInfo.InvariantCulture,
            warning.Problem == Tes3TextKeyOrderProblem.LoopStopBeforeLoopStart
                ? LoopOrderWarningFormat
                : StopOrderWarningFormat,
            GroupNames[warning.Group], modelName);
    }

    /// <summary>The engine's warning text for a bad note.</summary>
    internal static string BadNoteText(Tes3TextKey note, string modelName)
    {
        return string.Format(CultureInfo.InvariantCulture, BadNoteFormat, note.Text, note.Frame, modelName);
    }

    /// <summary>Classifies one note and updates the current group and its authored frame slots.</summary>
    /// <param name="keyIndex">Index of the stored key that owns the note.</param>
    /// <param name="time">Stored source time used for the engine frame conversion.</param>
    /// <param name="note">Borrowed label suffix beginning at this note, with the source NUL already removed.</param>
    /// <param name="frames">Per-group frame arrays, allocated only when a group is first used.</param>
    /// <param name="current">Current group index, replaced only by an accepted group key.</param>
    /// <param name="remainingTextCharacters">Shared remaining budget, debited before note and sound strings allocate.</param>
    /// <returns>The note verdict, retained text, frame and optional sound name.</returns>
    /// <exception cref="NotSupportedException">The retained note or sound text exceeds its remaining budget.</exception>
    /// <remarks>Searches fixed group/key tables and scans source text; storage is the admitted strings and any first-use frame array.</remarks>
    private static Tes3TextKey ParseNote(int keyIndex, float time, ReadOnlySpan<byte> note, int[]?[] frames,
        ref int current, ref int remainingTextCharacters)
    {
        var text = ReadAdmittedText(UpTo(note, Cr, Lf), ref remainingTextCharacters);
        var frame = Frame(time);
        var soundGen = StartsWithFolded(note, SoundGenPrefix);
        if (soundGen || StartsWithFolded(note, SoundPrefix))
        {
            if (current < 0)
            {
                return new Tes3TextKey(keyIndex, time, text, Tes3TextNoteKind.IgnoredSound, -1, -1, frame, null);
            }

            // The engine ends the note at its first CR, skips "Sound: " or "SoundGen: ", then cuts the id at the
            // first ',' or, without one, the first ' '.
            var body = UpTo(note, Cr, Cr);
            var skip = soundGen ? SoundGenSkip : SoundSkip;
            var rest = body.Length >= skip ? body[skip..] : ReadOnlySpan<byte>.Empty;
            var cut = rest.IndexOf((byte)',');
            if (cut < 0)
            {
                cut = rest.IndexOf((byte)' ');
            }

            var name = ReadAdmittedText(cut < 0 ? rest : rest[..cut], ref remainingTextCharacters);
            if (soundGen && !IsSoundGenName(name))
            {
                return new Tes3TextKey(keyIndex, time, text, Tes3TextNoteKind.BadNote, current, -1, frame, name);
            }

            return new Tes3TextKey(keyIndex, time, text,
                soundGen ? Tes3TextNoteKind.SoundGen : Tes3TextNoteKind.Sound, current, -1, frame, name);
        }

        var group = -1;
        for (var candidate = 0; candidate < GroupCount; candidate++)
        {
            if (StartsWithFolded(note, GroupNames[candidate], ":"))
            {
                group = candidate;
                break;
            }
        }

        if (group < 0)
        {
            return new Tes3TextKey(keyIndex, time, text, Tes3TextNoteKind.BadNote, -1, -1, frame, null);
        }

        var kind = GroupKinds[group];
        foreach (var key in GroupKeyLists[group])
        {
            if (!StartsWithFolded(note, GroupNames[group], ": ", KeyName(kind, key)))
            {
                continue;
            }

            current = group;
            var slots = frames[group] ??= new int[FrameSlots(kind)];
            if (time > -1f && key < slots.Length)
            {
                slots[key] = frame;
            }

            if (kind == 1)
            {
                if (key == 0 && slots[2] == 0)
                {
                    slots[2] = slots[0];
                }
                else if (key == 1 && slots[3] == 0)
                {
                    slots[3] = slots[1];
                }
            }

            return new Tes3TextKey(keyIndex, time, text, Tes3TextNoteKind.GroupKey, group, key, frame, null);
        }

        return new Tes3TextKey(keyIndex, time, text, Tes3TextNoteKind.BadNote, group, -1, frame, null);
    }

    /// <summary>Admits Latin-1 text by its exact character count before allocating its string.</summary>
    private static string ReadAdmittedText(ReadOnlySpan<byte> text, ref int remainingTextCharacters)
    {
        if (text.Length > remainingTextCharacters)
        {
            throw new NotSupportedException(string.Create(CultureInfo.InvariantCulture,
                $"Morrowind text-key text exceeds its remaining {remainingTextCharacters}-character admission budget."));
        }

        remainingTextCharacters -= text.Length;
        return Encoding.Latin1.GetString(text);
    }

    /// <summary>Skips consecutive carriage returns and line feeds from an existing label position.</summary>
    /// <param name="text">Borrowed label bytes.</param>
    /// <param name="index">Start position within the label or at its end.</param>
    /// <returns>The first position after the run, possibly the label length.</returns>
    /// <remarks>Time is linear in the skipped run; no storage is allocated.</remarks>
    private static int SkipBreaks(ReadOnlySpan<byte> text, int index)
    {
        while (index < text.Length && text[index] is Cr or Lf)
        {
            index++;
        }

        return index;
    }

    /// <summary>Returns the label prefix before the first occurrence of either delimiter.</summary>
    /// <param name="text">Borrowed bytes to scan.</param>
    /// <param name="first">First terminating byte.</param>
    /// <param name="second">Second terminating byte, which may equal the first.</param>
    /// <returns>A borrowed prefix, or the complete span when neither delimiter occurs.</returns>
    /// <remarks>Time is linear in the examined bytes; slicing does not allocate.</remarks>
    private static ReadOnlySpan<byte> UpTo(ReadOnlySpan<byte> text, byte first, byte second)
    {
        var end = text.IndexOfAny(first, second);
        return end < 0 ? text : text[..end];
    }

    /// <summary>Matches a retained sound-generator name against the eight engine names with ASCII case folding.</summary>
    /// <param name="name">Already admitted, non-null sound-generator name.</param>
    /// <returns>True when a complete engine name matches.</returns>
    /// <remarks>Compares only equal-length candidates in a fixed table and allocates no storage.</remarks>
    private static bool IsSoundGenName(string name)
    {
        foreach (var candidate in SoundGenNames)
        {
            if (candidate.Length != name.Length)
            {
                continue;
            }

            var equal = true;
            for (var i = 0; i < name.Length && equal; i++)
            {
                equal = Fold(candidate[i]) == Fold(name[i]);
            }

            if (equal)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>True when the text begins with the parts, ASCII case folded (the C locale's _strnicmp).</summary>
    private static bool StartsWithFolded(ReadOnlySpan<byte> text, string first, string second = "", string third = "")
    {
        if (text.Length < first.Length + second.Length + third.Length)
        {
            return false;
        }

        var index = 0;
        return Matches(text, ref index, first) && Matches(text, ref index, second) && Matches(text, ref index, third);
    }

    /// <summary>Matches one ASCII-folded prefix part while advancing the caller's label position.</summary>
    /// <param name="text">Borrowed bytes with enough remaining space for the complete part.</param>
    /// <param name="index">Current offset, advanced for each matching character before success or failure.</param>
    /// <param name="part">The fixed engine prefix part to match.</param>
    /// <returns>True when every character in the part matches.</returns>
    /// <remarks>The caller checks combined prefix length. Time is linear in the part length; no storage is allocated.</remarks>
    private static bool Matches(ReadOnlySpan<byte> text, ref int index, string part)
    {
        foreach (var character in part)
        {
            if (Fold((char)text[index]) != Fold(character))
            {
                return false;
            }

            index++;
        }

        return true;
    }

    /// <summary>Converts ASCII uppercase letters to lowercase and preserves every other character.</summary>
    /// <param name="value">Character to compare using the engine's C-locale rule.</param>
    /// <returns>The folded character, with constant time and no allocation.</returns>
    private static char Fold(char value)
    {
        return value is >= 'A' and <= 'Z' ? (char)(value + 32) : value;
    }
}
