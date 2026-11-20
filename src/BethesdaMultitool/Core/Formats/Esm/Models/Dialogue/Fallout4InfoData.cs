namespace BethesdaMultitool.Core.Formats.Esm.Models.Dialogue;

/// <summary>
///     The Fallout 4 INFO fields the shared <c>DialogueRecord</c> does not hold, as stored: the
///     whole ENAM word (the response flags by the program's names: <c>Fallout4InfoFlags</c>) and its reset word, the
///     record's form flags, GNAM, TSCE, INTV and INCC. Set by the Fallout 4 extractor for Fallout 4 alone (as
///     <c>Tes3</c> is Morrowind's); null for every other game, Fallout 76 included.
///     <para>
///         What the game does with them, by rule: a spoken INFO with TSCE starts that scene at its INTV phase (default
///         0) at the line's begin step, or at its end when flag 0x01 is set (Fallout 4 rule 13); INCC is the speech
///         challenge level (rule 36); a form flag 0x40 INFO is a group whose members name it in GNAM (rule 19); a
///         group's flags reach its members at load (rule 26).
///     </para>
///     <para>
///         Not read: what flag 0x40 (End Running Scene, the program's QEndRunningScene) does when such a line is
///         spoken (stated as not read wherever it shows), the use of 0x80 and 0x400 (named, not simulated), the reset
///         word's unit and clock (rules 21 and 26 name the reset word; its clock is not read), and every flag's effect
///         at a line's begin step.
///     </para>
/// </summary>
public sealed record Fallout4InfoData : IReflectedEsmModel
{
    /// <summary>The ENAM response flags word as stored (its low 16 bits); 0 when not stored.</summary>
    public ushort Flags { get; init; }

    /// <summary>
    ///     The ENAM reset word (the word after the flags) as stored; null when ENAM is shorter than four bytes. xEdit
    ///     reads hours = value / 2730 (the master stores 2730 on 3,133 INFOs, and 1365, 273, 65535); the unit is not
    ///     read in Fallout4.exe (rules 21 and 26 call it the reset word).
    /// </summary>
    public ushort? ResetWord { get; init; }

    /// <summary>The INFO record header's form flags (0x40 an INFO group, 0x20 deleted).</summary>
    public uint RecordFlags { get; init; }

    /// <summary>GNAM, the INFO group this INFO is a member of; null when not stored or zero.</summary>
    public uint? GroupFormId { get; init; }

    /// <summary>TSCE, the scene this INFO starts when spoken (rule 13); null when not stored or zero.</summary>
    public uint? StartSceneFormId { get; init; }

    /// <summary>
    ///     INTV, the phase the started scene starts at (rule 13); null when not stored, which the game reads as phase
    ///     0. A stored 0 stays 0.
    /// </summary>
    public uint? StartScenePhase { get; init; }

    /// <summary>INCC, the speech challenge level (rule 36); null when not stored.</summary>
    public uint? ChallengeLevel { get; init; }

    /// <summary>Form flag 0x40: this INFO is a group (rule 19).</summary>
    public bool IsGroup => (RecordFlags & 0x40) != 0;

    /// <summary>Form flag 0x20: deleted (CheckCondition fails it, scout-verify item 6).</summary>
    public bool IsDeleted => (RecordFlags & 0x20) != 0;
}
