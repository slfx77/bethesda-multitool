namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>
///     What a tolerated condition is. A script with any of them is read, listed and reported, never refused: every
///     one of the residues of the six builds is a broken script, not an error of the reader (VERIFY.md V6, V10).
/// </summary>
internal enum FalloutScriptConditionKind
{
    /// <summary>
    ///     The 42-byte bootstrap is not the standard one, or its init operand is not where the code starts.
    /// </summary>
    NonStandardBootstrap,

    /// <summary>A table's terminator word is not FFFFFFFF.</summary>
    TableTerminatorMissing,

    /// <summary>A procedure's body offset is 0 (SURF.INT: 68 procedures, a truncated compile).</summary>
    BodyOffsetZero,

    /// <summary>
    ///     A procedure's body starts at the file's end: an empty body (1 Fallout, 3 Fallout 2 procedures).
    /// </summary>
    BodyAtEndOfFile,

    /// <summary>A procedure's body starts inside the header or the tables, before the code.</summary>
    BodyOutsideCode,

    /// <summary>The script has one procedure, procedure 0 (MIJERKY, MIJOSHLF).</summary>
    SingleProcedure,

    /// <summary>Two procedures other than procedure 0 share one body (none in the six builds).</summary>
    SharedBody,

    /// <summary>A procedure's name offset names no identifier.</summary>
    NameMissing,

    /// <summary>A word with bit 15 clear: the body stops there ("Bad opcode").</summary>
    BadWord,

    /// <summary>
    ///     A value none of this game's 340 registrations holds: the body stops there ("Undefined opcode").
    /// </summary>
    UndefinedOpcode,

    /// <summary>
    ///     A push whose operand runs past its body's end, or a word cut by the end: the body stops there.
    /// </summary>
    OperandPastEnd,

    /// <summary>The file is over the size bound, or a body or the script over its instruction bound.</summary>
    OverBound,

    /// <summary>
    ///     A jump to the bootstrap's exit_prog at 0x12 (SURF, MIJERKY, MIJOSHLF): listed as "exit program".
    /// </summary>
    JumpIntoBootstrap,

    /// <summary>
    ///     An opcode finds fewer values than it pops: an older argument count (GATEDEMO and SAMMY: start_gdialog with
    ///     4; GLOW4W~1 twice and PRISON: critter_damage with 2; MITOILET: set_local_var with 1).
    /// </summary>
    ArgumentCountShort,

    /// <summary>A static call passes another argument count than the procedure takes (SCCOP 0x1672).</summary>
    CallArgumentCount,

    /// <summary>
    ///     Results a procedure leaves on the stack and nothing pops; counted per script, not flagged per site.
    /// </summary>
    LeakedResult,

    /// <summary>A use of one of the four opcodes whose effect the two readers read differently.</summary>
    EffectNotSettled,

    /// <summary>The lower operand of 0x8015 is a string value, not a name (printed as a value).</summary>
    StringValueAsName,

    /// <summary>
    ///     A string or name operand that names no entry of its table, or a call index outside the procedures.
    /// </summary>
    OperandOutsideTable,

    /// <summary>
    ///     A path that leaves its procedure, runs off the code or returns with the return stack out of step.
    /// </summary>
    PathDoesNotReturn,

    /// <summary>
    ///     A path the stack walk could not follow (a target that is not a constant, a stack moved below its frame);
    ///     none in the six builds.
    /// </summary>
    FlowNotFollowed,

    /// <summary>
    ///     No SCRIPTS.LST line names the file: its own message list is unknown and no message text is shown. The
    ///     three kinds below need the install: <see cref="FalloutScriptListing.ContextConditions" /> produces them.
    /// </summary>
    UnlistedScript,

    /// <summary>A message list number no SCRIPTS.LST line stands for, or whose message file is not shipped.</summary>
    ListWithoutFile,

    /// <summary>A message number its list's file does not hold.</summary>
    MessageMissing
}
