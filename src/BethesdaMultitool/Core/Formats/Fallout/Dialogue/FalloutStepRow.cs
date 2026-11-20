namespace BethesdaMultitool.Core.Formats.Fallout.Dialogue;

/// <summary>
///     One row of a step (DESIGN-F12 section 4): a line, a float or a run-time call in walk order, numbered by MOMENT
///     (rows that one <c>if</c> holds on opposite sides share a moment and take letters: 1a, 1b), or the one row of a
///     step without a line ("No new line" with its options, "No reply follows.").
/// </summary>
/// <param name="Kind">What the row is.</param>
/// <param name="Moment">The moment, from 1.</param>
/// <param name="Label">The moment and its letter where the moment has several rows ("1b"), else the number.</param>
/// <param name="Procedure">The procedure whose body holds the call; null for the rows a step adds itself.</param>
/// <param name="ProcedureName">That procedure's name; null for the rows a step adds itself.</param>
/// <param name="Offset">The call's offset; null for the rows a step adds itself.</param>
/// <param name="Call">The call's table name (gsay_reply, gsay_message, float_msg, call); null for the others.</param>
/// <param name="Message">The text of a line or a float; null for the other kinds.</param>
/// <param name="Speaker">Who a float is said by; null for the other kinds.</param>
/// <param name="SpeakerObject">A float's first argument in words.</param>
/// <param name="Guards">The <c>if</c> sides that hold the row on the step's path, outermost first.</param>
/// <param name="Options">The choices offered under it.</param>
/// <param name="Candidates">
///     A run-time call's candidates: the procedures stored by name into the variable it reads (body owners).
/// </param>
/// <param name="CandidateNames">The candidates' names.</param>
/// <param name="Target">A run-time call's procedure expression in words; null for the other kinds.</param>
/// <param name="Reaction">gsay_message's reaction value in words; null for the other kinds.</param>
internal sealed record FalloutStepRow(
    FalloutStepRowKind Kind,
    int Moment,
    string Label,
    int? Procedure,
    string? ProcedureName,
    int? Offset,
    string? Call,
    FalloutMessageRef? Message,
    FalloutFloatSpeaker? Speaker,
    string? SpeakerObject,
    IReadOnlyList<FalloutGuardTerm> Guards,
    IReadOnlyList<FalloutStepOption> Options,
    IReadOnlyList<int> Candidates,
    IReadOnlyList<string> CandidateNames,
    string? Target,
    string? Reaction);
