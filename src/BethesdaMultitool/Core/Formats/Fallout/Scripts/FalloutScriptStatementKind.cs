namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>What one line of a statement listing is.</summary>
internal enum FalloutScriptStatementKind
{
    /// <summary>An opcode that leaves no value (a STATEMENT): <c>gsay_reply(47, 113)</c>.</summary>
    Opcode,

    /// <summary>A call of a procedure (a STATEMENT): <c>call Node001()</c>.</summary>
    Call,

    /// <summary>A store to a procedure variable, 0x8031 (a STATEMENT).</summary>
    Store,

    /// <summary>An opcode that stops the program, 0x800E, 0x8010, 0x8011 (a STATEMENT).</summary>
    Exit,

    /// <summary>
    ///     An opcode whose effect is not settled (a STATEMENT, shown as its word: the values on the stack are not
    ///     followed past it).
    /// </summary>
    Raw,

    /// <summary>An <c>if</c>, 0x802F: structure, not a statement.</summary>
    If,

    /// <summary>A <c>while</c>, 0x8030: structure, not a statement.</summary>
    While,

    /// <summary>A jump, 0x8004: structure, not a statement.</summary>
    Jump,

    /// <summary>A return, 0x801C or 0x801D: structure, not a statement.</summary>
    Return,

    /// <summary>A value dropped by 0x801A that is not a call's result: structure, not a statement.</summary>
    Discard
}
