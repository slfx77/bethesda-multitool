namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     One entry of a Fallout <c>.INT</c>'s procedure table: six BIG-endian u32 at 0x2E + 24 x index (name offset,
///     flags, time, condition offset, body offset, argument count; field order from the handlers 8005 and 8027:
///     VERIFY.md V1). No procedure of the six builds sets a flag, a time or a condition offset; the argument count is
///     0 throughout Fallout and non-zero on 97 Fallout 2 procedures.
/// </summary>
internal sealed record FalloutScriptProcedure
{
    /// <summary>Flag 0x01: timed, its time at +8 (read in the handler 8006; no build sets it).</summary>
    public const uint TimedFlag = 0x01;

    /// <summary>Flag 0x04: imported (read in the handler 8005; no build sets it).</summary>
    public const uint ImportedFlag = 0x04;

    /// <summary>Flag 0x10: critical (read in the handler 8005; no build sets it).</summary>
    public const uint CriticalFlag = 0x10;

    /// <summary>The procedure's index in the table, the number an option target and a call name.</summary>
    public required int Index { get; init; }

    /// <summary>The name's offset, relative to the identifier table's size word.</summary>
    public required uint NameOffset { get; init; }

    /// <summary>The name, or null when no identifier starts at <see cref="NameOffset" />.</summary>
    public required string? Name { get; init; }

    /// <summary>The raw flag word.</summary>
    public required uint Flags { get; init; }

    /// <summary>The time word (meaningful only with <see cref="TimedFlag" />).</summary>
    public required uint Time { get; init; }

    /// <summary>The condition offset word, never non-zero in the six builds; its meaning is not read.</summary>
    public required uint ConditionOffset { get; init; }

    /// <summary>The body's file offset: 0 on the 68 bodiless procedures of SURF.INT (a truncated compile).</summary>
    public required uint BodyOffset { get; init; }

    /// <summary>The argument count.</summary>
    public required uint ArgumentCount { get; init; }

    /// <summary>
    ///     Where the body ends: the next distinct body's offset, or the file's end. Equal to <see cref="BodyOffset" />
    ///     for an empty body (one at the end of the file) and 0 for a procedure without a body.
    /// </summary>
    public required int BodyEnd { get; init; }

    /// <summary>
    ///     The procedure whose body this one shares, or null when it owns its body. Procedure 0 (always fourteen dots)
    ///     shares PROCEDURE 1's body, not "start"'s (952 of 952 and 1,441 of 1,443 scripts; procedure 1 is named start
    ///     in only 923 and 196: VERIFY.md V1).
    /// </summary>
    public required int? SharesBodyWith { get; init; }

    /// <summary>True when <see cref="TimedFlag" /> is set.</summary>
    public bool IsTimed => (Flags & TimedFlag) != 0;

    /// <summary>True when <see cref="ImportedFlag" /> is set.</summary>
    public bool IsImported => (Flags & ImportedFlag) != 0;

    /// <summary>True when <see cref="CriticalFlag" /> is set.</summary>
    public bool IsCritical => (Flags & CriticalFlag) != 0;

    /// <summary>True when the procedure has a body with at least one byte.</summary>
    public bool HasBody => BodyOffset != 0 && BodyEnd > BodyOffset;
}
