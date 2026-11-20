namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>How an opcode moves the program counter (REPORT.md part 2, "Control transfer"; VERIFY.md V2).</summary>
internal enum FalloutScriptControlKind
{
    /// <summary>Falls through to the next instruction.</summary>
    None,

    /// <summary>0x8004: pops the target and jumps.</summary>
    Jump,

    /// <summary>0x802F: pops the condition, then the target; jumps when the condition is 0.</summary>
    If,

    /// <summary>
    ///     0x8030: pops the condition; only when it is 0 does it also pop the target and jump, so the target stays on
    ///     the stack while the condition is true.
    /// </summary>
    While,

    /// <summary>0x8005: pops the procedure index; the count and the arguments go to the callee.</summary>
    Call,

    /// <summary>
    ///     0x801C, 0x801D and the bootstrap's stubs 0x8020 to 0x8026: return or exit through the return stack.
    /// </summary>
    Return,

    /// <summary>0x800E, 0x8010 (exit_prog) and 0x8011: the program stops.</summary>
    Exit
}
