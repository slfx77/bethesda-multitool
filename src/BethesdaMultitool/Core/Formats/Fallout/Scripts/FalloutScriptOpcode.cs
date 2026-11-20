namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     One registered opcode value of one game's interpreter: a row of <see cref="Fallout1ScriptOpcodes" /> or
///     <see cref="Fallout2ScriptOpcodes" />.
/// </summary>
/// <param name="Value">The value, 0x8000 to 0x8155; an instruction word dispatches on <c>word &amp; 0x3FF</c>.</param>
/// <param name="Name">The name; <paramref name="NameEvidence" /> says where it comes from.</param>
/// <param name="NameEvidence">Where the name comes from.</param>
/// <param name="Pops">
///     Values the handler pops from the data stack; null where the instruction defines them itself (call, pop_to_base,
///     while) or where the effect is not settled (<paramref name="Note" /> says why).
/// </param>
/// <param name="Pushes">Values it pushes; null with <paramref name="Pops" />.</param>
/// <param name="EffectEvidence">Where the effect comes from; null when no effect is stated.</param>
/// <param name="Control">How it moves the program counter.</param>
/// <param name="Note">What the evidence leaves open (two readings that differ, a hand correction), or null.</param>
internal sealed record FalloutScriptOpcode(
    int Value,
    string Name,
    FalloutOpcodeEvidence NameEvidence,
    int? Pops,
    int? Pushes,
    FalloutOpcodeEvidence? EffectEvidence,
    FalloutScriptControlKind Control,
    string? Note)
{
    /// <summary>The push family's value (C001 int, A001 float, 9001 string): the only one with inline data.</summary>
    public const int PushValue = 0x8001;

    /// <summary>0x8005, call.</summary>
    public const int CallValue = 0x8005;

    /// <summary>0x800D, the data-to-return-stack move a caller makes of its return address.</summary>
    public const int DataToReturnValue = 0x800D;

    /// <summary>0x802A, pop_to_base: drops the data stack to the frame base.</summary>
    public const int PopToBaseValue = 0x802A;

    /// <summary>0x8030, while.</summary>
    public const int WhileValue = 0x8030;

    /// <summary>True when the row states an effect.</summary>
    public bool HasEffect => Pops is not null && Pushes is not null;

    /// <summary>
    ///     True when the effect is not settled: no effect is stated and the instruction does not define its own
    ///     (the four handlers the two readers read differently: 0x802E, 0x807F, 0x808C, 0x8091).
    /// </summary>
    public bool IsEffectUnsettled => !HasEffect && Value is not (CallValue or PopToBaseValue or WhileValue);
}
