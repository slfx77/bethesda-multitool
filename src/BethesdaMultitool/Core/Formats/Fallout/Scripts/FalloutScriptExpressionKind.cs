namespace BethesdaMultitool.Core.Formats.Fallout.Scripts;

/// <summary>What a node of a <see cref="FalloutScriptExpression" /> is.</summary>
internal enum FalloutScriptExpressionKind
{
    /// <summary>A C001 push: a 32-bit integer.</summary>
    Integer,

    /// <summary>An A001 push: the bits of a 32-bit float.</summary>
    Float,

    /// <summary>A 9001 push: an offset into the string table (or, as a name operand, the identifier table).</summary>
    String,

    /// <summary>An opcode applied to the values it pops.</summary>
    Opcode,

    /// <summary>A call (0x8005) of a procedure with its arguments; its result.</summary>
    ProcedureCall,

    /// <summary>
    ///     A value the stack did not hold where the statement reader needed one (an older argument count).
    /// </summary>
    Missing
}
