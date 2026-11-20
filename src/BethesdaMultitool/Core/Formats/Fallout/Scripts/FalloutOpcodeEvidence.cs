namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     Where an opcode's name or stack effect comes from, a closed set. Each row of <see cref="Fallout1ScriptOpcodes"
///     /> and <see cref="Fallout2ScriptOpcodes" /> carries one for its name and one for its effect, as the
///     investigator's table states it (F12-INT/re/opcode_table.json) with the verifier's corrections.
/// </summary>
internal enum FalloutOpcodeEvidence
{
    /// <summary>
    ///     Read in both FALLOUTW (1997) and FALLOUT2 (1998): the handler's own error-message name, or its effect.
    /// </summary>
    BothExecutables,

    /// <summary>
    ///     Read in one executable only: a value bound to a different function in each game, or one read in one
    ///     executable and applied to the other's identical handler.
    /// </summary>
    OneExecutable,

    /// <summary>
    ///     A name or effect resting on the documentation pages the investigator lists, not on the executable.
    /// </summary>
    DocumentationPage,

    /// <summary>A label of ours (the interpreter's arithmetic, comparisons, frame and stack moves).</summary>
    Ours
}
